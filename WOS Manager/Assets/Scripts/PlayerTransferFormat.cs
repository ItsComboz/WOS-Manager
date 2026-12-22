using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

/// <summary>
/// PERMANENT BACKUP CONTRACT: keep the V1 reader and golden fixtures forever.
/// SQLite migrations and UI changes must NEVER redefine the exported field names/types
/// or regenerate player IDs. See PlayerTransferCompatibility.md before editing.
/// </summary>
public static class PlayerTransferFormat
{
    public const int MaxFileBytes = 16 * 1024 * 1024;
    private const string Format = "wos-manager-players";

    public static string WriteV1(IEnumerable<PlayerEntry> players)
    {
        var rows = new JArray();
        foreach (var p in players)
            rows.Add(new JObject
            {
                ["playerID"] = p.PlayerID, ["playerName"] = p.PlayerName,
                ["allianceRank"] = p.AllianceRank,
                ["furnaceLevel"] = p.FurnaceLevel.ToString(CultureInfo.InvariantCulture),
                ["totalPower"] = p.TotalPower.ToString(CultureInfo.InvariantCulture),
                ["labyrint"] = p.Labyrint.ToString(CultureInfo.InvariantCulture),
                ["lastBuffWeek"] = p.LastBuffWeek.ToString(CultureInfo.InvariantCulture)
            });
        string text = new JObject { ["format"] = Format, ["version"] = 1, ["players"] = rows }.ToString(Formatting.Indented);
        // Never create a backup this release cannot read back.
        CheckSize(text);
        return text;
    }

    public static List<PlayerEntry> Read(string text)
    {
        CheckSize(text);
        JObject file;
        try
        {
            using (var input = new StringReader(text.TrimStart('\uFEFF')))
            using (var reader = new JsonTextReader(input) { MaxDepth = 32, DateParseHandling = DateParseHandling.None })
            {
                file = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (reader.Read()) throw new FormatException("Unexpected data after the player export.");
            }
        }
        catch (JsonException ex) { throw new FormatException("The selected file is not a valid player export.", ex); }
        if (file["format"]?.Type != JTokenType.String || (string)file["format"] != Format
            || file["version"]?.Type != JTokenType.Integer || file["version"].ToString() != "1")
            throw new FormatException("Unsupported player export format/version. Update the app if this file came from a newer release.");
        // Future incompatible versions get NEW readers here; ReadV1 must remain available.
        return ReadV1(file);
    }

    private static List<PlayerEntry> ReadV1(JObject file)
    {
        if (!(file["players"] is JArray rows)) throw new FormatException("The export is missing its player list.");
        var result = new List<PlayerEntry>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var token in rows)
        {
            if (!(token is JObject row)) throw new FormatException("The export contains an invalid player.");
            string id = RequireIdentity(Text(row, "playerID", null));
            if (!ids.Add(id)) throw new FormatException("Duplicate player ID in import: " + id);
            // These are VERSION-1 defaults, not current UI defaults. Optional stats can be absent
            // in old files. Unknown additive properties are ignored. IDs are always exact strings.
            string name = Text(row, "playerName", null);
            if (string.IsNullOrWhiteSpace(name)) throw new FormatException("Player name is required for ID " + id);
            string rank = Text(row, "allianceRank", "R1");
            if (string.IsNullOrWhiteSpace(rank)) throw new FormatException("Alliance rank is required for ID " + id);
            result.Add(new PlayerEntry
            {
                PlayerID = id, PlayerName = name.Trim(), AllianceRank = rank.Trim(),
                FurnaceLevel = FurnaceV1(Text(row, "furnaceLevel", "0", true)),
                TotalPower = Number(Text(row, "totalPower", "0"), "Total power", long.MaxValue),
                Labyrint = (int)Number(Text(row, "labyrint", "0", true), "Labyrint", int.MaxValue, true),
                LastBuffWeek = (int)Number(Text(row, "lastBuffWeek", "0", true), "Last buff week", 521723, true)
            });
        }
        return result;
    }

    public static string RequireIdentity(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new FormatException("Player ID is required in every imported entry.");
        return id; // Never trim, parse as a number, pad, truncate, or randomize identity.
    }

    private static string Text(JObject row, string key, string missingDefault, bool nullAsMissing = false)
    {
        if (!row.TryGetValue(key, out var value)) return missingDefault;
        if (nullAsMissing && value.Type == JTokenType.Null) return missingDefault;
        if (value.Type != JTokenType.String) throw new FormatException(key + " must be text in a version-1 export.");
        return (string)value;
    }

    private static int FurnaceV1(string text)
    {
        // Deliberately independent of current dropdown/API validation: freeze historical semantics.
        if (string.IsNullOrWhiteSpace(text) || text.Trim().Equals("N/A", StringComparison.OrdinalIgnoreCase)) return 0;
        string value = text.Trim();
        bool label = value.StartsWith("FC", StringComparison.OrdinalIgnoreCase);
        if (label) value = value.Substring(2);
        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int level))
        {
            if (level >= 0 && level <= 13) return level;
            if (!label && level >= 14 && level <= 30) return 0;
        }
        throw new FormatException("Version-1 furnace level must be FC1-FC13, N/A, or a supported legacy level.");
    }

    private static long Number(string text, string field, long max, bool allowEmpty = false)
    {
        if (allowEmpty && string.IsNullOrWhiteSpace(text)) return 0;
        if (allowEmpty) text = text.Trim(); // Preserve V1's legacy Labyrint whitespace handling.
        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long value) || value > max)
            throw new FormatException(field + " must be a non-negative whole number up to " + max + ".");
        return value;
    }

    private static void CheckSize(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new FormatException("The import file is empty.");
        if (Encoding.UTF8.GetByteCount(text) > MaxFileBytes) throw new FormatException("The player file exceeds the 16 MB limit.");
    }
}
