using System;
using System.IO;
using System.Threading.Tasks;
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
            var rowPrefab = AssetDatabase.LoadAssetAtPath<PlayerButtonView>("Assets/Player Management/Player Button.prefab");
            Check(prefab != null && rowPrefab != null, "Prefabs load");
            Check(new SerializedObject(rowPrefab).FindProperty("removePlayerPopupPrefab").objectReferenceValue == prefab,
                "Player row references confirmation prefab");
            row = UnityEngine.Object.Instantiate(rowPrefab);
            row.Bind(new PlayerEntry { PlayerID = "9000000009", PlayerName = "Popup check", AllianceRank = "R1" });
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
                button.onClick.Invoke();
                Check(db.Count == 0 && calls == 1, "Confirmation deletes exactly once even with repeated taps");
                await Task.Yield();

                RemovePlayerPopup.Show(prefab, row, "Changed player", row.PlayerID, () => false);
                popup = UnityEngine.Object.FindAnyObjectByType<RemovePlayerPopup>();
                ButtonFor(popup, "Remove").onClick.Invoke();
                Check(popup.gameObject.activeSelf && !ButtonFor(popup, "Remove").interactable,
                    "Stale target keeps dialog open and prevents retry");
                ButtonFor(popup, "Cancel").onClick.Invoke();
                await Task.Yield();

                RemovePlayerPopup.Show(prefab, row, "Popup check", row.PlayerID, delete);
                popup = UnityEngine.Object.FindAnyObjectByType<RemovePlayerPopup>();
                popup.OnCancel(new UnityEngine.EventSystems.BaseEventData(UnityEngine.EventSystems.EventSystem.current));
                Check(!popup.gameObject.activeSelf && calls == 1, "Back/cancel event never confirms");
            }
            Debug.Log("Remove-player popup checks passed: wiring, open, cancel, duplicate dialog, confirm once, stale target and back.");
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

    private static Button ButtonFor(RemovePlayerPopup popup, string name)
    {
        foreach (var button in popup.GetComponentsInChildren<Button>())
            if (button.name == name) return button;
        throw new Exception("Missing popup button: " + name);
    }

    private static void Check(bool success, string description)
    {
        if (!success) throw new Exception("Popup check failed: " + description);
    }
}
