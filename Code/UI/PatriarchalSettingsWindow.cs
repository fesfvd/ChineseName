using System;
using System.IO;
using Chinese_Name.constants;
using Chinese_Name.ui.kit;
using HarmonyLib;
using NeoModLoader.api;
using NeoModLoader.ui;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>宗法制所有设置入口共用的石板窗口，当前值与出厂值分别来自 NML 配置和默认文件。</summary>
public sealed class PatriarchalSettingsWindow : IPatch
{
    private const string Naming = "命名模式";
    private const string Chronicle = "编年与史官";
    private const string Map = "地图显示";
    private const string Military = "军事与战争";
    private const string Lifespan = "寿命与人口";
    private const float Inset = 10f;
    private const float StatusHeight = 25f;

    private static UiWindow _window;

    public void Initialize()
    {
        var target = AccessTools.Method(typeof(ModConfigureWindow), nameof(ModConfigureWindow.ShowWindow),
            new[] { typeof(ModConfig) });
        var harmony = new Harmony(typeof(PatriarchalSettingsWindow).FullName);
        harmony.Patch(target, prefix: new HarmonyMethod(typeof(PatriarchalSettingsWindow), nameof(BeforeOpen)));
    }

    private static bool BeforeOpen(ModConfig __0)
    {
        if (!NameModeSettings.Owns(__0) || __0 == null) return true;
        CanvasMain main = CanvasMain.instance;
        if (main == null || main.canvas_windows == null) return true;

        try
        {
            string folder = ModClass.Instance.GetDeclaration().FolderPath;
            var defaults = new ModConfig(Path.Combine(folder, "default_config.json"));
            return !Open(main.canvas_windows.transform, __0, defaults);
        }
        catch (Exception error)
        {
            _window?.Close();
            ModClass.LogWarning("宗法制设置窗口打开失败：" + error);
            return true;
        }
    }

    private static bool Open(Transform anchor, ModConfig config, ModConfig defaults)
    {
        _window?.Close();
        UiWindow window = UiWindow.OpenReader(anchor, PlaqueStyle.Plain, L("cn_settings_title", "宗法制设置"),
            620f, 740f, () => _window = null);
        if (window == null) return false;
        _window = window;

        float width = window.ContentWidth - Inset * 2f;
        float height = window.ContentHeight - Inset * 2f - StatusHeight;
        RectTransform well = UiToolbar.CreateBar(window.Content, Inset, Inset, width, height, "cn_settings_well");
        ClanScrollList scroll = ClanScrollList.Create(well, well, width - 8f, 8f, 2f, "cn_settings_scroll", 12f);
        UiKit.TopLeft(scroll.transform as RectTransform, 4f, 4f, width - 8f, height - 8f);

        RectTransform list = scroll.content;
        float rowWidth = scroll.ListWidth - 6f;
        Text status = UiKit.TextAt(window.Content, string.Empty, UiPalette.ReaderNoteSize, TextAnchor.MiddleLeft,
            UiPalette.SlabGold, Inset, height + Inset, width, StatusHeight, UiFontRole.Body);
        status.raycastTarget = false;

        UiSectionHeader.Centered(list, rowWidth, L("cn_settings_naming", "命名"));
        string styleTitle = L("cn_name_style_title", "种族命名风格");
        string defaultStyle = L("cn_settings_style_default", "四族默认写实");
        AddAction(list, rowWidth, "cn_name_style_entry", styleTitle, defaultStyle,
            L("cn_settings_style_tip", "分别调整人类、精灵、兽人和矮人之后生成的名称。"),
            () => NameStyleWindow.Open(window.Frame));
        AddSwitch(list, rowWidth, config, defaults, Naming, DataS.generation_char_config, status);

        UiSectionHeader.Centered(list, rowWidth, L("cn_settings_map", "地图显示"));
        AddSwitch(list, rowWidth, config, defaults, Chronicle, DataS.imperial_visuals_config, status);
        AddSwitch(list, rowWidth, config, defaults, Chronicle, DataS.smooth_kingdom_borders_config, status);
        AddSwitch(list, rowWidth, config, defaults, Map, DataS.army_counts_config, status);
        AddSwitch(list, rowWidth, config, defaults, Map, DataS.city_warrior_counts_config, status);

        UiSectionHeader.Centered(list, rowWidth, L("cn_settings_chronicle", "编年与史官"));
        AddSwitch(list, rowWidth, config, defaults, Chronicle, DataS.chronicle_takeover_config, status);
        AddSwitch(list, rowWidth, config, defaults, Chronicle, DataS.heavenly_pen_config, status);

        UiSectionHeader.Centered(list, rowWidth, L("cn_settings_military", "军事与战争"));
        AddSwitch(list, rowWidth, config, defaults, Military, DataS.normal_war_policy_config, status);
        AddSwitch(list, rowWidth, config, defaults, Military, DataS.army_campaign_config, status);
        AddSwitch(list, rowWidth, config, defaults, Military, DataS.war_loyalty_config, status);
        AddSwitch(list, rowWidth, config, defaults, Military, DataS.veteran_config, status);

        UiSectionHeader.Centered(list, rowWidth, L("cn_settings_lifespan", "寿命与人口"));
        AddSwitch(list, rowWidth, config, defaults, Lifespan, DataS.realistic_lifespan_config, status);

        UiSectionHeader.Centered(list, rowWidth, L("cn_settings_saves", "存档"));
        AddSwitch(list, rowWidth, config, defaults, Chronicle, DataS.genealogy_save_compression_config, status);

        UiSectionHeader.Centered(list, rowWidth, L("cn_settings_help", "关于"));
        AddAction(list, rowWidth, "cn_mod_guide_entry", L("cn_mod_guide_entry", "模组介绍"), null,
            L("cn_settings_guide_tip", "查看主要玩法和各项功能的入口。"),
            () => ModGuideEntry.OpenGuide(window.Frame));

        UiKit.ApplyFont(window.Frame);
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(list);
        scroll.ResetToTop();
        return true;
    }

    private static void AddSwitch(Transform list, float width, ModConfig config, ModConfig defaults,
        string group, string id, Text status)
    {
        ModConfigItem item = config[group][id];
        bool defaultValue = defaults[group][id].BoolVal;
        string title = L(id, id);
        string defaultText = defaultValue ? L("cn_settings_default_on", "默认开") : L("cn_settings_default_off", "默认关");
        RectTransform row = CreateRow(list, width, id);
        UiToolbar.SegmentedGroup control = null;
        control = UiToolbar.CreateSegmented(row, "cn_switch", new[] { L("cn_settings_off", "关"), L("cn_settings_on", "开") },
            item.BoolVal ? 1 : 0, index =>
            {
                bool saved;
                try { saved = NameModeSettings.TrySetSwitch(config, item, index == 1); }
                catch (Exception error)
                {
                    ModClass.LogWarning("宗法制设置保存失败：" + id + "，" + error);
                    saved = false;
                }
                control.SetSelected(item.BoolVal ? 1 : 0);
                status.text = saved ? string.Empty : L("cn_settings_save_failed", "设置未保存，请查看日志后重试。");
            }, pFontSize: UiPalette.ReaderDetailSize);
        float rowHeight = LayoutLabels(row, width, control.width, control.height, title, defaultText);
        control.SetPosition(width - Inset - control.width, (rowHeight - control.height) * 0.5f);
        UiRowTip.Attach(row.gameObject, title, L(id + " Description", defaultText));
    }

    private static void AddAction(Transform list, float width, string id, string title, string secondary,
        string description, UnityEngine.Events.UnityAction onClick)
    {
        RectTransform row = CreateRow(list, width, id);
        var button = UiToolbar.CompactButton(row, "cn_open", L("cn_settings_open", "打开"), 0f, 0f, onClick,
            pFontSize: UiPalette.ReaderDetailSize);
        float rowHeight = LayoutLabels(row, width, button.width, button.height, title, secondary);
        button.SetPosition(width - Inset - button.width, (rowHeight - button.height) * 0.5f);
        UiRowTip.Attach(row.gameObject, title, description);
    }

    private static RectTransform CreateRow(Transform list, float width, string id)
    {
        var go = new GameObject(id, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        go.transform.SetParent(list, false);
        var row = (RectTransform)go.transform;
        UiKit.TopLeft(row, 0f, 0f, width, 0f);
        go.GetComponent<Image>().color = UiPalette.Transparent;
        return row;
    }

    private static float LayoutLabels(RectTransform row, float width, float controlWidth,
        float controlHeight, string title, string secondary)
    {
        const float top = 5f;
        float labelWidth = width - controlWidth - Inset * 3f;
        Text name = UiKit.TextAt(row, title, UiPalette.ReaderDetailSize, TextAnchor.MiddleLeft,
            UiPalette.SlabInk, Inset, top, labelWidth, 0f, UiFontRole.Body);
        name.supportRichText = false;
        name.raycastTarget = false;
        float nameHeight = Mathf.Max(UiPalette.ReaderDetailSize * 1.5f, Mathf.Ceil(name.preferredHeight) + 2f);
        float detailHeight = secondary == null ? 0f : UiPalette.ReaderNoteSize * 1.5f;
        float height = Mathf.Max(controlHeight, nameHeight + detailHeight) + top * 2f;
        float labelY = (height - nameHeight - detailHeight) * 0.5f;
        UiKit.TopLeft(name.rectTransform, Inset, labelY, labelWidth, nameHeight);
        if (secondary != null)
        {
            Text note = UiKit.TextAt(row, secondary, UiPalette.ReaderNoteSize, TextAnchor.MiddleLeft,
                UiPalette.SlabInkMuted, Inset, labelY + nameHeight, labelWidth, detailHeight, UiFontRole.Body);
            note.raycastTarget = false;
        }
        row.sizeDelta = new Vector2(width, height);
        UiKit.Hairline(row, Inset, height - 1f, width - Inset * 2f, UiPalette.RuleDim);
        LayoutElement layout = row.GetComponent<LayoutElement>();
        layout.preferredWidth = width;
        layout.preferredHeight = layout.minHeight = height;
        return height;
    }

    private static string L(string key, string fallback) => UiKit.Localize(key, fallback);
}
