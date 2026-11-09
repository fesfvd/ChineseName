using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit;

/// <summary>
/// 字体唯一来源。优先级：模组 <c>AssetBundles/fonts</c> 里的随包字体 → 系统宋体/楷体 → 游戏自带
/// <see cref="LocalizedTextManager.current_font"/>（Noto Sans CJK Bold，黑体）。
///
/// 为什么必须有这一层（2026-11-09 在 Unity 2022.3.60f1 上实测）：
/// 1. 运行期 AddFontResourceEx / AddFontMemResourceEx 注册的 TTF 会被 Unity 静默回退——自造字体名与
///    不存在的假名，字形度量完全一致；也就是说随包 TTF 不注册成 AssetBundle 就等于没带。
/// 2. Font.GetOSInstalledFontNames() 只认机器级（HKLM）安装的字体；用户级 %LOCALAPPDATA% 安装的看不见。
/// 3. 随包字体需在编辑器中打成包含字体数据的 AssetBundle。
///
/// 当前包放在 AssetBundles 根目录（NML 只预载平台子目录），由本类缓存并直接 LoadFromFile。
/// NML 的流式包装在返回前关闭流，实机延迟读取字体时会报 ManagedStream 不可读；不能用于此包。
/// bundle 在就用 bundle，缺了退系统字体，
/// 再缺退游戏字体。任何一步失败都只降级，不抛异常——字体问题不该让整个 UI 打不开。
/// </summary>
internal static class UiFont
{
    private const string BundleFolder = "AssetBundles";
    private const string BundleName = "fonts";

    /// <summary>bundle 内正文资源名（思源宋体 Regular 的文件名）。</summary>
    private const string BodyAsset = "assets/fonts/sourcehanserifsc-regular.ttf";

    /// <summary>bundle 内标题资源名（霞鹜文楷 Medium 的文件名）。</summary>
    private const string TitleAsset = "assets/fonts/lxgwwenkai-medium.ttf";

    /// <summary>系统字体候选：正文优先宋体，标题优先楷体（中文 Windows 自带）。</summary>
    private static readonly string[] OsBodyNames = { "SimSun", "宋体", "NSimSun", "Source Han Serif SC" };
    private static readonly string[] OsTitleNames = { "KaiTi", "楷体", "KaiTi_GB2312", "STKaiti" };

    private static AssetBundle _bundle;
    private static Font _body;
    private static Font _title;
    private static Font _os_body;
    private static Font _os_title;
    private static bool _tried;

    /// <summary>模组加载后主动调一次，让 UI 第一次刷新之前就把字体准备好。</summary>
    internal static void Prime()
    {
        Ensure();
    }

    /// <summary>角色与最终字号无关；缩放不会改变字体家族。</summary>
    internal static Font Get(UiFontRole pRole)
    {
        Ensure();
        return pRole == UiFontRole.Title ? Title : Body;
    }

    /// <summary>正文字体：bundle → 系统宋体 → 游戏字体。</summary>
    internal static Font Body
    {
        get
        {
            Ensure();
            if (_body != null) return _body;
            if (_os_body != null) return _os_body;
            return LocalizedTextManager.current_font;
        }
    }

    /// <summary>标题字体：bundle → 系统楷体 → 正文字体。</summary>
    internal static Font Title
    {
        get
        {
            Ensure();
            if (_title != null) return _title;
            if (_os_title != null) return _os_title;
            return Body;
        }
    }

    internal static void Bind(Text pText, UiFontRole pRole)
    {
        if (pText == null) return;
        UiFontBinding binding = pText.GetComponent<UiFontBinding>();
        if (binding == null) binding = pText.gameObject.AddComponent<UiFontBinding>();
        binding.Role = pRole;
        binding.Apply();
    }

    /// <summary>只恢复本模组显式绑定的文本，不覆盖未接管的原版后代。</summary>
    internal static void Apply(Transform pRoot)
    {
        if (pRoot == null) return;
        foreach (UiFontBinding binding in pRoot.GetComponentsInChildren<UiFontBinding>(true)) binding.Apply();
    }

    private static void Ensure()
    {
        if (_tried) return;

        bool folder_known;
        LoadBundle(out folder_known);
        if (_body == null) _os_body = _os_body ?? OsFont(OsBodyNames);
        if (_title == null) _os_title = _os_title ?? OsFont(OsTitleNames);

        // 模组目录拿不到（声明还没就绪）时不算试完，下一次取字体再试，避免永久退回黑体。
        _tried = folder_known;
    }

    private static void LoadBundle(out bool pFolderKnown)
    {
        pFolderKnown = false;
        try
        {
            string folder = ModFolder();
            if (string.IsNullOrEmpty(folder)) return;
            pFolderKnown = true;

            string path = Path.Combine(Path.Combine(folder, BundleFolder), BundleName);
            if (!File.Exists(path)) return;

            _bundle = AssetBundle.LoadFromFile(path);
            if (_bundle == null) return;

            _body = _bundle.LoadAsset<Font>(BodyAsset);
            _title = _bundle.LoadAsset<Font>(TitleAsset);

            if (_body == null && _title == null)
            {
                Debug.LogWarning("[ChineseName] UiFont: bundle 里没有找到字体资源，回退系统字体。");
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[ChineseName] UiFont: 加载字体 bundle 失败，回退系统字体。" + e.Message);
        }
    }

    /// <summary>模组目录：NML 用 Roslyn 内存编译，Assembly.Location 为空，只能从声明里取。</summary>
    private static string ModFolder()
    {
        try
        {
            ModClass mod = ModClass.Instance;
            if (mod == null) return null;
            var declare = mod.GetDeclaration();
            return declare == null ? null : declare.FolderPath;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>系统字体里确实存在才用；不存在返回 null，交给下一档回退。</summary>
    private static Font OsFont(string[] pNames)
    {
        try
        {
            string[] installed = Font.GetOSInstalledFontNames();
            if (installed == null) return null;

            for (int i = 0; i < pNames.Length; i++)
            {
                for (int j = 0; j < installed.Length; j++)
                {
                    if (!string.Equals(installed[j], pNames[i], StringComparison.OrdinalIgnoreCase)) continue;

                    Font font = Font.CreateDynamicFontFromOSFont(pNames[i], UiPalette.BodySize * 2);
                    if (font != null) return font;
                }
            }
        }
        catch
        {
            // 取系统字体失败不是错误，回退游戏字体即可。
        }

        return null;
    }
}
