using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 帝制仪式表现：顶部深漆金边御诏横幅 + 帝都金色祥瑞粒子。
///
/// 职责与边界：
/// - 消费 <see cref="ImperialCeremonyEvents"/>，绝不修改账本或重算帝制规则；
/// - 统一向地图显影补丁中转 <see cref="LineageRules.IMPERIAL_VISUALS_ENABLED"/>；
/// - 换世界仅清待播队列并隐藏当前横幅，绝不摘除长期事件订阅；
/// - 挂于 <see cref="CanvasMain.canvas_ui"/>（低于详情窗），不暂停、不抢镜头。
/// </summary>
public sealed class ImperialEdictBanner : IPatch
{
    private const int MaxQueueSize = 8;
    private const float FadeInSeconds = 0.25f;
    private const float HoldSeconds = 5.20f;
    private const float FadeOutSeconds = 0.55f;
    private const float BannerMaxWidth = 336f;
    private const float BannerWidthRatio = 0.44f;
    private const float BannerHeight = 46f;
    private const float BannerTopOffset = 42f;
    private const float BannerBgAlpha = 0.88f;
    private const float BannerBtnSize = 22f;
    private const float MergeWindowSeconds = 1.5f;

    private static bool _subscribed;
    private static readonly Queue<BannerItem> _queue = new Queue<BannerItem>();
    private static BannerRunner _runner;
    private static Sprite _emperorIcon;
    private static Sprite _lostMandateIcon;

    /// <summary>帝制地图显影与御诏横幅总开关（供补丁层只读消费，单一事实源）。</summary>
    internal static bool VisualsEnabled
    {
        get { return LineageRules.IMPERIAL_VISUALS_ENABLED; }
    }

    public void Initialize()
    {
        EnsureSubscribed();
    }

    internal static void EnsureSubscribed()
    {
        if (_subscribed) return;
        _subscribed = true;
        ImperialCeremonyEvents.OnCeremony += HandleCeremony;
        ImperialCeremonyEvents.OnVisualsEnabledChanged += HandleVisualsEnabledChanged;
        ImperialCeremonyEvents.OnWorldReset += HandleWorldReset;
    }

    private static void HandleCeremony(ImperialCeremonyNotice pNotice)
    {
        if (pNotice == null || !LineageRules.IMPERIAL_VISUALS_ENABLED) return;

        // 夺鼎结算时后端依次发 OrthodoxWarChallengerWon 与 Claimed；同国同年合并为一条登基御诏避免连弹重复横幅。
        if (pNotice.kind == ImperialCeremonyKind.Claimed && TryMergeUsurpationClaim(pNotice))
        {
            return;
        }

        if (pNotice.hasWorldPos)
        {
            SpawnImperialSparkles(pNotice.worldX, pNotice.worldY, pNotice.kind);
        }

        BannerItem item = BuildItem(pNotice, false);
        if (_queue.Count >= MaxQueueSize) _queue.Dequeue();
        _queue.Enqueue(item);

        BannerRunner runner = EnsureRunner();
        if (runner != null) runner.Kick();
    }

    private static bool TryMergeUsurpationClaim(ImperialCeremonyNotice pClaimNotice)
    {
        if (_runner != null && _runner.TryUpgradeActiveChallengerWin(pClaimNotice))
        {
            return true;
        }

        if (_queue.Count == 0) return false;
        BannerItem[] items = _queue.ToArray();
        for (int i = items.Length - 1; i >= 0; i--)
        {
            BannerItem existing = items[i];
            if (existing.kind == ImperialCeremonyKind.OrthodoxWarChallengerWon
                && existing.year == pClaimNotice.year
                && existing.primaryKingdomId == pClaimNotice.primaryKingdomId)
            {
                BannerItem upgraded = BuildItem(pClaimNotice, true, existing.secondaryKingdomName);
                items[i] = upgraded;
                _queue.Clear();
                for (int j = 0; j < items.Length; j++) _queue.Enqueue(items[j]);
                return true;
            }
        }
        return false;
    }

    private static void HandleVisualsEnabledChanged(bool pEnabled)
    {
        if (pEnabled) return;
        ClearQueueAndHide();
    }

    private static void HandleWorldReset()
    {
        // 只清待播队列并隐藏当前横幅，绝不摘长期事件订阅。
        ClearQueueAndHide();
    }

    private static void ClearQueueAndHide()
    {
        _queue.Clear();
        if (_runner != null) _runner.HideImmediate();
    }

    private static void SpawnImperialSparkles(float pX, float pY, ImperialCeremonyKind pKind)
    {
        if (World.world == null) return;
        try
        {
            bool somber = pKind == ImperialCeremonyKind.LostMandate
                || pKind == ImperialCeremonyKind.EmpireEnded;
            int count = somber ? 2 : 5;
            float baseScale = somber ? 0.28f : 0.42f;
            for (int i = 0; i < count; i++)
            {
                float angle = i * 1.256637f;
                float radius = i == 0 ? 0f : (somber ? 2.2f : 3.4f);
                Vector2 pos = new Vector2(pX + Mathf.Cos(angle) * radius, pY + Mathf.Sin(angle) * radius);
                EffectsLibrary.spawnAt("fx_building_sparkle", pos, baseScale);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 帝都粒子播放失败：" + e.Message);
        }
    }

    private static BannerItem BuildItem(ImperialCeremonyNotice pNotice, bool pMergedUsurpation,
                                        string pFallbackSecondaryName = null)
    {
        string primary = string.IsNullOrEmpty(pNotice.primaryKingdomName)
            ? L("cn_briefing_unknown_kingdom", "无名之国")
            : pNotice.primaryKingdomName;
        string secondary = !string.IsNullOrEmpty(pNotice.secondaryKingdomName)
            ? pNotice.secondaryKingdomName
            : (!string.IsNullOrEmpty(pFallbackSecondaryName) ? pFallbackSecondaryName : string.Empty);

        string title;
        string body;
        bool lostStyle = false;
        bool warStyle = false;

        string yearText = ImperialEdictText.WorldYearText(pNotice.year);

        switch (pNotice.kind)
        {
            case ImperialCeremonyKind.Claimed:
                if (pMergedUsurpation || pNotice.secondaryKingdomId >= 0L || secondary.Length > 0)
                {
                    title = L("cn_edict_title_usurped", "克鼎登基");
                }
                else
                {
                    title = L("cn_edict_title_claimed", "受命称帝");
                }
                Kingdom kingdom = World.world != null && World.world.kingdoms != null
                    ? World.world.kingdoms.get(pNotice.primaryKingdomId) : null;
                body = ImperialEdictText.Claim(kingdom, primary, pNotice.year, secondary, L);
                break;

            case ImperialCeremonyKind.OrthodoxWarStarted:
                warStyle = true;
                title = L("cn_edict_title_war_started", "正统之战");
                body = secondary.Length > 0
                    ? string.Format(L("cn_edict_body_war_started", "{0}兴师问鼎，移檄天下，与{1}争正统（世元{2}）"), primary, secondary, yearText)
                    : string.Format(L("cn_edict_body_war_started_single", "{0}兴师问鼎，移檄天下，争天下正统（世元{1}）"), primary, yearText);
                break;

            case ImperialCeremonyKind.OrthodoxWarChallengerWon:
                title = L("cn_edict_title_challenger_won", "问鼎克胜");
                body = secondary.Length > 0
                    ? string.Format(L("cn_edict_body_challenger_won", "{0}大破{1}之师，九鼎既移，天下归{0}（世元{2}）"), primary, secondary, yearText)
                    : string.Format(L("cn_edict_body_challenger_won_single", "{0}克胜正统之战，九鼎既移（世元{1}）"), primary, yearText);
                break;

            case ImperialCeremonyKind.OrthodoxWarEmperorDefended:
                title = L("cn_edict_title_defended", "天子守成");
                body = secondary.Length > 0
                    ? string.Format(L("cn_edict_body_defended", "{0}击退{1}问鼎之师，四海复靖，皇统犹安（世元{2}）"), primary, secondary, yearText)
                    : string.Format(L("cn_edict_body_defended_single", "{0}击退问鼎之师，四海复靖，皇统犹安（世元{1}）"), primary, yearText);
                break;

            case ImperialCeremonyKind.LostMandate:
                lostStyle = true;
                title = L("cn_edict_title_lost_mandate", "天下失鼎");
                body = string.Format(L("cn_edict_body_lost_mandate", "{0}疆土渐失，王室式微，天下诸侯始怀二心（世元{1}）"), primary, yearText);
                break;

            case ImperialCeremonyKind.RestoredMandate:
                title = L("cn_edict_title_restored_mandate", "重光复鼎");
                body = string.Format(L("cn_edict_body_restored_mandate", "{0}再振疆宇，威加海内，九鼎重安（世元{1}）"), primary, yearText);
                break;

            case ImperialCeremonyKind.EmpireEnded:
                lostStyle = true;
                if (IsPartitionDethrone(pNotice.primaryKingdomId, pNotice.year))
                {
                    title = L("cn_edict_title_empire_partitioned", "断统去帝");
                    body = string.Format(L("cn_edict_body_empire_partitioned", "{0}久无嗣君，疆土分崩，帝统遂绝（世元{1}）"), primary, yearText);
                }
                else
                {
                    title = L("cn_edict_title_empire_ended", "帝国覆灭");
                    body = string.Format(L("cn_edict_body_empire_ended", "{0}社稷既倾，国除，帝统中绝（世元{1}）"), primary, yearText);
                }
                break;

            default:
                title = L("cn_edict_title_claimed", "受命称帝");
                body = primary;
                break;
        }

        return new BannerItem
        {
            kind = pNotice.kind,
            year = pNotice.year,
            primaryKingdomId = pNotice.primaryKingdomId,
            primaryKingdomName = primary,
            secondaryKingdomName = secondary,
            capitalCityId = pNotice.capitalCityId,
            worldX = pNotice.worldX,
            worldY = pNotice.worldY,
            hasWorldPos = pNotice.hasWorldPos,
            title = title,
            body = body,
            lostStyle = lostStyle,
            warStyle = warStyle
        };
    }

    private static BannerRunner EnsureRunner()
    {
        if (_runner != null) return _runner;
        CanvasMain main = CanvasMain.instance;
        if (main == null || main.canvas_ui == null) return null;

        GameObject host = new GameObject("cn_imperial_edict_host", typeof(RectTransform));
        host.transform.SetParent(main.canvas_ui.transform, false);
        RectTransform hostRect = host.transform as RectTransform;
        hostRect.anchorMin = Vector2.zero;
        hostRect.anchorMax = Vector2.one;
        hostRect.offsetMin = Vector2.zero;
        hostRect.offsetMax = Vector2.zero;

        _runner = host.AddComponent<BannerRunner>();
        _runner.Build(hostRect);
        return _runner;
    }

    private static Sprite GetEmperorIcon()
    {
        if (_emperorIcon == null) _emperorIcon = SpriteTextureLoader.getSprite(TraitIds.ICON_EMPEROR);
        return _emperorIcon;
    }

    private static Sprite GetLostMandateIcon()
    {
        if (_lostMandateIcon == null) _lostMandateIcon = SpriteTextureLoader.getSprite(TraitIds.ICON_LOST_MANDATE);
        return _lostMandateIcon;
    }

    private static bool IsPartitionDethrone(long pKingdomId, int pYear)
    {
        if (pKingdomId < 0L) return false;
        IReadOnlyList<CountryEvent> events = LineageLedger.CountryEvents(pKingdomId);
        for (int i = events.Count - 1; i >= 0; i--)
        {
            CountryEvent item = events[i];
            if (item == null || item.kind != CountryEventKind.ImperialDethroned) continue;
            if (pYear > 0 && item.year != pYear) continue;
            return string.Equals(item.oldName, "partitioned", StringComparison.Ordinal);
        }
        return false;
    }

    private static string L(string pKey, string pFallback)
    {
        return UiKit.Localize(pKey, pFallback);
    }

    private sealed class BannerItem
    {
        internal ImperialCeremonyKind kind;
        internal int year;
        internal long primaryKingdomId;
        internal string primaryKingdomName;
        internal string secondaryKingdomName;
        internal long capitalCityId;
        internal float worldX;
        internal float worldY;
        internal bool hasWorldPos;
        internal string title;
        internal string body;
        internal bool lostStyle;
        internal bool warStyle;
    }

    private sealed class BannerRunner : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private RectTransform _host;
        private RectTransform _panel;
        private CanvasGroup _group;
        private Image _bg;
        private Image _topRule;
        private Image _bottomRule;
        private Image _leftAccent;
        private Image _icon;
        private Text _titleText;
        private Text _bodyText;
        private GameObject _locateGo;
        private RectTransform _locateRect;
        private UiToolbar.StoneButton _locateBtn;
        private RectTransform _closeRect;

        private BannerItem _active;
        private float _elapsed;
        private bool _hovered;

        internal void Build(RectTransform pHost)
        {
            _host = pHost;

            GameObject panelGo = new GameObject("cn_imperial_edict_banner",
                typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            panelGo.transform.SetParent(pHost, false);
            _panel = panelGo.transform as RectTransform;
            _panel.anchorMin = new Vector2(0.5f, 1f);
            _panel.anchorMax = new Vector2(0.5f, 1f);
            _panel.pivot = new Vector2(0.5f, 1f);
            _panel.anchoredPosition = new Vector2(0f, -BannerTopOffset);
            _panel.sizeDelta = new Vector2(BannerMaxWidth, BannerHeight);

            _bg = panelGo.GetComponent<Image>();
            _bg.sprite = UiChrome.RaisedPlinth();
            _bg.type = Image.Type.Sliced;
            _bg.color = UiPalette.Alpha(UiPalette.TabletFounder, BannerBgAlpha);
            _bg.raycastTarget = true;

            _group = panelGo.GetComponent<CanvasGroup>();
            _group.alpha = 0f;
            _group.interactable = false;
            _group.blocksRaycasts = false;

            // 上下暖金发丝线 + 左侧 3px 语义色条
            _topRule = UiKit.Hairline(_panel, 0f, 0f, BannerMaxWidth, UiPalette.BronzeHi);
            _bottomRule = UiKit.Hairline(_panel, 0f, BannerHeight - 1f, BannerMaxWidth, UiPalette.Bronze);

            GameObject accentGo = new GameObject("cn_edict_accent", typeof(RectTransform), typeof(Image));
            accentGo.transform.SetParent(_panel, false);
            UiKit.TopLeft(accentGo.transform as RectTransform, 0f, 1f, 3f, BannerHeight - 2f);
            _leftAccent = accentGo.GetComponent<Image>();
            _leftAccent.color = UiPalette.SlabGold;
            _leftAccent.raycastTarget = false;

            GameObject iconGo = new GameObject("cn_edict_icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(_panel, false);
            UiKit.TopLeft(iconGo.transform as RectTransform, 10f, 11f, 24f, 24f);
            _icon = iconGo.GetComponent<Image>();
            _icon.preserveAspect = true;
            _icon.raycastTarget = false;

            float textX = 40f;
            float textW = BannerMaxWidth - textX - 60f;
            float titleH = Mathf.Ceil(12f * 1.45f);
            _titleText = UiKit.TextAt(_panel, string.Empty, 12, TextAnchor.MiddleLeft,
                UiPalette.SlabGold, textX, 4f, textW, titleH, UiFontRole.Title);
            _titleText.supportRichText = false;
            _titleText.raycastTarget = false;

            float bodyH = Mathf.Ceil(10f * 1.45f);
            _bodyText = UiKit.TextAt(_panel, string.Empty, 10, TextAnchor.MiddleLeft,
                UiPalette.SlabInk, textX, 24f, textW, bodyH, UiFontRole.Body);
            _bodyText.supportRichText = false;
            _bodyText.raycastTarget = false;

            float btnY = (BannerHeight - BannerBtnSize) * 0.5f;
            // 飞往帝都按钮（本地化清晰汉字「寻」/「尋」，避免思源字体缺字）
            UiToolbar.StoneButton locateBtn = UiToolbar.CompactButton(_panel, "cn_edict_locate",
                L("cn_briefing_locate_btn", "寻"),
                BannerMaxWidth - 54f, btnY, LocateActive, UiToolbar.ButtonTone.Gold, BannerBtnSize, BannerBtnSize, 11);
            _locateBtn = locateBtn;
            _locateGo = locateBtn.rect.gameObject;
            _locateRect = locateBtn.rect;
            UiRowTip.Attach(_locateGo,
                L("cn_edict_locate_tip", "定位帝都"),
                L("cn_edict_locate_desc", "将视角移至事发帝都"));

            // 关闭按钮（×）
            UiToolbar.StoneButton closeBtn = UiToolbar.CompactButton(_panel, "cn_edict_close", "×",
                BannerMaxWidth - 28f, btnY, DismissActive, UiToolbar.ButtonTone.Stone, BannerBtnSize, BannerBtnSize, 11);
            _closeRect = closeBtn.rect;

            UiKit.ApplyFont(_panel);
            _panel.gameObject.SetActive(false);
        }

        internal void Kick()
        {
            if (_active == null && _queue.Count > 0)
            {
                ShowNext();
            }
        }

        internal bool TryUpgradeActiveChallengerWin(ImperialCeremonyNotice pClaimNotice)
        {
            if (_active == null) return false;
            if (_active.kind != ImperialCeremonyKind.OrthodoxWarChallengerWon) return false;
            if (_active.year != pClaimNotice.year || _active.primaryKingdomId != pClaimNotice.primaryKingdomId) return false;
            if (_elapsed > MergeWindowSeconds) return false;

            BannerItem upgraded = BuildItem(pClaimNotice, true, _active.secondaryKingdomName);
            ApplyItem(upgraded);
            return true;
        }

        internal void HideImmediate()
        {
            _active = null;
            _elapsed = 0f;
            _hovered = false;
            if (_group != null)
            {
                _group.alpha = 0f;
                _group.interactable = false;
                _group.blocksRaycasts = false;
            }
            if (_panel != null) _panel.gameObject.SetActive(false);
        }

        private void ShowNext()
        {
            if (!LineageRules.IMPERIAL_VISUALS_ENABLED || _queue.Count == 0)
            {
                HideImmediate();
                return;
            }

            BannerItem next = _queue.Dequeue();
            _elapsed = 0f;
            _hovered = false;
            ApplyItem(next);
            if (_panel != null)
            {
                _panel.gameObject.SetActive(true);
                _host.SetAsLastSibling();
            }
            if (_group != null)
            {
                _group.alpha = 0f;
                _group.interactable = true;
                _group.blocksRaycasts = true;
            }
        }

        private void ApplyItem(BannerItem pItem)
        {
            _active = pItem;
            float availW;
            if (_host != null && _host.rect.width > 100f)
            {
                float canvasW = _host.rect.width;
                availW = Mathf.Min(BannerMaxWidth, canvasW * BannerWidthRatio);
                availW = Mathf.Min(availW, canvasW - 24f);
                availW = Mathf.Max(Mathf.Min(210f, canvasW - 24f), availW);
            }
            else
            {
                availW = BannerMaxWidth;
            }

            bool canLocate = pItem.hasWorldPos || pItem.capitalCityId >= 0L || pItem.primaryKingdomId >= 0L;
            if (_locateBtn != null) _locateBtn.SetText(L("cn_briefing_locate_btn", "寻"));
            if (_locateGo != null) _locateGo.SetActive(canLocate);

            float rightReserved = canLocate ? 60f : 34f;

            Color accentColor = pItem.lostStyle
                ? UiPalette.SealInk
                : (pItem.warStyle ? UiPalette.MartialInk : UiPalette.SlabGold);
            Color ruleColor = pItem.lostStyle ? UiPalette.BronzeDim : UiPalette.BronzeHi;

            _bg.color = UiPalette.Alpha(pItem.lostStyle ? UiPalette.DecreeBarBg : UiPalette.TabletFounder, BannerBgAlpha);
            _topRule.color = ruleColor;
            _bottomRule.color = pItem.lostStyle ? UiPalette.EdgeDark : UiPalette.Bronze;
            _leftAccent.color = accentColor;

            Sprite iconSprite = pItem.lostStyle ? GetLostMandateIcon() : GetEmperorIcon();
            _icon.sprite = iconSprite;
            _icon.enabled = iconSprite != null;

            float textX = iconSprite != null ? 40f : 12f;
            float textW = Mathf.Max(80f, availW - textX - rightReserved);
            float titleH = Mathf.Ceil(12f * 1.45f);
            float bodyH = Mathf.Ceil(10f * 1.45f);

            UiKit.TopLeft(_titleText.rectTransform, textX, 4f, textW, titleH);
            _titleText.color = pItem.lostStyle ? UiPalette.DecreeBarText : UiPalette.SlabGold;
            _titleText.text = UiTextFit.Truncate(pItem.title ?? string.Empty, textW, 12f);
            _bodyText.text = pItem.body ?? string.Empty;
            UiKit.ApplyFont(_panel);
            bodyH = Mathf.Max(bodyH, ReaderParagraph.Place(_bodyText, textX, 24f, textW));
            float height = Mathf.Max(BannerHeight, 24f + bodyH + 6f);
            _panel.sizeDelta = new Vector2(availW, height);
            UiKit.TopLeft(_topRule.rectTransform, 0f, 0f, availW, UiPalette.LineHeight);
            UiKit.TopLeft(_bottomRule.rectTransform, 0f, height - 1f, availW, UiPalette.LineHeight);
            UiKit.TopLeft(_leftAccent.rectTransform, 0f, 1f, 3f, height - 2f);
            float btnY = (height - BannerBtnSize) * 0.5f;
            if (_locateRect != null) UiKit.TopLeft(_locateRect, availW - 54f, btnY, BannerBtnSize, BannerBtnSize);
            if (_closeRect != null) UiKit.TopLeft(_closeRect, availW - 28f, btnY, BannerBtnSize, BannerBtnSize);
        }

        private void LocateActive()
        {
            if (_active == null || World.world == null) return;
            Vector3 target;
            if (TryResolveTargetPos(_active, out target))
            {
                World.world.locatePosition(target);
                WorldTip.showNowTop(string.Format(L("cn_briefing_located", "已定位至 {0}"), _active.primaryKingdomName), false);
            }
            else
            {
                WorldTip.showNowTop(L("cn_briefing_locate_missing", "目标当前不在地图上，无法定位。"), false);
            }
        }

        private static bool TryResolveTargetPos(BannerItem pItem, out Vector3 pPos)
        {
            pPos = Vector3.zero;
            if (World.world == null) return false;

            if (pItem.capitalCityId >= 0L && World.world.cities != null)
            {
                City city = World.world.cities.get(pItem.capitalCityId);
                WorldTile tile = city != null && !city.isRekt() && city.isAlive() ? city.getTile(false) : null;
                if (tile != null)
                {
                    pPos = tile.posV3;
                    return true;
                }
            }

            if (pItem.primaryKingdomId >= 0L && World.world.kingdoms != null)
            {
                Kingdom kingdom = World.world.kingdoms.get(pItem.primaryKingdomId);
                if (kingdom != null && !kingdom.isRekt() && kingdom.isAlive() && kingdom.capital != null)
                {
                    WorldTile tile = kingdom.capital.getTile(false);
                    if (tile != null)
                    {
                        pPos = tile.posV3;
                        return true;
                    }
                }
            }

            if (pItem.hasWorldPos)
            {
                pPos = new Vector3(pItem.worldX, pItem.worldY, 0f);
                return true;
            }
            return false;
        }

        private void DismissActive()
        {
            ShowNext();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovered = true;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hovered = false;
        }

        private void Update()
        {
            if (_active == null) return;
            if (!LineageRules.IMPERIAL_VISUALS_ENABLED)
            {
                ClearQueueAndHide();
                return;
            }

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;

            // 鼠标悬停时暂停停留倒计时，方便阅读与点击定位按钮。
            if (!_hovered || _elapsed < FadeInSeconds)
            {
                _elapsed += dt;
            }

            float total = FadeInSeconds + HoldSeconds + FadeOutSeconds;
            if (_elapsed < FadeInSeconds)
            {
                _group.alpha = Mathf.Clamp01(_elapsed / FadeInSeconds);
            }
            else if (_elapsed < FadeInSeconds + HoldSeconds)
            {
                _group.alpha = 1f;
            }
            else if (_elapsed < total)
            {
                float t = (_elapsed - FadeInSeconds - HoldSeconds) / FadeOutSeconds;
                _group.alpha = Mathf.Clamp01(1f - t);
            }
            else
            {
                ShowNext();
            }
        }

        private void OnDestroy()
        {
            if (_runner == this) _runner = null;
        }
    }
}
