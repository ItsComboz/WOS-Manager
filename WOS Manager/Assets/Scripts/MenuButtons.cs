using UnityEngine;
using UnityEngine.SceneManagement;

public class MenuButtons : MonoBehaviour
{
    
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
