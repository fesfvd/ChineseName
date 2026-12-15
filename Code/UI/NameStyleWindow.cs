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

/// <summary>
/// 仅挂接实际 NML 配置窗口；四族选项由本模组 UI 3.4 净面石雕浮层绘制（口径 A：UiWindow.OpenReader）。
/// 每族一行 L+1 凸起石卡 + L-2 凹槽分段开关 + 实时静态名称示例，点击即保存。
/// </summary>
public sealed class NameStyleWindow : IPatch
{
    private const string EntryName = "cn_name_style_entry";
    internal static RectTransform GuideEntry { get; private set; }
    private const float WindowWidth = 820f;
    private const float WindowHeight = 620f;
    private const float PageInset = 12f;
    private const float StatusHeight = 36f;

    private static readonly string[] Races = { "human", "elf", "dwarf", "orc" };
    private static readonly string[] RaceNames = { "人类", "精灵", "矮人", "兽人" };
    private static readonly string[] RaceSeals = { "人", "精", "矮", "兽" };
    private static readonly List<GameObject> Hidden = new List<GameObject>();

    private static UiWindow _window;
    internal static bool IsOpen => _window != null;
    private static Text _status;
    private static UiToolbar.SegmentedGroup[] _groups;
    private static Text[] _sampleLabels;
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
        GuideEntry = (RectTransform)entry.transform;
    }

    private static void BeforeDisable(ModConfigureWindow __instance)
    {
        GuideEntry = null;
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

    // ---------------------------------------------------------------- UI 3.4 净面石雕窗

    internal static void Open(Transform anchor)
    {
        if (_window != null) _window.Close();
        _window = UiWindow.OpenReader(anchor, PlaqueStyle.Plain,
            UiKit.Localize("cn_name_style_title", "种族命名风格"), WindowWidth, WindowHeight,
            delegate { _window = null; _groups = null; _sampleLabels = null; _status = null; });
        if (_window == null) return;

        _window.SetSubtitle(UiKit.Localize("cn_name_style_sub", "四族独立择风 · 即点即存"));

        float width = Mathf.Max(240f, _window.ContentWidth - PageInset * 2f);
        float wellH = Mathf.Max(180f, _window.ContentHeight - StatusHeight - 16f);

        RectTransform well = MakeRecess(_window.Content, "cn_name_style_well", PageInset, 6f, width, wellH, false);
        float scrollW = Mathf.Max(160f, width - 8f);
        float scrollH = Mathf.Max(120f, wellH - 8f);
        ClanScrollList scroll = ClanScrollList.Create(well, well, scrollW, 8f, 10f, "cn_name_style_scroll", 12f);
        UiKit.TopLeft(scroll.transform as RectTransform, 4f, 4f, scrollW, scrollH);
        scroll.scroll.viewport.GetComponent<Image>().color = UiPalette.Transparent;

        float listW = scroll.ListWidth - 6f;
        bool narrow = listW < 520f;
        _groups = new UiToolbar.SegmentedGroup[Races.Length];
        _sampleLabels = new Text[Races.Length];

        for (int r = 0; r < Races.Length; r++)
            BuildRaceCard(scroll.content, r, listW, narrow);

        // 底部 L-1 凹槽保存状态条
        float statusY = wellH + 12f;
        RectTransform statusBar = MakeRecess(_window.Content, "cn_name_style_status_bar",
            PageInset, statusY, width, StatusHeight, false);
        _status = MakeText(statusBar,
            UiKit.Localize("cn_name_style_hint", "各族独立选择，点击即保存；只影响新生成的名称。"),
            13, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted,
            12f, 6f, Mathf.Max(80f, width - 24f), 22f, UiFontRole.Body);

        Refresh();
        UiKit.ApplyFont(_window.Frame);
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
        scroll.ResetToTop();
    }

    private static void BuildRaceCard(Transform pParent, int pRaceIndex, float pWidth, bool pNarrow)
    {
        string race = Races[pRaceIndex];
        float cardH = pNarrow ? 132f : 102f;

        GameObject go = new GameObject("cn_name_style_card_" + race, typeof(RectTransform),
            typeof(Image), typeof(LayoutElement));
        go.transform.SetParent(pParent, false);
        RectTransform rect = go.transform as RectTransform;
        UiKit.TopLeft(rect, 0f, 0f, pWidth, cardH);

        LayoutElement layout = go.GetComponent<LayoutElement>();
        layout.preferredWidth = pWidth;
        layout.preferredHeight = cardH;
        layout.minHeight = cardH;

        Image bg = go.GetComponent<Image>();
        bg.sprite = UiChrome.RaisedPlinth();
        bg.type = Image.Type.Sliced;
        bg.color = pRaceIndex % 2 == 0 ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven;
        bg.raycastTarget = false;
        UiKit.Hairline(rect, 1f, 1f, Mathf.Max(0f, pWidth - 2f), UiPalette.LipTop);

        // 左上 L-2 种族石印 + 种族名
        const float sealSize = 32f;
        RectTransform seal = MakeRecess(rect, "cn_race_seal_" + race, 12f, 12f, sealSize, sealSize, true);
        MakeText(seal, RaceSeals[pRaceIndex], 16, TextAnchor.MiddleCenter, UiPalette.SlabGold,
            0f, (sealSize - 24f) * 0.5f, sealSize, 24f, UiFontRole.Title);

        string raceName = UiKit.Localize("cn_name_style_race_" + race, RaceNames[pRaceIndex]);
        MakeText(rect, raceName, 17, TextAnchor.MiddleLeft, UiPalette.SlabInk,
            12f + sealSize + 10f, 14f, 120f, 26f, UiFontRole.Title);

        // L-2 凹槽三选分段开关
        string[] labels =
        {
            UiKit.Localize("cn_name_style_realistic", "写实"),
            UiKit.Localize("cn_name_style_fantasy", "西幻"),
            race == "human"
                ? UiKit.Localize("cn_name_style_oriental_fantasy", "东方幻想")
                : UiKit.Localize("cn_name_style_sinicized", "中式西幻")
        };
        int segFont = pNarrow ? 12 : 13;
        float segPad = pNarrow ? 14f : 24f;
        int capturedIndex = pRaceIndex;
        UiToolbar.SegmentedGroup group = UiToolbar.CreateSegmented(rect, "cn_name_styles_" + race, labels, 0,
            delegate(int pStyleIdx) { Select(Races[capturedIndex], StyleKey(Races[capturedIndex], pStyleIdx)); },
            0f, 0f, segFont, segPad);
        _groups[pRaceIndex] = group;

        if (pNarrow)
            group.SetPosition(12f, 52f);
        else
            group.SetPosition(Mathf.Max(160f, pWidth - 12f - group.width), 13f);

        // 底部 L-2 实时静态示例条
        float previewY = pNarrow ? 90f : 56f;
        float previewW = Mathf.Max(80f, pWidth - 24f);
        RectTransform previewBox = MakeRecess(rect, "cn_race_preview_" + race, 12f, previewY, previewW, 32f, true);
        _sampleLabels[pRaceIndex] = MakeText(previewBox, string.Empty, 12, TextAnchor.MiddleLeft,
            UiPalette.SlabInkMuted, 10f, 6f, Mathf.Max(40f, previewW - 20f), 20f, UiFontRole.Body);
    }

    private static string StyleKey(string pRace, int pIndex)
    {
        if (pIndex == 0) return "realistic";
        if (pIndex == 1) return "fantasy";
        return pRace == "human" ? "oriental_fantasy" : "sinicized";
    }

    private static int StyleIndex(string pRace, string pStyle)
    {
        if (pStyle == "fantasy") return 1;
        if (pStyle == (pRace == "human" ? "oriental_fantasy" : "sinicized")) return 2;
        return 0;
    }

    private static void Select(string race, string style)
    {
        try
        {
            NameModeSettings.SetStyle(race, style);
            if (_status != null)
            {
                _status.text = UiKit.Localize("cn_name_style_saved", "已保存；只影响新生成的名称。");
                _status.color = UiPalette.SlabGold;
            }
        }
        catch (Exception error)
        {
            if (_status != null)
            {
                _status.text = UiKit.Localize("cn_name_style_failed", "设置未能应用，请查看日志后重试。");
                _status.color = UiPalette.MartialInk;
            }
            Debug.LogException(error);
        }
        Refresh();
    }

    private static void Refresh()
    {
        if (_groups == null) return;
        for (int r = 0; r < Races.Length; r++)
        {
            string style = NameModeSettings.GetStyle(Races[r]);
            if (_groups[r] != null) _groups[r].SetSelected(StyleIndex(Races[r], style));
            if (_sampleLabels != null && _sampleLabels[r] != null)
                _sampleLabels[r].text = SampleText(Races[r], style);
        }
    }

    /// <summary>
    /// 四族静态示例（仅作直觉参考，写实档精灵与矮人氏族后缀严格遵循 T-20261121-016「家族」口径）。
    /// </summary>
    private static string SampleText(string pRace, string pStyle)
    {
        switch (pRace)
        {
            case "human":
                if (pStyle == "fantasy") return "示例 · 人名：亚瑟·温莎   氏族：温莎家族   国号：银辉王国";
                if (pStyle == "oriental_fantasy") return "示例 · 人名：萧青云   氏族：玄霄萧氏   国号：金狼庭国";
                return "示例 · 人名：赖文渊   氏族：赖氏西虢宗   国号：有扈国";
            case "elf":
                if (pStyle == "fantasy") return "示例 · 人名：埃伦迪安·星辉   氏族：星辉氏族   国号：翡翠林庭";
                if (pStyle == "sinicized") return "示例 · 人名：晨星澈   氏族：晨氏星林宗   国号：青曜灵邦";
                return "示例 · 人名：卢卡斯·马丁   氏族：马丁家族   国号：克里姆公国";
            case "dwarf":
                if (pStyle == "fantasy") return "示例 · 人名：巴尔德·铁砧   氏族：铁砧氏族   国号：杜林锻堡";
                if (pStyle == "sinicized") return "示例 · 人名：铁崩山   氏族：铁氏熔川宗   国号：玄铁重关";
                return "示例 · 人名：哈桑·赛义德   氏族：赛义德家族   国号：阿巴斯邦";
            case "orc":
                if (pStyle == "fantasy") return "示例 · 人名：格伦·碎骨   氏族：血斧氏族   国号：赤牙战邦";
                if (pStyle == "sinicized") return "示例 · 人名：熊破军   氏族：熊氏赤原宗   国号：玄熊霸庭";
                return "示例 · 人名：巴特尔·乞颜   氏族：乞颜部   国号：乞颜汗国";
            default:
                return string.Empty;
        }
    }

    private static RectTransform MakeRecess(Transform pParent, string pName, float pX, float pY,
                                            float pWidth, float pHeight, bool pDeep)
    {
        GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(pParent, false);
        RectTransform rect = go.transform as RectTransform;
        UiKit.TopLeft(rect, pX, pY, pWidth, pHeight);
        Image img = go.GetComponent<Image>();
        img.sprite = UiChrome.RecessWell(pDeep);
        img.type = Image.Type.Sliced;
        img.color = Color.white;
        img.raycastTarget = false;
        return rect;
    }

    private static Text MakeText(Transform pParent, string pText, int pSize, TextAnchor pAnchor,
                                 Color pColor, float pX, float pY, float pWidth, float pHeight,
                                 UiFontRole pRole)
    {
        float safeH = Mathf.Max(pHeight, Mathf.Ceil(pSize * 1.42f));
        Text text = UiKit.TextAt(pParent, pText, pSize, pAnchor, pColor, pX, pY, pWidth, safeH, pRole);
        text.supportRichText = false;
        text.raycastTarget = false;
        return text;
    }
}
