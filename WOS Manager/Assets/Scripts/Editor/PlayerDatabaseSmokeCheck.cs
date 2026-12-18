using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Runs against disposable databases, never the user's player database.</summary>
public static class PlayerDatabaseSmokeCheck
{
    [MenuItem("Tools/WOS Manager/Check Player Database")]
    public static void Run()
    {
        string name = "player-check-" + Guid.NewGuid().ToString("N") + ".db3";
        string path = Path.Combine(Application.persistentDataPath, name);
        string exportPath = path + ".txt";
        try
        {
            using (var legacy = new SQLite.SQLiteConnection(path))
            {
                legacy.Execute("CREATE TABLE Players (PlayerID TEXT PRIMARY KEY NOT NULL, PlayerName TEXT NOT NULL, AllianceRank TEXT NOT NULL, FurnaceLevel TEXT NOT NULL, TotalPower BIGINT, Labyrint TEXT NOT NULL)");
                legacy.Execute("PRAGMA user_version = 1");
                legacy.Execute("INSERT INTO Players VALUES ('legacy', 'Legacy', 'R1', '30', 100, 'Stage 12')");
            }
            ExpectFailure<FormatException>(() => { using (var rejected = new SQLitedatabase(name)) { } });
            using (var legacy = new SQLite.SQLiteConnection(path))
            {
                Check(legacy.ExecuteScalar<int>("PRAGMA user_version") == 1, "Failed migration retains version");
                Check(legacy.ExecuteScalar<string>("SELECT Labyrint FROM Players") == "Stage 12", "Failed migration retains data");
                legacy.Execute("UPDATE Players SET Labyrint = '12'");
            }
            using (var db = new SQLitedatabase(name))
            {
                Check(db.GetAllPlayers()[0].Labyrint == 12, "Legacy numeric text migration");
                Check(db.GetAllPlayers()[0].FurnaceLevel == 0, "Legacy regular furnace becomes N/A");
                Check(db.Connection.ExecuteScalar<string>("SELECT type FROM pragma_table_info('Players') WHERE name = 'FurnaceLevel'").ToUpperInvariant() == "INTEGER", "Furnace INTEGER affinity");
                Check(SQLitedatabase.ParseFurnaceLevel("FC13") == 13 && SQLitedatabase.ParseFurnaceLevel("FC1") == 1 && SQLitedatabase.ParseFurnaceLevel("N/A") == 0, "Dropdown furnace mapping");
                ExpectFailure<FormatException>(() => SQLitedatabase.ParseFurnaceLevel("FC14"));
                Check(db.Connection.ExecuteScalar<string>("SELECT type FROM pragma_table_info('Players') WHERE name = 'Labyrint'").ToUpperInvariant() == "INTEGER", "Migrated INTEGER affinity");
                db.RemovePlayer(db.GetAllPlayers()[0].PlayerID);
                for (int i = 0; i < 150; i++)
                    db.AddPlayer(new PlayerEntry
                    {
                        PlayerID = i.ToString("D6"), PlayerName = "Player \"雪\"\n" + i,
                        AllianceRank = "R3", FurnaceLevel = 5,
                        TotalPower = long.MaxValue, Labyrint = i
                    });
                Check(db.Count == 150, "150 entries");
                var invalidID = db.GetPlayer("000000");
                invalidID.PlayerID = "ABC123";
                ExpectFailure<ArgumentException>(() => db.AddPlayer(invalidID));
                ExpectFailure<SQLite.SQLiteException>(() => db.Connection.Execute("UPDATE Players SET PlayerID = ? WHERE PlayerID = ?", "-12", "000000"));
                db.ExportToFile(exportPath);
            }
            using (var db = new SQLitedatabase(name))
            {
                Check(db.Count == 150, "Persistence after reopen");
                Check(db.GetPlayer("000012").Labyrint == 12, "Numeric Labyrint persistence");
                Check(db.Connection.Table<PlayerEntry>().OrderBy(p => p.Labyrint).ToList()[2].Labyrint == 2, "Numeric ordering rather than text ordering");
                var edited = db.GetPlayer("000000");
                edited.PlayerID = "9000000001";
                edited.PlayerName = "Edited";
                Check(db.UpdatePlayer("000000", edited), "Edit and change ID");
                Check(db.GetPlayer("000000") == null && db.GetPlayer("9000000001").PlayerName == "Edited", "Edited values");
                Check(db.RemovePlayer("9000000001"), "Delete");
                Check(!db.RemovePlayer("missing"), "Missing delete");
                Check(db.ImportFromFile(exportPath, PlayerImportMode.ReplaceAll) == 150, "Replace import");
                Check(db.GetPlayer("000000").TotalPower == long.MaxValue, "64-bit power");
                Check(db.GetPlayer("000000").FurnaceLevel == 5, "Numeric furnace transfer round-trip");
                var invalidFurnace = db.GetPlayer("000000");
                invalidFurnace.FurnaceLevel = 14;
                ExpectFailure<ArgumentOutOfRangeException>(() => db.UpdatePlayer("000000", invalidFurnace));
                Check(db.GetPlayer("000000").PlayerName == "Player \"雪\"\n0", "Unicode and escaping");
                Check(db.GetPlayer("000012").Labyrint == 12, "Labyrint transfer round-trip");
                string before = db.ExportToText();
                ExpectFailure<FormatException>(() => db.ImportFromText(before.Replace("\"labyrint\": \"12\"", "\"labyrint\": \"Stage 12\""), PlayerImportMode.ReplaceAll));
                ExpectFailure<FormatException>(() => db.ImportFromText(before.Replace("\"version\": 1", "\"version\": 99"), PlayerImportMode.ReplaceAll));
                ExpectFailure<FormatException>(() => db.ImportFromText(before.Replace("000001", "000000"), PlayerImportMode.ReplaceAll));
                ExpectFailure<FormatException>(() => db.ImportFromText(before.Replace(long.MaxValue.ToString(), "-1"), PlayerImportMode.ReplaceAll));
                Check(db.ExportToText() == before, "Rejected imports leave data unchanged");
                ExpectFailure<SQLite.SQLiteException>(() => db.AddPlayer(db.GetPlayer("000000")));
                var player = db.GetPlayer("000000");
                player.PlayerName = "Local edit";
                db.UpdatePlayer(player.PlayerID, player);
                db.AddPlayer(new PlayerEntry { PlayerID = "9000000002", PlayerName = "Extra", AllianceRank = "R1", FurnaceLevel = 0 });
                db.ImportFromFile(exportPath);
                Check(db.Count == 151 && db.GetPlayer("000000").PlayerName != "Local edit", "Merge overwrites matching IDs and preserves others");
                db.SeedTestPlayersOnce();
                Check(db.Count == 151, "Demo seed does not modify populated database");
                db.Connection.DeleteAll<PlayerEntry>();
                db.SeedTestPlayersOnce();
                Check(db.Count == 15, "Fifteen demo players");
                for (int rank = 1; rank <= 5; rank++)
                    Check(db.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM Players WHERE AllianceRank = ?", "R" + rank) == 3, "Three demo players per rank");
                db.RemoveTestPlayers();
                db.SeedTestPlayersOnce();
                Check(db.Count == 0, "Deleted demo players stay deleted");
            }
            Debug.Log("Player database smoke check passed (150 players, persistence, CRUD, import/export and validation).");
        }
        finally
        {
            foreach (string suffix in new[] { "", "-journal", "-wal", "-shm", ".txt" })
                if (File.Exists(path + suffix)) File.Delete(path + suffix);
        }
    }

    private static void Check(bool success, string description)
    {
        if (!success) throw new Exception("Player database check failed: " + description);
    }

    private static void ExpectFailure<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }
}
