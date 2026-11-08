using System;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 世系图大窗：整屏浮层，不是氏族窗口里的一栏。
    ///
    /// 框、遮罩、标题牌、关闭键都交给 UiKit.UiWindow（四扇浮层窗共用一套壳），
    /// 这里只管三件事：算视口高度、建画布、跟着原版窗口的状态关窗。
    /// </summary>
    internal sealed class ClanLineageWindow : MonoBehaviour
    {
        private static ClanLineageWindow _instance;

        private Clan _clan;
        private ClanLineageCanvas _canvas;
        private UiWindow _window;
        private ScrollWindow _owner;
        private Action<long> _openActor;
        // 从家谱（KinWindow）打开时不能跟着「当前选中的氏族」关窗：
        // 那时 SelectedMetas.selected_clan 可能仍是上一个氏族，Update 一帧就把整扇窗关掉，
        // 玩家只看到人物面板又弹回来。只有从氏族页签进来的窗才跟选族走。
        private bool _followClan = true;
        // 快照窗：按账本图展开，没有 live Clan，不能因为 _clan 为空就自我关闭。
        private bool _snapshot;

        internal static bool IsOpen { get { return _instance != null; } }

        internal static void Open(Clan pClan, Transform pAnchor, Action<long> pOpenActor)
        {
            Open(pClan, pAnchor, pOpenActor, -1L);
        }

        /// <summary>pFocusId &gt;= 0 时打开后直接把该人物放到视口中心。</summary>
        internal static void Open(Clan pClan, Transform pAnchor, Action<long> pOpenActor, long pFocusId)
        {
            Open(pClan, pAnchor, pOpenActor, pFocusId, true);
        }

        /// <summary>
        /// pFollowClan 为真时跟氏族窗口的「当前选中氏族」联动关闭；
        /// 从家谱/人物面板独立打开时传 false，否则选族状态不一致会立刻把窗关掉。
        /// </summary>
        internal static void Open(Clan pClan, Transform pAnchor, Action<long> pOpenActor, long pFocusId, bool pFollowClan)
        {
            if (pClan == null || pAnchor == null) return;

            if (_instance != null)
            {
                if (_instance._clan == pClan)
                {
                    _instance._followClan = pFollowClan;
                    _instance.gameObject.SetActive(true);
                    _instance.transform.SetAsLastSibling();
                    _instance.Show(pClan, pFocusId);
                    return;
                }
                Close();
            }

            UiWindow window = UiWindow.Open(pAnchor, Title(pClan), delegate { _instance = null; });
            if (window == null) return;

            ClanLineageWindow shell = window.gameObject.AddComponent<ClanLineageWindow>();
            shell._window = window;
            shell._clan = pClan;
            shell._owner = pAnchor.GetComponentInParent<ScrollWindow>();
            shell._openActor = pOpenActor;
            shell._followClan = pFollowClan;
            _instance = shell;

            shell.Build(pAnchor);
            shell.Show(pClan, pFocusId);
        }

        private void Show(Clan pClan, long pFocusId)
        {
            if (_canvas == null) return;
            _clan = pClan;
            _snapshot = false;
            if (_window != null) _window.SetTitle(Title(pClan));
            _canvas.Show(pClan);
            if (pFocusId >= 0L) _canvas.Locate(pFocusId);
        }

        /// <summary>
        /// 按账本快照开宗谱（Q44：本纪里的历史君主、已灭族的人也要能看谱）。
        ///
        /// 不要求活着的 Clan，也不从 clanName 猜 clanId：始祖由调用方从账本确定；
        /// 找不到时就传 pFounderOverride 或 -1，界面如实显示「始祖身份缺失」，
        /// 绝不用现任宗子冒充始祖（D23）。死者只允许谱内定位，不回调开人物面板。
        /// </summary>
        internal static void OpenSnapshot(KinGraph pGraph, long pFounderId, KinNode? pFounderOverride,
                                          long pFocusId, Transform pAnchor, Action<long> pOpenActor)
        {
            if (pGraph == null || pAnchor == null) return;

            if (_instance != null)
            {
                if (_instance._snapshot)
                {
                    _instance.gameObject.SetActive(true);
                    _instance.transform.SetAsLastSibling();
                    _instance._canvas.ShowSnapshot(pGraph, pFounderId, pFounderOverride, pFocusId);
                    // 换一位君主重开时焦点要跟着走：ShowSnapshot 只落焦点，镜头还得再对一次。
                    if (pFocusId >= 0L) _instance._canvas.Locate(pFocusId);
                    if (_instance._window != null)
                        _instance._window.SetTitle(SnapshotTitle(pGraph, pFocusId));
                    return;
                }
                Close();
            }

            UiWindow window = UiWindow.Open(pAnchor, SnapshotTitle(pGraph, pFocusId), delegate { _instance = null; });
            if (window == null) return;

            ClanLineageWindow shell = window.gameObject.AddComponent<ClanLineageWindow>();
            shell._window = window;
            shell._clan = null;
            shell._snapshot = true;
            shell._followClan = false;
            shell._openActor = pOpenActor;
            shell._owner = pAnchor.GetComponentInParent<ScrollWindow>();
            _instance = shell;

            shell.Build(pAnchor);
            shell._canvas.ShowSnapshot(pGraph, pFounderId, pFounderOverride, pFocusId);
            if (pFocusId >= 0L) shell._canvas.Locate(pFocusId);
        }

        private static string SnapshotTitle(KinGraph pGraph, long pFocusId)
        {
            string name = string.Empty;
            KinNode node;
            if (pGraph != null && pFocusId >= 0L && pGraph.TryGet(pFocusId, out node)) name = node.name;
            string suffix = ClanLineageCanvas.L("cn_lineage_window_title", "世系图");
            return string.IsNullOrEmpty(name) ? suffix : name + " · " + suffix;
        }

        internal static void Close()
        {
            ClanLineageWindow shell = _instance;
            _instance = null;
            if (shell != null && shell._window != null) shell._window.Close();
        }

        private void Build(Transform pAnchor)
        {
            float contentWidth = _window.ContentWidth;
            // 视口吃掉固定工具栏与状态行之外的全部高度；手机竖屏也是满屏可看。
            float viewportHeight = Mathf.Max(160f,
                _window.ContentHeight - ClanLineageCanvas.ChromeHeight - ClanLineageCanvas.StatusHeight - 6f);

            _canvas = ClanLineageCanvas.Create(_window.Content, contentWidth, viewportHeight,
                delegate(long pId)
                {
                    // 打开人物面板前先收起浮层，否则面板会被盖在这块全屏窗口下面。
                    Action<long> open = _openActor;
                    Close();
                    if (open != null) open(pId);
                }, false);
            // 挪的是整块画布的根（工具区/视口/状态行），不是视口本身（D29 那次错位）。
            ClanLineageCanvas.Place(_canvas.Host, 0f, 0f, contentWidth,
                ClanLineageCanvas.TotalHeight(viewportHeight));
        }

        private static string Title(Clan pClan)
        {
            string name = pClan == null ? null : pClan.name;
            return string.IsNullOrEmpty(name)
                ? ClanLineageCanvas.L("cn_lineage_window_title", "世系图")
                : name + " · " + ClanLineageCanvas.L("cn_lineage_window_title", "世系图");
        }

        private void Update()
        {
            if (_clan == null && !_snapshot)
            {
                Close();
                return;
            }
            // 宿主窗口被玩家关掉时一起收；但从人物面板打开时没有 ScrollWindow 宿主，不能误判。
            if (_owner != null && !_owner.gameObject.activeInHierarchy)
            {
                Close();
                return;
            }
            if (_followClan && _clan != null && SelectedMetas.selected_clan != _clan) Close();
        }
    }
}
