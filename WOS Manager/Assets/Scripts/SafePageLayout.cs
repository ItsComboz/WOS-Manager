using UnityEngine;

/// <summary>Fit the authored portrait controls inside the usable screen, leaving artwork full bleed.</summary>
[DefaultExecutionOrder(-200)]
[RequireComponent(typeof(Canvas))]
public sealed class SafePageLayout : MonoBehaviour
{
    [SerializeField] private RectTransform background;
    [SerializeField] private Vector2 designSize = new Vector2(800, 1700);
    private RectTransform canvasRect;
    private RectTransform page;
    private Rect previousSafeArea;
    private Vector2 previousCanvasSize;
    private Vector2 previousScreenSize;

    private void Awake()
    {
        canvasRect = (RectTransform)transform;
        page = new GameObject("Safe Page", typeof(RectTransform)).GetComponent<RectTransform>();
        page.gameObject.layer = gameObject.layer;
        page.SetParent(canvasRect, false);
        page.sizeDelta = designSize;
        // Include scene-added buttons as well as prefab children. Leave the EventSystem alone.
        for (int i = canvasRect.childCount - 1; i >= 0; i--)
        {
            if (!(canvasRect.GetChild(i) is RectTransform child) || child == background || child == page)
                continue;
            child.SetParent(page, false);
            child.SetAsFirstSibling();
        }
        Fit();
    }

    private void LateUpdate() => Fit();

    private void Fit()
    {
        Rect safe = Screen.safeArea;
        Vector2 screen = new Vector2(Screen.width, Screen.height);
        Vector2 size = canvasRect.rect.size;
        if (screen.x <= 0 || screen.y <= 0 || safe.width <= 0 || safe.height <= 0 ||
            size.x <= 0 || size.y <= 0) return;
        if (safe == previousSafeArea && screen == previousScreenSize && size == previousCanvasSize) return;
        previousSafeArea = safe;
        previousScreenSize = screen;
        previousCanvasSize = size;

        // Convert pixels to CanvasScaler units, accounting for asymmetric cutouts.
        Vector2 units = new Vector2(size.x / screen.x, size.y / screen.y);
        Vector2 available = Vector2.Scale(safe.size, units);
        page.anchorMin = page.anchorMax = new Vector2(0.5f, 0.5f);
        page.anchoredPosition = Vector2.Scale(safe.center - screen * 0.5f, units);
        float scale = Mathf.Min(available.x / designSize.x, available.y / designSize.y);
        page.localScale = new Vector3(scale, scale, 1);
    }
}
