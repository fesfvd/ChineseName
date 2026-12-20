using System.Collections.Generic;
using System.Text;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>一个人物窗口拥有一份名衔和快照；统计行仍归原版对象池。</summary>
internal sealed class PersonIdentityPanel : MonoBehaviour
{
    private const float HeadingGap = 7f;

    private UnitWindow _window;
    private Actor _actor;
    private PersonIdentityProfile _profile;
    private PersonIdentityRows _rows;
    private RectTransform _root;
    private RectTransform _windowBackground;
    private Text _heading;
    private UiRowTip _tip;
    private float _nextRefresh;

    internal static PersonIdentityPanel Bind(UnitWindow pWindow)
    {
        var panel = pWindow.GetComponent<PersonIdentityPanel>();
        if (panel == null) panel = pWindow.gameObject.AddComponent<PersonIdentityPanel>();
        panel._window = pWindow;
        panel.Refresh();
        return panel;
    }

    internal static void BuildRows(UnitWindow pWindow)
    {
        PersonIdentityPanel panel = Bind(pWindow);
        if (!PersonIdentityService.IsApplicable(SelectedUnit.unit)) return;
        KeyValueField first = PersonIdentityPanelPatch.AddRow(pWindow, PersonIdentityRows.Keys[0]);
        if (first == null) return;
        var rows = first.transform.parent.GetComponent<PersonIdentityRows>();
        if (rows == null) rows = first.transform.parent.gameObject.AddComponent<PersonIdentityRows>();
        panel._rows = rows;
        rows.Build(pWindow, first);
        rows.Refresh(panel._profile);
    }

    private void LateUpdate()
    {
        Actor current = SelectedUnit.unit;
        if (current != _actor || Time.unscaledTime >= _nextRefresh) Refresh();
        PlaceHeading();
    }

    private void Refresh()
    {
        _nextRefresh = Time.unscaledTime + 0.5f;
        _actor = SelectedUnit.unit;
        _profile = PersonIdentityService.Read(_actor);
        _rows?.Refresh(_profile);
        string heading = _profile.ComposeDisplayHeading();
        if (string.IsNullOrEmpty(heading))
        {
            HideHeading();
            return;
        }
        EnsureHeading();
        if (_heading == null) return;
        _heading.text = heading;
        _tip.title = UiKit.Localize("cn_person_heading", "衔号");
        _tip.description = PersonIdentityRows.DescribeTitles(_profile);
        _heading.gameObject.SetActive(true);
        PlaceHeading();
    }

    private void EnsureHeading()
    {
        if (_heading != null || _window == null) return;
        ScrollWindow window = _window.GetComponentInParent<ScrollWindow>();
        _root = window != null ? window.transform as RectTransform : null;
        if (_root == null || _root.childCount == 0) return;
        // ScrollWindow.init 也以第一个子节点作为窗体背景。
        _windowBackground = _root.GetChild(0) as RectTransform;
        if (_windowBackground == null) return;
        _heading = UiKit.Label(_root, string.Empty, UiPalette.PersonHeadingSize, TextAnchor.MiddleCenter,
            UiPalette.Gold, 0f, 0f, UiFontRole.Title);
        _heading.gameObject.name = "cn_person_identity_heading";
        _heading.supportRichText = false;
        _heading.horizontalOverflow = HorizontalWrapMode.Overflow;
        _heading.raycastTarget = true;

        LayoutElement layout = _heading.GetComponent<LayoutElement>();
        layout.ignoreLayout = true;
        layout.minHeight = layout.preferredHeight = -1f;
        RectTransform rect = _heading.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0f);
        _tip = UiRowTip.Attach(_heading.gameObject, string.Empty, string.Empty);
    }

    private void PlaceHeading()
    {
        if (_heading == null || !_heading.gameObject.activeSelf || _root == null || _window == null) return;
        NameInput name = _window.name_input;
        RectTransform anchor = name?.inputField != null
            ? name.inputField.transform as RectTransform : name?.textField?.rectTransform;
        if (anchor == null || !anchor.gameObject.activeInHierarchy || anchor.rect.width <= 1f)
        {
            _heading.enabled = false;
            return;
        }
        Vector3 nameTop = _root.InverseTransformPoint(anchor.TransformPoint(
            new Vector3(anchor.rect.center.x, anchor.rect.yMax, 0f)));
        Rect background = _windowBackground.rect;
        float frameTop = _root.InverseTransformPoint(_windowBackground.TransformPoint(
            new Vector3(background.center.x, background.yMax, 0f))).y;
        float left = _root.InverseTransformPoint(_windowBackground.TransformPoint(
            new Vector3(background.xMin, background.center.y, 0f))).x;
        float right = _root.InverseTransformPoint(_windowBackground.TransformPoint(
            new Vector3(background.xMax, background.center.y, 0f))).x;
        // 名衔位于窗框上方，整段可用主框全宽。提示命中区只跟随实际文字。
        float width = right - left;
        _heading.enabled = width > 1f;
        if (!_heading.enabled) return;

        RectTransform rect = _heading.rectTransform;
        float textWidth = Mathf.Ceil(_heading.preferredWidth) + 2f;
        float scale = Mathf.Min(1f, width / textWidth);
        rect.sizeDelta = new Vector2(textWidth, Mathf.Ceil(_heading.preferredHeight) + 2f);
        rect.localScale = new Vector3(scale, scale, 1f);
        float headingBottom = Mathf.Max(frameTop, nameTop.y) + HeadingGap;
        rect.anchoredPosition = new Vector2((left + right) * 0.5f - _root.rect.center.x, headingBottom - _root.rect.center.y);
        rect.SetAsLastSibling();
    }

    private void HideHeading()
    {
        if (_heading != null) _heading.gameObject.SetActive(false);
        if (_tip == null) return;
        _tip.title = string.Empty;
        _tip.description = string.Empty;
    }

    private void OnDisable()
    {
        _actor = null;
        _profile = null;
        _rows = null;
        HideHeading();
    }

    private void OnDestroy()
    {
        if (_heading != null) Destroy(_heading.gameObject);
    }
}

/// <summary>
/// 绑定在原版 StatsRowsContainer 上，同它一起停用和清引用。
/// 刷新只改已分配行；停用后不能触碰已归还原版池的对象。
/// </summary>
internal sealed class PersonIdentityRows : MonoBehaviour
{
    internal static readonly string[] Keys =
    {
        "cn_person_occupation", "cn_person_current_work", "cn_person_secular_identity",
        "cn_person_clan_identity", "cn_person_rulership",
        "cn_person_civil_office", "cn_person_military_office", "cn_person_civil_rank",
        "cn_person_military_rank", "cn_person_peerage", "cn_person_honorific", "cn_career29_bibliography",
        "cn_career29_pen_peerage", "cn_person_birth_parents", "cn_person_adoptive_parents"
    };

    private static readonly PersonIdentityAxis[] Axes =
    {
        PersonIdentityAxis.Occupation, PersonIdentityAxis.CurrentWork, PersonIdentityAxis.SocialEstate,
        PersonIdentityAxis.ClanRole, PersonIdentityAxis.Rulership,
        PersonIdentityAxis.CivilOffice, PersonIdentityAxis.MilitaryOffice, PersonIdentityAxis.CivilRank,
        PersonIdentityAxis.MilitaryRank, PersonIdentityAxis.Peerage, PersonIdentityAxis.Honorific,
        PersonIdentityAxis.Bibliography
    };

    private readonly List<KeyValueField> _rows = new List<KeyValueField>();
    private readonly bool[] _visible = new bool[Keys.Length];
    private (long actor, int revision) _bibliographyKey = (-1, -1);
    private int _bookCount;

    internal void Build(UnitWindow pWindow, KeyValueField pFirst)
    {
        _rows.Clear();
        _rows.Add(pFirst);
        for (int i = 1; i < Keys.Length; i++)
            _rows.Add(PersonIdentityPanelPatch.AddRow(pWindow, Keys[i]));
        // 这组信息先于生日和当下任务；原版仍决定整组行的启用时序。
        for (int i = _rows.Count - 1; i >= 0; i--)
            if (_rows[i] != null) _rows[i].transform.SetAsFirstSibling();
    }

    internal void Refresh(PersonIdentityProfile pProfile)
    {
        if (pProfile == null || _rows.Count == 0) return;
        bool applicable = PersonIdentityService.IsApplicable(SelectedUnit.unit);
        for (int i = 0; i < _rows.Count; i++)
        {
            KeyValueField row = _rows[i];
            if (row == null) continue;
            if (i >= Axes.Length)
            {
                _visible[i] = i == Axes.Length ? BindPeerageDecree(row, SelectedUnit.unit)
                    : BindParentage(row, SelectedUnit.unit, Keys[i], i == Axes.Length + 1);
                if (row.gameObject.activeSelf != _visible[i]) row.gameObject.SetActive(_visible[i]);
                continue;
            }
            PersonIdentityAxis axis = Axes[i];
            string value = axis == PersonIdentityAxis.Bibliography ? BibliographyCount(pProfile.ActorId) : pProfile.Join(axis);
            bool visible = applicable && (i < 4 || !string.IsNullOrEmpty(value));
            _visible[i] = visible;
            row.value.text = string.IsNullOrEmpty(value)
                ? UiKit.Localize(i == 1 ? "cn_person_no_work" : "cn_person_unassigned",
                    i == 1 ? "暂无分工" : "未定")
                : value;
            string label = UiKit.Localize(Keys[i], row.name_text.text);
            row.name_text.text = label;
            string fullValue = row.value.text;
            row.setMetaForTooltip(MetaType.None, -1L, "tip", () => new TooltipData
            {
                tip_name = label,
                tip_description = DescribeHistory(pProfile.ActorId, axis, fullValue)
            });
            if (row.gameObject.activeSelf != visible) row.gameObject.SetActive(visible);
        }
    }

    private static bool BindParentage(KeyValueField row, Actor actor, string key, bool birth)
    {
        if (!LineageLedger.WorldReady || !PersonIdentityService.IsApplicable(actor)) return false;
        long id = actor.data.id;
        HouseAdoptionRecord adoption = LineageLedger.AdoptionOf(id);
        actor.data.get(DataS.adopted_from_clan, out long original, -1L);
        if (adoption == null && original < 0) return false;

        LineageLedger.Graph.TryGet(id, out var node);
        long father = birth ? node.father : adoption?.fatherId ?? -1L;
        long mother = birth ? node.mother : adoption?.motherId ?? -1L;
        string label = UiKit.Localize(key, birth ? "生父母" : "嗣父母");
        string parents = CareerHistoryText29.Format("adoption_parents", "父 {0} · 母 {1}", NameOf(father), NameOf(mother));
        string history = birth ? string.Empty : adoption != null
            ? CareerHistoryText29.Dated(adoption.year, CareerHistoryText29.Adoption(adoption, RecordedName))
            : CareerHistoryText29.Format("adoption_legacy", "自{0}入继，嗣亲未载。", ClanIndexData.PeerName(original));
        row.name_text.text = label;
        row.value.text = parents;
        row.on_click_value = null;
        row.setMetaForTooltip(MetaType.None, -1L, "tip", () => new TooltipData
        {
            tip_name = label,
            tip_description = history.Length == 0 ? parents : parents + "\n" + history
        });
        return true;

        string NameOf(long person) => CareerHistoryText29.AdoptionName(person, RecordedName);
        string RecordedName(long person) => LineageLedger.PersonDisplayName(person, null);
    }

    private static bool BindPeerageDecree(KeyValueField row, Actor actor)
    {
        if (!PersonIdentityService.IsApplicable(actor) || actor.isKing() ||
            !HeavenlyPenModal.TryGetPeerageCourt(actor.kingdom, out long kingdomId, out int dynastyIndex)) return false;
        long actorId = actor.data.id;
        string actorName = actor.name;
        string title = HeavenlyPenModal.PeerageActionLabel;
        row.name_text.text = title;
        row.value.text = CareerHistoryText29.L("pen_peerage_open", "开敕令");
        row.setMetaForTooltip(MetaType.None, -1L, "tip", () => new TooltipData
        {
            tip_name = title,
            tip_description = CareerHistoryText29.L("pen_peerage_hint", "先核对人选和敕令，再确认落笔。")
        });
        row.on_click_value = () => HeavenlyPenModal.OpenPeerage(row.transform, kingdomId, dynastyIndex,
            actorId, actorName, false, () => SelectedUnit.unit == actor && row.gameObject.activeInHierarchy);
        return true;
    }

    private string BibliographyCount(long actorId)
    {
        if (!LineageLedger.WorldReady) return string.Empty;
        var key = (actorId, LineageLedger.HistoryRevision);
        if (_bibliographyKey != key)
        {
            _bibliographyKey = key;
            _bookCount = LineageLedger.GetBooksByAuthor29(actorId).Count;
        }
        return _bookCount == 0 ? string.Empty : CareerHistoryText29.Format("book_count", "{0}部", _bookCount);
    }

    private static string DescribeHistory(long actorId, PersonIdentityAxis axis, string value)
    {
        Actor actor = SelectedUnit.unit;
        if (actor?.data?.id != actorId) return value;
        if (axis == PersonIdentityAxis.MilitaryOffice || axis == PersonIdentityAxis.CivilOffice)
        {
            City city = axis == PersonIdentityAxis.MilitaryOffice ? actor.army?.getCity() : actor.city;
            string countryName = actor.kingdom?.name;
            string cityName = city?.name;
            if (!string.IsNullOrWhiteSpace(cityName) && !value.Contains(cityName)) value = cityName + " · " + value;
            if (!string.IsNullOrWhiteSpace(countryName) && !value.Contains(countryName)) value = countryName + " · " + value;
            return value;
        }
        if (!LineageLedger.WorldReady) return value;
        if (axis == PersonIdentityAxis.Bibliography)
        {
            var books = new List<string>();
            foreach (BookRecord29 book in LineageLedger.GetBooksByAuthor29(actorId))
            {
                string text = CareerHistoryText29.Book(book, false);
                City city = book.storageCityId >= 0 ? World.world?.cities?.get(book.storageCityId) : null;
                if (!book.destroyed && city?.data != null && !string.IsNullOrWhiteSpace(city.name))
                    text += CareerHistoryText29.Format("book_held", "藏于{0}。", city.name);
                books.Add(CareerHistoryText29.Dated(book.writtenYear, text));
            }
            return string.Join("\n", books);
        }
        if (axis != PersonIdentityAxis.Peerage && axis != PersonIdentityAxis.CivilRank &&
            axis != PersonIdentityAxis.MilitaryRank && axis != PersonIdentityAxis.Honorific) return value;
        var textLines = new List<string>();
        var series = new CareerHistoryText29.AwardSeries();
        if (axis == PersonIdentityAxis.Peerage)
        {
            if (!CareerHistoryText29.ShowPeerages) return value;
            foreach (PeerageEvent29 item in LineageLedger.Peerages29(actorId))
                textLines.Add(CareerHistoryText29.Dated(item.year, CareerHistoryText29.Peerage(item, item.actorId != actorId, series)));
            return textLines.Count == 0 ? value : string.Join("\n", textLines);
        }
        foreach (HonorEvent29 honor in LineageLedger.Honors29(actorId))
        {
            PersonIdentityAxis actual = honor.kind == HonorKind29.Civil ? PersonIdentityAxis.CivilRank
                : honor.kind == HonorKind29.Gallery ? PersonIdentityAxis.Honorific : PersonIdentityAxis.MilitaryRank;
            if (axis == actual)
                textLines.Add(CareerHistoryText29.Dated(honor.year, CareerHistoryText29.Honor(honor, false, series: series)));
        }
        return textLines.Count == 0 ? value : string.Join("\n", textLines);
    }

    private void LateUpdate()
    {
        // 原版协程逐帧启用全部池行；同帧收起无事实的扩展行，避免空行闪现。
        for (int i = 0; i < _rows.Count; i++)
            if (_rows[i] != null && _rows[i].gameObject.activeSelf != _visible[i])
                _rows[i].gameObject.SetActive(_visible[i]);
    }

    internal static string DescribeTitles(PersonIdentityProfile pProfile)
    {
        var text = new StringBuilder();
        foreach (PersonIdentityEntry entry in pProfile.Entries)
        {
            if (entry.Prominence <= 0) continue;
            if (text.Length > 0) text.Append('\n');
            text.Append(entry.Text);
        }
        return text.ToString();
    }

    private void OnDisable() => _rows.Clear();
}
