using System;
using System.Collections.Generic;
using System.Globalization;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed partial class LingyanGalleryWindow
{
    private const float ModalWidth = 500f;
    private const float ModalHeight = 640f;
    private const float DetailGap = 8f;

    private bool _scoreDetailsOpen;
    private int _decreeWingDraft = 1;
    private string _decreeRankDraft = string.Empty;

    private void CloseDetails()
    {
        UiWindow old = _detailWindow;
        _detailWindow = null;
        if (old != null) old.Close();
    }

    private void OpenPersonModal(MeritCandidate pCand, int pRank, bool pKeepFold = false)
    {
        if (pCand == null || _window == null) return;
        if (!pKeepFold)
        {
            _scoreDetailsOpen = false;
            _decreeWingDraft = MeritHallCore.BestDisplayWing(pCand) == MeritWing.WestMilitary ? 2 : 1;
            _decreeRankDraft = pCand.decreedRank > 0 ? pCand.decreedRank.ToString(CultureInfo.InvariantCulture) : string.Empty;
        }
        CloseDetails();

        string displayName = DisplayName(pCand.actorName, pCand.actorId);
        string title = (pRank > 0 ? string.Format(L("cn_lingyan_rank_fmt", "第 {0} 席"), RankLabel(pRank)) + " · " : string.Empty) + displayName;
        _detailWindow = UiWindow.OpenModal(_window.Content, title, ModalWidth, ModalHeight,
            delegate { _detailWindow = null; });
        if (_detailWindow == null) return;

        float cw = _detailWindow.ContentWidth;
        float ch = _detailWindow.ContentHeight;
        RectTransform well = MakeRecessWell(_detailWindow.Content, "cn_lingyan_detail_well", 0f, 4f, cw, ch - 8f, false);
        float scrollW = Mathf.Max(120f, cw - 16f);
        float scrollH = Mathf.Max(100f, ch - 24f);
        ClanScrollList scroll = ClanScrollList.Create(well, well, scrollW, 14f, DetailGap, "cn_lingyan_detail_scroll", 10f);
        UiKit.TopLeft(scroll.transform as RectTransform, 8f, 8f, scrollW, scrollH);
        scroll.scroll.viewport.GetComponent<Image>().color = UiPalette.Transparent;

        Transform content = scroll.content;
        float w = scroll.ListWidth - 4f;
        Actor liveActor = !pCand.deceased ? ClanLineageCanvas.Live(pCand.actorId) : null;
        MeritNarrativeProfile profile = MeritNarrativeCore.Build(pCand, L);

        // 1. 顶头 78×78 肖像区 + 导航按钮 + 所属朝段
        BuildModalHero(content, w, pCand, liveActor);
        foreach (var honor in LineageLedger.LingyanHonors(_kingdomId, _polityIndex))
            if (honor.actorId == pCand.actorId)
            {
                ModalParagraph(content, w, HonorLine(honor), UiPalette.SlabInkMuted);
                break;
            }
        BuildAwardHistory(content, w, pCand.actorId);
        foreach (string origin in pCand.origins)
            ModalParagraph(content, w, origin, UiPalette.SlabInkFaint);
        if (LineageLedger.TryGetOfficeRetirement(pCand.actorId, false, out var civilRetirement) &&
            civilRetirement.kingdomId == _kingdomId && civilRetirement.dynastyIndex == _polityIndex)
            ModalParagraph(content, w, string.Format(L("cn_lingyan_civil_retirement", "世界第 {0} 年从太守任上致仕"), civilRetirement.year), UiPalette.SlabInkMuted);
        if (LineageLedger.TryGetOfficeRetirement(pCand.actorId, true, out var militaryRetirement) &&
            militaryRetirement.kingdomId == _kingdomId && militaryRetirement.dynastyIndex == _polityIndex)
            ModalParagraph(content, w, string.Format(L("cn_lingyan_military_retirement", "世界第 {0} 年从都尉任上致仕"), militaryRetirement.year), UiPalette.SlabInkMuted);

        // 2. 总评与进度（只展有据轨，不向无关轨刷「历史失载」）
        BuildModalScoreHeader(content, w, pCand, profile);

        // 3. 功臣纪略（叙事摘要匣）
        BuildModalNarrativeBox(content, w, profile);

        // 4. 按主轨优先展开核心勋绩四宫格与真实事迹履历
        if (profile.primaryWing == MeritWing.WestMilitary)
        {
            if (profile.hasMilitary) BuildModalMilitaryChronicle(content, w, profile);
            if (profile.hasCivil) BuildModalCivilChronicle(content, w, profile);
        }
        else
        {
            if (profile.hasCivil) BuildModalCivilChronicle(content, w, profile);
            if (profile.hasMilitary) BuildModalMilitaryChronicle(content, w, profile);
        }

        // 5. 覆盖缺口、资格与历史兼容注记（只在确有需要时出现）
        string coverageSummary = CandidateCoverageSummary(pCand);
        if (coverageSummary.Length > 0)
            ModalParagraph(content, w, coverageSummary, UiPalette.SlabInkMuted);
        string eligibilityError = MeritHallCore.LingyanEligibilityError(pCand.lingyanEligibility);
        if (eligibilityError.Length > 0)
        {
            ModalParagraph(content, w, LingyanError(eligibilityError), UiPalette.SlabInkMuted);
            if (pCand.decreed)
                ModalParagraph(content, w, L("cn_lingyan_grant_retained", "已有敕入保留，可调整席次、黜出或恢复自动；恢复自动后重新判断资格。"), UiPalette.SlabInkFaint);
        }
        if (pCand.deathAffiliationUnknown)
            ModalParagraph(content, w, L("cn_lingyan_death_affiliation_unknown", "死亡国属未载"), UiPalette.SlabInkFaint);
        if (_report.context == LingyanContext.Historical)
            ModalParagraph(content, w, L("cn_lingyan_historical_scope", "故阁名单依现存史实评定。"), UiPalette.SlabInkFaint);

        if (pCand.legacySnapshot)
        {
            ModalSection(content, w, L("cn_lingyan_tag_legacy", "旧规快照 · 待重评"));
            ModalParagraph(content, w, !string.IsNullOrEmpty(pCand.legacySummary)
                ? pCand.legacySummary
                : L("cn_lingyan_legacy_desc", "升级前旧规自动结果，不参与现行 60 分排名"), UiPalette.SlabInkMuted);
        }

        // 6. 可折叠功绩评分细则（保留完整透明核算，不喧宾夺主）
        if (profile.civilScoreRows.Count > 0 || profile.militaryScoreRows.Count > 0)
        {
            string foldLabel = _scoreDetailsOpen
                ? L("cn_lingyan_score_fold_close", "▾ 收起功绩评分细则")
                : L("cn_lingyan_score_fold_open", "▸ 查看功绩评分细则");
            ModalButtonRow(content, w, new ModalBtnSpec
            {
                label = foldLabel,
                tone = UiToolbar.ButtonTone.Stone,
                action = delegate { _scoreDetailsOpen = !_scoreDetailsOpen; OpenPersonModal(pCand, pRank, true); }
            });
            if (_scoreDetailsOpen)
                BuildModalScoreDetails(content, w, profile);
        }

        // 7. 凌烟阁独立敕定区（仅开启敕定模式且非只读时显现）
        if (_editing && CanWrite())
            BuildModalDecreePanel(content, w, pCand, pRank);
        if (HeavenlyPenModal.Available && MeritHallCore.LingyanEligibilityError(pCand.lingyanEligibility).Length == 0
            && !pCand.isDynastyMonarch && (pCand.deceased || _report.context == LingyanContext.Current))
            BuildDirectHonorButton(content, w, pCand);
        bool peerageTarget = pCand.deceased
            ? !pCand.deathAffiliationUnknown && pCand.lingyanEligibility == LingyanEligibility.Historical
            : pCand.lingyanEligibility == LingyanEligibility.Eligible;
        if (_report.context == LingyanContext.Current && peerageTarget &&
            HeavenlyPenModal.PeerageCourtMatches(_kingdomId, _polityIndex))
            BuildPeerageDecreeButton(content, w, pCand);

        UiKit.ApplyFont(_detailWindow.Frame);
        PlainText(_detailWindow.Frame);
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
        scroll.ResetToTop();
    }

    private void BuildAwardHistory(Transform content, float width, long actorId)
    {
        bool hasHistory = false;
        var peerages = CareerHistoryText29.ShowPeerages ? LineageLedger.Peerages29(actorId) : null;
        foreach (string line in CareerHistoryText29.CareerLines(actorId, LineageLedger.Honors29(actorId),
            peerages, (kingdom, year, dynasty) => year <= _report.currentYear && _report.honorStages29.Contains((kingdom, dynasty))))
        {
            if (!hasHistory) ModalSection(content, width, CareerHistoryText29.L("award_history", "授荣与封爵"));
            hasHistory = true;
            ModalParagraph(content, width, line, UiPalette.SlabInkMuted);
        }
    }

    private void BuildPeerageDecreeButton(Transform content, float width, MeritCandidate candidate)
    {
        long kingdomId = _kingdomId;
        int dynastyIndex = _polityIndex;
        UiWindow details = _detailWindow;
        ModalButtonRow(content, width, new ModalBtnSpec
        {
            label = HeavenlyPenModal.PeerageActionLabel,
            tone = UiToolbar.ButtonTone.Gold,
            action = () => HeavenlyPenModal.OpenPeerage(details.Content, kingdomId, dynastyIndex,
                candidate.actorId, candidate.actorName, candidate.deceased,
                () => _detailWindow == details && _kingdomId == kingdomId && _polityIndex == dynastyIndex,
                () => { CloseDetails(); Render(false); })
        });
    }

    private void BuildDirectHonorButton(Transform content, float width, MeritCandidate candidate)
    {
        long kingdomId = _kingdomId;
        int polityIndex = _polityIndex;
        UiWindow details = _detailWindow;
        ModalButtonRow(content, width, new ModalBtnSpec
        {
            label = HeavenlyPenModal.HonorActionLabel(candidate.deceased),
            tone = UiToolbar.ButtonTone.Gold,
            action = () => HeavenlyPenModal.OpenHonor(details.Content, kingdomId, polityIndex, candidate,
                () => _detailWindow == details && _kingdomId == kingdomId && _polityIndex == polityIndex,
                () => { CloseDetails(); Render(false); })
        });
    }

    private void BuildModalHero(Transform pContent, float pW, MeritCandidate pCand, Actor pLive)
    {
        RectTransform row = Row(pContent, pW);
        const float nicheSize = 78f;
        BuildAvatarNiche(row, pCand, pLive, 4f, 4f, nicheSize, true, false);

        float rx = 4f + nicheSize + 12f;
        float rw = Mathf.Max(120f, pW - rx - 4f);
        Text name = MakeText(row, DisplayName(pCand.actorName, pCand.actorId),
            17, TextAnchor.UpperLeft, UiPalette.SlabGold, rx, 4f, rw, 25f, UiFontRole.Title);
        float y = 7f + ReaderParagraph.Place(name, rx, 4f, rw);
        string identity = NameplateText(pCand.actorId, pCand.deceased, rw);
        DrawNameplate(row, identity, rx, y, rw, TextAnchor.UpperLeft);
        y += NameplateTextHeight(identity, rw);
        Text role = MakeText(row, RoleOrDeathText(pCand),
            12, TextAnchor.UpperLeft, pLive != null ? AliveGreen : UiPalette.SlabInkMuted,
            rx, y, rw, 18f, UiFontRole.Body);
        y += ReaderParagraph.Place(role, rx, y, rw) + 2f;

        string eligibilityError = MeritHallCore.LingyanEligibilityError(pCand.lingyanEligibility);
        string status = pCand.decreed ? L("cn_lingyan_status_decreed", "敕定入阁")
            : eligibilityError.Length > 0 ? L("cn_lingyan_status_ineligible", "当前不参与自动选拔")
            : pCand.galleryRank > 0 ? L("cn_lingyan_status_auto", "满 60 线自动入阁")
            : pCand.militaryPartialPassed ? L("cn_lingyan_tag_passed", "已证功已达线 · 历史未全")
            : !pCand.deceased && _report.context == LingyanContext.Current
                && (pCand.civilCoverage == MeritCoverage.Complete || pCand.militaryCoverage == MeritCoverage.Complete)
                ? L("cn_lingyan_status_rising", "当朝俊彦 · 未满 60 线")
            : L("cn_lingyan_status_pending", "未达线或历史未全");
        Text statusText = MakeText(row, status, 11, TextAnchor.UpperLeft, UiPalette.SlabInkFaint, rx, y, rw, 17f, UiFontRole.Body);
        SizeRow(row, pW, Mathf.Max(nicheSize + 10f, y + ReaderParagraph.Place(statusText, rx, y, rw) + 4f));

        bool openActorPanel = _viewMode == RisingView;
        string navigationLabel = pLive == null ? L("cn_lingyan_btn_locate_off", "已故无活像")
            : openActorPanel ? L("cn_lingyan_btn_open_actor", "打开人物面板")
            : L("cn_lingyan_btn_locate", "地图定位");
        ModalButtonRow(pContent, pW,
            new ModalBtnSpec
            {
                label = navigationLabel,
                tone = pLive != null ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone,
                disabled = pLive == null,
                action = delegate
                {
                    if (openActorPanel) OpenLivingActorPanel(pCand.actorId);
                    else LocateLivingActor(pCand.actorId, pCand.actorName);
                }
            },
            new ModalBtnSpec
            {
                label = L("cn_temple_biography", "查看列传"),
                tone = UiToolbar.ButtonTone.Stone,
                action = delegate { if (_detailWindow != null) ChronicleWindow.OpenBiography(_kingdomId, pCand.actorId, _detailWindow.Content); }
            },
            new ModalBtnSpec
            {
                label = L("cn_temple_lineage", "查看世系"),
                tone = UiToolbar.ButtonTone.Stone,
                action = delegate { if (_detailWindow != null) LineageEntry.Open(new LedgerRow { toId = pCand.actorId }, _detailWindow.Content, L("cn_lingyan_title", "凌烟阁")); }
            });
        ModalButtonRow(pContent, pW, new ModalBtnSpec
        {
            label = CareerHistoryText29.L("identity_view_dynasty", "查看本朝履历"),
            tone = UiToolbar.ButtonTone.Stone,
            action = () => CareerDetailsModal.OpenScoped(_detailWindow.Content, pCand.actorId, _report.currentYear,
                pCand.actorName, _report.honorStages29)
        });
    }

    private static void BuildModalScoreHeader(Transform pContent, float pW, MeritCandidate pCand, MeritNarrativeProfile pProfile)
    {
        if (!pProfile.hasCivil && !pProfile.hasMilitary) return;

        RectTransform row = Row(pContent, pW);
        if (pProfile.hasCivil && pProfile.hasMilitary)
        {
            const float gap = 8f;
            float boxW = Mathf.Floor((pW - 8f - gap) * 0.5f);
            const float boxH = 60f;
            bool milPrimary = pProfile.primaryWing == MeritWing.WestMilitary;

            BuildTrackScoreCard(row, 4f, 2f, boxW, boxH,
                L("cn_lingyan_civil_overall", "文治总评") + (!milPrimary ? " · " + L("cn_lingyan_primary_tag", "主轨") : string.Empty),
                pCand.civilScore, pCand.civilCoverage, false, UiPalette.CivilInk);
            BuildTrackScoreCard(row, 4f + boxW + gap, 2f, boxW, boxH,
                L("cn_lingyan_martial_overall", "武功总评") + (milPrimary ? " · " + L("cn_lingyan_primary_tag", "主轨") : string.Empty),
                pCand.militaryScore, pCand.militaryCoverage, pCand.militaryPartialPassed, UiPalette.MartialInk);
            SizeRow(row, pW, boxH + 6f);
            return;
        }

        const float singleH = 60f;
        bool isMil = pProfile.hasMilitary;
        BuildTrackScoreCard(row, 4f, 2f, pW - 8f, singleH,
            isMil ? L("cn_lingyan_martial_overall", "武功总评") : L("cn_lingyan_civil_overall", "文治总评"),
            isMil ? pCand.militaryScore : pCand.civilScore,
            isMil ? pCand.militaryCoverage : pCand.civilCoverage,
            isMil && pCand.militaryPartialPassed,
            isMil ? UiPalette.MartialInk : UiPalette.CivilInk);
        SizeRow(row, pW, singleH + 6f);
    }

    private static void BuildTrackScoreCard(Transform pParent, float pX, float pY, float pW, float pH,
        string pLabel, double pScore, MeritCoverage pCov, bool pMilPassed, Color pAccent)
    {
        RectTransform box = MakeRecessWell(pParent, "cn_lingyan_score_box", pX, pY, pW, pH, true);
        UiKit.Hairline(box, 1f, 1f, pW - 2f, pAccent);

        string scoreText = pScore >= MeritHallRules.QualifyThreshold - 1e-6
            ? FormatScore(pScore)
            : FormatScore(pScore) + " / 60";
        float scoreW = Mathf.Clamp(UiTextFit.Estimate(scoreText, 16) + 12f, 68f, pW * 0.55f);
        MakeText(box, pLabel, 12, TextAnchor.MiddleLeft, pAccent, 10f, 6f, Mathf.Max(40f, pW - scoreW - 18f), 18f, UiFontRole.Title);
        MakeText(box, scoreText, 16, TextAnchor.MiddleRight, UiPalette.SlabGold, pW - scoreW - 10f, 4f, scoreW, 24f, UiFontRole.Title);

        float pct = Mathf.Clamp01((float)(Math.Max(0.0, pScore) / MeritHallRules.QualifyThreshold));
        BuildProgressBar(box, 10f, 32f, Mathf.Max(40f, pW - 20f), 6f, pct, pAccent);

        string covText = CoverageText(pCov, pMilPassed);
        string rightHint = pScore >= MeritHallRules.QualifyThreshold - 1e-6
            ? L("cn_lingyan_reached_line", "已达入阁线")
            : string.Format(L("cn_lingyan_gap_fmt", "尚差 {0}"), FormatScore(Math.Max(0.0, MeritHallRules.QualifyThreshold - pScore)));
        float rightW = Mathf.Clamp(UiTextFit.Estimate(rightHint, 10) + 8f, 54f, pW * 0.45f);
        MakeText(box, covText, 10, TextAnchor.MiddleLeft, UiPalette.SlabInkFaint, 10f, 41f, Mathf.Max(40f, pW - rightW - 22f), 15f, UiFontRole.Body);
        MakeText(box, rightHint, 10, TextAnchor.MiddleRight,
            pScore >= MeritHallRules.QualifyThreshold - 1e-6 ? AliveGreen : UiPalette.SlabInkMuted,
            pW - rightW - 10f, 41f, rightW, 15f, UiFontRole.Body);
    }

    private static void BuildModalNarrativeBox(Transform pContent, float pW, MeritNarrativeProfile pProfile)
    {
        if (string.IsNullOrEmpty(pProfile.summaryParagraph)) return;
        RectTransform row = Row(pContent, pW);
        float boxW = pW - 8f;
        const float padX = 14f;
        const float padTop = 26f;
        const float padBot = 10f;

        RectTransform box = MakeRecessWell(row, "cn_lingyan_narrative_box", 4f, 2f, boxW, 60f, true);
        MakeText(box, L("cn_lingyan_sec_chronicle", "功 臣 纪 略"), 11, TextAnchor.MiddleLeft,
            UiPalette.SlabGold, padX, 6f, boxW - padX * 2f, 16f, UiFontRole.Title);

        Text body = MakeText(box, pProfile.summaryParagraph, 13, TextAnchor.UpperLeft,
            UiPalette.SlabInk, padX, padTop, boxW - padX - 10f, 20f, UiFontRole.Body);
        body.horizontalOverflow = HorizontalWrapMode.Wrap;
        float textH = Mathf.Max(20f, ReaderParagraph.Place(body, padX, padTop, boxW - padX - 10f));
        float boxH = padTop + textH + padBot;
        UiKit.TopLeft(box, 4f, 2f, boxW, boxH);

        // 左端古铜竖饰线，凸显碑传纪略感
        var bar = new GameObject("cn_lingyan_narr_bar", typeof(RectTransform), typeof(Image));
        bar.transform.SetParent(box, false);
        UiKit.TopLeft(bar.transform as RectTransform, 3f, 6f, 2f, Mathf.Max(8f, boxH - 12f));
        Image barImg = bar.GetComponent<Image>();
        barImg.color = UiPalette.Bronze;
        barImg.raycastTarget = false;

        SizeRow(row, pW, boxH + 4f);
    }

    private static void BuildModalCivilChronicle(Transform pContent, float pW, MeritNarrativeProfile pProfile)
    {
        ModalSection(pContent, pW, L("cn_lingyan_sec_civil_deeds", "文治政绩"));
        if (pProfile.civilTiles.Count > 0)
            BuildStatTileGrid(pContent, pW, pProfile.civilTiles, UiPalette.CivilInk);

        if (pProfile.civilCityRows.Count > 0)
        {
            ModalSubheading(pContent, pW, L("cn_lingyan_sub_cities", "治城履历"));
            for (int i = 0; i < pProfile.civilCityRows.Count; i++)
                BuildDeedRowCard(pContent, pW, pProfile.civilCityRows[i], i % 2 == 1, UiPalette.CivilInk);
        }

        if (pProfile.regencyRows.Count > 0)
        {
            ModalSubheading(pContent, pW, L("cn_lingyan_sub_regency", "幼主辅政"));
            for (int i = 0; i < pProfile.regencyRows.Count; i++)
                BuildDeedRowCard(pContent, pW, pProfile.regencyRows[i], i % 2 == 1, UiPalette.SlabGold);
        }
    }

    private static void BuildModalMilitaryChronicle(Transform pContent, float pW, MeritNarrativeProfile pProfile)
    {
        ModalSection(pContent, pW, L("cn_lingyan_sec_martial_deeds", "武功战绩"));
        if (pProfile.militaryTiles.Count > 0)
            BuildStatTileGrid(pContent, pW, pProfile.militaryTiles, UiPalette.MartialInk);

        if (pProfile.siegeRows.Count > 0)
        {
            ModalSubheading(pContent, pW, L("cn_lingyan_sub_sieges", "攻城拔寨"));
            for (int i = 0; i < pProfile.siegeRows.Count; i++)
                BuildDeedRowCard(pContent, pW, pProfile.siegeRows[i], i % 2 == 1, UiPalette.MartialInk);
        }

        if (pProfile.generalshipRows.Count > 0)
        {
            ModalSubheading(pContent, pW, L("cn_lingyan_sub_generalships", "统军履历"));
            for (int i = 0; i < pProfile.generalshipRows.Count; i++)
                BuildDeedRowCard(pContent, pW, pProfile.generalshipRows[i], i % 2 == 1, UiPalette.MartialInk);
        }

        if (!string.IsNullOrEmpty(pProfile.warSummary))
        {
            ModalSubheading(pContent, pW, L("cn_lingyan_sub_wars", "从征战事"));
            ModalParagraph(pContent, pW, pProfile.warSummary, UiPalette.SlabInkMuted);
        }

        if (!string.IsNullOrEmpty(pProfile.slainFootnote))
            ModalParagraph(pContent, pW, pProfile.slainFootnote, UiPalette.SlabInkFaint);
    }

    private static void BuildStatTileGrid(Transform pContent, float pW, List<MeritStatTile> pTiles, Color pTrackAccent)
    {
        if (pTiles == null || pTiles.Count == 0) return;
        RectTransform row = Row(pContent, pW);
        const float gap = 6f;
        const float tileH = 64f;
        int count = pTiles.Count;
        float innerW = pW - 8f;
        float tileW = Mathf.Floor((innerW - gap * (count - 1)) / count);
        float startX = 4f + Mathf.Max(0f, (innerW - (tileW * count + gap * (count - 1))) * 0.5f);

        for (int i = 0; i < count; i++)
        {
            MeritStatTile tile = pTiles[i];
            RectTransform box = MakeRecessWell(row, "cn_lingyan_tile_" + i, startX + i * (tileW + gap), 2f, tileW, tileH, true);
            Color accent = tile.emphasis == MeritEmphasis.Gold ? UiPalette.SlabGold
                : tile.emphasis == MeritEmphasis.Muted ? UiPalette.BronzeDim
                : pTrackAccent;
            UiKit.Hairline(box, 1f, 1f, tileW - 2f, accent);

            MakeText(box, tile.label, 10, TextAnchor.MiddleCenter, UiPalette.SlabInkMuted,
                4f, 5f, tileW - 8f, 15f, UiFontRole.Body);
            MakeText(box, UiTextFit.Truncate(tile.value, tileW - 8f, 15), 15, TextAnchor.MiddleCenter,
                EmphasisColor(tile.emphasis), 4f, 21f, tileW - 8f, 22f, UiFontRole.Title);
            MakeText(box, UiTextFit.Truncate(tile.sub, tileW - 8f, 10), 10, TextAnchor.MiddleCenter,
                UiPalette.SlabInkFaint, 4f, 44f, tileW - 8f, 15f, UiFontRole.Body);
        }
        SizeRow(row, pW, tileH + 4f);
    }

    private static void BuildDeedRowCard(Transform pContent, float pW, MeritDeedRow pItem, bool pAlt, Color pStripe)
    {
        ChronicleDeedCard.Add(pContent, pW, pItem, pAlt, pStripe);
    }

    private static void BuildModalScoreDetails(Transform pContent, float pW, MeritNarrativeProfile pProfile)
    {
        if (pProfile.civilScoreRows.Count > 0)
        {
            ModalSubheading(pContent, pW, L("cn_lingyan_score_civil_sub", "文治各项折分（满 60 分入阁）"));
            foreach (MeritScoreRow r in pProfile.civilScoreRows)
                ModalKv(pContent, pW, r.label, r.detail, r.value, EmphasisColor(r.emphasis));
        }
        if (pProfile.militaryScoreRows.Count > 0)
        {
            ModalSubheading(pContent, pW, L("cn_lingyan_score_martial_sub", "武功各项折分（满 60 分入阁）"));
            foreach (MeritScoreRow r in pProfile.militaryScoreRows)
                ModalKv(pContent, pW, r.label, r.detail, r.value, EmphasisColor(r.emphasis));
        }
    }

    private void BuildModalDecreePanel(Transform pContent, float pW, MeritCandidate pCand, int pRank)
    {
        ModalSection(pContent, pW, L("cn_lingyan_decree_title", "凌烟阁独立敕定（与太庙隔离）"));
        if (pCand.isDynastyMonarch)
        {
            ModalParagraph(pContent, pW, L("cn_lingyan_monarch_excluded", "本朝君主不可入凌烟阁，请前往太庙正殿敕定。"), UiPalette.SlabInkFaint);
            return;
        }

        ModalButtonRow(pContent, pW,
            new ModalBtnSpec
            {
                label = L("cn_lingyan_pick_civil", "主轨：文治"),
                tone = _decreeWingDraft == 1 ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone,
                action = delegate { _decreeWingDraft = 1; OpenPersonModal(pCand, pRank, true); }
            },
            new ModalBtnSpec
            {
                label = L("cn_lingyan_pick_martial", "主轨：武功"),
                tone = _decreeWingDraft == 2 ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone,
                action = delegate { _decreeWingDraft = 2; OpenPersonModal(pCand, pRank, true); }
            });

        ModalParagraph(pContent, pW, L("cn_lingyan_rank_hint", "指定席次（1–24，留空则按分自动顺排）："), UiPalette.SlabInkMuted);
        ModalRankInput(pContent, pW, _decreeRankDraft, delegate(string v) { _decreeRankDraft = v ?? string.Empty; });

        ModalButtonRow(pContent, pW,
            new ModalBtnSpec
            {
                label = CareerHistoryText29.L("seat_action", "赐入阁 / 敕排"),
                tone = UiToolbar.ButtonTone.Gold,
                disabled = !pCand.deceased && !pCand.decreed && MeritHallCore.LingyanEligibilityError(pCand.lingyanEligibility).Length > 0,
                action = delegate { ApplyLingyanDecree(pCand.actorId, 1); }
            },
            new ModalBtnSpec
            {
                label = L("cn_lingyan_btn_exclude", "黜出阁"),
                tone = UiToolbar.ButtonTone.SealActive,
                action = delegate { ApplyLingyanDecree(pCand.actorId, 2); }
            },
            new ModalBtnSpec
            {
                label = L("cn_temple_btn_restore", "恢复自动"),
                tone = UiToolbar.ButtonTone.Stone,
                action = delegate { ApplyLingyanDecree(pCand.actorId, 0); }
            });
    }

    private void ApplyLingyanDecree(long pActorId, int pAction)
    {
        if (!CanWrite()) { WorldTip.showNowTop(L("cn_temple_read_only", "账本只读或世界未就绪，请重新打开。"), false); return; }
        int rank = 0;
        if (pAction == 1 && !string.IsNullOrEmpty(_decreeRankDraft.Trim()))
        {
            if (!int.TryParse(_decreeRankDraft.Trim(), out rank) || rank < 1 || rank > MeritHallRules.GalleryCap)
            {
                WorldTip.showNowTop(L("cn_lingyan_invalid_rank", "席次须留空或填 1 至 24 整数。"), false);
                return;
            }
        }
        string error;
        bool ok = pAction == 0
            ? LineageLedger.ClearLingyanDecree(_kingdomId, _polityIndex, pActorId, out error)
            : LineageLedger.TrySetLingyanDecree(_kingdomId, _polityIndex, pActorId, pAction, _decreeWingDraft, rank, string.Empty, out error);
        if (!ok)
        {
            WorldTip.showNowTop(LingyanError(error), false);
            return;
        }
        CloseDetails();
        Render(false);
        WorldTip.showNowTop(L("cn_temple_saved", "敕定已应用，请保存游戏；重载后随该存档保留。"), false);
    }

    private static string LingyanError(string pKey)
    {
        switch (pKey)
        {
            case "lingyan_foreign_subject": return L("cn_lingyan_foreign_subject", "当前已属他国，不能参与本朝自动选拔或新获敕入；原有功绩保留。");
            case "lingyan_stateless_subject": return L("cn_lingyan_stateless_subject", "当前无文明国家归属，不能参与本朝自动选拔或新获敕入；原有功绩保留。");
            case "lingyan_affiliation_unknown": return L("cn_lingyan_affiliation_unknown", "当前国属证据不足，暂不参与自动选拔或新获敕入；不代表功绩失载。");
            case "lingyan_foreign_at_death": return L("cn_lingyan_foreign_at_death", "死亡时已属他国");
            case "lingyan_stateless_at_death": return L("cn_lingyan_stateless_at_death", "死亡时已无国属");
            case "lingyan_monarch_excluded": return L("cn_lingyan_monarch_excluded", "本朝君主不可入凌烟阁，请前往太庙正殿敕定。");
            case "lingyan_invalid_rank": return L("cn_lingyan_invalid_rank", "席次须留空或填 1 至 24 整数。");
            case "lingyan_rank_occupied": return L("cn_lingyan_rank_occupied", "该席已有敕定，请先调整原敕定。");
            case "lingyan_cap_exceeded": return L("cn_lingyan_cap_exceeded", "凌烟阁已满二十四席，请先黜出再赐入阁。");
            case "merit_wing_required": return L("cn_lingyan_wing_required", "请先选择文治或武功主轨。");
            case "temple_read_only": return L("cn_temple_read_only", "账本只读或世界未就绪，请重新打开。");
            default: return L("cn_temple_save_failed", "敕定未能应用，请刷新后重试。");
        }
    }

    private static Color EmphasisColor(MeritEmphasis pEmph)
    {
        switch (pEmph)
        {
            case MeritEmphasis.Gold: return UiPalette.SlabGold;
            case MeritEmphasis.Civil: return UiPalette.CivilInk;
            case MeritEmphasis.Martial:
            case MeritEmphasis.Warn: return UiPalette.MartialInk;
            case MeritEmphasis.Muted: return UiPalette.SlabInkFaint;
            default: return UiPalette.SlabInk;
        }
    }

    private static string CoverageText(MeritCoverage pCov, bool pMilPassed)
    {
        if (pCov == MeritCoverage.Complete) return L("cn_merit_cov_complete", "完整可评");
        if (pCov == MeritCoverage.Partial)
            return pMilPassed ? L("cn_lingyan_tag_passed", "已证功已达线 · 历史未全") : L("cn_merit_cov_partial", "有据部分 · 待证");
        return L("cn_merit_cov_none", "本轨无据");
    }

    private struct ModalBtnSpec
    {
        internal string label;
        internal UiToolbar.ButtonTone tone;
        internal bool disabled;
        internal UnityAction action;
    }

    private static void ModalSection(Transform pContent, float pW, string pTitle)
    {
        RectTransform row = Row(pContent, pW);
        MakeText(row, pTitle, 13, TextAnchor.MiddleLeft, UiPalette.SlabGold, 4f, 4f, pW - 8f, 20f, UiFontRole.Title);
        UiKit.Hairline(row, 4f, 26f, pW - 8f, UiPalette.EdgeDark);
        UiKit.Hairline(row, 4f, 27f, pW - 8f, UiPalette.LipRecessBottom);
        SizeRow(row, pW, 30f);
    }

    private static void ModalSubheading(Transform pContent, float pW, string pTitle)
    {
        RectTransform row = Row(pContent, pW);
        MakeText(row, pTitle, 11, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted, 4f, 2f, pW - 8f, 17f, UiFontRole.Title);
        SizeRow(row, pW, 20f);
    }

    private static void ModalKv(Transform pContent, float pW, string pKey, string pHint, string pVal, Color pValColor)
    {
        RectTransform row = Row(pContent, pW);
        float valW = 74f;
        float leftW = Mathf.Max(80f, pW - 12f - valW);
        MakeText(row, UiTextFit.Truncate(pKey + "  " + pHint, leftW, 12), 12, TextAnchor.MiddleLeft, UiPalette.SlabInk, 4f, 2f, leftW, 19f, UiFontRole.Body);
        MakeText(row, pVal, 12, TextAnchor.MiddleRight, pValColor, pW - 4f - valW, 2f, valW, 19f, UiFontRole.Title);
        UiKit.Hairline(row, 4f, 23f, pW - 8f, new Color(1f, 1f, 1f, 0.05f));
        SizeRow(row, pW, 25f);
    }

    private static void ModalParagraph(Transform pContent, float pW, string pText, Color pColor)
    {
        RectTransform row = Row(pContent, pW);
        Text t = MakeText(row, pText, 12, TextAnchor.UpperLeft, pColor, 4f, 2f, pW - 8f, 18f, UiFontRole.Body);
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        float h = Mathf.Max(18f, ReaderParagraph.Place(t, 4f, 2f, pW - 8f)) + 4f;
        SizeRow(row, pW, h);
    }

    private static void ModalButtonRow(Transform pContent, float pW, params ModalBtnSpec[] pButtons)
    {
        if (pButtons == null || pButtons.Length == 0) return;
        const float gap = 8f;
        const float btnH = 29f;
        RectTransform row = Row(pContent, pW);
        float innerW = pW - 8f;
        float eachW = Mathf.Floor((innerW - gap * (pButtons.Length - 1)) / pButtons.Length);
        for (int i = 0; i < pButtons.Length; i++)
        {
            ModalBtnSpec spec = pButtons[i];
            UiToolbar.StoneButton b = UiToolbar.CompactButton(row, "cn_lingyan_mbtn_" + i, spec.label,
                4f + i * (eachW + gap), 2f, spec.action, spec.tone, eachW, btnH, 12);
            if (spec.disabled) b.SetInteractable(false);
        }
        SizeRow(row, pW, btnH + 4f);
    }

    private static void ModalRankInput(Transform pContent, float pW, string pValue, UnityAction<string> pChanged)
    {
        const int fontSz = 15;
        float textH = Mathf.Ceil(fontSz * 1.45f);
        float height = textH + 10f;
        RectTransform row = Row(pContent, pW);
        SizeRow(row, pW, height);

        var box = new GameObject("cn_lingyan_rank_input", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        box.transform.SetParent(row, false);
        UiKit.TopLeft(box.transform as RectTransform, 4f, 0f, Mathf.Min(160f, pW - 8f), height);
        Image bg = box.GetComponent<Image>();
        bg.sprite = UiChrome.RecessWell(true);
        bg.type = Image.Type.Sliced;
        bg.color = Color.white;

        InputField input = box.AddComponent<InputField>();
        input.targetGraphic = bg;
        input.colors = UiPalette.StoneTint();
        input.lineType = InputField.LineType.SingleLine;
        input.contentType = InputField.ContentType.IntegerNumber;
        Text txt = MakeText(box.transform, string.Empty, fontSz, TextAnchor.MiddleLeft,
            UiPalette.SlabGold, 8f, (height - textH) * 0.5f, 140f, textH, UiFontRole.Title);
        Text ph = MakeText(box.transform, L("cn_lingyan_rank_placeholder", "留空自动 / 1-24"),
            11, TextAnchor.MiddleLeft, UiPalette.SlabInkFaint, 8f, (height - 18f) * 0.5f, 140f, 18f, UiFontRole.Body);
        input.textComponent = txt;
        input.placeholder = ph;
        input.text = pValue ?? string.Empty;
        input.onValueChanged.AddListener(pChanged);
    }
}
