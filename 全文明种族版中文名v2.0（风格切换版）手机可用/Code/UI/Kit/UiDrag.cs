using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// 按住标题牌把整扇窗拖走（Q13：家谱窗不能动，挡住地图只能关掉再开）。
    ///
    /// UGUI 没有内置拖动：拖拽事件只发给「自己实现了 IDragHandler、并且挂了可射线 Graphic」的物体，
    /// 所以由标题牌接事件，再去搬框的 anchoredPosition。框在画布中心锚定，搬的是相对位移。
    /// 位移用「像素差 ÷ canvas.scaleFactor」换算，刘海屏/不同分辨率下手感一致。
    /// </summary>
    internal sealed class UiDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        /// <summary>拖到边上时至少留这么多（参考单位）在画布内，免得窗被推到屏幕外找不回来。</summary>
        private const float KeepVisible = 96f;

        private RectTransform _target;
        private Canvas _canvas;
        private Vector2 _pointer;
        private bool _dragging;

        /// <summary>把 pTarget 的拖动权交给 pHandle：pHandle 通常是标题牌的那张 Image。</summary>
        internal static void Attach(Graphic pHandle, RectTransform pTarget)
        {
            if (pHandle == null || pTarget == null) return;

            // 标题牌原本 raycastTarget = false（纯装饰），不打开就永远收不到拖拽事件。
            pHandle.raycastTarget = true;

            UiDrag drag = pHandle.gameObject.GetComponent<UiDrag>();
            if (drag == null) drag = pHandle.gameObject.AddComponent<UiDrag>();
            drag._target = pTarget;
            drag._canvas = pTarget.GetComponentInParent<Canvas>();
            drag._pointer = Vector2.zero;
            drag._dragging = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (_target == null) return;
            _dragging = true;
            _pointer = eventData.position;
            _target.SetAsLastSibling();
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_dragging || _target == null) return;

            float scale = _canvas != null && _canvas.scaleFactor > 0.01f ? _canvas.scaleFactor : 1f;
            Vector2 delta = (eventData.position - _pointer) / scale;
            _pointer = eventData.position;

            Vector2 next = _target.anchoredPosition + delta;
            RectTransform area = _target.parent as RectTransform;
            if (area != null)
            {
                float limitX = Mathf.Max(0f, (area.rect.width + _target.rect.width) * 0.5f - KeepVisible);
                float limitY = Mathf.Max(0f, (area.rect.height + _target.rect.height) * 0.5f - KeepVisible);
                next.x = Mathf.Clamp(next.x, -limitX, limitX);
                next.y = Mathf.Clamp(next.y, -limitY, limitY);
            }

            _target.anchoredPosition = next;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            _dragging = false;
        }
    }
}
