using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Chinese_Name.map;
using HarmonyLib;
using NeoModLoader;
using UnityEngine;

namespace Chinese_Name.patches;

internal static class DiplomacyOverhaulBorderCompat
{
    internal const string Owner = "lapis0x0.diplomacy_overhaul";
    private const string ModUid = "lapis0x0_diplomacy_overhaul";
    private const string SupportedVersion = "0.15.0";
    private const string CompatOwner = "yimi.chinesename.diplomacy_overhaul_borders";
    private static bool _yield, _attempted, _warned;
    private static float _probeAt;
    private static readonly MethodInfo ApplyInkMethod =
        ((Func<Color32, IMetaObject, Color32>)ApplyInk).Method;

    internal static bool YieldRendering(MethodInfo redraw)
    {
        if (_attempted) return _yield;
        foreach (var mod in WorldBoxMod.LoadedMods)
        {
            var declaration = mod.GetDeclaration();
            if (!string.Equals(declaration.UID, ModUid, StringComparison.OrdinalIgnoreCase)) continue;
            _yield = true;
            Probe(redraw, declaration.Version);
            return true;
        }
        if (!_yield && Time.unscaledTime >= _probeAt)
        {
            _probeAt = Time.unscaledTime + 1f;
            _yield = Harmony.GetPatchInfo(redraw)?.Owners.Contains(Owner) == true;
            if (_yield) Warn("已注册外交大修补丁，但未找到对应的模组版本");
        }
        return _yield;
    }

    private static void Probe(MethodInfo redraw, string version)
    {
        if (Time.unscaledTime < _probeAt) return;
        _probeAt = Time.unscaledTime + 1f;
        if (version != SupportedVersion)
        {
            _attempted = true;
            Warn("版本 " + version);
            return;
        }
        try
        {
            Patch renderer = Harmony.GetPatchInfo(redraw)?.Prefixes.FirstOrDefault(patch =>
                patch.owner == Owner &&
                patch.PatchMethod.DeclaringType?.FullName == "DiplomacyOverhaul.Borders.Patch_SmoothBorders");
            if (renderer == null)
            {
                Warn("未找到 v0.15.0 平滑边界补丁");
                return;
            }
            _attempted = true;
            Type map = renderer.PatchMethod.DeclaringType.Assembly.GetType("DiplomacyOverhaul.Borders.BorderMap");
            MethodInfo recolor = map?.GetMethod("Recolor", BindingFlags.Static | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            if (recolor == null || recolor.ReturnType != typeof(void))
            {
                Warn("Recolor 签名不匹配");
                return;
            }
            new Harmony(CompatOwner).Patch(recolor, transpiler:
                new HarmonyMethod(typeof(DiplomacyOverhaulBorderCompat), nameof(AdjustPalette)));
        }
        catch (Exception error)
        {
            _attempted = true;
            Warn(error.Message);
        }
    }

    private static void Warn(string reason)
    {
        if (_warned) return;
        _warned = true;
        ModClass.LogWarning("外交大修平滑国境使用其原配色，宗法制保留御匾与玺印：" + reason);
    }

    private static IEnumerable<CodeInstruction> AdjustPalette(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        var code = new List<CodeInstruction>(instructions);
        Type map = __originalMethod.DeclaringType;
        FieldInfo metas = map.GetField("_metas", BindingFlags.Static | BindingFlags.NonPublic);
        FieldInfo fill = map.GetField("_fill", BindingFlags.Static | BindingFlags.NonPublic);
        FieldInfo ink = map.GetField("_ink", BindingFlags.Static | BindingFlags.NonPublic);
        MethodInfo same = map.GetMethod("Same", BindingFlags.Static | BindingFlags.NonPublic, null,
            new[] { typeof(Color32), typeof(Color32) }, null);
        if (metas?.FieldType != typeof(List<IMetaObject>) || fill?.FieldType != typeof(Color32[]) ||
            ink?.FieldType != typeof(Color32[]) || same?.ReturnType != typeof(bool))
        {
            Warn("Recolor 调色类型不匹配");
            return code;
        }
        MethodInfo item = typeof(List<IMetaObject>).GetProperty("Item").GetMethod;
        int metaStore = -1, metaIndex = -1;
        int fillCheck = -1, inkCheck = -1, inkLocal = -1, indexLocal = -1;
        for (int i = 0; i + 4 < code.Count; i++)
        {
            if (code[i].LoadsField(metas) && code[i + 1].IsLdloc() &&
                code[i + 2].Calls(item) && code[i + 3].IsStloc())
            {
                if (metaStore >= 0) return Unsupported(code);
                metaStore = i + 3;
                metaIndex = LocalIndex(code[i + 1]);
            }
            if (!code[i].IsLdloc() || !code[i + 2].IsLdloc() ||
                code[i + 3].opcode != OpCodes.Ldelem || !Equals(code[i + 3].operand, typeof(Color32)) ||
                !code[i + 4].Calls(same)) continue;
            if (code[i + 1].LoadsField(fill))
            {
                if (fillCheck >= 0) return Unsupported(code);
                fillCheck = i;
            }
            if (code[i + 1].LoadsField(ink))
            {
                if (inkCheck >= 0) return Unsupported(code);
                inkCheck = i;
                inkLocal = LocalIndex(code[i]);
                indexLocal = LocalIndex(code[i + 2]);
            }
        }
        if (metaStore < 0 || fillCheck < 0 || inkCheck <= fillCheck || inkCheck - fillCheck > 12 ||
            inkLocal < 0 || indexLocal < 0 || indexLocal != metaIndex || LocalIndex(code[fillCheck + 2]) != indexLocal ||
            LocalIndex(code[metaStore]) < 0 ||
            code[fillCheck].blocks.Count != 0) return Unsupported(code);
        CodeInstruction inkLoad = code[inkCheck];
        var loadInk = new CodeInstruction(inkLoad.opcode, inkLoad.operand);
        loadInk.labels.AddRange(code[fillCheck].labels);
        code[fillCheck].labels.Clear();
        code.InsertRange(fillCheck, new[]
        {
            loadInk,
            LocalInstruction(code[metaStore], false),
            new CodeInstruction(OpCodes.Call, ApplyInkMethod),
            LocalInstruction(inkLoad, true)
        });
        return code;
    }

    private static int LocalIndex(CodeInstruction instruction)
    {
        OpCode op = instruction.opcode;
        if (op == OpCodes.Ldloc_0 || op == OpCodes.Stloc_0) return 0;
        if (op == OpCodes.Ldloc_1 || op == OpCodes.Stloc_1) return 1;
        if (op == OpCodes.Ldloc_2 || op == OpCodes.Stloc_2) return 2;
        if (op == OpCodes.Ldloc_3 || op == OpCodes.Stloc_3) return 3;
        return instruction.operand is LocalVariableInfo local ? local.LocalIndex :
            instruction.operand == null ? -1 : Convert.ToInt32(instruction.operand);
    }

    private static CodeInstruction LocalInstruction(CodeInstruction local, bool store)
    {
        switch (LocalIndex(local))
        {
            case 0: return new CodeInstruction(store ? OpCodes.Stloc_0 : OpCodes.Ldloc_0);
            case 1: return new CodeInstruction(store ? OpCodes.Stloc_1 : OpCodes.Ldloc_1);
            case 2: return new CodeInstruction(store ? OpCodes.Stloc_2 : OpCodes.Ldloc_2);
            case 3: return new CodeInstruction(store ? OpCodes.Stloc_3 : OpCodes.Ldloc_3);
            default: return new CodeInstruction(store ? OpCodes.Stloc : OpCodes.Ldloc, local.operand);
        }
    }

    private static IEnumerable<CodeInstruction> Unsupported(List<CodeInstruction> original)
    {
        Warn("Recolor 最终墨线插点不唯一或结构已变化");
        return original;
    }

    private static Color32 ApplyInk(Color32 ink, IMetaObject meta)
    {
        if (World.world?.getCachedMapMetaAsset() != MetaTypeLibrary.kingdom || !(meta is Kingdom kingdom))
            return ink;
        return ImperialMapStyles.Outline(ImperialMapStyles.Read(kingdom), ink);
    }
}
