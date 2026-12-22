using System;
using System.Collections.Generic;
using UnityEngine;

public enum PlayerSortMode { LabyrintDescending, PowerDescending, NameAscending }

/// <summary>One manager per player-management scene. Reload after database edits/imports.</summary>
public class CategoryManager : MonoBehaviour
{
    [SerializeField] private GameObject playerPrefab;
    [SerializeField] private PlayerSortMode sortMode = PlayerSortMode.LabyrintDescending;
    [SerializeField] private bool seedTestPlayers = true;
    [SerializeField] private bool selectForBuff;
    [SerializeField] private UnityEngine.UI.Button buffHistoryPrefab;
    private readonly Dictionary<string, Transform> containers = new Dictionary<string, Transform>();
    private readonly List<GameObject> rows = new List<GameObject>();
    private SQLitedatabase database;
    private Comparison<PlayerEntry> customComparison;

    private void Start()
    {
        try
        {
            if (playerPrefab == null) throw new InvalidOperationException("Assign the Player Button prefab.");
            // Include inactive children so collapsed categories are populated too.
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                foreach (Transform item in root.GetComponentsInChildren<Transform>(true))
                    for (int rank = 1; rank <= 5; rank++)
                        if (item.name == "Category_R" + rank)
                        {
                            Transform container = item.Find("PlayerContainer");
                            if (container == null) throw new InvalidOperationException(item.name + " has no PlayerContainer child.");
                            containers.Add("R" + rank, container);
                        }
            if (containers.Count != 5) throw new InvalidOperationException("Expected exactly one Category_R1 through Category_R5 in this scene.");
            database = new SQLitedatabase();
            if (seedTestPlayers) database.SeedTestPlayersOnce();
            // Hide authored mockups only; keep non-player children and category controls.
            foreach (Transform container in containers.Values)
                foreach (PlayerButtonView placeholder in container.GetComponentsInChildren<PlayerButtonView>(true))
                {
                    placeholder.gameObject.SetActive(false);
                    Destroy(placeholder.gameObject);
                }
            RefreshPlayers();
        }
        catch (Exception exception) { Debug.LogException(exception, this); }
    }

    public void RefreshPlayers()
    {
        if (database == null) return;
        List<PlayerEntry> players = database.GetAllPlayers();
        if (selectForBuff)
        {
            var taken = BuffSharing.OtherSelectedIds(database);
            players.RemoveAll(player => taken.Contains(player.PlayerID));
        }
        players.Sort(customComparison ?? ComparePlayers);
        foreach (GameObject row in rows)
            if (row != null) { row.SetActive(false); Destroy(row); }
        rows.Clear();
        foreach (PlayerEntry player in players)
        {
            string rank = player.AllianceRank.Trim().ToUpperInvariant();
            if (!containers.TryGetValue(rank, out Transform container))
            {
                Debug.LogWarning("Player " + player.PlayerID + " has unsupported rank " + player.AllianceRank, this);
                continue;
            }
            GameObject row = Instantiate(playerPrefab, container, false);
            rows.Add(row);
            // The authored prefab has a large negative Z offset; UI rows belong on the canvas plane.
            Vector3 position = row.transform.localPosition;
            position.z = 0;
            row.transform.localPosition = position;
            row.GetComponent<PlayerButtonView>().Bind(player);
            if (selectForBuff)
            {
                var button = row.transform.Find("Player Header").GetComponent<UnityEngine.UI.Button>();
                button.onClick = new UnityEngine.UI.Button.ButtonClickedEvent();
                button.onClick.AddListener(() => BuffSharing.Choose(database, player.PlayerID));
                var history = Instantiate(buffHistoryPrefab, row.transform, false);
                history.onClick.AddListener(() => BuffSharing.Choose(database, player.PlayerID));
                string weeks = BuffSharing.FormatWeekCount(player, SQLitedatabase.CurrentWeek);
                history.GetComponentInChildren<TMPro.TMP_Text>(true).text = player.LastBuffWeek == 0
                    ? "Last received buffs: N/A"
                    : $"Last received buffs: {weeks} weeks ago";
            }
            row.transform.SetAsLastSibling();
            row.SetActive(true);
        }
    }

    public void SetSortMode(int mode)
    {
        if (!Enum.IsDefined(typeof(PlayerSortMode), mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        sortMode = (PlayerSortMode)mode;
        customComparison = null;
        RefreshPlayers();
    }

    /// <summary>Future sorting can supply a comparison without changing category routing.</summary>
    public void SetCustomSort(Comparison<PlayerEntry> comparison)
    {
        customComparison = comparison ?? throw new ArgumentNullException(nameof(comparison));
        RefreshPlayers();
    }

    private int ComparePlayers(PlayerEntry a, PlayerEntry b)
    {
        int result;
        switch (sortMode)
        {
            case PlayerSortMode.PowerDescending: result = b.TotalPower.CompareTo(a.TotalPower); break;
            case PlayerSortMode.NameAscending: result = StringComparer.OrdinalIgnoreCase.Compare(a.PlayerName, b.PlayerName); break;
            default: result = b.Labyrint.CompareTo(a.Labyrint); break;
        }
        if (result == 0) result = StringComparer.OrdinalIgnoreCase.Compare(a.PlayerName, b.PlayerName);
        return result != 0 ? result : StringComparer.Ordinal.Compare(a.PlayerID, b.PlayerID);
    }

    [ContextMenu("Remove Test Players")]
    public void RemoveTestPlayers()
    {
        if (database == null) return;
        database.RemoveTestPlayers();
        RefreshPlayers();
    }

    private void OnDestroy() { database?.Dispose(); }
}
