using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using ai.behaviours;
using HarmonyLib;
using NeoModLoader;
using UnityEngine;

namespace Chinese_Name.lineage;

/// <summary>只读探测军事控制写入者；不修改其他模组的开关、命令或补丁。</summary>
internal static class MilitaryAiCompat
{
    private const string DiplomacyUid = "lapis0x0_diplomacy_overhaul";
    private const string DiplomacyOwner = "lapis0x0.diplomacy_overhaul";
    private const string SupportedVersion = "0.15.0";
    private static readonly Assembly OwnAssembly = typeof(MilitaryAiCompat).Assembly;
    private static readonly Assembly GameAssembly = typeof(Actor).Assembly;
    private static readonly Seam[] Seams =
    {
        new Seam(typeof(CityBehCheckArmy), "execute", true),
        new Seam(typeof(Army), "getRandomActorForCaptain", true),
        new Seam(typeof(Army), "getNearbyUnitForCaptain", true),
        new Seam(typeof(CityBehCheckAttackZone), "execute"),
        new Seam(typeof(BehCityActorCheckAttack), "execute"),
        new Seam(typeof(BehFindTileNearbyGroupLeader), "execute"),
        new Seam(typeof(BehFindRandomTile), "execute"),
        new Seam(typeof(BehVerifierAttackZone), "execute"),
        new Seam(typeof(City), "isOkToSendArmy"),
        new Seam(typeof(Actor), "isAbleToSkipPriorityLevels"),
        new Seam(typeof(BatchActors), "b4_checkTaskVerifier"),
        new Seam(typeof(BatchActors), "b6_0_updateDecision"),
        new Seam(typeof(BatchActors), "b6_updateAI")
    };
    private static Support _support = Pending();
    private static float _nextProbeAt;

    internal static string Owner => Volatile.Read(ref _support).Owner;
    internal static string Reason => Volatile.Read(ref _support).Reason;
    internal static bool CanChooseOfficers => Volatile.Read(ref _support).Officers;

    internal static bool CanControlMovement(out string reason)
    {
        Support support = Volatile.Read(ref _support);
        reason = support.Reason;
        return support.Movement;
    }

    /// <summary>由初始化或主线程串行调度调用，单位行为只读取发布结果。</summary>
    internal static void Refresh(bool force = false)
    {
        float now = Time.unscaledTime;
        if (!force && now < _nextProbeAt) return;
        _nextProbeAt = now + 1f;
        try { Volatile.Write(ref _support, Probe()); }
        catch (Exception error)
        {
            Volatile.Write(ref _support, new Support("Unsupported",
                "军事控制探测失败：" + error.GetType().Name, false, false));
        }
    }

    internal static void Reset()
    {
        _nextProbeAt = 0f;
        Volatile.Write(ref _support, Pending());
    }

    private static Support Pending() =>
        new Support("Unsupported", "尚未完成军事控制探测", false, false);

    private static Support Probe()
    {
        Assembly diplomacyAssembly = null;
        string version = null;
        bool diplomacyLoaded = false;
        foreach (var mod in WorldBoxMod.LoadedMods)
        {
            var declaration = mod.GetDeclaration();
            if (!string.Equals(declaration.UID, DiplomacyUid, StringComparison.OrdinalIgnoreCase)) continue;
            diplomacyLoaded = true;
            version = declaration.Version;
            diplomacyAssembly = mod.GetType().Assembly;
            break;
        }

        bool officers = true;
        string conflict = null;
        foreach (Seam seam in Seams)
        {
            if (seam.Method == null)
                return new Support("Unsupported", "军事控制入口缺失：" + seam.Name, false, false);
            Patches info = Harmony.GetPatchInfo(seam.Method);
            if (info == null) continue;
            Patch writer = ForeignWriter(info.Prefixes) ?? ForeignWriter(info.Transpilers);
            // 已核实外交大修也在后置修改出兵、驻扎与任务结果。
            writer = writer ?? DiplomacyPatch(info.Postfixes);
            if (writer == null) continue;
            if (seam.Officers) officers = false;
            if (conflict == null) conflict = seam.Name + " / " + writer.owner;
            if (IsDiplomacy(writer))
                diplomacyAssembly = writer.PatchMethod.DeclaringType.Assembly;
        }

        if (AssetManager.decisions_library == null)
            return new Support("Unsupported", "军事决策资源尚未就绪", false, officers);
        DecisionAsset follow = AssetManager.decisions_library.get("warrior_army_follow_leader");
        if (follow?.action_check_launch == null)
            return new Support("Unsupported", "军团跟随决策尚未就绪", false, officers);
        foreach (Delegate callback in follow.action_check_launch.GetInvocationList())
        {
            Assembly assembly = callback.Method.DeclaringType?.Assembly;
            if (assembly == OwnAssembly || assembly == GameAssembly) continue;
            if (conflict == null) conflict = "军团跟随决策委托 / " + callback.Method.DeclaringType?.FullName;
            if (callback.Method.DeclaringType?.Namespace == "DiplomacyOverhaul")
                diplomacyAssembly = assembly;
        }

        Type military = diplomacyAssembly?.GetType("DiplomacyOverhaul.Military", false);
        if (diplomacyLoaded || military != null)
        {
            if (diplomacyLoaded && version != SupportedVersion)
                return new Support("Unsupported", "外交大修军事版本未支持：" + version, false, false);
            PropertyInfo enabled = military?.GetProperty("On", BindingFlags.Public | BindingFlags.Static);
            if (enabled == null || enabled.PropertyType != typeof(bool))
                return new Support("Unsupported", "无法确认外交大修军事开关状态", false, false);
            if ((bool)enabled.GetValue(null, null))
                return new Support("External", "外交大修拥有军事控制", false, false);
            if (conflict != null)
                return new Support("Unsupported", "外交大修已关闭，仍有军事控制挂接：" + conflict, false, officers);
        }

        if (conflict != null)
            return new Support("Unsupported", "检测到外部军事控制：" + conflict, false, officers);
        return new Support("ChineseName", "未检测到外部军事控制写入", true, true);
    }

    private static Patch ForeignWriter(IEnumerable<Patch> patches)
    {
        foreach (Patch patch in patches)
            if (patch.PatchMethod.DeclaringType?.Assembly != OwnAssembly) return patch;
        return null;
    }

    private static Patch DiplomacyPatch(IEnumerable<Patch> patches)
    {
        foreach (Patch patch in patches)
            if (IsDiplomacy(patch)) return patch;
        return null;
    }

    private static bool IsDiplomacy(Patch patch) =>
        patch.owner == DiplomacyOwner || patch.PatchMethod.DeclaringType?.Namespace == "DiplomacyOverhaul";

    private sealed class Support
    {
        internal readonly string Owner;
        internal readonly string Reason;
        internal readonly bool Movement;
        internal readonly bool Officers;

        internal Support(string owner, string reason, bool movement, bool officers)
        {
            Owner = owner;
            Reason = reason;
            Movement = movement;
            Officers = officers;
        }
    }

    private readonly struct Seam
    {
        internal readonly MethodInfo Method;
        internal readonly string Name;
        internal readonly bool Officers;

        internal Seam(Type type, string name, bool officers = false)
        {
            Method = AccessTools.Method(type, name);
            Name = type.Name + "." + name;
            Officers = officers;
        }
    }
}
