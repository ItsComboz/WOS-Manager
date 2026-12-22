# Player backup compatibility — required for future edits

Before changing player storage, import/export, ID validation, or player fields, read
[PlayerTransferCompatibility.md](PlayerTransferCompatibility.md).

- Export format versions and SQLite schema versions are independent.
- Keep the version-1 reader and its original field names/types. Add version-specific readers instead of replacing old readers.
- Never regenerate, truncate, pad, trim, or numerically convert stored/imported player IDs. They are the authoritative identity, including leading zeroes.
- Main Menu import merges by exact ID: incoming entries overwrite matching IDs; unrelated local players stay.
- New/edited players require one or more ASCII digits, with no fixed length. Legacy import/migration preserves historical IDs, even when they do not meet that rule.
- Keep historical fixture files unchanged. Add fixtures when the format evolves; never rewrite them just to satisfy tests.
- Run the database smoke check after changes. Include migration, old-file import, re-export, and merge checks when adding/removing/changing fields.
- Do not replace Android public Downloads export with app-private storage. Import uses the Android system document picker and content URIs.
