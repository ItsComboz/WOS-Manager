using UnityEngine;

public class ExpandableCategory : MonoBehaviour
{
    [SerializeField] private GameObject playerContainer;
    [SerializeField] private RectTransform arrow;

    [SerializeField] private bool startExpanded = false;

    private void Start()
    {
        SetExpanded(startExpanded);
    }

    public void ToggleCategory()
    {
        SetExpanded(!playerContainer.activeSelf);
    }

    public void SetExpanded(bool expanded)
    {
        playerContainer.SetActive(expanded);

        if (arrow != null)
        {
            arrow.localRotation = Quaternion.Euler(
                0, 0, expanded ? -90f : 0f
            );
        }
    }
}