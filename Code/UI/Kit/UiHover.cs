using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// 行底色的鼠标悬停反馈（Q17：原版 KeyValueField 的统计行，鼠标放上去会提一档亮度）。
    ///
    /// UGUI 的 Button 自带 Transition.ColorTint，但那只在按下/选中时变色，
    /// 悬停要靠 IPointerEnter/Exit。这里不改 Button，只在两个回调里换 Image.color，
    /// 所以「整行可点」的行与「只是列表项」的行可以用同一套。
    ///
    /// 悬停色从原色插值到淡金：原版的行底色本来就是纸底的深浅两档，
    /// 直接给一个固定颜色会在深档行上变成色块，插值才不会突兀。
    /// </summary>
    internal sealed class UiHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        /// <summary>悬停时往这个颜色上靠：原版高亮的淡金。</summary>
        private static readonly Color HoverTint = new Color(1f, 0.88f, 0.56f, 0.18f);

        private Graphic _target;
        private Color _base;
        private Color _hover;

        /// <summary>给 pTarget 的底色挂上悬停反馈；同一物体重复调用只会刷新颜色，不会叠组件。</summary>
        internal static void Attach(Graphic pTarget, Color pBase)
        {
            if (pTarget == null) return;
            Attach(pTarget, pBase, Color.Lerp(pBase, HoverTint, 0.75f));
        }

        /// <summary>指定悬停色（原版表格用 KeyValueField 的 #3A3C36，不走淡金插值）。</summary>
        internal static void Attach(Graphic pTarget, Color pBase, Color pHover)
        {
            if (pTarget == null) return;

            UiHover hover = pTarget.GetComponent<UiHover>();
            if (hover == null) hover = pTarget.gameObject.AddComponent<UiHover>();

            hover._target = pTarget;
            hover._base = pBase;
            hover._hover = pHover;
        }

        public void OnPointerEnter(PointerEventData pEvent)
        {
            if (_target != null) _target.color = _hover;
        }

        public void OnPointerExit(PointerEventData pEvent)
        {
            if (_target != null) _target.color = _base;
        }

        private void OnDisable()
        {
            // 行被销毁或复用时把底色还原：否则关窗时停在同一行上，下次打开第一行是亮的。
            if (_target != null) _target.color = _base;
        }
    }
}
