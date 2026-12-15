using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed partial class CourtOverviewWindow
{
    private static UiUnitAvatarElement _courtAvatar;
    private Texture2D _palace;

    private void OnDestroy()
    {
        if (_palace != null) Destroy(_palace);
    }

    private void DrawRealmDate()
    {
        RectTransform slot = _window.HeaderLeft;
        UiKit.Clear(slot);
        string date = LineageReport.CurrentEraText(_kingdom);
        if (string.IsNullOrWhiteSpace(date)) date = _court.Year + "年";
        float width = slot.sizeDelta.x;
        float nameWidth = UiTextFit.Estimate(_court.Name, UiPalette.ReaderTitleSize) + 6f;
        bool stacked = nameWidth + 26f + UiTextFit.Estimate(date, UiPalette.ReaderBodySize) > width;
        if (stacked)
        {
            width += 8f;
            BannerText(slot, _court.Name, UiPalette.ReaderBodySize, UiPalette.SlabGold, -4f, 12f, width, 25f, UiFontRole.Title);
            int size = Mathf.Clamp(Mathf.FloorToInt(width / UiTextFit.Estimate(date, 1f)),
                UiPalette.TitleSize, UiPalette.ReaderNoteSize);
            Caption(slot, date, UiPalette.SlabInk, -4f, 34f, width, 29f, size, TextAnchor.MiddleLeft);
            return;
        }
        BannerText(slot, _court.Name, UiPalette.ReaderTitleSize, UiPalette.SlabGold, 0f, 12f, nameWidth, 50f, UiFontRole.Title);
        BannerPanel(slot, nameWidth + 9f, 25f, 1f, 24f, UiPalette.Bronze);
        BannerText(slot, date, UiPalette.ReaderBodySize, UiPalette.SlabInk, nameWidth + 22f, 12f,
            width - nameWidth - 22f, 50f);
    }

    private void DrawBanner(RectTransform root, float width, float height)
    {
        BannerPanel(root, 0f, 0f, width, height, UiPalette.BronzeDim);
        BannerPanel(root, 1f, 1f, width - 2f, height - 2f, UiPalette.SlabRecess);
        float margin = width < 720f ? 8f : 14f;
        float side = width < 420f ? Mathf.Clamp(width - 241f, 102f, 176f) : Mathf.Clamp(width * 0.26f, 176f, 258f);
        float half = (height - 2f) * 0.5f;
        float divider = width - side - 1f;
        float size = Mathf.Min(Mathf.Round(height * 0.72f), divider - 158f - margin * 2f);
        float textLeft = size >= 36f ? size + margin * 2f : margin;
        float lordWidth = Mathf.Min(divider, Mathf.Max(textLeft + 158f, width * 0.28f));
        float sceneWidth = divider - lordWidth;
        if (sceneWidth < 90f) lordWidth = divider;
        else
        {
            var scene = new GameObject("cn_court_palace", typeof(RectTransform), typeof(RawImage));
            scene.transform.SetParent(root, false);
            var image = scene.GetComponent<RawImage>();
            float sceneHeight = Mathf.Min(height - 2f, sceneWidth * 0.36f);
            UiKit.TopLeft(image.rectTransform, lordWidth, height - sceneHeight - 1f, sceneWidth, sceneHeight);
            if (_palace == null) _palace = PaintPalace();
            image.texture = _palace;
            image.raycastTarget = false;
        }

        CourtPerson ruler = _court.Ruler;
        if (ruler == null) textLeft = margin;
        Transform lord = BannerLink(root, ruler, 1f, 1f, lordWidth - 1f, height - 2f);
        if (size >= 36f && ruler != null)
        {
            float portraitTop = Mathf.Floor(half - size * 0.5f);
            BannerPanel(lord, margin - 2f, portraitTop - 2f, size + 4f, size + 4f, UiPalette.Bronze);
            Portrait(lord, ruler, margin, portraitTop, size);
        }
        float textWidth = lordWidth - textLeft - 3f;
        float start = half - 52f;
        BannerText(lord, _court.Name + " · " + L("ruler", "君主"), UiPalette.ReaderNoteSize,
            UiPalette.SlabGold, textLeft, start, textWidth, 22f);
        BannerText(lord, ruler?.Name ?? Vacant, UiPalette.ReaderTitleSize, UiPalette.SlabInk,
            textLeft, start + 22f, textWidth, 38f, UiFontRole.Title);
        if (ruler != null)
        {
            string age = string.Format(L("age", "{0}岁"), ruler.Age);
            string term = _court.Review.ReignYears is int years ? string.Format(L("reign", "在位{0}年"), years) : Unknown;
            BannerText(lord, age + " · " + term, UiPalette.ReaderNoteSize, UiPalette.SlabInkMuted,
                textLeft, start + 60f, textWidth, 22f);
        }
        string phase = _court.Review.Phase;
        float phaseWidth = Mathf.Min(textWidth * 0.48f, UiTextFit.Estimate(phase, UiPalette.ReaderNoteSize) + 14f);
        Badge(phase, textLeft, phaseWidth);
        if (ruler != null)
            Badge(L("prestige", "威望") + " " + Count(_court.Review.Prestige?.Score),
                textLeft + phaseWidth + 5f, textWidth - phaseWidth - 5f);

        BannerPanel(root, divider, 1f, 1f, height - 2f, UiPalette.BronzeDim);
        Companion(_court.Regent, _court.Regent == null ? L("regent", "辅政") : _court.RegentKind, 1f);
        Companion(_court.Heir, _court.HeirDeclared ? UiKit.Localize("trait_cn_heir", "储君") : L("presumed", "推定首位"), half + 1f);
        BannerPanel(root, divider + margin, half, side - 2f * margin, 1f, UiPalette.SlabRaised);

        void Badge(string value, float left, float available)
        {
            float extent = Mathf.Min(available, UiTextFit.Estimate(value, UiPalette.ReaderNoteSize) + 14f);
            BannerPanel(lord, left, start + 83f, extent, 22f, UiPalette.BronzeDim);
            BannerPanel(lord, left + 1f, start + 84f, extent - 2f, 20f, UiPalette.SlabButtonGold);
            BannerText(lord, value, UiPalette.ReaderNoteSize, UiPalette.SlabGold, left + 4f, start + 83f,
                extent - 8f, 22f).alignment = TextAnchor.MiddleCenter;
        }

        void Companion(CourtPerson person, string title, float top)
        {
            Transform link = BannerLink(root, person, divider + 1f, top, side - 1f, half);
            float left = margin;
            if (person != null && side >= 150f)
            {
                float avatar = Mathf.Min(42f, half - 8f);
                Portrait(link, person, margin, (half - avatar) * 0.5f, avatar);
                left += avatar + 8f;
            }
            float available = side - left - 22f;
            BannerText(link, title, UiPalette.ReaderNoteSize, UiPalette.SlabInkMuted, left, half * 0.5f - 25f, available, 22f);
            BannerText(link, person?.Name ?? Vacant, UiPalette.ReaderBodySize,
                person == null ? UiPalette.SlabInkMuted : UiPalette.SlabInk, left, half * 0.5f - 3f, available, 28f);
            if (person != null) BannerText(link, ">", UiPalette.ReaderBodySize, UiPalette.BronzeHi, side - 19f, 0f, 18f, half);
        }
    }

    private Transform BannerLink(Transform root, CourtPerson person, float left, float top, float width, float height)
    {
        Image face = BannerPanel(root, left, top, width, height, UiPalette.SlabRecess);
        if (person == null) return face.transform;
        face.raycastTarget = true;
        var button = face.gameObject.AddComponent<Button>();
        button.targetGraphic = face;
        button.colors = UiPalette.PlateTint();
        button.onClick.AddListener(() =>
        {
            _history.Clear();
            Show(person);
        });
        return face.transform;
    }

    private static Text BannerText(Transform parent, string value, int size, Color color, float left, float top,
        float width, float height, UiFontRole role = UiFontRole.Body)
    {
        var text = UiKit.TextAt(parent, UiTextFit.Fit(value, null, width, size), size, TextAnchor.MiddleLeft,
            color, left, top, width, height, role);
        text.supportRichText = false;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        return text;
    }

    private static Image BannerPanel(Transform parent, float left, float top, float width, float height, Color color) =>
        Block(parent, "cn_court_panel", left, top, width, height, color).GetComponent<Image>();

    private void Portrait(Transform parent, CourtPerson person, float left, float top, float size)
    {
        Image well = BannerPanel(parent, left, top, size, size, UiPalette.SlabDeep);
        well.sprite = UiChrome.RecessWell(true);
        well.type = Image.Type.Sliced;
        if (person?.Actor?.data == null || !person.Actor.isAlive() || person.Actor.getID() != person.Id) return;
        if (_courtAvatar == null) _courtAvatar = Resources.Load<UiUnitAvatarElement>("ui/UnitAvatarElement");
        if (_courtAvatar == null) return;
        var portrait = Instantiate(_courtAvatar, well.transform);
        portrait.show_banner_clan = false;
        portrait.show_banner_kingdom = false;
        if (portrait.clanBanner != null) portrait.clanBanner.gameObject.SetActive(false);
        if (portrait.kingdomBanner != null) portrait.kingdomBanner.gameObject.SetActive(false);
        var rect = (RectTransform)portrait.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.localScale = Vector3.one * ((size - 4f) / Mathf.Max(1f, Mathf.Max(rect.rect.width, rect.rect.height)));
        var group = portrait.GetComponent<CanvasGroup>() ?? portrait.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        foreach (Button button in portrait.GetComponentsInChildren<Button>(true)) button.enabled = false;
        foreach (TipButton tip in portrait.GetComponentsInChildren<TipButton>(true)) tip.enabled = false;
        portrait.show(person.Actor);
        well.raycastTarget = true;
        var link = parent.GetComponent<Button>();
        UiDoubleClick.Attach(well.gameObject, () => link?.onClick.Invoke(), () => OpenPerson(person));
    }

    private void OpenPerson(CourtPerson person)
    {
        Actor live = ClanLineageCanvas.Live(person.Id);
        if (live == null || live != person.Actor || live.kingdom != _kingdom || SelectedMetas.selected_kingdom != _kingdom) return;
        _window.Close();
        ActionLibrary.openUnitWindow(live);
    }

    private static Texture2D PaintPalace()
    {
        const int width = 280, height = 76;
        var pixels = new Color32[width * height];
        Color bronze = UiPalette.Bronze;
        Color sun = Color.Lerp(UiPalette.SealInk, UiPalette.BronzeHi, 0.6f);
        Color cloud = Color.Lerp(UiPalette.BronzeDim, UiPalette.Bronze, 0.4f);
        Color wall = Color.Lerp(UiPalette.SealButtonActive, UiPalette.BronzeDim, 0.43f);
        Color pillar = Color.Lerp(UiPalette.SealInk, UiPalette.Bronze, 0.35f);
        Color ridge = Color.Lerp(UiPalette.BronzeHi, bronze, 0.55f);
        Color roof = Color.Lerp(UiPalette.SlabDeep, UiPalette.SlabRaised, 0.13f);
        Draw(UiPalette.SlabRecess, 0, 0, width, height);
        for (int row = -11; row <= 11; row++)
        {
            int radius = Mathf.RoundToInt(Mathf.Sqrt(125 - row * row));
            Draw(sun, 206 - radius, 23 + row, radius * 2);
        }
        foreach (var (left, top, length) in new[] { (31, 28, 36), (69, 15, 24), (182, 19, 25), (209, 26, 43), (232, 13, 16) })
        {
            Draw(cloud, left, top, length);
            Draw(cloud, left + 6, top - 2, 10, 2);
            Draw(cloud, left + 11, top - 3, 7);
        }
        for (int column = 0; column < width; column++)
        {
            float peak = 42f + 8f * Mathf.Sin(column / 16f) + 4f * Mathf.Cos(column / 7f) + Mathf.Cos(column / 2f);
            Draw(UiPalette.SlabRaised, column, Mathf.RoundToInt(peak), 1, 40);
            Draw(UiPalette.SlabBase, column, Mathf.RoundToInt(peak + 8f + 5f * Mathf.Sin(column / 7f)), 1, 40);
        }
        Hall(65, 65, 23, 10);
        Hall(225, 65, 27, 10);
        Hall(141, 43, 24, 15);
        Hall(141, 63, 39, 15);
        foreach (int center in new[] { 87, 195 })
        {
            Hall(center, 56, 10, 9);
            Hall(center, 67, 13, 6);
        }
        Draw(roof, 18, 66, 244, 10);
        Draw(cloud, 36, 66, 210);
        for (int step = 0; step < 6; step++) Draw(UiPalette.SlabInkFaint, 126 - step * 2, 64 + step * 2, 30 + step * 4);
        for (int column = 0; column < width; column++)
        {
            int depth = Mathf.Min(column, width - 1 - column);
            if (depth >= 26) continue;
            for (int row = 0; row < height; row++)
                if ((column * 7 + row * 13) % 27 >= depth) Draw(UiPalette.SlabRecess, column, row, 1);
        }
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "cn_court_palace", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;

        void Draw(Color32 color, int left, int top, int length, int rows = 1)
        {
            for (int row = top; row < top + rows && row < height; row++)
                for (int column = left; column < left + length; column++)
                    pixels[(height - row - 1) * width + column] = color;
        }

        void Hall(int center, int floor, int span, int rise)
        {
            int top = floor - rise;
            Draw(UiPalette.SlabDeep, center - span, top, span * 2, rise);
            Draw(wall, center - span + 2, top + 2, span * 2 - 4, rise - 3);
            for (int left = center - span + 3; left < center + span - 1; left += 5)
            {
                Draw(UiPalette.TabletFounder, left, top + 3, 3, rise - 4);
                Draw(ridge, left, top + 4, 2, 3);
                Draw(pillar, left + 3, top + 2, 1, rise - 2);
            }
            int roofTop = top - 8;
            Draw(ridge, center - span + 6, roofTop, 2 * span - 12);
            for (int row = 0; row < 8; row++)
            {
                int edge = span - 7 + Mathf.RoundToInt(row * row * 0.25f);
                Draw(row == 7 ? UiPalette.ShadowHard : roof, center - edge, roofTop + row + 1, edge * 2, 2);
                for (int tile = -edge; tile < edge; tile += 4)
                    Draw(UiPalette.SlabRaised, center + tile, roofTop + row + 1, 2);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                for (int step = 0; step < 5; step++)
                    Draw(bronze, center + (span + 4 + step) * side, roofTop + 7 - step * step / 6, 2);
                Draw(ridge, center + (span - 6) * side, roofTop - 2, 1, 3);
            }
            Draw(ridge, center - span - 3, roofTop + 7, span * 2 + 7);
            Draw(bronze, center - span - 1, floor, span * 2 + 2);
        }
    }
}
