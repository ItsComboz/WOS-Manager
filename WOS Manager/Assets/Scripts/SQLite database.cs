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
    public int LastBuffWeek { get; set; } // Zero means no known buff.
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
    private const int SchemaVersion = 7;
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
                if (version < 7)
                {
                    // COMPATIBILITY CONTRACT: identity is immutable during upgrades. Never regenerate,
                    // truncate or pad existing IDs. Historical exports must merge on their exact IDs.
                    Connection.Execute("CREATE TABLE IF NOT EXISTS LegacyPlayerIDs (PlayerID TEXT PRIMARY KEY NOT NULL)");
                    Connection.Execute("INSERT OR IGNORE INTO LegacyPlayerIDs SELECT PlayerID FROM Players WHERE PlayerID GLOB '*[^0-9]*'");
                    Connection.Execute("DROP TRIGGER IF EXISTS Players_NumericID_Insert");
                    Connection.Execute("DROP TRIGGER IF EXISTS Players_NumericID_Update");
                    const string invalidID = "NEW.PlayerID IS NULL OR NEW.PlayerID = '' OR ((NEW.PlayerID GLOB '*[^0-9]*') AND NOT EXISTS (SELECT 1 FROM LegacyPlayerIDs WHERE PlayerID = NEW.PlayerID))";
                    Connection.Execute("CREATE TRIGGER Players_NumericID_Insert BEFORE INSERT ON Players WHEN " + invalidID + " BEGIN SELECT RAISE(ABORT, 'Player ID must contain digits only'); END");
                    Connection.Execute("CREATE TRIGGER Players_NumericID_Update BEFORE UPDATE OF PlayerID ON Players WHEN " + invalidID + " BEGIN SELECT RAISE(ABORT, 'Player ID must contain digits only'); END");
                }
                if (version < 6)
                {
                    // CreateTable adds LastBuffWeek to existing Players tables.
                    Connection.Execute("UPDATE Players SET LastBuffWeek = ? - 1 - abs(random() % 52) WHERE LastBuffWeek IS NULL OR LastBuffWeek = 0", CurrentWeek);
                    Connection.Execute("CREATE TABLE BuffSlots (Slot INTEGER PRIMARY KEY, Week INTEGER NOT NULL, PlayerID TEXT)");
                    Connection.Execute("CREATE TRIGGER BuffPlayerEdited AFTER UPDATE OF PlayerID ON Players BEGIN UPDATE BuffSlots SET PlayerID = NEW.PlayerID WHERE PlayerID = OLD.PlayerID; END");
                }
                if (version < SchemaVersion) Connection.Execute("PRAGMA user_version = 7");
                FinishPastWeeks(CurrentWeek);
            });
        }
        catch
        {
            Connection.Dispose();
            throw;
        }
    }

    // Continuous week number: 0001-01-01 was a Monday. No year-boundary special cases.
    public static int CurrentWeek => (int)(DateTime.Today.Ticks / TimeSpan.TicksPerDay / 7) + 1;

    private void FinishPastWeeks(int week)
    {
        Connection.Execute(@"UPDATE Players SET LastBuffWeek =
            (SELECT MAX(Week) FROM BuffSlots WHERE PlayerID = Players.PlayerID AND Week < ?)
            WHERE PlayerID IN (SELECT PlayerID FROM BuffSlots WHERE Week < ?)", week, week);
        Connection.Execute("DELETE FROM BuffSlots WHERE Week < ?", week);
    }

    [UnityEngine.Scripting.Preserve, Table("BuffSlots")]
    public sealed class BuffSlot
    {
        [PrimaryKey] public int Slot { get; set; }
        public int Week { get; set; }
        public string PlayerID { get; set; }
    }

    public List<string> LoadSlots(int week)
    {
        var ids = new List<string>();
        foreach (var row in Connection.Table<BuffSlot>().Where(s => s.Week == week).OrderBy(s => s.Slot))
            ids.Add(row.PlayerID);
        return ids;
    }

    public bool SaveSlots(int week, List<string> ids)
    {
        if (ids.Count == 0 || week != CurrentWeek) return false;
        var selected = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in ids)
            if (id != null && !selected.Add(id)) return false;
        Connection.RunInTransaction(() =>
        {
            Connection.Execute("DELETE FROM BuffSlots WHERE Week = ?", week);
            for (int i = 0; i < ids.Count; i++)
                Connection.Execute("INSERT INTO BuffSlots (Slot, Week, PlayerID) VALUES (?, ?, ?)", i, week, ids[i]);
        });
        return true;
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
                        Labyrint = random.Next(1, 2001),
                        LastBuffWeek = CurrentWeek - random.Next(1, 53)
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
            ClearMissingSelections();
        });
    }

    public void ResetMembers()
    {
        EnsureOpen();
        Connection.RunInTransaction(() =>
        {
            Connection.Execute("DELETE FROM BuffSlots");
            Connection.DeleteAll<PlayerEntry>();
            Connection.Execute("DELETE FROM LegacyPlayerIDs");
            Connection.Execute("CREATE TABLE IF NOT EXISTS PlayerDemoSeed (PlayerID TEXT PRIMARY KEY NOT NULL)");
            Connection.Execute("DELETE FROM PlayerDemoSeed");
            // An empty ID can never match a player. Keep the one-time seed marker
            // even when Reset is used before the first visit to Manage Members.
            Connection.Execute("INSERT INTO PlayerDemoSeed (PlayerID) VALUES ('')");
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
        return Connection.Find<PlayerEntry>(PlayerTransferFormat.RequireIdentity(playerID));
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
        string original = PlayerTransferFormat.RequireIdentity(originalPlayerID);
        PlayerEntry valid = Validate(player);
        return Connection.Execute(
            "UPDATE Players SET PlayerID = ?, PlayerName = ?, AllianceRank = ?, FurnaceLevel = ?, TotalPower = ?, Labyrint = ? WHERE PlayerID = ?",
            valid.PlayerID, valid.PlayerName, valid.AllianceRank, valid.FurnaceLevel,
            valid.TotalPower, valid.Labyrint, original) != 0;
    }

    public bool RemovePlayer(string playerID)
    {
        EnsureOpen();
        bool removed = false;
        Connection.RunInTransaction(() =>
        {
            removed = Connection.Delete<PlayerEntry>(PlayerTransferFormat.RequireIdentity(playerID)) != 0;
            ClearMissingSelections();
        });
        return removed;
    }

    private void ClearMissingSelections() =>
        Connection.Execute("UPDATE BuffSlots SET PlayerID = NULL WHERE PlayerID NOT IN (SELECT PlayerID FROM Players)");

    // Wire format and SQLite schema versions are deliberately independent.
    // Read PlayerTransferCompatibility.md before changing export/import or validation.
    public string ExportToText()
    {
        EnsureOpen();
        return PlayerTransferFormat.WriteV1(GetAllPlayers());
    }

    /// <summary>Portable UTF-8 JSON text, not a copy of the SQLite database.</summary>
    public void ExportToFile(string filePath)
    {
        File.WriteAllText(filePath, ExportToText(), new UTF8Encoding(false));
    }

    public int ImportFromFile(string filePath, PlayerImportMode mode = PlayerImportMode.Merge)
    {
        EnsureOpen();
        if (new FileInfo(filePath).Length > PlayerTransferFormat.MaxFileBytes)
            throw new FormatException("The selected file is too large (maximum 16 MB).");
        return ImportFromText(File.ReadAllText(filePath, new UTF8Encoding(false, true)), mode);
    }

    /// <summary>Incoming exact IDs win; unrelated local rows remain. Validation precedes one atomic transaction.</summary>
    public int ImportFromText(string text, PlayerImportMode mode = PlayerImportMode.Merge)
    {
        EnsureOpen();
        if (mode != PlayerImportMode.Merge && mode != PlayerImportMode.ReplaceAll)
            throw new ArgumentOutOfRangeException(nameof(mode));
        // Historical readers own validation. Tightening a current Add/Edit restriction must not
        // silently make old backups unreadable. Future readers adapt their DTOs here as needed.
        var players = PlayerTransferFormat.Read(text);
        Connection.RunInTransaction(() =>
        {
            if (mode == PlayerImportMode.ReplaceAll) Connection.DeleteAll<PlayerEntry>();
            foreach (PlayerEntry player in players)
            {
                // Legacy-only exception: preserve IDs from historical files, never silently remap them.
                // AddPlayer and UpdatePlayer still require one or more ASCII digits.
                if (!IsValidPlayerID(player.PlayerID))
                    Connection.Execute("INSERT OR IGNORE INTO LegacyPlayerIDs (PlayerID) VALUES (?)", player.PlayerID);
                Connection.InsertOrReplace(player);
            }
            ClearMissingSelections();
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
            PlayerID = allowLegacyID ? PlayerTransferFormat.RequireIdentity(player.PlayerID) : ValidatePlayerID(player.PlayerID),
            PlayerName = RequireText(player.PlayerName, "Player name"),
            AllianceRank = RequireText(player.AllianceRank, "Alliance rank"),
            FurnaceLevel = player.FurnaceLevel,
            TotalPower = player.TotalPower,
            Labyrint = player.Labyrint,
            LastBuffWeek = player.LastBuffWeek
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
    public static bool IsValidPlayerID(string value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        foreach (char character in value)
            if (character < '0' || character > '9') return false;
        return true;
    }

    public static string ValidatePlayerID(string value)
    {
        if (!IsValidPlayerID(value))
            throw new ArgumentException("Player ID must contain one or more digits (0-9).");
        return value;
    }

    private static string CreateNumericPlayerID(HashSet<string> usedIDs)
    {
        string id;
        do
        {
            id = (100000000UL + BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0) % 900000000UL)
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

}
