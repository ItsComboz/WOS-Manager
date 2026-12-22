# Local player database

**Before modifying storage, IDs or transfers, read the [permanent backup compatibility contract](PlayerTransferCompatibility.md).**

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
- Names and alliance ranks must be nonempty; their outer whitespace is trimmed. New/edited IDs require one or more ASCII digits and are never trimmed. Historical import/migration preserves IDs exactly, including leading zeroes. Power is a non-negative signed 64-bit integer. Labyrint is a non-negative 32-bit integer (default 0), stored with INTEGER affinity for numeric sorting. Furnace is an integer from 0 to 13: 0 displays N/A and 1–13 represent FC1–FC13. Ranks are text.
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

Database schema is version 5; transfer format remains version 1 with Labyrint represented as decimal text for compatibility. Existing numeric text values migrate to integers, and empty values become 0. Non-numeric legacy values are rejected without changing the database; correct those values using the previous version before upgrading. Future releases must add migrations / readers when changing their formats; newer unsupported versions are rejected rather than silently interpreted. Plain-text exports can be transferred even when the application identity or storage location changes.

## Verification

Run **Tools > WOS Manager > Check Player Database** in Unity. The [smoke check](./Editor/PlayerDatabaseSmokeCheck.cs) uses a uniquely named temporary database and deletes only its own files. It checks 150 entries, reopening, editing IDs, deletion, numeric Labyrint sorting and round-trips, Unicode and 64-bit power round-trips, merge/replace imports, duplicate rejection and unchanged data after rejected imports.

## Rank category UI

The Manage Members scene has one `CategoryManager` on **Player Database Categories**, with the Player Button prefab assigned. It discovers Category_R1 through Category_R5 (including collapsed containers), replaces authored mockup buttons at runtime, and creates database rows under each category's PlayerContainer. `PlayerButtonView` binds NAME, XYZ ID, Rank num, FC num, Power num and Lab num. Unsupported ranks are logged and not displayed.

Default sorting is Labyrint descending within each rank, with name and ID tie-breakers. The manager's Sort Mode also supports power descending and name ascending. Use `SetSortMode(int)` from a dropdown or `SetCustomSort(Comparison<PlayerEntry>)` for new sorts. Call `RefreshPlayers()` after database edits, deletions or imports; changes through other database connections are not automatically observed.

On the first play of this scene with an empty database, **Seed Test Players** creates 15 persisted demo entries (three per rank), with unique random 9-digit numeric IDs and randomized names/stats. A database marker prevents reseeding after deletion. While playing, use the CategoryManager component's **Remove Test Players** context-menu action to delete the tracked demo IDs and refresh the UI. Leave demo IDs unchanged if using this cleanup action. Disable Seed Test Players before shipping. The marker is local database metadata, not part of player text exports.

## Add Players form

The Add Players scene is wired to `AddPlayersForm`. Save player reads the four input fields and two dropdowns, validates the complete entry and saves to the same local database used by Manage Members. Duplicate IDs do not overwrite existing entries. Power accepts full non-negative 64-bit integers, not abbreviated M/B values. Labyrint accepts non-negative 32-bit integers. On success, the text fields clear for another player; on failure, input remains and a readable modal explains the issue. Tap anywhere on the screen to dismiss it.

Furnace dropdown labels FC1–FC13 save as integers 1–13. N/A saves as 0 and displays N/A; other levels display their number beside the existing FC caption. Schema migration preserves players and converts old FC labels, numeric text, and N/A. Legacy regular furnace levels 14–30 become 0 (below FC1). Unsupported legacy text aborts migration without modifying the database. Text transfer format remains version 1, using numeric furnace strings for compatibility.

## Player identity and exact-length validation

New and edited IDs must contain one or more ASCII digits (0-9), with uniqueness enforced by the primary key. They remain strings to preserve leading zeroes. The form uses a numeric keyboard and rejects empty or nonnumeric IDs on Save without truncating overlong pasted or historical IDs. Duplicate Add or Edit-to-existing-ID displays a dismissible error popup and does not overwrite the database.

Schema 5 preserves every existing ID and no longer performs the former schema-4 randomized-ID conversion. IDs already randomized by a previous version cannot automatically be reconstructed. Imports and migrations preserve historical IDs exactly, including older ten-digit IDs, using a legacy-ID allowlist for database-level validation. Correcting a historical ID during Edit is an explicit user action; the replacement can have any positive number of digits.

## Main Menu Android transfer

The Main Menu buttons are wired to [MenuButtons](MenuButtons.cs) and [PlayerFileTransfer](PlayerFileTransfer.cs). Export opens the editable [Player Transfer Popup prefab](../Player%20Management/Player%20Transfer%20Popup.prefab), asks for confirmation, then creates a uniquely named UTF-8 text backup in Android's public Downloads. Cancel creates no file. The result names the saved file.

Import uses the Android system document picker and always merges: new IDs are added, matching IDs receive the complete incoming record, and local-only players remain. Picker cancellation does not change anything. The Main Menu never calls ReplaceAll. Unity Editor provides desktop Open/Save dialogs for development.

Both export and import enforce the same 16 MiB UTF-8 limit. Every imported row is validated before an atomic database transaction; duplicate IDs inside one file and malformed exports are rejected. The version-1 reader keeps historical field names/types and explicit defaults. Unknown additive fields are ignored; unknown incompatible versions are rejected. See the [compatibility contract](PlayerTransferCompatibility.md) for evolution rules, historical fixtures, native integration and Android release checks.