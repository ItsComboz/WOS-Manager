using System;
using System.IO;
using System.Threading.Tasks;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Play-mode interaction check using a disposable database, never live players.</summary>
public static class RemovePlayerPopupSmokeCheck
{
    [MenuItem("Tools/WOS Manager/Check Remove Player Popup (Play Mode)")]
    public static async void Run()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("Enter Play Mode, then run Check Remove Player Popup.");
            return;
        }
        if (UnityEngine.Object.FindAnyObjectByType<RemovePlayerPopup>() != null)
        {
            Debug.LogWarning("Close the existing confirmation popup before running this check.");
            return;
        }
        string name = "popup-check-" + Guid.NewGuid().ToString("N") + ".db3";
        string path = Path.Combine(Application.persistentDataPath, name);
        PlayerButtonView row = null;
        RemovePlayerPopup popup = null;
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<RemovePlayerPopup>("Assets/Player Management/Remove Player Popup.prefab");
            var errorPrefab = AssetDatabase.LoadAssetAtPath<RemovePlayerPopup>("Assets/Player Management/Player Error Popup.prefab");
            var rowPrefab = AssetDatabase.LoadAssetAtPath<PlayerButtonView>("Assets/Player Management/Player Button.prefab");
            Check(prefab != null && errorPrefab != null && rowPrefab != null, "Prefabs load");
            var errorTitle = errorPrefab.transform.Find("Safe Area/Panel Background/Title");
            Check(errorTitle != null && errorTitle.GetComponent<TMP_Text>().text == "Player Error",
                "Error prefab has its own title");
            var errorReferences = new SerializedObject(errorPrefab);
            Check(errorReferences.FindProperty("playerLabel").objectReferenceValue != null
                && errorReferences.FindProperty("playerIDLabel").objectReferenceValue != null
                && errorReferences.FindProperty("messageLabel").objectReferenceValue != null
                && errorReferences.FindProperty("removeButton").objectReferenceValue != null
                && errorReferences.FindProperty("cancelButton").objectReferenceValue != null,
                "Error prefab has all controller references assigned");
            Check(new SerializedObject(rowPrefab).FindProperty("removePlayerPopupPrefab").objectReferenceValue == prefab,
                "Player row references confirmation prefab");
            row = UnityEngine.Object.Instantiate(rowPrefab);
            row.Bind(new PlayerEntry { PlayerID = "900000009", PlayerName = "Popup check", AllianceRank = "R1" });
            using (var db = new SQLitedatabase(name))
            {
                db.AddPlayer(new PlayerEntry { PlayerID = row.PlayerID, PlayerName = "Popup check", AllianceRank = "R1" });
                int calls = 0;
                Func<bool> delete = () => { calls++; return db.RemovePlayer(row.PlayerID); };
                RemovePlayerPopup.Show(prefab, row, "<b>Literal name</b>", row.PlayerID, delete);
                popup = UnityEngine.Object.FindAnyObjectByType<RemovePlayerPopup>();
                Check(popup != null && db.Count == 1 && calls == 0, "Opening does not delete");
                RemovePlayerPopup.Show(prefab, row, "Second request", "other", delete);
                Check(UnityEngine.Object.FindObjectsByType<RemovePlayerPopup>().Length == 1, "Only one popup");
                ButtonFor(popup, "Cancel").onClick.Invoke();
                Check(db.Count == 1 && calls == 0, "Cancel preserves player");
                await Task.Yield();

                RemovePlayerPopup.Show(prefab, row, "Popup check", row.PlayerID, delete);
                popup = UnityEngine.Object.FindAnyObjectByType<RemovePlayerPopup>();
                var button = ButtonFor(popup, "Remove");
                button.onClick.Invoke();
                Check(db.Count == 1 && calls == 0, "Opening double tap cannot confirm");
                await Awaitable.WaitForSecondsAsync(0.35f);
                button.onClick.Invoke();
                button.onClick.Invoke();
                Check(db.Count == 0 && calls == 1, "Confirmation deletes exactly once even with repeated taps");
                await Task.Yield();

                RemovePlayerPopup.Show(prefab, row, "Changed player", row.PlayerID, () => false);
                popup = UnityEngine.Object.FindAnyObjectByType<RemovePlayerPopup>();
                await Awaitable.WaitForSecondsAsync(0.35f);
                ButtonFor(popup, "Remove").onClick.Invoke();
                Check(popup.gameObject.activeSelf && !ButtonFor(popup, "Remove").interactable,
                    "Stale target keeps dialog open and prevents retry");
                ButtonFor(popup, "Cancel").onClick.Invoke();
                await Task.Yield();

                RemovePlayerPopup.Show(prefab, row, "Popup check", row.PlayerID, delete);
                popup = UnityEngine.Object.FindAnyObjectByType<RemovePlayerPopup>();
                popup.OnCancel(new UnityEngine.EventSystems.BaseEventData(UnityEngine.EventSystems.EventSystem.current));
                Check(!popup.gameObject.activeSelf && calls == 1, "Back/cancel event never confirms");
                RemovePlayerPopup.ShowError(errorPrefab, row, "Enter a valid player ID.");
                popup = UnityEngine.Object.FindAnyObjectByType<RemovePlayerPopup>();
                Check(popup != null && !ButtonFor(popup, "Remove", true).gameObject.activeSelf
                    && !ButtonFor(popup, "Cancel", true).gameObject.activeSelf, "Error popup hides confirmation actions");
                var pointer = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
                var panelBackground = popup.transform.Find("Safe Area/Panel Background");
                Check(panelBackground != null && UnityEngine.EventSystems.ExecuteEvents.ExecuteHierarchy(
                    panelBackground.gameObject, pointer, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler),
                    "Tapping the error panel dismisses it");
                Check(!popup.gameObject.activeSelf, "Error dismissal never deletes a player");
                await Task.Yield();
                popup = null;
                RemovePlayerPopup.ShowError(errorPrefab, row, "Enter a valid player ID.");
                popup = UnityEngine.Object.FindAnyObjectByType<RemovePlayerPopup>();
                var backdrop = popup.transform.Find("Backdrop");
                Check(backdrop != null && UnityEngine.EventSystems.ExecuteEvents.ExecuteHierarchy(
                    backdrop.gameObject, new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current),
                    UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler), "Tapping the backdrop dismisses the error");
                Check(!popup.gameObject.activeSelf, "Backdrop dismissal leaves the popup closed");
                await Task.Yield();
                popup = null;
            }
            Debug.Log("Remove-player popup checks passed: wiring, open, cancel, duplicate dialog, confirm once, stale target, back and tap-to-dismiss errors.");
        }
        catch (Exception exception) { Debug.LogException(exception); }
        finally
        {
            if (popup != null) UnityEngine.Object.Destroy(popup.gameObject);
            if (row != null) UnityEngine.Object.Destroy(row.gameObject);
            foreach (string suffix in new[] { "", "-journal", "-wal", "-shm" })
                if (File.Exists(path + suffix)) File.Delete(path + suffix);
        }
    }

    private static Button ButtonFor(RemovePlayerPopup popup, string name, bool includeInactive = false)
    {
        foreach (var button in popup.GetComponentsInChildren<Button>(includeInactive))
            if (button.name == name) return button;
        throw new Exception("Missing popup button: " + name);
    }

    private static void Check(bool success, string description)
    {
        if (!success) throw new Exception("Popup check failed: " + description);
    }
}
