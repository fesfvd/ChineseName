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

            // 夹住谱面：旧版无条件跟指针，能把整张谱拖出视口、只剩空白且没有归位键。
            content.anchoredPosition = Clamp(_origin + (local - _start));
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
            content.anchoredPosition = Clamp(Vector2.zero);
            _dragging = false;
        }

        /// <summary>
        /// 把谱面平移夹在「内容还留在视口里」的范围内。
        /// content 的矩形永远等于 viewport（卡片是绝对定位的，可以画到矩形外），
        /// 所以不能拿 content.rect 算，要按子物体的实际包围盒：
        /// 不满一屏的轴锁 0（维持顶部对齐的观感，也不许拖出空白）；
        /// 超过一屏的轴只允许在「顶边/底边刚好贴住视口」之间移动。
        /// </summary>
        private Vector2 Clamp(Vector2 pPosition)
        {
            if (viewport == null || content == null) return pPosition;

            float viewWidth = viewport.rect.width;
            float viewHeight = viewport.rect.height;
            if (viewWidth < 1f || viewHeight < 1f) return pPosition;

            bool any = false;
            float minX = 0f, maxX = 0f, minY = 0f, maxY = 0f;
            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform child = content.GetChild(i) as RectTransform;
                if (child == null) continue;

                // 卡片是中心锚点 + localScale（NodeScale）定位的：包围盒要按缩放后的
                // 实际尺寸算，否则会多留一圈空白（80×104 的卡片缩到 0.78 才 62×81）。
                Rect rect = child.rect;
                Vector3 scale = child.localScale;
                float left = child.anchoredPosition.x + rect.xMin * scale.x;
                float right = child.anchoredPosition.x + rect.xMax * scale.x;
                float bottom = child.anchoredPosition.y + rect.yMin * scale.y;
                float top = child.anchoredPosition.y + rect.yMax * scale.y;
                if (!any)
                {
                    minX = left;
                    maxX = right;
                    minY = bottom;
                    maxY = top;
                    any = true;
                    continue;
                }

                if (left < minX) minX = left;
                if (right > maxX) maxX = right;
                if (bottom < minY) minY = bottom;
                if (top > maxY) maxY = top;
            }

            if (!any) return Vector2.zero;

            // 视口坐标：顶边 0、左边 0；向右、向下为正负各半（x∈[0,W]，y∈[-H,0]）。
            // content 左上锚定，平移量就是 anchoredPosition。
            float x = maxX - minX > viewWidth ? Mathf.Clamp(pPosition.x, viewWidth - maxX, -minX) : 0f;
            float y = maxY - minY > viewHeight ? Mathf.Clamp(pPosition.y, -maxY, -viewHeight - minY) : 0f;
            return new Vector2(x, y);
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
