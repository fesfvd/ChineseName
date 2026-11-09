using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// 从原版 <c>windows/list_kingdoms</c> 克隆列表标题栏（title_list）。
    ///
    /// 传承核查页与「往昔之国」页签共用这一份实现：底图、左右图标、计数槽位、
    /// 布局沿用原版 prefab，替换标题、计数与图标，文本显式绑定标题/正文角色。原版 prefab 缺字段时
    /// 返回 null，由调用方退回自绘标题栏。
    /// </summary>
    internal static class UiNativeListHeader
    {
        private const float DefaultHeight = 22f;

        private static GameObject _prefab;
        private static bool _loaded;

        /// <summary>
        /// 建一条原版列表标题栏。返回 null 表示 prefab 取不到或字段不全，调用方须退回自绘。
        /// </summary>
        internal static RectTransform Build(Transform pParent, float pWidth,
                                            string pTitleKey, string pTitleFallback,
                                            string pIconPath, int pFontSize,
                                            out Text pCounter, out float pHeight)
        {
            pCounter = null;
            pHeight = DefaultHeight;

            GameObject temp = null;
            GameObject clone = null;
            bool completed = false;
            try
            {
                ListWindow list = LoadListWindow();
                if (list == null) return null;

                Image left = ReadPrivate<Image>(list, "_title_icon_left");
                Image right = ReadPrivate<Image>(list, "_title_icon_right");
                Text counter = ReadPrivate<Text>(list, "_title_counter");
                if (left == null || right == null || counter == null) return null;

                Transform bar = LowestCommonAncestor(left.transform, right.transform, counter.transform);
                RectTransform bar_rect = bar as RectTransform;
                if (bar_rect == null || bar_rect.rect.width < 200f) return null;

                float height = bar_rect.rect.height;
                if (height < 14f) height = DefaultHeight;
                height = Mathf.Clamp(height, 20f, 30f);
                pHeight = height;

                string counter_path = RelativePath(bar, counter.transform);
                string left_path = RelativePath(bar, left.transform);
                string right_path = RelativePath(bar, right.transform);
                if (string.IsNullOrEmpty(counter_path)) return null;

                temp = new GameObject("cn_native_header_temp", typeof(RectTransform));
                temp.SetActive(false);
                clone = UnityEngine.Object.Instantiate(bar.gameObject, temp.transform, false);
                clone.name = "cn_native_header";

                // 原版底图按它自己的宽高比/边框绘制时，拉到新宽度可能不跟手；
                // 强制切成 Sliced、关掉 preserveAspect，右端才会跟着 viewport 一起延伸。
                Image bar_image = clone.GetComponent<Image>();
                if (bar_image != null)
                {
                    bar_image.type = Image.Type.Sliced;
                    bar_image.preserveAspect = false;
                    bar_image.raycastTarget = false;
                }

                // 原版标题栏上的布局组件会按旧窗口宽度卡住，克隆后交给调用方的锚点。
                LayoutElement layout = clone.GetComponent<LayoutElement>();
                if (layout != null) layout.enabled = false;
                ContentSizeFitter fitter = clone.GetComponent<ContentSizeFitter>();
                if (fitter != null) fitter.enabled = false;

                Text counter_clone = FindText(clone.transform, counter_path, counter.name);
                if (counter_clone == null) return null;

                counter_clone.name = "cn_native_header_count";
                UiFont.Bind(counter_clone, UiFontRole.Body);
                counter_clone.fontSize = pFontSize;
                counter_clone.resizeTextForBestFit = false;
                RectTransform counter_rect = counter_clone.rectTransform;
                if (counter_rect != null)
                {
                    counter_rect.sizeDelta = new Vector2(counter_rect.sizeDelta.x, height - 4f);
                    counter_rect.anchoredPosition = new Vector2(counter_rect.anchoredPosition.x, -2f);
                }
                LocalizedText counter_localized = counter_clone.GetComponent<LocalizedText>();
                if (counter_localized != null) counter_localized.enabled = false;

                LocalizedText title_localized = null;
                Text title_text = null;
                float best_width = -1f;
                foreach (LocalizedText text in clone.GetComponentsInChildren<LocalizedText>(true))
                {
                    if (text == null) continue;
                    Text label = text.GetComponent<Text>();
                    if (label == null || label == counter_clone || label.transform.IsChildOf(counter_clone.transform)) continue;
                    float width = label.rectTransform != null ? label.rectTransform.rect.width : 0f;
                    if (width <= best_width) continue;
                    best_width = width;
                    title_localized = text;
                    title_text = label;
                }
                if (title_text == null)
                {
                    best_width = -1f;
                    foreach (Text text in clone.GetComponentsInChildren<Text>(true))
                    {
                        if (text == null || text == counter_clone ||
                            text.transform.IsChildOf(counter_clone.transform)) continue;
                        float width = text.rectTransform != null ? text.rectTransform.rect.width : 0f;
                        if (width <= best_width) continue;
                        best_width = width;
                        title_text = text;
                    }
                }

                if (title_text != null)
                {
                    title_text.gameObject.name = "cn_native_header_title";
                    UiFont.Bind(title_text, UiFontRole.Title);
                    title_text.fontSize = pFontSize;
                    title_text.resizeTextForBestFit = false;
                    RectTransform title_rect = title_text.rectTransform;
                    if (title_rect != null)
                    {
                        title_rect.sizeDelta = new Vector2(title_rect.sizeDelta.x, height - 4f);
                        title_rect.anchoredPosition = new Vector2(title_rect.anchoredPosition.x, -2f);
                    }
                    if (title_localized != null)
                    {
                        if (!string.IsNullOrEmpty(pTitleKey))
                        {
                            title_localized.setKeyAndUpdate(pTitleKey);
                        }
                        else
                        {
                            title_localized.enabled = false;
                        }
                    }
                    // setKeyAndUpdate 在语言表尚未初始化时不会落字，先直接写一遍兜底。
                    title_text.text = pTitleFallback;
                }
                else
                {
                    Text created = UiKit.Label(clone.transform, pTitleFallback, pFontSize,
                        TextAnchor.MiddleCenter, UiPalette.Gold, Mathf.Max(80f, pWidth - 120f), height, UiFontRole.Title);
                    created.gameObject.name = "cn_native_header_title";
                    RectTransform created_rect = created.rectTransform;
                    created_rect.anchorMin = new Vector2(0f, 0f);
                    created_rect.anchorMax = new Vector2(1f, 1f);
                    created_rect.offsetMin = new Vector2(56f, 0f);
                    created_rect.offsetMax = new Vector2(-56f, 0f);
                    created.raycastTarget = false;
                }

                // 标题以外的本地化、点击与滚动脚本一律停用；它们属于原版列表窗口，不属于这一页。
                foreach (LocalizedText text in clone.GetComponentsInChildren<LocalizedText>(true))
                    if (text != null && text != title_localized) text.enabled = false;
                foreach (Button button in clone.GetComponentsInChildren<Button>(true)) button.enabled = false;
                foreach (TipButton tip in clone.GetComponentsInChildren<TipButton>(true)) tip.enabled = false;
                foreach (ScrollRect scroll in clone.GetComponentsInChildren<ScrollRect>(true)) scroll.enabled = false;

                // prefab 的图标可能在 Awake 里才赋值；这里按调用方给的语义再写一次。
                Sprite icon = string.IsNullOrEmpty(pIconPath)
                    ? null
                    : SpriteTextureLoader.getSprite(pIconPath);
                if (icon != null)
                {
                    SetImageSprite(clone.transform, left_path, icon);
                    SetImageSprite(clone.transform, right_path, icon);
                }

                clone.transform.SetParent(pParent, false);
                RectTransform rect = clone.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 1f);
                rect.anchoredPosition = new Vector2(0f, -4f);
                rect.sizeDelta = new Vector2(Mathf.Max(80f, pWidth), height);
                clone.SetActive(true);

                pCounter = counter_clone;
                pHeight = height;
                completed = true;
                return rect;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CN_Lineage] 克隆原版列表标题栏失败：" + e);
                return null;
            }
            finally
            {
                // 失败时 clone 可能已经挂到 pParent 下（半成品标题栏），必须一并清掉。
                if (!completed && clone != null) UnityEngine.Object.Destroy(clone);
                if (temp != null) UnityEngine.Object.Destroy(temp);
            }
        }

        /// <summary>
        /// 原版列表内容起点：标题栏顶端相对 viewport 顶端向下的距离（正数向下）。
        ///
        /// list_kingdoms 的窗口公共插图与分类图标栏在标题栏上方，属于窗口壳；
        /// 自绘页签内容若从 viewport 顶端铺起，会直接压在插图上。这里读运行时
        /// 窗口里原版标题栏的实际位置，让注入页与原版「所有王国」页对齐，
        /// 不硬编码插图高度（不同分辨率/缩放会变）。取不到返回 -1f。
        /// </summary>
        internal static float NativeTopOffset(RectTransform pViewport)
        {
            if (pViewport == null || pViewport.rect.height < 80f) return -1f;

            ListWindow list = null;
            try
            {
                ScrollWindow window = pViewport.GetComponentInParent<ScrollWindow>();
                if (window != null) list = window.GetComponentInChildren<ListWindow>(true);
            }
            catch
            {
                return -1f;
            }
            if (list == null) return -1f;

            Image left = ReadPrivate<Image>(list, "_title_icon_left");
            Image right = ReadPrivate<Image>(list, "_title_icon_right");
            Text counter = ReadPrivate<Text>(list, "_title_counter");
            if (left == null || right == null || counter == null) return -1f;

            // 与 Build 用同一套定位：三个字段的最低共同祖先就是标题栏本体，
            // 不按宽度猜某个祖先，免得命中同尺寸的图标容器。
            RectTransform bar = LowestCommonAncestor(
                left.transform, right.transform, counter.transform) as RectTransform;
            if (bar == null || bar.rect.height < 14f || bar.rect.height > 40f) return -1f;

            Vector3 bar_top = bar.TransformPoint(new Vector3(0f, bar.rect.yMax, 0f));
            float local_y = pViewport.InverseTransformPoint(bar_top).y;
            float offset = pViewport.rect.yMax - local_y;
            if (offset < 0f || offset > pViewport.rect.height * 0.7f) return -1f;
            return offset;
        }

        private static ListWindow LoadListWindow()
        {
            if (!_loaded)
            {
                _loaded = true;
                _prefab = Resources.Load<GameObject>("windows/list_kingdoms");
            }

            ListWindow list = _prefab != null
                ? _prefab.GetComponentInChildren<ListWindow>(true)
                : null;
            if (list != null) return list;

            try
            {
                ScrollWindow window = ScrollWindow.get("list_kingdoms");
                if (window != null) list = window.GetComponentInChildren<ListWindow>(true);
            }
            catch
            {
                list = null;
            }
            return list;
        }

        private static T ReadPrivate<T>(object pObject, string pName) where T : class
        {
            if (pObject == null) return null;
            FieldInfo field = pObject.GetType().GetField(pName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return field == null ? null : field.GetValue(pObject) as T;
        }

        private static Transform LowestCommonAncestor(Transform pA, Transform pB, Transform pC)
        {
            HashSet<Transform> ancestors = new HashSet<Transform>();
            for (Transform t = pA; t != null; t = t.parent) ancestors.Add(t);
            Transform shared = null;
            for (Transform t = pB; t != null; t = t.parent)
            {
                if (!ancestors.Contains(t)) continue;
                shared = t;
                break;
            }
            if (shared == null) return null;

            ancestors.Clear();
            for (Transform t = shared; t != null; t = t.parent) ancestors.Add(t);
            for (Transform t = pC; t != null; t = t.parent)
                if (ancestors.Contains(t)) return t;
            return null;
        }

        private static string RelativePath(Transform pRoot, Transform pTarget)
        {
            if (pRoot == null || pTarget == null || pTarget == pRoot) return string.Empty;
            List<string> parts = new List<string>();
            for (Transform t = pTarget; t != null && t != pRoot; t = t.parent) parts.Insert(0, t.name);
            return parts.Count == 0 ? string.Empty : string.Join("/", parts.ToArray());
        }

        private static Text FindText(Transform pRoot, string pPath, string pFallbackName)
        {
            if (!string.IsNullOrEmpty(pPath))
            {
                Transform found = pRoot.Find(pPath);
                if (found != null)
                {
                    Text text = found.GetComponent<Text>();
                    if (text != null) return text;
                }
            }
            foreach (Text text in pRoot.GetComponentsInChildren<Text>(true))
                if (text != null && text.gameObject.name == pFallbackName) return text;
            return null;
        }

        private static void SetImageSprite(Transform pRoot, string pPath, Sprite pSprite)
        {
            if (string.IsNullOrEmpty(pPath)) return;
            Transform found = pRoot.Find(pPath);
            if (found == null) return;
            Image image = found.GetComponent<Image>();
            if (image != null) image.sprite = pSprite;
        }
    }
}
