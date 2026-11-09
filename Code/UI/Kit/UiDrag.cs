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
    /// 指针在目标父级坐标里求差，同时适配画布缩放与事件相机。
    /// </summary>
    internal sealed class UiDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        /// <summary>拖到边上时至少留这么多（参考单位）在画布内，免得窗被推到屏幕外找不回来。</summary>
        private const float KeepVisible = 22f;

        private RectTransform _target;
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
            drag._pointer = Vector2.zero;
            drag._dragging = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (_target == null) return;
            _dragging = true;
            _pointer = eventData.position;
            _target.parent.SetAsLastSibling();
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_dragging || _target == null) return;

            RectTransform area = _target.parent as RectTransform;
            Vector2 previous, current;
            if (area == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(area, _pointer,
                    eventData.pressEventCamera, out previous) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(area, eventData.position,
                    eventData.pressEventCamera, out current)) return;
            _pointer = eventData.position;
            _target.anchoredPosition += current - previous;
            ClampToArea();
        }

        internal void ClampToArea()
        {
            if (_target == null) return;
            RectTransform area = _target.parent as RectTransform;
            if (area == null) return;
            // 把手必须完整留在纵向范围，横向至少保留一个可点区域。只夹框边会丢失把手。
            Bounds handle = RectTransformUtility.CalculateRelativeRectTransformBounds(area, transform);
            float visible = Mathf.Min(KeepVisible * _target.localScale.x, handle.size.x, area.rect.width);
            Vector2 shift = Vector2.zero;
            if (handle.max.x < area.rect.xMin + visible) shift.x = area.rect.xMin + visible - handle.max.x;
            else if (handle.min.x > area.rect.xMax - visible) shift.x = area.rect.xMax - visible - handle.min.x;
            if (handle.min.y < area.rect.yMin) shift.y = area.rect.yMin - handle.min.y;
            else if (handle.max.y > area.rect.yMax) shift.y = area.rect.yMax - handle.max.y;
            _target.anchoredPosition += shift;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            _dragging = false;
        }
    }
}
