using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 页签内容自带的竖向滚动列表。
///
/// 原版页签靠外层 Content 的布局组撑高，我们的页签根却不受它管：王国页的根明确
/// ignoreLayout，氏族页的 CSF 也不被外层采纳。结果是行一路画到窗口外面、手指拖不动。
/// 这里不赌原版布局——自己一个 ScrollRect + 矩形遮罩，高度始终贴住窗口内容区，
/// 行多了在内部滚；右侧用一条细指示条代替原版滚动条，不抢页面空间。
///
/// 层级：host(ScrollRect) > viewport(Image 接手势 + RectMask2D) > content(竖排 Column)。
/// 手势落在 viewport 上，行内按钮只处理点击，拖动照常冒泡到 ScrollRect。
/// </summary>
internal sealed class ClanScrollList : MonoBehaviour
{
    private const float BarWidth = 3f;
    private const float BarGap = 2f;
    private const float FallbackHeight = 220f;

    internal ScrollRect scroll;
    internal RectTransform content;

    private RectTransform _viewport;
    private Image _bar;
    private RectTransform _source;
    private float _reserved;
    private float _height = -1f;
    private bool _reset_top;

    /// <summary>列表可用宽度（已扣掉右侧指示条）。调用方按它给每行定宽。</summary>
    internal float ListWidth
    {
        get { return content == null ? 60f : content.sizeDelta.x; }
    }

    internal static ClanScrollList Create(Transform pParent, RectTransform pSource, float pWidth,
                                          float pReserved, float pSpacing, string pName)
    {
        GameObject host = new GameObject(pName, typeof(RectTransform), typeof(LayoutElement));
        host.transform.SetParent(pParent, false);

        RectTransform host_rect = host.GetComponent<RectTransform>();
        host_rect.anchorMin = new Vector2(0f, 1f);
        host_rect.anchorMax = new Vector2(0f, 1f);
        host_rect.pivot = new Vector2(0f, 1f);
        host_rect.anchoredPosition = Vector2.zero;
        host_rect.sizeDelta = new Vector2(pWidth, FallbackHeight);

        LayoutElement host_layout = host.GetComponent<LayoutElement>();
        host_layout.preferredWidth = pWidth;
        host_layout.preferredHeight = FallbackHeight;
        host_layout.minHeight = 80f;

        float list_width = Mathf.Max(40f, pWidth - BarWidth - BarGap);

        GameObject viewport_object = new GameObject("cn_scroll_viewport", typeof(RectTransform),
            typeof(Image), typeof(RectMask2D));
        viewport_object.transform.SetParent(host.transform, false);

        RectTransform viewport_rect = viewport_object.GetComponent<RectTransform>();
        viewport_rect.anchorMin = new Vector2(0f, 0f);
        viewport_rect.anchorMax = new Vector2(1f, 1f);
        viewport_rect.pivot = new Vector2(0f, 1f);
        viewport_rect.offsetMin = Vector2.zero;
        viewport_rect.offsetMax = new Vector2(-(BarWidth + BarGap), 0f);

        Image catcher = viewport_object.GetComponent<Image>();
        catcher.color = new Color(0f, 0f, 0f, 0.004f);   // 近乎透明，只为接手势
        catcher.raycastTarget = true;

        GameObject content_object = ClanPanelUi.Column(viewport_object.transform, list_width, pSpacing);
        content_object.name = "cn_scroll_content";

        // 底部留 16：末行原来贴着裁切边，滚到底仍有一截看不见（2026-11-06「历代宗子拉不到底」）。
        VerticalLayoutGroup content_layout = content_object.GetComponent<VerticalLayoutGroup>();
        if (content_layout != null)
            content_layout.padding = new RectOffset(2, 2, 2, 16);

        RectTransform content_rect = content_object.GetComponent<RectTransform>();
        content_rect.anchoredPosition = Vector2.zero;

        ScrollRect view_scroll = host.AddComponent<ScrollRect>();
        view_scroll.viewport = viewport_rect;
        view_scroll.content = content_rect;
        view_scroll.horizontal = false;
        view_scroll.vertical = true;
        view_scroll.movementType = ScrollRect.MovementType.Clamped;
        view_scroll.inertia = true;
        view_scroll.decelerationRate = 0.135f;
        view_scroll.scrollSensitivity = 16f;
        view_scroll.elasticity = 0.1f;

        GameObject bar_object = new GameObject("cn_scroll_bar", typeof(RectTransform), typeof(Image));
        bar_object.transform.SetParent(host.transform, false);

        RectTransform bar_rect = bar_object.GetComponent<RectTransform>();
        bar_rect.anchorMin = new Vector2(1f, 1f);
        bar_rect.anchorMax = new Vector2(1f, 1f);
        bar_rect.pivot = new Vector2(1f, 1f);
        bar_rect.anchoredPosition = Vector2.zero;
        bar_rect.sizeDelta = new Vector2(BarWidth, 40f);

        Image bar = bar_object.GetComponent<Image>();
        bar.color = new Color(1f, 1f, 1f, 0.22f);
        bar.raycastTarget = false;
        bar.enabled = false;

        ClanScrollList list = host.AddComponent<ClanScrollList>();
        list.scroll = view_scroll;
        list.content = content_rect;
        list._viewport = viewport_rect;
        list._bar = bar;
        list._source = pSource;
        list._reserved = pReserved;

        return list;
    }

    /// <summary>重新绑定窗口视口（同一页签被另一个窗口实例复用时调用）。</summary>
    internal void SetSource(RectTransform pSource, float pReserved)
    {
        _source = pSource;
        _reserved = pReserved;
        _height = -1f;
    }

    /// <summary>下次布局后回到顶部：换氏族、换页时用，避免停在上一个列表的滚动位置。</summary>
    internal void ResetToTop()
    {
        _reset_top = true;
    }

    private void LateUpdate()
    {
        SyncHeight();
        ApplyReset();
        SyncBar();
    }

    private void SyncHeight()
    {
        float target = FallbackHeight;
        if (_source != null && _source.rect.height > 1f) target = _source.rect.height - _reserved;
        if (target < 80f) target = 80f;

        if (Mathf.Abs(target - _height) < 0.5f) return;
        _height = target;

        RectTransform rect = transform as RectTransform;
        if (rect != null) rect.sizeDelta = new Vector2(rect.sizeDelta.x, target);

        LayoutElement layout = GetComponent<LayoutElement>();
        if (layout != null) layout.preferredHeight = target;

        RectTransform parent = transform.parent as RectTransform;
        if (parent != null) LayoutRebuilder.MarkLayoutForRebuild(parent);
    }

    private void ApplyReset()
    {
        if (!_reset_top) return;
        _reset_top = false;

        if (content != null) LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        if (scroll != null) scroll.verticalNormalizedPosition = 1f;
    }

    private void SyncBar()
    {
        if (_bar == null || _viewport == null || content == null || scroll == null) return;

        float view = _viewport.rect.height;
        float total = content.rect.height;

        if (view < 1f || total <= view + 0.5f)
        {
            _bar.enabled = false;
            return;
        }

        _bar.enabled = true;

        float height = Mathf.Max(12f, view * view / total);
        RectTransform rect = _bar.rectTransform;
        rect.sizeDelta = new Vector2(BarWidth, height);

        float progress = Mathf.Clamp01(scroll.verticalNormalizedPosition);
        rect.anchoredPosition = new Vector2(0f, -(1f - progress) * (view - height));
    }
}
