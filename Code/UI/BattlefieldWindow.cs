using System;
using System.Linq;
using Chinese_Name.map;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;
using Battle = Chinese_Name.lineage.ArmyCampaignService.Battle;
using ArmyCampaignService = Chinese_Name.lineage.ArmyCampaignService;
using BattleArrival = Chinese_Name.lineage.ArmyCampaignService.BattleArrival;
using BattleArmy = Chinese_Name.lineage.ArmyCampaignService.BattleArmy;
using Mission = Chinese_Name.lineage.ArmyCampaignService.Mission;

namespace Chinese_Name.ui;

internal static class BattlefieldWindow
{
    private static UiWindow _window;
    private static ClanScrollList _list;
    private static Battle _battle;
    private static double _nextArrivalDeadline = double.PositiveInfinity;

    internal static string Local(string key, string fallback) => UiKit.Localize("cn_battlefield_" + key, fallback);
    internal static string Title(Battle battle) => battle.Center.zone?.city is City city ?
        string.Format(Local("near_city", "{0}附近战场"), city.data.name) : Local("field", "野外战场");

    internal static string Summary(Battle battle) => string.Format(Local("summary", "{0}支军团 · 在场{1}人 · 在途{2}人"),
        battle.Armies.Length, battle.Armies.Sum(army => army.Present), battle.Armies.Sum(army => army.Travelling));

    internal static void Open(Battle battle)
    {
        Canvas canvas = CanvasMain.instance?.canvas_windows;
        if (canvas == null) return;
        if (_window == null)
        {
            _window = UiWindow.OpenReader(canvas.transform, PlaqueStyle.Army, Local("title", "战场详情"), 520f, 630f, Closed);
            if (_window == null) return;
            _list = ClanScrollList.Create(_window.Content, _window.Content, _window.ContentWidth - 12f,
                12f, 8f, "cn_battlefield_scroll", 14f);
            UiKit.TopLeft((RectTransform)_list.transform, 6, 6, _window.ContentWidth - 12f, _window.ContentHeight - 12f);
            _window.LayoutChanged += Layout;
        }
        Refresh(battle);
        _list.ResetToTop();
    }

    internal static void Refresh(Battle battle)
    {
        _battle = battle;
        if (_window != null) Draw();
    }

    internal static void Close()
    {
        if (_window != null) _window.Close();
        _battle = null;
    }

    internal static void UpdateArrivalClock(double now)
    {
        if (_window != null && now >= _nextArrivalDeadline) Draw();
    }

    private static void Closed()
    {
        _window = null;
        _list = null;
        _battle = null;
        _nextArrivalDeadline = double.PositiveInfinity;
        BattlefieldOverlay.Deselect();
    }

    private static void Layout()
    {
        _list.SetWidth(_window.ContentWidth - 12f);
        UiKit.TopLeft((RectTransform)_list.transform, 6, 6, _window.ContentWidth - 12f, _window.ContentHeight - 12f);
        if (_battle != null) Draw();
    }

    private static void Draw()
    {
        UiKit.Clear(_list.content);
        _nextArrivalDeadline = double.PositiveInfinity;
        double now = World.world.getCurWorldTime();
        Line(Title(_battle), UiPalette.ReaderTitleSize, UiPalette.SlabInk, UiFontRole.Title);
        Line(_battle.War.data.name + " · " + Summary(_battle), UiPalette.ReaderDetailSize, UiPalette.SlabInkMuted);
        foreach (var side in _battle.Armies.GroupBy(army => army.Attacker).OrderByDescending(side => side.Key))
        {
            Line(side.Key ? Local("attackers", "进攻方") : Local("defenders", "防守方"),
                UiPalette.ReaderBodySize, UiPalette.SlabGold);
            foreach (BattleArmy army in side) DrawArmy(army, now);
        }
    }

    private static void DrawArmy(BattleArmy army, double now)
    {
        if (!army.IsCurrent) return;
        Line(army.Owner.data.name + " · " + army.Army.data.name, UiPalette.ReaderBodySize, UiPalette.SlabInk);
        string entry = string.Format(Local("strength", "在场 {0} · 在途 {1} · 离场 {2} · 在场战力 {3:0.#}"),
            army.Present, army.Travelling, army.Away, army.PresentPower);
        if (army.ArrivedAt != null || army.Travelling > 0)
            entry += "\n" + ArrivalText(army, now);
        if (army.Effective)
        {
            var order = army.Order;
            string intent = order.Task switch
            {
                Mission.Attack => Local("reason_Attack", "进攻"),
                Mission.Defend => Local("reason_Defend", "守备"),
                Mission.Relieve => Local("reason_Relieve", "驰援"),
                Mission.Reserve => Local("reason_Reserve", "待命"),
                _ => Local("reason_Return", "归建")
            };
            string target = order.Destination.Ally?.data.name ?? order.Target?.data.name ??
                string.Format(Local("tile", "地格（{0}, {1}）"), order.Landing.x, order.Landing.y);
            entry += "\n" + string.Format(Local("order", "军令 {0} · {1}"), intent, target);
        }
        else entry += "\n" + Local("no_order", "当前无有效军令");
        if (!string.IsNullOrEmpty(army.ChangeReason))
            entry += "\n" + string.Format(Local("change_reason", "改令原因 {0}"),
                Local("reason_" + army.ChangeReason, Local("reason_unknown", "待查")));
        Line(entry, UiPalette.ReaderDetailSize, UiPalette.SlabInkMuted);
    }

    private static string ArrivalText(BattleArmy army, double now)
    {
        switch (ArmyCampaignService.ReadBattleArrival(army.ArrivedAt, army.ExpectedArrivalAt, now))
        {
            case BattleArrival.Arrived: return Local("arrived", "军阵已到场");
            case BattleArrival.Overdue: return Local("overdue", "已过预计时刻，军阵仍在途");
            case BattleArrival.Expected:
                double due = army.ExpectedArrivalAt.Value;
                _nextArrivalDeadline = Math.Min(_nextArrivalDeadline, due);
                return string.Format(Local("arrival", "预计 {0:0.#} 游戏秒后抵达军令目标"),
                    Math.Ceiling((due - now) * 10) / 10);
            default: return Local("arrival_unknown", "军阵抵达时间未明");
        }
    }

    private static void Line(string value, int size, Color color, UiFontRole role = UiFontRole.Body)
    {
        float width = _list.ListWidth - 4f;
        Text label = UiKit.Label(_list.content, value, size, TextAnchor.UpperLeft, color, width,
            Mathf.Ceil(size * 1.45f), role);
        label.supportRichText = false;
        label.raycastTarget = false;
        float height = Mathf.Max(label.rectTransform.sizeDelta.y, Mathf.Ceil(label.preferredHeight) + 4f);
        label.rectTransform.sizeDelta = new Vector2(width, height);
        var layout = label.GetComponent<LayoutElement>();
        layout.minHeight = layout.preferredHeight = height;
    }
}
