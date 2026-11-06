using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit;

/// <summary>
/// 视觉令牌的唯一来源。色板、字号、行高、间距都从这里取——UI 里不许再写裸字面量。
///
/// 以前这些值散在 ClanPanelUi 与各页面里，同一块漆底在页签、卡片、按钮上各写一遍，
/// 改一次颜色要翻五个文件。现在只有这里一份，页面只写「用哪一档」。
/// 颜色与尺度的语义见 docs/UI_DESIGN_SYSTEM.md 第二至四节。
/// </summary>
internal static class UiPalette
{
    // ---------------------------------------------------------------- 色

    /// <summary>正文米白。</summary>
    internal static readonly Color Text = new Color(0.96f, 0.93f, 0.84f, 1f);

    /// <summary>次要文字、列头、说明。</summary>
    internal static readonly Color Muted = new Color(0.78f, 0.74f, 0.63f, 1f);

    /// <summary>名号、选中标签、重点。只做文字色，不做底色。</summary>
    internal static readonly Color Gold = new Color(1f, 0.79f, 0.36f, 1f);

    /// <summary>普通分隔线。</summary>
    internal static readonly Color Line = new Color(1f, 1f, 1f, 0.20f);

    /// <summary>斑马纹深档（奇数行）。</summary>
    internal static readonly Color Row = new Color(0f, 0f, 0f, 0.28f);

    /// <summary>
    /// 斑马纹浅档（偶数行）。原版 KeyValueField 是深浅两档**都可见**的底；
    /// 之前浅档直接用 transparent，整张表看上去是一块平底（Q27）。
    /// </summary>
    internal static readonly Color RowAlt = new Color(0f, 0f, 0f, 0.12f);

    /// <summary>漆底：按钮、卡片、页签的常态。</summary>
    internal static readonly Color Lacquer = new Color(0.13f, 0.115f, 0.09f, 0.92f);

    /// <summary>抬起的漆底：选中的页签。</summary>
    internal static readonly Color LacquerRaised = new Color(0.22f, 0.19f, 0.14f, 0.96f);

    /// <summary>未选中的页签：白 6% 压在面板上，比漆底更轻。</summary>
    internal static readonly Color TabIdle = new Color(1f, 1f, 1f, 0.06f);

    /// <summary>金色发丝线：选中态、卡片收边。</summary>
    internal static readonly Color Rule = new Color(0.86f, 0.70f, 0.42f, 0.45f);

    /// <summary>暗发丝线：未选中态。</summary>
    internal static readonly Color RuleDim = new Color(1f, 1f, 1f, 0.10f);

    /// <summary>朱色：只做标记（印、附卷、分宗），不做按钮底、不做正文。</summary>
    internal static readonly Color Seal = new Color(0.72f, 0.24f, 0.18f, 0.95f);

    /// <summary>引子文字：卡片右下角「点此展卷」这类提示，比正文暗、比灰字暖。</summary>
    internal static readonly Color Hint = new Color(0.88f, 0.74f, 0.48f, 0.88f);

    // ---------------------------------------------------------------- 字号

    /// <summary>T1：卷名、面板大标题。</summary>
    internal const int TitleSize = 11;

    /// <summary>T2：君主标题行、行主文、页签。</summary>
    internal const int BodySize = 9;

    /// <summary>T3：年表、列头、次要说明。</summary>
    internal const int DetailSize = 8;

    /// <summary>T4：注、脚标、折叠提示。</summary>
    internal const int NoteSize = 7;

    // ---------------------------------------------------------------- 行高

    internal const float TitleLine = 20f;
    internal const float BodyLine = 16f;
    internal const float DetailLine = 14f;
    internal const float NoteLine = 12f;

    /// <summary>单行行高：列头、页脚、工具条按钮。</summary>
    internal const float SingleLine = 22f;

    /// <summary>两行行高：主文 + 次文（传承核查页）。</summary>
    internal const float RowHeight = 30f;

    /// <summary>宗子行高：一行姓名与代际，第二行年份。</summary>
    internal const float ListRowHeight = 28f;

    // ---------------------------------------------------------------- 间距

    /// <summary>面板内边距：内容距窗口框内缘。</summary>
    internal const float PanelPadding = 8f;

    /// <summary>区块间距：页签行与列表之间。</summary>
    internal const float BlockGap = 4f;

    /// <summary>行内左右缩进。</summary>
    internal const float RowInset = 8f;

    /// <summary>行首图标槽：姓名一律从这里起排，左缘才齐。</summary>
    internal const float IconSlot = 20f;

    /// <summary>图标尺寸，槽内居中。</summary>
    internal const float IconSize = 14f;

    /// <summary>定位键：22×22 的透明命中区。</summary>
    internal const float LocateSize = 22f;

    /// <summary>发丝线高度。</summary>
    internal const float LineHeight = 1f;

    // ---------------------------------------------------------------- 控件

    /// <summary>漆底键 / 页签的高度。</summary>
    internal const float PlateHeight = 20f;

    internal const float TabWidth = 66f;
    internal const float TabHeight = 22f;
    internal const float TabGap = 6f;

    /// <summary>页签行整体高度：页签 22 + 上下各 2，给触屏留一点余量。</summary>
    internal const float TabRowHeight = 26f;

    /// <summary>最小命中区。</summary>
    internal const float HitSize = 22f;

    // ---------------------------------------------------------------- 反馈

    internal const float Fade = 0.08f;

    /// <summary>漆底键的悬停/按下：只提亮，不换色相（ColorTint 是乘算）。</summary>
    internal static ColorBlock PlateTint()
    {
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.30f, 1.26f, 1.16f, 1f);
        colors.pressedColor = new Color(0.80f, 0.78f, 0.72f, 1f);
        colors.selectedColor = Color.white;
        colors.fadeDuration = Fade;
        return colors;
    }

    /// <summary>页签比普通键收一点：页签是并排的，闪得太厉害会抢正文。</summary>
    internal static ColorBlock TabTint()
    {
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.24f, 1.20f, 1.12f, 1f);
        colors.pressedColor = new Color(0.82f, 0.80f, 0.74f, 1f);
        colors.selectedColor = Color.white;
        colors.fadeDuration = Fade;
        return colors;
    }

    /// <summary>透明命中区上的图标：只染图标本身。</summary>
    internal static ColorBlock IconTint()
    {
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
        colors.pressedColor = new Color(0.76f, 0.76f, 0.76f, 1f);
        colors.selectedColor = Color.white;
        colors.fadeDuration = Fade;
        return colors;
    }
}
