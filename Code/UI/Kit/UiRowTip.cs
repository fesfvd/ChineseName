using UnityEngine;
using UnityEngine.EventSystems;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// 行工具提示：与 TipButton 显示同一套 TooltipData，但**不往物体上挂 EventTrigger**。
    ///
    /// TipButton.Start() 会走 ButtonExtensions.OnHover，给同一个 GameObject 加 EventTrigger；
    /// 而 EventTrigger 实现了 IBeginDragHandler / IDragHandler / IScrollHandler 等全部接口，
    /// UGUI 的 ExecuteEvents.GetEventHandler 命中它就不再往上冒泡——行内的滚轮与拖动全被吃掉
    /// （Q42：鼠标停在姓名/帝系文字上就滚不动、中间拖不动）。
    ///
    /// 这里只用 IPointerEnter / Exit / Click 三个纯指针接口，它们不影响拖动与滚轮的命中链：
    /// 按下仍由行/父级 ScrollRect 接，拖过阈值后 UGUI 因 pointerPress != pointerDrag 自动取消点击。
    /// 悬停与点击的显示内容、类型（"tip"）与 TipButton 完全一致，观感不变。
    /// </summary>
    internal sealed class UiRowTip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerClickHandler
    {
        internal string title;
        internal string description;

        /// <summary>给 pTarget 挂（或刷新）行提示；同一物体重复调用只换文案，不叠组件。</summary>
        internal static UiRowTip Attach(GameObject pTarget, string pTitle, string pDescription)
        {
            if (pTarget == null) return null;

            UiRowTip tip = pTarget.GetComponent<UiRowTip>();
            if (tip == null) tip = pTarget.AddComponent<UiRowTip>();
            tip.title = pTitle ?? string.Empty;
            tip.description = pDescription ?? string.Empty;
            return tip;
        }

        public void OnPointerEnter(PointerEventData pEvent)
        {
            Show();
        }

        public void OnPointerExit(PointerEventData pEvent)
        {
            Tooltip.hideTooltip();
        }

        public void OnPointerClick(PointerEventData pEvent)
        {
            // 触屏没有悬停，点一下才出提示（与 TipButton.showOnClick 一致）。
            Show();
        }

        private void Show()
        {
            if (!Config.tooltips_active) return;
            if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(description)) return;

            TooltipData data = new TooltipData
            {
                tip_name = title,
                tip_description = description
            };
            Tooltip.show(gameObject, "tip", data);
        }
    }
}
