using System;
using System.Globalization;
using System.Collections;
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
    [SerializeField] private TMP_Text statusText;
    private SQLitedatabase database;
    private GameObject errorFlashOverlay;
    private Coroutine errorFlashRoutine;

    private void Awake()
    {
        if (statusText == null)
        {
            var statusObject = new GameObject("Save Status", typeof(RectTransform));
            statusObject.transform.SetParent(transform, false);
            statusText = statusObject.AddComponent<TextMeshProUGUI>();
            statusText.font = saveButton.GetComponentInChildren<TMP_Text>().font;
            statusText.fontSize = 28;
            statusText.alignment = TextAlignmentOptions.Center;
            statusText.raycastTarget = false;
            statusText.richText = false;
            var rect = statusText.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0, -690);
            rect.sizeDelta = new Vector2(850, 100);
        }
        playerPowerField.contentType = TMP_InputField.ContentType.IntegerNumber;
        playerLabyrintField.contentType = TMP_InputField.ContentType.IntegerNumber;
        // IDs remain text so leading zeroes are not lost.
        playerIDField.contentType = TMP_InputField.ContentType.Custom;
        playerIDField.characterValidation = TMP_InputField.CharacterValidation.None;
        playerIDField.keyboardType = TouchScreenKeyboardType.NumberPad;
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
                ShowStatus("Editing " + player.PlayerName, false);
            }
        }
        catch (Exception exception)
        {
            ShowStatus("Could not open player database. " + exception.Message, true);
            saveButton.interactable = false;
            Debug.LogException(exception, this);
        }
    }

    public void SavePlayer()
    {
        if (database == null)
        {
            ShowStatus("Could not save player: database is unavailable.", true);
            return;
        }
        try
        {
            string name = playerNameField.text.Trim();
            string id = playerIDField.text.Trim();
            if (name.Length == 0) throw new ArgumentException("Enter a player name.");
            if (id.Length == 0) throw new ArgumentException("Enter a player ID.");
            SQLitedatabase.ValidatePlayerID(id);
            if (!long.TryParse(playerPowerField.text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long power))
                throw new ArgumentException("Total power must be a whole number from 0 to 9223372036854775807 (no M/B suffix).");
            if (!int.TryParse(playerLabyrintField.text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int labyrint))
                throw new ArgumentException("Labyrint must be a whole number from 0 to 2147483647.");
            string rank = rankOptions.options[rankOptions.value].text.Trim();
            if (rank != "R1" && rank != "R2" && rank != "R3" && rank != "R4" && rank != "R5")
                throw new ArgumentException("Select a rank from R1 to R5.");
            if (id != originalPlayerID && database.GetPlayer(id) != null)
                throw new ArgumentException("A player with this ID already exists.");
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
            ShowStatus("Saved " + name + ". You can add another player.", false);
            playerNameField.ActivateInputField();
            SceneManager.LoadSceneAsync(2);
        }
        catch (ArgumentException exception) { ShowStatus(exception.Message, true); }
        catch (FormatException exception) { ShowStatus(exception.Message, true); }
        catch (Exception exception)
        {
            ShowStatus("Could not save player.", true);
            Debug.LogException(exception, this);
        }
    }

    private void ShowStatus(string message, bool error)
    {
        statusText.text = message;
        statusText.color = error ? new Color(0.75f, 0.08f, 0.08f) : new Color(0.05f, 0.4f, 0.1f);
        if (error && isActiveAndEnabled)
        {
            if (errorFlashRoutine != null) StopCoroutine(errorFlashRoutine);
            errorFlashRoutine = StartCoroutine(FlashSaveError());
        }
    }

    private IEnumerator FlashSaveError()
    {
        if (errorFlashOverlay == null)
        {
            // Cover the full screen rather than just the form's bounds.
            errorFlashOverlay = new GameObject("Save Error Flash", typeof(Canvas));
            var canvas = errorFlashOverlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            var tint = new GameObject("Red Tint", typeof(RectTransform), typeof(Image));
            tint.transform.SetParent(errorFlashOverlay.transform, false);
            var rect = (RectTransform)tint.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = tint.GetComponent<Image>();
            image.color = new Color(1f, 0f, 0f, 0.25f);
            image.raycastTarget = false;
        }
        errorFlashOverlay.SetActive(true);
        yield return new WaitForSecondsRealtime(0.2f);
        errorFlashOverlay.SetActive(false);
        errorFlashRoutine = null;
    }

    private void OnDisable()
    {
        if (errorFlashRoutine != null) StopCoroutine(errorFlashRoutine);
        errorFlashRoutine = null;
        if (errorFlashOverlay != null) errorFlashOverlay.SetActive(false);
    }

    private void OnDestroy()
    {
        database?.Dispose();
        if (errorFlashOverlay != null) Destroy(errorFlashOverlay);
    }
}
