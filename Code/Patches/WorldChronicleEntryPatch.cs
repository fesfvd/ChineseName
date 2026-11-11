using System;
using System.Reflection;
using Chinese_Name.ui;
using Chinese_Name.ui.kit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name;

/// <summary>
/// 「世界全史」入口注入点（D142）：原版历史窗（<c>world_history</c>）显示后，
/// 在窗标题「历史」二字上方挂一枚按钮，点开自建宽窗 <see cref="WorldChronicleWindow"/>。
///
/// 两个注入点，缺一不可（2026-11-11 实机回归：只挂 clickShow 时按钮没出现）：
/// 1. <c>ScrollWindow.clickShow</c>：与往昔之国页签同一条时序，窗口显示时进来；
/// 2. <c>WorldLogWindow.OnEnable</c>：历史窗的内容组件，内容一启用就进来——
///    不依赖 clickShow 是否被调用、也不依赖 screen_id 是否已经赋值，兜住所有显示路径。
/// 两处都走同一个幂等 <see cref="Inject"/>，按钮只建一枚；位置每次显示都重摆一次，
/// 防止窗口被拖动或自适配后按旧坐标停在内容里。
///
/// 挂窗根（<c>ScrollWindow.transform</c>）而不是窗框 <c>_bg_rect</c>：历史窗的滚动内容
/// 是窗框的兄弟子树，挂在窗框里会被内容整个盖住（这正是首版实机看不到按钮的原因）。
/// 窗根最后一个子物体才是真正的最上层，只有挂这里按钮才一定可见、可点。
/// </summary>
public class WorldChronicleEntryPatch : IPatch
{
    /// <summary>按钮节点名，兼作幂等标记。</summary>
    private const string EntryName = "cn_world_chronicle_entry";

    private const float EntryWidth = 120f;
    private const float EntryHeight = 26f;
    private const float EntryGap = 6f;

    private static bool _logged_click_show;
    private static bool _logged_enable;
    private static bool _logged_place;

    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(WorldChronicleEntryPatch));

        MethodInfo click_show = AccessTools.Method(typeof(ScrollWindow), "clickShow",
            new Type[] { typeof(bool), typeof(bool) });
        if (click_show == null)
        {
            Debug.LogWarning("[CN_Lineage] 找不到 ScrollWindow.clickShow，世界全史入口不会注入");
        }
        else
        {
            harmony.Patch(click_show, postfix: new HarmonyMethod(GetType(), nameof(after_click_show)));
            Debug.Log("[CN_Lineage] 已挂接 ScrollWindow.clickShow，用于注入世界全史入口");
        }

        MethodInfo log_enable = AccessTools.Method(typeof(WorldLogWindow), "OnEnable");
        if (log_enable == null)
        {
            Debug.LogWarning("[CN_Lineage] 找不到 WorldLogWindow.OnEnable，世界全史入口只剩 clickShow 一条注入路径");
            return;
        }
        harmony.Patch(log_enable, postfix: new HarmonyMethod(GetType(), nameof(after_world_log_enable)));
        Debug.Log("[CN_Lineage] 已挂接 WorldLogWindow.OnEnable，作为世界全史入口的兜底注入点");
    }

    /// <summary>路径一：窗口显示钩子（screen_id 此时已经赋值）。</summary>
    private static void after_click_show(ScrollWindow __instance)
    {
        try
        {
            if (__instance == null || __instance.screen_id != "world_history") return;
            if (!_logged_click_show)
            {
                _logged_click_show = true;
                Debug.Log("[CN_Lineage] 世界全史入口：历史窗 clickShow 已进入");
            }
            Inject(__instance);
        }
        catch (Exception e)
        {
            ModClass.LogWarning("[CN_Lineage] 世界全史入口注入失败（clickShow）：" + e);
        }
    }

    /// <summary>路径二：历史窗内容组件启用（窗口刚实例化时 screen_id 还是默认值，不做 id 过滤）。</summary>
    private static void after_world_log_enable(WorldLogWindow __instance)
    {
        try
        {
            if (__instance == null) return;
            ScrollWindow window = __instance.GetComponentInParent<ScrollWindow>();
            if (window == null) return;
            if (!_logged_enable)
            {
                _logged_enable = true;
                Debug.Log("[CN_Lineage] 世界全史入口：WorldLogWindow.OnEnable 已进入（window=" + window.screen_id + "）");
            }
            Inject(window);
        }
        catch (Exception e)
        {
            ModClass.LogWarning("[CN_Lineage] 世界全史入口注入失败（OnEnable）：" + e);
        }
    }

    /// <summary>幂等注入：按钮只在第一次创建，之后每次显示都重摆位置并压到最上层。</summary>
    private static void Inject(ScrollWindow pWindow)
    {
        if (pWindow == null) return;

        string id = pWindow.screen_id;
        // OnEnable 可能在 screen_id 赋值之前触发（默认值 "screen"），此时只可能是历史窗的 prefab。
        if (id != "world_history" && id != "screen" && id != string.Empty) return;

        Transform root = pWindow.transform;
        RectTransform frame = root.childCount > 0 ? root.GetChild(0) as RectTransform : null;
        if (frame == null) return;

        Button button = null;
        Transform existing = root.Find(EntryName);
        if (existing != null)
        {
            button = existing.GetComponent<Button>();
        }
        if (button == null)
        {
            button = UiKit.Plate(root, EntryName,
                UiKit.Localize("cn_world_chronicle_open", "世界全史"),
                0f, 0f, EntryWidth, EntryHeight,
                delegate { WorldChronicleWindow.Open(root); },
                UiPalette.ReaderText, UiPalette.ReaderDetailSize);
            UiNativeReader.StyleButton(button);
            UiRowTip.Attach(button.gameObject,
                UiKit.Localize("cn_world_chronicle_title", "世界全史"),
                UiKit.Localize("cn_world_chronicle_note", "只录立国、亡国、改朝、分裂与大战五事。"));
            Debug.Log("[CN_Lineage] 世界全史入口已注入：" + id);
        }

        Place(pWindow, button, frame);
    }

    /// <summary>
    /// 摆在窗标题「历史」二字上方：按钮底边距标题顶边 <see cref="EntryGap"/>，水平居中。
    /// 位置由标题（<c>ScrollWindow.titleText</c>）的世界角点反算到窗根局部坐标，
    /// 不假设窗框 pivot / 锚点，窗口拖动、尺寸变化后重摆也准。
    /// 取不到标题文本时退回窗框上沿（按钮收在框内），下一次显示仍会重试标题。
    /// </summary>
    private static void Place(ScrollWindow pWindow, Button pButton, RectTransform pFrame)
    {
        if (pButton == null) return;
        RectTransform rect = pButton.transform as RectTransform;
        RectTransform root = pWindow.transform as RectTransform;
        if (rect == null || root == null) return;

        rect.sizeDelta = new Vector2(EntryWidth, EntryHeight);
        // 用底边 pivot：anchoredPosition 直接就是按钮底边的位置，贴标题上用不着再算一半高度。
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);

        RectTransform anchor = TitleRect(pWindow);
        float lift = EntryGap; // 标题在，按钮落在标题上方
        if (anchor == null || anchor.rect.height <= 1f)
        {
            if (pFrame == null || pFrame.rect.height <= 1f)
            {
                // 窗口还没排版（极少）：退回窗根底部居中，下一次显示会重摆。
                rect.anchoredPosition = Vector2.zero;
                rect.SetAsLastSibling();
                return;
            }

            anchor = pFrame;
            lift = -EntryGap; // 没有标题时收在窗框上沿以内
            if (!_logged_place)
            {
                _logged_place = true;
                Debug.Log("[CN_Lineage] 世界全史入口定位：取不到标题文本，改按窗框上沿");
            }
        }
        else if (!_logged_place)
        {
            _logged_place = true;
            Debug.Log("[CN_Lineage] 世界全史入口定位：按标题上沿（" + pWindow.titleText.name + "）");
        }

        // 目标点：标题/窗框顶边中点。pivot 在按钮底边，底边落在该点 + lift 处。
        Vector3 top_center = anchor.TransformPoint(
            new Vector3(anchor.rect.center.x, anchor.rect.yMax, 0f));
        Vector3 local = root.InverseTransformPoint(top_center);
        Vector2 root_center = root.rect.center;
        rect.anchoredPosition = new Vector2(
            local.x - root_center.x,
            local.y + lift - root_center.y);

        rect.SetAsLastSibling();
    }

    /// <summary>窗标题的 RectTransform；原版 <c>titleText</c> 为空时返回 null。</summary>
    private static RectTransform TitleRect(ScrollWindow pWindow)
    {
        Text title = pWindow.titleText;
        if (title == null) return null;
        return title.transform as RectTransform;
    }
}
