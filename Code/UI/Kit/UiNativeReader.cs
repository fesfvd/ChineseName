using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit;

/// <summary>
/// 按页启用的原版素材皮肤；只借 Sprite，不克隆/注册原版窗口和回调。
/// 国史与两扇宽窗用它换窗框、按钮；往昔之国页签只取同一套精灵做行尾徽章。
/// </summary>
internal static class UiNativeReader
{
    private static Sprite _frame;
    private static Sprite _button;

    internal static void Apply(UiWindow pWindow)
    {
        if (_frame == null) _frame = FindSprite("windowBig");
        // 不重建 Sprite：windowBig 打包在 SpriteAtlasUI 里，rect 与图集取样区不是一回事，
        // Sprite.Create 会取到图集空白区（整窗透明）。直接借原版精灵，九宫格边沿用原版
        // 的 99/111/111/126，大窗下与原版窗口同一套拉伸关系。
        if (_frame == null) return;
        Image image = pWindow.Frame.GetComponent<Image>();
        image.sprite = _frame;
        image.type = Image.Type.Sliced;
        image.color = Color.white;
        Transform paper = pWindow.Frame.Find("cn_window_paper");
        if (paper != null) paper.gameObject.SetActive(false);
        Button close = pWindow.Frame.Find("cn_window_close").GetComponent<Button>();
        StyleButton(close);
    }

    internal static void StyleButton(Button pButton)
    {
        if (_button == null) _button = FindSprite("buttonLong");
        Image image = pButton.GetComponent<Image>();
        if (_button != null)
        {
            image.sprite = _button;
            image.type = Image.Type.Sliced;
            image.color = UiPalette.ReaderButtonTint;
        }
        pButton.colors = UiPalette.PlateTint();
        Text text = pButton.GetComponentInChildren<Text>();
        text.resizeTextForBestFit = false;
        text.fontSize = UiPalette.ReaderDetailSize;
        text.color = UiPalette.ReaderText;
        Transform rule = pButton.transform.Find("cn_rule");
        if (rule != null) rule.gameObject.SetActive(false);
    }

    private static readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>();

    // 按钮类素材在 Resources 里有键（ui/buttonlong），图集内的窗框没有独立键，
    // 只能从已加载的原版 prefab 引用里按名找；两者都只查一次，缺料只警告一次。
    private static Sprite FindSprite(string pName)
    {
        Sprite cached;
        if (_sprites.TryGetValue(pName, out cached)) return cached;
        Sprite found = Resources.Load<Sprite>("ui/" + pName.ToLowerInvariant());
        if (found == null)
            foreach (Sprite sprite in Resources.FindObjectsOfTypeAll<Sprite>())
                if (sprite.name == pName) { found = sprite; break; }
        if (found == null) Debug.LogWarning("[CN_UI] 原版阅读素材未就绪：" + pName);
        _sprites[pName] = found;
        return found;
    }
}
