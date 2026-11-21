using System;
using Chinese_Name.constants;
using NeoModLoader.api;

namespace Chinese_Name;

public static class NameModeSettings
{
    private const string SchemaVersion = "1";
    private static readonly string[] Races = { "human", "elf", "orc", "dwarf" };
    private static readonly string[] Keys =
    {
        DataS.name_style_human, DataS.name_style_elf, DataS.name_style_orc, DataS.name_style_dwarf
    };
    private static readonly string[] Groups = { "命名模式", "词库风格", "编年与史官", "Modset" };
    private static readonly string[] Styles = { "realistic", "realistic", "realistic", "realistic" };
    private static ModConfig _config;

    /// <summary>仅供缓存失效使用；持久迁移版本在 DataS.name_style_schema。</summary>
    public static int Version { get; private set; }

    public static void Initialize()
    {
        Initialize(ModClass.Instance.GetConfig());
    }

    /// <summary>NML 已合并默认 schema 后、命名 catalog 加载前调用；不触发运行适配器。</summary>
    public static void Initialize(ModConfig config)
    {
        if (config == null) throw new ArgumentNullException(nameof(config));
        _config = config;
        bool changed = false;
        bool migrated = false;
        ModConfigItem schema = Find(DataS.name_style_group, DataS.name_style_schema);
        bool needsMigration = schema == null || schema.TextVal != SchemaVersion;
        bool western = ReadSwitch(DataS.name_legacy_human, false);
        bool assimilation = ReadSwitch(DataS.name_legacy_assimilation, false);
        bool realistic = ReadSwitch(DataS.name_legacy_realistic, true);
        for (int i = 0; i < Races.Length; i++)
        {
            ModConfigItem item = Find(DataS.name_style_group, Keys[i]);
            string value = item == null ? null : item.TextVal;
            if (!IsValid(Races[i], value))
            {
                // 只有未迁移的空哨兵读取旧值；已迁移后的非法值回到本族默认。
                value = needsMigration && string.IsNullOrEmpty(value)
                    ? (i == 0 ? (western ? "fantasy" : realistic ? "realistic" : "oriental_fantasy")
                              : assimilation ? "sinicized" : realistic ? "realistic" : "fantasy")
                    : "realistic";
                Store(Keys[i], value);
                migrated = true;
            }
            changed |= Styles[i] != value;
            Styles[i] = value;
        }
        if (needsMigration)
        {
            Store(DataS.name_style_schema, SchemaVersion);
            migrated = true;
        }
        LineageRules.CHRONICLE_TAKEOVER = ReadSwitch(DataS.chronicle_takeover_config, true);
        LineageRules.REALISTIC_LIFESPAN = ReadSwitch(DataS.realistic_lifespan_config, true);
        if (migrated) _config.Save();
        if (changed) Version++;
    }

    public static string GetStyle(string race)
    {
        int index = Array.IndexOf(Races, race);
        return index < 0 ? null : Styles[index];
    }

    public static void SetStyle(string race, string style)
    {
        int index = Array.IndexOf(Races, race);
        if (index < 0) throw new ArgumentException("Unknown naming race", nameof(race));
        if (!IsValid(race, style)) throw new ArgumentException("Invalid style for naming race", nameof(style));
        if (_config == null) throw new InvalidOperationException("NameModeSettings is not initialized");
        if (Styles[index] == style) return;
        string previous = Styles[index];
        Store(Keys[index], style);
        try { _config.Save(); }
        catch
        {
            Store(Keys[index], previous);
            throw;
        }
        Styles[index] = style;
        Version++;
        NameStyleRuntime.ApplySettings();
    }

    internal static bool Owns(ModConfig config) { return ReferenceEquals(_config, config); }

    private static bool IsValid(string race, string style)
    {
        return style == "realistic" || style == "fantasy" ||
               style == (race == "human" ? "oriental_fantasy" : "sinicized");
    }

    private static ModConfigItem Find(string group, string id)
    {
        try
        {
            ModConfigItem item;
            return _config[group].TryGetValue(id, out item) ? item : null;
        }
        catch (System.Collections.Generic.KeyNotFoundException) { return null; }
    }

    private static void Store(string key, string value)
    {
        ModConfigItem item = Find(DataS.name_style_group, key);
        // 建项只用六参重载：pSkipCallback 是 NML 1.2.1 才加的第七参，写成命名参数后旧装载器
        // （1.2.0.1）整包编译失败 CS1739，模组在旧版上直接不加载。回调传 null 即静默，语义不变。
        if (item == null)
            _config.AddConfigItem(DataS.name_style_group, key, ConfigItemType.TEXT, value, null, null);
        else
            item.SetValue(value, true);
    }

    private static bool ReadSwitch(string id, bool fallback)
    {
        foreach (string group in Groups)
        {
            ModConfigItem item = Find(group, id);
            if (item != null) return item.BoolVal;
        }
        return fallback;
    }

    // 保留旧配置回调签名；NML 在 OnModLoad 前 ApplyCallbacks，旧值只由显式迁移读取。
    public static void SetHumanWestern(bool value) { }
    public static void SetOtherSpeciesAssimilation(bool value) { }
    public static void SetRealisticWordLibraries(bool value) { }

    public static void SetChronicleTakeover(bool value)
    {
        LineageRules.CHRONICLE_TAKEOVER = value;
    }

    /// <summary>真实寿命开关：切换后当前世界的亚种立刻重算，不用重开存档。</summary>
    public static void SetRealisticLifespan(bool value)
    {
        LineageRules.REALISTIC_LIFESPAN = value;
        RealisticLifespanPatch.Refresh();
    }
}
