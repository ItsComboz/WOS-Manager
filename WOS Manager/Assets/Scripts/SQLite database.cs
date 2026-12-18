using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SQLite;
using UnityEngine;


/// <summary>One player. IDs are text so leading zeroes are preserved.</summary>
[UnityEngine.Scripting.PreserveAttribute, Table("Players")]
public sealed class PlayerEntry
{
    [PrimaryKey, NotNull] public string PlayerID { get; set; }
    [NotNull] public string PlayerName { get; set; }
    [NotNull] public string AllianceRank { get; set; }
    public int FurnaceLevel { get; set; }
    public long TotalPower { get; set; }
    public int Labyrint { get; set; }
}

public enum PlayerImportMode
{
    // Incoming IDs overwrite matching players; other local players remain.
    Merge,
    // Delete local players and replace them with the complete imported list.
    ReplaceAll
}

/// <summary>
/// Local player storage, with no application-imposed entry limit.
/// Use on Unity's main thread and dispose when the owning UI is destroyed.
/// </summary>
public sealed class SQLitedatabase : IDisposable
{
    public const string DefaultDatabaseName = "wos-manager.db3";
    private const int SchemaVersion = 4;
    private const string ExportFormat = "wos-manager-players";
    private bool disposed;

    public string DatabasePath { get; }
    // Kept for compatibility. Prefer the validated methods below for UI operations.
    public SQLiteConnection Connection { get; }

    public SQLitedatabase(string databaseName = DefaultDatabaseName)
    {
        if (string.IsNullOrWhiteSpace(databaseName) || Path.IsPathRooted(databaseName)
            || databaseName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || databaseName.Contains("/") || databaseName.Contains("\\")
            || databaseName == "." || databaseName == "..")
            throw new ArgumentException("Supply a database file name, not a path.", nameof(databaseName));

        Directory.CreateDirectory(Application.persistentDataPath);
        DatabasePath = Path.Combine(Application.persistentDataPath, databaseName);
        Connection = new SQLiteConnection(DatabasePath);
        try
        {
            int version = Connection.ExecuteScalar<int>("PRAGMA user_version");
            if (version > SchemaVersion)
                throw new NotSupportedException("This database was created by a newer application version.");
            Connection.RunInTransaction(() =>
            {
                if (version < 3 && Connection.ExecuteScalar<int>(
                    "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Players'") != 0)
                {
                    var oldPlayers = Connection.Query<LegacyPlayer>("SELECT * FROM Players");
                    var converted = new List<PlayerEntry>();
                    foreach (var old in oldPlayers)
                        converted.Add(Validate(new PlayerEntry
                        {
                            PlayerID = old.PlayerID, PlayerName = old.PlayerName,
                            AllianceRank = old.AllianceRank, TotalPower = old.TotalPower,
                            FurnaceLevel = ParseFurnaceLevel(old.FurnaceLevel),
                            Labyrint = ParseLabyrint(old.Labyrint)
                        }, true));
                    Connection.Execute("ALTER TABLE Players RENAME TO Players_legacy");
                    Connection.CreateTable<PlayerEntry>();
                    foreach (var player in converted) Connection.Insert(player);
                    Connection.Execute("DROP TABLE Players_legacy");
                }
                Connection.CreateTable<PlayerEntry>();
                if (version < 4)
                {
                    var players = Connection.Table<PlayerEntry>().ToList();
                    var usedIDs = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var player in players) usedIDs.Add(player.PlayerID);
                    bool hasDemoTable = Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'PlayerDemoSeed'") != 0;
                    if (hasDemoTable)
                        foreach (var id in Connection.QueryScalars<string>("SELECT PlayerID FROM PlayerDemoSeed")) usedIDs.Add(id);
                    foreach (var player in players)
                    {
                        string newID = CreateNumericPlayerID(usedIDs);
                        Connection.Execute("UPDATE Players SET PlayerID = ? WHERE PlayerID = ?", newID, player.PlayerID);
                        if (hasDemoTable)
                            Connection.Execute("UPDATE PlayerDemoSeed SET PlayerID = ? WHERE PlayerID = ?", newID, player.PlayerID);
                    }
                }
                // Protect direct connection writes as well as validated service methods.
                Connection.Execute("CREATE TRIGGER IF NOT EXISTS Players_NumericID_Insert BEFORE INSERT ON Players WHEN NEW.PlayerID IS NULL OR NEW.PlayerID = '' OR NEW.PlayerID GLOB '*[^0-9]*' BEGIN SELECT RAISE(ABORT, 'Player ID must contain digits only'); END");
                Connection.Execute("CREATE TRIGGER IF NOT EXISTS Players_NumericID_Update BEFORE UPDATE OF PlayerID ON Players WHEN NEW.PlayerID IS NULL OR NEW.PlayerID = '' OR NEW.PlayerID GLOB '*[^0-9]*' BEGIN SELECT RAISE(ABORT, 'Player ID must contain digits only'); END");
                Connection.Execute("PRAGMA user_version = 4");
            });
        }
        catch
        {
            Connection.Dispose();
            throw;
        }
    }

    public int Count { get { EnsureOpen(); return Connection.Table<PlayerEntry>().Count(); } }

    /// <summary>One-time demo data for an empty database. A marker prevents reseeding after deletion.</summary>
    public void SeedTestPlayersOnce()
    {
        EnsureOpen();
        Connection.RunInTransaction(() =>
        {
            Connection.Execute("CREATE TABLE IF NOT EXISTS PlayerDemoSeed (PlayerID TEXT PRIMARY KEY NOT NULL)");
            if (Count != 0 || Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM PlayerDemoSeed") != 0) return;
            var random = new System.Random();
            var usedIDs = new HashSet<string>(StringComparer.Ordinal);
            string[] first = { "Frost", "Silver", "Snow", "Arctic", "Ember", "Winter" };
            string[] last = { "Fox", "Wolf", "Raven", "Bear", "Owl", "Tiger" };
            for (int rank = 1; rank <= 5; rank++)
                for (int index = 1; index <= 3; index++)
                {
                    string id = CreateNumericPlayerID(usedIDs);
                    AddPlayer(new PlayerEntry
                    {
                        PlayerID = id,
                        PlayerName = first[random.Next(first.Length)] + last[random.Next(last.Length)] + " " + rank + index,
                        AllianceRank = "R" + rank,
                        FurnaceLevel = random.Next(1, 14),
                        TotalPower = (long)random.Next(20, 500) * 1000000 + random.Next(1000000),
                        Labyrint = random.Next(1, 2001)
                    });
                    Connection.Execute("INSERT INTO PlayerDemoSeed (PlayerID) VALUES (?)", id);
                }
        });
    }

    /// <summary>Deletes only tracked demo IDs, retaining the marker to prevent automatic reseeding.</summary>
    public void RemoveTestPlayers()
    {
        EnsureOpen();
        Connection.RunInTransaction(() =>
        {
            Connection.Execute("CREATE TABLE IF NOT EXISTS PlayerDemoSeed (PlayerID TEXT PRIMARY KEY NOT NULL)");
            Connection.Execute("DELETE FROM Players WHERE PlayerID IN (SELECT PlayerID FROM PlayerDemoSeed)");
        });
    }

    public List<PlayerEntry> GetAllPlayers()
    {
        EnsureOpen();
        return Connection.Table<PlayerEntry>().OrderBy(p => p.PlayerName).ToList();
    }

    /// <summary>Returns null when the ID is not found.</summary>
    public PlayerEntry GetPlayer(string playerID)
    {
        EnsureOpen();
        return Connection.Find<PlayerEntry>(RequireText(playerID, nameof(playerID)));
    }

    /// <summary>Duplicate IDs throw SQLiteException; existing players are never overwritten.</summary>
    public void AddPlayer(PlayerEntry player)
    {
        EnsureOpen();
        Connection.Insert(Validate(player));
    }

    /// <summary>Updates all fields, including the ID. Returns false if the original ID is absent.</summary>
    public bool UpdatePlayer(string originalPlayerID, PlayerEntry player)
    {
        EnsureOpen();
        string original = RequireText(originalPlayerID, nameof(originalPlayerID));
        PlayerEntry valid = Validate(player);
        return Connection.Execute(
            "UPDATE Players SET PlayerID = ?, PlayerName = ?, AllianceRank = ?, FurnaceLevel = ?, TotalPower = ?, Labyrint = ? WHERE PlayerID = ?",
            valid.PlayerID, valid.PlayerName, valid.AllianceRank, valid.FurnaceLevel,
            valid.TotalPower, valid.Labyrint, original) != 0;
    }

    public bool RemovePlayer(string playerID)
    {
        EnsureOpen();
        return Connection.Delete<PlayerEntry>(RequireText(playerID, nameof(playerID))) != 0;
    }

    public string ExportToText()
    {
        EnsureOpen();
        var rows = new List<TransferPlayer>();
        foreach (PlayerEntry player in GetAllPlayers()) rows.Add(new TransferPlayer(player));
        return JsonUtility.ToJson(new TransferFile
        {
            format = ExportFormat, version = 1, players = rows.ToArray()
        }, true);
    }

    /// <summary>Exports UTF-8 JSON. Use a .txt extension for easy sharing.</summary>
    public void ExportToFile(string filePath)
    {
        File.WriteAllText(filePath, ExportToText(), new UTF8Encoding(false));
    }

    public int ImportFromFile(string filePath, PlayerImportMode mode = PlayerImportMode.Merge)
    {
        EnsureOpen();
        return ImportFromText(File.ReadAllText(filePath, Encoding.UTF8), mode);
    }

    /// <summary>
    /// Validates the whole file before writing. All changes commit together or roll back.
    /// Returns the number of incoming players. Unknown future formats are rejected.
    /// </summary>
    public int ImportFromText(string text, PlayerImportMode mode = PlayerImportMode.Merge)
    {
        EnsureOpen();
        if (mode != PlayerImportMode.Merge && mode != PlayerImportMode.ReplaceAll)
            throw new ArgumentOutOfRangeException(nameof(mode));
        if (string.IsNullOrWhiteSpace(text)) throw new FormatException("The import file is empty.");
        TransferFile file;
        try { file = JsonUtility.FromJson<TransferFile>(text); }
        catch (ArgumentException ex) { throw new FormatException("The import file is not valid JSON.", ex); }
        if (file == null || file.format != ExportFormat || file.version != 1 || file.players == null)
            throw new FormatException("Unsupported or incomplete player export. Expected format wos-manager-players, version 1.");

        var players = new List<PlayerEntry>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (TransferPlayer row in file.players)
        {
            if (row == null) throw new FormatException("The import contains an empty player.");
            PlayerEntry player;
            try
            {
                // Power is text in the transfer format to preserve 64-bit precision in other editors.
                if (!long.TryParse(row.totalPower, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out long power))
                    throw new ArgumentException("Total power must be a non-negative 64-bit integer.");
                player = Validate(new PlayerEntry
                {
                    PlayerID = row.playerID, PlayerName = row.playerName,
                    AllianceRank = row.allianceRank, FurnaceLevel = ParseFurnaceLevel(row.furnaceLevel),
                    TotalPower = power, Labyrint = ParseLabyrint(row.labyrint)
                });
            }
            catch (ArgumentException ex) { throw new FormatException("Invalid imported player: " + ex.Message, ex); }
            if (!ids.Add(player.PlayerID)) throw new FormatException("Duplicate player ID in import: " + player.PlayerID);
            players.Add(player);
        }

        Connection.RunInTransaction(() =>
        {
            if (mode == PlayerImportMode.ReplaceAll) Connection.DeleteAll<PlayerEntry>();
            foreach (PlayerEntry player in players) Connection.InsertOrReplace(player);
        });
        return players.Count;
    }

    private static PlayerEntry Validate(PlayerEntry player, bool allowLegacyID = false)
    {
        if (player == null) throw new ArgumentNullException(nameof(player));
        if (player.TotalPower < 0) throw new ArgumentOutOfRangeException(nameof(player.TotalPower));
        if (player.FurnaceLevel < 0 || player.FurnaceLevel > 13) throw new ArgumentOutOfRangeException(nameof(player.FurnaceLevel), "Furnace must be 0 (N/A) or 1 to 13.");
        if (player.Labyrint < 0) throw new ArgumentOutOfRangeException(nameof(player.Labyrint));
        return new PlayerEntry
        {
            PlayerID = allowLegacyID ? RequireText(player.PlayerID, "Player ID") : ValidatePlayerID(player.PlayerID),
            PlayerName = RequireText(player.PlayerName, "Player name"),
            AllianceRank = RequireText(player.AllianceRank, "Alliance rank"),
            FurnaceLevel = player.FurnaceLevel,
            TotalPower = player.TotalPower,
            Labyrint = player.Labyrint
        };
    }

    private static int ParseLabyrint(string value)
    {
        // Empty values from the original text-based format mean no progress.
        if (string.IsNullOrWhiteSpace(value)) return 0;
        if (int.TryParse(value.Trim(), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out int level)) return level;
        throw new FormatException("Labyrint must be a whole number between 0 and 2147483647. Correct the existing text value before importing or upgrading: " + value);
    }

    /// <summary>0 represents unknown or below FC1. Accepts legacy FC labels and numeric transfers.</summary>
    public static int ParseFurnaceLevel(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Trim().Equals("N/A", StringComparison.OrdinalIgnoreCase)) return 0;
        string value = text.Trim();
        bool fcLabel = value.StartsWith("FC", StringComparison.OrdinalIgnoreCase);
        if (fcLabel) value = value.Substring(2);
        if (int.TryParse(value, System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out int level))
        {
            if (level >= 0 && level <= 13) return level;
            // Old examples used regular furnace levels up to 30, which are below FC1.
            if (!fcLabel && level >= 14 && level <= 30) return 0;
        }
        throw new FormatException("Furnace level must be FC1 to FC13 or N/A.");
    }

    [UnityEngine.Scripting.PreserveAttribute]
    private sealed class LegacyPlayer
    {
        [PrimaryKey] public string PlayerID { get; set; }
        [NotNull] public string PlayerName { get; set; }
        [NotNull] public string AllianceRank { get; set; }
        [NotNull] public string FurnaceLevel { get; set; }
        public long TotalPower { get; set; }
        [NotNull] public string Labyrint { get; set; }
        public LegacyPlayer() { }
    }
    public static string ValidatePlayerID(string value)
    {
        if (string.IsNullOrEmpty(value)) throw new ArgumentException("Player ID is required.");
        foreach (char character in value)
            if (character < '0' || character > '9') throw new ArgumentException("Player ID must contain only digits (0–9).");
        return value;
    }

    private static string CreateNumericPlayerID(HashSet<string> usedIDs)
    {
        string id;
        do
        {
            id = (1000000000UL + BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0) % 9000000000UL)
                .ToString(System.Globalization.CultureInfo.InvariantCulture);
        } while (!usedIDs.Add(id));
        return id;
    }

    private static string RequireText(string value, string name)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException(name + " is required.");
        return value.Trim();
    }

    private void EnsureOpen()
    {
        if (disposed) throw new ObjectDisposedException(nameof(SQLitedatabase));
    }

    public void Dispose()
    {
        if (disposed) return;
        Connection.Dispose();
        disposed = true;
    }

    [Serializable, UnityEngine.Scripting.PreserveAttribute]
    private sealed class TransferFile
    {
        public string format;
        public int version;
        public TransferPlayer[] players;
    }

    [Serializable, UnityEngine.Scripting.PreserveAttribute]
    private sealed class TransferPlayer
    {
        public string playerID;
        public string playerName;
        public string allianceRank;
        public string furnaceLevel;
        public string totalPower;
        public string labyrint;

        public TransferPlayer(PlayerEntry player)
        {
            playerID = player.PlayerID;
            playerName = player.PlayerName;
            allianceRank = player.AllianceRank;
            furnaceLevel = player.FurnaceLevel.ToString(System.Globalization.CultureInfo.InvariantCulture);
            totalPower = player.TotalPower.ToString(System.Globalization.CultureInfo.InvariantCulture);
            // Keep the version-1 transfer format compatible; SQLite stores an INTEGER.
            labyrint = player.Labyrint.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
