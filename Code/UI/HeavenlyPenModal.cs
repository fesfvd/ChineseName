using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed partial class HeavenlyPenModal : MonoBehaviour
{
    private enum Kind { Era, Posthumous, Realm, Surname, Heir, Peerage }

    private UiWindow _window;
    private Transform _anchor;
    private Kind _kind;
    private long _kingdomId;
    private Kingdom _kingdom;
    private Clan _clan;
    private DynastyRecord _dynasty;
    private KingdomLedger _ledger;
    private ReignRecord _reign;
    private string _sourceStage = string.Empty;
    private InputField _input;
    private Text _error;
    private bool _syncName;
    private float Width => _window.ContentWidth - 24f;

    internal static bool Available => LineageLedger.HeavenlyPenAvailable;
    internal static bool GateChanged(ref bool previous)
    {
        bool current = Available;
        if (previous == current) return false;
        previous = current;
        return true;
    }

    internal static string RealmLabel => UiKit.Localize("cn_pen_realm", "赐国号");
    internal static string ClanLabel => UiKit.Localize("cn_pen_clan", "赐族姓");
    internal static string ReignLabel => UiKit.Localize("cn_pen_titles", "敕定名号");
    internal static string HeirLabel => UiKit.Localize("cn_pen_heir", "敕立储君");

    private static HeavenlyPenModal Open(Transform anchor, string title, float width = 460f, float height = 380f)
    {
        if (!Available || anchor == null) return null;
        UiWindow window = UiWindow.OpenModal(anchor, title, width, height, null);
        if (window == null) return null;
        HeavenlyPenModal modal = window.gameObject.AddComponent<HeavenlyPenModal>();
        modal._window = window;
        modal._anchor = anchor;
        return modal;
    }

    internal static bool CanEditHeir(Kingdom kingdom)
    {
        return Available && PatriarchalSystem.CanDesignateHeir(kingdom);
    }

    internal static Kingdom FindRoyalKingdomForClan(Clan clan)
    {
        if (!Available || clan == null || clan.data == null || clan.isRekt() || World.world?.kingdoms?.list == null)
            return null;
        long clanId = clan.getID();
        Kingdom best = null;
        bool bestKingInClan = false;
        List<Kingdom> kingdoms = World.world.kingdoms.list;
        for (int i = 0; i < kingdoms.Count; i++)
        {
            Kingdom kingdom = kingdoms[i];
            if (kingdom == null || kingdom.data == null || kingdom.data.royal_clan_id != clanId) continue;
            if (!PatriarchalSystem.CanDesignateHeir(kingdom)) continue;
            bool kingInClan = kingdom.king != null && kingdom.king.clan == clan;
            if (best == null || (kingInClan && !bestKingInClan)
                || (kingInClan == bestKingInClan && kingdom.data.id < best.data.id))
            {
                best = kingdom;
                bestKingInClan = kingInClan;
            }
        }
        return best;
    }

    internal static void OpenHeir(Transform anchor, Kingdom kingdom)
    {
        if (!CanEditHeir(kingdom)) return;
        HeavenlyPenModal modal = Open(anchor, HeirLabel, 480f, 440f);
        if (modal == null) return;
        modal._kind = Kind.Heir;
        modal._kingdom = kingdom;
        modal._kingdomId = kingdom.getID();
        modal.RenderHeir(null, false);
    }

    internal static bool CanEditClan(Clan clan)
    {
        return Available && clan != null && clan.data != null && !clan.isRekt()
            && World.world?.clans?.get(clan.getID()) == clan && LineageLedger.FindClan(clan.getID())?.ended != true;
    }

    internal static void OpenClan(Transform anchor, Clan clan)
    {
        if (!CanEditClan(clan)) return;
        HeavenlyPenModal modal = Open(anchor, ClanLabel);
        if (modal == null) return;
        modal._kind = Kind.Surname;
        modal._clan = clan;
        clan.data.get(DataS.clan_surname, out string surname, string.Empty);
        modal.Form(clan.name, surname, UiKit.Localize("cn_pen_clan_hint", "一至二字。本族在册活人换姓，保留原名与字辈。"));
    }

    internal static bool CanEditRealm(long kingdomId, int dynastyIndex)
    {
        if (!Available || !LineageLedger.TryGetCountry(kingdomId, out CountryRecord country)) return false;
        Kingdom kingdom = World.world?.kingdoms?.get(kingdomId);
        DynastyRecord dynasty = country.Current();
        return kingdom != null && kingdom.data != null && !kingdom.isRekt() && kingdom.isAlive()
            && dynasty != null && dynasty.index == dynastyIndex && dynasty.endedYear < 0;
    }

    internal static void OpenRealm(Transform anchor, long kingdomId, int dynastyIndex)
    {
        if (!CanEditRealm(kingdomId, dynastyIndex)) return;
        HeavenlyPenModal modal = Open(anchor, RealmLabel);
        if (modal == null) return;
        modal._kind = Kind.Realm;
        modal._kingdomId = kingdomId;
        modal._kingdom = World.world.kingdoms.get(kingdomId);
        LineageLedger.TryGetCountry(kingdomId, out CountryRecord country);
        modal._dynasty = country.Current();
        modal.Form(modal._kingdom.name, modal._dynasty.realm, UiKit.Localize("cn_pen_realm_hint", "一至二字，仅用于本朝。"));
    }

    internal static void OpenReigns(Transform anchor, long kingdomId, DynastyScope scope)
    {
        if (!Available || !LineageLedger.TryGet(kingdomId, out KingdomLedger ledger)) return;
        HeavenlyPenModal modal = Open(anchor, ReignLabel);
        if (modal == null) return;
        modal._kingdomId = kingdomId;
        modal._ledger = ledger;
        LineageLedger.TryGetCountry(kingdomId, out CountryRecord country);
        int current = country?.Current()?.index ?? -1;
        float width = modal.Width;
        ClanScrollList list = ClanScrollList.Create(modal._window.Content, modal._window.Content, width, 12f, 3f, "cn_pen_reigns");
        UiKit.TopLeft(list.transform as RectTransform, 12f, 6f, width, modal._window.ContentHeight - 12f);
        int shown = 0;
        List<PolityView> predecessors = RestorationContinuity.Predecessors(kingdomId, scope);
        List<PolityView> localStages = LineageLedger.PolitiesOf(kingdomId);
        AddReigns(kingdomId, ledger, scope == DynastyScope.Current ? current : -1, null);
        for (int i = predecessors.Count - 1; i >= 0; i--)
        {
            PolityView stage = predecessors[i];
            if (LineageLedger.TryGet(stage.kingdomId, out KingdomLedger original))
                AddReigns(stage.kingdomId, original, stage.index, RestorationContinuity.Label(stage));
        }
        if (shown == 0) modal.Label(UiKit.Localize("cn_pen_empty", "没有可敕定的任期"), 8f, 16, 30f);
        UiKit.ApplyFont(modal._window.Frame);

        void AddReigns(long sourceId, KingdomLedger source, int dynastyIndex, string sourceStage)
        {
            for (int i = source.records.Count - 1; i >= 0; i--)
            {
                ReignRecord r = source.records[i];
                if (r == null || r.reignId <= 0 || r.dynastyIndex <= 0
                    || (dynastyIndex > 0 && r.dynastyIndex != dynastyIndex)
                    || (scope == DynastyScope.Current && dynastyIndex <= 0)) continue;
                string label = sourceStage ?? string.Empty;
                if (predecessors.Count > 0 && sourceId == kingdomId)
                {
                    PolityView local = localStages.Find(p => p.index == r.dynastyIndex);
                    if (local != null) label = RestorationContinuity.Label(local);
                }
                string caption = string.IsNullOrEmpty(label) ? ReignName(r) : label + "\n" + ReignName(r);
                float height = string.IsNullOrEmpty(label) ? 32f : 50f;
                UiToolbar.StoneButton row = UiToolbar.CompactButton(list.content, "cn_pen_reign_entry",
                    caption, 0f, 0f, delegate
                    {
                        modal._kingdomId = sourceId;
                        modal._ledger = source;
                        modal._sourceStage = label;
                        modal.EditReign(r, Kind.Era);
                    }, UiToolbar.ButtonTone.Stone, list.ListWidth - 4f, height);
                row.rect.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
                shown++;
            }
        }
    }

    private void RenderHeir(string feedback, bool isError)
    {
        if (!CanEditHeir(_kingdom)) { _window.Close(); return; }
        UiKit.Clear(_window.Content);

        string kingName = _kingdom.king?.data?.name ?? string.Empty;
        string headerText = string.Format(UiKit.Localize("cn_pen_heir_target", "{0} · 今君 {1}"),
            _kingdom.name ?? string.Empty, kingName);
        Label(headerText, 4f, 15, 24f);

        List<DesignatedHeirOption> options = PatriarchalSystem.ListEligibleHeirOptions(_kingdom, out long designatedId);
        string statusText;
        Color statusColor = UiPalette.SlabInkMuted;
        int designatedIdx = options.FindIndex(o => o.isDesignated);
        if (designatedIdx >= 0)
        {
            DesignatedHeirOption d = options[designatedIdx];
            statusText = string.Format(UiKit.Localize("cn_pen_heir_current", "当前敕储：{0}（常规第 {1} 顺位 · {2}）"),
                d.name, d.naturalRank, d.tierName);
            statusColor = UiPalette.SlabGold;
        }
        else if (options.Count > 0)
        {
            DesignatedHeirOption first = options[0];
            statusText = string.Format(UiKit.Localize("cn_pen_heir_natural", "当前依宗法：{0}（{1}）"),
                first.name, first.tierName);
        }
        else
        {
            statusText = UiKit.Localize("cn_pen_heir_empty", "当前无可证合法血亲候选");
        }
        Text status = Label(statusText, 30f, 13, 24f);
        status.color = statusColor;

        Text hint = Label(UiKit.Localize("cn_pen_heir_hint", "仅限合法血亲池；换王、改朝、身故或离国自动失效。"), 55f, 12, 22f);
        hint.color = UiPalette.SlabInkFaint;

        float listTop = 82f;
        float footerReserve = 72f;
        float listReserved = listTop + footerReserve;
        float listH = Mathf.Max(80f, _window.ContentHeight - listReserved);
        ClanScrollList list = ClanScrollList.Create(_window.Content, _window.Content, Width, listReserved, 4f, "cn_pen_heir_list");
        UiKit.TopLeft(list.transform as RectTransform, 12f, listTop, Width, listH);

        if (options.Count == 0)
        {
            Text empty = UiKit.TextAt(list.content, UiKit.Localize("cn_pen_heir_empty", "当前无可证合法血亲候选"),
                13, TextAnchor.MiddleCenter, UiPalette.SlabInkMuted, 0f, 8f, list.ListWidth - 4f, 26f);
            empty.supportRichText = false;
            empty.raycastTarget = false;
            empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 32f;
        }
        else
        {
            for (int i = 0; i < options.Count; i++)
            {
                DesignatedHeirOption opt = options[i];
                string rowText = opt.isDesignated
                    ? string.Format(UiKit.Localize("cn_pen_heir_row_designated", "★ 第 {0} 顺位 · {1}（{2} · 现敕储）"),
                        opt.naturalRank, opt.name, opt.tierName)
                    : opt.isEffectiveHeir
                        ? string.Format(UiKit.Localize("cn_pen_heir_row_effective", "第 {0} 顺位 · {1}（{2} · 现储君）"),
                            opt.naturalRank, opt.name, opt.tierName)
                        : string.Format(UiKit.Localize("cn_pen_heir_row", "第 {0} 顺位 · {1}（{2}）"),
                            opt.naturalRank, opt.name, opt.tierName);
                UiToolbar.ButtonTone tone = opt.isDesignated ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone;
                long pickId = opt.actorId;
                string pickName = opt.name;
                bool already = opt.isDesignated;
                string fitted = UiTextFit.Fit(rowText, string.Empty, Mathf.Max(60f, list.ListWidth - 20f), 13);
                UiToolbar.StoneButton row = UiToolbar.CompactButton(list.content, "cn_pen_heir_entry",
                    fitted, 0f, 0f, delegate { ApplyHeir(pickId, pickName, already); }, tone,
                    list.ListWidth - 4f, 34f, 13);
                row.rect.gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;
            }
        }

        float actionY = listTop + listH + 8f;
        var clearBtn = Button(UiKit.Localize("cn_pen_heir_clear", "恢复宗法顺位"), 12f, actionY, ClearHeir, UiToolbar.ButtonTone.Stone);
        clearBtn.SetInteractable(designatedId > 0L);

        _error = Label(feedback ?? string.Empty, actionY + 34f, 13, 24f);
        _error.color = isError ? UiPalette.SealInk : UiPalette.SlabGold;
        UiKit.ApplyFont(_window.Frame);
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(list.content);
        list.ResetToTop();
    }

    private void ApplyHeir(long actorId, string actorName, bool already)
    {
        if (!CanEditHeir(_kingdom)) { _window.Close(); return; }
        if (already)
        {
            RenderHeir(string.Format(UiKit.Localize("cn_pen_heir_already", "{0} 已为当前敕立储君"), actorName), false);
            return;
        }
        if (!PatriarchalSystem.TryDesignateHeir(_kingdom, actorId, out string error))
        {
            RenderHeir(UiKit.Localize(error, UiKit.Localize("cn_pen_error", "无法应用敕定")), true);
            return;
        }
        RefreshAllViews();
        RenderHeir(string.Format(UiKit.Localize("cn_pen_heir_done", "已敕立 {0} 为储君"), actorName), false);
    }

    private void ClearHeir()
    {
        if (!CanEditHeir(_kingdom)) { _window.Close(); return; }
        if (!PatriarchalSystem.TryClearDesignatedHeir(_kingdom, out string error))
        {
            RenderHeir(UiKit.Localize(error, UiKit.Localize("cn_pen_error", "无法应用敕定")), true);
            return;
        }
        RefreshAllViews();
        RenderHeir(UiKit.Localize("cn_pen_heir_cleared", "已废除敕储，恢复宗法顺位"), false);
    }

    private static void RefreshAllViews()
    {
        ClanHistoryWindow.RefreshPen();
        ClanArchiveWindow.RefreshPen();
        ClanLineageWindow.RefreshPen();
        CountryHistoryWindow.RefreshPen();
        KingdomLineageWindow.RefreshPen();
        ChronicleWindow.RefreshPen();
        ClanHistoryTab.Refresh();
        KingdomLineageTab.Refresh(false);
    }

    private static string ReignName(ReignRecord r) => string.Format(UiKit.Localize("cn_pen_reign", "第 {0} 朝 · 第 {1} 任　{2}"), r.dynastyIndex, r.seq, r.toName);

    private void EditReign(ReignRecord r, Kind kind)
    {
        if (!Available || !LineageLedger.TryGet(_kingdomId, out KingdomLedger ledger) || ledger != _ledger || !ledger.records.Contains(r))
        { _window.Close(); return; }
        _reign = r;
        _kind = kind;
        UiKit.Clear(_window.Content);
        bool era = kind == Kind.Era;
        Form(string.IsNullOrEmpty(_sourceStage) ? ReignName(r) : _sourceStage + " · " + ReignName(r),
            era ? r.EffectiveEra : r.EffectivePosthumous,
            string.Format(UiKit.Localize("cn_pen_original", "史官原号：{0}"), (era ? r.era : r.posthumous) ?? string.Empty));
    }

    private Text Label(string value, float y, int size, float height)
    {
        Text label = UiKit.TextAt(_window.Content, value, size, TextAnchor.MiddleLeft, UiPalette.SlabInk, 12f, y, Width, height);
        label.supportRichText = false;
        label.raycastTarget = false;
        return label;
    }

    private void Form(string target, string value, string hint)
    {
        Label(target, 2f, 16, 26f);
        float y = 32f;
        if (_reign != null)
        {
            UiToolbar.ButtonTone eraTone = _kind == Kind.Era ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone;
            UiToolbar.ButtonTone postTone = _kind == Kind.Posthumous ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone;
            var era = Button(UiKit.Localize("cn_pen_era", "敕年号"), 12f, y, delegate { EditReign(_reign, Kind.Era); }, eraTone);
            var post = Button(UiKit.Localize("cn_pen_post", "敕谥号"), 18f + era.width, y, delegate { EditReign(_reign, Kind.Posthumous); }, postTone);
            post.SetInteractable(_reign.reignEndYear > 0 || _reign.posthumousFinalized || _reign.HasPosthumousDecree);
            y += 34f;
        }
        Label(hint, y, 13, 42f);
        y += 46f;
        GameObject box = new GameObject("cn_pen_input", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(InputField));
        box.transform.SetParent(_window.Content, false);
        UiKit.TopLeft(box.transform as RectTransform, 12f, y, Width, 36f);
        Image bg = box.GetComponent<Image>();
        bg.sprite = UiChrome.RecessWell(true);
        bg.type = Image.Type.Sliced;
        _input = box.GetComponent<InputField>();
        _input.targetGraphic = bg;
        _input.colors = UiPalette.StoneTint();
        _input.lineType = InputField.LineType.SingleLine;
        Text inputText = UiKit.TextAt(box.transform, string.Empty, 18, TextAnchor.MiddleLeft, UiPalette.SlabGold, 8f, 3f, Width - 16f, 30f, UiFontRole.Title);
        inputText.supportRichText = false;
        inputText.raycastTarget = false;
        _input.textComponent = inputText;
        _input.text = value ?? string.Empty;
        y += 42f;
        if (_kind == Kind.Realm)
        {
            string sync = UiKit.Localize("cn_pen_sync", "同步更改王国显示名");
            GameObject line = new GameObject("cn_pen_sync", typeof(RectTransform), typeof(Image), typeof(Toggle));
            line.transform.SetParent(_window.Content, false);
            UiKit.TopLeft(line.transform as RectTransform, 12f, y, Width, 29f);
            Image bgToggle = line.GetComponent<Image>();
            bgToggle.sprite = UiChrome.RecessWell(false);
            bgToggle.type = Image.Type.Sliced;
            Text check = UiKit.TextAt(line.transform, "✓", 16, TextAnchor.MiddleCenter, UiPalette.SlabGold, 2f, 2f, 24f, 24f);
            Text caption = UiKit.TextAt(line.transform, sync, 13, TextAnchor.MiddleLeft, UiPalette.SlabInk, 29f, 2f, Width - 34f, 24f);
            check.supportRichText = caption.supportRichText = false;
            check.raycastTarget = caption.raycastTarget = false;
            Toggle toggle = line.GetComponent<Toggle>();
            toggle.graphic = check;
            toggle.targetGraphic = bgToggle;
            toggle.isOn = false;
            toggle.onValueChanged.AddListener(delegate(bool enabled) { _syncName = enabled; });
            y += 34f;
        }
        var save = Button(UiKit.Localize("cn_pen_apply", "确认敕定"), 12f, y, delegate { Save(false); }, UiToolbar.ButtonTone.Gold);
        if (_reign != null)
        {
            var restore = Button(UiKit.Localize("cn_pen_restore", "恢复自动"), 20f + save.width, y, delegate { Save(true); }, UiToolbar.ButtonTone.Stone);
            restore.SetInteractable(_kind == Kind.Era ? _reign.HasEraDecree : _reign.HasPosthumousDecree);
        }
        _error = Label(string.Empty, y + 34f, 13, 46f);
        _error.color = UiPalette.SealInk;
        UiKit.ApplyFont(_window.Frame);
    }

    private UiToolbar.StoneButton Button(string label, float x, float y, UnityAction action, UiToolbar.ButtonTone tone)
    {
        return UiToolbar.CompactButton(_window.Content, "cn_pen_action", label, x, y, action, tone);
    }

    private void Save(bool restore)
    {
        if (!Available || _anchor == null || !_anchor.gameObject.activeInHierarchy) { _window.Close(); return; }
        string clean = string.Empty, error = string.Empty;
        if (!restore)
        {
            string input = _input.text;
            bool valid;
            if (_kind == Kind.Era) valid = HeavenlyPenCore.ValidateEraDecree(HeavenlyPenCore.Decreed, input, null, out clean, out error);
            else if (_kind == Kind.Posthumous) valid = HeavenlyPenCore.ValidatePosthumousDecree(HeavenlyPenCore.Decreed, input, null, out clean, out error);
            else valid = HeavenlyPenCore.ValidateName(input, 2, out clean, out error);
            if (!valid) { Error(error); return; }
            Font font = UiFont.Get(UiFontRole.Title);
            string missing = string.Empty;
            foreach (char c in clean)
                if ((font == null || !font.HasCharacter(c)) && missing.IndexOf(c) < 0) missing += c;
            if (missing.Length > 0)
            {
                _error.text = string.Format(UiKit.Localize("cn_pen_missing_font", "当前字体缺少：{0}"), missing);
                return;
            }
        }
        bool applied;
        if (_kind == Kind.Surname)
            applied = LineageLedger.TryBestowClanSurname(_clan, clean, out error);
        else if (_kind == Kind.Realm)
        {
            if (!LineageLedger.TryGetCountry(_kingdomId, out CountryRecord country) || country.Current() != _dynasty)
            { Error("heavenly_pen_target_changed"); return; }
            applied = LineageLedger.TryBestowRealm(_kingdom, _dynasty.index, clean, _syncName, out error);
        }
        else
        {
            if (!LineageLedger.TryGet(_kingdomId, out KingdomLedger ledger) || ledger != _ledger || !ledger.records.Contains(_reign))
            { Error("heavenly_pen_target_changed"); return; }
            int mode = restore ? HeavenlyPenCore.Auto : HeavenlyPenCore.Decreed;
            applied = _kind == Kind.Era
                ? LineageLedger.TrySetEraDecree(_kingdomId, _reign.reignId, mode, clean, out error)
                : LineageLedger.TrySetPosthumousDecree(_kingdomId, _reign.reignId, mode, clean, out error);
        }
        if (!applied) { Error(error); return; }
        _window.Close();
        RefreshAllViews();
        if (_kind == Kind.Surname) WorldTimelineWindow.RefreshPen();
    }

    private void Error(string key) => _error.text = UiKit.Localize(key, UiKit.Localize("cn_pen_error", "无法应用敕定"));

    private void Update()
    {
        if (_kind == Kind.Peerage) return;
        if (!Available || _anchor == null || !_anchor.gameObject.activeInHierarchy
            || (_kind == Kind.Heir && !CanEditHeir(_kingdom)))
            _window.Close();
    }
}
