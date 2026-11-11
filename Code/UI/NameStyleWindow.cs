using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.ui.kit;
using HarmonyLib;
using NeoModLoader.api;
using NeoModLoader.ui;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>仅挂接实际 NML 配置窗口；四族选项由本模组浮层绘制。</summary>
public sealed class NameStyleWindow : IPatch
{
    private const string EntryName = "cn_name_style_entry";
    private static readonly string[] Races = { "human", "elf", "orc", "dwarf" };
    private static readonly string[] RaceNames = { "人类", "精灵", "兽人", "矮人" };
    private static readonly List<GameObject> Hidden = new List<GameObject>();
    private static UiWindow _window;
    private static Text _status;
    private static Button[,] _buttons;
    private static bool _patched;

    public void Initialize()
    {
        if (_patched) return;
        Harmony harmony = new Harmony(typeof(NameStyleWindow).FullName);
        // NML targets belong to the loader assembly, not Assembly-CSharp's vanilla contract.
        MethodInfo enable = LoaderMethod(nameof(ModConfigureWindow.OnNormalEnable));
        MethodInfo disable = LoaderMethod(nameof(ModConfigureWindow.OnNormalDisable));
        harmony.Patch(enable,
            prefix: new HarmonyMethod(typeof(NameStyleWindow), nameof(BeforeEnable)),
            postfix: new HarmonyMethod(typeof(NameStyleWindow), nameof(AfterEnable)));
        harmony.Patch(disable,
            prefix: new HarmonyMethod(typeof(NameStyleWindow), nameof(BeforeDisable)));
        _patched = true;
    }

    private static MethodInfo LoaderMethod(string name)
    {
        return typeof(ModConfigureWindow).GetMethod(name,
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null)
            ?? throw new MissingMethodException(typeof(ModConfigureWindow).FullName, name);
    }

    // NML 池复用分组与条目；再次绘制前恢复我们藏过的对象，避免污染其他模组。
    private static void BeforeEnable() { RestoreHidden(); }

    // Harmony 字段注入只读取真实 _config，不直接访问或调用 NML 的 private 成员。
    private static void AfterEnable(ModConfigureWindow __instance, ModConfig ____config)
    {
        if (!NameModeSettings.Owns(____config)) return;
        Transform namingGrid = null;
        foreach (Transform child in __instance.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == "命名模式") namingGrid = child.Find("Grid");
            if (child.name == DataS.name_legacy_human || child.name == DataS.name_legacy_assimilation ||
                child.name == DataS.name_legacy_realistic || child.name == "词库风格" ||
                child.name == DataS.name_style_group)
            {
                if (child.gameObject.activeSelf)
                {
                    Hidden.Add(child.gameObject);
                    child.gameObject.SetActive(false);
                }
            }
        }
        if (namingGrid == null) throw new InvalidOperationException("NML naming settings grid is missing");
        Transform old = namingGrid.Find(EntryName);
        if (old != null) { old.gameObject.SetActive(false); UnityEngine.Object.Destroy(old.gameObject); }
        Button entry = UiKit.Plate(namingGrid, EntryName,
            UiKit.Localize("cn_name_style_title", "种族命名风格"), 0f, 0f,
            UiPalette.TabWidth * 3f, UiPalette.TabHeight,
            delegate { Open(__instance.transform); }, UiPalette.Text);
        LayoutElement layout = entry.gameObject.AddComponent<LayoutElement>();
        layout.preferredWidth = UiPalette.TabWidth * 3f;
        layout.preferredHeight = UiPalette.TabHeight;
        entry.transform.SetAsFirstSibling();
    }

    private static void BeforeDisable(ModConfigureWindow __instance)
    {
        if (_window != null) _window.Close();
        foreach (Transform child in __instance.GetComponentsInChildren<Transform>(true))
        {
            if (child.name != EntryName) continue;
            child.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(child.gameObject);
        }
        RestoreHidden();
    }

    private static void RestoreHidden()
    {
        foreach (GameObject hidden in Hidden) if (hidden != null) hidden.SetActive(true);
        Hidden.Clear();
    }

    // 版式：四行三选，行少但要看得清。以前是 400×330 的小牌，配 66×22 的页签与 9 号字，
    // 在 1080p 上等于让人凑到屏幕前点——设置窗不是阅读窗，但也不该比正文还小（D132）。
    private const float WindowWidth = 720f;
    private const float WindowHeight = 460f;
    private const float RowTop = 26f;
    private const float RowStride = 84f;
    private const float LabelWidth = 150f;
    private const float RowLeft = 200f;
    private const float TabWidth = 152f;
    private const float TabHeight = 36f;
    private const int LabelSize = 15;
    private const int TabSize = 15;

    private static void Open(Transform anchor)
    {
        if (_window != null) _window.Close();
        _window = UiWindow.OpenCardDesign(anchor,
            UiKit.Localize("cn_name_style_title", "种族命名风格"), WindowWidth, WindowHeight,
            delegate { _window = null; _buttons = null; _status = null; });
        if (_window == null) return;
        _buttons = new Button[4, 3];
        for (int r = 0; r < Races.Length; r++)
        {
            int raceIndex = r;
            float top = RowTop + r * RowStride;
            UiKit.TextAt(_window.Content, UiKit.Localize("cn_name_style_race_" + Races[r], RaceNames[r]),
                LabelSize, TextAnchor.MiddleLeft, UiPalette.Text, 24f, top, LabelWidth, TabHeight);
            RectTransform row = UiTabs.CreateRow(_window.Content, "cn_name_styles_" + Races[r],
                TabWidth * 3f + UiPalette.TabGap * 2f);
            UiKit.TopLeft(row, RowLeft, top, TabWidth * 3f + UiPalette.TabGap * 2f, TabHeight);
            for (int s = 0; s < 3; s++)
            {
                string style = s == 0 ? "realistic" : s == 1 ? "fantasy" : r == 0 ? "oriental_fantasy" : "sinicized";
                string fallback = s == 0 ? "写实" : s == 1 ? "西幻" : r == 0 ? "东方幻想" : "中式西幻";
                _buttons[r, s] = UiTabs.Add(row, "cn_style_" + style,
                    UiKit.Localize("cn_name_style_" + style, fallback), s,
                    delegate { Select(Races[raceIndex], style); }, TabWidth, TabHeight, TabSize);
            }
        }
        _status = UiKit.TextAt(_window.Content,
            UiKit.Localize("cn_name_style_hint", "各族独立选择，点击即保存；只影响新生成的名称。"),
            LabelSize - 3, TextAnchor.UpperLeft, UiPalette.Muted, 24f,
            RowTop + Races.Length * RowStride + 4f, _window.ContentWidth - 48f, 34f);
        Refresh();
    }

    private static void Select(string race, string style)
    {
        try
        {
            NameModeSettings.SetStyle(race, style);
            _status.text = UiKit.Localize("cn_name_style_saved", "已保存；只影响新生成的名称。");
        }
        catch (Exception error)
        {
            _status.text = UiKit.Localize("cn_name_style_failed", "设置未能应用，请查看日志后重试。");
            Debug.LogException(error);
        }
        Refresh();
    }

    private static void Refresh()
    {
        if (_buttons == null) return;
        for (int r = 0; r < 4; r++)
            for (int s = 0; s < 3; s++)
            {
                string style = s == 0 ? "realistic" : s == 1 ? "fantasy" : r == 0 ? "oriental_fantasy" : "sinicized";
                UiTabs.ApplyLook(_buttons[r, s], NameModeSettings.GetStyle(Races[r]) == style);
            }
    }
}
