using UnityEngine;
using UnityEngine.UI;

/// <summary>Toggles a nested list; layout groups calculate its required height.</summary>
public class ExpandableCategory : MonoBehaviour
{
    [SerializeField] private GameObject playerContainer;
    [SerializeField] private RectTransform arrow;
    [SerializeField] private bool startExpanded = false;
    private float nextToggle;

    private void Awake()
    {
        SetExpanded(startExpanded);
    }

    public void ToggleCategory()
    {
        if (MenuButtons.Blocked || Time.unscaledTime < nextToggle) return;
        nextToggle = Time.unscaledTime + 0.2f;
        if (playerContainer != null)
            SetExpanded(!playerContainer.activeSelf);
    }

    public void SetExpanded(bool expanded)
    {
        if (playerContainer == null) return;
        playerContainer.SetActive(expanded);
        if (arrow != null)
            arrow.localRotation = Quaternion.Euler(0, 0, expanded ? -90f : 0f);

        // Marking the row propagates through the nested layout groups to the
        // scroll content, so later players AND later categories move together.
        if (transform is RectTransform rect)
            LayoutRebuilder.MarkLayoutForRebuild(rect);
    }

    // Retained for any existing Inspector callbacks.
    public void TogglePlayerActions() => ToggleCategory();
}
