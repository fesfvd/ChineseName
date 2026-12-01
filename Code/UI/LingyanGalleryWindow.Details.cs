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
    private const float ModalWidth = 480f;
    private const float ModalHeight = 600f;
    private const float DetailGap = 8f;

    private bool _subDetailsOpen;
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
            _subDetailsOpen = false;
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

        // 1. 顶头 78×78 肖像区 + 导航按钮
        BuildModalHero(content, w, pCand, liveActor);

        // 2. 双轨摘要凹格（文治 C / 武功 M + 覆盖状态）
        foreach (string origin in pCand.origins)
            ModalParagraph(content, w, origin, UiPalette.SlabInkFaint);
        BuildModalDualBoxes(content, w, pCand);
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
        if (_report.context == LingyanContext.Historical || pCand.deceased)
            ModalParagraph(content, w, L("cn_lingyan_historical_scope", "历史兼容评定，不是当年冻结名单；未记录死亡时国属。"), UiPalette.SlabInkFaint);

        // 3. 精炼四项拆解表（只展有据轨，缺证直写「历史失载」）
        if (pCand.civilCoverage != MeritCoverage.None)
            BuildModalCivilBreakdown(content, w, pCand);
        if (pCand.militaryCoverage != MeritCoverage.None)
            BuildModalMilitaryBreakdown(content, w, pCand);

        if (pCand.legacySnapshot)
        {
            ModalSection(content, w, L("cn_lingyan_tag_legacy", "旧规快照 · 待重评"));
            ModalParagraph(content, w, !string.IsNullOrEmpty(pCand.legacySummary)
                ? pCand.legacySummary
                : L("cn_lingyan_legacy_desc", "升级前旧规自动结果，不参与现行 60 分排名"), UiPalette.SlabInkMuted);
        }

        // 4. 可折叠逐城/攻城明细（默认收起，不压垮视觉）
        if (pCand.cityBreakdowns.Count > 0 || pCand.siegeDetails.Count > 0)
        {
            string foldLabel = _subDetailsOpen
                ? L("cn_lingyan_fold_close", "▾ 收起逐城人口 / 攻城份额明细")
                : L("cn_lingyan_fold_open", "▸ 查看逐城人口 / 攻城份额明细");
            ModalButtonRow(content, w, new ModalBtnSpec
            {
                label = foldLabel,
                tone = UiToolbar.ButtonTone.Stone,
                action = delegate { _subDetailsOpen = !_subDetailsOpen; OpenPersonModal(pCand, pRank, true); }
            });
            if (_subDetailsOpen)
            {
                if (pCand.cityBreakdowns.Count > 0)
                    ModalParagraph(content, w, string.Format(L("cn_merit_g_city_hint", "逐城木石列封顶前贡献；个人 G 累计封顶 {0} 分。"),
                        FormatScore(MeritHallRules.CivilMaterialCap)), UiPalette.SlabInkFaint);
                foreach (MeritCityBreakdown b in pCand.cityBreakdowns)
                {
                    string cn = string.IsNullOrEmpty(b.cityName) ? "城 #" + b.cityId : b.cityName;
                    string neg = b.hasNegativePop ? " · " + L("cn_lingyan_has_neg_pop", "含战时人口折减") : string.Empty;
                    ModalParagraph(content, w, string.Format(L("cn_lingyan_city_detail", "· {0}：人口 {1}，木石 +{2}（{3} 段）{4}"),
                        cn, SignedScore(b.popScore), FormatScore(b.materialScore), b.segments, neg), UiPalette.SlabInkMuted);
                }
                foreach (MeritSiegeDetail s in pCand.siegeDetails)
                {
                    string cn = string.IsNullOrEmpty(s.cityName) ? "城 #" + s.cityId : s.cityName;
                    ModalParagraph(content, w, string.Format(L("cn_lingyan_siege_detail", "· {0} 年攻克 {1}：份额 {2}（+{3} 分）"),
                        s.year > 0 ? s.year.ToString() : "?", cn, s.share.ToString("0.00", CultureInfo.InvariantCulture),
                        FormatScore(s.share * MeritHallRules.MilitarySiegePoints)), UiPalette.SlabInkMuted);
                }
            }
        }

        // 5. 凌烟阁独立敕定区（仅开启敕定模式且非只读时显现）
        if (_editing && CanWrite())
            BuildModalDecreePanel(content, w, pCand, pRank);

        UiKit.ApplyFont(_detailWindow.Frame);
        PlainText(_detailWindow.Frame);
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
        scroll.ResetToTop();
    }

    private void BuildModalHero(Transform pContent, float pW, MeritCandidate pCand, Actor pLive)
    {
        RectTransform row = Row(pContent, pW);
        const float nicheSize = 78f;
        BuildAvatarNiche(row, pCand, pLive, 4f, 4f, nicheSize, true, false);

        float rx = 4f + nicheSize + 12f;
        float rw = Mathf.Max(120f, pW - rx - 4f);
        MakeText(row, UiTextFit.Truncate(DisplayName(pCand.actorName, pCand.actorId), rw, 17),
            17, TextAnchor.MiddleLeft, UiPalette.SlabGold, rx, 4f, rw, 24f, UiFontRole.Title);
        MakeText(row, UiTextFit.Truncate(RoleOrDeathText(pCand, pLive), rw, 12),
            12, TextAnchor.MiddleLeft, pLive != null ? AliveGreen : UiPalette.SlabInkMuted,
            rx, 30f, rw, 18f, UiFontRole.Body);

        string eligibilityError = MeritHallCore.LingyanEligibilityError(pCand.lingyanEligibility);
        string status = pCand.decreed ? L("cn_lingyan_status_decreed", "敕定入阁")
            : eligibilityError.Length > 0 ? L("cn_lingyan_status_ineligible", "当前不参与自动选拔")
            : pCand.galleryRank > 0 ? L("cn_lingyan_status_auto", "满 60 线自动入阁")
            : pCand.militaryPartialPassed ? L("cn_lingyan_tag_passed", "已证功已达线 · 历史未全")
            : !pCand.deceased && _report.context == LingyanContext.Current
                && (pCand.civilCoverage == MeritCoverage.Complete || pCand.militaryCoverage == MeritCoverage.Complete)
                ? L("cn_lingyan_status_rising", "当朝俊彦 · 未满 60 线")
            : L("cn_lingyan_status_pending", "未达线或历史未全");
        MakeText(row, status, 11, TextAnchor.MiddleLeft, UiPalette.SlabInkFaint, rx, 50f, rw, 17f, UiFontRole.Body);
        SizeRow(row, pW, nicheSize + 10f);

        bool openActorPanel = _viewMode == RisingView;
        string navigationLabel = pLive == null ? L("cn_lingyan_btn_locate_off", "已故无活像")
            : openActorPanel ? L("cn_lingyan_btn_open_actor", "打开人物面板")
            : L("cn_lingyan_btn_locate", "⌖ 地图定位");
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
    }

    private static void BuildModalDualBoxes(Transform pContent, float pW, MeritCandidate pCand)
    {
        RectTransform row = Row(pContent, pW);
        const float gap = 8f;
        float boxW = Mathf.Floor((pW - 8f - gap) * 0.5f);
        const float boxH = 54f;

        BuildScoreBox(row, 4f, 2f, boxW, boxH,
            L("cn_lingyan_civil_track", "文治 C"),
            pCand.civilCoverage == MeritCoverage.None ? L("cn_merit_lost", "历史失载") : FormatScore(pCand.civilScore),
            CoverageText(pCand.civilCoverage, false), UiPalette.CivilInk);

        BuildScoreBox(row, 4f + boxW + gap, 2f, boxW, boxH,
            L("cn_lingyan_martial_track", "武功 M"),
            pCand.militaryCoverage == MeritCoverage.None ? L("cn_merit_lost", "历史失载") : FormatScore(pCand.militaryScore),
            CoverageText(pCand.militaryCoverage, pCand.militaryPartialPassed), UiPalette.MartialInk);

        SizeRow(row, pW, boxH + 6f);
    }

    private static void BuildScoreBox(Transform pParent, float pX, float pY, float pW, float pH,
        string pLabel, string pScore, string pCov, Color pAccent)
    {
        RectTransform box = MakeRecessWell(pParent, "cn_lingyan_score_box", pX, pY, pW, pH, true);
        UiKit.Hairline(box, 1f, 1f, pW - 2f, pAccent);
        MakeText(box, pLabel, 11, TextAnchor.MiddleLeft, pAccent, 8f, 5f, pW * 0.5f, 16f, UiFontRole.Title);
        MakeText(box, pScore, 16, TextAnchor.MiddleRight, UiPalette.SlabGold, pW * 0.45f, 4f, pW * 0.55f - 8f, 23f, UiFontRole.Title);
        MakeText(box, pCov, 10, TextAnchor.MiddleLeft, UiPalette.SlabInkFaint, 8f, 30f, pW - 16f, 16f, UiFontRole.Body);
    }

    private static void BuildModalCivilBreakdown(Transform pContent, float pW, MeritCandidate pCand)
    {
        ModalSection(pContent, pW, L("cn_lingyan_civil_breakdown", "文治拆解（C = B + N + G + R）"));
        bool partial = pCand.civilCoverage == MeritCoverage.Partial;
        ModalKv(pContent, pW, L("cn_merit_b", "实职履历 B"),
            string.Format(L("cn_merit_b_hint", "{0} 年（每年 1 分，封顶 30）"), pCand.civilYears),
            "+" + FormatScore(pCand.civilBaseB), UiPalette.SlabGold);
        ModalKv(pContent, pW, L("cn_merit_n", "人口治理 N"),
            partial ? L("cn_merit_partial_hint", "有据片段") : L("cn_merit_n_hint", "平方根势 · 战时减半"),
            partial && pCand.cityBreakdowns.Count == 0 ? L("cn_merit_lost", "历史失载") : SignedScore(pCand.civilPopN),
            pCand.civilPopN < 0.0 ? UiPalette.MartialInk : UiPalette.SlabGold);
        ModalKv(pContent, pW, L("cn_merit_g", "木石保障 G"),
            L("cn_merit_g_hint", "三年高水位（封顶 10 · 食物首轮未启）"),
            partial && pCand.cityBreakdowns.Count == 0 ? L("cn_merit_lost", "历史失载") : "+" + FormatScore(pCand.civilMaterialG),
            UiPalette.SlabGold);
        ModalKv(pContent, pW, L("cn_merit_r", "幼主辅政 R"),
            string.Format(L("cn_merit_r_hint", "{0} 任（封顶 10）"), pCand.regentCount),
            "+" + FormatScore(pCand.civilRegencyR), UiPalette.SlabGold);
    }

    private static void BuildModalMilitaryBreakdown(Transform pContent, float pW, MeritCandidate pCand)
    {
        ModalParagraph(pContent, pW, L("cn_lingyan_martial_breakdown", "武功拆解（M = 20A + 0.75K + 15J + 30斩王 + 5战殁）"), UiPalette.SlabGold);
        bool partial = pCand.militaryCoverage == MeritCoverage.Partial;
        ModalKv(pContent, pW, L("cn_merit_a", "小队攻城 A"),
            string.Format(L("cn_merit_a_hint", "{0} 标准功（份额守恒）"), pCand.militarySiegeA.ToString("0.00", CultureInfo.InvariantCulture)),
            partial && pCand.siegeDetails.Count == 0 ? L("cn_merit_lost", "历史失载") : "+" + FormatScore(pCand.militarySiegeA * MeritHallRules.MilitarySiegePoints),
            UiPalette.SlabGold);
        ModalKv(pContent, pW, L("cn_merit_k", "严格敌军 K"),
            string.Format(L("cn_merit_k_hint", "敌方战士 {0} 人"), pCand.strictKillsK),
            partial && pCand.strictKillsK == 0 ? L("cn_merit_lost", "历史失载") : "+" + FormatScore(pCand.strictKillsK * MeritHallRules.MilitaryWarriorKillPoints),
            UiPalette.SlabGold);
        ModalKv(pContent, pW, L("cn_merit_j", "斩敌都尉 J"),
            string.Format(L("cn_merit_j_hint", "斩敌战士 K 中，含都尉 {0} 人"), pCand.strictCaptainsJ),
            partial && pCand.strictCaptainsJ == 0 ? L("cn_merit_lost", "历史失载") : "+" + FormatScore(pCand.strictCaptainsJ * MeritHallRules.MilitaryCaptainBonusPoints),
            UiPalette.SlabGold);
        ModalKv(pContent, pW, L("cn_merit_king", "斩敌王 King"),
            string.Format(L("cn_merit_king_hint", "任内国战有据斩敌王 {0} 人"), pCand.kingsSlain),
            partial && pCand.kingsSlain == 0 ? L("cn_merit_lost", "历史失载")
                : "+" + FormatScore(pCand.kingsSlain * MeritHallRules.MilitaryKingPoints), UiPalette.SlabGold);
        if (pCand.fallenInBattle)
        {
            ModalKv(pContent, pW, L("cn_merit_fallen", "战殁沙场"),
                L("cn_merit_fallen_hint", "最多计一次"), "+5.0", UiPalette.SlabGold);
        }
        if (pCand.kingsSlain > 0 || pCand.leadersSlain > 0)
        {
            ModalParagraph(pContent, pW, string.Format(L("cn_merit_footnote_slain", "史载：斩敌王 {0}（已列计分）· 斩敌城主 {1}（只作注记）"),
                pCand.kingsSlain, pCand.leadersSlain), UiPalette.SlabInkFaint);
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

        // 选择主轨（文治 / 武功）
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

        // 可选指定席次 1–24（留空自动顺排）
        ModalParagraph(pContent, pW, L("cn_lingyan_rank_hint", "指定席次（1–24，留空则按分自动顺排）："), UiPalette.SlabInkMuted);
        ModalRankInput(pContent, pW, _decreeRankDraft, delegate(string v) { _decreeRankDraft = v ?? string.Empty; });

        ModalButtonRow(pContent, pW,
            new ModalBtnSpec
            {
                label = L("cn_lingyan_btn_grant", "赐入阁 / 定序"),
                tone = UiToolbar.ButtonTone.Gold,
                disabled = !pCand.decreed && MeritHallCore.LingyanEligibilityError(pCand.lingyanEligibility).Length > 0,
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
            case "lingyan_monarch_excluded": return L("cn_lingyan_monarch_excluded", "本朝君主不可入凌烟阁，请前往太庙正殿敕定。");
            case "lingyan_invalid_rank": return L("cn_lingyan_invalid_rank", "席次须留空或填 1 至 24 整数。");
            case "lingyan_rank_occupied": return L("cn_lingyan_rank_occupied", "该席已有敕定，请先调整原敕定。");
            case "lingyan_cap_exceeded": return L("cn_lingyan_cap_exceeded", "凌烟阁已满二十四席，请先黜出再赐入阁。");
            case "merit_wing_required": return L("cn_lingyan_wing_required", "请先选择文治或武功主轨。");
            case "temple_read_only": return L("cn_temple_read_only", "账本只读或世界未就绪，请重新打开。");
            default: return L("cn_temple_save_failed", "敕定未能应用，请刷新后重试。");
        }
    }

    private static string CoverageText(MeritCoverage pCov, bool pMilPassed)
    {
        if (pCov == MeritCoverage.Complete) return L("cn_merit_cov_complete", "完整可评");
        if (pCov == MeritCoverage.Partial)
            return pMilPassed ? L("cn_lingyan_tag_passed", "已证功已达线 · 历史未全") : L("cn_merit_cov_partial", "有据部分 · 待证");
        return L("cn_merit_cov_none", "本轨无据");
    }

    private static string SignedScore(double pVal)
    {
        return (pVal >= 0.0 ? "+" : string.Empty) + pVal.ToString("0.0", CultureInfo.InvariantCulture);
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

    private static void ModalKv(Transform pContent, float pW, string pKey, string pHint, string pVal, Color pValColor)
    {
        RectTransform row = Row(pContent, pW);
        float valW = 74f;
        float leftW = Mathf.Max(80f, pW - 12f - valW);
        MakeText(row, pKey + "  " + pHint, 12, TextAnchor.MiddleLeft, UiPalette.SlabInk, 4f, 2f, leftW, 19f, UiFontRole.Body);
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
