using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// 双击命中区：单击延后到双击窗口结束再执行，第二次点击落在同一物体上则改判双击。
    ///
    /// 为什么不直接读 PointerEventData.clickCount：触屏输入模块不保证累加双击。
    /// 为什么单击要延迟：本纪的单击会展开/收起整卷并重建行，第一次点击立刻重建，
    /// 第二次就点不到同一个物体了（与 ClanLineageCanvas 的 0.28 秒延迟同一取舍）。
    /// </summary>
    internal sealed class UiDoubleClick : MonoBehaviour, IPointerDownHandler, IPointerClickHandler
    {
        private const float DoubleClickWindow = 0.3f;

        private Action _single;
        private Action _double;
        private float _firstClickTime;
        private bool _pending;

        internal static void Attach(GameObject pTarget, Action pSingle, Action pDouble)
        {
            if (pTarget == null) return;

            UiDoubleClick handler = pTarget.GetComponent<UiDoubleClick>();
            if (handler == null) handler = pTarget.AddComponent<UiDoubleClick>();
            handler._single = pSingle;
            handler._double = pDouble;
            handler._pending = false;
        }

        // UGUI 必须让按下和点击命中同一个物体；否则外层 Button 会夺走 pointerPress。
        // 不实现拖动接口，ScrollRect 仍接管拖动并取消本次点击。
        public void OnPointerDown(PointerEventData pEvent) { }

        public void OnPointerClick(PointerEventData pEvent)
        {
            if (pEvent.button != PointerEventData.InputButton.Left) return;

            if (_pending && Time.unscaledTime - _firstClickTime <= DoubleClickWindow)
            {
                _pending = false;
                if (_double != null) _double();
                return;
            }

            _pending = true;
            _firstClickTime = Time.unscaledTime;
        }

        private void Update()
        {
            if (!_pending) return;
            if (Time.unscaledTime - _firstClickTime < DoubleClickWindow) return;

            _pending = false;
            if (_single != null) _single();
        }

        private void OnDisable()
        {
            _pending = false;
        }
    }
}
