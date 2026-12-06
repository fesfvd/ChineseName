using System.Collections.Generic;
using System.Globalization;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed partial class TempleHallWindow
{
    private const float ModalWidth = 500f;
    private const float ModalHeight = 620f;
    private const float DetailGap = 8f;

    private void CloseDetails()
    {
        UiWindow old = _detailWindow;
        _detailWindow = null;
        if (old != null) old.Close();
    }

    /// <summary>太庙牌位 / 功臣详情与敕定：采用 UI 3.4 紧凑居中弹层 UiWindow.OpenModal。</summary>
    private ClanScrollList OpenDetailModal(string pTitle, out float pWidth)
    {
        CloseDetails();
        _detailWindow = UiWindow.OpenModal(_window.Content, pTitle, ModalWidth, ModalHeight,
            delegate { _detailWindow = null; });
        pWidth = 0f;
        if (_detailWindow == null) return null;

        float contentW = _detailWindow.ContentWidth;
        float contentH = _detailWindow.ContentHeight;

        RectTransform well = MakeRecessWell(_detailWindow.Content, "cn_temple_detail_well",
            0f, 4f, contentW, contentH - 8f, false);

        float scrollW = Mathf.Max(120f, contentW - 16f);
        float scrollH = Mathf.Max(100f, contentH - 24f);
        ClanScrollList scroll = ClanScrollList.Create(well, well, scrollW, 16f, DetailGap,
            "cn_temple_detail_scroll", 12f);
        UiKit.TopLeft(scroll.transform as RectTransform, 8f, 8f, scrollW, scrollH);
        scroll.scroll.viewport.GetComponent<Image>().color = UiPalette.Transparent;
        pWidth = scroll.ListWidth - 4f;
        return scroll;
    }

    private void OpenTablet(TempleTablet tablet)
    {
        float width;
        string modalTitle = (tablet.temple.Length > 0 ? tablet.temple + " · " : string.Empty)
            + DisplayName(tablet.actorName, tablet.actorId);
        ClanScrollList scroll = OpenDetailModal(modalTitle, out width);
        if (scroll == null) return;
        Transform content = scroll.content;

        ModalSection(content, width, tablet.temple.Length > 0 ? tablet.temple : L("cn_temple_no_title", "未立庙号"));
        ModalParagraph(content, width, TabletYears(tablet), UiPalette.SlabInk);
        ModalParagraph(content, width, tablet.generationKnown
            ? string.Format(L("cn_temple_generation", "本朝第 {0} 世"), tablet.dynastyGeneration)
            : tablet.dynastyGeneration != TempleHallReport.UnknownPaternalGeneration && tablet.dynastyGeneration <= 0
            ? L("cn_temple_generation_proved_pending", "父系已证，礼制世次待定 · 按入庙序暂列")
            : L("cn_temple_generation_unknown", "父系世次失载 · 按入庙序暂列"), UiPalette.SlabInkMuted);

        foreach (TempleReignFact r in tablet.reigns)
        {
            if (!string.IsNullOrEmpty(r.sourceStage))
                ModalParagraph(content, width, r.sourceStage, UiPalette.SlabInkFaint);
            ModalParagraph(content, width, string.Format(L("cn_temple_reign_fact", "第 {0} 任 · {1}–{2}\n自动庙号：{3}\n现行庙号：{4}"),
                r.sequence, Year(r.startYear), Year(r.endYear), EmptyTitle(r.autoTemple), EmptyTitle(r.effectiveTemple)),
                UiPalette.SlabInkMuted);
            LedgerRow title = _report.PosthumousOf(r);
            if (title != null && !string.IsNullOrEmpty(title.posthumous))
                ModalParagraph(content, width, string.Format(L("cn_temple_posthumous", "谥号：{0}"), title.posthumous),
                    UiPalette.SlabInk);
            if (title != null && !string.IsNullOrEmpty(title.posthumousReason))
                ModalParagraph(content, width, string.Format(L("cn_temple_posthumous_note", "谥议：{0}"), title.posthumousReason),
                    UiPalette.SlabInkMuted);
        }
        if (tablet.restorationSuccess)
            ModalParagraph(content, width, tablet.absenceReason == "Revoked"
                ? L("cn_temple_restoration_revoked", "复国接统资格有据，玩家敕罢优先，列殿外别录。")
                : L("cn_temple_restoration_qualified", "实际完成复国接统，依此资格入祀；未立庙号者不补造名号。"), UiPalette.SlabGold);
        if (tablet.temple.Length == 0 && (!tablet.restorationSuccess || tablet.absenceReason == "Revoked"))
            ModalParagraph(content, width, Absence(tablet.absenceReason), UiPalette.SlabGold);

        if (tablet.consorts.Count > 0)
        {
            ModalSection(content, width, L("cn_temple_consorts", "同祀后妃 · 已记录配偶"));
            foreach (TemplePersonFact person in tablet.consorts)
                ModalParagraph(content, width, DisplayName(person.actorName, person.actorId), UiPalette.SlabInk);
        }

        ModalNavigation(content, width, tablet.actorId);

        if (_editing && CanWrite())
        {
            ModalSection(content, width, L("cn_temple_edit_title", "敕定庙号"));
            ModalParagraph(content, width, L("cn_temple_input_hint", "输入二至四个汉字。确认将作用于本朝该君主的全部任期。"),
                UiPalette.SlabInkMuted);
            string draft = tablet.temple;
            ModalInput(content, width, draft, delegate(string value) { draft = value ?? string.Empty; });

            // 紧凑三钮横排（自适应等分，绝不竖叠通栏黑砖）
            ModalButtonRow(content, width,
                new ModalBtnSpec { label = L("cn_temple_btn_confirm", "敕定庙号"), tone = UiToolbar.ButtonTone.Gold,
                    action = delegate { SaveTemple(tablet.actorId, 1, draft); } },
                new ModalBtnSpec { label = L("cn_temple_revoke", "敕罢庙号"), tone = UiToolbar.ButtonTone.SealActive,
                    action = delegate { SaveTemple(tablet.actorId, 2, string.Empty); } },
                new ModalBtnSpec { label = L("cn_temple_btn_restore", "恢复自动"), tone = UiToolbar.ButtonTone.Stone,
                    action = delegate { SaveTemple(tablet.actorId, 0, string.Empty); } });
        }

        FinishDetails(scroll);
    }

    private void OpenPerson(MeritCandidate person)
    {
        float width;
        string wingPrefix = person.wing == MeritWing.EastCivil ? L("cn_temple_east", "东庑 · 文臣")
            : person.wing == MeritWing.WestMilitary ? L("cn_temple_west", "西庑 · 武将")
            : L("cn_temple_title", "太庙");
        ClanScrollList scroll = OpenDetailModal(wingPrefix + " · " + DisplayName(person.actorName, person.actorId), out width);
        if (scroll == null) return;
        Transform content = scroll.content;

        MeritPersonFact fact = _report.people.Find(p => p.actorId == person.actorId);
        MeritNarrativeProfile profile = MeritNarrativeCore.Build(person, L);
        foreach (string origin in person.origins)
            ModalParagraph(content, width, origin, UiPalette.SlabInkFaint);

        ModalSection(content, width, L("cn_lingyan_sec_chronicle", "功 臣 纪 略"));
        ModalParagraph(content, width, profile.summaryParagraph, UiPalette.SlabInk);

        var trackParts = new List<string>();
        if (profile.hasCivil)
            trackParts.Add(string.Format(L("cn_temple_score_civil_clean", "文治总评 {0}"), Score(person.civilScore)));
        if (profile.hasMilitary)
            trackParts.Add(string.Format(L("cn_temple_score_martial_clean", "武功总评 {0}"), Score(person.militaryScore)));
        if (trackParts.Count > 0)
        {
            ModalParagraph(content, width, string.Join(" · ", trackParts) + "（"
                + L("cn_temple_threshold_clean", "自动入庑须单轨满 60 分且历史完整") + "）", UiPalette.SlabGold);
        }
        else
        {
            ModalParagraph(content, width, L("cn_temple_below_threshold", "现有事实未达自动入庑门槛。"), UiPalette.SlabInkFaint);
        }

        if (profile.hasCivil && profile.civilTiles.Count > 0)
            ModalParagraph(content, width, FormatTileStrip(profile.civilTiles), UiPalette.CivilInk);
        if (profile.hasMilitary && profile.militaryTiles.Count > 0)
            ModalParagraph(content, width, FormatTileStrip(profile.militaryTiles), UiPalette.MartialInk);

        if (person.legacySnapshot)
        {
            ModalParagraph(content, width, L("cn_lingyan_tag_legacy", "旧规快照 · 待重评") + " · "
                + (!string.IsNullOrEmpty(person.legacySummary) ? person.legacySummary : L("cn_lingyan_legacy_desc", "升级前旧规自动结果，不参与现行 60 分排名")),
                UiPalette.SlabGold);
        }

        MeritDecreeFact decree = _report.decrees.FindLast(d => d.actorId == person.actorId);
        if (decree != null && decree.action != 0)
        {
            ModalParagraph(content, width, decree.action == 2
                ? L("cn_temple_excluded", "现行敕定：黜撤配享")
                : L("cn_temple_decreed", "敕定") + " · " + Wing((MeritWing)decree.wing), UiPalette.SlabGold);
        }

        if (profile.civilCityRows.Count > 0)
        {
            ModalSection(content, width, L("cn_lingyan_sub_cities", "治城履历"));
            foreach (MeritDeedRow row in profile.civilCityRows)
                ModalParagraph(content, width, FormatDeedLine(row), UiPalette.SlabInkMuted);
        }
        if (profile.regencyRows.Count > 0)
        {
            ModalSection(content, width, L("cn_lingyan_sub_regency", "幼主辅政"));
            foreach (MeritDeedRow row in profile.regencyRows)
                ModalParagraph(content, width, FormatDeedLine(row), UiPalette.SlabInkMuted);
        }
        if (profile.siegeRows.Count > 0)
        {
            ModalSection(content, width, L("cn_lingyan_sub_sieges", "攻城拔寨"));
            foreach (MeritDeedRow row in profile.siegeRows)
                ModalParagraph(content, width, FormatDeedLine(row), UiPalette.SlabInkMuted);
        }
        if (profile.generalshipRows.Count > 0)
        {
            ModalSection(content, width, L("cn_lingyan_sub_generalships", "统军履历"));
            foreach (MeritDeedRow row in profile.generalshipRows)
                ModalParagraph(content, width, FormatDeedLine(row), UiPalette.SlabInkMuted);
        }
        if (!string.IsNullOrEmpty(profile.warSummary))
        {
            ModalSection(content, width, L("cn_lingyan_sub_wars", "从征战事"));
            ModalParagraph(content, width, profile.warSummary, UiPalette.SlabInkMuted);
        }
        if (!string.IsNullOrEmpty(profile.slainFootnote))
            ModalParagraph(content, width, profile.slainFootnote, UiPalette.SlabInkFaint);

        if (profile.civilScoreRows.Count > 0 || profile.militaryScoreRows.Count > 0)
        {
            ModalSection(content, width, L("cn_temple_score_details", "配享评分细则"));
            foreach (MeritScoreRow r in profile.civilScoreRows)
                ModalParagraph(content, width, "• " + r.label + "（" + r.detail + "）：" + r.value, UiPalette.SlabInkMuted);
            foreach (MeritScoreRow r in profile.militaryScoreRows)
                ModalParagraph(content, width, "• " + r.label + "（" + r.detail + "）：" + r.value, UiPalette.SlabInkMuted);
        }

        ModalNavigation(content, width, person.actorId);

        if (_editing && CanWrite())
        {
            if (fact == null || !fact.deceased || fact.inMainHall)
            {
                ModalParagraph(content, width, L("cn_temple_merit_ineligible", "仅有据已故且未入正殿者可敕定配享。"), UiPalette.SlabInkFaint);
            }
            else
            {
                ModalSection(content, width, L("cn_temple_edit_merit", "敕定两庑配享"));
                ModalButtonRow(content, width,
                    new ModalBtnSpec { label = L("cn_temple_btn_east", "敕入东庑"), tone = UiToolbar.ButtonTone.Gold,
                        action = delegate { SaveMerit(person.actorId, 1, 1); } },
                    new ModalBtnSpec { label = L("cn_temple_btn_west", "敕入西庑"), tone = UiToolbar.ButtonTone.Gold,
                        action = delegate { SaveMerit(person.actorId, 1, 2); } });
                ModalButtonRow(content, width,
                    new ModalBtnSpec { label = L("cn_temple_btn_revoke_merit", "黜撤配享"), tone = UiToolbar.ButtonTone.SealActive,
                        action = delegate { SaveMerit(person.actorId, 2, 0); } },
                    new ModalBtnSpec { label = L("cn_temple_btn_restore", "恢复自动"), tone = UiToolbar.ButtonTone.Stone,
                        action = delegate { SaveMerit(person.actorId, 0, 0); } });
            }
        }

        FinishDetails(scroll);
    }

    private static string FormatTileStrip(List<MeritStatTile> pTiles)
    {
        var parts = new List<string>(pTiles.Count);
        foreach (MeritStatTile t in pTiles)
            parts.Add(t.label + " " + t.value);
        return string.Join(" · ", parts);
    }

    private static string FormatDeedLine(MeritDeedRow pRow)
    {
        string head = !string.IsNullOrEmpty(pRow.rightMeta) ? pRow.title + " · " + pRow.rightMeta : pRow.title;
        return !string.IsNullOrEmpty(pRow.detail) ? head + "\n" + pRow.detail : head;
    }

    private struct ModalBtnSpec
    {
        internal string label;
        internal UiToolbar.ButtonTone tone;
        internal UnityAction action;
    }

    private void ModalNavigation(Transform content, float width, long actorId)
    {
        ModalButtonRow(content, width,
            new ModalBtnSpec { label = L("cn_temple_biography", "查看列传"), tone = UiToolbar.ButtonTone.Stone,
                action = delegate { if (_detailWindow != null) ChronicleWindow.OpenBiography(_kingdomId, actorId, _detailWindow.Content); } },
            new ModalBtnSpec { label = L("cn_temple_lineage", "查看世系"), tone = UiToolbar.ButtonTone.Stone,
                action = delegate { if (_detailWindow != null) LineageEntry.Open(new LedgerRow { toId = actorId }, _detailWindow.Content, L("cn_temple_title", "太庙")); } });
    }

    private static void ModalSection(Transform pContent, float pWidth, string pTitle)
    {
        RectTransform row = Row(pContent, pWidth);
        MakeText(row, pTitle, 15, TextAnchor.MiddleLeft, UiPalette.SlabGold, 4f, 4f, pWidth - 8f, 22f, UiFontRole.Title);
        UiKit.Hairline(row, 4f, 28f, pWidth - 8f, UiPalette.EdgeDark);
        UiKit.Hairline(row, 4f, 29f, pWidth - 8f, UiPalette.LipRecessBottom);
        SizeRow(row, pWidth, 32f);
    }

    private static void ModalParagraph(Transform pContent, float pWidth, string pText, Color pColor)
    {
        RectTransform row = Row(pContent, pWidth);
        UnityEngine.UI.Text text = MakeText(row, pText, 13, TextAnchor.UpperLeft, pColor, 4f, 2f, pWidth - 8f, 20f, UiFontRole.Body);
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        float h = Mathf.Max(20f, ReaderParagraph.Place(text, 4f, 2f, pWidth - 8f)) + 4f;
        SizeRow(row, pWidth, h);
    }

    private static void ModalButtonRow(Transform pContent, float pWidth, params ModalBtnSpec[] pButtons)
    {
        if (pButtons == null || pButtons.Length == 0) return;
        const float gap = 8f;
        const float btnH = 31f;
        RectTransform row = Row(pContent, pWidth);
        float innerW = pWidth - 8f;
        float eachW = Mathf.Floor((innerW - gap * (pButtons.Length - 1)) / pButtons.Length);
        for (int i = 0; i < pButtons.Length; i++)
        {
            ModalBtnSpec spec = pButtons[i];
            UiToolbar.CompactButton(row, "cn_modal_btn_" + i, spec.label,
                4f + i * (eachW + gap), 2f, spec.action, spec.tone, eachW, btnH, 13);
        }
        SizeRow(row, pWidth, btnH + 4f);
    }

    private static void ModalInput(Transform content, float width, string value, UnityAction<string> changed)
    {
        const int fontSize = 18;
        float textH = Mathf.Ceil(fontSize * 1.45f); // 27px >= 18*1.375
        float height = textH + 12f;

        RectTransform row = Row(content, width);
        SizeRow(row, width, height);

        GameObject box = new GameObject("cn_temple_input_box", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        box.transform.SetParent(row, false);
        UiKit.TopLeft(box.transform as RectTransform, 4f, 0f, width - 8f, height);

        Image background = box.GetComponent<Image>();
        background.sprite = UiChrome.RecessWell(true);
        background.type = Image.Type.Sliced;
        background.color = Color.white;

        InputField input = box.AddComponent<InputField>();
        input.targetGraphic = background;
        input.colors = UiPalette.StoneTint();
        input.lineType = InputField.LineType.SingleLine;

        UnityEngine.UI.Text text = MakeText(box.transform, string.Empty, fontSize, TextAnchor.MiddleLeft,
            UiPalette.SlabGold, 10f, (height - textH) * 0.5f, width - 28f, textH, UiFontRole.Title);
        UnityEngine.UI.Text placeholder = MakeText(box.transform, L("cn_temple_input_placeholder", "输入二至四字庙号…"),
            13, TextAnchor.MiddleLeft, UiPalette.SlabInkFaint, 10f, (height - 20f) * 0.5f, width - 28f, 20f, UiFontRole.Body);

        input.textComponent = text;
        input.placeholder = placeholder;
        input.text = value;
        // 输入法组词期间只改草稿，不重建窗口或输入框。
        input.onValueChanged.AddListener(changed);
    }

    private void SaveTemple(long actorId, int mode, string value)
    {
        if (!CanWrite()) { Notice(Error("temple_read_only")); return; }
        if (mode == 1)
        {
            TempleDecreeValidation valid = TempleHallCore.ValidateTempleDecree(_report.reigns, actorId, mode, value);
            if (!valid.valid) { Notice(Error(valid.error)); return; }
            Font font = UiFont.Get(UiFontRole.Title);
            string missing = string.Empty;
            foreach (char c in valid.normalizedTemple)
                if ((font == null || !font.HasCharacter(c)) && missing.IndexOf(c) < 0) missing += c;
            if (missing.Length > 0)
            {
                Notice(string.Format(L("cn_temple_font_missing", "当前牌位字体缺少这些字：{0}。请修改后再确认。"), missing));
                return;
            }
        }
        string error;
        if (!LineageLedger.TrySetTempleDecree(_kingdomId, _polityIndex, actorId, mode, value, out error))
        { Notice(Error(error)); return; }
        Saved();
    }

    private void SaveMerit(long actorId, int action, int wing)
    {
        if (!CanWrite()) { Notice(Error("temple_read_only")); return; }
        string error;
        if (!LineageLedger.TrySetMeritDecree(_kingdomId, _polityIndex, actorId, action, wing, string.Empty, out error))
        { Notice(Error(error)); return; }
        Saved();
    }

    private void Saved()
    {
        CloseDetails();
        Render(false);
        KingdomLineageTab.Refresh(false);
        KingdomLineageWindow.RefreshForKingdom(_kingdomId);
        CountryHistoryWindow.RefreshForKingdom(_kingdomId);
        ChronicleWindow.RefreshForKingdom(_kingdomId);
        LingyanGalleryWindow.RefreshForKingdom(_kingdomId);
        Notice(L("cn_temple_saved", "敕定已应用，请保存游戏；重载后随该存档保留。"));
    }

    private void FinishDetails(ClanScrollList pScroll)
    {
        if (_detailWindow == null) return;
        UiKit.ApplyFont(_detailWindow.Frame);
        PlainText(_detailWindow.Frame);
        Canvas.ForceUpdateCanvases();
        if (pScroll != null && pScroll.content != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(pScroll.content);
            pScroll.ResetToTop();
        }
    }

    private static void Notice(string value) { WorldTip.showNowTop(value, false); }
    private static string EmptyTitle(string value) { return string.IsNullOrEmpty(value) ? L("cn_temple_no_title", "未立庙号") : value; }
    private static string Score(double value) { return value.ToString("0.##", CultureInfo.InvariantCulture); }
    private static string Wing(MeritWing wing)
    {
        return wing == MeritWing.EastCivil ? L("cn_temple_east", "东庑 · 文臣")
            : wing == MeritWing.WestMilitary ? L("cn_temple_west", "西庑 · 武将") : L("cn_temple_auto_wing", "自动主庑");
    }

    private static string Absence(string kind)
    {
        switch (kind)
        {
            case "Revoked": return L("cn_temple_absence_revoked", "玩家敕罢庙号");
            case "GrassKing": return L("cn_temple_absence_grass", "草头王，未立庙号");
            case "Minor": return L("cn_temple_absence_minor", "幼主，未立庙号");
            case "Evil": return L("cn_temple_absence_evil", "恶谥，未立庙号");
            case "CountryFall": return L("cn_temple_absence_extinct", "亡国，未立庙号");
            default: return L("cn_temple_absence_missing", "庙号未立或缘由失载");
        }
    }

    private static string Error(string key)
    {
        switch (key)
        {
            case "temple_read_only": return L("cn_temple_read_only", "账本只读或世界未就绪，请重新打开。");
            case "temple_invalid_mode": return L("cn_temple_invalid_mode", "敕定模式无效。");
            case "temple_actor_not_found": return L("cn_temple_actor_not_found", "本朝君主身份失载。");
            case "temple_deceased_required": return L("cn_temple_deceased_required", "仅可敕定已故君主。");
            case "temple_invalid_characters": return L("cn_temple_invalid_characters", "庙号只能使用汉字。");
            case "temple_invalid_length": return L("cn_temple_invalid_length", "庙号须为二至四个汉字。");
            case "temple_duplicate": return L("cn_temple_duplicate", "同朝已有其他君主使用此庙号。");
            case "temple_dynasty_not_found": return L("cn_temple_dynasty_not_found", "朝属失载，请重新打开。");
            case "merit_invalid_action": return L("cn_merit_invalid_action", "配享敕定动作无效。");
            case "merit_invalid_wing": return L("cn_merit_invalid_wing", "庑位无效。");
            case "merit_actor_not_found": return L("cn_merit_actor_not_found", "本朝人物身份失载。");
            case "merit_deceased_required": return L("cn_merit_deceased_required", "仅可敕定有据已故人物。");
            case "merit_main_hall_excluded": return L("cn_merit_main_hall_excluded", "正殿君主不可重复配享两庑。");
            case "merit_wing_required": return L("cn_merit_wing_required", "请指定东庑或西庑。");
            case "merit_wing_cap": return L("cn_merit_wing_cap", "已达每庑安全席位上限。");
            default: return L("cn_temple_save_failed", "敕定未能应用，请刷新后重试。");
        }
    }
}
