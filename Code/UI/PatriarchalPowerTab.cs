using System;
using Chinese_Name.constants;
using Chinese_Name.map;
using Chinese_Name.ui.kit;
using NeoModLoader.General;
using NeoModLoader.General.UI.Tab;
using NeoModLoader.ui;
using UnityEngine;

namespace Chinese_Name.ui;

/// <summary>宗法制底栏入口：沿用 NML 页签排序与按钮分组，后续功能在本页追加。</summary>
public sealed class PatriarchalPowerTab : IPatch
{
    internal const string TabId = "cn_patriarchal";
    internal const string SettingsId = "cn_patriarchal_settings";
    internal const string TimelineId = "cn_patriarchal_timeline";
    internal const string BriefingId = "cn_patriarchal_briefing";
    internal const string RelationshipId = "cn_patriarchal_relationship";
    private const string RewardId = "cn_welcome_reward";
    internal static PowersTab Tab { get; private set; }
    private const string GuideId = "cn_patriarchal_guide";
    private const string TabIconPath = "ui/Icons/patriarchal_tab/iconTabPatriarchal";
    private const string SettingsIconPath = "ui/Icons/patriarchal_tab/iconTabSettings";
    private const string TimelineIconPath = "ui/Icons/patriarchal_tab/iconTabTimeline";
    private const string BriefingIconPath = "ui/Icons/patriarchal_tab/iconTabBriefing";
    private const string GuideIconPath = "ui/Icons/patriarchal_tab/iconTabGuide";
    private const string BattlefieldIconPath = "ui/Icons/patriarchal_tab/iconTabBattlefield";

    public void Initialize()
    {
        PowerTabAsset asset = AssetManager.power_tab_library.get(TabId);
        PowersTab tab = asset == null
            ? TabManager.CreateTab(TabId, TabId, TabId + "_info",
                SpriteTextureLoader.getSprite(TabIconPath)
                ?? SpriteTextureLoader.getSprite(TraitIds.ICON_CLAN_HEAD))
            : asset.get_power_tab();
        if (tab == null) throw new InvalidOperationException("宗法制底栏页签未能取得实例");
        Tab = tab;

        // 查稳定对象 ID；重复 Initialize 不重复创建、注册分组或叠加点击回调。
        if (tab.transform.Find(SettingsId) == null)
        {
            Sprite icon = SpriteTextureLoader.getSprite(SettingsIconPath)
                ?? SpriteTextureLoader.getSprite("ui/Icons/iconOptions");
            PowerButton button = PowerButtonCreator.CreateSimpleButton(SettingsId, OpenSettings,
                icon, tab.transform);
            TipButton tip = button.GetComponent<TipButton>();
            if (tip != null)
            {
                tip.textOnClick = SettingsId;
                tip.textOnClickDescription = SettingsId + "_description";
                tip.text_description_2 = string.Empty;
                tip.text_override_non_steam = string.Empty;
                tip.description_override_non_steam = string.Empty;
            }
            tab.AddPowerButton("Default", button);
        }
        const string timelineId = TimelineId;
        if (tab.transform.Find(timelineId) == null)
        {
            Sprite icon = SpriteTextureLoader.getSprite(TimelineIconPath)
                ?? SpriteTextureLoader.getSprite("ui/Icons/iconKingdomList");
            PowerButton button = PowerButtonCreator.CreateSimpleButton(timelineId, OpenTimeline, icon, tab.transform);
            TipButton tip = button.GetComponent<TipButton>();
            if (tip != null)
            {
                tip.textOnClick = timelineId;
                tip.textOnClickDescription = timelineId + "_description";
                tip.text_description_2 = string.Empty;
                tip.text_override_non_steam = string.Empty;
                tip.description_override_non_steam = string.Empty;
            }
            tab.AddPowerButton("Default", button);
        }
        const string briefingId = BriefingId;
        if (tab.transform.Find(briefingId) == null)
        {
            Sprite icon = SpriteTextureLoader.getSprite(BriefingIconPath)
                ?? SpriteTextureLoader.getSprite(TraitIds.ICON_EMPEROR);
            PowerButton button = PowerButtonCreator.CreateSimpleButton(briefingId, ToggleBriefing, icon, tab.transform);
            TipButton tip = button.GetComponent<TipButton>();
            if (tip != null)
            {
                tip.textOnClick = briefingId;
                tip.textOnClickDescription = briefingId + "_description";
                tip.text_description_2 = string.Empty;
                tip.text_override_non_steam = string.Empty;
                tip.description_override_non_steam = string.Empty;
            }
            tab.AddPowerButton("Default", button);
        }
        if (tab.transform.Find(GuideId) == null)
        {
            Sprite icon = SpriteTextureLoader.getSprite(GuideIconPath);
            PowerButton button = PowerButtonCreator.CreateSimpleButton(GuideId, OpenGuide, icon, tab.transform);
            TipButton tip = button.GetComponent<TipButton>();
            if (tip != null)
            {
                tip.textOnClick = GuideId;
                tip.textOnClickDescription = GuideId + "_description";
                tip.text_description_2 = string.Empty;
                tip.text_override_non_steam = string.Empty;
                tip.description_override_non_steam = string.Empty;
            }
            tab.AddPowerButton("Default", button);
        }
        const string relationshipId = RelationshipId;
        if (tab.transform.Find(relationshipId) == null)
        {
            PowerButton button = PowerButtonCreator.CreateSimpleButton(relationshipId, OpenRelationships,
                SpriteTextureLoader.getSprite("ui/Icons/iconClanList"), tab.transform);
            TipButton tip = button.GetComponent<TipButton>();
            if (tip != null)
            {
                tip.textOnClick = relationshipId;
                tip.textOnClickDescription = relationshipId + "_description";
                tip.text_description_2 = string.Empty;
                tip.text_override_non_steam = string.Empty;
                tip.description_override_non_steam = string.Empty;
            }
            tab.AddPowerButton("Default", button);
        }
        if (tab.transform.Find(RewardId) == null)
        {
            PowerButton button = PowerButtonCreator.CreateSimpleButton(RewardId, OpenSupport,
                SpriteTextureLoader.getSprite("ui/Icons/patriarchal_tab/iconTabReward"), tab.transform);
            TipButton tip = button.GetComponent<TipButton>();
            if (tip != null)
            {
                tip.textOnClick = RewardId;
                tip.textOnClickDescription = RewardId + "_description";
                tip.text_description_2 = string.Empty;
                tip.text_override_non_steam = string.Empty;
                tip.description_override_non_steam = string.Empty;
            }
            tab.AddPowerButton("Default", button);
        }
        const string battlefieldId = "cn_patriarchal_battlefield";
        if (LineageRules.ARMY_CAMPAIGN_ENABLED && tab.transform.Find(battlefieldId) == null)
        {
            PowerButton button = PowerButtonCreator.CreateSimpleButton(battlefieldId, BattlefieldOverlay.Toggle,
                SpriteTextureLoader.getSprite(BattlefieldIconPath), tab.transform);
            TipButton tip = button.GetComponent<TipButton>();
            if (tip != null)
            {
                tip.textOnClick = battlefieldId;
                tip.textOnClickDescription = battlefieldId + "_description";
                tip.text_description_2 = string.Empty;
                tip.text_override_non_steam = string.Empty;
                tip.description_override_non_steam = string.Empty;
            }
            tab.AddPowerButton("Default", button);
        }
        // NML 同时重建按钮集合与邻居导航；不能只设置父容器。
        tab.UpdateLayout();
    }

    private static void ToggleBriefing()
    {
        CanvasMain main = CanvasMain.instance;
        if (main == null || main.canvas_ui == null)
        {
            WorldTip.showNowTop(UiKit.Localize("cn_world_timeline_unavailable", "窗口尚未就绪，请进入世界后重试。"), false);
            return;
        }
        WorldBriefingWindow.Toggle(main.canvas_ui.transform);
    }

    private static void OpenTimeline()
    {
        CanvasMain main = CanvasMain.instance;
        if (main == null || main.canvas_windows == null)
        {
            WorldTip.showNowTop(UiKit.Localize("cn_world_timeline_unavailable", "窗口尚未就绪，请进入世界后重试。"), false);
            return;
        }
        WorldTimelineWindow.Open(main.canvas_windows.transform);
    }

    private static void OpenGuide()
    {
        CanvasMain main = CanvasMain.instance;
        if (main == null || main.canvas_windows == null)
        {
            WorldTip.showNowTop(UiKit.Localize("cn_world_timeline_unavailable", "窗口尚未就绪，请进入世界后重试。"), false);
            return;
        }
        ModGuideWindow.Open(main.canvas_windows.transform);
    }

    private static void OpenSupport()
    {
        CanvasMain main = CanvasMain.instance;
        if (main != null && main.canvas_windows != null)
            ModWelcomeWindow.ShowSupport(main.canvas_windows.transform);
    }

    private static void OpenRelationships()
    {
        CanvasMain main = CanvasMain.instance;
        if (main != null && main.canvas_windows != null)
            WorldRelationshipWindow.Open(main.canvas_windows.transform);
    }

    private static void OpenSettings()
    {
        // 必须传同一配置实例，保留命名风格与模组介绍的现有注入入口。
        ModConfigureWindow.ShowWindow(ModClass.Instance.GetConfig());
    }
}
