using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit;

/// <summary>移动输入与屏幕几何，统一转换到宿主 Canvas 的坐标。</summary>
internal static class UiMobile
{
    private static Canvas _cachedCanvas;
    private static Rect _cachedPixels;
    private static Rect _cachedCanvasRect;
    private static Rect _cachedAvailable;
    internal static bool Touch => Application.isMobilePlatform || (Input.touchSupported && !Input.mousePresent);

    internal static Rect Available(Canvas canvas)
    {
        Rect pixels = Screen.safeArea;
        if (pixels.width <= 0f || pixels.height <= 0f) pixels = new Rect(0, 0, Screen.width, Screen.height);
        if (Touch && TouchScreenKeyboard.visible && TouchScreenKeyboard.area.height > 0f)
        {
            Rect keyboard = TouchScreenKeyboard.area;
            if (keyboard.yMin <= pixels.yMin + 1f)
                pixels.yMin = Mathf.Min(pixels.yMax - 1f, Mathf.Max(pixels.yMin, keyboard.yMax));
            else if (keyboard.yMax >= pixels.yMax - 1f)
                pixels.yMax = Mathf.Max(pixels.yMin + 1f, Mathf.Min(pixels.yMax, keyboard.yMin));
        }
        RectTransform root = canvas.transform as RectTransform;
        if (canvas == _cachedCanvas && pixels == _cachedPixels && root.rect == _cachedCanvasRect)
            return _cachedAvailable;
        Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Vector2 low, high;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root, pixels.min, camera, out low);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root, pixels.max, camera, out high);
        _cachedCanvas = canvas;
        _cachedPixels = pixels;
        _cachedCanvasRect = root.rect;
        _cachedAvailable = Rect.MinMaxRect(Mathf.Max(root.rect.xMin, low.x), Mathf.Max(root.rect.yMin, low.y),
            Mathf.Min(root.rect.xMax, high.x), Mathf.Min(root.rect.yMax, high.y));
        return _cachedAvailable;
    }

    internal static void PrepareControls(Transform root)
    {
        if (!Touch) return;
        foreach (Selectable control in root.GetComponentsInChildren<Selectable>(true))
        {
            Graphic graphic = control.targetGraphic;
            if (graphic != null && graphic.GetComponent<UiTouchTarget>() == null)
                graphic.gameObject.AddComponent<UiTouchTarget>();
        }
    }
}

/// <summary>只在最近的控件所属区域扩展命中，防止相邻小按钮互相盖住。</summary>
internal sealed class UiTouchTarget : MonoBehaviour, ICanvasRaycastFilter
{
    private Graphic _graphic;
    private RectTransform _rect;
    private void Awake()
    {
        _graphic = GetComponent<Graphic>();
        _rect = transform as RectTransform;
        float pad = UiPalette.TouchTargetPadding;
        _graphic.raycastPadding = new Vector4(-pad, -pad, -pad, -pad);
    }

    public bool IsRaycastLocationValid(Vector2 point, Camera camera)
    {
        if (!UiMobile.Touch || _rect == null) return true;
        float distance = ScreenDistance(_rect, point, camera);
        if (distance == 0f) return true;
        Transform parent = transform.parent;
        if (parent == null) return true;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform sibling = parent.GetChild(i);
            if (sibling == transform || !sibling.gameObject.activeInHierarchy) continue;
            Selectable selectable = sibling.GetComponent<Selectable>();
            RectTransform other = sibling as RectTransform;
            if (selectable == null || !selectable.IsInteractable() || other == null) continue;
            if (ScreenDistance(other, point, camera) < distance) return false;
        }
        return true;
    }

    private static float ScreenDistance(RectTransform rect, Vector2 point, Camera camera)
    {
        Vector2 local;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, point, camera, out local);
        Vector2 closest = new Vector2(Mathf.Clamp(local.x, rect.rect.xMin, rect.rect.xMax),
            Mathf.Clamp(local.y, rect.rect.yMin, rect.rect.yMax));
        return (point - RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(closest))).sqrMagnitude;
    }
}
