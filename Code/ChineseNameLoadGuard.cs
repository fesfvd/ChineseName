using System;
using HarmonyLib;
using NeoModLoader.api;
using NeoModLoader.services;

namespace Chinese_Name;

internal static class ChineseNameLoadGuard
{
    internal const string LegacyModUid = "一米_中文名";
    private const string OriginalModUid = "CHINESENAME";
    private static string _ownUid;

    internal static void Install()
    {
        if (ModCompileLoadService.IsModLoaded(OriginalModUid) || ModCompileLoadService.IsModLoaded(LegacyModUid))
        {
            const string reason = "中文名或旧版宗法制已先加载。请在 NML 停用冲突模组，重启游戏后再使用宗法制。";
            ModClass.Instance.GetDeclaration().FailReason.AppendLine(reason);
            throw new InvalidOperationException(reason);
        }

        _ownUid = ModClass.Instance.GetDeclaration().UID;
        var harmony = new Harmony(typeof(ChineseNameLoadGuard).FullName);
        // 两版 NML 的冷启动和游戏内启用最终都调用 LoadMod。
        Action<ModDeclare> load = ModCompileLoadService.LoadMod;
        harmony.Patch(load.Method, prefix: new HarmonyMethod(typeof(ChineseNameLoadGuard), nameof(AllowLoad)));
        // 在游戏内启用时提前拒绝，避免加载冲突模组的资源。
        Func<ModDeclare, bool> loadAtRuntime = ModCompileLoadService.TryCompileAndLoadModAtRuntime;
        harmony.Patch(loadAtRuntime.Method, prefix: new HarmonyMethod(typeof(ChineseNameLoadGuard), nameof(BeforeRuntimeLoad)));
    }

    private static bool BeforeRuntimeLoad(ModDeclare __0, ref bool __result)
    {
        if (AllowLoad(__0)) return true;
        __result = false;
        return false;
    }

    private static bool AllowLoad(ModDeclare __0)
    {
        if (__0.UID != OriginalModUid && __0.UID != LegacyModUid) return true;
        if (!ModCompileLoadService.IsModLoaded(_ownUid)) return true;

        const string reason = "宗法制正在运行，已跳过冲突模组。若要切换，请在 NML 停用宗法制后重启游戏。";
        __0.FailReason.Clear();
        __0.FailReason.AppendLine(reason);
        ModClass.LogWarning($"{__0.Name} ({__0.UID})：{reason}");
        return false;
    }
}
