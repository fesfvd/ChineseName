using System;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 世系图大窗（UI 3.4 净面石雕全屏窗壳）：整屏浮层，不是氏族窗口里的一栏。
    ///
    /// 框、遮罩、石楣嵌匾、关闭键都交给 <see cref="UiWindow.OpenFullscreen"/>，
    /// 这里只管三件事：把可用宽高交给画布、更新标题副标、跟着原版窗口的状态关窗。
    /// </summary>
    internal sealed class ClanLineageWindow : MonoBehaviour
    {
        private static ClanLineageWindow _instance;

        private Clan _clan;
        private ClanLineageCanvas _canvas;
        private UiWindow _window;
        private ScrollWindow _owner;
        private Action<long> _openActor;
        // 从人物家谱打开时不能跟着「当前选中的氏族」关窗：
        // 那时 SelectedMetas.selected_clan 可能仍是上一个氏族，Update 一帧就把整扇窗关掉，
        // 玩家只看到人物面板又弹回来。只有从氏族页签进来的窗才跟选族走。
        private bool _followClan = true;
        // 人物家谱预设：本人居焦点，默认并进同胞与配偶（见 ClanLineageCanvas.Show）。
        private bool _personal;
        // 用户自己关窗时回调人物家谱入口，返回属性页；程序内换窗不回调。
        private Action _userClosed;
        private bool _closedFromCode;
        // 快照窗：按账本图展开，没有 live Clan，不能因为 _clan 为空就自我关闭。
        private bool _snapshot;
        private UiToolbar.StoneButton _clanPen;
        private UiToolbar.StoneButton _heirPen;
        private UiToolbar.StoneButton _more;
        private bool _penAvailable;
        private bool _canClanPen;
        private long _heirKingdomId = -1L;

        internal static bool IsOpen { get { return _instance != null; } }

        /// <summary>当前谱面的焦点；人物家谱入口据此确认本人真的落进了这一步的世系。</summary>
        internal static long FocusId
        {
            get { return _instance != null && _instance._canvas != null ? _instance._canvas.FocusId : -1L; }
        }

        /// <summary>本人既被记为焦点、又确实在当前视图里（不是始祖缺失时的空谱）。</summary>
        internal static bool FocusReady(long pId)
        {
            return _instance != null && _instance._canvas != null &&
                   _instance._canvas.FocusId == pId && _instance._canvas.HasFocusInGraph;
        }

        internal static void RefreshPen()
        {
            if (_instance == null) return;
            _instance.SyncPenButtons();
            if (!_instance._snapshot && _instance._clan != null && _instance._canvas != null)
            {
                if (_instance._window != null) _instance._window.SetTitle(Title(_instance._clan));
                _instance._canvas.Show(_instance._clan, _instance._canvas.FocusId, _instance._personal);
                if (_instance._window != null) UiKit.ApplyFont(_instance._window.Frame);
            }
        }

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
        internal static void Open(Clan pClan, Transform pAnchor, Action<long> pOpenActor, long pFocusId,
                                  bool pFollowClan = true, bool pPersonal = false, Action pUserClosed = null)
        {
            if (pClan == null || pAnchor == null) return;

            if (_instance != null)
            {
                if (_instance._clan == pClan)
                {
                    _instance._followClan = pFollowClan;
                    _instance._personal = pPersonal;
                    _instance._userClosed = pUserClosed;
                    _instance.gameObject.SetActive(true);
                    _instance.transform.SetAsLastSibling();
                    _instance.Show(pClan, pFocusId);
                    return;
                }
                Close();
            }

            ClanLineageWindow shell = null;
            UiWindow window = UiWindow.OpenFullscreen(pAnchor, PlaqueStyle.Lineage, Title(pClan), delegate { OnWindowClosed(shell); });
            if (window == null) return;

            shell = window.gameObject.AddComponent<ClanLineageWindow>();
            shell._window = window;
            shell._clan = pClan;
            shell._owner = pAnchor.GetComponentInParent<ScrollWindow>();
            shell._openActor = pOpenActor;
            shell._followClan = pFollowClan;
            shell._personal = pPersonal;
            shell._userClosed = pUserClosed;
            _instance = shell;

            shell.Build();
            shell.Show(pClan, pFocusId);
            window.EnableResponsive(shell.Reflow);
        }

        private void Show(Clan pClan, long pFocusId)
        {
            if (_canvas == null) return;
            _clan = pClan;
            _snapshot = false;
            if (_window != null)
            {
                _window.SetTitle(Title(pClan));
                _window.SetSubtitle(UiKit.Localize(
                    _personal ? "cn_kin_personal_sub" : "cn_lineage_window_sub",
                    _personal ? "家谱 · 以本人为焦点，共用世系图" : "以始祖为根 · 法理世次与真实血缘图谱"));
            }
            _canvas.Show(pClan, pFocusId, _personal);
            if (pFocusId >= 0L) _canvas.Locate(pFocusId);
            SyncPenButtons();
            if (_window != null) UiKit.ApplyFont(_window.Frame);
        }

        /// <summary>
        /// 按账本快照开宗谱（Q44：本纪里的历史君主、已灭族的人也要能看谱）。
        ///
        /// 不要求活着的 Clan，也不从 clanName 猜 clanId：始祖由调用方从账本确定；
        /// 找不到时就传 pFounderOverride 或 -1，界面如实显示「始祖身份缺失」，
        /// 绝不用现任宗子冒充始祖（D23）。死者只允许谱内定位，不回调开人物面板。
        /// </summary>
        internal static void OpenSnapshot(KinGraph pGraph, long pFounderId, KinNode? pFounderOverride,
                                          long pFocusId, Transform pAnchor, Action<long> pOpenActor,
                                          bool pPersonal = false, Action pUserClosed = null, long pRoomClanId = -1L)
        {
            if (pGraph == null || pAnchor == null) return;

            if (_instance != null)
            {
                if (_instance._snapshot)
                {
                    _instance._personal = pPersonal;
                    _instance._userClosed = pUserClosed;
                    _instance.gameObject.SetActive(true);
                    _instance.transform.SetAsLastSibling();
                    _instance._canvas.ShowSnapshot(pGraph, pFounderId, pFounderOverride, pFocusId, pPersonal, pRoomClanId);
                    // 换一位君主重开时焦点要跟着走：ShowSnapshot 只落焦点，镜头还得再对一次。
                    if (pFocusId >= 0L) _instance._canvas.Locate(pFocusId);
                    if (_instance._window != null)
                    {
                        _instance._window.SetTitle(SnapshotTitle(pGraph, pFocusId));
                        _instance._window.SetSubtitle(UiKit.Localize(
                            pPersonal ? "cn_kin_personal_snapshot_sub" : "cn_lineage_snapshot_sub",
                            pPersonal ? "家谱 · 以本人为焦点 · 只读账本快照" : "只读账本快照 · 仅谱内定位"));
                        _instance.SyncPenButtons();
                        UiKit.ApplyFont(_instance._window.Frame);
                    }
                    return;
                }
                Close();
            }

            ClanLineageWindow shell = null;
            UiWindow window = UiWindow.OpenFullscreen(pAnchor, PlaqueStyle.Lineage, SnapshotTitle(pGraph, pFocusId),
                delegate { OnWindowClosed(shell); });
            if (window == null) return;

            shell = window.gameObject.AddComponent<ClanLineageWindow>();
            shell._window = window;
            shell._clan = null;
            shell._snapshot = true;
            shell._followClan = false;
            shell._openActor = pOpenActor;
            shell._owner = pAnchor.GetComponentInParent<ScrollWindow>();
            shell._personal = pPersonal;
            shell._userClosed = pUserClosed;
            _instance = shell;

            shell.Build();
            if (window != null)
                window.SetSubtitle(UiKit.Localize(
                    pPersonal ? "cn_kin_personal_snapshot_sub" : "cn_lineage_snapshot_sub",
                    pPersonal ? "家谱 · 以本人为焦点 · 只读账本快照" : "只读账本快照 · 仅谱内定位"));
            shell._canvas.ShowSnapshot(pGraph, pFounderId, pFounderOverride, pFocusId, pPersonal, pRoomClanId);
            if (pFocusId >= 0L) shell._canvas.Locate(pFocusId);
            shell.SyncPenButtons();
            if (window != null) UiKit.ApplyFont(window.Frame);
            window.EnableResponsive(shell.Reflow);
        }

        private static string SnapshotTitle(KinGraph pGraph, long pFocusId)
        {
            string name = string.Empty;
            KinNode node;
            if (pGraph != null && pFocusId >= 0L && pGraph.TryGet(pFocusId, out node)) name = node.name;
            string suffix = UiKit.Localize("cn_lineage_window_title", "世系图");
            return string.IsNullOrEmpty(name) ? suffix : name + " · " + suffix;
        }

        internal static void Close()
        {
            ClanLineageWindow shell = _instance;
            _instance = null;
            if (shell == null) return;

            // 程序内换窗/跟随宿主关窗：走 UiWindow 的回调，但不能算玩家关窗，
            // 否则下一次从同一人物进家谱会被当成「他刚关掉」而不再打开。
            shell._closedFromCode = true;
            if (shell._window != null) shell._window.Close();
            else UnityEngine.Object.Destroy(shell.gameObject);
        }

        /// <summary>窗口真正销毁时收尾：区分玩家关窗（回调家谱入口）与程序内换窗。</summary>
        private static void OnWindowClosed(ClanLineageWindow pShell)
        {
            if (pShell == null)
            {
                _instance = null;
                return;
            }
            if (_instance == pShell) _instance = null;
            if (pShell._closedFromCode) return;

            // 宿主人物面板被玩家关掉时整层一起收：这不是「玩家关掉了家谱」，
            // 不要记住此人，否则下次重新打开人物面板就再也弹不出家谱。
            if (pShell._owner != null && !pShell._owner.gameObject.activeInHierarchy) return;

            Action callback = pShell._userClosed;
            pShell._userClosed = null;
            if (callback != null) callback();
        }

        private void Build()
        {
            float contentWidth = _window.ContentWidth;
            float contentHeight = _window.ContentHeight;

            _canvas = ClanLineageCanvas.CreateForWindow(_window.Content, contentWidth, contentHeight,
                delegate(long pId)
                {
                    // 打开人物面板前先收起浮层，否则面板会被盖在这块全屏窗口下面。
                    Action<long> open = _openActor;
                    Close();
                    if (open != null) open(pId);
                });
            // 挪的是整块画布的根（工具区/视口/图例/状态行），不是视口本身（D29 那次错位）。
            ClanLineageCanvas.Place(_canvas.Host, 0f, 0f, contentWidth, contentHeight);
            if (_window.HeaderRight != null)
            {
                float btnY = (UiWindow.SlabHeaderHeight - UiToolbar.ButtonHeight) * 0.5f;
                _clanPen = UiToolbar.CompactButton(_window.HeaderRight, "cn_pen_clan",
                    HeavenlyPenModal.ClanLabel, 0f, btnY, OpenClan, UiToolbar.ButtonTone.Stone,
                    0f, UiToolbar.ButtonHeight, 12);
                _clanPen.rect.gameObject.SetActive(false);
                _heirPen = UiToolbar.CompactButton(_window.HeaderRight, "cn_pen_heir",
                    HeavenlyPenModal.HeirLabel, 0f, btnY, OpenHeir, UiToolbar.ButtonTone.Stone,
                    0f, UiToolbar.ButtonHeight, 12);
                _heirPen.rect.gameObject.SetActive(false);
                _more = UiToolbar.CompactButton(_window.HeaderRight, "cn_lineage_more",
                    UiKit.Localize("cn_mobile_more", "更多"), 0f, btnY, OpenMore);
                _more.rect.gameObject.SetActive(false);
            }
            UiKit.ApplyFont(_window.Frame);
        }

        private void Reflow()
        {
            if (_canvas == null || _window == null) return;
            _canvas.Reflow(_window.ContentWidth, _window.ContentHeight);
            SyncPenButtons();
            UiKit.ApplyFont(_window.Frame);
        }

        private void SyncPenButtons()
        {
            _penAvailable = HeavenlyPenModal.Available;
            _canClanPen = !_snapshot && HeavenlyPenModal.CanEditClan(_clan);
            Kingdom royal = !_snapshot ? HeavenlyPenModal.FindRoyalKingdomForClan(_clan) : null;
            _heirKingdomId = royal != null && royal.data != null ? royal.data.id : -1L;
            if (_window == null || _window.HeaderRight == null) return;

            const float btnGap = 6f;
            float slotW = _window.HeaderRight.sizeDelta.x;
            float btnY = (_window.HeaderRight.sizeDelta.y - UiToolbar.ButtonHeight) * 0.5f;

            bool wantHeir = royal != null && _heirPen != null;
            bool wantClan = _canClanPen && _clanPen != null;

            bool showHeir = false;
            bool showClan = false;
            bool overflow = (wantHeir ? _heirPen.width : 0f) + (wantClan ? _clanPen.width : 0f)
                + (wantHeir && wantClan ? btnGap : 0f) > slotW;
            if (_more != null)
            {
                _more.rect.gameObject.SetActive(overflow);
                _more.SetPosition(Mathf.Max(0f, slotW - _more.width), btnY);
            }
            if (overflow)
            {
                _clanPen?.rect.gameObject.SetActive(false);
                _heirPen?.rect.gameObject.SetActive(false);
                return;
            }

            if (wantHeir && wantClan)
            {
                if (slotW >= _clanPen.width + _heirPen.width + btnGap)
                {
                    showHeir = true;
                    showClan = true;
                }
                else if (slotW >= _clanPen.width)
                {
                    showClan = true;
                }
                else if (slotW >= _heirPen.width)
                {
                    showHeir = true;
                }
            }
            else if (wantHeir)
            {
                showHeir = slotW >= _heirPen.width;
            }
            else if (wantClan)
            {
                showClan = slotW >= _clanPen.width;
            }

            float cursorRight = slotW;
            if (_heirPen != null)
            {
                _heirPen.rect.gameObject.SetActive(showHeir);
                if (showHeir)
                {
                    cursorRight -= _heirPen.width;
                    _heirPen.SetPosition(Mathf.Max(0f, cursorRight), btnY);
                    cursorRight -= btnGap;
                }
            }
            if (_clanPen != null)
            {
                _clanPen.rect.gameObject.SetActive(showClan);
                if (showClan)
                {
                    cursorRight -= _clanPen.width;
                    _clanPen.SetPosition(Mathf.Max(0f, cursorRight), btnY);
                }
            }
        }

        private void OpenMore()
        {
            UiWindow menu = UiWindow.OpenModal(_window.Content, UiKit.Localize("cn_mobile_more", "更多"), 340f, 240f, null);
            if (menu == null) return;
            float y = 18f;
            if (_canClanPen)
            {
                UiToolbar.CompactButton(menu.Content, "cn_pen_clan", HeavenlyPenModal.ClanLabel, 16f, y,
                    () => { menu.Close(); OpenClan(); }, UiToolbar.ButtonTone.Stone, menu.ContentWidth - 32f, UiPalette.TouchActionHeight);
                y += 54f;
            }
            if (!_snapshot && HeavenlyPenModal.FindRoyalKingdomForClan(_clan) != null)
                UiToolbar.CompactButton(menu.Content, "cn_pen_heir", HeavenlyPenModal.HeirLabel, 16f, y,
                    () => { menu.Close(); OpenHeir(); }, UiToolbar.ButtonTone.Stone, menu.ContentWidth - 32f, UiPalette.TouchActionHeight);
        }

        private void OpenClan()
        {
            if (_window == null || _window.Content == null || _snapshot) return;
            if (HeavenlyPenModal.CanEditClan(_clan)) HeavenlyPenModal.OpenClan(_window.Content, _clan);
        }

        private void OpenHeir()
        {
            if (_window == null || _window.Content == null || _snapshot) return;
            Kingdom royal = HeavenlyPenModal.FindRoyalKingdomForClan(_clan);
            if (royal != null) HeavenlyPenModal.OpenHeir(_window.Content, royal);
        }

        private static string Title(Clan pClan)
        {
            string name = pClan == null ? null : pClan.name;
            return string.IsNullOrEmpty(name)
                ? UiKit.Localize("cn_lineage_window_title", "世系图")
                : name + " · " + UiKit.Localize("cn_lineage_window_title", "世系图");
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
            if (_followClan && _clan != null && SelectedMetas.selected_clan != _clan)
            {
                Close();
                return;
            }
            bool gateChanged = HeavenlyPenModal.GateChanged(ref _penAvailable);
            bool canClan = !_snapshot && HeavenlyPenModal.CanEditClan(_clan);
            Kingdom royal = !_snapshot ? HeavenlyPenModal.FindRoyalKingdomForClan(_clan) : null;
            long royalId = royal != null && royal.data != null ? royal.data.id : -1L;
            if (gateChanged || canClan != _canClanPen || royalId != _heirKingdomId) SyncPenButtons();
        }
    }
}
