using System;
using System.Collections.Generic;
using System.Linq;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    internal sealed class ImperialAnnalsWindow : MonoBehaviour
    {
        private const float Gap = 9f;
        private const float HeaderHeight = 31f;
        private static ImperialAnnalsWindow _instance;
        private UiWindow _window, _detail, _contents;
        private ImperialAnnalsModel _model;
        private object _world;
        private GameLanguageAsset _language;
        private RectTransform _bar, _left, _middle, _right;
        private RectTransform _leftMotif, _rightMotif;
        private Text _dynastyHeading, _timelineHeading, _detailHeading, _empty;
        private UiToolbar.StoneButton _contentsButton, _foldButton;
        private VirtualRows _axis, _dynasties;
        private bool _wide, _waiting;
        private AnnalsRow _selected, _selectedDynasty;
        private readonly HashSet<(long country, int dynasty)> _folded = new HashSet<(long, int)>();
        private readonly List<AnnalsRow> _visible = new List<AnnalsRow>();
        private readonly Dictionary<(long country, int dynasty), AnnalsRow> _byDynasty =
            new Dictionary<(long country, int dynasty), AnnalsRow>();
        private readonly HashSet<int> _parallelYears = new HashSet<int>();
        private ClanScrollList _detailScroll;
        private ClanScrollList _modalScroll;

        internal static void Open(Transform anchor, long country = -1, int dynasty = -1)
        {
            if (anchor == null) return;
            if (_instance != null) _instance._window.Close();
            UiWindow window = UiWindow.OpenFullscreen(anchor, PlaqueStyle.Plain, L("title", "帝系年表"),
                delegate { _instance = null; });
            if (window == null) return;
            var shell = window.gameObject.AddComponent<ImperialAnnalsWindow>();
            _instance = shell;
            shell._window = window;
            shell._world = LineageLedger.Contexts;
            shell._language = LocalizedTextManager.current_language;
            shell._waiting = !LineageLedger.WorldReady;
            shell.LoadReport();
            shell.Build();
            window.EnableResponsive(shell.Layout);
            AnnalsRow start = shell._model.dynasties.Find(row => row.country == country && row.dynasty == dynasty);
            if (start != null) shell.Jump(start);
        }

        private void LoadReport()
        {
            _model = ImperialAnnalsReport.Build(CountryReadAdapter.Capture(),
                UiKit.Localize("cn_country_unnamed", "无名之国"), ReadLiveReign);
            _byDynasty.Clear();
            foreach (AnnalsRow dynasty in _model.dynasties) _byDynasty[(dynasty.country, dynasty.dynasty)] = dynasty;
            _parallelYears.Clear();
            var countryAtYear = new Dictionary<int, long>();
            foreach (AnnalsRow row in _model.rows)
            {
                if (row.country < 0 || row.dates.first <= 0) continue;
                if (countryAtYear.TryGetValue(row.dates.first, out long country) && row.country != country)
                    _parallelYears.Add(row.dates.first);
                else countryAtYear[row.dates.first] = row.country;
            }
            _visible.Clear();
            _visible.AddRange(_model.rows);
        }

        private static (ReignRecord term, bool vacant) ReadLiveReign(long country)
        {
            Kingdom live = World.world?.kingdoms?.get(country);
            if (live?.data == null) return (null, false);
            if (LineageLedger.TryGetReigningRecord(live, out ReignRecord term)) return (term, false);
            return (null, live.king == null || !live.king.isAlive());
        }

        private void Build()
        {
            _bar = UiToolbar.CreateBar(_window.Content, 0f, 0f, _window.ContentWidth, UiToolbar.BarHeight, "cn_annals_tools");
            _contentsButton = UiToolbar.CompactButton(_bar, "cn_annals_contents", L("dynasties", "历朝"), 8f, 6f, OpenContents);
            _foldButton = UiToolbar.CompactButton(_bar, "cn_annals_fold", string.Empty, 88f, 6f, ToggleDynasty);
            _left = Panel(_window.Content, "cn_annals_left");
            _middle = Panel(_window.Content, "cn_annals_axis");
            _right = Panel(_window.Content, "cn_annals_right");
            _dynastyHeading = Heading(_left, L("dynasties", "历朝"));
            _timelineHeading = Heading(_middle, L("axis", "帝位与大事"));
            _detailHeading = Heading(_right, L("record", "史要"));
            _dynasties = new VirtualRows(_left, 58f, false, Jump);
            _axis = new VirtualRows(_middle, 69f, true, Select);
            _empty = Heading(_middle, string.Empty);
            _detailScroll = CreateDetailScroll(_right);
            _leftMotif = SideMotif(_window.Frame);
            _rightMotif = SideMotif(_window.Frame);
            Layout();
        }

        private void Layout()
        {
            float width = _window.ContentWidth;
            float height = Mathf.Max(80f, _window.ContentHeight - UiToolbar.BarHeight - Gap);
            float top = UiToolbar.BarHeight + Gap;
            _wide = width >= 790f;
            float leftWidth = _wide ? Mathf.Clamp(width * 0.20f, 165f, 235f) : 0f;
            float rightWidth = _wide ? Mathf.Clamp(width * 0.31f, 245f, 420f) : 0f;
            float middleWidth = _wide ? width - leftWidth - rightWidth - 2f * Gap : width;
            float motifTop = _window.Frame.rect.height * 0.5f - 17f;
            UiKit.TopLeft(_leftMotif, 1f, motifTop, 7f, 34f);
            UiKit.TopLeft(_rightMotif, _window.Frame.rect.width - 8f, motifTop, 7f, 34f);
            UiKit.TopLeft(_bar, 0f, 0f, width, UiToolbar.BarHeight);
            UiKit.TopLeft(_left, 0f, top, leftWidth, height);
            UiKit.TopLeft(_middle, _wide ? leftWidth + Gap : 0f, top, middleWidth, height);
            UiKit.TopLeft(_right, width - rightWidth, top, rightWidth, height);
            _left.gameObject.SetActive(_wide);
            _right.gameObject.SetActive(_wide);
            PositionHeading(_dynastyHeading, leftWidth);
            PositionHeading(_timelineHeading, middleWidth);
            PositionHeading(_detailHeading, rightWidth);
            _contentsButton.SetText(L("dynasties", "历朝"));
            _contentsButton.rect.gameObject.SetActive(!_wide && _model.dynasties.Count > 0);
            _foldButton.SetPosition(_wide || !_contentsButton.rect.gameObject.activeSelf ? 8f : _contentsButton.width + 16f, 6f);
            _dynasties.Layout(leftWidth, height);
            _dynasties.SetRows(_model.dynasties, _selectedDynasty);
            _axis.Layout(middleWidth, height);
            _axis.SetRows(_visible, _selected);
            _empty.text = _waiting ? L("loading", "史料载入中") : L("empty", "现有史料未载帝号变迁");
            UiKit.TopLeft(_empty.rectTransform, 10f, HeaderHeight + 4f, Mathf.Max(40f, middleWidth - 20f), 48f);
            _empty.gameObject.SetActive(_visible.Count == 0);
            if (_wide) RenderDetail(_detailScroll, _right, _selected, rightWidth, height, preserveOffset: true);
            UpdateFoldButton();
        }

        private void Jump(AnnalsRow dynasty)
        {
            var key = (dynasty.country, dynasty.dynasty);
            if (_folded.Remove(key)) FilterRows();
            _selectedDynasty = dynasty;
            _selected = dynasty;
            int index = _visible.FindIndex(row => row.country == dynasty.country && row.dynasty == dynasty.dynasty);
            _axis.SetRows(_visible, _selected);
            if (index >= 0) _axis.Jump(index);
            _dynasties.SetRows(_model.dynasties, dynasty);
            UpdateFoldButton();
            if (_wide) RenderDetail(_detailScroll, _right, dynasty, _right.rect.width, _right.rect.height);
        }

        private void Select(AnnalsRow row)
        {
            if (row.kind == AnnalsKind.Dynasty && _folded.Contains((row.country, row.dynasty)))
            {
                Jump(row);
                return;
            }
            _selected = row;
            _byDynasty.TryGetValue((row.country, row.dynasty), out _selectedDynasty);
            _axis.SetRows(_visible, row);
            _dynasties.SetRows(_model.dynasties, _selectedDynasty);
            UpdateFoldButton();
            if (_wide) RenderDetail(_detailScroll, _right, row, _right.rect.width, _right.rect.height);
            else OpenDetail(row);
        }

        private void FilterRows()
        {
            _visible.Clear();
            var shown = new HashSet<(long, int)>();
            foreach (AnnalsRow row in _model.rows)
            {
                var key = (row.country, row.dynasty);
                if (!_folded.Contains(key)) { _visible.Add(row); continue; }
                if (shown.Add(key) && _byDynasty.TryGetValue(key, out AnnalsRow dynasty)) _visible.Add(dynasty);
            }
        }

        private void ToggleDynasty()
        {
            if (_selectedDynasty == null) return;
            var key = (_selectedDynasty.country, _selectedDynasty.dynasty);
            if (_folded.Contains(key)) Jump(_selectedDynasty);
            else
            {
                _folded.Add(key);
                _selected = _selectedDynasty;
                FilterRows();
                Layout();
                int index = _visible.IndexOf(_selectedDynasty);
                if (index >= 0) _axis.Jump(index);
            }
        }

        private void UpdateFoldButton()
        {
            _foldButton.rect.gameObject.SetActive(_selectedDynasty != null);
            if (_selectedDynasty == null) return;
            bool folded = _folded.Contains((_selectedDynasty.country, _selectedDynasty.dynasty));
            _foldButton.SetText(folded ? L("unfold", "展开此朝") : L("fold", "折叠此朝"));
        }

        private void OpenContents()
        {
            if (_contents != null) _contents.Close();
            _contents = UiWindow.OpenModal(_window.Content, L("dynasties", "历朝"), 410f, 570f, () => _contents = null);
            if (_contents == null) return;
            var list = new VirtualRows(_contents.Content, 58f, false, row => { Jump(row); _contents?.Close(); }, 0f);
            list.Layout(_contents.ContentWidth, _contents.ContentHeight);
            list.SetRows(_model.dynasties, _selectedDynasty);
        }

        private void OpenDetail(AnnalsRow row)
        {
            if (_detail != null) _detail.Close();
            _detail = UiWindow.OpenModal(_window.Content, L("record", "史要"), 460f, 605f,
                () => { _detail = null; _modalScroll = null; });
            if (_detail == null) return;
            _modalScroll = CreateDetailScroll(_detail.Content, 0f);
            RenderDetail(_modalScroll, _detail.Content, row, _detail.ContentWidth, _detail.ContentHeight, 0f);
        }

        private static ClanScrollList CreateDetailScroll(RectTransform panel, float top = HeaderHeight)
        {
            ClanScrollList scroll = ClanScrollList.Create(panel, panel, 100f, top, 4f, "cn_annals_detail");
            UiKit.TopLeft((RectTransform)scroll.transform, 0f, top, 100f, 80f);
            return scroll;
        }

        private void RenderDetail(ClanScrollList scroll, RectTransform panel, AnnalsRow row, float width, float height,
            float top = HeaderHeight, bool preserveOffset = false)
        {
            UiKit.TopLeft((RectTransform)scroll.transform, 0f, top, width, Mathf.Max(80f, height - top));
            scroll.SetWidth(width);
            UiKit.Clear(scroll.content);
            if (!preserveOffset) scroll.ResetToTop();
            if (row == null)
            {
                DetailLine(scroll, L("select", "选择朝代、任期或大事查阅"), UiPalette.SlabInkMuted);
                return;
            }

            DetailLine(scroll, Title(row), UiPalette.SlabGold, 19);
            DetailLine(scroll, Dates(row.dates), UiPalette.SlabInkMuted);
            if (row.country >= 0 && row.kind != AnnalsKind.Dynasty && _parallelYears.Contains(row.dates.first))
                DetailLine(scroll, L("parallel_year", "诸国同年并记"), UiPalette.SlabInkMuted);
            if (!string.IsNullOrEmpty(row.name) && row.kind != AnnalsKind.Dynasty) DetailLine(scroll, row.name, UiPalette.SlabInk);
            if (!string.IsNullOrEmpty(row.person) && row.kind != AnnalsKind.Reign) DetailLine(scroll, row.person, UiPalette.SlabInk);
            if (!string.IsNullOrEmpty(row.place)) DetailLine(scroll, row.place, UiPalette.SlabInk);
            if (!string.IsNullOrEmpty(row.relatedName)) DetailLine(scroll, row.relatedName, UiPalette.SlabInk);
            if (!string.IsNullOrEmpty(row.relationship)) DetailLine(scroll, row.relationship, UiPalette.SlabInk);
            if (!string.IsNullOrEmpty(row.posthumous)) DetailLine(scroll, row.posthumous, UiPalette.SlabInk);
            WarRecord war = row.warId >= 0 ? LineageLedger.Wars().FirstOrDefault(item => item?.id == row.warId) : null;
            if (war != null)
            {
                DetailLine(scroll, string.IsNullOrEmpty(war.name) ? L("war_record", "战事记载") : war.name, UiPalette.SlabGold);
                if (war.ended)
                    DetailLine(scroll, Dates(new AnnalsYears(war.startUnknown ? -1 : war.startYear, war.endYear)), UiPalette.SlabInkMuted);
                else DetailLine(scroll, L("war_ongoing", "战事未结"), UiPalette.SlabInkMuted);
                if (!string.IsNullOrEmpty(war.attackerName)) DetailLine(scroll, war.attackerName, UiPalette.SlabInk);
                if (!string.IsNullOrEmpty(war.defenderName)) DetailLine(scroll, war.defenderName, UiPalette.SlabInk);
            }
            if (row.kind == AnnalsKind.Reign)
            {
                int years = ChronicleText.ReignYears(row.dates.first, row.dates.last);
                DetailLine(scroll, years > 0 ? string.Format(L("reign_years", "全任 {0} 年"), years) : L("reign_unknown", "全任起讫失载"),
                    UiPalette.SlabInk);
            }
            if (row.imperial.Count > 0)
            {
                DetailLine(scroll, string.Format(L("imperial_years", "可考帝位 {0} 年"), row.ImperialYears), UiPalette.SlabGold);
                foreach (AnnalsYears term in row.imperial) DetailLine(scroll, Dates(term), UiPalette.SlabInk);
            }
            if (row.actorId > 0)
                DetailButton(scroll, L("person", "人物详录"), () => CareerDetailsModal.Open(panel, row.actorId, _model.now, row.person));
            if (row.country >= 0 && row.dynasty > 0)
            {
                DetailButton(scroll, L("country_history", "详阅国史"), () => CountryHistoryWindow.OpenPolity(row.country, row.dynasty, panel));
                DetailButton(scroll, L("reign_history", "展读本纪"), () => ChronicleWindow.OpenHistory(row.country, panel, DynastyScope.Current, row.dynasty));
                DetailButton(scroll, L("gallery", "凌烟阁"), () => LingyanGalleryWindow.Open(row.country, panel, row.dynasty));
            }
        }

        private static void DetailLine(ClanScrollList scroll, string value, Color color, int size = 15)
        {
            float width = Mathf.Max(40f, scroll.ListWidth - 16f);
            Text text = Label(scroll.content, value, size, color);
            float height = Mathf.Max(size * 1.6f, text.cachedTextGeneratorForLayout.GetPreferredHeight(value,
                text.GetGenerationSettings(new Vector2(width, 0f))) / text.pixelsPerUnit + 6f);
            UiKit.TopLeft(text.rectTransform, 6f, 0f, width, height);
            var layout = text.GetComponent<LayoutElement>();
            layout.preferredWidth = width;
            layout.preferredHeight = height;
            layout.minHeight = height;
        }

        private static void DetailButton(ClanScrollList scroll, string title, UnityEngine.Events.UnityAction action)
        {
            UiToolbar.StoneButton button = UiToolbar.CompactButton(scroll.content, "cn_annals_link", title, 0f, 0f, action);
            var layout = button.rect.gameObject.AddComponent<LayoutElement>();
            layout.preferredHeight = button.height;
        }

        private void Update()
        {
            if (!ReferenceEquals(_world, LineageLedger.Contexts) || !_waiting && !LineageLedger.WorldReady)
            {
                _window.Close();
                return;
            }
            if (_waiting && LineageLedger.WorldReady)
            {
                _waiting = false;
                LoadReport();
                Layout();
            }
            if (_language == LocalizedTextManager.current_language) return;
            _language = LocalizedTextManager.current_language;
            _window.SetTitle(L("title", "帝系年表"));
            _dynastyHeading.text = L("dynasties", "历朝");
            _timelineHeading.text = L("axis", "帝位与大事");
            _detailHeading.text = L("record", "史要");
            Layout();
            if (_detail != null && _modalScroll != null)
            {
                _detail.SetTitle(L("record", "史要"));
                RenderDetail(_modalScroll, _detail.Content, _selected, _detail.ContentWidth, _detail.ContentHeight, 0f, true);
            }
            if (_contents != null) _contents.SetTitle(L("dynasties", "历朝"));
        }

        private void OnDestroy()
        {
            if (_detail != null) _detail.Close();
            if (_contents != null) _contents.Close();
            _model = null;
        }

        private static RectTransform Panel(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.sprite = UiChrome.RecessWell(false);
            image.type = Image.Type.Sliced;
            image.raycastTarget = false;
            return (RectTransform)go.transform;
        }

        private static RectTransform SideMotif(Transform parent)
        {
            var motif = new GameObject("cn_annals_side_motif", typeof(RectTransform));
            motif.transform.SetParent(parent, false);
            for (int i = 0; i < 3; i++)
            {
                var shape = new GameObject("cn_annals_diamond", typeof(RectTransform), typeof(Image));
                shape.transform.SetParent(motif.transform, false);
                Image image = shape.GetComponent<Image>();
                image.color = i == 1 ? UiPalette.Bronze : UiPalette.BronzeDim;
                image.raycastTarget = false;
                float size = i == 1 ? 5f : 3f;
                UiKit.TopLeft(image.rectTransform, (7f - size) * 0.5f, i * 11f + 4f, size, size);
                image.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
            return (RectTransform)motif.transform;
        }

        private static Text Heading(Transform parent, string title) => Label(parent, title, 15, UiPalette.SlabGold);

        private static void PositionHeading(Text label, float width) =>
            UiKit.TopLeft(label.rectTransform, 10f, 2f, Mathf.Max(40f, width - 20f), HeaderHeight - 4f);

        private static Text Label(Transform parent, string text, int size, Color color)
        {
            Text label = UiKit.TextAt(parent, text, size, TextAnchor.MiddleLeft, color, 0f, 0f, 100f, 28f);
            label.supportRichText = false;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            return label;
        }

        private static string Dates(AnnalsYears dates)
        {
            if (dates.first <= 0) return L("date_unknown", "纪年失载");
            if (dates.last < dates.first)
                return string.Format(L("open_dates", "{0}起，终年失载"), ChronicleText.Year(dates.first));
            return dates.first == dates.last ? ChronicleText.Year(dates.first) :
                string.Format(L("date_range", "{0}至{1}"), ChronicleText.Year(dates.first), ChronicleText.Year(dates.last));
        }

        private static string Title(AnnalsRow row)
        {
            switch (row.kind)
            {
                case AnnalsKind.Dynasty: return row.name;
                case AnnalsKind.Reign: return string.IsNullOrEmpty(row.person) ? L("unknown_ruler", "君主名讳失载") : row.person;
                case AnnalsKind.Claimed: return L("claimed", "称帝");
                case AnnalsKind.Dethroned: return L("dethroned", "去帝号");
                case AnnalsKind.LostMandate: return L("lost_mandate", "失鼎");
                case AnnalsKind.RestoredMandate: return L("restored_mandate", "复鼎");
                case AnnalsKind.WarStarted: return row.outcome == "vacant_contest" ? L("vacant_war", "群雄争统") : L("war_started", "争统开战");
                case AnnalsKind.WarConcluded:
                    if (row.outcome == "vacant_draw") return L("war_draw", "争统议和");
                    if (row.outcome == "defended") return L("war_defended", "守统成功");
                    return L("war_concluded", "争统胜出");
                case AnnalsKind.RestoredCountry: return L("restored_country", "复国接统");
                case AnnalsKind.ChangedDynasty: return L("changed_dynasty", "改朝");
                case AnnalsKind.Ended: return L("ended", "国除");
                case AnnalsKind.CapitalLost: return L("capital_lost", "京师失守");
                case AnnalsKind.CapitalRecovered: return L("capital_recovered", "克复京师");
                case AnnalsKind.Posthumous: return L("posthumous", "追尊");
                case AnnalsKind.NoImperialTitle: return L("no_imperial_title", "天下无帝");
                case AnnalsKind.NoRuler: return L("no_ruler", "帝国君位暂缺");
                case AnnalsKind.Disputed: return L("disputed", "帝号归属待考");
                default: return L("unknown", "帝统史料失载");
            }
        }

        private static string L(string key, string fallback) => UiKit.Localize("cn_imperial_annals_" + key, fallback);

        private sealed class VirtualRows
        {
            private sealed class RowView
            {
                internal Button click;
                internal Image face;
                internal Text title, sub;
                internal AnnalsRow row;
            }

            private readonly ClanScrollList _scroll;
            private readonly List<RowView> _pool = new List<RowView>();
            private readonly float _rowHeight, _top;
            private readonly bool _axis;
            private readonly Action<AnnalsRow> _select;
            private IReadOnlyList<AnnalsRow> _rows = Array.Empty<AnnalsRow>();
            private AnnalsRow _selected;
            private float _height, _width;
            private int _first = -1;

            internal VirtualRows(RectTransform host, float rowHeight, bool axis, Action<AnnalsRow> select, float top = HeaderHeight)
            {
                _top = top;
                _rowHeight = rowHeight;
                _axis = axis;
                _select = select;
                _scroll = ClanScrollList.Create(host, host, 100f, top, 0f, "cn_annals_scroll");
                _scroll.content.GetComponent<VerticalLayoutGroup>().enabled = false;
                _scroll.content.GetComponent<ContentSizeFitter>().enabled = false;
                _scroll.scroll.onValueChanged.AddListener(_ => Paint(false));
            }

            internal void Layout(float width, float height)
            {
                if (width < 40f) return;
                _width = width;
                _height = Mathf.Max(80f, height - _top);
                UiKit.TopLeft((RectTransform)_scroll.transform, 0f, _top, width, _height);
                _scroll.SetWidth(width);
                Paint();
            }

            internal void SetRows(IReadOnlyList<AnnalsRow> rows, AnnalsRow selected)
            {
                _rows = rows;
                _selected = selected;
                _scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(_height, rows.Count * _rowHeight));
                JumpToPixel(_scroll.content.anchoredPosition.y);
                Paint();
            }

            internal void Jump(int index)
            {
                _scroll.scroll.StopMovement();
                JumpToPixel(index * _rowHeight);
                Paint();
            }

            private void JumpToPixel(float y)
            {
                Vector2 pos = _scroll.content.anchoredPosition;
                pos.y = Mathf.Clamp(y, 0f, Mathf.Max(0f, _rows.Count * _rowHeight - _height));
                _scroll.content.anchoredPosition = pos;
            }

            private void Paint(bool force = true)
            {
                if (_width < 40f) return;
                int first = Mathf.Max(0, Mathf.FloorToInt(_scroll.content.anchoredPosition.y / _rowHeight) - 1);
                if (!force && first == _first) return;
                _first = first;
                int shown = Mathf.Min(Mathf.Max(0, _rows.Count - first), Mathf.CeilToInt(_height / _rowHeight) + 3);
                while (_pool.Count < shown) _pool.Add(BuildRow());
                for (int i = 0; i < _pool.Count; i++)
                {
                    RowView view = _pool[i];
                    view.click.gameObject.SetActive(i < shown);
                    if (i >= shown) continue;
                    int index = first + i;
                    AnnalsRow row = _rows[index];
                    view.row = row;
                    float width = Mathf.Max(40f, _scroll.ListWidth - 4f);
                    UiKit.TopLeft(view.click.transform as RectTransform, 2f, index * _rowHeight, width, _rowHeight - 2f);
                    UiKit.TopLeft(view.title.rectTransform, 9f, 3f, width - 18f, _axis ? 34f : 29f);
                    UiKit.TopLeft(view.sub.rectTransform, 9f, _axis ? 38f : 31f, width - 18f, _axis ? 26f : 22f);
                    view.face.color = ReferenceEquals(row, _selected) ? UiPalette.SlabRowSelected :
                        index % 2 == 0 ? UiPalette.SlabRowEven : UiPalette.SlabRowOdd;
                    view.title.text = Title(row);
                    view.sub.text = Dates(row.dates);
                    if (_axis && !string.IsNullOrEmpty(row.name)) view.sub.text += " · " + row.name;
                }
            }

            private RowView BuildRow()
            {
                var go = new GameObject("cn_annals_row", typeof(RectTransform), typeof(Image), typeof(Button));
                go.transform.SetParent(_scroll.content, false);
                var view = new RowView { click = go.GetComponent<Button>(), face = go.GetComponent<Image>() };
                view.title = Label(go.transform, string.Empty, 16, UiPalette.SlabInk);
                view.sub = Label(go.transform, string.Empty, 13, UiPalette.SlabInkMuted);
                view.click.targetGraphic = view.face;
                view.click.onClick.AddListener(() => _select(view.row));
                return view;
            }
        }
    }
}
