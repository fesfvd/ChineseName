using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit;

/// <summary>
/// 「往原版窗口侧栏塞一个页签」的公共流程。
///
/// 王国传承页与氏族世系页各抄了一份同样的注入代码：找模板、复用原版未启用的条件页签、
/// 克隆、去毒、手动摆位、反射塞回 _tabs。这些与「这一页显示什么」无关，统一收在这里；
/// 两个页面只保留各自的 ConfigureTab 与内容构建。
///
/// 克隆体必须先去毒再激活（见 SanitizeTabObject 注释）：模板带着
/// DragOrderElement 与 LocalizedText，前者激活时重复挂 Canvas，后者空 key 会在 Start 里
/// 抛 getText(null)、穿过 MapBox.Update 卡死整局。
/// </summary>
internal static class LineageTabKit
{
    // ------------------------------------------------------------ 查找

    private static MethodInfo _refillTabs;

    internal static void RevealTab(WindowMetaTab tab)
    {
        if (tab == null) return;
        FieldInfo group = AccessTools.Field(typeof(WindowMetaTab), "_canvas_group");
        if (group == null || group.GetValue(tab) == null) return;
        tab.toggleActive(true);
    }

    internal static void RefillTabs(WindowMetaTabButtonsContainer tabs)
    {
        try
        {
            _refillTabs ??= typeof(WindowMetaTabButtonsContainer).GetMethod("refillTabsWithContent",
                BindingFlags.Instance | BindingFlags.NonPublic);
            _refillTabs?.Invoke(tabs, null);
        }
        catch (Exception e)
        {
            ModClass.LogWarning("重算页签内容失败：" + e.Message);
        }
    }

    // 一个原版窗口只占一个侧签，页内切换由内容区处理。
    internal static WindowMetaTab CreateContentTab(ScrollWindow owner, string id, string icon)
    {
        var tabs = owner.tabs;
        tabs.init();
        WindowMetaTab template = FindTab(tabs, "Info") ?? FindTemplate(tabs, id);
        if (template == null) return null;
        Transform slot = null;
        foreach (Transform child in tabs.transform)
        {
            if (child.gameObject.activeSelf && child.name.StartsWith("space", StringComparison.OrdinalIgnoreCase)
                && child.GetComponent<WindowMetaTab>() == null)
            {
                slot = child;
                break;
            }
        }
        WindowMetaTab tab = slot == null ? TryUseHiddenTab(tabs, id, true) : null;
        bool reused = tab != null;
        if (!reused) tab = CloneTab(template, tabs, id, "建立氏族页签失败：");
        if (tab == null) return null;
        tab.name = id;
        tab.tab_action = new WindowMetaTabEvent();
        tab.tab_elements.Clear();
        if (slot != null)
        {
            tab.transform.SetSiblingIndex(slot.GetSiblingIndex());
            slot.gameObject.SetActive(false);
        }
        else if (!reused) PlaceTab(tab, template, owner);
        tab.gameObject.SetActive(true);
        ApplyIcon(tab.gameObject, icon, "ui/Icons/iconClanList");
        ConfigureTooltip(tab, id + "_name", id + "_desc");
        RevealTab(tab);
        LayoutRebuilder.MarkLayoutForRebuild((RectTransform)tabs.transform);
        return tab;
    }

    internal static WindowMetaTab FindTab(WindowMetaTabButtonsContainer pContainer, string pTabName)
    {
        WindowMetaTab[] tabs = pContainer.GetComponentsInChildren<WindowMetaTab>(true);
        foreach (WindowMetaTab tab in tabs)
        {
            if (tab != null && tab.name == pTabName) return tab;
        }

        return null;
    }

    /// <summary>挑一个已启用的页签当克隆模板；优先尺寸可用的，否则退回第一个。</summary>
    internal static WindowMetaTab FindTemplate(WindowMetaTabButtonsContainer pContainer, string pTabName)
    {
        WindowMetaTab[] tabs = pContainer.GetComponentsInChildren<WindowMetaTab>(true);
        WindowMetaTab fallback = null;

        foreach (WindowMetaTab tab in tabs)
        {
            if (tab == null || tab.name == pTabName) continue;
            if (fallback == null) fallback = tab;
            if (tab.gameObject.activeSelf && HasUsableRect(tab.transform as RectTransform)) return tab;
        }

        return fallback;
    }

    /// <summary>
    /// 原版侧栏里有未启用的条件页签，它们留下的空槽就在图标条上部。
    /// 复用最靠上的一个：位置天然正确，不会把新按钮追加到条末端、掉到窗口外。
    /// pRequireEmpty 为真时只收没有内容元素的空槽（已有内容的留给 ConfigureTab 会丢原生页）。
    /// </summary>
    internal static WindowMetaTab TryUseHiddenTab(WindowMetaTabButtonsContainer pContainer, string pTabName,
                                                  bool pRequireEmpty)
    {
        WindowMetaTab[] tabs = pContainer.GetComponentsInChildren<WindowMetaTab>(true);
        WindowMetaTab best = null;
        float best_y = float.MinValue;

        foreach (WindowMetaTab tab in tabs)
        {
            if (tab == null || tab.name == pTabName) continue;
            if (tab.gameObject.activeSelf) continue;
            if (pRequireEmpty && tab.tab_elements != null && tab.tab_elements.Count > 0) continue;

            RectTransform rect = tab.transform as RectTransform;
            if (!HasUsableRect(rect)) continue;

            if (best == null || rect.anchoredPosition.y > best_y)
            {
                best = tab;
                best_y = rect.anchoredPosition.y;
            }
        }

        return best;
    }

    internal static bool HasUsableRect(RectTransform pRect)
    {
        return pRect != null && pRect.rect.width >= 1f && pRect.rect.height >= 1f;
    }

    /// <summary>在页签激活、Awake 已执行后配置提示，并刷新触屏点击使用的原版缓存。</summary>
    internal static void ConfigureTooltip(WindowMetaTab pTab, string pTitleKey, string pDescriptionKey)
    {
        if (pTab == null) return;
        TipButton tip = pTab.GetComponent<TipButton>();
        if (tip == null) return;

        tip.enabled = true;
        tip.type = "tip";
        tip.textOnClick = pTitleKey;
        tip.textOnClickDescription = pDescriptionKey;

        // Awake 已按模板旧键缓存文本；getWorldTipText 是 public，私有缓存只经 AccessTools 写入。
        AccessTools.Field(typeof(WindowMetaTab), "_worldtip_text").SetValue(pTab, pTab.getWorldTipText());
    }

    // ------------------------------------------------------------ 清理

    /// <summary>
    /// 清理克隆来的原版页签。WindowMetaTab 模板是从原版页签整棵复制出来的，
    /// 里面带着两样会在激活时「自己动手」的组件：
    /// 1) DragOrderElement 在 Start 里给宿主再加一个 Canvas + GraphicRaycaster——页签本来就在
    ///    Canvas 下，重复挂会刷警告并打乱排序，页签也不需要拖动排序；
    /// 2) LocalizedText 的 key 若为空，激活时 Start → LocalizedTextManager.getText(null)
    ///    抛 ArgumentNullException，异常穿过 MapBox.Update，整局卡死。
    /// 所以一律先关掉整棵对象，拆干净再交回给调用方激活，最后才 Configure。
    /// </summary>
    internal static void SanitizeTabObject(GameObject pTabObject)
    {
        if (pTabObject == null) return;

        // 先关：关掉之后 Start 不会再跑，OnDisable 也能把 DragOrderElement 的拖拽状态收尾
        pTabObject.SetActive(false);

        DragOrderElement[] drags = pTabObject.GetComponentsInChildren<DragOrderElement>(true);
        for (int i = 0; i < drags.Length; i++)
        {
            if (drags[i] == null) continue;
            drags[i].enabled = false;
            UnityEngine.Object.Destroy(drags[i]);
        }

        LocalizedText[] texts = pTabObject.GetComponentsInChildren<LocalizedText>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            LocalizedText text = texts[i];
            if (text == null) continue;

            // key 是 public 字段（反编译 LocalizedText.cs：public string key = "??????"），
            // 不必反射；默认占位值 "??????" 同样会刷一次缺文本，一起清掉。
            string key = text.key;
            if (!string.IsNullOrEmpty(key) && key != "??????") continue;

            // 双保险：先让 autoField 失效（Start 里就是它触发 getText），再禁用并销毁组件
            text.autoField = false;
            text.enabled = false;
            UnityEngine.Object.Destroy(text);
        }
    }

    // ------------------------------------------------------------ 克隆

    internal static WindowMetaTab CloneTab(WindowMetaTab pTemplate, WindowMetaTabButtonsContainer pContainer,
                                           string pTabName, string pWarning)
    {
        GameObject go = null;
        try
        {
            go = UnityEngine.Object.Instantiate(pTemplate.gameObject, pTemplate.transform.parent);
            go.name = pTabName;

            // 克隆体会原样继承模板里的 DragOrderElement 与 LocalizedText：
            // 前者激活时给自己再加一个 Canvas（警告 + 打乱排序），后者 key 为空时
            // 激活即 getText(null) 抛异常、整局卡死在 MapBox.Update。
            // 所以先关掉、拆干净，再重新激活交给 ConfigureTab。
            SanitizeTabObject(go);
            go.SetActive(true);

            WindowMetaTab tab = go.GetComponent<WindowMetaTab>();
            if (tab == null)
            {
                UnityEngine.Object.Destroy(go);
                return null;
            }

            RegisterTab(pContainer, tab);
            return tab;
        }
        catch (Exception exception)
        {
            // 克隆中途出错就把半成品清掉，别让它留在页签栏里当僵尸
            ModClass.LogWarning(pWarning + exception);
            if (go != null) UnityEngine.Object.Destroy(go);
            return null;
        }
    }

    /// <summary>_tabs 是私有字段，克隆出来的页签必须自己塞回去，否则窗口切页时不认它。</summary>
    internal static void RegisterTab(WindowMetaTabButtonsContainer pContainer, WindowMetaTab pTab)
    {
        try
        {
            FieldInfo tabs_field = typeof(WindowMetaTabButtonsContainer).GetField("_tabs",
                BindingFlags.Instance | BindingFlags.NonPublic);
            List<WindowMetaTab> tabs = tabs_field == null ? null : tabs_field.GetValue(pContainer) as List<WindowMetaTab>;
            if (tabs != null && !tabs.Contains(pTab)) tabs.Add(pTab);

            FieldInfo owner = typeof(WindowMetaTab).GetField("container",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (owner != null) owner.SetValue(pTab, pContainer);
        }
        catch (Exception e)
        {
            ModClass.LogWarning("注册页签失败: " + e.Message);
        }
    }

    /// <summary>
    /// 页签图标：模板自带的图标元素直接换图；没有就补一个小图标。
    /// pSpritePaths 按顺序尝试，第一个加载成功的生效（王国版有新旧两个图标名）。
    /// </summary>
    internal static void ApplyIcon(GameObject pTabObject, params string[] pSpritePaths)
    {
        Sprite sprite = null;
        for (int i = 0; i < pSpritePaths.Length; i++)
        {
            sprite = SpriteTextureLoader.getSprite(pSpritePaths[i]);
            if (sprite != null) break;
        }

        if (sprite == null) return;

        Image root = pTabObject.GetComponent<Image>();
        Image[] images = pTabObject.GetComponentsInChildren<Image>(true);

        foreach (Image image in images)
        {
            if (image == null || image == root) continue;
            image.sprite = sprite;
            image.enabled = true;
            image.gameObject.SetActive(true);
            return;
        }

        GameObject icon = new GameObject("cn_tab_icon", typeof(RectTransform), typeof(Image));
        icon.transform.SetParent(pTabObject.transform, false);

        RectTransform rect = icon.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(16f, 16f);

        Image icon_image = icon.GetComponent<Image>();
        icon_image.sprite = sprite;
        icon_image.raycastTarget = false;
    }

    // ------------------------------------------------------------ 摆位

    /// <summary>
    /// 竖排按钮容器没有 LayoutGroup，克隆体默认与模板重叠，必须自己往下挪一格。
    ///
    /// 步距不能拿模板高度猜——不同页签高度不一样，按高度加 2px 会算出一个偏大的间距，
    /// 结果就是「按钮落到窗口下沿外面、中间还空一块」。这里量两个现存页签之间的真实间距，
    /// 再用它推下一格；pScroll 不为 null 时再做一次底部防溢出（先贴最后一个按钮，仍放不下
    /// 就挪到最上面）。
    /// </summary>
    internal static void PlaceTab(WindowMetaTab pTab, WindowMetaTab pTemplate, ScrollWindow pScroll)
    {
        Transform parent = pTab.transform.parent;
        if (parent == null) return;

        pTab.transform.SetSiblingIndex(Mathf.Max(0, parent.childCount - 1));

        LayoutElement layout = pTab.GetComponent<LayoutElement>();
        if (layout == null) layout = pTab.gameObject.AddComponent<LayoutElement>();
        layout.ignoreLayout = true;

        RectTransform tab_rect = pTab.transform as RectTransform;
        RectTransform template_rect = pTemplate.transform as RectTransform;
        if (tab_rect == null || template_rect == null) return;

        float lowest = float.MaxValue;
        float second = float.MaxValue;

        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child == pTab.transform || !child.gameObject.activeSelf) continue;

            RectTransform rect = child as RectTransform;
            if (rect == null || rect.rect.height < 1f) continue;

            float y = rect.anchoredPosition.y;
            if (y < lowest)
            {
                second = lowest;
                lowest = y;
            }
            else if (y < second)
            {
                second = y;
            }
        }

        float step = template_rect.rect.height + 2f;
        if (lowest < float.MaxValue && second < float.MaxValue && Mathf.Abs(lowest - second) > 1f)
        {
            step = Mathf.Abs(lowest - second);
        }

        float target = lowest < float.MaxValue ? lowest - step : template_rect.anchoredPosition.y - step;

        // 底部放不下时不要掉出窗口外：先试紧贴最后一个按钮，还不行就挪到列表最上面。
        if (pScroll != null)
        {
            RectTransform window_rect = pScroll.transform as RectTransform;
            if (window_rect != null)
            {
                Vector3 bottom_world = window_rect.TransformPoint(new Vector3(0f, window_rect.rect.yMin, 0f));
                float bottom_local = parent.InverseTransformPoint(bottom_world).y;

                float height = tab_rect.rect.height > 1f ? tab_rect.rect.height : 20f;
                if (target - height * 0.5f < bottom_local)
                {
                    float snug = lowest < float.MaxValue ? lowest - height : target;

                    if (snug - height * 0.5f >= bottom_local)
                    {
                        target = snug;
                    }
                    else
                    {
                        float highest = float.MinValue;
                        for (int i = 0; i < parent.childCount; i++)
                        {
                            RectTransform child = parent.GetChild(i) as RectTransform;
                            if (child == null || child == tab_rect || !child.gameObject.activeSelf) continue;
                            if (child.rect.height < 1f) continue;
                            if (child.anchoredPosition.y > highest) highest = child.anchoredPosition.y;
                        }

                        if (highest > float.MinValue) target = highest + step;
                    }
                }
            }
        }

        tab_rect.anchoredPosition = new Vector2(template_rect.anchoredPosition.x, target);
    }
}
