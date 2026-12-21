# Remove-player confirmation

The [Player Button prefab](Player%20Button.prefab) opens [Remove Player Popup](Remove%20Player%20Popup.prefab) above the current scene. No scene change or scene edits are needed. Only **Remove** runs the database operation. **Cancel**, Android Back/Escape, or losing the source row dismisses it without deleting anything. Tapping the dimmed backdrop does nothing.

## Change the artwork in Unity

1. Open **Remove Player Popup** in Prefab Mode.
2. Select **Safe Area > Panel Background** and assign your sprite to **Image > Source Image**.
3. Select its **Remove** and **Cancel** children and replace their **Image > Source Image** independently.
4. For full-color artwork, set the Image color to white to avoid tinting. The defaults use the existing player-row green and red colors.
5. Import images as **Sprite (2D and UI)**. Use **Sliced** with Sprite Editor borders for stretchable artwork, or **Simple** for unsliced images. Do not use Set Native Size: the authored sizes provide generous touch targets.
6. Edit the child **Label** text/colors as needed. If your artwork includes text, disable the Label object, not the Button.

Keep the Button components, their Target Graphic references, Image raycast targets, and the popup controller references intact. The click listeners are connected by script; no On Click entries are required. The backdrop must remain enabled to prevent touches reaching the player list. Button navigation is confined to the two actions, with Cancel initially selected.

The popup uses its own overlay Canvas, 72-unit-high stacked actions, and a safe-area container. The card fits within available portrait/landscape space and responds to orientation changes. Player names are plain text and long names are ellipsized; the ID remains part of the confirmation text. Database failures keep the popup visible with an error message and Cancel available.

The [Player Error Popup prefab](Player%20Error%20Popup.prefab) is a duplicate with its own **Player Error** heading. Add Players uses it for validation and save errors; the action buttons and player ID are hidden, and tapping anywhere on the popup or dimmed backdrop dismisses it without changing the database. Its panel and text positions are authored in that prefab and are not reset by the error-mode code.

## Verify

In Play Mode, use **Tools > WOS Manager > Check Remove Player Popup (Play Mode)**. This checks prefab wiring, opening/canceling without deletion, duplicate-dialog prevention, exactly-once confirmation, stale targets, Back cancellation and error-popup tap dismissal against a disposable database.

Also preview Manage Members on small portrait, landscape and notched devices in Unity's Device Simulator. Confirm that background controls cannot be touched, the selected player's identity is readable, and swapping each sprite leaves both buttons functional. The existing **Check Player Database** command remains available for database CRUD checks.
