using Chinese_Name.utils;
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
    internal static readonly Color32 ImperialBorderGold = new Color32(246, 202, 74, 255);
    internal static readonly Color32 ImperialBorderBronze = new Color32(166, 120, 68, 255);
    internal static readonly Color32 MapInkDark = new Color32(16, 23, 29, 255);
    internal static readonly Color32 MapInkLight = new Color32(235, 233, 214, 255);
    internal static readonly Color32 MapFrontRed = new Color32(226, 64, 52, 255);

    /// <summary>
    /// 金色十六进制：原版 KeyValueField 的 value_color 只吃字符串（反射调用），
    /// 补丁加统计行时从这里取，别再在调用处写裸字面量。
    /// </summary>
    internal const string GoldHex = "#E8C87A";

    /// <summary>原版忠诚与意见分项的增减色。</summary>
    internal const string PositiveHex = Toolbox.color_positive;
    internal const string NegativeHex = Toolbox.color_negative;
    internal static readonly Color Positive = Toolbox.color_positive_RGBA;
    internal static readonly Color Negative = Toolbox.color_negative_RGBA;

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

    // ---------------------------------------------------------------- UI 3.4 净面四层高程（原版苍石体系）

    /// <summary>L+1 抬起石楣 / 石槛（#41453A）。</summary>
    internal static readonly Color SlabRaised = new Color32(0x41, 0x45, 0x3A, 255);

    /// <summary>L0 主窗体净面苍石板（#363930）。</summary>
    internal static readonly Color SlabBase = new Color32(0x36, 0x39, 0x30, 255);

    /// <summary>L-1 凿深内凹石槽：正殿神龛 / 两庑槽 / 年表滚动槽 / 工具带（#242620）。</summary>
    internal static readonly Color SlabRecess = new Color32(0x24, 0x26, 0x20, 255);

    /// <summary>L-2 深凹碑心 / 嵌匾 / 分段底轨 / 虚位暗龛 / 输入槽（#181A15）。</summary>
    internal static readonly Color SlabDeep = new Color32(0x18, 0x1A, 0x15, 255);

    /// <summary>凸起顶沿 1px 受光石棱（#5C6152）。</summary>
    internal static readonly Color LipTop = new Color32(0x5C, 0x61, 0x52, 255);

    /// <summary>内凹底沿 1px 受光石唇（#4B4F42）。</summary>
    internal static readonly Color LipRecessBottom = new Color32(0x4B, 0x4F, 0x42, 255);

    /// <summary>刻缝硬暗线（#151712）。</summary>
    internal static readonly Color EdgeDark = new Color32(0x15, 0x17, 0x12, 255);

    /// <summary>窗底赤褐厚石沿（#4D3426）。</summary>
    internal static readonly Color EarthLip = new Color32(0x4D, 0x34, 0x26, 255);

    /// <summary>第一级硬投影（#12140F）。</summary>
    internal static readonly Color ShadowHard = new Color32(0x12, 0x14, 0x0F, 255);

    /// <summary>第二级阶梯硬投影（rgba(12, 14, 10, 0.50)）。</summary>
    internal static readonly Color ShadowStep = new Color32(12, 14, 10, 128);

    /// <summary>净面石条奇行 / 凸起石钮常态底（#2C2F27）。</summary>
    internal static readonly Color SlabRowOdd = new Color32(0x2C, 0x2F, 0x27, 255);

    /// <summary>净面石条偶行（#31342C）。</summary>
    internal static readonly Color SlabRowEven = new Color32(0x31, 0x34, 0x2C, 255);

    /// <summary>净面石条悬停态（#3B3E34）。</summary>
    internal static readonly Color SlabRowHover = new Color32(0x3B, 0x3E, 0x34, 255);

    /// <summary>净面石条选中态（#363326）。</summary>
    internal static readonly Color SlabRowSelected = new Color32(0x36, 0x33, 0x26, 255);

    /// <summary>神主哑光乌木（#26231C）。</summary>
    internal static readonly Color TabletWood = new Color32(0x26, 0x23, 0x1C, 255);

    /// <summary>太祖乌木微暖一档（#2C271D）。</summary>
    internal static readonly Color TabletFounder = new Color32(0x2C, 0x27, 0x1D, 255);

    /// <summary>木主底面厚度（#16140F）。</summary>
    internal static readonly Color TabletUnder = new Color32(0x16, 0x14, 0x0F, 255);

    /// <summary>顶沿金铜受光线（#D8BA78）。</summary>
    internal static readonly Color BronzeHi = new Color32(0xD8, 0xBA, 0x78, 255);

    /// <summary>细古铜框线（#998150）。</summary>
    internal static readonly Color Bronze = new Color32(0x99, 0x81, 0x50, 255);

    /// <summary>暗古铜刻线（#584C35）。</summary>
    internal static readonly Color BronzeDim = new Color32(0x58, 0x4C, 0x35, 255);

    /// <summary>3.4 净面正文米白（#ECE4CF）。</summary>
    internal static readonly Color SlabInk = new Color32(0xEC, 0xE4, 0xCF, 255);

    /// <summary>3.4 次要浅褐灰（#BDB49C）。</summary>
    internal static readonly Color SlabInkMuted = new Color32(0xBD, 0xB4, 0x9C, 255);

    /// <summary>3.4 淡灰注记（#847F6E）。</summary>
    internal static readonly Color SlabInkFaint = new Color32(0x84, 0x7F, 0x6E, 255);

    /// <summary>3.4 古铜暖金名号（#E6C47C）。</summary>
    internal static readonly Color SlabGold = new Color32(0xE6, 0xC4, 0x7C, 255);

    internal const int PlaqueTitleSize = 21;
    internal const int PlaqueNarrowSize = 17;
    internal const int PlaqueSubtitleSize = 12;
    internal const int CourtTitleSize = 28;
    internal static readonly Color32 PlaqueGold = Rgb(0xF5D58A);
    internal static readonly Color32 CourtBronze = Rgb(0xB17942);
    internal static readonly Color32 CourtHighlight = Rgb(0xF8D789);
    internal static readonly Color32 HallVermilion = Rgb(0xB75D3C);

    private static Color32 Rgb(int value)
    {
        return new Color32((byte)(value >> 16), (byte)(value >> 8), (byte)value, 255);
    }

    internal readonly struct PlaqueTones
    {
        internal readonly Color32 Panel, Rim, Lining, Ornament;

        internal PlaqueTones(int panel, int rim, int lining, int ornament)
        {
            Panel = Rgb(panel);
            Rim = Rgb(rim);
            Lining = Rgb(lining);
            Ornament = Rgb(ornament);
        }
    }

    internal static PlaqueTones Plaque(PlaqueStyle style)
    {
        switch (style)
        {
            case PlaqueStyle.Court: return new PlaqueTones(0x3E241D, 0xC49B5B, 0x895139, 0xE5B964);
            case PlaqueStyle.History: return new PlaqueTones(0x24251F, 0x887248, 0x454432, 0xBE9F60);
            case PlaqueStyle.Clan: return new PlaqueTones(0x1C302B, 0x698D78, 0x354C40, 0x8EBE9F);
            case PlaqueStyle.Army: return new PlaqueTones(0x322522, 0x905544, 0x54382B, 0xDC8E6A);
            case PlaqueStyle.Index: return new PlaqueTones(0x24251F, 0x767666, 0x454432, 0xA9A38A);
            case PlaqueStyle.Hall: return new PlaqueTones(0x292017, 0xD0A05E, 0x81512E, 0xE5B964);
            case PlaqueStyle.Lineage: return new PlaqueTones(0x1C2C2D, 0x588381, 0x314644, 0x8BBBB1);
            case PlaqueStyle.Timeline: return new PlaqueTones(0x242932, 0x65758C, 0x383D48, 0x9CACC5);
            default: return new PlaqueTones(0x242620, 0x535747, 0x242620, 0x242620);
        }
    }

    /// <summary>3.4 暗龛虚位文字（#5D5B4F）。</summary>
    internal static readonly Color NicheText = new Color32(0x5D, 0x5B, 0x4F, 255);

    /// <summary>3.4 存续国状态绿（#B1C58C）。</summary>
    internal static readonly Color SlabAlive = new Color32(0xB1, 0xC5, 0x8C, 255);

    /// <summary>3.4 暖金高亮钮底（#332E22）。</summary>
    internal static readonly Color SlabButtonGold = new Color32(0x33, 0x2E, 0x22, 255);

    /// <summary>3.4 朱砂印色（#B54538）。</summary>
    internal static readonly Color SealInk = new Color32(0xB5, 0x45, 0x38, 255);

    /// <summary>3.4 敕定开启朱红立钮底（#6C2820）。</summary>
    internal static readonly Color SealButtonActive = new Color32(0x6C, 0x28, 0x20, 255);

    /// <summary>3.4 敕定开启按钮文字（#FAE8D8）。</summary>
    internal static readonly Color SealButtonText = new Color32(0xFA, 0xE8, 0xD8, 255);

    /// <summary>3.4 敕定提示细条底（#3D1D18）。</summary>
    internal static readonly Color DecreeBarBg = new Color32(0x3D, 0x1D, 0x18, 255);

    /// <summary>3.4 敕定提示细条文字（#F4D9BC）。</summary>
    internal static readonly Color DecreeBarText = new Color32(0xF4, 0xD9, 0xBC, 255);

    /// <summary>东庑文臣青金印色（#6FA09C）。</summary>
    internal static readonly Color CivilInk = new Color32(0x6F, 0xA0, 0x9C, 255);

    /// <summary>西庑武将朱砂印色（#C9604F）。</summary>
    internal static readonly Color MartialInk = new Color32(0xC9, 0x60, 0x4F, 255);

    /// <summary>原版高饱和国色 → 净面哑光漆彩底（算法与 UiColorMath 同源）。</summary>
    internal static Color MuteForSurface(Color pRaw)
    {
        return ToUnityColor(UiColorMath.MuteForSurface(ToRgbColor(pRaw)));
    }

    /// <summary>原版国色 → 条带左端 4px 竖色标。</summary>
    internal static Color AccentStripe(Color pRaw)
    {
        return ToUnityColor(UiColorMath.AccentStripe(ToRgbColor(pRaw)));
    }

    /// <summary>按相对亮度为底面保底高对比文字色。</summary>
    internal static Color ReadableTextOn(Color pSurface)
    {
        return ToUnityColor(UiColorMath.ReadableTextOn(ToRgbColor(pSurface)));
    }

    private static RgbColor ToRgbColor(Color pColor)
    {
        return new RgbColor(pColor.r, pColor.g, pColor.b, pColor.a);
    }

    private static Color ToUnityColor(RgbColor pColor)
    {
        return new Color(pColor.r, pColor.g, pColor.b, pColor.a);
    }

    /// <summary>3.4 净面石钮的悬停/按下/禁用乘算：克制提亮，不发塑料白光。</summary>
    internal static ColorBlock StoneTint()
    {
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.16f, 1.14f, 1.08f, 1f);
        colors.pressedColor = new Color(0.76f, 0.76f, 0.72f, 1f);
        colors.selectedColor = Color.white;
        colors.disabledColor = new Color(0.58f, 0.58f, 0.56f, 0.55f);
        colors.fadeDuration = Fade;
        return colors;
    }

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

    /// <summary>人物姓名上方的金色名衔。</summary>
    internal const int PersonHeadingSize = 12;

    /// <summary>T2：君主标题行、行主文、页签。</summary>
    internal const int BodySize = 9;

    /// <summary>T3：年表、列头、次要说明。</summary>
    internal const int DetailSize = 8;

    /// <summary>T4：注、脚标、折叠提示。</summary>
    internal const int NoteSize = 7;

    /// <summary>设计空间阅读档（880 高母本）；原生页签仍使用上方原生字号。</summary>
    internal const int ReaderTitleSize = 26;
    internal const float TouchTargetPadding = 8f;
    internal const float TouchActionHeight = 42f;
    internal const float TouchLayoutWidth = 720f;
    internal const int ReaderBodySize = 18;
    internal const int ReaderDetailSize = 16;
    internal const int ReaderNoteSize = 14;
    internal const float ReaderLineSpacing = 1.5f;

    // 军旗文字用世界坐标，原版两种字体都按 16 像素生成字形。
    internal const int ArmyMapLabelGlyphOversampling = 2;
    internal const int ArmyMapLabelGlyphSize = 16 * ArmyMapLabelGlyphOversampling;
    internal const float ArmyMapLabelScale = 0.6f;
    internal const float ArmyMapLabelNearZoomRatio = 1.25f;

    // 原版阅读窗的暖色档；按页启用，不改变尚未迁移的窗口/表格。
    internal static readonly Color ReaderText = new Color32(233, 225, 203, 255);
    internal static readonly Color ReaderMuted = new Color32(189, 179, 154, 255);
    internal static readonly Color ReaderGold = new Color32(226, 192, 124, 255);
    internal static readonly Color ReaderSheet = new Color(0.07f, 0.08f, 0.05f, 0.28f);
    internal static readonly Color ReaderButtonTint = new Color(1f, 0.86f, 0.68f, 1f);

    // 离线阅读纸色主题；深色直接沿用阅读窗的漆底、米白与暖金。
    private static readonly Color HistoryPaper = new Color32(246, 239, 221, 255);
    private static readonly Color HistoryInk = new Color32(40, 35, 27, 255);
    private static readonly Color HistoryMuted = new Color32(104, 91, 72, 255);
    private static readonly Color HistoryAccent = new Color32(128, 91, 33, 255);
    private static readonly Color HistoryLine = new Color32(185, 167, 131, 255);

    internal static string HistoryHtmlCss
    {
        get
        {
            return ":root{--paper:" + HtmlColor(HistoryPaper) + ";--ink:" + HtmlColor(HistoryInk)
                + ";--muted:" + HtmlColor(HistoryMuted) + ";--accent:" + HtmlColor(HistoryAccent)
                + ";--line:" + HtmlColor(HistoryLine) + ";--surface:" + HtmlColor(ReaderText) + ";}"
                + "[data-theme=dark]{--paper:" + HtmlColor(Lacquer) + ";--ink:" + HtmlColor(ReaderText)
                + ";--muted:" + HtmlColor(ReaderMuted) + ";--accent:" + HtmlColor(ReaderGold)
                + ";--line:" + HtmlColor(HistoryMuted) + ";--surface:" + HtmlColor(LacquerRaised) + ";}";
        }
    }

    private static string HtmlColor(Color pColor) { return "#" + ColorUtility.ToHtmlStringRGB(pColor); }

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
