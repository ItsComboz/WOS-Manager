using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Scene-local modal. Art is authored on the prefab's standard UI Images.</summary>
public sealed class RemovePlayerPopup : MonoBehaviour, ICancelHandler, IPointerClickHandler
{
    [Header("Layout and content")]
    [SerializeField] private RectTransform safeArea;
    [SerializeField] private RectTransform panel;
    [SerializeField] private TMP_Text playerLabel;
    [SerializeField] private TMP_Text playerIDLabel;
    [SerializeField] private TMP_Text messageLabel;
    [Header("Actions — keep these references when changing artwork")]
    [SerializeField] private Button removeButton;
    [SerializeField] private Button cancelButton;

    private static RemovePlayerPopup activePopup;
    public static bool IsOpen => activePopup != null;
    public static bool TryCancel()
    {
        if (!IsOpen) return false;
        activePopup.Cancel();
        return true;
    }

    private float confirmAfter;
    private Func<bool> confirm;
    private string failureMessage = "Could not remove this player. Please cancel and try again.";
    private MonoBehaviour owner;
    private GameObject previousSelection;
    private bool finished;
    private bool submitting;
    private bool dismissOnClick;
    private Rect lastSafeArea;
    private Vector2 lastScreenSize;

    public static void Show(RemovePlayerPopup prefab, MonoBehaviour owner,
        string playerName, string playerID, Func<bool> confirm)
    {
        ShowConfirmation(prefab, owner, confirm, playerName, playerID);
    }

    public static void ShowReset(RemovePlayerPopup prefab, MonoBehaviour owner, Action reset)
    {
        ShowConfirmation(prefab, owner, () => { reset(); return true; }, null, null, true);
    }

    private static void ShowConfirmation(RemovePlayerPopup prefab, MonoBehaviour owner,
        Func<bool> confirm, string playerName, string playerID, bool reset = false)
    {
        if (activePopup != null) return;
        var popup = Instantiate(prefab);
        SceneManager.MoveGameObjectToScene(popup.gameObject, owner.gameObject.scene);
        activePopup = popup;
        popup.owner = owner;
        popup.confirm = confirm;
        if (reset)
            popup.failureMessage = "Could not reset members. Please cancel and try again.";
        else
        {
            popup.playerLabel.richText = false;
            popup.playerLabel.text = playerName;
            popup.playerIDLabel.richText = false;
            popup.playerIDLabel.text = "ID: " + playerID;
        }
        popup.previousSelection = EventSystem.current != null
            ? EventSystem.current.currentSelectedGameObject : null;
        popup.RefreshLayout();
        popup.cancelButton.Select();
    }

    public static void ShowError(RemovePlayerPopup prefab, MonoBehaviour owner, string message)
    {
        if (activePopup != null) return;
        var popup = Instantiate(prefab);
        SceneManager.MoveGameObjectToScene(popup.gameObject, owner.gameObject.scene);
        activePopup = popup;
        popup.owner = owner;
        popup.dismissOnClick = true;
        popup.previousSelection = EventSystem.current != null
            ? EventSystem.current.currentSelectedGameObject : null;
        popup.playerLabel.gameObject.SetActive(false);
        popup.playerIDLabel.gameObject.SetActive(false);
        popup.messageLabel.richText = false;
        popup.messageLabel.text = message + "\n\nTap anywhere to close";
        popup.removeButton.gameObject.SetActive(false);
        popup.cancelButton.gameObject.SetActive(false);
        popup.RefreshLayout();
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    private void Awake()
    {
        confirmAfter = Time.unscaledTime + 0.3f;
        removeButton.interactable = false;
        removeButton.onClick.AddListener(Confirm);
        cancelButton.onClick.AddListener(Cancel);
    }

    private void Update()
    {
        if (owner == null || !owner.isActiveAndEnabled) { Cancel(); return; }
        if (confirm != null && !removeButton.interactable && Time.unscaledTime >= confirmAfter)
            removeButton.interactable = true;
        if (lastSafeArea != Screen.safeArea || lastScreenSize != new Vector2(Screen.width, Screen.height))
            RefreshLayout();
    }

    private void RefreshLayout()
    {
        if (Screen.width <= 0 || Screen.height <= 0) return;
        lastSafeArea = Screen.safeArea;
        lastScreenSize = new Vector2(Screen.width, Screen.height);
        safeArea.anchorMin = new Vector2(lastSafeArea.xMin / Screen.width, lastSafeArea.yMin / Screen.height);
        safeArea.anchorMax = new Vector2(lastSafeArea.xMax / Screen.width, lastSafeArea.yMax / Screen.height);
        Canvas.ForceUpdateCanvases();
        // Fit portrait, landscape and notched displays without shrinking the backdrop.
        float scale = Mathf.Min(1f, (safeArea.rect.width - 32f) / panel.sizeDelta.x,
            (safeArea.rect.height - 32f) / panel.sizeDelta.y);
        panel.localScale = Vector3.one * Mathf.Max(0.1f, scale);
    }

    private void Confirm()
    {
        if (finished || submitting || confirm == null || Time.unscaledTime < confirmAfter) return;
        submitting = true;
        removeButton.interactable = false;
        var action = confirm;
        confirm = null;
        try
        {
            if (action()) { Close(); return; }
            messageLabel.text = "This player has changed. Cancel and select the player again.";
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, this);
            messageLabel.text = failureMessage;
        }
        finally { submitting = false; }
        // No blind retry after an uncertain failure. Cancel always remains available.
        cancelButton.Select();
    }

    public void OnCancel(BaseEventData eventData) { Cancel(); eventData.Use(); }
    public void OnPointerClick(PointerEventData eventData)
    {
        if (!dismissOnClick || submitting) return;
        Close();
        eventData.Use();
    }

    private void Cancel() { if (!submitting) Close(); }

    private void Close()
    {
        if (finished) return;
        MenuButtons.SuppressRepeat();
        finished = true;
        confirm = null;
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    private void OnDisable()
    {
        confirm = null;
        finished = true;
        if (activePopup == this) activePopup = null;
        if (EventSystem.current != null && previousSelection != null && previousSelection.activeInHierarchy)
            EventSystem.current.SetSelectedGameObject(previousSelection);
    }
}
