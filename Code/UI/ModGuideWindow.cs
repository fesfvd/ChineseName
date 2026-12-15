using Chinese_Name.ui.kit;
using NeoModLoader.ui;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 底栏「宗 → 介绍与玩法」游戏内指南（UI 3.4 口径 A 定尺石雕阅读窗）。
///
/// 层级严格对齐 UI_DESIGN_SYSTEM 3.0：
/// L0 净面石板窗壳 → L-1 单行凹槽工具带与滚动石槽 → L-2 深凹卷首碑记与路径小签 → L+1 凸起玩法石牌与直达立钮。
/// </summary>
internal static class ModGuideWindow
{
    private const float DesignWidth = 860f;
    private const float DesignHeight = 760f;
    private const float PageInset = 14f;
    private const float WellPad = 6f;
    private const float Gap = 8f;
    private const float CardPadX = 14f;
    private const float CardPadY = 11f;
    private const float SealSize = 28f;
    private const float HeroSealSize = 36f;

    private static UiWindow _window;
    private static ClanScrollList _list;

    internal static void Open(Transform anchor)
    {
        if (anchor == null) return;
        if (_window != null)
        {
            _window.Close();
            _window = null;
        }

        _window = UiWindow.OpenReader(anchor, PlaqueStyle.History,
            UiKit.Localize("cn_patriarchal_guide", "介绍与玩法"),
            DesignWidth, DesignHeight, () => _window = null);
        if (_window == null) return;

        _list = null;
        _window.SetSubtitle(UiKit.Localize("cn_mod_guide_subtitle", "为世界立姓，为列国修史"));
        _window.EnableResponsive(Reflow);
    }

    private static void Reflow()
    {
        if (_window == null) return;
        float position = _list == null ? 1f : _list.scroll.verticalNormalizedPosition;
        UiKit.Clear(_window.Content);

        RectTransform content = _window.Content;
        float contentW = _window.ContentWidth;
        float contentH = _window.ContentHeight;

        // 1. L-1 凹槽工具带（左导览副注，右暖金主钮：打开完整网页）
        RectTransform bar = UiToolbar.CreateBar(content, 0f, 0f, contentW, UiToolbar.BarHeight, "cn_mod_guide_toolbar");
        float barBtnY = (UiToolbar.BarHeight - UiToolbar.ButtonHeight) * 0.5f;
        UiToolbar.StoneButton webBtn = UiToolbar.CompactButton(bar, "cn_mod_guide_web",
            UiMobile.Touch ? UiKit.Localize("cn_update_notice_site_button", "前往星空社下载") : UiKit.Localize("cn_mod_guide_reader_web", "打开完整网页"), 0f, barBtnY,
            () => { if (UiMobile.Touch) Application.OpenURL("https://xingkongshe.top/mods.html"); else ModGuideEntry.OpenGuide(content); },
            UiToolbar.ButtonTone.Gold, 0f, UiToolbar.ButtonHeight, 13);
        float webX = contentW - PageInset - webBtn.width;
        webBtn.SetPosition(webX, barBtnY);

        UiToolbar.StoneButton qqBtn = UiToolbar.CompactButton(bar, "cn_mod_guide_qq",
            "QQ群 " + ModGuideEntry.FeedbackGroupNumber, 0f, barBtnY, () => Application.OpenURL(ModGuideEntry.FeedbackGroupUrl),
            UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
        float qqX = webX - Gap - qqBtn.width;
        qqBtn.SetPosition(qqX, barBtnY);
        float barHeight = UiToolbar.BarHeight;
        if (qqX < PageInset)
        {
            qqBtn.SetPosition(PageInset, barBtnY);
            webBtn.SetPosition(PageInset, barBtnY + UiToolbar.ButtonHeight + Gap);
            barHeight += UiToolbar.ButtonHeight + Gap;
            bar.sizeDelta = new Vector2(contentW, barHeight);
        }

        string noteText = UiKit.Localize("cn_mod_guide_feedback_group", "世界盒子&宗法制模组交流反馈群");
        float noteW = Mathf.Max(0f, qqX - PageInset - Gap);
        float noteH = Mathf.Ceil(13 * 1.45f);
        Text note = UiKit.TextAt(bar, UiTextFit.Truncate(noteText, noteW, 13), 13, TextAnchor.MiddleLeft,
            UiPalette.SlabInkMuted, PageInset, (UiToolbar.BarHeight - noteH) * 0.5f, noteW, noteH, UiFontRole.Body);
        note.supportRichText = false;
        note.raycastTarget = false;

        // 2. L-1 内凹主滚动石槽
        float wellY = barHeight + Gap;
        float wellW = Mathf.Max(120f, contentW - PageInset * 2f);
        float wellH = Mathf.Max(160f, contentH - wellY - 4f);
        GameObject wellGo = new GameObject("cn_mod_guide_well", typeof(RectTransform), typeof(Image));
        wellGo.transform.SetParent(content, false);
        UiKit.TopLeft(wellGo.transform as RectTransform, PageInset, wellY, wellW, wellH);
        Image wellImg = wellGo.GetComponent<Image>();
        wellImg.sprite = UiChrome.RecessWell(false);
        wellImg.type = Image.Type.Sliced;
        wellImg.color = Color.white;
        wellImg.raycastTarget = false;

        float scrollW = Mathf.Max(120f, wellW - WellPad * 2f);
        float scrollH = Mathf.Max(120f, wellH - WellPad * 2f);
        ClanScrollList list = ClanScrollList.Create(content, content, scrollW, wellY + WellPad, 10f,
            "cn_mod_guide_scroll", 14f);
        _list = list;
        UiKit.TopLeft((RectTransform)list.transform, PageInset + WellPad, wellY + WellPad, scrollW, scrollH);
        float rowWidth = list.ListWidth - 4f;

        // 3. 卷首碑记卡（L-2 深凹碑心 + 镂空古铜「宗」印 + 三枚 L+1 指标铭牌）
        AddHeroPlaque(list.content, rowWidth);

        // 4. 居中阴刻分节头：玩法指南
        UiSectionHeader.Centered(list.content, rowWidth,
            UiKit.Localize("cn_mod_guide_reader_gameplay", "玩法指南"),
            UiKit.Localize("cn_mod_guide_gameplay_sub", "六大核心体验与常用入口"));

        // 5. 六张 L+1 凸起净面玩法石牌（镂空印 + 路径暗签 + 高频直达立钮）
        AddGuideCard(list.content, rowWidth,
            UiKit.Localize("cn_mod_guide_seal_naming", "名"), UiCompactRow.SealStyle.Civil,
            UiKit.Localize("cn_mod_guide_naming_title", "给新生取名"),
            UiKit.Localize("cn_mod_guide_naming_path", "宗 → 设置"),
            UiKit.Localize("cn_mod_guide_reader_naming", "按种族选择命名风格，也可调整字辈和文言播报。新风格只影响之后生成的名字。"),
            false,
            UiKit.Localize("cn_mod_guide_go_settings", "打开设置"),
            OpenSettingsFromGuide);

        AddGuideCard(list.content, rowWidth,
            UiKit.Localize("cn_mod_guide_seal_clan", "宗"), UiCompactRow.SealStyle.Gold,
            UiKit.Localize("cn_mod_guide_clan_title", "查宗谱与字辈"),
            UiKit.Localize("cn_mod_guide_clan_path", "氏族窗 → 世系"),
            UiKit.Localize("cn_mod_guide_reader_clan", "查历代宗子、字辈和宗谱。打开宗谱可搜索人物、拖动平移和用滚轮缩放；查分宗关系可打开「大宗小宗」。"),
            true, null, null);

        AddGuideCard(list.content, rowWidth,
            UiKit.Localize("cn_mod_guide_seal_restoration", "帝"), UiCompactRow.SealStyle.Gold,
            UiKit.Localize("cn_mod_guide_restoration_title", "看帝朝与复国"),
            UiKit.Localize("cn_mod_guide_restoration_path", "宗 → 史官简报 → 天命"),
            UiKit.Localize("cn_mod_guide_reader_restoration", "天子卡显示当前王朝阶段。想看起兵和接续故朝的经过，可到国史查复国记载。"),
            false,
            UiKit.Localize("cn_mod_guide_go_briefing", "开简报"),
            OpenBriefingFromGuide);

        AddGuideCard(list.content, rowWidth,
            UiKit.Localize("cn_mod_guide_seal_history", "史"), UiCompactRow.SealStyle.Martial,
            UiKit.Localize("cn_mod_guide_history_title", "追一国兴亡"),
            UiKit.Localize("cn_mod_guide_history_path", "宗 → 天下年表 → 朝代条带"),
            UiKit.Localize("cn_mod_guide_reader_history", "点国名或朝代条带，展开史要栏，再点「详阅国史」读实录与列传。想按在位次序读君主生平，可从国家统计页打开「本纪」。"),
            true,
            UiKit.Localize("cn_mod_guide_go_timeline", "开年表"),
            OpenTimelineFromGuide);

        AddGuideCard(list.content, rowWidth,
            UiKit.Localize("cn_mod_guide_seal_merit", "谥"), UiCompactRow.SealStyle.Civil,
            UiKit.Localize("cn_mod_guide_merit_title", "查谥议与功绩"),
            UiKit.Localize("cn_mod_guide_merit_path", "国家统计 → 太庙／凌烟阁"),
            UiKit.Localize("cn_mod_guide_reader_merit", "在太庙点先君看名号与谥议，在凌烟阁点人物看文治、武功分项。现任太守与都尉见城市统计。"),
            false, null, null);

        AddGuideCard(list.content, rowWidth,
            UiKit.Localize("cn_mod_guide_seal_export", "书"), UiCompactRow.SealStyle.Neutral,
            UiKit.Localize("cn_mod_guide_export_title", "导出离线史书"),
            UiKit.Localize("cn_mod_guide_export_path", "历史 → 世界全史 → 全部导出"),
            UiKit.Localize("cn_mod_guide_reader_export", "打开导出目录里的「史书.html」，即可离线查阅国史、年表与导出原件。"),
            true,
            UiKit.Localize("cn_mod_guide_go_chronicle", "开全史"),
            OpenChronicleFromGuide);

        // 6. 殿阶石槛 + 离线网页导读尾注
        UiSectionHeader.HallDivider(list.content, rowWidth,
            UiKit.Localize("cn_mod_guide_footer_divider", "详述与图录"));
        AddFooterBanner(list.content, rowWidth, content);
        AddGuideCard(list.content, rowWidth, "谢", UiCompactRow.SealStyle.Neutral,
            UiKit.Localize("cn_mobile_credits_title", "鸣谢"), string.Empty,
            UiKit.Localize("cn_mobile_credits", "鸣谢：外交大修作者 Lapis0x0 分享平滑边界方案。"),
            false, null, null);

        UiKit.ApplyFont(_window.Frame);
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(list.content);
        Canvas.ForceUpdateCanvases();
        list.scroll.verticalNormalizedPosition = position;
    }


    private static void AddHeroPlaque(RectTransform column, float width)
    {
        var row = new GameObject("cn_mod_guide_hero", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        row.transform.SetParent(column, false);
        RectTransform panel = (RectTransform)row.transform;

        Image bg = row.GetComponent<Image>();
        bg.sprite = UiChrome.RecessWell(true);
        bg.type = Image.Type.Sliced;
        bg.color = Color.white;
        bg.raycastTarget = false;

        // 顶沿 1px 暗古铜细棱，界定卷首碑心
        UiKit.Hairline(panel, 2f, 1f, Mathf.Max(0f, width - 4f), UiPalette.BronzeDim);

        // 左侧 36×36 古铜镂空「宗」篆印
        CreateSeal(panel, UiKit.Localize("cn_mod_guide_seal_hero", "宗"), UiCompactRow.SealStyle.Gold,
            CardPadX, CardPadY + 2f, HeroSealSize, 18);

        float textX = CardPadX + HeroSealSize + 14f;
        float textW = Mathf.Max(120f, width - textX - CardPadX);
        float y = CardPadY;

        string modTitle = UiKit.Localize("cn_mod_guide_reader_name", "宗法制");
        string version = ReadModVersion();
        const int titleFont = 22;
        float titleH = Mathf.Ceil(titleFont * 1.45f);
        float verW = 0f;
        if (!string.IsNullOrEmpty(version))
        {
            string verLabel = "v" + version;
            const int verFont = 12;
            float verH = Mathf.Ceil(verFont * 1.45f);
            verW = Mathf.Ceil(UiTextFit.Estimate(verLabel, verFont)) + 14f;
            float badgeH = verH + 4f;
            float badgeX = textX + textW - verW;
            float badgeY = y + (titleH - badgeH) * 0.5f;

            var badgeGo = new GameObject("cn_mod_guide_ver", typeof(RectTransform), typeof(Image));
            badgeGo.transform.SetParent(panel, false);
            UiKit.TopLeft(badgeGo.transform as RectTransform, badgeX, badgeY, verW, badgeH);
            Image badgeBg = badgeGo.GetComponent<Image>();
            badgeBg.sprite = UiChrome.RaisedPlinth();
            badgeBg.type = Image.Type.Sliced;
            badgeBg.color = UiPalette.SlabButtonGold;
            badgeBg.raycastTarget = false;

            Text verText = UiKit.TextAt(badgeGo.transform, verLabel, verFont, TextAnchor.MiddleCenter,
                UiPalette.SlabGold, 2f, (badgeH - verH) * 0.5f - 1f, verW - 4f, verH, UiFontRole.Body);
            verText.supportRichText = false;
            verText.raycastTarget = false;
        }

        float titleW = Mathf.Max(60f, textW - (verW > 0f ? verW + 8f : 0f));
        Text title = UiKit.TextAt(panel, modTitle, titleFont, TextAnchor.MiddleLeft,
            UiPalette.SlabGold, textX, y, titleW, titleH, UiFontRole.Title);
        title.supportRichText = false;
        title.raycastTarget = false;
        y += titleH + 4f;

        string overview = UiKit.Localize("cn_mod_guide_reader_overview",
            "从 Inmny 的「一米中文名」出发，宗法制把一家人的谱牒与列国的兴亡连在了一起。查宗亲、看朝堂、点阅军团，再从简报和国史里追看谁夺得帝位，谁又起兵复国。");
        y += PlaceParagraph(panel, overview, 15, UiPalette.SlabInk, textX, y, textW);

        // 底部三枚横向 L+1 凸起指标铭牌
        y = Mathf.Max(y + 12f, CardPadY + HeroSealSize + 14f);
        UiKit.Hairline(panel, CardPadX, y, Mathf.Max(0f, width - CardPadX * 2f), UiPalette.BronzeDim);
        y += 10f;

        const float statGap = 8f;
        const float statH = 52f;
        float innerW = Mathf.Max(120f, width - CardPadX * 2f);
        float statW = (innerW - statGap * 2f) / 3f;

        AddStatChip(panel, CardPadX, y, statW, statH,
            UiKit.Localize("cn_mod_guide_stat_naming_val", "81 种"),
            UiKit.Localize("cn_mod_guide_stat_naming_lbl", "四族命名组合"));
        AddStatChip(panel, CardPadX + statW + statGap, y, statW, statH,
            UiKit.Localize("cn_mod_guide_stat_clan_val", "48 · 96 · 192"),
            UiKit.Localize("cn_mod_guide_stat_clan_lbl", "小族 · 大族 · 巨族"));
        AddStatChip(panel, CardPadX + (statW + statGap) * 2f, y, statW, statH,
            UiKit.Localize("cn_mod_guide_stat_book_val", "十类 · 一书"),
            UiKit.Localize("cn_mod_guide_stat_book_lbl", "史档与离线史书"));

        y += statH + Gap;
        float actionWidth = (innerW - Gap) * 0.5f;
        float actionHeight = UiMobile.Touch ? UiPalette.TouchActionHeight : UiToolbar.ButtonHeight;
        UiToolbar.CompactButton(panel, "cn_mod_guide_replay",
            UiKit.Localize("cn_welcome_replay", "新手引导"), CardPadX, y,
            () => ModWelcomeWindow.Open(panel, CloseIfOpen), UiToolbar.ButtonTone.Gold, actionWidth, actionHeight);
        UiToolbar.CompactButton(panel, "cn_mod_guide_reward",
            UiKit.Localize("cn_welcome_reward", "交流与支持"), CardPadX + actionWidth + Gap, y,
            () => ModWelcomeWindow.ShowSupport(panel), UiToolbar.ButtonTone.Stone, actionWidth, actionHeight);

        float totalH = y + actionHeight + CardPadY + 2f;
        LayoutElement layout = row.GetComponent<LayoutElement>();
        layout.preferredWidth = width;
        layout.preferredHeight = totalH;
        layout.minHeight = totalH;
        UiKit.TopLeft(panel, 0f, 0f, width, totalH);
    }

    private static void AddStatChip(Transform parent, float x, float y, float width, float height,
                                    string value, string label)
    {
        var go = new GameObject("cn_mod_guide_stat", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rect = (RectTransform)go.transform;
        UiKit.TopLeft(rect, x, y, width, height);

        Image bg = go.GetComponent<Image>();
        bg.sprite = UiChrome.RaisedPlinth();
        bg.type = Image.Type.Sliced;
        bg.color = UiPalette.SlabRowOdd;
        bg.raycastTarget = false;

        UiKit.Hairline(rect, 1f, 1f, Mathf.Max(0f, width - 2f), UiPalette.BronzeDim);

        const int valFont = 16;
        const int lblFont = 12;
        float valH = Mathf.Ceil(valFont * 1.45f);
        float lblH = Mathf.Ceil(lblFont * 1.45f);
        float padW = Mathf.Max(20f, width - 12f);

        Text valText = UiKit.TextAt(rect, UiTextFit.Truncate(value, padW, valFont), valFont, TextAnchor.MiddleCenter,
            UiPalette.SlabGold, 6f, 5f, padW, valH, UiFontRole.Title);
        valText.supportRichText = false;
        valText.raycastTarget = false;

        Text lblText = UiKit.TextAt(rect, UiTextFit.Truncate(label, padW, lblFont), lblFont, TextAnchor.MiddleCenter,
            UiPalette.SlabInkMuted, 6f, 5f + valH, padW, lblH, UiFontRole.Body);
        lblText.supportRichText = false;
        lblText.raycastTarget = false;
    }

    private static void AddGuideCard(RectTransform column, float width, string sealChar, UiCompactRow.SealStyle sealStyle,
                                     string title, string path, string body, bool altRow,
                                     string actionLabel, UnityAction onAction)
    {
        var row = new GameObject("cn_mod_guide_card", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        row.transform.SetParent(column, false);
        RectTransform panel = (RectTransform)row.transform;

        Image bg = row.GetComponent<Image>();
        bg.sprite = UiChrome.RaisedPlinth();
        bg.type = Image.Type.Sliced;
        bg.color = altRow ? UiPalette.SlabRowEven : UiPalette.SlabRowOdd;
        bg.raycastTarget = false;

        // 顶沿 1px 受光石棱
        UiKit.Hairline(panel, 1f, 1f, Mathf.Max(0f, width - 2f), UiPalette.LipTop);

        // 左侧 28×28 L-2 暗底镂空篆印
        CreateSeal(panel, sealChar, sealStyle, CardPadX, CardPadY + 2f, SealSize, 14);

        float bodyX = CardPadX + SealSize + 12f;
        float bodyW = Mathf.Max(120f, width - bodyX - CardPadX);
        float y = CardPadY;

        // 可选右侧直达立钮
        float actionReserve = 0f;
        UiToolbar.StoneButton actionBtn = null;
        if (!string.IsNullOrEmpty(actionLabel) && onAction != null)
        {
            actionBtn = UiToolbar.CompactButton(panel, "cn_mod_guide_act", actionLabel, 0f, y, onAction,
                UiToolbar.ButtonTone.Stone, 0f, 25f, 12);
            actionBtn.SetPosition(Mathf.Max(bodyX, width - CardPadX - actionBtn.width), y);
            actionReserve = actionBtn.width + 10f;
        }

        // 上行：标题（左）+ 紧随其后的 L-2 暗底路径小签（空间不足则自动折至次行）
        const int titleFont = 17;
        float titleH = Mathf.Ceil(titleFont * 1.45f);
        float availHeadW = Mathf.Max(60f, bodyW - actionReserve);
        float titleEst = Mathf.Ceil(UiTextFit.Estimate(title, titleFont)) + 6f;
        float titleW = Mathf.Min(availHeadW, titleEst);

        Text titleText = UiKit.TextAt(panel, UiTextFit.Truncate(title, titleW, titleFont), titleFont,
            TextAnchor.MiddleLeft, UiPalette.SlabGold, bodyX, y, titleW, titleH, UiFontRole.Title);
        titleText.supportRichText = false;
        titleText.raycastTarget = false;

        const int pathFont = 12;
        float pathH = Mathf.Ceil(pathFont * 1.45f);
        float pillH = pathH + 4f;
        float pillEstW = Mathf.Ceil(UiTextFit.Estimate(path, pathFont)) + 16f;
        float remainW = availHeadW - titleW - 10f;

        if (remainW >= Mathf.Min(pillEstW, 120f))
        {
            float pillW = Mathf.Min(remainW, pillEstW);
            float pillY = y + (titleH - pillH) * 0.5f;
            AddPathPill(panel, path, bodyX + titleW + 10f, pillY, pillW, pillH, pathFont, pathH);
            y += Mathf.Max(titleH, actionBtn != null ? actionBtn.height : 0f) + 5f;
        }
        else
        {
            y += Mathf.Max(titleH, actionBtn != null ? actionBtn.height : 0f) + 4f;
            float pillW = Mathf.Min(bodyW, pillEstW);
            AddPathPill(panel, path, bodyX, y, pillW, pillH, pathFont, pathH);
            y += pillH + 5f;
        }

        // 下行：正文米白受控换行
        y += PlaceParagraph(panel, body, 15, UiPalette.SlabInk, bodyX, y, bodyW);

        // 留足底边距，避开 RaisedPlinth 底部 4px 暗厚面与落影
        float totalH = Mathf.Max(y + CardPadY + 4f, CardPadY + SealSize + CardPadY + 4f);
        LayoutElement layout = row.GetComponent<LayoutElement>();
        layout.preferredWidth = width;
        layout.preferredHeight = totalH;
        layout.minHeight = totalH;
        UiKit.TopLeft(panel, 0f, 0f, width, totalH);
    }

    private static void AddPathPill(Transform parent, string path, float x, float y,
                                    float width, float height, int fontSize, float textH)
    {
        var go = new GameObject("cn_mod_guide_path_pill", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rect = (RectTransform)go.transform;
        UiKit.TopLeft(rect, x, y, width, height);

        Image bg = go.GetComponent<Image>();
        bg.sprite = UiChrome.RecessWell(true);
        bg.type = Image.Type.Sliced;
        bg.color = Color.white;
        bg.raycastTarget = false;

        float innerW = Mathf.Max(20f, width - 12f);
        Text txt = UiKit.TextAt(rect, UiTextFit.Truncate(path, innerW, fontSize), fontSize, TextAnchor.MiddleLeft,
            UiPalette.SlabInkMuted, 6f, (height - textH) * 0.5f, innerW, textH, UiFontRole.Body);
        txt.supportRichText = false;
        txt.raycastTarget = false;
    }

    private static void AddFooterBanner(RectTransform column, float width, Transform webAnchor)
    {
        var row = new GameObject("cn_mod_guide_footer", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        row.transform.SetParent(column, false);
        RectTransform panel = (RectTransform)row.transform;

        Image bg = row.GetComponent<Image>();
        bg.sprite = UiChrome.RecessWell(true);
        bg.type = Image.Type.Sliced;
        bg.color = Color.white;
        bg.raycastTarget = false;

        UiToolbar.StoneButton btn = UiToolbar.CompactButton(panel, "cn_mod_guide_footer_web",
            UiMobile.Touch ? UiKit.Localize("cn_update_notice_site_button", "前往星空社下载") : UiKit.Localize("cn_mod_guide_reader_web", "打开完整网页"), 0f, 0f,
            () => { if (UiMobile.Touch) Application.OpenURL("https://xingkongshe.top/mods.html"); else ModGuideEntry.OpenGuide(webAnchor); },
            UiToolbar.ButtonTone.Gold, 0f, UiToolbar.ButtonHeight, 13);

        string tip = UiKit.Localize("cn_mod_guide_footer_note",
            "完整规则速查、实机图录与常见问题已收于随包离线网页。");
        float textW = Mathf.Max(100f, width - CardPadX * 2f - btn.width - 14f);
        float textH = PlaceParagraph(panel, tip, 14, UiPalette.SlabInkMuted, CardPadX, CardPadY, textW);
        float totalH = Mathf.Max(textH + CardPadY * 2f, UiToolbar.ButtonHeight + CardPadY * 2f);

        btn.SetPosition(Mathf.Max(CardPadX, width - CardPadX - btn.width), (totalH - btn.height) * 0.5f);

        LayoutElement layout = row.GetComponent<LayoutElement>();
        layout.preferredWidth = width;
        layout.preferredHeight = totalH;
        layout.minHeight = totalH;
        UiKit.TopLeft(panel, 0f, 0f, width, totalH);
    }

    internal static float PlaceParagraph(RectTransform panel, string value, int size, Color color,
                                        float x, float y, float width)
    {
        float minHeight = Mathf.Ceil(size * 1.45f);
        Text text = UiKit.TextAt(panel, value ?? string.Empty, size, TextAnchor.UpperLeft,
            color, x, y, width, minHeight, UiFontRole.Body);
        text.supportRichText = false;
        text.raycastTarget = false;

        float height = Mathf.Max(minHeight, ReaderParagraph.Place(text, x, y, width));
        UiKit.TopLeft(text.rectTransform, x, y, width, height);
        return height;
    }

    private static void CreateSeal(Transform parent, string ch, UiCompactRow.SealStyle style,
                                   float x, float y, float size, int fontSize)
    {
        Color borderColor;
        Color inkColor;
        switch (style)
        {
            case UiCompactRow.SealStyle.Civil:
                borderColor = UiPalette.CivilInk;
                inkColor = UiPalette.CivilInk;
                break;
            case UiCompactRow.SealStyle.Martial:
                borderColor = UiPalette.MartialInk;
                inkColor = UiPalette.MartialInk;
                break;
            case UiCompactRow.SealStyle.Gold:
                borderColor = UiPalette.Bronze;
                inkColor = UiPalette.SlabGold;
                break;
            default:
                borderColor = UiPalette.SlabInkFaint;
                inkColor = UiPalette.SlabInkMuted;
                break;
        }

        var wellGo = new GameObject("cn_guide_seal_well", typeof(RectTransform), typeof(Image));
        wellGo.transform.SetParent(parent, false);
        RectTransform wellRect = (RectTransform)wellGo.transform;
        UiKit.TopLeft(wellRect, x, y, size, size);
        Image wellImg = wellGo.GetComponent<Image>();
        wellImg.sprite = UiChrome.RecessWell(true);
        wellImg.type = Image.Type.Sliced;
        wellImg.color = Color.white;
        wellImg.raycastTarget = false;

        var frameGo = new GameObject("cn_guide_seal_frame", typeof(RectTransform), typeof(Image));
        frameGo.transform.SetParent(wellRect, false);
        UiKit.TopLeft(frameGo.transform as RectTransform, 0f, 0f, size, size);
        Image frameImg = frameGo.GetComponent<Image>();
        frameImg.sprite = UiChrome.HollowSealFrame();
        frameImg.type = Image.Type.Sliced;
        frameImg.color = borderColor;
        frameImg.raycastTarget = false;

        float textH = Mathf.Max(size - 2f, Mathf.Ceil(fontSize * 1.42f));
        Text txt = UiKit.TextAt(wellRect, ch ?? string.Empty, fontSize, TextAnchor.MiddleCenter,
            inkColor, 0f, (size - textH) * 0.5f, size, textH, UiFontRole.Title);
        txt.supportRichText = false;
        txt.raycastTarget = false;
    }

    private static string ReadModVersion()
    {
        ModClass mod = ModClass.Instance;
        var decl = mod == null ? null : mod.GetDeclaration();
        return decl == null ? null : decl.Version;
    }

    private static void CloseIfOpen()
    {
        if (_window == null) return;
        UiWindow w = _window;
        _window = null;
        w.Close();
    }

    private static void OpenSettingsFromGuide()
    {
        CloseIfOpen();
        if (ModClass.Instance != null)
            ModConfigureWindow.ShowWindow(ModClass.Instance.GetConfig());
    }

    private static void OpenBriefingFromGuide()
    {
        CanvasMain main = CanvasMain.instance;
        if (main == null || main.canvas_ui == null) return;
        CloseIfOpen();
        WorldBriefingWindow.Toggle(main.canvas_ui.transform);
    }

    private static void OpenTimelineFromGuide()
    {
        CanvasMain main = CanvasMain.instance;
        if (main == null || main.canvas_windows == null) return;
        CloseIfOpen();
        WorldTimelineWindow.Open(main.canvas_windows.transform);
    }

    private static void OpenChronicleFromGuide()
    {
        CanvasMain main = CanvasMain.instance;
        if (main == null || main.canvas_windows == null) return;
        CloseIfOpen();
        WorldChronicleWindow.Open(main.canvas_windows.transform);
    }
}
