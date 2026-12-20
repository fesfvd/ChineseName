using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed partial class HeavenlyPenModal
{
    internal static string PeerageActionLabel => CareerHistoryText29.L("pen_peerage", "天命之笔 · 爵位");

    internal static bool TryGetPeerageCourt(Kingdom kingdom, out long kingdomId, out int dynastyIndex)
    {
        kingdomId = kingdom?.data?.id ?? -1;
        dynastyIndex = -1;
        if (!Available || !CareerHistoryText29.ShowPeerages || !LineageRules.PEERAGE_DECREE_ENABLED ||
            kingdomId < 0 || !kingdom.isAlive() || kingdom.isRekt() || kingdom.king?.isAlive() != true ||
            !LineageLedger.TryGetCountry(kingdomId, out CountryRecord country) || country.HasEnded()) return false;
        DynastyRecord dynasty = country.Current();
        if (dynasty == null || dynasty.endedYear >= 0) return false;
        dynastyIndex = dynasty.index;
        return true;
    }

    internal static bool PeerageCourtMatches(long kingdomId, int dynastyIndex) =>
        TryGetPeerageCourt(World.world?.kingdoms?.get(kingdomId), out _, out int current) && current == dynastyIndex;

    internal static void OpenPeerage(Transform anchor, long kingdomId, int dynastyIndex, long actorId, string name,
        bool deceased, Func<bool> sourceOpen, Action applied = null)
    {
        if (!Available)
        {
            PeerageTip("heavenly_pen_unavailable");
            return;
        }
        if (!sourceOpen() || !PeerageCourtMatches(kingdomId, dynastyIndex))
        {
            PeerageTip("heavenly_pen_target_changed");
            return;
        }

        Kingdom kingdom = World.world.kingdoms.get(kingdomId);
        Actor ruler = kingdom.king;
        Actor actor = World.world.units.get(actorId);
        object graph = LineageLedger.Graph;
        if (deceased == (actor?.isAlive() == true) || !deceased && actor.kingdom != kingdom)
        {
            PeerageTip("heavenly_pen_target_changed");
            return;
        }

        HeavenlyPenModal modal = Open(anchor, PeerageActionLabel, 500f, 478f);
        if (modal == null) return;
        modal._kind = Kind.Peerage;
        PeerageEvent29 current = LineageLedger.CurrentPeerage29(actorId);
        long storedEventId = LatestPeerageEvent(actorId);
        string target = LineageLedger.PersonDisplayName(actorId, name) + " · " + kingdom.name;
        IReadOnlyList<PeerageEvent29> restorable = !deceased && current == null
            ? LineageLedger.ReadRestorablePeerages29(kingdomId, dynastyIndex, actorId) : Array.Empty<PeerageEvent29>();
        bool imperial = PersonIdentityService.IsImperial(kingdom);
        int maxGrade = imperial ? PeerageRules29.Duke : PeerageRules29.Marquis;
        string mode = deceased ? PeerageKinds29.Posthumous : current == null ? PeerageKinds29.Grant : PeerageKinds29.Promote;
        string reason = string.Empty;
        int grade = current == null ? PeerageRules29.Baron : current.grade + 1;
        if (!deceased && imperial && actor.data.sex == ActorSex.Male && actor.isAdult() &&
            KinUtils.GetFatherId(actor) == ruler.getID()) maxGrade = PeerageRules29.ImperialPrince;
        if (current != null) maxGrade = current.grade >= PeerageRules29.Prince && imperial
            ? PeerageRules29.ImperialPrince : maxGrade < PeerageRules29.Duke ? maxGrade : PeerageRules29.Duke;
        RenderDraft();

        string StaleError()
        {
            if (!Available || !LineageRules.PEERAGE_DECREE_ENABLED) return "heavenly_pen_unavailable";
            if (!sourceOpen() || !ReferenceEquals(graph, LineageLedger.Graph) ||
                !ReferenceEquals(kingdom, World.world?.kingdoms?.get(kingdomId)) || kingdom.king != ruler ||
                !PeerageCourtMatches(kingdomId, dynastyIndex) || !ReferenceEquals(actor, World.world?.units?.get(actorId)) ||
                deceased == (actor?.isAlive() == true) || !deceased && actor.kingdom != kingdom ||
                LatestPeerageEvent(actorId) != storedEventId)
                return "heavenly_pen_target_changed";
            return string.Empty;
        }

        void RenderDraft(PeerageEvent29 restore = null, string order = null)
        {
            UiKit.Clear(modal._window.Content);
            modal.PeerageTarget(target);
            PeerageEvent29 prior = restore ?? current;
            string kind = order ?? (restore == null ? mode : PeerageKinds29.Restore);
            string caption = prior == null ? string.Empty : CareerHistoryText29.PeerageWithStatus(prior);
            modal.PeerageLabel(caption.Length == 0 ? PeerageKindLabel(kind) : PeerageKindLabel(kind) + " · " + caption, 49f, 15, 34f);
            if (restorable.Count > 0)
                modal.Button(restore == null ? PeerageKindLabel(PeerageKinds29.Restore) : PeerageKindLabel(mode),
                    12f, 86f, () => { if (restore == null) RenderRestoreList(); else RenderDraft(); }, UiToolbar.ButtonTone.Stone);

            if (current != null)
            {
                float x = 12f;
                if (order != null)
                    AddOrder(PeerageKindLabel(mode), null);
                if (current.grade == PeerageRules29.Duke)
                {
                    string distinction = current.perpetual ? PeerageKinds29.RevokePerpetual : PeerageKinds29.Perpetual;
                    AddOrder(PeerageKindLabel(distinction), distinction);
                }
                AddOrder(PeerageKindLabel(PeerageKinds29.Strip), PeerageKinds29.Strip);

                void AddOrder(string label, string next)
                {
                    var button = modal.Button(label, x, 86f, () => RenderDraft(order: next),
                        order == next ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone);
                    x += button.width + 6f;
                }
            }

            bool chooseGrade = restore == null && order == null;
            if (chooseGrade)
            {
                int first = current == null ? 1 : current.grade + 1;
                int count = maxGrade - first + 1;
                var choices = new List<UiToolbar.StoneButton>();
                float buttonW = (modal.Width - 12f) / 4f;
                for (int i = 0; i < count; i++)
                {
                    int choice = first + i;
                    int index = i;
                    choices.Add(UiToolbar.CompactButton(modal._window.Content, "cn_pen_peerage_grade",
                        CareerHistoryText29.PeerageGrade(choice), 12f + (i % 4) * (buttonW + 4f), 120f + (i / 4) * 34f,
                        () =>
                        {
                            choices[grade - first].SetTone(UiToolbar.ButtonTone.Stone);
                            grade = choice;
                            choices[index].SetTone(UiToolbar.ButtonTone.Gold);
                        }, choice == grade ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone, buttonW, 30f, 13));
                }
                if (count <= 0) modal.PeerageLabel(CareerHistoryText29.L("pen_peerage_no_grade", "当前爵位已达可封上限。"), 120f, 13, 30f);
            }
            else if (order != null)
                modal.PeerageLabel(PeerageOrderConsequence(order), 120f, 13, 62f);

            modal.PeerageLabel(CareerHistoryText29.L("pen_peerage_reason_label", "敕令事由"), 197f, 13, 24f);
            InputField note = modal.HonorInput(226f, 120, false, CareerHistoryText29.L("pen_peerage_reason", "填写事由，随敕令入史"));
            note.text = reason;
            note.onValueChanged.AddListener(value => reason = value);
            modal.PeerageFeedback(304f);
            var preview = modal.Button(CareerHistoryText29.L("pen_peerage_preview", "预览"), 12f, 268f, () =>
            {
                var draft = new PeerageRequest29
                {
                    actorId = actorId, kingdomId = kingdomId, dynastyIndex = dynastyIndex, kind = kind,
                    grade = chooseGrade ? grade : prior.grade, reason = note.text.Trim(), lineId = prior?.lineId ?? -1,
                    previousId = prior?.id ?? -1, source = "DirectDecree"
                };
                if (Validate(draft)) RenderPreview(draft, restore);
            }, UiToolbar.ButtonTone.Gold);
            preview.SetInteractable(!chooseGrade || grade <= maxGrade);
            modal.Button(CareerHistoryText29.L("pen_peerage_cancel", "取消"), 20f + preview.width, 268f,
                modal._window.Close, UiToolbar.ButtonTone.Stone);
            UiKit.ApplyFont(modal._window.Frame);
        }

        void RenderRestoreList()
        {
            UiKit.Clear(modal._window.Content);
            modal.PeerageTarget(target);
            modal.PeerageLabel(CareerHistoryText29.L("pen_peerage_pick_line", "选择要复封的旧爵。"), 48f, 14, 30f);
            const float top = 84f;
            float height = modal._window.ContentHeight - top - 48f;
            ClanScrollList list = ClanScrollList.Create(modal._window.Content, modal._window.Content, modal.Width,
                top + 48f, 4f, "cn_pen_restore_peerage_list");
            UiKit.TopLeft(list.transform as RectTransform, 12f, top, modal.Width, height);
            foreach (PeerageEvent29 previous in restorable)
            {
                string text = CareerHistoryText29.PeerageWithStatus(previous) + " · " + previous.actorName;
                var row = UiToolbar.CompactButton(list.content, "cn_pen_restore_peerage_line",
                    UiTextFit.Truncate(text, list.ListWidth - 18f, 13), 0f, 0f, () => RenderDraft(previous),
                    UiToolbar.ButtonTone.Stone, list.ListWidth - 4f, 32f, 13);
                row.rect.gameObject.AddComponent<LayoutElement>().preferredHeight = 32f;
                UiRowTip.Attach(row.rect.gameObject, text, string.Empty);
            }
            modal.Button(CareerHistoryText29.L("pen_peerage_back", "返回"), 12f, top + height + 5f,
                () => RenderDraft(), UiToolbar.ButtonTone.Stone);
            UiKit.ApplyFont(modal._window.Frame);
        }

        void RenderPreview(PeerageRequest29 draft, PeerageEvent29 restore)
        {
            UiKit.Clear(modal._window.Content);
            modal.PeerageTarget(target);
            PeerageEvent29 prior = restore ?? current;
            string stem = prior?.stem;
            string order = prior != null && restore == null && draft.kind != mode ? draft.kind : null;
            string title = order != null || restore?.perpetual == true
                ? CareerHistoryText29.PeerageWithStatus(prior) : CareerHistoryText29.PeerageTitle(stem, draft.grade);
            string outcome = PeerageKindLabel(draft.kind) + " · " + title;
            if (string.IsNullOrEmpty(stem)) outcome += CareerHistoryText29.L("pen_peerage_naming", "（按本朝封号规则定名）");
            modal.PeerageLabel(outcome, 52f, 16, 54f);
            Text note = modal.PeerageLabel(CareerHistoryText29.Format("reason", "事由：{0}。", draft.reason), 112f, 14, 90f);
            note.raycastTarget = true;
            UiRowTip.Attach(note.gameObject, CareerHistoryText29.L("pen_peerage_reason_label", "敕令事由"), draft.reason);
            if (deceased)
                modal.PeerageLabel(CareerHistoryText29.L("pen_peerage_history_only", "追封载入履历。"), 205f, 13, 30f);
            if (order != null)
                modal.PeerageLabel(PeerageOrderConsequence(order), 200f, 13, 56f);
            modal.PeerageFeedback(299f);
            string confirmLabel = order == null ? CareerHistoryText29.L("pen_peerage_confirm", "确认敕封")
                : CareerHistoryText29.L("pen_peerage_confirm_order", "确认敕令");
            var confirm = modal.Button(confirmLabel, 12f, 260f, () =>
            {
                string error = StaleError();
                if (error.Length > 0 || !LineageLedger.TryGrantPeerageDecree29(draft, out error))
                {
                    modal.Error(error);
                    return;
                }
                modal._window.Close();
                RefreshAllViews();
                applied?.Invoke();
                WorldTip.showNowTop(CareerHistoryText29.L("pen_peerage_saved", "爵位敕令已入履历。请保存游戏。"), false);
            }, UiToolbar.ButtonTone.Gold);
            var back = modal.Button(CareerHistoryText29.L("pen_peerage_back", "返回"), 20f + confirm.width, 260f,
                () => RenderDraft(restore, order), UiToolbar.ButtonTone.Stone);
            modal.Button(CareerHistoryText29.L("pen_peerage_cancel", "取消"), 28f + confirm.width + back.width, 260f,
                modal._window.Close, UiToolbar.ButtonTone.Stone);
            UiKit.ApplyFont(modal._window.Frame);
        }

        bool Validate(PeerageRequest29 draft)
        {
            string error = StaleError();
            if (error.Length == 0 && LineageLedger.ValidatePeerageDecree29(draft, out error)) return true;
            modal.Error(error);
            return false;
        }
    }

    private static long LatestPeerageEvent(long actorId)
    {
        var history = LineageLedger.Peerages29(actorId);
        return history.Count == 0 ? -1 : history[history.Count - 1].id;
    }

    private static string PeerageKindLabel(string kind) => kind switch
    {
        PeerageKinds29.Promote => CareerHistoryText29.L("pen_peerage_promote", "晋封"),
        PeerageKinds29.Posthumous => CareerHistoryText29.L("pen_peerage_posthumous", "追封"),
        PeerageKinds29.Restore => CareerHistoryText29.L("pen_peerage_restore", "复封"),
        PeerageKinds29.Perpetual => CareerHistoryText29.L("pen_peerage_perpetual", "赐与国同休"),
        PeerageKinds29.RevokePerpetual => CareerHistoryText29.L("pen_peerage_revoke_perpetual", "收回同休"),
        PeerageKinds29.Strip => CareerHistoryText29.L("pen_peerage_strip", "削爵"),
        _ => CareerHistoryText29.L("pen_peerage_grant", "授爵")
    };

    private static string PeerageOrderConsequence(string kind) => kind switch
    {
        PeerageKinds29.Perpetual => CareerHistoryText29.L("pen_peerage_perpetual_hint", "仅限本法统首批国公，或本人有军功和确凿再造功据的国公。此爵此后原等单传。"),
        PeerageKinds29.RevokePerpetual => CareerHistoryText29.L("pen_peerage_revoke_hint", "保留在身国公爵，下次承袭依例降为侯。"),
        PeerageKinds29.Strip => CareerHistoryText29.L("pen_peerage_strip_hint", "撤去在身爵位并终止这一爵系。已经取得的贵族资格保留。"),
        _ => string.Empty
    };

    private void PeerageTarget(string text)
    {
        Text label = PeerageLabel(text, 4f, 16, 42f);
        label.raycastTarget = true;
        UiRowTip.Attach(label.gameObject, text, string.Empty);
    }

    private Text PeerageLabel(string text, float y, int size, float height)
    {
        Text label = Label(text, y, size, height);
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        return label;
    }

    private void PeerageFeedback(float y)
    {
        _error = PeerageLabel(string.Empty, y, 13, 52f);
        _error.color = UiPalette.SealInk;
    }

    private static void PeerageTip(string key) => WorldTip.showNowTop(UiKit.Localize(key,
        UiKit.Localize("cn_pen_error", "无法应用敕定")), false);
}
