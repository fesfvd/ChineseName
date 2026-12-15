using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 页签内容自带的竖向滚动列表。
///
/// 原版页签靠外层 Content 的布局组撑高，我们的页签根却不受它管：王国页的根明确
/// ignoreLayout，氏族页的 CSF 也不被外层采纳。结果是行一路画到窗口外面、手指拖不动。
/// 这里不赌原版布局——自己一个 ScrollRect + 矩形遮罩，高度始终贴住窗口内容区，
///
/// 层级：host(ScrollRect) > viewport(Image 接手势 + RectMask2D) > content(竖排 Column)；
/// 手势落在 viewport 上，行内按钮只处理点击，拖动照常冒泡到 ScrollRect。
///
/// Q42/Q43（2026-11-07）：行内 TipButton 会往行根挂 EventTrigger，而 EventTrigger 实现了
/// 全部拖拽/滚轮接口，UGUI 命中到它就不再往上冒泡——滚轮与拖动全被行吃掉。
/// 行工具提示因此改走不自带 EventTrigger 的 <see cref="UiRowTip"/>；指示条改成
/// 「淡轨道 + 暖金手柄 + 20px 轨道命中区」，点/拖轨道任意位置都能定位（见 ScrollThumbMath）。
/// </summary>
internal sealed class ClanScrollList : MonoBehaviour
{
    /// <summary>手柄的视觉宽度：原版粗条太抢，3px 又细到看不见，取 4。</summary>
    private const float BarWidth = 4f;

    /// <summary>手柄右缘到滚动区右缘的距离：不贴着屏幕边，整条轨道命中区才有「两侧」。</summary>
    private const float BarEdgeGap = 2f;

    /// <summary>
    /// 命中区的最大宽度。指针要能抓着 4px 的手柄，所以命中区必须比手柄宽；
    /// 但它只允许盖住「右侧预留槽 + 2px 余量」，不能像 2026-11-08 审查报告指出的旧版那样
    /// 固定 20px 压到行内容上：行尾定位图钉（图钉中心约在右缘 18px）、往昔之国徽章、
    /// 传承页页脚按钮都曾被那条 20px 带吞掉点击，表现为「点了没反应」。
    /// 命中区还只在真需要滚动时启用，见 SyncBar。
    /// </summary>
    private const float HitWidth = 36f;

    private const float FallbackHeight = 220f;

    internal ScrollRect scroll;
    internal RectTransform content;

    private RectTransform _viewport;
    private ScrollRect _nativeScroll;
    private bool _nativeWasEnabled;
    private Image _bar;
    private Image _track;
    private Image _hit;
    private RectTransform _source;
    private float _reserved;
    private float _rightReserve = BarWidth + BarEdgeGap;
    private float _height = -1f;
    private bool _reset_top;

    /// <summary>列表可用宽度（已扣掉右侧指示条）。调用方按它给每行定宽。</summary>
    internal float ListWidth
    {
        get { return content == null ? 60f : content.sizeDelta.x; }
    }

    internal static ClanScrollList Create(Transform pParent, RectTransform pSource, float pWidth,
                                          float pReserved, float pSpacing, string pName,
                                          float pRightReserve = -1f)
    {
        ScrollRect nativeScroll = FindNativeScroll(pSource);
        float rightReserve = nativeScroll != null ? 0f : pRightReserve >= 0f ? pRightReserve : BarWidth + BarEdgeGap;
        // 预留宽度只容纳指示条；触屏从正文拖动，使用相同的内容宽度。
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

        float list_width = Mathf.Max(40f, pWidth - Mathf.Max(0f, rightReserve));

        GameObject viewport_object = new GameObject("cn_scroll_viewport", typeof(RectTransform),
            typeof(Image), typeof(RectMask2D));
        viewport_object.transform.SetParent(host.transform, false);

        RectTransform viewport_rect = viewport_object.GetComponent<RectTransform>();
        viewport_rect.anchorMin = new Vector2(0f, 0f);
        viewport_rect.anchorMax = new Vector2(1f, 1f);
        viewport_rect.pivot = new Vector2(0f, 1f);
        viewport_rect.offsetMin = Vector2.zero;
        viewport_rect.offsetMax = new Vector2(-Mathf.Max(0f, rightReserve), 0f);

        Image catcher = viewport_object.GetComponent<Image>();
        catcher.color = new Color(0f, 0f, 0f, 0.004f);   // 近乎透明，只为接手势
        catcher.raycastTarget = true;

        GameObject content_object = ClanPanelUi.Column(viewport_object.transform, list_width, pSpacing);
        content_object.name = "cn_scroll_content";

        // 底部留 24：末行原来贴着裁切边，滚到底仍有一截看不见
        //（2026-11-06「历代宗子拉不到底」；2026-11-07 传承核查长列表复验）。
        VerticalLayoutGroup content_layout = content_object.GetComponent<VerticalLayoutGroup>();
        if (content_layout != null)
            content_layout.padding = new RectOffset(2, 2, 2, 24);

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

        ClanScrollList list = host.AddComponent<ClanScrollList>();
        list.scroll = view_scroll;
        list.content = content_rect;
        list._viewport = viewport_rect;
        list._source = pSource;
        list._reserved = pReserved;
        list._rightReserve = rightReserve;
        list._nativeScroll = nativeScroll;
        if (nativeScroll != null) return list;

        // 轨道淡底：先建、压在手柄下面。整条轨道可见，玩家一眼知道「条从顶到底有多长」。
        GameObject track_object = new GameObject("cn_scroll_track", typeof(RectTransform), typeof(Image));
        track_object.transform.SetParent(host.transform, false);
        RectTransform track_rect = track_object.GetComponent<RectTransform>();
        track_rect.anchorMin = new Vector2(1f, 0f);
        track_rect.anchorMax = new Vector2(1f, 1f);
        track_rect.pivot = new Vector2(1f, 1f);
        track_rect.anchoredPosition = new Vector2(-BarEdgeGap, 0f);
        track_rect.sizeDelta = new Vector2(BarWidth, 0f);
        Image track = track_object.GetComponent<Image>();
        track.color = UiPalette.ScrollTrack;
        track.raycastTarget = false;
        track.enabled = false;

        GameObject bar_object = new GameObject("cn_scroll_bar", typeof(RectTransform), typeof(Image));
        bar_object.transform.SetParent(host.transform, false);

        RectTransform bar_rect = bar_object.GetComponent<RectTransform>();
        bar_rect.anchorMin = new Vector2(1f, 1f);
        bar_rect.anchorMax = new Vector2(1f, 1f);
        bar_rect.pivot = new Vector2(1f, 1f);
        bar_rect.anchoredPosition = new Vector2(-BarEdgeGap, 0f);
        bar_rect.sizeDelta = new Vector2(BarWidth, 40f);

        Image bar = bar_object.GetComponent<Image>();
        bar.color = UiPalette.ScrollThumb;
        bar.raycastTarget = false;
        bar.enabled = false;

        // 轨道命中区：贴着右侧预留槽的透明竖条。点它 = 把手柄移到指针处，
        // 拖它 = 手柄跟着指针走，拖到顶/底自动夹住（几何在 ScrollThumbMath）。
        // 宽度只覆盖「右侧预留槽 + 2px 余量」（手柄 4 + 贴边 2 都在预留槽里），
        // 不再像旧版那样固定 20px 压到行内容上（见 HitWidth 注释）。
        float hit_width = Mathf.Clamp(rightReserve + 2f, BarWidth + 4f, HitWidth);
        GameObject hit_object = new GameObject("cn_scroll_bar_hit",
            typeof(RectTransform), typeof(Image));
        hit_object.transform.SetParent(host.transform, false);
        RectTransform hit_rect = hit_object.GetComponent<RectTransform>();
        hit_rect.anchorMin = new Vector2(1f, 0f);
        hit_rect.anchorMax = new Vector2(1f, 1f);
        hit_rect.pivot = new Vector2(1f, 1f);
        hit_rect.anchoredPosition = Vector2.zero;
        hit_rect.sizeDelta = new Vector2(hit_width, 0f);
        Image hit_image = hit_object.GetComponent<Image>();
        hit_image.color = new Color(0f, 0f, 0f, 0.001f);
        hit_image.raycastTarget = true;
        ClanScrollThumb thumb = hit_object.AddComponent<ClanScrollThumb>();
        thumb.Bind(view_scroll, bar);

        list._bar = bar;
        list._track = track;
        list._hit = hit_image;

        return list;
    }

    private static ScrollRect FindNativeScroll(RectTransform source)
    {
        if (source == null) return null;
        ScrollWindow owner = source.GetComponentInParent<ScrollWindow>(true);
        if (owner == null || owner.transform_viewport != source) return null;
        return owner.scrollRect?.verticalScrollbar != null ? owner.scrollRect : null;
    }

    /// <summary>重新绑定窗口视口（同一页签被另一个窗口实例复用时调用）。</summary>
    internal void SetSource(RectTransform pSource, float pReserved)
    {
        if (_source != pSource && _bar == null)
        {
            ReleaseNativeBar();
            _nativeScroll = FindNativeScroll(pSource);
        }
        _source = pSource;
        _reserved = pReserved;
        _height = -1f;
    }

    /// <summary>
    /// 改列表宽度。页签内容常在第一帧窗口还没布好时就建好，当时取到的视口宽度可能是错的；
    /// 之后每次 Refresh 用实时宽度再调一次，行宽与列表才会跟着窗口走，不会永久停在初值。
    /// </summary>
    internal void SetWidth(float pWidth)
    {
        if (pWidth < 40f) return;

        RectTransform host = transform as RectTransform;
        if (host != null)
        {
            Vector2 size = host.sizeDelta;
            if (Mathf.Abs(size.x - pWidth) > 0.5f) host.sizeDelta = new Vector2(pWidth, size.y);
        }
        LayoutElement layout = GetComponent<LayoutElement>();
        if (layout != null) layout.preferredWidth = pWidth;

        float listWidth = Mathf.Max(40f, pWidth - _rightReserve);
        if (content != null)
        {
            Vector2 size = content.sizeDelta;
            if (Mathf.Abs(size.x - listWidth) > 0.5f)
            {
                content.sizeDelta = new Vector2(listWidth, size.y);
                LayoutRebuilder.MarkLayoutForRebuild(content);
            }
        }
        if (host != null) LayoutRebuilder.MarkLayoutForRebuild(host);
    }

    /// <summary>下次布局后回到顶部：换氏族、换页时用，避免停在上一个列表的滚动位置。</summary>
    internal void ResetToTop()
    {
        _reset_top = true;
    }

    private void LateUpdate()
    {
        SyncHeight();
        if (_nativeScroll != null && scroll.verticalScrollbar == null)
        {
            _nativeWasEnabled = _nativeScroll.enabled;
            _nativeScroll.enabled = false;
            scroll.verticalScrollbar = _nativeScroll.verticalScrollbar;
        }
        ApplyReset();
        SyncBar();
    }

    private void OnDisable() => ReleaseNativeBar();

    private void ReleaseNativeBar()
    {
        if (_nativeScroll == null || scroll == null || scroll.verticalScrollbar == null) return;
        scroll.verticalScrollbar = null;
        _nativeScroll.enabled = _nativeWasEnabled;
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
        float handle = ScrollThumbMath.HandleHeight(view, total);
        bool show = handle > 0f;

        if (_bar.enabled != show) _bar.enabled = show;
        if (_track != null && _track.enabled != show) _track.enabled = show;

        // 命中区跟手柄同开同关：内容没溢出时不滚动，这条透明条却仍会吃掉
        // 行尾的点击（2026-11-08 审查报告：定位图钉/徽章/页脚按钮点了没反应）。
        // 交给父项目而不是改 raycastTarget：禁用 Image 组件同时关掉绘制与命中，且便宜。
        if (_hit != null && _hit.enabled != show) _hit.enabled = show;
        if (!show) return;

        RectTransform rect = _bar.rectTransform;
        if (Mathf.Abs(rect.sizeDelta.y - handle) > 0.01f)
            rect.sizeDelta = new Vector2(BarWidth, handle);

        // 手柄跟 ScrollRect 的实时位置走：惯性滑动、滚轮、代码复位都不需要额外通知。
        float top = ScrollThumbMath.ThumbTopFromTop(view, handle, scroll.verticalNormalizedPosition);
        Vector2 position = new Vector2(-BarEdgeGap, -top);
        if ((rect.anchoredPosition - position).sqrMagnitude > 0.0001f)
            rect.anchoredPosition = position;
    }
}

/// <summary>
/// 轨道命中区：点/拖任意位置定位，手柄跟指针走（Q43）。
///
/// 换算全走 <see cref="ScrollThumbMath"/>，本类只管取指针的轨道内坐标与染色。
/// 用绝对坐标而不是「累加 delta / range」：后者在手柄被夹在端点时会把误差攒下来，
/// 一拖到底再往回拖会先空一段才动。
/// </summary>
internal sealed class ClanScrollThumb : MonoBehaviour, IPointerDownHandler, IBeginDragHandler,
    IDragHandler, IEndDragHandler, IPointerEnterHandler, IPointerExitHandler
{
    internal ScrollRect scroll;
    internal Image bar;

    private RectTransform _track;
    private bool _dragging;
    private bool _hover;

    internal void Bind(ScrollRect pScroll, Image pBar)
    {
        scroll = pScroll;
        bar = pBar;
        _track = transform as RectTransform;
    }

    public void OnPointerDown(PointerEventData pEvent)
    {
        if (pEvent.button != PointerEventData.InputButton.Left) return;
        MoveToPointer(pEvent);
    }

    public void OnBeginDrag(PointerEventData pEvent)
    {
        if (pEvent.button != PointerEventData.InputButton.Left) return;
        _dragging = true;
        if (scroll != null) scroll.StopMovement();
        MoveToPointer(pEvent);
        Tint(true);
        pEvent.Use();
    }

    public void OnDrag(PointerEventData pEvent)
    {
        if (!_dragging) return;
        MoveToPointer(pEvent);
        pEvent.Use();
    }

    public void OnEndDrag(PointerEventData pEvent)
    {
        _dragging = false;
        Tint(_hover);
    }

    public void OnPointerEnter(PointerEventData pEvent)
    {
        _hover = true;
        Tint(true);
    }

    public void OnPointerExit(PointerEventData pEvent)
    {
        _hover = false;
        if (!_dragging) Tint(false);
    }

    private void MoveToPointer(PointerEventData pEvent)
    {
        if (scroll == null || scroll.viewport == null || scroll.content == null) return;
        if (_track == null) _track = transform as RectTransform;
        if (_track == null) return;

        Vector2 local;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_track, pEvent.position,
                pEvent.pressEventCamera, out local))
            return;

        float view = scroll.viewport.rect.height;
        float handle = ScrollThumbMath.HandleHeight(view, scroll.content.rect.height);
        float fromTop = _track.rect.yMax - local.y;
        scroll.verticalNormalizedPosition = ScrollThumbMath.NormalizedFromPointer(fromTop, view, handle);
    }

    private void Tint(bool pHover)
    {
        if (bar != null) bar.color = pHover ? UiPalette.ScrollThumbHover : UiPalette.ScrollThumb;
    }
}
