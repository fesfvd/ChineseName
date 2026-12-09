using System.Globalization;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>原版军队行的忠心格，全部军队与本国军队共用。</summary>
internal sealed class ArmyListOfficerLoyalty : MonoBehaviour
{
    private ArmyListElement _row;
    private CountUpOnClick _counter;
    private Text _value;
    private UiRowTip _tip;
    private float _nextRefresh;

    internal static void Bind(ArmyListElement row, CountUpOnClick renown)
    {
        ArmyListOfficerLoyalty loyalty = row.GetComponent<ArmyListOfficerLoyalty>();
        if (loyalty == null) loyalty = row.gameObject.AddComponent<ArmyListOfficerLoyalty>();
        loyalty._row = row;
        if (loyalty._value == null) loyalty.BindValue(renown);
        loyalty.Refresh();
    }

    private void BindValue(CountUpOnClick renown)
    {
        GameObject cell = renown.gameObject;
        _counter = renown;
        _value = renown.getText();

        // 保留原计数器供原版 show 重用，停用声望动画和提示。
        TipButton nativeTip = cell.GetComponent<TipButton>();
        nativeTip.enabled = false;
        Destroy(nativeTip);
        EventTrigger trigger = cell.GetComponent<EventTrigger>();
        if (trigger != null) Destroy(trigger);
        cell.GetComponent<Button>().onClick = new Button.ButtonClickedEvent();
        _tip = UiRowTip.Attach(cell, string.Empty, string.Empty);
        cell.transform.Find("Container/Icon").GetComponent<Image>().sprite =
            SpriteTextureLoader.getSprite("ui/Icons/iconCaptain");
    }

    private void LateUpdate()
    {
        if (_row != null && Time.unscaledTime >= _nextRefresh) Refresh();
    }

    private void Refresh()
    {
        _nextRefresh = Time.unscaledTime + ArmyHistoryWindowView.OfficerLoyaltyRefreshSeconds;
        LocalOfficeLoyaltyBreakdown? loyalty = LocalOfficeLoyaltyService.Read(_row.meta_object);
        string summary = ArmyHistoryWindowView.FormatOfficerLoyalty(loyalty);
        string value = !loyalty.HasValue ? summary :
            loyalty.Value.Total.HasValue ? loyalty.Value.Total.Value.ToString(CultureInfo.InvariantCulture) :
            loyalty.Value.KnownSubtotal.ToString(CultureInfo.InvariantCulture) + "?";
        string label = UiKit.Localize(ArmyHistoryWindowView.OfficerLoyaltyLabel, "都尉忠心");
        _counter.enabled = false;
        _value.text = value;
        _value.color = loyalty?.Stance switch
        {
            LocalOfficeStance.Court => UiPalette.Positive,
            LocalOfficeStance.Opposition => UiPalette.Negative,
            _ => UiPalette.Muted
        };
        _tip.title = label + " · " + summary;
        _tip.description = ArmyHistoryWindowView.FormatOfficerLoyaltyDetails(loyalty);
    }

    private void OnDisable()
    {
        _row = null;
    }
}
