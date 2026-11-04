using NeoModLoader.api;

namespace Chinese_Name;

public static class NameModeSettings
{
    internal static bool HumanWestern { get; private set; }
    internal static bool OtherSpeciesAssimilation { get; private set; }

    internal static void Initialize(ModConfig config)
    {
        if (config == null) return;
        HumanWestern = config["Modset"]["name_mode.human_western"].BoolVal;
        OtherSpeciesAssimilation = config["Modset"]["name_mode.other_species_assimilation"].BoolVal;
    }

    public static void SetHumanWestern(bool value)
    {
        HumanWestern = value;
        CN_NameGeneratorLibrary.Instance.ApplyProfile(HumanWestern, OtherSpeciesAssimilation);
    }

    public static void SetOtherSpeciesAssimilation(bool value)
    {
        OtherSpeciesAssimilation = value;
        CN_NameGeneratorLibrary.Instance.ApplyProfile(HumanWestern, OtherSpeciesAssimilation);
    }
}
