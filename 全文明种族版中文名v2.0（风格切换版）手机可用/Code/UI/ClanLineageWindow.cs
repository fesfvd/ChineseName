using System;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 世系图大窗：占满整个画布的独立浮层，不是氏族窗口里的一栏。
///
/// 氏族窗口只有 240×320，画布视口高两百多像素，两千多人的族谱塞进去只能缩成一条色带；
/// 所以这里自绘一整屏的窗口（标题条 + 工具区 + 视口 + 底部状态行），
/// 只借用原版窗口背景的九宫格 sprite 保留云纹 / 工字纹边框。
/// 不克隆原版 TabbedWindow：那会带上氏族页签状态，还会注册进 ScrollWindow._all_windows。
/// </summary>
internal sealed class ClanLineageWindow : MonoBehaviour
{
    private const float TitleHeight = 32f;
    private const float Margin = 8f;

    private static ClanLineageWindow _instance;

    private Clan _clan;
    private ClanLineageCanvas _canvas;
    private ScrollWindow _owner;
    private Canvas _canvasRoot;
    private Text _title;
    private Action<long> _openActor;

    internal static bool IsOpen { get { return _instance != null; } }

    internal static void Open(Clan pClan, Transform pAnchor, Action<long> pOpenActor)
    {
        Open(pClan, pAnchor, pOpenActor, -1L);
    }

    /// <summary>pFocusId &gt;= 0 时打开后直接把该人物放到视口中心。</summary>
    internal static void Open(Clan pClan, Transform pAnchor, Action<long> pOpenActor, long pFocusId)
    {
        if (pClan == null || pAnchor == null) return;
        Canvas canvas = pAnchor.GetComponentInParent<Canvas>();
        if (canvas == null) return;

        if (_instance != null)
        {
            if (_instance._clan == pClan && _instance._canvasRoot == canvas)
            {
                _instance.gameObject.SetActive(true);
                _instance.transform.SetAsLastSibling();
                _instance.Show(pClan, pFocusId);
                return;
            }

            Close();
        }

        GameObject host = new GameObject("cn_lineage_window", typeof(RectTransform));
        host.transform.SetParent(canvas.transform, false);
        host.transform.SetAsLastSibling();
        RectTransform hostRect = host.transform as RectTransform;
        hostRect.anchorMin = Vector2.zero;
        hostRect.anchorMax = Vector2.one;
        hostRect.offsetMin = Vector2.zero;
        hostRect.offsetMax = Vector2.zero;

        ClanLineageWindow window = host.AddComponent<ClanLineageWindow>();
        _instance = window;
        window._clan = pClan;
        window._canvasRoot = canvas;
        window._owner = pAnchor.GetComponentInParent<ScrollWindow>();
        window._openActor = pOpenActor;
        window.Build(pAnchor);
        window.Show(pClan, pFocusId);
    }

    private void Show(Clan pClan, long pFocusId)
    {
        if (_canvas == null) return;
        _clan = pClan;
        if (_title != null) _title.text = Name();
        _canvas.Show(pClan);
        if (pFocusId >= 0L) _canvas.Locate(pFocusId);
    }

    internal static void Close()
    {
        if (_instance == null) return;
        GameObject host = _instance.gameObject;
        _instance = null;
        Destroy(host);
    }

    private void Build(Transform pAnchor)
    {
        RectTransform host = transform as RectTransform;
        float canvasWidth = host.rect.width > 1f ? host.rect.width : 1280f;
        float canvasHeight = host.rect.height > 1f ? host.rect.height : 720f;

        GameObject backdrop = new GameObject("cn_lineage_backdrop", typeof(RectTransform));
        backdrop.transform.SetParent(transform, false);
        RectTransform backdropRect = backdrop.transform as RectTransform;
        backdropRect.anchorMin = Vector2.zero;
        backdropRect.anchorMax = Vector2.one;
        backdropRect.offsetMin = Vector2.zero;
        backdropRect.offsetMax = Vector2.zero;
        Image dim = backdrop.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.72f);
        Button dismiss = backdrop.AddComponent<Button>();
        dismiss.transition = Selectable.Transition.None;
        dismiss.onClick.AddListener(Close);

        // 「全屏级别」：只留 10px 边距，把整块画布都给世系图。
        // 不设上限——1920 宽的屏就做 1900 宽，别在两侧再留 160px 空白。
        float frameWidth = Mathf.Max(240f, canvasWidth - 20f);
        float frameHeight = Mathf.Max(220f, canvasHeight - 20f);

        GameObject frame = new GameObject("cn_lineage_frame", typeof(RectTransform));
        frame.transform.SetParent(transform, false);
        RectTransform frameRect = frame.transform as RectTransform;
        frameRect.anchorMin = frameRect.anchorMax = new Vector2(0.5f, 0.5f);
        frameRect.pivot = new Vector2(0.5f, 0.5f);
        frameRect.anchoredPosition = Vector2.zero;
        frameRect.sizeDelta = new Vector2(frameWidth, frameHeight);
        Image frameImage = frame.AddComponent<Image>();
        Sprite skin = FrameSprite(pAnchor);
        if (skin != null)
        {
            // 九宫格拉伸保留四角云纹与工字纹边条，中间区域随窗口大小延展。
            frameImage.sprite = skin;
            frameImage.type = Image.Type.Sliced;
            frameImage.color = Color.white;
            frameImage.raycastTarget = true;
        }
        else
        {
            frameImage.color = new Color(0.16f, 0.17f, 0.14f, 0.98f);
        }

        float contentWidth = frameWidth - Margin * 2f;
        _title = ClanLineageCanvas.Label(frame.transform, Name(), 14, Margin + 2f, 3f,
            contentWidth - 72f, TitleHeight - 6f);
        _title.alignment = TextAnchor.MiddleLeft;
        ClanLineageCanvas.MakeButton(frame.transform, ClanLineageCanvas.L("cn_lineage_close", "关闭"),
            frameWidth - 62f, 5f, 54f, Close);

        // 视口吃掉标题条与固定工具栏之外的全部高度；手机竖屏也是满屏可看。
        float viewportHeight = Mathf.Max(160f,
            frameHeight - TitleHeight - ClanLineageCanvas.ChromeHeight - ClanLineageCanvas.StatusHeight - 6f);
        _canvas = ClanLineageCanvas.Create(frame.transform, contentWidth, viewportHeight,
            delegate(long pId)
            {
                // 打开人物面板前先收起浮层，否则面板会被盖在这块全屏窗口下面。
                Action<long> open = _openActor;
                Close();
                if (open != null) open(pId);
            }, false);
        // 挪的是整块画布的根（工具区/视口/状态行），不是视口本身：
        // 之前误挪了 _canvas.transform（那是视口），结果工具区留在 frame 原点，
        // 压到标题条上，「关闭」和「搜索」两枚按钮就叠在一起了。
        ClanLineageCanvas.Place(_canvas.Host, Margin, TitleHeight, contentWidth,
            ClanLineageCanvas.TotalHeight(viewportHeight));
    }

    private string Name()
    {
        if (_clan == null) return string.Empty;
        string name = _clan.name;
        return string.IsNullOrEmpty(name)
            ? ClanLineageCanvas.L("cn_lineage_window_title", "世系图")
            : name + " · " + ClanLineageCanvas.L("cn_lineage_window_title", "世系图");
    }

    private static Sprite FrameSprite(Transform pAnchor)
    {
        ScrollWindow window = pAnchor == null ? null : pAnchor.GetComponentInParent<ScrollWindow>();
        if (window == null || window._bg_rect == null) return null;
        Image image = window._bg_rect.GetComponent<Image>();
        return image == null ? null : image.sprite;
    }

    private void Update()
    {
        if (_clan == null || _canvasRoot == null)
        {
            Close();
            return;
        }

        // 原版窗口被切走（例如双击打开了人物面板）时一并收起，避免浮层悬空。
        if (_owner != null && !_owner.gameObject.activeInHierarchy)
        {
            Close();
            return;
        }

        if (SelectedMetas.selected_clan != _clan) Close();
        else if (Input.GetKeyDown(KeyCode.Escape)) Close();
    }
}
