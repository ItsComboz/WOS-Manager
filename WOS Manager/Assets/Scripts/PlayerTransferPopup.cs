using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Reusable confirmation/progress/result popup. Image artwork stays editable in the prefab.</summary>
public sealed class PlayerTransferPopup : MonoBehaviour, ICancelHandler
{
    [SerializeField] private RectTransform safeArea;
    [SerializeField] private RectTransform panel;
    [SerializeField] private TMP_Text title;
    [SerializeField] private TMP_Text detail;
    [SerializeField] private TMP_Text message;
    [SerializeField] private Button confirmButton;
    [SerializeField] private Button cancelButton;
    [SerializeField] private TMP_Text confirmLabel;
    [SerializeField] private TMP_Text cancelLabel;
    private Action confirm;
    private static PlayerTransferPopup activePopup;
    private float confirmAfter;
    private Action dismissed;
    private bool busy;
    private bool closed;
    private GameObject previousSelection;
    private Rect lastSafeArea;
    private Vector2 lastScreenSize;

    public static bool IsOpen => activePopup != null;
    public static bool TryCancel()
    {
        if (!IsOpen) return false;
        // A busy native transfer owns Back until it returns a result.
        activePopup.Close();
        return true;
    }

    private void OnDisable()
    {
        if (activePopup == this) activePopup = null;
    }

    public static PlayerTransferPopup Open(PlayerTransferPopup prefab, Transform parent, Action dismissed)
    {
        var popup = Instantiate(prefab, parent, false);
        activePopup = popup;
        popup.dismissed = dismissed;
        popup.previousSelection = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        popup.Fit();
        return popup;
    }

    private void Awake()
    {
        confirmButton.onClick.AddListener(() =>
        {
            if (busy || closed || confirm == null || Time.unscaledTime < confirmAfter) return;
            var action = confirm;
            confirm = null; // A second tap can never start another export.
            busy = true;
            confirmButton.interactable = false;
            cancelButton.interactable = false;
            action();
        });
        cancelButton.onClick.AddListener(Close);
        title.richText = detail.richText = message.richText = false;
    }

    public void AskExport(int count, Action action)
    {
        confirmAfter = Time.unscaledTime + 0.3f;
        confirmButton.interactable = false;
        title.text = "Export players?";
        detail.text = count + (count == 1 ? " player" : " players");
        message.text = "Save a portable text backup. Your database will not change.";
        confirmLabel.text = "Export";
        cancelLabel.text = "Cancel";
        confirm = action;
        cancelButton.Select();
    }

    public void Progress(string heading, string text)
    {
        busy = true;
        confirm = null;
        title.text = heading;
        detail.text = "Please wait";
        message.text = text;
        confirmButton.gameObject.SetActive(false);
        cancelButton.interactable = false;
        cancelLabel.text = "Working...";
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    public void Result(string heading, string text)
    {
        busy = false;
        confirm = null;
        title.text = heading;
        detail.text = string.Empty;
        message.text = text;
        // Give longer file locations and import errors the middle of the card.
        message.rectTransform.anchoredPosition = new Vector2(0, 25);
        message.rectTransform.sizeDelta = new Vector2(480, 210);
        confirmButton.gameObject.SetActive(false);
        cancelButton.interactable = true;
        cancelLabel.text = "Close";
        var navigation = cancelButton.navigation;
        navigation.mode = Navigation.Mode.None;
        cancelButton.navigation = navigation;
        cancelButton.Select();
    }

    private void Update()
    {
        if (confirm != null && !confirmButton.interactable && Time.unscaledTime >= confirmAfter)
            confirmButton.interactable = true;
        if (lastSafeArea != Screen.safeArea || lastScreenSize != new Vector2(Screen.width, Screen.height)) Fit();
    }

    private void Fit()
    {
        if (Screen.width <= 0 || Screen.height <= 0) return;
        lastSafeArea = Screen.safeArea;
        lastScreenSize = new Vector2(Screen.width, Screen.height);
        safeArea.anchorMin = new Vector2(lastSafeArea.xMin / Screen.width, lastSafeArea.yMin / Screen.height);
        safeArea.anchorMax = new Vector2(lastSafeArea.xMax / Screen.width, lastSafeArea.yMax / Screen.height);
        Canvas.ForceUpdateCanvases();
        panel.localScale = Vector3.one * Mathf.Max(0.1f, Mathf.Min(1f,
            (safeArea.rect.width - 32) / panel.sizeDelta.x, (safeArea.rect.height - 32) / panel.sizeDelta.y));
    }

    public void OnCancel(BaseEventData data) { Close(); data.Use(); }
    private void Close()
    {
        if (busy || closed) return;
        MenuButtons.SuppressRepeat();
        closed = true;
        if (EventSystem.current != null && previousSelection != null && previousSelection.activeInHierarchy)
            EventSystem.current.SetSelectedGameObject(previousSelection);
        var callback = dismissed;
        dismissed = null;
        gameObject.SetActive(false);
        Destroy(gameObject);
        callback?.Invoke();
    }
}
