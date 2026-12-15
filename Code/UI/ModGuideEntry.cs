using System;
using System.IO;
using System.Reflection;
using Chinese_Name.ui.kit;
using HarmonyLib;
using NeoModLoader.api;
using NeoModLoader.ui;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 模组介绍入口：NML 的 <c>ConfigItemType</c> 只有开关/滑条/文本/下拉/整数滑条，
/// 没有按钮类型，跳转入口无法在设置 schema 里声明，只能在 <see cref="ModConfigureWindow"/>
/// 打开后注入一枚自绘按钮——挂法与 <see cref="NameStyleWindow"/> 相同。
///
/// 页面是随模组分发的离线单文件 <c>介绍/index.html</c>，点击直开系统默认浏览器；
/// 仅在缺页或打开失败时弹出 UI 3.4 紧凑石板弹层（<see cref="UiWindow.OpenModal"/>）给出路径与提示。
/// </summary>
public sealed class ModGuideEntry : IPatch
{
    internal const string FeedbackGroupUrl = "https://qm.qq.com/q/m912PEzJ16";
    internal const string FeedbackGroupNumber = "1136063960";

    internal static void CopyGroup()
    {
        string message = TryCopy(FeedbackGroupNumber)
            ? UiKit.Localize("cn_mobile_group_copied", "已复制QQ群号 1136063960")
            : UiKit.Localize("cn_group_copy_failed", "复制失败，请在 QQ 搜索群号 ") + FeedbackGroupNumber;
        WorldTip.showNowTop(message, false);
    }

    private const string EntryName = "cn_mod_guide_entry";
    private const string PageFolder = "介绍";
    private const string PageFile = "index.html";

    /// <summary>按钮宽度按三个页签算：四个字的按钮再宽就显得像主操作。</summary>
    private static readonly float EntryWidth = UiPalette.TabWidth * 3f;

    private static bool _patched;
    private static Button _entry;

    public void Initialize()
    {
        if (_patched) return;
        Harmony harmony = new Harmony(typeof(ModGuideEntry).FullName);
        // NML 目标在 loader 程序集，不在 Assembly-CSharp 的原版契约里，故用反射取。
        MethodInfo enable = LoaderMethod(nameof(ModConfigureWindow.OnNormalEnable));
        MethodInfo disable = LoaderMethod(nameof(ModConfigureWindow.OnNormalDisable));
        harmony.Patch(enable,
            prefix: new HarmonyMethod(typeof(ModGuideEntry), nameof(BeforeEnable)),
            postfix: new HarmonyMethod(typeof(ModGuideEntry), nameof(AfterEnable)));
        harmony.Patch(disable, prefix: new HarmonyMethod(typeof(ModGuideEntry), nameof(BeforeDisable)));
        _patched = true;
    }

    private static MethodInfo LoaderMethod(string name)
    {
        return typeof(ModConfigureWindow).GetMethod(name,
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null)
            ?? throw new MissingMethodException(typeof(ModConfigureWindow).FullName, name);
    }

    // 设置窗每次打开都会重建内容；先收掉上一次的按钮，避免叠出两枚。
    private static void BeforeEnable() { DisposeEntry(); }

    private static void AfterEnable(ModConfigureWindow __instance, ModConfig ____config)
    {
        if (!NameModeSettings.Owns(____config)) return;

        Transform grid = FindNamingGrid(__instance);
        if (grid == null)
        {
            // 不是致命错误：设置窗仍能用，只是少了入口。写日志便于反馈时定位 NML 版本差异。
            ModClass.LogWarning("模组介绍按钮未注入：设置窗缺少「命名模式」容器。");
            return;
        }

        DisposeEntry();
        _entry = UiKit.Plate(grid, EntryName,
            UiKit.Localize("cn_mod_guide_entry", "模组介绍"), 0f, 0f,
            EntryWidth, UiPalette.TabHeight,
            delegate { OpenGuide(__instance.transform); }, UiPalette.Text);
        LayoutElement layout = _entry.gameObject.AddComponent<LayoutElement>();
        layout.preferredWidth = EntryWidth;
        layout.preferredHeight = UiPalette.TabHeight;
        // 排在同组页签之后：说明不是设置项，不该占第一行。
        _entry.transform.SetAsLastSibling();
    }

    private static void BeforeDisable() { DisposeEntry(); }

    private static Transform FindNamingGrid(ModConfigureWindow window)
    {
        foreach (Transform child in window.GetComponentsInChildren<Transform>(true))
        {
            if (child.name != "命名模式") continue;
            return child.Find("Grid");
        }
        return null;
    }

    private static void DisposeEntry()
    {
        if (_entry == null) return;
        _entry.gameObject.SetActive(false);
        UnityEngine.Object.Destroy(_entry.gameObject);
        _entry = null;
    }

    // ---------------------------------------------------------------- 打开

    /// <summary>模组目录下的介绍页绝对路径；模组目录取不到时返回 null。</summary>
    internal static string PagePath()
    {
        ModClass mod = ModClass.Instance;
        if (mod == null) return null;
        var declaration = mod.GetDeclaration();
        if (declaration == null || string.IsNullOrEmpty(declaration.FolderPath)) return null;
        return Path.Combine(declaration.FolderPath, PageFolder, PageFile);
    }

    internal static void OpenGuide(Transform anchor)
    {
        if (UiMobile.Touch)
        {
            ModGuideWindow.Open(anchor);
            return;
        }
        string path = null;
        try
        {
            path = PagePath();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                // 最常见的原因是分发包漏了「介绍」目录。把完整路径给出来，玩家能自己找到。
                Explain(anchor, path == null
                    ? UiKit.Localize("cn_mod_guide_no_folder", "未能定位模组目录，无法打开介绍页。")
                    : UiKit.Localize("cn_mod_guide_no_page", "未找到介绍页：") + path + "\n" +
                      UiKit.Localize("cn_mod_guide_no_page_hint", "请检查模组目录下的「" + PageFolder + "」是否完整。"),
                    true);
                return;
            }
            // 不走 Application.OpenURL：file:/// 加百分号编码的中文路径在 Windows Shell 下会静默失败，
            // 无返回值、不抛异常，日志里什么都看不到。改把原生路径交给 ShellExecute，
            // 由 .html 文件关联决定打开程序。不用 using System.Diagnostics：会与 UnityEngine.Debug 撞 CS0104。
            var start = new System.Diagnostics.ProcessStartInfo(path)
            {
                UseShellExecute = true
            };
            System.Diagnostics.Process.Start(start);
            // 系统是否真的弹出了浏览器，代码判断不了；至少把「已请求」与路径留痕，便于区分。
            Debug.Log("[CN_ModGuide] 已请求打开介绍页：" + path);
        }
        catch (Exception error)
        {
            Explain(anchor, UiKit.Localize("cn_mod_guide_open_failed", "打开介绍页失败。"), false);
            if (!string.IsNullOrEmpty(path)) Debug.Log("介绍页路径：" + path);
            Debug.LogException(error);
        }
    }

    internal static bool TryCopy(string value)
    {
        try
        {
            GUIUtility.systemCopyBuffer = value ?? string.Empty;
            return true;
        }
        catch { return false; }
    }

    /// <summary>打开失败或缺页时的 UI 3.4 紧凑石板弹层反馈（UiWindow.OpenModal）。</summary>
    private static void Explain(Transform anchor, string message, bool isMissing)
    {
        UnityEngine.Debug.Log("[CN_Guide] 模组介绍：" + message.Replace("\n", " "));
        UiWindow window = UiWindow.OpenModal(anchor,
            UiKit.Localize("cn_mod_guide_title", "模组介绍"), 520f, 250f, null);
        if (window == null) return;

        float width = window.ContentWidth;
        float footH = UiToolbar.ButtonHeight + 8f;
        float wellH = Mathf.Max(100f, window.ContentHeight - footH - 8f);

        // L-1 内凹提示槽
        GameObject wellGo = new GameObject("cn_mod_guide_well", typeof(RectTransform), typeof(Image));
        wellGo.transform.SetParent(window.Content, false);
        RectTransform wellRect = wellGo.transform as RectTransform;
        UiKit.TopLeft(wellRect, 0f, 4f, width, wellH);
        Image wellImg = wellGo.GetComponent<Image>();
        wellImg.sprite = UiChrome.RecessWell(false);
        wellImg.type = Image.Type.Sliced;
        wellImg.color = Color.white;
        wellImg.raycastTarget = false;

        // 左侧 28×28 镂空朱砂印
        const float sealSize = 28f;
        GameObject sealGo = new GameObject("cn_mod_guide_seal", typeof(RectTransform), typeof(Image));
        sealGo.transform.SetParent(wellRect, false);
        RectTransform sealRect = sealGo.transform as RectTransform;
        UiKit.TopLeft(sealRect, 14f, 14f, sealSize, sealSize);
        Image sealBg = sealGo.GetComponent<Image>();
        sealBg.sprite = UiChrome.RecessWell(true);
        sealBg.type = Image.Type.Sliced;
        sealBg.color = Color.white;
        sealBg.raycastTarget = false;

        GameObject frameGo = new GameObject("cn_mod_guide_seal_frame", typeof(RectTransform), typeof(Image));
        frameGo.transform.SetParent(sealRect, false);
        UiKit.TopLeft(frameGo.transform as RectTransform, 0f, 0f, sealSize, sealSize);
        Image frameImg = frameGo.GetComponent<Image>();
        frameImg.sprite = UiChrome.HollowSealFrame();
        frameImg.type = Image.Type.Sliced;
        frameImg.color = UiPalette.SealInk;
        frameImg.raycastTarget = false;

        Text sealChar = UiKit.TextAt(sealRect, isMissing ? "缺" : "误", 14, TextAnchor.MiddleCenter,
            UiPalette.MartialInk, 0f, 3f, sealSize, 22f, UiFontRole.Title);
        sealChar.supportRichText = false;
        sealChar.raycastTarget = false;

        float textX = 14f + sealSize + 12f;
        float textW = Mathf.Max(80f, width - textX - 14f);
        Text body = UiKit.TextAt(wellRect, message, 14, TextAnchor.UpperLeft,
            UiPalette.SlabInk, textX, 14f, textW, 24f, UiFontRole.Body);
        body.supportRichText = false;
        body.raycastTarget = false;
        ReaderParagraph.Place(body, textX, 14f, textW);

        // 底部右对齐紧凑关闭钮
        UiToolbar.StoneButton closeBtn = UiToolbar.CompactButton(window.Content, "cn_mod_guide_close",
            UiKit.Localize("cn_window_close", "关闭"), 0f, 0f,
            delegate { window.Close(); }, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 13);
        closeBtn.SetPosition(Mathf.Max(0f, width - closeBtn.width), wellH + 10f);

        UiKit.ApplyFont(window.Frame);
    }
}
