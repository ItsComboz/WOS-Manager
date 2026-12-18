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
        AllianceRank = "R4", FurnaceLevel = 5,
        TotalPower = 123456789L, Labyrint = 12
    });
}
```

- `GetPlayer(id)` returns a player or null. `Count` returns the number of entries.
- `AddPlayer(player)` rejects existing IDs rather than overwriting them.
- `UpdatePlayer(originalID, editedPlayer)` edits all six fields, including ID. Returns false if the original player is missing. Changing to an existing ID is rejected.
- `RemovePlayer(id)` returns whether a player was deleted.
- Names, IDs and alliance ranks must be nonempty; outer whitespace is trimmed. IDs are case-sensitive text, preserving leading zeros. Power is a non-negative signed 64-bit integer. Labyrint is a non-negative 32-bit integer (default 0), stored with INTEGER affinity for numeric sorting. Furnace is an integer from 0 to 13: 0 displays N/A and 1–13 represent FC1–FC13. Ranks are text.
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

Database schema is version 4; transfer format remains version 1 with Labyrint represented as decimal text for compatibility. Existing numeric text values migrate to integers, and empty values become 0. Non-numeric legacy values are rejected without changing the database; correct those values using the previous version before upgrading. Future releases must add migrations / readers when changing their formats; newer unsupported versions are rejected rather than silently interpreted. Plain-text exports can be transferred even when the application identity or storage location changes.

## Verification

Run **Tools > WOS Manager > Check Player Database** in Unity. The [smoke check](./Editor/PlayerDatabaseSmokeCheck.cs) uses a uniquely named temporary database and deletes only its own files. It checks 150 entries, reopening, editing IDs, deletion, numeric Labyrint sorting and round-trips, Unicode and 64-bit power round-trips, merge/replace imports, duplicate rejection and unchanged data after rejected imports.

## Rank category UI

The Manage Members scene has one `CategoryManager` on **Player Database Categories**, with the Player Button prefab assigned. It discovers Category_R1 through Category_R5 (including collapsed containers), replaces authored mockup buttons at runtime, and creates database rows under each category's PlayerContainer. `PlayerButtonView` binds NAME, XYZ ID, Rank num, FC num, Power num and Lab num. Unsupported ranks are logged and not displayed.

Default sorting is Labyrint descending within each rank, with name and ID tie-breakers. The manager's Sort Mode also supports power descending and name ascending. Use `SetSortMode(int)` from a dropdown or `SetCustomSort(Comparison<PlayerEntry>)` for new sorts. Call `RefreshPlayers()` after database edits, deletions or imports; changes through other database connections are not automatically observed.

On the first play of this scene with an empty database, **Seed Test Players** creates 15 persisted demo entries (three per rank), with unique random 10-digit numeric IDs and randomized names/stats. A database marker prevents reseeding after deletion. While playing, use the CategoryManager component's **Remove Test Players** context-menu action to delete the tracked demo IDs and refresh the UI. Leave demo IDs unchanged if using this cleanup action. Disable Seed Test Players before shipping. The marker is local database metadata, not part of player text exports.

## Add Players form

The Add Players scene is wired to `AddPlayersForm`. Save player reads the four input fields and two dropdowns, validates the complete entry and saves to the same local database used by Manage Members. Duplicate IDs do not overwrite existing entries. Power accepts full non-negative 64-bit integers, not abbreviated M/B values. Labyrint accepts non-negative 32-bit integers. On success, the text fields clear for another player; on failure, input remains and an inline message explains the issue.

Furnace dropdown labels FC1–FC13 save as integers 1–13. N/A saves as 0 and displays N/A; other levels display their number beside the existing FC caption. Schema migration preserves players and converts old FC labels, numeric text, and N/A. Legacy regular furnace levels 14–30 become 0 (below FC1). Unsupported legacy text aborts migration without modifying the database. Text transfer format remains version 1, using numeric furnace strings for compatibility.

## Numeric player IDs

IDs accept ASCII digits 0–9 only, with uniqueness enforced by the primary key. They remain text to preserve leading zeroes and avoid numeric overflow. The Add Players field uses a numeric keyboard and rejects non-digit typing/paste; save, update, import and SQLite triggers also enforce the rule. Schema version 4 replaces all existing player IDs once with random unique 10-digit IDs, preserving the other five fields and updating demo cleanup tracking. IDs do not change on subsequent opens. Old exports containing non-numeric IDs must be corrected before import.
