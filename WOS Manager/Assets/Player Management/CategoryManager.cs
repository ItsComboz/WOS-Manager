using UnityEngine;
using TMPro;

public class CategoryManager : MonoBehaviour
{
    [SerializeField] private GameObject playerPrefab;
    [SerializeField] private Transform playerContainer;

    public void AddPlayer(string playerName)
    {
        GameObject newPlayer = Instantiate(
            playerPrefab,
            playerContainer
        );

        newPlayer.GetComponentInChildren<TMP_Text>()
            .text = playerName;
    }
}