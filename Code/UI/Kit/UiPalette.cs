using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit;

/// <summary>
/// 视觉令牌的唯一来源。色板、字号、行高、间距都从这里取——UI 里不许再写裸字面量。
///
/// 以前这些值散在 ClanPanelUi 与各页面里，同一块漆底在页签、卡片、按钮上各写一遍，
/// 改一次颜色要翻五个文件。现在只有这里一份，页面只写「用哪一档」。
/// 颜色与尺度的语义见 docs/reference/UI_DESIGN_SYSTEM.md 第二至四节。
/// </summary>
internal static class UiPalette
{
    // ---------------------------------------------------------------- 色

    /// <summary>透明：只用于「这一行不画底」的列表空行，不拿它当遮罩或填充。</summary>
    internal static readonly Color Transparent = new Color(0f, 0f, 0f, 0f);

    /// <summary>正文米白。</summary>
    internal static readonly Color Text = new Color(0.96f, 0.93f, 0.84f, 1f);

    /// <summary>次要文字、列头、说明。</summary>
    internal static readonly Color Muted = new Color(0.78f, 0.74f, 0.63f, 1f);

    /// <summary>名号、选中标签、重点。只做文字色，不做底色。</summary>
    internal static readonly Color Gold = new Color(1f, 0.79f, 0.36f, 1f);

    /// <summary>
    /// 金色十六进制：原版 KeyValueField 的 value_color 只吃字符串（反射调用），
    /// 补丁加统计行时从这里取，别再在调用处写裸字面量。
    /// </summary>
    internal const string GoldHex = "#E8C87A";

    /// <summary>身份描边：曾任宗子（紫）。只用于谱面身份，不拿它当普通强调色。</summary>
    internal static readonly Color IdentityChief = new Color(0.72f, 0.55f, 0.95f, 1f);

    /// <summary>
    /// 身份描边：曾任摄理（灰青）。摄理不是宗子（宪法 6.4），色相必须与宗子紫分开，
    /// 又不能压过宗子——它只表示「代行过宗主权」。
    /// </summary>
    internal static readonly Color IdentityActing = new Color(0.62f, 0.72f, 0.78f, 1f);

    /// <summary>身份描边：曾任领主（银）。</summary>
    internal static readonly Color IdentityLord = new Color(0.82f, 0.85f, 0.90f, 1f);

    /// <summary>
    /// 入继卡片的描边（竹绿）。入继不是身份而是承嗣来源（宪法 6.6）：他确实做了本族宗子，
    /// 但谱上无父母边，色相必须与「宗子紫」区分，不能让人误读成世系内的正常一房。
    /// </summary>
    internal static readonly Color Adopted = new Color(0.62f, 0.78f, 0.62f, 1f);

    /// <summary>普通分隔线。</summary>
    internal static readonly Color Line = new Color(1f, 1f, 1f, 0.20f);

    /// <summary>斑马纹深档（奇数行）。</summary>
    internal static readonly Color Row = new Color(0f, 0f, 0f, 0.28f);

    /// <summary>更淡的一档行底：本纪的卷行要能整卷连读，不能像表格那样强斑马纹。</summary>
    internal static readonly Color RowFaint = new Color(0f, 0f, 0f, 0.14f);

    /// <summary>
    /// 斑马纹浅档（偶数行）。原版 KeyValueField 是深浅两档**都可见**的底；
    /// 之前浅档直接用 transparent，整张表看上去是一块平底（Q27）。
    /// </summary>
    internal static readonly Color RowAlt = new Color(0f, 0f, 0f, 0.12f);

    // 原版 KeyValueField 的三种底色（A 级证据：KeyValueField.cs 的 odd_color /
    // even_color / highlight_color）。自绘表格直接沿用，避免看起来像外部插件。
    internal static readonly Color TableRow = new Color(0.165f, 0.173f, 0.149f, 1f);      // #2A2C26
    internal static readonly Color TableRowAlt = new Color(0.188f, 0.196f, 0.169f, 1f);   // #30322B
    internal static readonly Color TableHover = new Color(0.227f, 0.235f, 0.212f, 1f);    // #3A3C36

    /// <summary>谱面女系（藕荷）：性别色与「姊妹」强调共用。</summary>
    internal static readonly Color LineageFemale = new Color(0.87f, 0.62f, 0.70f, 1f);

    /// <summary>谱面男系（天青）：性别色；小宗档位也用这一色相。</summary>
    internal static readonly Color LineageMale = new Color(0.55f, 0.73f, 0.86f, 1f);

    /// <summary>表头金线：目录窗与国史表头下方那条细线，比 Rule 更亮一档。</summary>
    internal static readonly Color TableRule = new Color(1f, 0.84f, 0.42f, 0.45f);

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

    // 滚动指示条（Q43）：原来是裸的 alpha 0.22 白，压在深底上几乎看不见，也没有悬停反馈。
    // 改成暖金三档——轨道极淡、手柄常态清楚、悬停/拖动更亮；色相与发丝线同族，不像外挂控件。
    /// <summary>滚动条轨道：整条极淡的底，让玩家知道「条从这里到那里」。</summary>
    internal static readonly Color ScrollTrack = new Color(1f, 1f, 1f, 0.07f);

    /// <summary>滚动条手柄常态：暖白，比正文暗一档，但在漆底上一眼可认。</summary>
    internal static readonly Color ScrollThumb = new Color(0.93f, 0.86f, 0.68f, 0.42f);

    /// <summary>滚动条手柄悬停/拖动：接近金色，明确「抓住了」。</summary>
    internal static readonly Color ScrollThumbHover = new Color(1f, 0.85f, 0.50f, 0.92f);

    /// <summary>同色不同透明度：谱面同一色相要分节点底、连线、描边几个浓度，改浓度不改色相。</summary>
    internal static Color Alpha(Color pColor, float pAlpha)
    {
        pColor.a = pAlpha;
        return pColor;
    }

    // ---------------------------------------------------------------- 字号

    // 原版 UI 指导（docs/reference/ORIGINAL_UI_MODDING_GUIDE.md 6.3）：核心正文 9–10、
    // 次要 8–9、注释 7–8；低于 7 在 CJK/触屏上会糊。不要把正文压到 6。
    // 用户要求「不大于原版」：标题 10、正文 9，密集表格用 8，注释 7。

    /// <summary>T1：卷名、面板大标题。</summary>
    internal const int TitleSize = 10;

    /// <summary>T2：君主标题行、行主文、页签。</summary>
    internal const int BodySize = 9;

    /// <summary>T3：年表、列头、次要说明。</summary>
    internal const int DetailSize = 8;

    /// <summary>T4：注、脚标、折叠提示。</summary>
    internal const int NoteSize = 7;

    /// <summary>设计空间阅读档（880 高母本）；原生页签仍使用上方原生字号。</summary>
    internal const int ReaderTitleSize = 26;
    internal const int ReaderBodySize = 18;
    internal const int ReaderDetailSize = 16;
    internal const int ReaderNoteSize = 14;
    internal const float ReaderLineSpacing = 1.5f;

    // 原版阅读窗的暖色档；按页启用，不改变尚未迁移的窗口/表格。
    internal static readonly Color ReaderText = new Color32(233, 225, 203, 255);
    internal static readonly Color ReaderMuted = new Color32(189, 179, 154, 255);
    internal static readonly Color ReaderGold = new Color32(226, 192, 124, 255);
    internal static readonly Color ReaderSheet = new Color(0.07f, 0.08f, 0.05f, 0.28f);
    internal static readonly Color ReaderButtonTint = new Color(1f, 0.86f, 0.68f, 1f);

    // ---------------------------------------------------------------- 行高

    internal const float DetailLine = 14f;

    /// <summary>宗子行高：一行姓名与代际，第二行年份。</summary>
    internal const float ListRowHeight = 28f;

    // ---------------------------------------------------------------- 间距

    // 行首图标槽、图标尺寸、定位键大小已按页内版式落地：各页的列宽与图标槽必须一起改，
    // 抽到公共层反而多一道「改了两处才对得上」的隐患（2026-11-08 审查：删零引用死令牌）。
    // 需要画布/字号时仍从本文件取。

    /// <summary>发丝线高度。</summary>
    internal const float LineHeight = 1f;

    // ---------------------------------------------------------------- 控件

    internal const float TabWidth = 66f;
    internal const float TabHeight = 22f;
    internal const float TabGap = 6f;

    /// <summary>页签行整体高度：页签 22 + 上下各 2，给触屏留一点余量。</summary>
    internal const float TabRowHeight = 26f;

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
