using System;
using Chinese_Name.ui.kit;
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

        internal static bool IsOpen { get { return _instance != null; } }

        internal static void Open(Clan pClan, Transform pAnchor, Action<long> pOpenActor)
        {
            Open(pClan, pAnchor, pOpenActor, -1L);
        }

        /// <summary>pFocusId &gt;= 0 时打开后直接把该人物放到视口中心。</summary>
        internal static void Open(Clan pClan, Transform pAnchor, Action<long> pOpenActor, long pFocusId)
        {
            if (pClan == null || pAnchor == null) return;

            if (_instance != null)
            {
                if (_instance._clan == pClan)
                {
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
            _instance = shell;

            shell.Build(pAnchor);
            shell.Show(pClan, pFocusId);
        }

        private void Show(Clan pClan, long pFocusId)
        {
            if (_canvas == null) return;
            _clan = pClan;
            if (_window != null) _window.SetTitle(Title(pClan));
            _canvas.Show(pClan);
            if (pFocusId >= 0L) _canvas.Locate(pFocusId);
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
            if (_clan == null)
            {
                Close();
                return;
            }
            if (SelectedMetas.selected_clan != _clan) Close();
        }
    }
}
