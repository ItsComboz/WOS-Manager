using UnityEngine;
using UnityEngine.SceneManagement;

public class MenuButtons : MonoBehaviour
{
    [SerializeField] private PlayerTransferPopup transferPopupPrefab;
    [SerializeField] private RemovePlayerPopup resetMembersPopupPrefab;

    public void ResetMembers()
    {
        RemovePlayerPopup.ShowReset(resetMembersPopupPrefab, this, () =>
        {
            using (var database = new SQLitedatabase())
                database.ResetMembers();
        });
    }

    public void ExportPlayers() => PlayerFileTransfer.Export(transferPopupPrefab);
    public void ImportPlayers() => PlayerFileTransfer.Import(transferPopupPrefab);

    public void BuffSharing()
    {
        SceneManager.LoadSceneAsync(1);
    }

    public void ManageMembers()
    {
        SceneManager.LoadSceneAsync(2);
    }

    public void ReturnButton()
    {
        SceneManager.LoadSceneAsync(0);
    }

    public void ReturnManagerButton()
    {
        SceneManager.LoadSceneAsync(2);
    }

    public void AddPlayers()
    {
        SceneManager.LoadSceneAsync(3);
    }
}
