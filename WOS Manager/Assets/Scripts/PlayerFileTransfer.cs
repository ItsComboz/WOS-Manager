using System;
using System.Collections;
using System.IO;
using UnityEngine;

/// <summary>One persistent, bounded transfer at a time; Java callbacks return on Unity's main thread.</summary>
public sealed class PlayerFileTransfer : MonoBehaviour
{
    private static PlayerFileTransfer active;
    private PlayerTransferPopup popup;
    private string requestID;
    private string stagedPath;
    private bool importing;
    private bool awaitingNative;
    private int exportedCount;

    public static void Export(PlayerTransferPopup prefab) { StartTransfer(prefab, false); }
    public static void Import(PlayerTransferPopup prefab) { StartTransfer(prefab, true); }

    private static void StartTransfer(PlayerTransferPopup prefab, bool import)
    {
        if (active != null) return;
        if (prefab == null) { Debug.LogError("Assign the Player Transfer Popup prefab on Main Menu."); return; }
        var host = new GameObject("PlayerTransfer-" + Guid.NewGuid().ToString("N"));
        DontDestroyOnLoad(host);
        active = host.AddComponent<PlayerFileTransfer>();
        active.importing = import;
        active.requestID = Guid.NewGuid().ToString("N");
        active.stagedPath = Path.Combine(Application.temporaryCachePath, "wos-transfer-" + active.requestID + ".txt");
        try
        {
            active.popup = PlayerTransferPopup.Open(prefab, host.transform, active.Finish);
            if (import) active.StartCoroutine(active.Execute());
            else
            {
                using (var db = new SQLitedatabase())
                    active.popup.AskExport(db.Count, () => active.StartCoroutine(active.Execute()));
            }
        }
        catch (Exception ex)
        {
            Debug.LogException(ex, active);
            if (active != null) active.DeleteStagingFile();
            active = null;
            Destroy(host);
        }
    }

    private IEnumerator Execute()
    {
        popup.Progress(importing ? "Import players" : "Export players", importing
            ? "Choose a player backup in the file picker. Matching IDs will be updated; other players stay."
            : "Preparing your backup for Downloads...");
        yield return null; // Render progress before serialization/database work.
        try
        {
            string filename = "WOS-players-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + requestID.Substring(0, 8) + ".txt";
            if (!importing)
            {
                using (var db = new SQLitedatabase())
                {
                    exportedCount = db.Count;
                    db.ExportToFile(stagedPath);
                }
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            awaitingNative = true;
            using (var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = unity.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var bridge = new AndroidJavaClass("com.wosmanager.transfer.PlayerTransferActivity"))
                bridge.CallStatic("launch", activity, gameObject.name, requestID, importing, stagedPath, filename);
#elif UNITY_EDITOR
            // Editor dialogs exercise the same portable file reader/writer without touching Android storage.
            if (importing)
            {
                string path = UnityEditor.EditorUtility.OpenFilePanel("Import WOS player backup", "", "");
                if (string.IsNullOrEmpty(path)) popup.Result("Import cancelled", "Your database has not changed.");
                else CompleteImport(path);
            }
            else
            {
                string path = UnityEditor.EditorUtility.SaveFilePanel("Export WOS players", "", filename, "txt");
                if (string.IsNullOrEmpty(path)) popup.Result("Export cancelled", "No backup was saved.");
                else { File.Copy(stagedPath, path, true); popup.Result("Export complete", exportedCount + " players saved to:\n" + path); }
            }
            DeleteStagingFile();
#else
            popup.Result("Not supported", "File transfer is available on Android and in the Unity Editor.");
            DeleteStagingFile();
#endif
        }
        catch (Exception ex) { awaitingNative = false; Fail(ex); }
    }

    [Serializable, UnityEngine.Scripting.Preserve]
    private sealed class NativeResult { public string requestID; public string status; public string message; }

    // Called by UnitySendMessage. Keep this method and Java entry point through IL2CPP/R8 stripping.
    [UnityEngine.Scripting.Preserve]
    public void OnNativeResult(string json)
    {
        if (!awaitingNative) return;
        try
        {
            var result = JsonUtility.FromJson<NativeResult>(json);
            if (result == null || result.requestID != requestID) return;
            awaitingNative = false;
            if (result.status == "cancel") popup.Result(importing ? "Import cancelled" : "Export cancelled", "Your database has not changed.");
            else if (result.status != "ok") popup.Result("Transfer failed", result.message ?? "Please try again.");
            else if (importing) CompleteImport(stagedPath);
            else popup.Result("Export complete", exportedCount + " players saved to:\n" + result.message + "\nCopy this text file to your other device to import it.");
        }
        catch (Exception ex) { awaitingNative = false; Fail(ex); }
        finally { if (!awaitingNative) DeleteStagingFile(); }
    }

    private void CompleteImport(string path)
    {
        int added, updated, count;
        using (var db = new SQLitedatabase())
        {
            int before = db.Count;
            count = db.ImportFromFile(path, PlayerImportMode.Merge); // NEVER replace all from Main Menu.
            added = db.Count - before;
            updated = count - added;
        }
        popup.Result("Import complete", added + " added, " + updated + " updated.\nOther players were kept.");
    }

    private void Fail(Exception ex)
    {
        Debug.LogException(ex, this);
        popup.Result(importing ? "Import failed" : "Export failed", ex.Message);
        DeleteStagingFile();
    }

    private void DeleteStagingFile()
    {
        try { if (File.Exists(stagedPath)) File.Delete(stagedPath); }
        catch (IOException ex) { Debug.LogWarning("Could not clean up transfer cache: " + ex.Message); }
        catch (UnauthorizedAccessException ex) { Debug.LogWarning("Could not clean up transfer cache: " + ex.Message); }
    }

    private void Finish() { DeleteStagingFile(); Destroy(gameObject); }
    private void OnDestroy() { if (active == this) active = null; }
}
