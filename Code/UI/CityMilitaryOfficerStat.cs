using Chinese_Name.lineage;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 城市详情统计区的都尉行。行内查询已按用户决定移除：原版城市行放不下第二个头像与文字，
/// 一律进入城市后在此行查看现任、悬停提示与点击开人。
/// </summary>
internal sealed class CityMilitaryOfficerStat : MonoBehaviour
{
    private City _city;
    private KeyValueField _row;
    private UnityAction _nativeHover;
    private UnityAction _nativeClick;
    private float _nextRefresh;

    internal static void Bind(KeyValueField row, City city)
    {
        CityMilitaryOfficerStat entry = row.GetComponent<CityMilitaryOfficerStat>();
        if (entry == null) entry = row.gameObject.AddComponent<CityMilitaryOfficerStat>();
        entry._row = row;
        entry._city = city;
        entry.Refresh();
    }

    private void LateUpdate()
    {
        if (_city == null || Time.unscaledTime < _nextRefresh) return;
        _nextRefresh = Time.unscaledTime + 0.5f;
        Refresh();
    }

    private void Refresh()
    {
        Actor actor = MilitaryOfficerService.Current(_city);
        _row.name_text.text = Chinese_Name.ui.kit.UiKit.Localize(
            MilitaryOfficerTitle.LocaleKey(actor), MilitaryOfficerTitle.Fallback(actor));
        _row.value.text = actor != null ? actor.getName() : LocalizedTextManager.getText(
            _city != null && _city.army != null ? "cn_military_officer_vacant" : "cn_military_officer_no_army",
            null, false);
        _row.setMetaForTooltip(actor != null ? MetaType.Unit : MetaType.None,
            actor != null ? actor.data.id : -1L);
        _nativeHover = _row.on_hover_value;
        _nativeClick = _row.on_click_value;
        _row.on_hover_value = ShowTip;
        _row.on_click_value = ShowPerson;
    }

    private void ShowTip()
    {
        Refresh();
        _nativeHover?.Invoke();
    }

    private void ShowPerson()
    {
        Refresh();
        _nativeClick?.Invoke();
    }

    private void OnDisable()
    {
        _city = null;
        _nativeHover = null;
        _nativeClick = null;
    }
}
