using UnityEngine;
using UnityEngine.EventSystems;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 谱面平移手势（Q48）：中键（桌面）或单指拖动时只平移谱内容，不挪窗、不换焦点。
    ///
    /// 之前家谱只有一个 <c>RectMask2D</c>：裁剪有了，可平移的输入链根本不存在——
    /// 拖动事件要么被卡片上的原版 EventTrigger 接走（它实现了拖拽接口），要么落在没有
    /// 处理者的背景上，什么都不会发生。这里把「手势」与「谱面」分开：
    /// 手势挂在固定不动的 viewport 上，移动的是它内部的 content 根。
    ///
    /// 左键也接受拖动：UGUI 只在超过拖拽阈值后才发 BeginDrag，所以单击换焦点与拖动画布
    /// 天然互斥（与宗谱画布同一套判断）。拖动一开始就把 eligibleForClick 关掉，
    /// 松手不会误触发卡片点击；结束时再记 0.15 秒，防同一帧的点击补刀。
    /// </summary>
    internal sealed class KinPanInput : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal RectTransform viewport;
        internal RectTransform content;

        private Vector2 _origin;
        private Vector2 _start;
        private bool _dragging;

        /// <summary>拖动结束后的点击抑制截止时间（unscaled）。</summary>
        internal float SuppressClickUntil;

        internal bool Dragging { get { return _dragging; } }

        internal static bool IsPanButton(PointerEventData pEvent)
        {
            return pEvent.button == PointerEventData.InputButton.Middle ||
                   pEvent.button == PointerEventData.InputButton.Left;
        }

        /// <summary>拖动是否应当被当成「手势」——只认两种键，滚轮不缩不挪。</summary>
        internal bool ShouldSuppressClick
        {
            get { return _dragging || Time.unscaledTime < SuppressClickUntil; }
        }

        public void OnBeginDrag(PointerEventData pEvent) { Begin(pEvent); }
        public void OnDrag(PointerEventData pEvent) { Move(pEvent); }
        public void OnEndDrag(PointerEventData pEvent) { End(pEvent); }

        internal void Begin(PointerEventData pEvent)
        {
            if (!IsPanButton(pEvent)) return;
            if (viewport == null || content == null) return;

            Vector2 local;
            if (!LocalPoint(pEvent.position, pEvent.pressEventCamera, out local)) return;

            _dragging = true;
            _start = local;
            _origin = content.anchoredPosition;
            pEvent.eligibleForClick = false;
        }

        internal void Move(PointerEventData pEvent)
        {
            if (!_dragging || content == null) return;

            Vector2 local;
            if (!LocalPoint(pEvent.position, pEvent.pressEventCamera, out local)) return;

            content.anchoredPosition = _origin + (local - _start);
            pEvent.eligibleForClick = false;
        }

        internal void End(PointerEventData pEvent)
        {
            _dragging = false;
            SuppressClickUntil = Time.unscaledTime + 0.15f;
            if (pEvent != null) pEvent.eligibleForClick = false;
        }

        /// <summary>换焦点、重画之后把谱面摆回正中。</summary>
        internal void ResetPan()
        {
            if (content == null) return;
            content.anchoredPosition = Vector2.zero;
            _dragging = false;
        }

        private bool LocalPoint(Vector2 pScreen, Camera pCamera, out Vector2 pPoint)
        {
            pPoint = Vector2.zero;
            if (viewport == null) return false;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, pScreen, pCamera, out pPoint);
        }
    }

    /// <summary>
    /// 卡片上的手势转发：卡片命中层自带原版 TipButton 的 EventTrigger（它实现了拖拽接口），
    /// UGUI 命中到卡片就不再往上冒泡，所以中键从卡片上起手会拖不动谱面。
    /// 这个组件与 EventTrigger 挂在同一物体上，UGUI 会把拖拽事件同时发给两者，转发即可；
    /// 卡片自己的 Button 点击仍按 <see cref="KinPanInput"/> 的取消逻辑处理。
    /// </summary>
    internal sealed class KinPanRelay : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal KinPanInput target;

        internal static void Attach(GameObject pTarget, KinPanInput pPan)
        {
            if (pTarget == null || pPan == null) return;
            KinPanRelay relay = pTarget.GetComponent<KinPanRelay>();
            if (relay == null) relay = pTarget.AddComponent<KinPanRelay>();
            relay.target = pPan;
        }

        public void OnBeginDrag(PointerEventData pEvent)
        {
            if (target != null) target.Begin(pEvent);
        }

        public void OnDrag(PointerEventData pEvent)
        {
            if (target != null) target.Move(pEvent);
        }

        public void OnEndDrag(PointerEventData pEvent)
        {
            if (target != null) target.End(pEvent);
        }
    }
}
