using UnityEngine;
using UnityEngine.EventSystems;
using Chinese_Name.ui.kit;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 卡片上的手势转发目标（Q48 同构）。卡片命中层的原版 EventTrigger 实现了拖拽/滚轮接口，
    /// UGUI 命中它就不再向上冒泡，所以卡片上另挂 <see cref="KinPanRelay"/> 把事件转回视图。
    /// 谱面页由 <see cref="KinPanInput"/> 实现，世系画布由 <see cref="ClanLineageCanvas"/> 实现——
    /// 凡自带平迁状态机的视图都接这一套，转发组件不必认识具体类。
    /// </summary>
    internal interface IPanTarget
    {
        void PanBegin(PointerEventData pEvent);
        void PanMove(PointerEventData pEvent);
        void PanEnd(PointerEventData pEvent);
        void PanScroll(PointerEventData pEvent);
    }

    /// <summary>
    /// 谱面平移与缩放手势（Q48 / Q54）：中键（桌面）或单指拖动平移，滚轮缩放，触屏双指捏合，都不挪窗、不换焦点。
    ///
    /// 之前家谱只有一个 <c>RectMask2D</c>：裁剪有了，可平移的输入链根本不存在——
    /// 拖动事件要么被卡片上的原版 EventTrigger 接走（它实现了拖拽接口），要么落在没有
    /// 处理者的背景上，什么都不会发生。这里把「手势」与「谱面」分开：
    /// 手势挂在固定不动的 viewport 上，平移与缩放都作用在它内部的 content 根上。
    ///
    /// 左键也接受拖动：UGUI 只在超过拖拽阈值后才发 BeginDrag，所以单击换焦点与拖动画布
    /// 天然互斥（与宗谱画布同一套判断）。拖动一开始就把 eligibleForClick 关掉，
    /// 松手不会误触发卡片点击；结束时再记 0.15 秒，防同一帧的点击补刀。
    ///
    /// 缩放只改 content 的 localScale（与宗谱画布同法），不重排卡片：卡片的字号、头像、
    /// 内边距是一套固定像素，重排会各自错位，整块缩放至少版式一致。
    /// </summary>
    internal sealed class KinPanInput : MonoBehaviour,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler, IPanTarget
    {
        internal RectTransform viewport;
        internal RectTransform content;

        private Vector2 _origin;
        private Vector2 _start;
        private bool _dragging;
        private float _zoom = 1f;

        /// <summary>捏合中的两指中点（viewport 本地坐标）与上一帧指距。</summary>
        private bool _pinching;
        private float _pinchDistance;
        private Vector2 _pinchCenter;

        /// <summary>两指捏合的够格判定（见 <see cref="PinchTouches"/>）。</summary>
        private readonly PinchTouches _pinchTouches = new PinchTouches();

        /// <summary>事件相机用到的画布，只解析一次（N6）。</summary>
        private Canvas _eventCanvas;
        private bool _eventCanvasResolved;

        /// <summary>拖动结束后的点击抑制截止时间（unscaled）。</summary>
        internal float SuppressClickUntil;

        internal bool Dragging { get { return _dragging; } }

        internal static bool IsPanButton(PointerEventData pEvent)
        {
            return pEvent.button == PointerEventData.InputButton.Middle ||
                   pEvent.button == PointerEventData.InputButton.Left;
        }

        /// <summary>拖动是否应当被当成「手势」——滚轮只缩放，不算拖动。</summary>
        internal bool ShouldSuppressClick
        {
            get { return _dragging || _pinching || Time.unscaledTime < SuppressClickUntil; }
        }

        public void OnBeginDrag(PointerEventData pEvent) { Begin(pEvent); }
        public void OnDrag(PointerEventData pEvent) { Move(pEvent); }
        public void OnEndDrag(PointerEventData pEvent) { End(pEvent); }

        // 卡片转发入口：语义与上面三个 On* 完全一致，只是调用方是 KinPanRelay 而不是 EventSystem。
        public void PanBegin(PointerEventData pEvent) { Begin(pEvent); }
        public void PanMove(PointerEventData pEvent) { Move(pEvent); }
        public void PanEnd(PointerEventData pEvent) { End(pEvent); }
        public void PanScroll(PointerEventData pEvent) { OnScroll(pEvent); }

        /// <summary>
        /// 滚轮缩放：以指针位置为锚点，缩放前后指针下的那一点不动。
        /// 事件必须在 viewport 上接住——UGUI 的 ExecuteHierarchy 找到第一个处理者就停，
        /// 卡片命中的原版 EventTrigger 也算处理者，所以卡片另由 <see cref="KinPanRelay"/> 转发。
        /// </summary>
        public void OnScroll(PointerEventData pEvent)
        {
            if (pEvent == null || viewport == null || content == null) return;

            Vector2 local;
            if (!LocalPoint(pEvent.position, pEvent.enterEventCamera, out local)) return;

            ZoomAt(local, _zoom * Mathf.Pow(PanZoomMath.ScrollStep, pEvent.scrollDelta.y));
            pEvent.Use();
        }

        /// <summary>
        /// pPoint 是 viewport 本地坐标（左上原点、y 向上为负）。指针下的谱面点换算到 content
        /// 空间后固定不动，缩放后重新夹住，避免放大时把谱面推出视口。
        /// </summary>
        private void ZoomAt(Vector2 pPoint, float pZoom)
        {
            if (content == null || viewport == null) return;

            float next = PanZoomMath.ClampZoom(pZoom);
            if (Mathf.Abs(next - _zoom) < PanZoomMath.ZoomSlack) return;

            Vector2 offset = content.anchoredPosition;
            Vector2 anchored = new Vector2(
                PanZoomMath.OffsetForPoint(pPoint.x, offset.x, _zoom, next),
                PanZoomMath.OffsetForPoint(pPoint.y, offset.y, _zoom, next));

            _zoom = next;
            content.localScale = new Vector3(_zoom, _zoom, 1f);
            content.anchoredPosition = Clamp(anchored);
        }

        private void Update()
        {
            if (viewport == null || content == null) return;
            UpdatePinch();
        }

        /// <summary>
        /// 双指捏合缩放，与宗谱画布（ClanLineageCanvas.UpdatePinch）同一套口径：
        /// 两指都必须在视口内起手才算捏合；中点的位移转成平移，指距的比例转成倍率，
        /// 缩放以中点为锚——捏着哪一点，哪一点不动。捏合全程抑制卡片误点，
        /// 结束时若还剩一根手指按着，就把它当作新的拖动起点，续拖不跳变。
        /// </summary>
        private void UpdatePinch()
        {
            Camera camera = EventCamera();
            Touch first;
            Touch second;
            int held;
            if (!_pinchTouches.Sample(viewport, camera, out first, out second, out held))
            {
                if (_pinching)
                {
                    SuppressClickUntil = Time.unscaledTime + 0.2f;
                    if (held == 1 && _dragging)
                    {
                        Vector2 local;
                        if (LocalPoint(first.position, camera, out local))
                        {
                            _start = local;
                            _origin = content.anchoredPosition;
                        }
                    }
                }
                _pinching = false;
                return;
            }

            Vector2 a;
            Vector2 b;
            LocalPoint(first.position, camera, out a);
            LocalPoint(second.position, camera, out b);
            Vector2 center = (a + b) * 0.5f;
            float distance = Vector2.Distance(a, b);
            if (_pinching && _pinchDistance > 1f)
            {
                content.anchoredPosition = Clamp(content.anchoredPosition + (center - _pinchCenter));
                ZoomAt(center, _zoom * distance / _pinchDistance);
            }
            _pinching = true;
            _pinchDistance = distance;
            _pinchCenter = center;
            SuppressClickUntil = Time.unscaledTime + 0.2f;
        }

        /// <summary>与宗谱画布同法：Overlay 画布没有事件相机，其余取 worldCamera。</summary>
        private Camera EventCamera()
        {
            if (!_eventCanvasResolved)
            {
                _eventCanvas = GetComponentInParent<Canvas>();
                _eventCanvasResolved = true;
            }
            return UiKit.EventCamera(_eventCanvas);
        }

        private void OnDisable()
        {
            _pinchTouches.Reset();
            _pinching = false;
            _dragging = false;
        }

        /// <summary>回到 1 倍并重新居中。</summary>
        internal void ResetView()
        {
            _zoom = 1f;
            if (content != null) content.localScale = Vector3.one;
            ResetPan();
        }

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
            // 两指阶段交给捏合：这一指的位移不算平移，避免与 ZoomAt 互相踩。
            if (_pinching || Input.touchCount > 1) return;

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

        /// <summary>重画之后把谱面摆回正中（倍率不动）。</summary>
        internal void ResetPan()
        {
            if (content == null) return;
            content.anchoredPosition = Center();
            _dragging = false;
        }

        /// <summary>
        /// 把谱面平移夹在「还看得见」的范围内。
        /// content 的矩形永远等于 viewport（卡片是绝对定位的，可以画到矩形外），
        /// 所以不能拿 content.rect 算，要按子物体的实际包围盒；
        /// 包围盒是 content 空间里的未缩放尺寸，摆到屏幕上还要乘 <see cref="_zoom"/>。
        /// 规则见 <see cref="PanZoomMath.ClampAxis"/>：自由平移，只留一条边在视口里。
        /// </summary>
        private Vector2 Clamp(Vector2 pPosition)
        {
            float minX, maxX, minY, maxY;
            if (!Measure(out minX, out maxX, out minY, out maxY)) return pPosition;

            // 视口坐标：顶边 0、左边 0；x 落在 [0,W]，y 落在 [-H,0]。
            // content 左上锚定，平移量就是 anchoredPosition；content 空间点 p 画在
            // anchoredPosition + p * zoom 处。
            Rect area = viewport.rect;
            return new Vector2(
                PanZoomMath.ClampAxis(pPosition.x, area.xMin, area.xMax, minX, maxX, _zoom),
                PanZoomMath.ClampAxis(pPosition.y, area.yMin, area.yMax, minY, maxY, _zoom));
        }

        /// <summary>把谱面摆到视口正中（开窗、换焦点、复位视角）。</summary>
        private Vector2 Center()
        {
            float minX, maxX, minY, maxY;
            if (!Measure(out minX, out maxX, out minY, out maxY)) return Vector2.zero;

            Rect area = viewport.rect;
            return new Vector2(
                PanZoomMath.CenterAxis(area.xMin, area.xMax, minX, maxX, _zoom),
                PanZoomMath.CenterAxis(area.yMin, area.yMax, minY, maxY, _zoom));
        }

        /// <summary>
        /// 谱面的实际包围盒（content 空间、未缩放）。卡片是中心锚点 + localScale 定位的，
        /// 包围盒按缩放后的实际尺寸算，否则会多留一圈空白（80×104 的卡片缩到 0.78 才 62×81）。
        /// </summary>
        private bool Measure(out float pMinX, out float pMaxX, out float pMinY, out float pMaxY)
        {
            pMinX = pMaxX = pMinY = pMaxY = 0f;
            if (viewport == null || content == null) return false;
            if (viewport.rect.width < 1f || viewport.rect.height < 1f) return false;

            bool any = false;
            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform child = content.GetChild(i) as RectTransform;
                if (child == null) continue;
                // 重画时旧谱面是「先关掉、帧尾再销毁」：这帧还在 childCount 里，
                // 算进包围盒会把居中的结果拉到上一张谱的位置上。
                if (!child.gameObject.activeSelf) continue;

                Rect rect = child.rect;
                Vector3 scale = child.localScale;
                float left = child.anchoredPosition.x + rect.xMin * scale.x;
                float right = child.anchoredPosition.x + rect.xMax * scale.x;
                float bottom = child.anchoredPosition.y + rect.yMin * scale.y;
                float top = child.anchoredPosition.y + rect.yMax * scale.y;
                if (!any)
                {
                    pMinX = left;
                    pMaxX = right;
                    pMinY = bottom;
                    pMaxY = top;
                    any = true;
                    continue;
                }

                if (left < pMinX) pMinX = left;
                if (right > pMaxX) pMaxX = right;
                if (bottom < pMinY) pMinY = bottom;
                if (top > pMaxY) pMaxY = top;
            }

            return any;
        }

        private bool LocalPoint(Vector2 pScreen, Camera pCamera, out Vector2 pPoint)
        {
            pPoint = Vector2.zero;
            if (viewport == null) return false;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, pScreen, pCamera, out pPoint);
        }
    }

    /// <summary>
    /// 卡片上的手势转发：卡片命中层自带原版 TipButton 的 EventTrigger（它实现了拖拽与滚轮接口），
    /// UGUI 的 ExecuteHierarchy 命中到它就停，不再往上冒泡，所以从卡片上起手会拖不动、缩不动谱面。
    /// 这个组件与 EventTrigger 挂在同一物体上，UGUI 会把拖拽事件同时发给两者，转发即可；
    /// 滚轮是 ExecuteHierarchy 逐个向上找处理者，同一物体上找到我们就不再往上，同样转发。
    /// 卡片自己的 Button 点击仍按 <see cref="KinPanInput"/> 的取消逻辑处理。
    /// </summary>
    internal sealed class KinPanRelay : MonoBehaviour,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        internal IPanTarget target;

        internal static void Attach(GameObject pTarget, IPanTarget pPan)
        {
            if (pTarget == null || pPan == null) return;
            KinPanRelay relay = pTarget.GetComponent<KinPanRelay>();
            if (relay == null) relay = pTarget.AddComponent<KinPanRelay>();
            relay.target = pPan;
        }

        public void OnBeginDrag(PointerEventData pEvent)
        {
            if (target != null) target.PanBegin(pEvent);
        }

        public void OnDrag(PointerEventData pEvent)
        {
            if (target != null) target.PanMove(pEvent);
        }

        public void OnEndDrag(PointerEventData pEvent)
        {
            if (target != null) target.PanEnd(pEvent);
        }

        public void OnScroll(PointerEventData pEvent)
        {
            if (target != null) target.PanScroll(pEvent);
        }
    }
}
