using Chinese_Name.ui.kit;
using NeoModLoader.General.UI.Prefabs;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 氏族面板的旧门面。真正的实现在 <see cref="UiKit"/> 与 <see cref="UiPalette"/>：
/// 这一层只保留旧签名给既有页面调用，改动一次挪一批，中间态始终可编译。
///
/// 新代码不要再往这里加方法——加进 Kit，并先补 docs/reference/UI_DESIGN_SYSTEM.md 的组件表。
/// 这里唯一留下的业务件是 <see cref="Row"/>：它实例化原版 KeyValueFieldStats 预制体，
/// 属于「借原版控件」而不是我们自己的绘制原语。
/// </summary>
internal static class ClanPanelUi
{
    // 色板转发到 UiPalette：改色只改 UiPalette 一处。
    public static readonly Color TextColor = UiPalette.Text;
    public static readonly Color MutedColor = UiPalette.Muted;
    public static readonly Color GoldColor = UiPalette.Gold;
    public static readonly Color LineColor = UiPalette.Line;
    public static readonly Color RowColor = UiPalette.Row;
    public static readonly Color LacquerColor = UiPalette.Lacquer;
    public static readonly Color LacquerRaisedColor = UiPalette.LacquerRaised;
    public static readonly Color RuleColor = UiPalette.Rule;
    public static readonly Color RuleDimColor = UiPalette.RuleDim;

    /// <summary>1px 发丝线，见 <see cref="UiKit.Hairline"/>。</summary>
    public static Image Hairline(Transform pParent, float pX, float pY, float pWidth, Color pColor)
    {
        return UiKit.Hairline(pParent, pX, pY, pWidth, pColor);
    }

    /// <summary>漆底按钮，见 <see cref="UiKit.Plate"/>。</summary>
    public static Button Plate(Transform pParent, string pName, string pText, float pX, float pY,
                               float pWidth, float pHeight, UnityAction pAction, Color pTextColor,
                               float pFontSize = UiPalette.BodySize)
    {
        return UiKit.Plate(pParent, pName, pText, pX, pY, pWidth, pHeight, pAction, pTextColor, pFontSize);
    }

    /// <summary>文本，见 <see cref="UiKit.Label"/>。</summary>
    public static Text Label(Transform pParent, string pText, int pSize, TextAnchor pAnchor,
                             Color? pColor = null, float pWidth = 0f, float pHeight = UiPalette.DetailLine)
    {
        return UiKit.Label(pParent, pText, pSize, pAnchor, pColor, pWidth, pHeight);
    }

    /// <summary>左上角定位的文本，见 <see cref="UiKit.AnchoredText"/>。</summary>
    public static Text AnchoredText(Transform pParent, string pText, int pSize, TextAnchor pAnchor,
                                    Color pColor, float pX, float pY, float pWidth, float pHeight)
    {
        return UiKit.AnchoredText(pParent, pText, pSize, pAnchor, pColor, pX, pY, pWidth, pHeight);
    }

    private static KeyValueField _row_prefab;
    private static bool _row_prefab_loaded;

    /// <summary>
    /// 原版统计行。加载失败时返回 null，调用方退回到自绘两列。
    /// </summary>
    public static KeyValueField Row(Transform pParent)
    {
        if (!_row_prefab_loaded)
        {
            _row_prefab_loaded = true;
            _row_prefab = Resources.Load<KeyValueField>("ui/KeyValueFieldStats");
        }

        if (_row_prefab == null) return null;

        KeyValueField row = Object.Instantiate(_row_prefab, pParent);
        row.gameObject.SetActive(true);
        row.name_text.text = string.Empty;
        row.value.text = string.Empty;
        if (row.icon != null) row.icon.gameObject.SetActive(false);

        LayoutElement layout = row.GetComponent<LayoutElement>();
        if (layout == null) layout = row.gameObject.AddComponent<LayoutElement>();
        layout.preferredHeight = 16f;
        layout.minHeight = 16f;

        return row;
    }

    /// <summary>竖排容器，见 <see cref="UiKit.Column"/>。</summary>
    public static GameObject Column(Transform pParent, float pWidth, float pSpacing = 1f)
    {
        return UiKit.Column(pParent, pWidth, pSpacing);
    }

    public static void Clear(Transform pParent)
    {
        UiKit.Clear(pParent);
    }

    /// <summary>原版的年份写法：1–13 年。</summary>
    public static string Years(int pFrom, int pTo)
    {
        return UiKit.Years(pFrom, pTo);
    }
}
