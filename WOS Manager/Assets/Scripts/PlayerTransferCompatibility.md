# Permanent player backup contract

This document is a maintenance requirement for humans and AI agents, not merely a description of the current UI.

## Stable portable format

Backups are UTF-8 JSON text with a `.txt` extension, `format: "wos-manager-players"`, `version: 1`, and a `players` array. The wire version is independent of SQLite's `PRAGMA user_version` (currently 6). Never export SQLite files as the portable backup format.

Version 1 has these **case-sensitive string fields**, even for numbers:

| Field | Contract | Missing-field behavior |
| --- | --- | --- |
| `playerID` | Exact authoritative identity; preserve leading zeroes | Reject |
| `playerName` | Nonempty player name | Reject |
| `allianceRank` | Text rank | `R1` |
| `furnaceLevel` | Numeric text, legacy `FC1`–`FC13`, `N/A`; original regular levels 14–30 map to N/A | `0` |
| `totalPower` | Nonnegative 64-bit decimal text, never floating point | `0` |
| `labyrint` | Nonnegative 32-bit decimal text; original empty progress maps to 0 | `0` |
| `lastBuffWeek` | Continuous local Monday week number, week 1 starts 0001-01-01. Zero means unknown. Pending slots stay local. | `0` |

IDs are not numbers internally. `001234567` is not `1234567`. Do not trim/pad/truncate/reassign IDs or match by name. Current Add/Edit operations require exactly nine ASCII digits. Historical imports and database migrations deliberately preserve older identities (including the ten-digit IDs previous releases generated). A user editing one of these rows must explicitly supply the correct nine-digit game ID. Previously randomized identities cannot be reconstructed automatically.

Unknown additive fields are ignored. They are **not preserved on re-export by this release**; do not use an older app as a lossless editor for future-only fields. Unknown incompatible format versions fail clearly before modifying the database. A future release must retain every older reader and add a new version-specific adapter when required; do not merely change the version check to accept everything.

## Rules when adding, removing, or changing features

1. Keep `ReadV1` available permanently. Preserve its field meanings and historical conversions. Do not couple historical validation to a new UI-only restriction.
2. Keep the existing wire keys/types when adding compatible optional fields. Define explicit defaults for files that predate each addition. If semantics/types change incompatibly, add a new reader/writer version and migrate the old DTO to the current model.
3. Removing a UI feature does not authorize deleting its historical reader or reinterpreting its old values. Preserve historical fields in storage or an explicit archival mapping when round-trip retention matters. Document any intentionally unused values.
4. Database migrations must be transactional and preserve player identities. Never repeat the former schema-4 randomized-ID migration. Schema 5 does not remap any IDs.
5. Commit immutable historical exports as regression fixtures. Never regenerate old fixtures using the current exporter. Test old fixtures against the newest importer, then re-export and import again.
6. Keep imports atomic. Fully parse, validate and reject ambiguous duplicate IDs before starting writes. Any database write failure must roll back the entire import.

## Import behavior

The Main Menu always uses **Merge**: new unique IDs are inserted, matching IDs receive the incoming record's data, and local-only IDs remain. Importing the same file twice does not add duplicates. Two rows with the same ID *inside one file* are rejected as ambiguous; there is no silent ordering-dependent winner. Duplicate JSON property names are rejected too.

Missing optional fields use the defaults above, including when overwriting an existing row; import is record replacement, not a partial-field patch. Empty arrays are valid and do nothing in Merge mode. ReplaceAll remains a separate service API for explicit callers/tests; it is not exposed by the Main Menu.

The 16 MiB UTF-8 limit and JSON depth limit are deliberate mobile memory protections. Export enforces the same byte limit so it cannot produce an unreadable backup. Raise these limits together, or introduce a bounded streaming reader/writer, if larger databases require it. No import is applied from partial or invalid data.

## Android integration

The export confirmation uses the editable [Player Transfer Popup prefab](../Player%20Management/Player%20Transfer%20Popup.prefab). It has a green Export action and red Cancel action, then progress/result states. Changing the standard Image sprites only changes visuals. Its Canvas blocks background touches, respects safe areas, and disables repeated submissions. The existing remove-player popup is unchanged.

After confirmation, export writes a uniquely named `WOS-players-<UTC timestamp>-<suffix>.txt` directly into public Downloads, not `Application.persistentDataPath` or an app-private download directory. Android 10+ uses `MediaStore.Downloads`, with pending publication until the write finishes and cleanup on failure. Android 8/9 requests legacy write permission only when exporting. It never silently falls back to private storage. These paths follow [Android shared-storage guidance](https://developer.android.com/training/data-storage/shared/media).

Import opens `ACTION_OPEN_DOCUMENT`, accepts document-provider content URIs rather than guessing filesystem paths, copies the selected stream to a bounded temporary file, and imports only after the stream closes successfully. File-picker cancellation does not mutate the database. Access follows [Android's Storage Access Framework](https://developer.android.com/training/data-storage/shared/documents-files). Broad storage permission is not required for import. File contents, not extension or MIME type, determine validity.

The native bridge lives in [PlayerTransferActivity.java](../Plugins/Android/PlayerTransferActivity.java), and its non-exported Activity/legacy permission are merged from [the Android library manifest](../Plugins/Android/WosTransfer.androidlib/AndroidManifest.xml). The Java source compiles in Unity's Android module. JNI/UnitySendMessage entry points are preserved by [proguard-user.txt](../Plugins/Android/proguard-user.txt) and C# Preserve attributes. Keep custom Proguard enabled if changing build settings. File I/O runs on a native worker thread; SQLite imports run on Unity's main thread. A persistent transfer host retains callbacks while Android temporarily pauses Unity. Process termination can interrupt a transfer; the app does not automatically retry database imports or exports after restart.

Unity Editor uses desktop Open/Save dialogs for functional testing; this does not verify Android permissions, providers, or Downloads visibility.

## Release checks

- Run **Tools > WOS Manager > Check Player Database**. It uses disposable databases and the frozen [original V1](Editor/Fixtures/players-v1-original.txt) and [minimal V1](Editor/Fixtures/players-v1-minimal.txt) fixtures.
- On Android 8/9: export, deny permission, retry/grant permission, and check public Downloads.
- On Android 10+: export without broad permission; verify the text file in Files > Downloads, including after app reinstall. Copy it to another device and import it.
- Cancel export and cancel the native picker: verify no player changes.
- Import new + existing IDs: verify additions, complete incoming overwrite, and retention of local-only IDs. Import twice: verify no duplicates.
- Try invalid JSON, duplicate IDs, numeric (not string) IDs, oversized files, cloud-provider errors, and unknown versions: verify no partial database changes.
- Check nine-digit IDs with leading zeroes, 8/10 digits, letters, duplicate Add, and Edit changing to an existing ID. Duplicate Add/Edit must not overwrite data.
- Test rotation/notches, Android Back, repeated taps, low storage, and a release IL2CPP/minified build on device.
