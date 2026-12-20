using Chinese_Name.ui.kit;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed class ModGuideTour : MonoBehaviour
{
    internal enum Route { Briefing, Court, Army, History, Family, Naming, Settle }

    internal readonly struct Availability
    {
        internal readonly bool Ready;
        internal readonly Kingdom Kingdom;
        internal readonly string WaitText;

        internal Availability(bool ready, Kingdom kingdom, string waitText)
        {
            Ready = ready;
            Kingdom = kingdom;
            WaitText = waitText;
        }
    }

    private static ModGuideTour _active;
    internal static bool Active => _active != null;
    private Route _route;
    private MapBox _world;
    private Canvas _canvas;
    private RectTransform _root, _panel, _entry, _power, _courtTab;
    private readonly RectTransform[] _lines = new RectTransform[4];
    private readonly Vector3[] _corners = new Vector3[4];
    private Text _hint;
    private UiToolbar.StoneButton _exit;
    private UiToolbar.StoneButton _advance;
    private PowerButton _human, _clock, _currentTool;
    private RectTransform _pause, _doubleSpeed;
    private PowersTab _toolTab;
    private PowerTabController _tabController;
    private PowersTab _highlightedTab;
    private bool _placed;
    private string _message;
    private bool _entered;
    private bool _finished;
    private float _panelHeight;

    private static bool Available(Kingdom kingdom) => kingdom?.data != null && !kingdom.isRekt() &&
        kingdom.isAlive() && !kingdom.wild && kingdom.isCiv();

    internal static Kingdom FindKingdom()
    {
        if (World.world?.kingdoms == null) return null;
        if (Available(SelectedMetas.selected_kingdom)) return SelectedMetas.selected_kingdom;
        foreach (Kingdom kingdom in World.world.kingdoms.list)
            if (Available(kingdom)) return kingdom;
        return null;
    }

    internal static Availability GetAvailability(Route route)
    {
        Kingdom kingdom = FindKingdom();
        switch (route)
        {
            case Route.Briefing:
                return new Availability(LineageLedger.WorldReady && kingdom != null, kingdom,
                    UiKit.Localize("cn_tour_wait_brief", "等文明国家建立后，简报才有天下局势可看"));
            case Route.Court:
                return new Availability(LineageLedger.WorldReady && kingdom != null, kingdom,
                    UiKit.Localize("cn_tour_wait_court", "等居民建立国家后，再入朝查看官员与兵权"));
            case Route.Army:
                Kingdom armyKingdom = FindArmyKingdom(kingdom);
                return new Availability(LineageLedger.WorldReady && armyKingdom != null, armyKingdom,
                    UiKit.Localize("cn_tour_wait_army", "等国家编成第一支军团后，再看名册与军志"));
            case Route.History:
                return new Availability(HasReadableDynasty(), kingdom,
                    UiKit.Localize("cn_tour_wait_history", "等账册记下第一朝，再沿年表阅读国史"));
            case Route.Family:
                return new Availability(HasSearchablePeople(), kingdom,
                    UiKit.Localize("cn_tour_wait_family", "等至少两位居民留下可查姓名，再看宗亲与姻缘"));
            default:
                return new Availability(true, kingdom, string.Empty);
        }
    }

    private static bool HasResidents()
    {
        foreach (Actor actor in World.world.units.units_only_alive)
            if (actor?.data != null && actor.isAlive() && !actor.isRekt() && actor.asset?.civ == true && actor.isSapient()) return true;
        return false;
    }

    private static Kingdom FindArmyKingdom(Kingdom preferred)
    {
        if (HasRosterArmy(preferred)) return preferred;
        if (World.world?.kingdoms == null) return null;
        foreach (Kingdom kingdom in World.world.kingdoms.list)
            if (Available(kingdom) && HasRosterArmy(kingdom)) return kingdom;
        return null;
    }

    private static bool HasRosterArmy(Kingdom kingdom)
    {
        if (!Available(kingdom)) return false;
        foreach (City city in kingdom.getCities())
            if (LocalOfficeCandidateService.Capture(city).Army != null) return true;
        return false;
    }

    private static bool HasReadableDynasty()
    {
        if (!LineageLedger.WorldReady) return false;
        foreach (CountryRecord country in LineageLedger.Countries())
            if (country != null && LineageLedger.PolitiesOf(country.kingdomId).Count > 0) return true;
        return false;
    }

    private static bool HasSearchablePeople()
    {
        if (!LineageLedger.WorldReady || World.world?.units == null) return false;
        KinGraph graph = LineageLedger.Graph;
        if (graph != null && graph.Count >= 2) return true;
        var seen = new System.Collections.Generic.HashSet<long>();
        if (graph != null && graph.Count == 1) seen.Add(graph.PersonIdAt(0));
        foreach (Actor actor in World.world.units.units_only_alive)
        {
            if (actor?.data == null || !actor.isAlive() || actor.isRekt()) continue;
            if (seen.Add(actor.data.id) && seen.Count >= 2) return true;
        }
        return seen.Count >= 2;
    }

    internal static void Begin(Route route, Kingdom kingdom)
    {
        Stop();
        CanvasMain main = CanvasMain.instance;
        if (main == null || main.canvas_windows == null || main.canvas_ui == null) return;
        Availability availability = GetAvailability(route);
        if (!availability.Ready)
        {
            WorldTip.showNowTop(availability.WaitText, false);
            return;
        }
        if (route == Route.Court || route == Route.Army)
        {
            kingdom = availability.Kingdom;
            SelectedMetas.selected_kingdom = kingdom;
            if (!ScrollWindow.isCurrentWindow("kingdom")) ScrollWindow.showWindow("kingdom");
        }
        var host = new GameObject("cn_guide_tour", typeof(RectTransform));
        host.transform.SetParent(main.canvas_windows.transform, false);
        _active = host.AddComponent<ModGuideTour>();
        _active.Build(main, route);
    }

    internal static void Stop()
    {
        if (_active == null) return;
        _active.gameObject.SetActive(false);
        Destroy(_active.gameObject);
        _active = null;
    }

    private void Build(CanvasMain main, Route route)
    {
        _route = route;
        _world = World.world;
        _canvas = main.canvas_windows;
        _root = (RectTransform)transform;
        _root.anchorMin = Vector2.zero;
        _root.anchorMax = Vector2.one;
        _root.offsetMin = _root.offsetMax = Vector2.zero;
        if (_route == Route.Settle)
        {
            _placed = HasResidents();
            _tabController = main.canvas_ui.GetComponentInChildren<PowerTabController>(true);
            foreach (PowerButton button in main.canvas_ui.GetComponentsInChildren<PowerButton>(true))
            {
                if (button.name == "human") _human = button;
                if (button.name == "clock") _clock = button;
                if (button.type == PowerButtonType.TimeScale && button.name == "x2") _doubleSpeed = button.transform as RectTransform;
            }
            PauseButton pause = main.canvas_ui.GetComponentInChildren<PauseButton>(true);
            if (pause != null) _pause = pause.transform as RectTransform;
        }
        else if (_route != Route.Court && _route != Route.Army)
        {
            _entry = TabButton(PatriarchalPowerTab.TabId);
            string id = route == Route.History ? PatriarchalPowerTab.TimelineId :
                route == Route.Family ? PatriarchalPowerTab.RelationshipId :
                route == Route.Naming ? PatriarchalPowerTab.SettingsId : PatriarchalPowerTab.BriefingId;
            if (PatriarchalPowerTab.Tab != null)
                _power = PatriarchalPowerTab.Tab.transform.Find(id) as RectTransform;
        }
        for (int index = 0; index < _lines.Length; index++)
            _lines[index] = UiKit.Hairline(_root, 0f, 0f, 0f, UiPalette.ImperialBorderGold).rectTransform;
        var panel = new GameObject("cn_tour_hint", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(_root, false);
        _panel = (RectTransform)panel.transform;
        Image face = panel.GetComponent<Image>();
        face.sprite = UiPlaque.Get(PlaqueStyle.Hall).Face;
        face.pixelsPerUnitMultiplier = _canvas.referencePixelsPerUnit;
        face.type = Image.Type.Sliced;
        face.raycastTarget = false;
        _hint = UiKit.TextAt(_panel, string.Empty, UiPalette.ReaderDetailSize, TextAnchor.UpperLeft,
            UiPalette.SlabInk, 0f, 0f, 1f, 1f, UiFontRole.Body);
        _hint.raycastTarget = false;
        _hint.supportRichText = false;
        _exit = UiToolbar.CompactButton(_panel, "cn_tour_exit", UiKit.Localize("cn_tour_exit", "退出引导"),
            0f, 0f, Stop, UiToolbar.ButtonTone.Stone, 80f, UiPalette.TouchActionHeight);
        if (_route == Route.Settle)
            _advance = UiToolbar.CompactButton(_panel, "cn_tour_advance", string.Empty, 0f, 0f, AdvanceSettlement,
                UiToolbar.ButtonTone.Gold, 80f, UiPalette.TouchActionHeight);
    }

    private void LateUpdate()
    {
        if (_world != World.world || SmoothLoader.isLoading() || _canvas == null)
        {
            Stop();
            return;
        }
        if (ModWelcomeWindow.SupportOpen || ScrollWindow.isAnimationActive())
        {
            _panel.gameObject.SetActive(false);
            HideFrame();
            return;
        }
        _panel.gameObject.SetActive(true);
        if (_root.GetSiblingIndex() != _root.parent.childCount - 1) _root.SetAsLastSibling();
        if (_finished) { Place(null); return; }
        if (_route == Route.Settle) { FollowSettlement(); return; }
        if (_route == Route.Court || _route == Route.Army) { FollowCourt(); return; }
        if (_route == Route.History && CountryHistoryWindow.IsOpen)
        {
            Finish("cn_tour_read", "国史已经翻开。读实录看大事的先后，切到列传看当事人的一生。");
            return;
        }
        if (_route == Route.Naming && NameStyleWindow.IsOpen)
        {
            Finish("cn_tour_styles", "四族各有一行。点选风格会立即保存，只影响之后生成的名字。");
            return;
        }
        if (_route == Route.Briefing && WorldBriefingWindow.Current != null)
        {
            WorldBriefingWindow briefing = WorldBriefingWindow.Current;
            if (briefing.ShowingAlerts) Finish("cn_tour_alerts", "这里列出眼下的危局。天下太平时，换到「大事」回顾近十年。");
            else if (briefing.IsCollapsed) Point(briefing.GuideTarget, "cn_tour_expand", "点加号展开史官简报。");
            else Point(briefing.GuideTarget, "cn_tour_alert_tab", "点「危局」，看看哪些国家正遇上麻烦。");
            return;
        }
        if (_route == Route.History && WorldTimelineWindow.Current != null)
        {
            WorldTimelineWindow timeline = WorldTimelineWindow.Current;
            RectTransform target = timeline.GuideTarget;
            if (target == null) Finish("cn_tour_blank", "当前视野里没有可读的朝代。试试切到全部国家，或等居民建国后再来。");
            else if (timeline.CanReadHistory) Point(target, "cn_tour_open_history", "史要栏已经展开。点「详阅国史」，读这一朝的实录。");
            else Point(target, "cn_tour_nation", "点左栏的国名，展开它的史要。也可以选另一国。");
            return;
        }
        if (_route == Route.Family && WorldRelationshipWindow.Current != null)
        {
            WorldRelationshipWindow family = WorldRelationshipWindow.Current;
            if (family.ShowingPair) Finish("cn_tour_pair", "两人已经选好。下方分列血亲和姻亲，有路径时可点开逐代查看。");
            else if (family.ChoosingSecond) Point(family.GuideTarget, "cn_tour_second", "再搜另一人的姓名或编号，点选结果。尽量挑同一家族的两个人。");
            else Point(family.GuideTarget, "cn_tour_first", "输入一位已记录人物的姓名或编号，点选结果。新世界可等居民出生后再查。");
            return;
        }
        if (_route == Route.Naming && NameStyleWindow.GuideEntry != null)
        {
            Point(NameStyleWindow.GuideEntry, "cn_tour_style", "点「种族命名风格」，查看四族各自的名字样例。");
            return;
        }
        if (_entered || UiWindow.HasOpenWindow || ScrollWindow.isWindowActive()) { Stop(); return; }
        if (PatriarchalPowerTab.Tab == null || !PatriarchalPowerTab.Tab.isCurrentPowerTabSelected())
            Indicate(_entry, "cn_tour_tab", "先点底栏的「宗」字，展开宗法制工具栏。");
        else if (_route == Route.History) Indicate(_power, "cn_tour_timeline", "点「天下年表」，看看同一年有哪些国家并立。");
        else if (_route == Route.Family) Indicate(_power, "cn_tour_people", "点花朵图标「查关系」，从两个人的名字开始。");
        else if (_route == Route.Naming) Indicate(_power, "cn_tour_settings", "点齿轮「设置」，找到命名模式。");
        else Indicate(_power, "cn_tour_briefing", "点卷轴「史官简报」，展开地图旁的简报。");
    }

    private void AdvanceSettlement()
    {
        if (!_placed)
        {
            if (!HasResidents())
            {
                WorldTip.showNowTop(UiKit.Localize("cn_tour_no_people", "还没有居民。选中人类，再点陆地。"), false);
                return;
            }
            _placed = true;
            return;
        }
        ModWelcomeWindow.Open(_canvas.transform);
    }

    private void FollowSettlement()
    {
        if (UiWindow.HasOpenWindow || ScrollWindow.isWindowActive()) { Stop(); return; }
        if (!_placed && _human != null && _human.isSelected())
        {
            Message("cn_tour_land", "在有草木的陆地上点几下，放下几位居民。看到小人后点「已放好」。");
            Place(null);
            return;
        }
        if (_placed && Config.paused)
        {
            Message("cn_tour_resume", "点暂停键让时间继续。等居民盖起第一座房子，就能看见村庄的名字。");
            Place(Visible(_pause));
            return;
        }
        if (_placed && Config.time_scale_asset?.multiplier > 1f)
        {
            Message("cn_tour_wait_village", "时间正在加速。等地图上出现国名，点「看六卷」查天下局势。随时可以退出引导。");
            Place(null);
            return;
        }
        if (_placed && Visible(_doubleSpeed) != null)
        {
            Message("cn_tour_faster", "点两倍速，让居民加快建村。你也可以保持原速，等出现国名再看六卷。");
            Place(_doubleSpeed);
            return;
        }
        PowerButton tool = _placed ? _clock : _human;
        if (tool != null && tool != _currentTool)
        {
            _currentTool = tool;
            _toolTab = tool.GetComponentInParent<PowersTab>(true);
        }
        PowersTab active = PowersTab.getActiveTab();
        bool needTab = _toolTab != null && active != _toolTab;
        bool returnToMain = needTab && _toolTab.name == "main";
        PowersTab targetTab = returnToMain ? active : _toolTab;
        if (needTab && targetTab != null && targetTab != _highlightedTab)
        {
            _highlightedTab = targetTab;
            Button button = _tabController == null ? null : _tabController.getTabForTabGroup(targetTab.name);
            _entry = button != null ? button.transform as RectTransform : TabButton(targetTab.name);
        }
        if (returnToMain)
        {
            Message("cn_tour_main", "再点一次当前选中的底栏页签，回到主工具栏找时钟。");
            Place(Visible(_entry));
            return;
        }
        if (_placed) Message("cn_tour_clock", "打开时钟，选两倍速。看到国名后点「看六卷」，也可以原速等待。");
        else Message("cn_tour_human", "打开底栏的生物页，选「人类」。找一片有草木的陆地，放下几位居民。");
        Place(Visible(needTab ? _entry : tool?.transform as RectTransform));
    }

    private static RectTransform Visible(RectTransform target) => target != null && target.gameObject.activeInHierarchy ? target : null;

    private static RectTransform TabButton(string tab) => CanvasMain.instance.canvas_ui.transform.Find(
        "CanvasBottom/BottomElements/BottomElementsMover/TabsButtons/Button_" + tab) as RectTransform;

    private void FollowCourt()
    {
        CourtOverviewWindow court = CourtOverviewWindow.Current;
        bool armies = _route == Route.Army;
        if (court != null)
        {
            if (court.ShowingBook(armies))
            {
                if (armies) Finish("cn_tour_roster", "看驻城、统领和老兵。选一支军团，再点详情里的「军志」。尚未成军时，名册会留空。");
                else Finish("cn_tour_power", "看各家领兵人数与兵权占比。点一族，再查它在朝中有哪些人。");
            }
            else if (armies) Point(court.GuideBook(true), "cn_tour_roster_tab", "点「军团名册」，查哪些人在京师和地方领兵。");
            else Point(court.GuideBook(false), "cn_tour_power_tab", "点「氏族和门第」，查看本国氏族、仕宦兵权与门第分布。");
            return;
        }
        if (_entered) { Stop(); return; }
        ScrollWindow owner = ScrollWindow.getCurrentWindow();
        if (owner == null || !ScrollWindow.isCurrentWindow("kingdom")) { Stop(); return; }
        if (_courtTab == null && owner.tabs != null)
        {
            WindowMetaTab tab = LineageTabKit.FindTab(owner.tabs, KingdomCourtTab.TabName);
            if (tab != null) _courtTab = tab.transform as RectTransform;
        }
        Indicate(_courtTab, "cn_tour_enter", "点国家窗口左边的「朝堂」，先看京师与地方的文武官员。");
    }

    private void Point(RectTransform target, string key, string text)
    {
        _entered = true;
        Indicate(target, key, text);
    }

    private void Indicate(RectTransform target, string key, string text)
    {
        if (target == null || !target.gameObject.activeInHierarchy)
        {
            Finish("cn_tour_missing", "当前入口还未显示。可从「宗 → 介绍与玩法」重新选择引导。");
            return;
        }
        Message(key, text);
        Place(target);
    }

    private void Finish(string key, string text)
    {
        _finished = true;
        Message(key, text);
        _exit.SetText(UiKit.Localize("cn_welcome_done", "完成"));
        Place(null);
    }

    private void Message(string key, string text)
    {
        if (_message == key) return;
        _message = key;
        _hint.text = UiKit.Localize(key, text);
        if (_advance != null) _advance.SetText(_placed ? UiKit.Localize("cn_tour_books", "看六卷") : UiKit.Localize("cn_tour_placed", "已放好"));
        _panelHeight = 0f;
    }

    private void HideFrame()
    {
        foreach (RectTransform line in _lines) line.gameObject.SetActive(false);
    }

    private void Place(RectTransform target)
    {
        Rect area = UiMobile.Available(_canvas);
        float scale = UiDesign.ScaleByHeight(area.height);
        float width = Mathf.Min(490f, area.width / scale - 16f);
        if (_panelHeight == 0f || !Mathf.Approximately(_panel.sizeDelta.x, width))
        {
            float minimumHeight = _advance == null ? 66f : 2f * UiPalette.TouchActionHeight + 30f;
            _panelHeight = Mathf.Max(minimumHeight, ReaderParagraph.Place(_hint, 16f, 12f, width - 124f) + 24f);
            _exit.SetPosition(width - 96f, (_panelHeight - _exit.height) * 0.5f);
            if (_advance != null)
            {
                _advance.SetPosition(width - 96f, 10f);
                _exit.SetPosition(width - 96f, _panelHeight - _exit.height - 10f);
            }
        }
        _panel.localScale = new Vector3(scale, scale, 1f);
        float center = area.center.x;
        float top = area.yMax - 12f * scale;
        if (target == null) HideFrame();
        else
        {
            target.GetWorldCorners(_corners);
            Camera source = UiKit.EventCamera(target.GetComponentInParent<Canvas>());
            Vector2 low = Local(_corners[0], source) - Vector2.one * (4f * scale);
            Vector2 high = Local(_corners[2], source) + Vector2.one * (4f * scale);
            float border = Mathf.Max(1f, 3f * scale);
            foreach (RectTransform line in _lines) line.gameObject.SetActive(true);
            float left = low.x - _root.rect.xMin;
            float upper = _root.rect.yMax - high.y;
            float span = high.x - low.x;
            float rise = high.y - low.y;
            UiKit.TopLeft(_lines[0], left, upper, span, border);
            UiKit.TopLeft(_lines[1], left, upper + rise - border, span, border);
            UiKit.TopLeft(_lines[2], left, upper, border, rise);
            UiKit.TopLeft(_lines[3], left + span - border, upper, border, rise);
            center = (low.x + high.x) * 0.5f;
            top = high.y + (_panelHeight + 12f) * scale <= area.yMax ? high.y + (_panelHeight + 12f) * scale : low.y - 12f * scale;
        }
        float panelLeft = Mathf.Clamp(center - width * scale / 2f, area.xMin, area.xMax - width * scale);
        top = Mathf.Clamp(top, area.yMin + _panelHeight * scale, area.yMax);
        UiKit.TopLeft(_panel, panelLeft - _root.rect.xMin, _root.rect.yMax - top, width, _panelHeight);
    }

    private Vector2 Local(Vector3 position, Camera source)
    {
        Vector2 screen = RectTransformUtility.WorldToScreenPoint(source, position);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, screen, UiKit.EventCamera(_canvas), out Vector2 point);
        return point;
    }
}
