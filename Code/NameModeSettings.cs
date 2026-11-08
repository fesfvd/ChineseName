using Chinese_Name.constants;
using NeoModLoader.api;

namespace Chinese_Name;

public static class NameModeSettings
{
    internal static bool HumanWestern { get; private set; }
    internal static bool OtherSpeciesAssimilation { get; private set; }
    internal static bool RealisticWordLibraries { get; private set; }

    internal static void Initialize(ModConfig config)
    {
        if (config == null) return;
        HumanWestern = ReadSwitch(config, "name_mode.human_western", false);
        OtherSpeciesAssimilation = ReadSwitch(config, "name_mode.other_species_assimilation", false);
        RealisticWordLibraries = ReadSwitch(config, "name_mode.word_style_realistic", true);
        LineageRules.CHRONICLE_TAKEOVER = ReadSwitch(config, "chronicle.takeover", true);
        ApplyWordStyle();
    }

    public static void SetHumanWestern(bool value)
    {
        HumanWestern = value;
        ApplyProfile();
    }

    public static void SetOtherSpeciesAssimilation(bool value)
    {
        OtherSpeciesAssimilation = value;
        ApplyProfile();
    }

    public static void SetRealisticWordLibraries(bool value)
    {
        RealisticWordLibraries = value;
        ApplyWordStyle();
    }

    /// <summary>
    /// 历史播报文言开关。只影响显示：新播报与重开历史窗时走 ChronicleFeed.Render；
    /// 已经显示过的旧行不会回头改写（HistoryHud 重排旧播报时仍按原版文本）。
    /// </summary>
    public static void SetChronicleTakeover(bool value)
    {
        LineageRules.CHRONICLE_TAKEOVER = value;
    }

    private static void ApplyProfile()
    {
        CN_NameGeneratorLibrary.Instance.ApplyProfile(HumanWestern, OtherSpeciesAssimilation);
    }

    /// <summary>写实开关只影响取词层，不需要重载生成器；切换后新生成的名称立刻换词表。</summary>
    private static void ApplyWordStyle()
    {
        WordLibraryManager.SetStyleTag(RealisticWordLibraries ? WordLibraryManager.StyleRealistic : WordLibraryManager.StyleBase);
    }

    /// <summary>设置面板的分组名即 default_config.json 的顶层键；读取时按序探测，兼容旧版单一 "Modset" 分组。</summary>
    private static readonly string[] SwitchGroupNames = { "命名模式", "词库风格", "编年与史官", "Modset" };

    /// <summary>读取开关；旧存档/旧配置文件里没有该项时用代码默认值，不让缺键变成异常。</summary>
    private static bool ReadSwitch(ModConfig pConfig, string pId, bool pDefault)
    {
        foreach (string groupName in SwitchGroupNames)
        {
            try
            {
                return pConfig[groupName][pId].BoolVal;
            }
            catch (System.Exception)
            {
                // 分组不存在或该分组里没有这一项，继续探测下一个分组。
            }
        }

        return pDefault;
    }
}
