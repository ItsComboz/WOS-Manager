using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public sealed class AddPlayersForm : MonoBehaviour
{
    public static string PlayerToEdit { get; set; }
    private string originalPlayerID;
    [SerializeField] private TMP_InputField playerNameField;
    [SerializeField] private TMP_InputField playerIDField;
    [SerializeField] private TMP_InputField playerPowerField;
    [SerializeField] private TMP_InputField playerLabyrintField;
    [SerializeField] private TMP_Dropdown rankOptions;
    [SerializeField] private TMP_Dropdown furnaceOptions;
    [SerializeField] private Button saveButton;
    [SerializeField] private RemovePlayerPopup errorPopupPrefab;
    private SQLitedatabase database;

    private void Awake()
    {
        playerPowerField.contentType = TMP_InputField.ContentType.IntegerNumber;
        playerLabyrintField.contentType = TMP_InputField.ContentType.IntegerNumber;
        // IDs remain text so leading zeroes are not lost.
        playerIDField.contentType = TMP_InputField.ContentType.Custom;
        playerIDField.characterValidation = TMP_InputField.CharacterValidation.None;
        playerIDField.keyboardType = TouchScreenKeyboardType.NumberPad;
        // Do not truncate overlong pasted/legacy IDs into a different player's identity.
        // Validate exact length on Save and show an explicit error instead.
        playerIDField.characterLimit = 0;
        playerIDField.onValidateInput = (text, index, character) =>
            character >= '0' && character <= '9' ? character : '\0';
        try
        {
            database = new SQLitedatabase();
            originalPlayerID = PlayerToEdit;
            PlayerToEdit = null;
            if (!string.IsNullOrEmpty(originalPlayerID))
            {
                PlayerEntry player = database.GetPlayer(originalPlayerID);
                if (player == null) throw new InvalidOperationException("The selected player no longer exists.");
                playerNameField.SetTextWithoutNotify(player.PlayerName);
                playerIDField.SetTextWithoutNotify(player.PlayerID);
                playerPowerField.SetTextWithoutNotify(player.TotalPower.ToString(CultureInfo.InvariantCulture));
                playerLabyrintField.SetTextWithoutNotify(player.Labyrint.ToString(CultureInfo.InvariantCulture));
                int rank = rankOptions.options.FindIndex(option => option.text.Trim() == player.AllianceRank);
                int furnace = furnaceOptions.options.FindIndex(option =>
                    SQLitedatabase.ParseFurnaceLevel(option.text) == player.FurnaceLevel);
                if (rank < 0 || furnace < 0) throw new InvalidOperationException("The form is missing the player's rank or furnace option.");
                rankOptions.SetValueWithoutNotify(rank);
                furnaceOptions.SetValueWithoutNotify(furnace);
                saveButton.GetComponentInChildren<TMP_Text>().text = "Save Changes";
            }
        }
        catch (Exception exception)
        {
            ShowErrorPopup("Could not open player database.\n" + exception.Message);
            saveButton.interactable = false;
            Debug.LogException(exception, this);
        }
    }

    public void SavePlayer()
    {
        if (database == null)
        {
            ShowErrorPopup("Could not save player: the database is unavailable.");
            return;
        }
        try
        {
            string name = playerNameField.text.Trim();
            string id = playerIDField.text;
            if (name.Length == 0) throw new ArgumentException("Enter a player name.");
            if (id.Length == 0) throw new ArgumentException("Enter a player ID.");
            SQLitedatabase.ValidatePlayerID(id);
            if (id != originalPlayerID && database.GetPlayer(id) != null)
                throw new ArgumentException("A player with this ID already exists in the database.");
            if (!long.TryParse(playerPowerField.text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long power))
                throw new ArgumentException("Total power must be a whole number from 0 to 9223372036854775807 (no M/B suffix).");
            if (!int.TryParse(playerLabyrintField.text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int labyrint))
                throw new ArgumentException("Labyrint must be a whole number from 0 to 2147483647.");
            string rank = rankOptions.options[rankOptions.value].text.Trim();
            if (rank != "R1" && rank != "R2" && rank != "R3" && rank != "R4" && rank != "R5")
                throw new ArgumentException("Select a rank from R1 to R5.");
            var player = new PlayerEntry
            {
                PlayerName = name, PlayerID = id, AllianceRank = rank,
                FurnaceLevel = SQLitedatabase.ParseFurnaceLevel(furnaceOptions.options[furnaceOptions.value].text),
                TotalPower = power, Labyrint = labyrint
            };
            if (string.IsNullOrEmpty(originalPlayerID))
                database.AddPlayer(player);
            else if (!database.UpdatePlayer(originalPlayerID, player))
                throw new ArgumentException("The player no longer exists.");
            playerNameField.SetTextWithoutNotify(string.Empty);
            playerIDField.SetTextWithoutNotify(string.Empty);
            playerPowerField.SetTextWithoutNotify(string.Empty);
            playerLabyrintField.SetTextWithoutNotify(string.Empty);
            playerNameField.ActivateInputField();
            SceneManager.LoadSceneAsync(2);
        }
        catch (ArgumentException exception) { ShowErrorPopup(exception.Message); }
        catch (FormatException exception) { ShowErrorPopup(exception.Message); }
        catch (Exception exception)
        {
            ShowErrorPopup("Could not save player. Please try again.");
            Debug.LogException(exception, this);
        }
    }

    private void ShowErrorPopup(string message)
    {
        if (errorPopupPrefab == null)
        {
            Debug.LogError("Assign the Remove Player Popup prefab to AddPlayersForm.", this);
            return;
        }
        RemovePlayerPopup.ShowError(errorPopupPrefab, this, message);
    }

    private void OnDestroy()
    {
        database?.Dispose();
    }
}
