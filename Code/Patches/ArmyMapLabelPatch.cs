using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

public class ArmyMapLabelPatch : IPatch
{
    private const int MaxCustomNameLength = 8;
    private static bool _positionFallbackLogged;
    private static readonly ConditionalWeakTable<TextMesh, LabelStyle> Styles = new();
    private static readonly Func<MapBox, Camera> WorldCamera =
        AccessTools.MethodDelegate<Func<MapBox, Camera>>(AccessTools.PropertyGetter(typeof(MapBox), "camera"));
    private static readonly AccessTools.FieldRef<MapBox, QualityChanger> WorldQuality =
        AccessTools.FieldRefAccess<MapBox, QualityChanger>(AccessTools.Field(typeof(MapBox), "quality_changer"));

    public void Initialize()
    {
        var harmony = new Harmony(nameof(ArmyMapLabelPatch));
        var target = AccessTools.Method(typeof(QuantumSpriteLibrary), "drawArmies");
        if (Harmony.GetPatchInfo(target)?.Owners.Contains(harmony.Id) == true) return;
        harmony.Patch(target, transpiler: new HarmonyMethod(typeof(ArmyMapLabelPatch), nameof(UseArmyLabel)));
    }

    private static IEnumerable<CodeInstruction> UseArmyLabel(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        UseArmyPosition(code);
        MethodInfo countUnits = typeof(MetaObject<ArmyData>).GetMethod(nameof(Army.countUnits));
        MethodInfo setText = AccessTools.PropertySetter(typeof(TextMesh), nameof(TextMesh.text));
        MethodInfo formatCount = typeof(int).GetMethod(nameof(int.ToString), Type.EmptyTypes);
        int count = code.FindIndex(i => i.Calls(countUnits));
        int write = code.FindIndex(i => i.Calls(setText));
        if (count < 1 || write != count + 8 || !code[count - 1].IsLdloc() ||
            !(code[count + 1].opcode == OpCodes.Stloc || code[count + 1].opcode == OpCodes.Stloc_S) ||
            !(code[count + 2].opcode == OpCodes.Ldloca || code[count + 2].opcode == OpCodes.Ldloca_S) ||
            !Equals(code[count + 1].operand, code[count + 2].operand) ||
            !code[count + 3].Calls(formatCount) || code[count + 4].opcode != OpCodes.Dup ||
            !(code[count + 5].opcode == OpCodes.Brtrue || code[count + 5].opcode == OpCodes.Brtrue_S) ||
            code[write].labels.Count != 1 ||
            !Equals(code[count + 5].operand, code[write].labels[0]) ||
            code[count + 6].opcode != OpCodes.Pop || code[count + 7].opcode != OpCodes.Ldstr ||
            !Equals(code[count + 7].operand, string.Empty) ||
            code.FindLastIndex(i => i.Calls(countUnits)) != count ||
            code.FindLastIndex(i => i.Calls(setText)) != write)
        {
            ModClass.LogWarning("军旗标签：找不到原版军队人数的写入位置，继续显示原版人数。");
            if (count >= 0 && write > count && write - count <= 16)
                ModClass.LogWarning(string.Join(" | ", code.GetRange(count, write - count + 1)));
            return code;
        }

        // 保留原版统计出来的整数，替换紧随其后的格式化、空串兜底和写入。
        for (int i = count + 1; i <= write; i++)
        {
            if (code[i].blocks.Count == 0 && (i == write || code[i].labels.Count == 0)) continue;
            ModClass.LogWarning("军旗标签：原版人数格式化包含其他控制流，继续显示原版人数。");
            return code;
        }
        var army = new CodeInstruction(code[count - 1].opcode, code[count - 1].operand);
        code.RemoveRange(count + 1, write - count);
        code.Insert(count + 1, army);
        code.Insert(count + 2, CodeInstruction.Call(typeof(ArmyMapLabelPatch), nameof(SetArmyLabel)));
        ModClass.LogInfo("军旗标签：已接入原版军队人数绘制。");
        return code;
    }

    private static void UseArmyPosition(List<CodeInstruction> code)
    {
        MethodInfo hasCaptain = AccessTools.Method(typeof(Army), nameof(Army.hasCaptain));
        MethodInfo getCaptain = AccessTools.Method(typeof(Army), nameof(Army.getCaptain));
        MethodInfo isInMagnet = AccessTools.Method(typeof(Actor), "isInMagnet");
        FieldInfo position = AccessTools.Field(typeof(BaseSimObject), nameof(BaseSimObject.current_position));
        int guard = code.FindIndex(i => i.Calls(hasCaptain));
        int positionRead = code.FindIndex(i => i.LoadsField(position));
        if (guard < 1 || guard + 7 >= code.Count || positionRead <= guard + 7 ||
            code.FindLastIndex(i => i.Calls(hasCaptain)) != guard ||
            code.FindLastIndex(i => i.Calls(getCaptain)) != guard + 3 ||
            code.FindLastIndex(i => i.LoadsField(position)) != positionRead ||
            !code[guard - 1].IsLdloc() || code[guard + 2].opcode != code[guard - 1].opcode ||
            !Equals(code[guard + 2].operand, code[guard - 1].operand) ||
            (code[guard + 1].opcode != OpCodes.Brfalse && code[guard + 1].opcode != OpCodes.Brfalse_S) ||
            code[guard + 1].operand is not Label skipLabel ||
            !code[guard + 3].Calls(getCaptain) || !LoadsStoredLocal(code[guard + 4], code[guard + 5]) ||
            !code[guard + 6].Calls(isInMagnet) ||
            (code[guard + 7].opcode != OpCodes.Brtrue && code[guard + 7].opcode != OpCodes.Brtrue_S) ||
            code[guard + 7].operand is not Label magnetSkipLabel ||
            !LoadsStoredLocal(code[guard + 4], code[positionRead - 1]) ||
            code.FindIndex(instruction => instruction.labels.Contains(skipLabel) &&
                instruction.labels.Contains(magnetSkipLabel)) <= positionRead)
        {
            LogPositionFallback();
            return;
        }
        for (int i = guard; i <= guard + 4; i++)
        {
            if (code[i].labels.Count == 0 && code[i].blocks.Count == 0) continue;
            LogPositionFallback();
            return;
        }

        CodeInstruction skip = code[guard + 1];
        CodeInstruction storeAnchor = code[guard + 4];
        // 原版继续使用同一人物局部变量。空位置由原来的分支跳到下一支军团。
        code[guard] = CodeInstruction.Call(typeof(ArmyPositionService), nameof(ArmyPositionService.Resolve));
        code[guard + 1] = new CodeInstruction(OpCodes.Dup);
        code[guard + 2] = storeAnchor;
        code[guard + 3] = skip;
        code[guard + 4] = new CodeInstruction(OpCodes.Nop);
        ModClass.LogInfo("军旗位置：军旗已接入军团当前位置。");
    }

    private static void LogPositionFallback()
    {
        if (_positionFallbackLogged) return;
        _positionFallbackLogged = true;
        ModClass.LogWarning("军旗位置：原版都尉绘制指令不匹配，沿用原版位置。");
    }

    private static bool LoadsStoredLocal(CodeInstruction store, CodeInstruction load) =>
        (store.opcode == OpCodes.Stloc_0 && load.opcode == OpCodes.Ldloc_0) ||
        (store.opcode == OpCodes.Stloc_1 && load.opcode == OpCodes.Ldloc_1) ||
        (store.opcode == OpCodes.Stloc_2 && load.opcode == OpCodes.Ldloc_2) ||
        (store.opcode == OpCodes.Stloc_3 && load.opcode == OpCodes.Ldloc_3) ||
        ((store.opcode == OpCodes.Stloc || store.opcode == OpCodes.Stloc_S) &&
         (load.opcode == OpCodes.Ldloc || load.opcode == OpCodes.Ldloc_S) &&
         Equals(store.operand, load.operand));

    private static void SetArmyLabel(TextMesh text, int count, Army army)
    {
        var data = army.data;
        string name;
        if (data.custom_name) name = army.name;
        else data.get(DataS.army_designation, out name);

        LabelStyle style = Styles.GetValue(text, mesh => new LabelStyle(mesh));
        style.Apply(text, name, data.custom_name, count);
    }

    private sealed class LabelStyle
    {
        private readonly Font _originalFont;
        private readonly Renderer _renderer;
        private readonly Material _originalMaterial;
        private readonly float _baseCharacterSize;
        private float _lastCharacterSize;
        private string _name;
        private bool _custom;
        private string _label;
        private Font _font;
        private int? _lastCount;

        internal LabelStyle(TextMesh text)
        {
            _originalFont = text.font;
            _renderer = text.GetComponent<Renderer>();
            _originalMaterial = _renderer.sharedMaterial;
            _font = _originalFont;
            // 提高字形采样，同时抵消采样字号增加带来的世界坐标尺寸变化。
            _baseCharacterSize = text.characterSize * UiPalette.ArmyMapLabelScale / UiPalette.ArmyMapLabelGlyphOversampling;
            text.fontSize = UiPalette.ArmyMapLabelGlyphSize;
            text.richText = false;
        }

        internal void Apply(TextMesh text, string name, bool custom, int count)
        {
            MapBox world = World.world;
            float nearZoom = WorldQuality(world).getZoomRateBoundLow() * UiPalette.ArmyMapLabelNearZoomRatio;
            // 正交投影里，近景按镜头尺寸同比缩小字形，屏幕上就保持相同大小。
            float characterSize = _baseCharacterSize * Mathf.Min(1f, WorldCamera(world).orthographicSize / nearZoom);
            if (characterSize != _lastCharacterSize)
            {
                text.characterSize = characterSize;
                _lastCharacterSize = characterSize;
            }

            // 原版会循环复用同一块文字。军名变化时同时更新字体，缺番号时恢复原版人数样式。
            bool nameChanged = name != _name || custom != _custom;
            if (!nameChanged && _lastCount == count) return;

            if (nameChanged)
            {
                _name = name;
                _custom = custom;
                _label = custom ? ShortenCustomName(name) : name;
                _font = _originalFont;
                if (!string.IsNullOrWhiteSpace(_label))
                {
                    foreach (char character in _label)
                    {
                        if (_originalFont != null && _originalFont.HasCharacter(character)) continue;
                        _font = LocalizedTextManager.instance.simplified_chinese_font ?? _originalFont;
                        break;
                    }
                }
            }

            if (text.font != _font)
            {
                text.font = _font;
                _renderer.sharedMaterial = _font == _originalFont ? _originalMaterial : _font.material;
            }
            string countText = count.ToString();
            text.text = string.IsNullOrWhiteSpace(_label) ? countText : string.Concat(_label, " ", countText);
            _lastCount = count;
        }
    }

    private static string ShortenCustomName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        string singleLine = name.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ')
            .Replace('\u2028', ' ').Replace('\u2029', ' ').Trim();
        var characters = StringInfo.GetTextElementEnumerator(singleLine);
        int ellipsisPosition = 0;
        for (int i = 0; characters.MoveNext(); i++)
        {
            if (i == MaxCustomNameLength - 1) ellipsisPosition = characters.ElementIndex;
            if (i == MaxCustomNameLength) return singleLine.Substring(0, ellipsisPosition).TrimEnd() + "…";
        }
        return singleLine;
    }
}
