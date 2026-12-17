# Local player database

[SQLitedatabase](./SQLite%20database.cs) uses the already-installed SQLite-net package. No package changes are required. Data lives at `Application.persistentDataPath/wos-manager.db3`, outside Assets, and is saved immediately by each operation. There is no 100-player cap. App updates retain this directory when application identity remains unchanged; uninstalling or clearing app data may remove it.

## Connect your Unity UI

Create one `SQLitedatabase` instance in your UI component's `Awake` and dispose it in `OnDestroy`. The database is a plain C# service, not a component to attach to a GameObject. Call it from the main thread. Refresh your UI with `GetAllPlayers()` after changes.

```csharp
private SQLitedatabase database;
void Awake() => database = new SQLitedatabase();
void OnDestroy() => database?.Dispose();

void AddExample()
{
    database.AddPlayer(new PlayerEntry
    {
        PlayerID = "001234567", PlayerName = "Example",
        AllianceRank = "R4", FurnaceLevel = "FC5",
        TotalPower = 123456789L, Labyrint = 12
    });
}
```

- `GetPlayer(id)` returns a player or null. `Count` returns the number of entries.
- `AddPlayer(player)` rejects existing IDs rather than overwriting them.
- `UpdatePlayer(originalID, editedPlayer)` edits all six fields, including ID. Returns false if the original player is missing. Changing to an existing ID is rejected.
- `RemovePlayer(id)` returns whether a player was deleted.
- Names, IDs, alliance ranks and furnace levels must be nonempty; outer whitespace is trimmed. IDs are case-sensitive text, preserving leading zeros. Power is a non-negative signed 64-bit integer. Labyrint is a non-negative 32-bit integer (default 0), stored with INTEGER affinity for numeric sorting. Furnace text supports labels such as FC5; ranks are text, not restricted to an enum.
- Catch `ArgumentException`, `SQLite.SQLiteException`, `FormatException` and file I/O exceptions in UI handlers and present an appropriate message.

## Text transfer

```csharp
string path = System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, "players.txt");
database.ExportToFile(path);
database.ImportFromFile(path); // Merge: incoming IDs win, unrelated local players remain.
database.ImportFromFile(path, PlayerImportMode.ReplaceAll); // Explicit full replacement.
```

`ExportToText()` / `ImportFromText(text)` also support clipboard or custom file-picker workflows. These methods do not open a file picker or sharing dialog. Exported files are readable UTF-8 JSON with a format marker and version. Power is a decimal string to preserve exact large values in other tools. Only import trusted files of a reasonable size: the entire file is loaded into memory.

Imports validate every player and reject duplicate IDs before writing; database changes run in a single transaction. ReplaceAll intentionally removes all existing players, including when importing an empty list, so your UI should make this choice explicit. Invalid or unsupported exports leave the database untouched. Keep a backup before replacing data.

Database schema is version 2; transfer format remains version 1 with Labyrint represented as decimal text for compatibility. Existing numeric text values migrate to integers, and empty values become 0. Non-numeric legacy values are rejected without changing the database; correct those values using the previous version before upgrading. Future releases must add migrations / readers when changing their formats; newer unsupported versions are rejected rather than silently interpreted. Plain-text exports can be transferred even when the application identity or storage location changes.

## Verification

Run **Tools > WOS Manager > Check Player Database** in Unity. The [smoke check](./Editor/PlayerDatabaseSmokeCheck.cs) uses a uniquely named temporary database and deletes only its own files. It checks 150 entries, reopening, editing IDs, deletion, numeric Labyrint sorting and round-trips, Unicode and 64-bit power round-trips, merge/replace imports, duplicate rejection and unchanged data after rejected imports.

## Rank category UI

The Manage Members scene has one `CategoryManager` on **Player Database Categories**, with the Player Button prefab assigned. It discovers Category_R1 through Category_R5 (including collapsed containers), replaces authored mockup buttons at runtime, and creates database rows under each category's PlayerContainer. `PlayerButtonView` binds NAME, XYZ ID, Rank num, FC num, Power num and Lab num. Unsupported ranks are logged and not displayed.

Default sorting is Labyrint descending within each rank, with name and ID tie-breakers. The manager's Sort Mode also supports power descending and name ascending. Use `SetSortMode(int)` from a dropdown or `SetCustomSort(Comparison<PlayerEntry>)` for new sorts. Call `RefreshPlayers()` after database edits, deletions or imports; changes through other database connections are not automatically observed.

On the first play of this scene with an empty database, **Seed Test Players** creates 15 persisted demo entries (three per rank), with IDs TEST-R1-1 through TEST-R5-3 and randomized names/stats. A database marker prevents reseeding after deletion. While playing, use the CategoryManager component's **Remove Test Players** context-menu action to delete the tracked demo IDs and refresh the UI. Leave demo IDs unchanged if using this cleanup action. Disable Seed Test Players before shipping. The marker is local database metadata, not part of player text exports.
