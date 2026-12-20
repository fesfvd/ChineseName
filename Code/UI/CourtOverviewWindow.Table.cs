using System.Collections.Generic;
using System.Linq;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed partial class CourtOverviewWindow
{
    private readonly Dictionary<object, Image> _rows = new();
    private Image _highlight;
    private Color _originalColor;

    private string[] Filters() => (_book switch
    {
        Book.Cities => L("city_filters", "全部城池|文武皆反|文武异向|地方离心|兼任与缺位"),
        Book.Royals => L("kin_filters", "全部人物|本朝宗室|外戚"),
        Book.Clans => L("clan_filters", "全部氏族|宗室与外戚|异姓诸族"),
        _ => L("army_filters", "全部军团|京师禁军|地方军团")
    }).Split('|');

    private IEnumerable<object> Entries()
    {
        switch (_book)
        {
            case Book.Cities:
                var cities = _court.Cities.Where(city => Include(city) && Match(city.Name, city.Governor?.Name,
                    city.Officer?.Name, city.Governor?.Clan?.Name, city.Officer?.Clan?.Name, city.Army?.Name));
                return _sorted ? cities.OrderBy(city => city.Loyalty ?? int.MaxValue) : cities;
            case Book.Royals:
                var people = _court.Royals.Where(person => (_filterIndex == 0 ||
                    (_filterIndex == 1 ? person.Royal : person.Clan?.InLaw == true)) &&
                    (Match(person.Name, person.Title, person.Relation, person.Clan?.Name, person.City?.Name) || Match(person.Branch)));
                return _sorted ? people.OrderByDescending(person => person.Age) : people;
            case Book.Clans:
                return ClanEntries();
            default:
                var armies = _court.Armies.Where(army => (_filterIndex == 0 || army.IsGuard == (_filterIndex == 1)) &&
                    Match(army.Name, army.Commander?.Name, army.Commander?.Clan?.Name, army.City?.Name));
                return _sorted ? armies.OrderByDescending(army => army.Troops) : armies;
        }
    }

    private bool Include(CourtCity city)
    {
        var civil = city.GovernorLoyalty?.Stance ?? LocalOfficeStance.Unknown;
        var military = city.OfficerLoyalty?.Stance ?? LocalOfficeStance.Unknown;
        return _filterIndex switch
        {
            1 => !city.Combined && civil == LocalOfficeStance.Opposition && military == LocalOfficeStance.Opposition,
            2 => !city.Combined && civil != LocalOfficeStance.Unknown && military != LocalOfficeStance.Unknown && civil != military,
            3 => city.Loyalty < 0,
            4 => city.Combined || city.Governor == null || city.Officer == null,
            _ => true
        };
    }

    private static string Affiliation(CourtClan clan) => clan.Imperial ? L("imperial_house", "皇室") :
        clan.Royal ? L("royal_house", "王室") :
        clan.InLaw ? L("in_law", "外戚") : string.Empty;

    private string Share(int troops) => _court.Troops == 0 ? "—" : (100d * troops / _court.Troops).ToString("0.#") + "%";

    private static RectTransform Block(Transform parent, string name, float left, float top, float width, float height, Color color)
    {
        var block = new GameObject(name, typeof(RectTransform), typeof(Image));
        block.transform.SetParent(parent, false);
        var rect = (RectTransform)block.transform;
        UiKit.TopLeft(rect, left, top, width, height);
        var image = block.GetComponent<Image>();
        image.raycastTarget = false;
        image.color = color;
        return rect;
    }

    private static Text Caption(Transform parent, string value, Color color, float left, float top, float width, float height,
        int size = UiPalette.ReaderNoteSize, TextAnchor align = TextAnchor.MiddleCenter)
    {
        var label = UiKit.TextAt(parent, value, size, align, color, left, top, width, height);
        label.raycastTarget = false;
        label.supportRichText = false;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Truncate;
        return label;
    }

    private static Color Attitude(LocalOfficeLoyaltyBreakdown? score) => score?.Stance switch
    {
        LocalOfficeStance.Court => UiPalette.SlabAlive,
        LocalOfficeStance.Opposition => UiPalette.Negative,
        LocalOfficeStance.Compare => UiPalette.SlabGold,
        _ => UiPalette.SlabInkMuted
    };

    private void DrawTable(List<object> rows)
    {
        _rows.Clear();
        _highlight = null;
        var (titles, weights) = _book switch
        {
            Book.Cities => (L("city_cols", "城池|忠诚|太守|都尉|兵员"), new[] { 22, 12, 27, 27, 12 }),
            Book.Royals => (L("kin_cols", "人物|身份|年龄|与君主的关系"), new[] { 34, 27, 12, 27 }),
            Book.Clans => ClanColumns(),
            _ => (L("army_cols", "军团|驻城|统领|老兵|兵员"), new[] { 30, 18, 28, 12, 12 })
        };
        string[] labels = titles.Split('|');
        float width = _head.sizeDelta.x;
        bool compact = width < 470f;
        float height = compact ? 86f : 60f;
        var offsets = new float[weights.Length + 1];
        var columns = new (float Inset, float Available, bool ShowIcon)[weights.Length];
        for (int index = 0; index < weights.Length; index++)
        {
            float space = width * weights[index] / 100f;
            offsets[index + 1] = offsets[index] + space;
            bool illustrated = index == 0 && !(_book == Book.Clans && _clanView == ClanView.Estates) ||
                (_book == Book.Cities && (index == 2 || index == 3)) || (_book == Book.Armies && index == 2);
            bool showIcon = illustrated && space >= 120f;
            float inset = showIcon ? 45f : 3f;
            float available = space - inset - 3f;
            columns[index] = (inset, available, showIcon);
            float labelInset = showIcon ? inset : 0f;
            Caption(_head, labels[index], UiPalette.SlabGold, offsets[index] + labelInset, 0f,
                space - labelInset, 32f, align: showIcon ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
        }
        foreach (object item in rows)
        {
            var row = Block(_list.content, "cn_court_record", 0f, 0f, width, height,
                _rows.Count % 2 == 0 ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven);
            var layout = row.gameObject.AddComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = height;
            layout.preferredWidth = width;
            _rows.Add(item, row.GetComponent<Image>());
            switch (item)
            {
                case CourtCity city:
                    Cell(0, city, city.Name, city.IsCapital ? L("capital", "京师") : null, UiPalette.SlabGold, art: city);
                    Color alertColor = LocalAreaLoyaltyPatch.AlertColor(city.Alert);
                    Cell(1, city, Count(city.Loyalty), LocalAreaLoyaltyPatch.AlertText(city.Alert), alertColor, alertColor);
                    Official(2, city.Governor, city.GovernorLoyalty);
                    if (city.Combined) Cell(3, city.Governor, L("combined", "太守兼任"), Standing(city.OfficerLoyalty),
                        Attitude(city.OfficerLoyalty), UiPalette.SlabGold);
                    else Official(3, city.Officer, city.OfficerLoyalty);
                    Cell(4, (object)city.Army ?? city, city.Army?.Troops.ToString() ?? "—");
                    break;
                case CourtPerson person:
                    Cell(0, person, person.Name, person.Clan?.Name, UiPalette.SlabInkMuted, art: person);
                    Cell(1, person, person.Title ?? "—");
                    Cell(2, person, person.Age.ToString());
                    Cell(3, person, person.Relation ?? Unknown);
                    break;
                case CourtClan clan:
                    Cell(0, clan, clan.Name, EstateName(clan.PedigreeTier) + " " +
                        (_clanView == ClanView.Power ? L("renown", "本支声望") + " " + clan.Renown : Affiliation(clan)), UiPalette.SlabGold, art: clan);
                    if (_clanView == ClanView.Residents)
                    {
                        Cell(1, clan, clan.Population.ToString());
                        Cell(2, clan, clan.CityCount.ToString());
                        Cell(3, clan, clan.Governors + " / " + clan.Commanders);
                        Cell(4, clan, clan.Renown.ToString());
                    }
                    else
                    {
                        Cell(1, clan, clan.Governors.ToString(), Ratio(clan.Governors, GovernorSeats));
                        Cell(2, clan, clan.Commanders.ToString(), Ratio(clan.Commanders, CommanderSeats));
                        Cell(3, clan, clan.Troops.ToString());
                        Cell(4, clan, Share(clan.Troops));
                    }
                    break;
                case CourtEstate estate:
                    Cell(0, estate, EstateName(estate.Tier));
                    Cell(1, estate, estate.Tier > 0 ? estate.ClanCount.ToString() : "—");
                    var population = Cell(2, estate, estate.Population.ToString(), Ratio(estate.Population, _court.Population));
                    Meter(population, estate.Population, _court.Population, UiPalette.SlabAlive);
                    Cell(3, estate, estate.Governors.ToString());
                    Cell(4, estate, estate.Commanders.ToString());
                    var power = Cell(5, estate, Share(estate.Troops), estate.Troops.ToString());
                    Meter(power, estate.Troops, _court.Troops, UiPalette.SlabGold);
                    break;
                case CourtArmy army:
                    Cell(0, army, army.Name, army.IsGuard ? UiKit.Localize("trait_cn_capital_guard", "禁军") : null,
                        UiPalette.SlabGold, art: army);
                    Cell(1, army.City, army.City.Name);
                    Official(2, army.Commander, army.City.OfficerLoyalty);
                    Cell(3, army, Count(army.Veterans));
                    Cell(4, army, army.Troops.ToString());
                    break;
            }

            void Meter(RectTransform cell, int value, int total, Color color)
            {
                if (total <= 0) return;
                float length = cell.sizeDelta.x - 12f;
                var track = Block(cell, "share", 6f, height - 5f, length, 3f, UiPalette.SlabDeep);
                if (value > 0) Block(track, "fill", 0f, 0f, length * Mathf.Clamp01((float)value / total), 3f, color);
            }

            void Official(int column, CourtPerson holder, LocalOfficeLoyaltyBreakdown? score)
            {
                string detail = holder == null ? null : Standing(score);
                Cell(column, (object)holder ?? item, holder?.Name ?? Vacant, detail, Attitude(score),
                    holder == null ? UiPalette.SlabInkFaint : UiPalette.SlabInk, holder);
            }

            RectTransform Cell(int column, object target, string title, string subtitle = null, Color? hint = null,
                Color? ink = null, object art = null)
            {
                float space = offsets[column + 1] - offsets[column];
                var cell = Block(row, "cell", offsets[column], 0f, space, height, Color.clear);
                var face = cell.GetComponent<Image>();
                face.raycastTarget = true;
                var button = cell.gameObject.AddComponent<Button>();
                button.targetGraphic = face;
                button.onClick.AddListener(() =>
                {
                    _history.Clear();
                    if (target != item) _history.Push((item, 1f));
                    Show(target);
                });
                var (inset, available, showIcon) = columns[column];
                var align = showIcon ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
                if (art != null && showIcon)
                {
                    float iconSize = art is CourtClan ? 38f : 32f;
                    Emblem(cell, art, (inset - iconSize) / 2f, (height - iconSize) / 2f, iconSize);
                }
                bool two = !string.IsNullOrEmpty(subtitle);
                int size = compact ? UiPalette.ReaderNoteSize : UiPalette.ReaderDetailSize;
                float subHeight = compact ? 42f : 24f;
                if (two || art != null) title = UiTextFit.Fit(title, null, available, size);
                Caption(cell, title, ink ?? UiPalette.SlabInk, inset, 0f, available, two ? height - subHeight : height, size, align);
                if (two) Caption(cell, subtitle, hint ?? UiPalette.SlabInkMuted, inset, height - subHeight, available,
                    subHeight, UiPalette.ReaderNoteSize, align);
                return cell;
            }
        }
    }

    private void Emblem(Transform parent, object item, float left, float top, float size)
    {
        if (item is CourtPerson person) { Portrait(parent, person, left, top, size); return; }
        if (item is CourtClan clan)
        {
            ClanEmblem.Draw(parent, clan.Id, null, left, top, size);
            return;
        }
        var image = Block(parent, "icon", left, top, size, size, Color.white).GetComponent<Image>();
        image.sprite = SpriteTextureLoader.getSprite(item is CourtCity ? "ui/Icons/iconCitySelect" : "ui/Icons/iconArmy")
            ?? SpriteTextureLoader.getSprite("ui/Icons/iconKingdomList");
        image.preserveAspect = true;
        image.enabled = image.sprite != null;
    }
}
