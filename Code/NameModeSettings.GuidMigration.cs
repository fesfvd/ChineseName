using System;
using System.Collections.Generic;
using System.IO;
using Chinese_Name.constants;
using NeoModLoader.api;

namespace Chinese_Name;

public static partial class NameModeSettings
{
    internal static void MigrateLegacyConfig(ModConfig config, string configDirectory, string uid)
    {
        string currentPath = Path.Combine(configDirectory, uid + ".config");
        string legacyPath = Path.Combine(configDirectory, ChineseNameLoadGuard.LegacyModUid + ".config");
        if (File.Exists(currentPath) || !File.Exists(legacyPath)) return;

        ModConfig legacy;
        try { legacy = new ModConfig(legacyPath, true); }
        catch (Exception error)
        {
            ModClass.LogWarning("读取旧版宗法制配置失败：" + error.Message);
            return;
        }

        var oldSwitches = ConfigGroup(legacy, "Modset");
        bool copied = false;
        foreach (string group in Groups)
        {
            if (group == "Modset") continue;
            copied |= CopyLegacyConfigGroup(config, legacy, group, oldSwitches);
        }
        copied |= CopyLegacyConfigGroup(config, legacy, DataS.name_style_group, null);
        if (copied) config.Save();
    }

    private static bool CopyLegacyConfigGroup(ModConfig config, ModConfig legacy, string group,
        Dictionary<string, ModConfigItem> oldSwitches)
    {
        var current = ConfigGroup(config, group);
        if (current == null) return false;

        var saved = ConfigGroup(legacy, group);
        bool copied = false;
        foreach (ModConfigItem item in current.Values)
        {
            ModConfigItem previous = null;
            if (saved == null || !saved.TryGetValue(item.Id, out previous))
                oldSwitches?.TryGetValue(item.Id, out previous);
            if (previous == null || previous.Type != item.Type) continue;
            item.SetValue(previous.GetValue(), true);
            copied = true;
        }
        return copied;
    }

    private static Dictionary<string, ModConfigItem> ConfigGroup(ModConfig config, string group)
    {
        try { return config[group]; }
        catch (KeyNotFoundException) { return null; }
    }
}
