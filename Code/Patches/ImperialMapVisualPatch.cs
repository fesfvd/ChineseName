using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui;
using Chinese_Name.ui.kit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.patches;

/// <summary>
/// 帝制地图显影挂接（金边国境 + 地图御匾名牌）。
///
/// 规则与性能约束：
/// - 全部受总开关（经 <see cref="ImperialEdictBanner.VisualsEnabled"/> 读取）控制；
/// - 仅在王国图层把帝国疆域外边界描为帝王暖金（失鼎转暗铜），原版国色填充完全保留；
/// - 严禁每帧脏重绘，只在订阅的地图状态/开关变更事件里安全调用一次 <c>dirtyAndClear()</c>；
/// - 热路径只调 O(1) 零分配 <see cref="WorldBriefingReport.TryGetEmpireVisualState"/>；
/// - <see cref="NameplateText"/> 对象池复用前必定完整复位背景色、缩放缓存与特殊图标激活状态；
/// - 所有原版 private / internal 成员一律通过缓存的 <see cref="AccessTools"/> 访问。
/// </summary>
public sealed class ImperialMapVisualPatch : IPatch
{
    private const float EmpirePlateScaleMultiplier = 1.15f;
    private const int EmpirePriorityPopulationFloor = 1000000;

    private static bool _patched;
    private static bool _eventsSubscribed;

    // 绘制上下文（单线程主渲染循环，Finalizer 兜底清零）
    private static bool _drawEmpireBorder;
    private static bool _drawEmpireLostMandate;

    // 帝王暖金与失鼎暗铜（边框与御匾色均与 UiPalette 同源）
    private static readonly Color32 EmpireBorderGold = new Color32(246, 202, 74, 255);
    private static readonly Color32 EmpireBorderBronze = new Color32(166, 120, 68, 255);
    private static readonly Color EmpirePlateBgGold = new Color(0.86f, 0.72f, 0.44f, 1f);
    private static readonly Color EmpirePlateBgBronze = new Color(0.70f, 0.56f, 0.42f, 1f);
    private static readonly Color EmpirePlateTextGold = UiPalette.Gold;
    private static readonly Color EmpirePlateTextBronze = UiPalette.BronzeHi;

    // 缓存原版 NameplateText 非 public 字段（禁止直接访问）
    private static FieldInfo _fIconSpecial;
    private static FieldInfo _fShowIconSpecial;
    private static FieldInfo _fBackgroundImage;
    private static FieldInfo _fTextName;
    private static FieldInfo _fLastScale;
    private static FieldInfo _fActiveCheckDirty;
    private static FieldInfo _fPriorityCapital;
    private static FieldInfo _fPriorityPopulation;

    // 记录曾套用过帝制御匾样式的对象池实例 ID，复用前无条件复位防串味
    private static readonly HashSet<int> _styledPlateIds = new HashSet<int>();

    private static Sprite _emperorSprite;
    private static Sprite _lostMandateSprite;

    public void Initialize()
    {
        ImperialEdictBanner.EnsureSubscribed();
        SubscribeEvents();
        ApplyHarmonyPatches();
    }

    private static void SubscribeEvents()
    {
        if (_eventsSubscribed) return;
        _eventsSubscribed = true;
        ImperialCeremonyEvents.OnMapVisualDirty += RequestZoneRedraw;
        ImperialCeremonyEvents.OnVisualsEnabledChanged += OnVisualsEnabledChanged;
        ImperialCeremonyEvents.OnWorldReset += OnWorldReset;
    }

    private static void ApplyHarmonyPatches()
    {
        if (_patched) return;
        _patched = true;

        _fIconSpecial = AccessTools.Field(typeof(NameplateText), "_icon_special");
        _fShowIconSpecial = AccessTools.Field(typeof(NameplateText), "_show_icon_special");
        _fBackgroundImage = AccessTools.Field(typeof(NameplateText), "_background_image");
        _fTextName = AccessTools.Field(typeof(NameplateText), "_text_name");
        _fLastScale = AccessTools.Field(typeof(NameplateText), "_last_scale");
        _fActiveCheckDirty = AccessTools.Field(typeof(NameplateText), "_active_check_dirty");
        _fPriorityCapital = AccessTools.Field(typeof(NameplateText), "priority_capital");
        _fPriorityPopulation = AccessTools.Field(typeof(NameplateText), "priority_population");

        Harmony harmony = new Harmony("yimi.chinesename.imperial_map_visuals");

        MethodInfo drawZoneMeta = AccessTools.Method(typeof(ZoneCalculator), "drawZoneMeta",
            new[]
            {
                typeof(IMetaObject), typeof(TileZone),
                typeof(bool), typeof(bool), typeof(bool), typeof(bool),
                typeof(MetaObjectData), typeof(MetaTypeAsset)
            });
        MethodInfo applyColors = AccessTools.Method(typeof(ZoneCalculator), "applyMetaColorsToZone",
            new[]
            {
                typeof(TileZone), typeof(Color32).MakeByRefType(), typeof(Color32).MakeByRefType(),
                typeof(bool), typeof(bool), typeof(bool), typeof(bool)
            });

        if (drawZoneMeta != null && applyColors != null)
        {
            harmony.Patch(drawZoneMeta,
                prefix: new HarmonyMethod(typeof(ImperialMapVisualPatch), nameof(DrawZoneMeta_Prefix)),
                finalizer: new HarmonyMethod(typeof(ImperialMapVisualPatch), nameof(DrawZoneMeta_Finalizer)));
            harmony.Patch(applyColors,
                prefix: new HarmonyMethod(typeof(ImperialMapVisualPatch), nameof(ApplyMetaColors_Prefix)));
        }
        else
        {
            Debug.LogWarning("[CN_Lineage] 帝国金边国境挂接失败：未找到 ZoneCalculator 目标方法");
        }

        MethodInfo prepare = AccessTools.Method(typeof(NameplateText), "prepare",
            new[]
            {
                typeof(NameplateAsset), typeof(NanoObject), typeof(float),
                typeof(NameplateRenderingType), typeof(bool), typeof(NanoObject)
            });
        MethodInfo showKingdom = AccessTools.Method(typeof(NameplateText), "showTextKingdom",
            new[] { typeof(Kingdom), typeof(Vector2) });

        if (prepare != null && showKingdom != null)
        {
            harmony.Patch(prepare,
                prefix: new HarmonyMethod(typeof(ImperialMapVisualPatch), nameof(NameplatePrepare_Prefix)));
            harmony.Patch(showKingdom,
                postfix: new HarmonyMethod(typeof(ImperialMapVisualPatch), nameof(ShowTextKingdom_Postfix)));
        }
        else
        {
            Debug.LogWarning("[CN_Lineage] 帝国御匾名牌挂接失败：未找到 NameplateText 目标方法");
        }
    }

    private static void OnVisualsEnabledChanged(bool pEnabled)
    {
        RequestZoneRedraw();
    }

    private static void OnWorldReset()
    {
        _drawEmpireBorder = false;
        _drawEmpireLostMandate = false;
        _styledPlateIds.Clear();
    }

    private static void RequestZoneRedraw()
    {
        try
        {
            if (World.world == null || World.world.zone_calculator == null) return;
            World.world.zone_calculator.dirtyAndClear();
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 触发帝国国境重绘失败：" + e.Message);
        }
    }

    // ---------------------------------------------------------------- 金边国境

    private static void DrawZoneMeta_Prefix(IMetaObject pMeta, MetaTypeAsset pMetaTypeAsset)
    {
        _drawEmpireBorder = false;
        _drawEmpireLostMandate = false;

        if (!ImperialEdictBanner.VisualsEnabled) return;
        if (pMetaTypeAsset != MetaTypeLibrary.kingdom) return;
        Kingdom kingdom = pMeta as Kingdom;
        if (kingdom == null || kingdom.data == null) return;

        bool isEmpire;
        bool lostMandate;
        bool inWar;
        if (!WorldBriefingReport.TryGetEmpireVisualState(kingdom.getID(), out isEmpire, out lostMandate, out inWar))
            return;
        if (!isEmpire) return;

        _drawEmpireBorder = true;
        _drawEmpireLostMandate = lostMandate;
    }

    private static void DrawZoneMeta_Finalizer()
    {
        _drawEmpireBorder = false;
        _drawEmpireLostMandate = false;
    }

    private static void ApplyMetaColors_Prefix(ref Color32 pColorOutside)
    {
        if (!_drawEmpireBorder) return;
        // 仅改外框色，完全保留原版内部国色填充，并沿用原版选中/收藏淡化后的 alpha。
        Color32 baseColor = _drawEmpireLostMandate ? EmpireBorderBronze : EmpireBorderGold;
        pColorOutside = new Color32(baseColor.r, baseColor.g, baseColor.b, pColorOutside.a);
    }

    // ---------------------------------------------------------------- 地图御匾名牌

    private static void NameplatePrepare_Prefix(NameplateText __instance)
    {
        if (__instance == null) return;
        int id = __instance.GetInstanceID();
        if (!_styledPlateIds.Remove(id)) return;

        // 彻底复位对象池实例，防止非帝国或其他图层名牌残留背景色、缩放或玉玺图标。
        if (_fBackgroundImage != null)
        {
            Image bg = _fBackgroundImage.GetValue(__instance) as Image;
            if (bg != null) bg.color = Color.white;
        }
        if (_fLastScale != null)
        {
            _fLastScale.SetValue(__instance, -1f);
        }
        if (_fActiveCheckDirty != null)
        {
            _fActiveCheckDirty.SetValue(__instance, true);
        }
        if (_fShowIconSpecial != null)
        {
            _fShowIconSpecial.SetValue(__instance, false);
        }
    }

    private static void ShowTextKingdom_Postfix(NameplateText __instance, Kingdom pMetaObject)
    {
        if (__instance == null || pMetaObject == null || pMetaObject.data == null) return;
        if (!ImperialEdictBanner.VisualsEnabled) return;

        bool isEmpire;
        bool lostMandate;
        bool inWar;
        if (!WorldBriefingReport.TryGetEmpireVisualState(pMetaObject.getID(), out isEmpire, out lostMandate, out inWar))
            return;
        if (!isEmpire) return;

        _styledPlateIds.Add(__instance.GetInstanceID());

        // 1. 特殊图标：玉玺 / 倾覆之鼎
        if (_fIconSpecial != null && _fShowIconSpecial != null)
        {
            Image special = _fIconSpecial.GetValue(__instance) as Image;
            Sprite sprite = GetImperialSprite(lostMandate);
            if (special != null && sprite != null)
            {
                special.sprite = sprite;
                _fShowIconSpecial.SetValue(__instance, true);
                if (_fActiveCheckDirty != null) _fActiveCheckDirty.SetValue(__instance, true);
            }
        }

        // 2. 文字暖金 / 失鼎暗铜
        if (_fTextName != null)
        {
            Text nameText = _fTextName.GetValue(__instance) as Text;
            if (nameText != null) nameText.color = lostMandate ? EmpirePlateTextBronze : EmpirePlateTextGold;
        }

        // 3. 底板深漆金调
        if (_fBackgroundImage != null)
        {
            Image bg = _fBackgroundImage.GetValue(__instance) as Image;
            if (bg != null) bg.color = lostMandate ? EmpirePlateBgBronze : EmpirePlateBgGold;
        }

        // 4. 缩放略放大 1.15×，同时置脏 _last_scale 使下一帧 updateScale 正常重算、不叠乘
        Vector3 scale = __instance.transform.localScale;
        __instance.transform.localScale = new Vector3(scale.x * EmpirePlateScaleMultiplier,
            scale.y * EmpirePlateScaleMultiplier, scale.z);
        if (_fLastScale != null) _fLastScale.SetValue(__instance, -1f);

        // 5. 抬高重叠排序优先级，缩放拉远不藏
        if (_fPriorityCapital != null) _fPriorityCapital.SetValue(__instance, true);
        if (_fPriorityPopulation != null)
        {
            int pop = (int)_fPriorityPopulation.GetValue(__instance);
            int boosted = pop < EmpirePriorityPopulationFloor ? EmpirePriorityPopulationFloor + Math.Max(0, pop) : pop;
            _fPriorityPopulation.SetValue(__instance, boosted);
        }
    }

    private static Sprite GetImperialSprite(bool pLostMandate)
    {
        if (pLostMandate)
        {
            if (_lostMandateSprite == null) _lostMandateSprite = SpriteTextureLoader.getSprite(TraitIds.ICON_LOST_MANDATE);
            return _lostMandateSprite;
        }
        if (_emperorSprite == null) _emperorSprite = SpriteTextureLoader.getSprite(TraitIds.ICON_EMPEROR);
        return _emperorSprite;
    }
}
