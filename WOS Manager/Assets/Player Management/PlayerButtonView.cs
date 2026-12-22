using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Binds the six named value labels, leaving static captions unchanged.</summary>
public sealed class PlayerButtonView : MonoBehaviour
{
    public string PlayerID { get; private set; }
    [SerializeField] private RemovePlayerPopup removePlayerPopupPrefab;
    private string playerName;

    private void Awake()
    {
        // Search direct children: the authored panel name contains a slash,
        // so Transform.Find would interpret it as a hierarchy path.
        foreach (Transform child in transform)
        {
            if (child.name != "Edit/Remove") continue;
            child.Find("Edit").GetComponent<Button>().onClick.AddListener(EditPlayer);
            child.Find("Remove").GetComponent<Button>().onClick.AddListener(RemovePlayer);
        }
    }

    private void EditPlayer()
    {
        if (MenuButtons.Blocked || string.IsNullOrEmpty(PlayerID)) return;
        AddPlayersForm.PlayerToEdit = PlayerID;
        MenuButtons.Navigate("Add Players");
    }

    private void RemovePlayer()
    {
        if (MenuButtons.Blocked || string.IsNullOrEmpty(PlayerID)) return;
        if (removePlayerPopupPrefab == null)
        {
            Debug.LogError("Assign the Remove Player Popup prefab before removing players.", this);
            return;
        }
        string requestedID = PlayerID;
        RemovePlayerPopup.Show(removePlayerPopupPrefab, this, playerName, requestedID, () =>
        {
            // A refresh/rebind must never delete a different player than the one confirmed.
            if (this == null || !isActiveAndEnabled || PlayerID != requestedID) return false;
            using (var database = new SQLitedatabase())
                database.RemovePlayer(requestedID);
            gameObject.SetActive(false);
            Destroy(gameObject);
            return true;
        });
    }

    public void Bind(PlayerEntry player)
    {
        if (player == null) throw new ArgumentNullException(nameof(player));
        PlayerID = player.PlayerID;
        playerName = player.PlayerName;
        SetLabel("NAME", player.PlayerName);
        SetLabel("XYZ ID", player.PlayerID);
        SetLabel("Rank num", player.AllianceRank);
        SetLabel("FC num", player.FurnaceLevel == 0 ? "N/A" : player.FurnaceLevel.ToString(CultureInfo.InvariantCulture));
        SetLabel("Power num", FormatPower(player.TotalPower));
        SetLabel("Lab num", player.Labyrint.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Display only: three significant digits, with midpoint values rounded up.</summary>
    public static string FormatPower(long power)
    {
        if (power < 0) throw new ArgumentOutOfRangeException(nameof(power));
        if (power < 1000000)
            return power.ToString("N0", CultureInfo.InvariantCulture).Replace(',', ' ');

        bool billions = power >= 1000000000;
        decimal value = power / (billions ? 1000000000m : 1000000m);
        decimal step = 0.01m;
        for (decimal magnitude = value; magnitude >= 10m; magnitude /= 10m)
            step *= 10m;
        value = Math.Round(value / step, 0, MidpointRounding.AwayFromZero) * step;
        // Rounding 999.5M must promote to 1B, not display 1000M.
        if (!billions && value >= 1000m)
        {
            value /= 1000m;
            billions = true;
        }
        return value.ToString("0.##", CultureInfo.InvariantCulture) + (billions ? "B" : "M");
    }

    private void SetLabel(string labelName, string value)
    {
        foreach (TMP_Text label in GetComponentsInChildren<TMP_Text>(true))
            if (label.name == labelName)
            {
                label.richText = false;
                label.text = value;
                return;
            }
        throw new InvalidOperationException("Player Button is missing TMP label: " + labelName);
    }
}
