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
                Check(db.GetAllPlayers()[0].PlayerID == "legacy", "Migration must never regenerate player identities");
                Check(db.GetAllPlayers()[0].FurnaceLevel == 0, "Legacy regular furnace becomes N/A");
                Check(db.Connection.ExecuteScalar<string>("SELECT type FROM pragma_table_info('Players') WHERE name = 'FurnaceLevel'").ToUpperInvariant() == "INTEGER", "Furnace INTEGER affinity");
                Check(SQLitedatabase.ParseFurnaceLevel("FC13") == 13 && SQLitedatabase.ParseFurnaceLevel("FC1") == 1 && SQLitedatabase.ParseFurnaceLevel("N/A") == 0, "Dropdown furnace mapping");
                ExpectFailure<FormatException>(() => SQLitedatabase.ParseFurnaceLevel("FC14"));
                Check(db.Connection.ExecuteScalar<string>("SELECT type FROM pragma_table_info('Players') WHERE name = 'Labyrint'").ToUpperInvariant() == "INTEGER", "Migrated INTEGER affinity");
                db.RemovePlayer(db.GetAllPlayers()[0].PlayerID);
                for (int i = 0; i < 150; i++)
                    db.AddPlayer(new PlayerEntry
                    {
                        PlayerID = i.ToString("D9"), PlayerName = "Player \"雪\"\n" + i,
                        AllianceRank = "R3", FurnaceLevel = 5,
                        TotalPower = long.MaxValue, Labyrint = i
                    });
                Check(db.Count == 150, "150 entries");
                Check(SQLitedatabase.ValidatePlayerID("001234567") == "001234567", "Nine-digit IDs preserve leading zeroes");
                foreach (string invalid in new[] { null, "", "12345678x", "１２３４５６７８９", " 123456789" })
                    ExpectFailure<ArgumentException>(() => SQLitedatabase.ValidatePlayerID(invalid));
                var invalidID = db.GetPlayer("000000000");
                invalidID.PlayerID = "ABC123";
                ExpectFailure<ArgumentException>(() => db.AddPlayer(invalidID));
                ExpectFailure<SQLite.SQLiteException>(() => db.Connection.Execute("UPDATE Players SET PlayerID = ? WHERE PlayerID = ?", "-12", "000000000"));
                var variableID = db.GetPlayer("000000000");
                variableID.PlayerID = "7";
                db.AddPlayer(variableID);
                variableID.PlayerID = "001234567890123456789012345";
                Check(db.UpdatePlayer("7", variableID), "Edit short ID to long numeric text");
                Check(db.RemovePlayer(variableID.PlayerID), "Long ID preserves leading zeroes");
                db.ExportToFile(exportPath);
            }
            using (var db = new SQLitedatabase(name))
            {
                Check(db.Count == 150, "Persistence after reopen");
                Check(db.GetPlayer("000000012").Labyrint == 12, "Numeric Labyrint persistence");
                Check(db.Connection.Table<PlayerEntry>().OrderBy(p => p.Labyrint).ToList()[2].Labyrint == 2, "Numeric ordering rather than text ordering");
                var edited = db.GetPlayer("000000000");
                edited.PlayerID = "900000001";
                edited.PlayerName = "Edited";
                Check(db.UpdatePlayer("000000000", edited), "Edit and change ID");
                Check(db.GetPlayer("000000000") == null && db.GetPlayer("900000001").PlayerName == "Edited", "Edited values");
                Check(db.RemovePlayer("900000001"), "Delete");
                Check(!db.RemovePlayer("missing"), "Missing delete");
                Check(db.ImportFromFile(exportPath, PlayerImportMode.ReplaceAll) == 150, "Replace import");
                Check(db.GetPlayer("000000000").TotalPower == long.MaxValue, "64-bit power");
                Check(db.GetPlayer("000000000").FurnaceLevel == 5, "Numeric furnace transfer round-trip");
                var invalidFurnace = db.GetPlayer("000000000");
                invalidFurnace.FurnaceLevel = 14;
                ExpectFailure<ArgumentOutOfRangeException>(() => db.UpdatePlayer("000000000", invalidFurnace));
                Check(db.GetPlayer("000000000").PlayerName == "Player \"雪\"\n0", "Unicode and escaping");
                Check(db.GetPlayer("000000012").Labyrint == 12, "Labyrint transfer round-trip");
                string before = db.ExportToText();
                ExpectFailure<FormatException>(() => db.ImportFromText(before.Replace("\"labyrint\": \"12\"", "\"labyrint\": \"Stage 12\""), PlayerImportMode.ReplaceAll));
                ExpectFailure<FormatException>(() => db.ImportFromText(before.Replace("\"version\": 1", "\"version\": 99"), PlayerImportMode.ReplaceAll));
                ExpectFailure<FormatException>(() => db.ImportFromText(before.Replace("000000001", "000000000"), PlayerImportMode.ReplaceAll));
                ExpectFailure<FormatException>(() => db.ImportFromText(before.Replace(long.MaxValue.ToString(), "-1"), PlayerImportMode.ReplaceAll));
                Check(db.ExportToText() == before, "Rejected imports leave data unchanged");
                // Frozen fixtures are intentionally independent of today's exporter. Never regenerate
                // them to make a failing compatibility test pass when evolving application features.
                Check(db.ImportFromFile("Assets/Scripts/Editor/Fixtures/players-v1-original.txt") == 2, "Historical V1 fixture imports");
                Check(db.GetPlayer("001234567").PlayerName == "Snow 雪", "Historical leading zeroes and Unicode");
                Check(db.GetPlayer("9000000001").PlayerName == "Legacy Ten Digits", "Historical ten-digit identity preserved");
                string historicalRoundTrip = db.ExportToText();
                db.ImportFromText(historicalRoundTrip);
                Check(db.GetPlayer("9000000001") != null, "Legacy identities survive re-export and re-import");
                Check(db.ImportFromFile("Assets/Scripts/Editor/Fixtures/players-v1-minimal.txt") == 1, "Missing optional fields and unknown additive fields");
                Check(db.GetPlayer("001234567").TotalPower == 0 && db.GetPlayer("001234567").AllianceRank == "R1", "V1 defaults stay stable");
                string unchanged = db.ExportToText();
                ExpectFailure<FormatException>(() => db.ImportFromText("{\"format\":\"wos-manager-players\",\"version\":1,\"players\":[{\"playerID\":\"123456789\",\"playerID\":\"987654321\"}]}"));
                ExpectFailure<FormatException>(() => db.ImportFromText(unchanged + " garbage"));
                ExpectFailure<FormatException>(() => db.ImportFromText(unchanged.Replace("\"playerID\": \"001234567\"", "\"playerID\": 1234567")));
                Check(db.ExportToText() == unchanged, "Malformed inputs do not mutate database");
                db.ImportFromFile(exportPath, PlayerImportMode.ReplaceAll);
                ExpectFailure<SQLite.SQLiteException>(() => db.AddPlayer(db.GetPlayer("000000000")));
                var collision = db.GetPlayer("000000001");
                collision.PlayerID = "000000000";
                ExpectFailure<SQLite.SQLiteException>(() => db.UpdatePlayer("000000001", collision));
                Check(db.GetPlayer("000000001") != null, "Duplicate edit retains the original row");
                // Force a failure DURING the transaction, after at least one successful write.
                string beforeWriteFailure = db.ExportToText();
                db.Connection.Execute("CREATE TRIGGER SmokeCheck_FailImport BEFORE INSERT ON Players WHEN NEW.PlayerID = '000000001' BEGIN SELECT RAISE(ABORT, 'Injected write failure'); END");
                try
                {
                    ExpectFailure<SQLite.SQLiteException>(() => db.ImportFromText(beforeWriteFailure.Replace("Player", "Changed"), PlayerImportMode.Merge));
                    Check(db.ExportToText() == beforeWriteFailure, "Write failure rolls back every imported row");
                }
                finally { db.Connection.Execute("DROP TRIGGER SmokeCheck_FailImport"); }
                var player = db.GetPlayer("000000000");
                player.PlayerName = "Local edit";
                db.UpdatePlayer(player.PlayerID, player);
                db.AddPlayer(new PlayerEntry { PlayerID = "900000002", PlayerName = "Extra", AllianceRank = "R1", FurnaceLevel = 0 });
                db.ImportFromFile(exportPath);
                Check(db.Count == 151 && db.GetPlayer("000000000").PlayerName != "Local edit", "Merge overwrites matching IDs and preserves others");
                db.SeedTestPlayersOnce();
                Check(db.Count == 151, "Demo seed does not modify populated database");
                db.Connection.DeleteAll<PlayerEntry>();
                db.SeedTestPlayersOnce();
                Check(db.Count == 15, "Fifteen demo players");
                foreach (var demo in db.GetAllPlayers()) Check(SQLitedatabase.IsValidPlayerID(demo.PlayerID), "Demo IDs are numeric");
                for (int rank = 1; rank <= 5; rank++)
                    Check(db.Connection.ExecuteScalar<int>("SELECT COUNT(*) FROM Players WHERE AllianceRank = ?", "R" + rank) == 3, "Three demo players per rank");
                db.RemoveTestPlayers();
                db.SeedTestPlayersOnce();
                Check(db.Count == 0, "Deleted demo players stay deleted");
            }
            // Version-4 databases already contain real IDs and legacy generated IDs. Keep both.
            using (var old = new SQLite.SQLiteConnection(path))
            {
                old.Execute("DROP TRIGGER Players_NumericID_Insert");
                old.Execute("DROP TRIGGER BuffPlayerEdited");
                old.Execute("DROP TABLE BuffSlots");
                old.Execute("INSERT INTO Players (PlayerID, PlayerName, AllianceRank, FurnaceLevel, TotalPower, Labyrint) VALUES ('9876543210', 'V4 player', 'R1', 0, 0, 0)");
                old.Execute("PRAGMA user_version = 4");
            }
            using (var migrated = new SQLitedatabase(name))
            {
                Check(migrated.GetPlayer("9876543210") != null, "V4 identity preserved during upgrade");
                Check(migrated.UpdatePlayer("9876543210", migrated.GetPlayer("9876543210")), "Ten-digit IDs remain editable");
                var corrected = migrated.GetPlayer("9876543210");
                corrected.PlayerID = "987654321";
                Check(migrated.UpdatePlayer("9876543210", corrected), "Legacy ID can be explicitly corrected to a nine-digit ID");
            }
            Debug.Log("Player database smoke check passed (150 players, CRUD, variable-length IDs, historical V1 backups, merge, duplicate add/edit, transaction rollback and identity-preserving migration).");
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
