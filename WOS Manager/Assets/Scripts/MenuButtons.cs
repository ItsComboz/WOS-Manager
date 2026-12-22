using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using TMPro;

// One instance per scene. Read Cancel before the EventSystem can dismiss the
// selected dropdown, so a single Back never also leaves the scene.
[DefaultExecutionOrder(-100)]
public class MenuButtons : MonoBehaviour
{
    private static AsyncOperation loading;
    private static float blockedUntil;
    private float nextBack;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetNavigation()
    {
        loading = null;
        blockedUntil = 0;
    }

    public static bool Blocked => loading != null || Time.unscaledTime < blockedUntil ||
        RemovePlayerPopup.IsOpen || PlayerTransferPopup.IsOpen;

    public static void SuppressRepeat() => blockedUntil = Time.unscaledTime + 0.25f;

    public static void Navigate(string scene)
    {
        if (Blocked) return;
        loading = SceneManager.LoadSceneAsync(scene);
        if (loading == null) return;
        loading.completed += _ =>
        {
            loading = null;
            SuppressRepeat();
        };
    }

    private void Update()
    {
        var events = EventSystem.current;
        if (events == null || !(events.currentInputModule is InputSystemUIInputModule module)
            || module.cancel?.action?.WasPressedThisFrame() != true) return;

        if (loading != null || Time.unscaledTime < nextBack) return;
        nextBack = Time.unscaledTime + 0.25f;
        if (RemovePlayerPopup.TryCancel() || PlayerTransferPopup.TryCancel() || Blocked) return;

        var selected = events.currentSelectedGameObject;
        if (selected != null && selected.TryGetComponent<TMP_InputField>(out var field) && field.isFocused)
        {
            field.DeactivateInputField();
            events.SetSelectedGameObject(null);
            return;
        }
        if (TouchScreenKeyboard.visible) return;
        foreach (var dropdown in FindObjectsByType<TMP_Dropdown>())
            if (dropdown.IsExpanded)
            {
                dropdown.Hide();
                return;
            }

        switch (gameObject.scene.name)
        {
            case "Add Players": ReturnManagerButton(); break;
            case "Buff Player Selection": BuffSharing(); break;
            case "Manage Members":
            case "Buff Sharing": ReturnButton(); break;
            case "Main Menu":
#if UNITY_ANDROID && !UNITY_EDITOR
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    activity.Call<bool>("moveTaskToBack", true);
#endif
                break;
        }
    }

    [SerializeField] private PlayerTransferPopup transferPopupPrefab;
    [SerializeField] private RemovePlayerPopup resetMembersPopupPrefab;

    public void ResetMembers()
    {
        if (Blocked) return;
        RemovePlayerPopup.ShowReset(resetMembersPopupPrefab, this, () =>
        {
            using (var database = new SQLitedatabase())
                database.ResetMembers();
        });
    }

    public void ExportPlayers() { if (!Blocked) PlayerFileTransfer.Export(transferPopupPrefab); }
    public void ImportPlayers() { if (!Blocked) PlayerFileTransfer.Import(transferPopupPrefab); }

    public void BuffSharing()
    {
        Navigate("Buff Sharing");
    }

    public void ManageMembers()
    {
        Navigate("Manage Members");
    }

    public void ReturnButton()
    {
        Navigate("Main Menu");
    }

    public void ReturnManagerButton()
    {
        Navigate("Manage Members");
    }

    public void AddPlayers()
    {
        Navigate("Add Players");
    }
}
