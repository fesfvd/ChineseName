using System.Collections;
using System.IO;
using Chinese_Name.constants;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal static class ModWelcomeWindow
{
    private const float Inset = 12f;
    private const float Gap = 8f;
    private static UiWindow _support;
    internal static bool SupportOpen => _support != null;

    internal static IEnumerator ShowOnce()
    {
        if (PlayerPrefs.GetInt(DataS.welcome_seen) != 0) yield break;
        while (!Config.game_loaded || World.world == null ||
               CanvasMain.instance == null || CanvasMain.instance.canvas_windows == null ||
               !CanvasMain.instance.canvas_windows.isActiveAndEnabled || !CanvasMain.isBottomBarShowing() ||
               ScrollWindow.isAnimationActive() || UiWindow.HasOpenWindow)
            yield return null;

        if (PlayerPrefs.GetInt(DataS.welcome_seen) != 0) yield break;
        UiWindow welcome = Open(CanvasMain.instance.canvas_windows.transform);
        while (welcome != null || ModGuideTour.Active || SmoothLoader.isLoading() || UiWindow.HasOpenWindow) yield return null;
    }

    private static void RememberVisit()
    {
        if (PlayerPrefs.GetInt(DataS.welcome_seen) != 0) return;
        PlayerPrefs.SetInt(DataS.welcome_seen, 1);
        PlayerPrefs.Save();
    }

    internal static UiWindow Open(Transform anchor, UnityEngine.Events.UnityAction leaveGuide = null, bool tutorial = false)
    {
        ModGuideTour.Stop();
        UiWindow window = UiWindow.OpenReader(anchor, PlaqueStyle.Court,
            UiKit.Localize("cn_mod_guide_reader_name", "宗法制"), 940f, 790f, RememberVisit);
        if (window == null) return null;
        window.SetSubtitle(UiKit.Localize("cn_welcome_title", "初识宗法制"));
        var chapters = new[]
        {
            (ModGuideTour.Route.Briefing, PlaqueStyle.Timeline, UiKit.Localize("cn_tour_brief", "天下局势"),
                UiKit.Localize("cn_tour_brief_desc", "哪一国正陷入危局？打开史官简报，从天命看到危局，再翻看近十年的大事。")),
            (ModGuideTour.Route.Court, PlaqueStyle.Court, UiKit.Localize("cn_tour_court", "朝堂与兵权"),
                UiKit.Localize("cn_tour_court_desc", "朝中谁家握有重兵？入朝看各城太守、都尉，再把宗室与异姓诸族的兵权放在一起比。")),
            (ModGuideTour.Route.Army, PlaqueStyle.Army, UiKit.Localize("cn_tour_army", "军团与军志"),
                UiKit.Localize("cn_tour_army_desc", "京师靠谁守卫？在军团名册里找统领和驻城，挑一支军团追读它的征战。")),
            (ModGuideTour.Route.History, PlaqueStyle.History, UiKit.Localize("cn_tour_history", "列国兴亡"),
                UiKit.Localize("cn_tour_history_desc", "同一片疆土，换过几家君王？沿天下年表翻到一国的实录，追查改朝、争统与复国。")),
            (ModGuideTour.Route.Family, PlaqueStyle.Clan, UiKit.Localize("cn_tour_family", "宗亲与姻缘"),
                UiKit.Localize("cn_tour_family_desc", "两个姓氏怎样结成亲家？各选一人，看他们之间的血缘与婚姻，沿着名字往回查。")),
            (ModGuideTour.Route.Naming, PlaqueStyle.Lineage, UiKit.Localize("cn_tour_naming", "姓氏与取名"),
                UiKit.Localize("cn_tour_naming_desc", "给人类、精灵、矮人和兽人各选一种取名风格。新生儿用新风格，故人的名字仍留在史书里。"))
        };

        void Begin(ModGuideTour.Route route)
        {
            ModGuideTour.Availability routeAvailability = ModGuideTour.GetAvailability(route);
            if (!routeAvailability.Ready)
            {
                WorldTip.showNowTop(routeAvailability.WaitText, false);
                window.RefreshLayout();
                return;
            }
            window.Close();
            leaveGuide?.Invoke();
            ModGuideTour.Begin(route, routeAvailability.Kingdom);
        }

        ClanScrollList list = null;
        window.EnableResponsive(() =>
        {
            Kingdom kingdom = ModGuideTour.FindKingdom();
            float position = list == null ? 1f : list.scroll.verticalNormalizedPosition;
            RectTransform content = window.Content;
            UiKit.Clear(content);
            float width = window.ContentWidth - Inset * 2f;
            float bottom = window.ContentHeight - UiPalette.TouchActionHeight - Gap;
            list = ClanScrollList.Create(content, content, width, window.ContentHeight - bottom + Gap, Gap, "cn_tour_books");
            UiKit.TopLeft((RectTransform)list.transform, Inset, 0f, width, bottom - Gap);
            list.content.GetComponent<VerticalLayoutGroup>().childControlHeight = true;
            float rowWidth = list.ListWidth - 4f;
            var lead = Row(list.content, rowWidth);
            float top = ModGuideWindow.PlaceParagraph((RectTransform)lead.transform,
                UiKit.Localize("cn_tour_lead", "一个孩子出生时有了姓名。几代之后，他的子孙或许分守边城，也可能争夺帝位。选一卷，跟着金框亲手查一查这个世界的故事。"),
                UiPalette.ReaderBodySize, UiPalette.SlabInk, Inset, Gap, rowWidth - Inset * 2f);
            string hint = tutorial ? UiKit.Localize("cn_tour_arrival", "教学世界已暂停。先看「列国兴亡」，找出与陈朝并立的三国，再到「朝堂与兵权」看谁掌兵。") :
                kingdom != null ? UiKit.Localize("cn_tour_country", "查看朝堂时，先从此国开始 · ") + kingdom.name :
                UiKit.Localize("cn_tour_empty", "想亲手建村，就从放下第一批居民开始。想直接读史，可以进入已有四国的教学世界。");
            lead.preferredHeight = top + 3f * Gap + ModGuideWindow.PlaceParagraph((RectTransform)lead.transform,
                hint, UiPalette.ReaderNoteSize, UiPalette.SlabGold, Inset, top + 2f * Gap, rowWidth - Inset * 2f);
            if (!tutorial)
            {
                bool startVillage = kingdom == null;
                float actionWidth = rowWidth - 2f * Inset;
                if (startVillage)
                {
                    actionWidth = (actionWidth - Gap) * 0.5f;
                    UiToolbar.CompactButton(lead.transform, "cn_tour_settle", UiKit.Localize("cn_tour_settle", "从建村开始"),
                        Inset, lead.preferredHeight, () => Begin(ModGuideTour.Route.Settle), UiToolbar.ButtonTone.Gold,
                        actionWidth, UiPalette.TouchActionHeight);
                }
                UiToolbar.CompactButton(lead.transform, "cn_tour_demo", UiKit.Localize("cn_tour_demo", "进入教学世界"),
                    rowWidth - Inset - actionWidth, lead.preferredHeight,
                    () => TutorialWorld.Confirm(window, leaveGuide), UiToolbar.ButtonTone.Stone, actionWidth, UiPalette.TouchActionHeight);
                lead.preferredHeight += UiPalette.TouchActionHeight + Gap;
            }
            var compatibility = Row(list.content, rowWidth);
            compatibility.preferredHeight = ModGuideWindow.PlaceParagraph((RectTransform)compatibility.transform,
                UiKit.Localize("cn_welcome_compatibility", "兼容提醒：本模组深度改写姓名生成、战争、王朝更替等原版逻辑。请勿与外交大修、帝国盒子、春秋等改动同类机制的模组同时开启。功能重叠或改写同一处原版逻辑，就会互相冲突；冲突不一定表现为闪退，也可能造成规则互相打架、数值异常或存档损坏。"),
                UiPalette.ReaderNoteSize, UiPalette.SlabGold, Inset, Gap, rowWidth - 2f * Inset) + Gap;
            int columns = rowWidth >= 700f ? 2 : 1;
            float bookWidth = (rowWidth - (columns - 1) * Gap) / columns;
            for (int start = 0; start < chapters.Length; start += columns)
            {
                LayoutElement row = Row(list.content, rowWidth);
                for (int column = 0; column < columns; column++)
                {
                    var (route, style, title, body) = chapters[start + column];
                    ModGuideTour.Availability routeAvailability = ModGuideTour.GetAvailability(route);
                    float height = Book(row.transform, column * (bookWidth + Gap), bookWidth, style, title, body,
                        routeAvailability.Ready, routeAvailability.WaitText, () => Begin(route));
                    row.preferredHeight = Mathf.Max(row.preferredHeight, height);
                }
            }
            var end = Row(list.content, rowWidth);
            end.preferredHeight = Gap + ModGuideWindow.PlaceParagraph((RectTransform)end.transform,
                UiKit.Localize("cn_welcome_return", "重看引导：宗 → 介绍与玩法 → 新手引导"),
                UiPalette.ReaderNoteSize, UiPalette.SlabInkMuted, Inset, 0f, rowWidth - 2f * Inset);
            float buttonWidth = Mathf.Min(150f, (width - Gap) * 0.5f);
            UiToolbar.CompactButton(content, "cn_welcome_reward", UiKit.Localize("cn_welcome_reward", "交流与支持"),
                Inset, bottom, () => ShowSupport(content), UiToolbar.ButtonTone.Stone, buttonWidth, UiPalette.TouchActionHeight);
            UiToolbar.CompactButton(content, "cn_welcome_skip", UiKit.Localize("cn_welcome_skip", "自行探索"),
                Inset + width - buttonWidth, bottom, window.Close, UiToolbar.ButtonTone.Stone, buttonWidth, UiPalette.TouchActionHeight);
            UiKit.ApplyFont(window.Frame);
            Canvas.ForceUpdateCanvases();
            list.scroll.verticalNormalizedPosition = position;
        });

        return window;
    }

    private static LayoutElement Row(Transform parent, float width)
    {
        var row = new GameObject("cn_tour_row", typeof(RectTransform), typeof(LayoutElement));
        row.transform.SetParent(parent, false);
        ((RectTransform)row.transform).sizeDelta = new Vector2(width, 0f);
        LayoutElement layout = row.GetComponent<LayoutElement>();
        layout.preferredWidth = width;
        return layout;
    }

    private static float Book(Transform parent, float left, float width, PlaqueStyle style, string title,
                              string body, bool available, string waitText, UnityEngine.Events.UnityAction start)
    {
        var host = new GameObject("cn_tour_book", typeof(RectTransform), typeof(Image), typeof(Button));
        host.transform.SetParent(parent, false);
        RectTransform panel = (RectTransform)host.transform;
        Image face = host.GetComponent<Image>();
        UiPlaque art = UiPlaque.Get(style);
        face.sprite = art.Face;
        face.type = Image.Type.Sliced;
        face.pixelsPerUnitMultiplier = host.GetComponentInParent<Canvas>().referencePixelsPerUnit;
        Button button = host.GetComponent<Button>();
        button.targetGraphic = face;
        button.interactable = available;
        button.colors = UiPalette.StoneTint();
        button.onClick.AddListener(start);
        float motif = Mathf.Min(100f, (width - 160f) * 0.5f);
        for (int side = 0; side < 2 && motif >= 42f; side++)
        {
            var wing = new GameObject("cn_tour_motif", typeof(RectTransform), typeof(RawImage));
            wing.transform.SetParent(panel, false);
            RawImage image = wing.GetComponent<RawImage>();
            image.texture = art.Ornament;
            image.raycastTarget = false;
            if (side == 1) image.uvRect = new Rect(1f, 0f, -1f, 1f);
            float height = motif * art.Ornament.height / art.Ornament.width;
            UiKit.TopLeft(image.rectTransform, side == 0 ? 16f : width - motif - 16f, 27f - height * 0.5f, motif, height);
        }
        UiKit.TextAt(panel, title, UiPalette.PlaqueTitleSize, TextAnchor.MiddleCenter, UiPalette.PlaqueGold,
            0f, 9f, width, 36f, UiFontRole.Title).raycastTarget = false;
        float textHeight = ModGuideWindow.PlaceParagraph(panel, body, UiPalette.ReaderDetailSize,
            UiPalette.SlabInk, 20f, 48f, width - 40f);
        float noteHeight = available ? 0f : ModGuideWindow.PlaceParagraph(panel, waitText, UiPalette.ReaderNoteSize,
            UiPalette.SlabGold, 20f, 52f + textHeight, width - 40f);
        string action = available ? UiKit.Localize("cn_tour_start", "带我去看") :
            UiKit.Localize("cn_tour_wait", "稍后可看");
        UiKit.TextAt(panel, action, UiPalette.ReaderNoteSize, TextAnchor.MiddleRight,
            available ? UiPalette.SlabGold : UiPalette.SlabInkMuted, 20f, 52f + textHeight + noteHeight, width - 40f, 25f).raycastTarget = false;
        UiKit.TopLeft(panel, left, 0f, width, textHeight + noteHeight + 89f);
        return panel.sizeDelta.y;
    }

    internal static void ShowSupport(Transform anchor)
    {
        if (SupportOpen) return;
        Texture2D texture = null;
        UiWindow window = UiWindow.OpenReader(anchor, PlaqueStyle.Hall, UiKit.Localize("cn_welcome_reward", "交流与支持"),
            590f, 730f, () =>
            {
                _support = null;
                if (texture != null) Object.Destroy(texture);
            });
        if (window == null) return;
        _support = window;
        window.SetSubtitle("QQ群 " + ModGuideEntry.FeedbackGroupNumber);
        try
        {
            string path = Path.Combine(Path.GetDirectoryName(ModGuideEntry.PagePath()), "group.jpg");
            texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!ImageConversion.LoadImage(texture, File.ReadAllBytes(path), true))
                throw new InvalidDataException(path);
        }
        catch (System.Exception error)
        {
            if (texture != null) Object.Destroy(texture);
            texture = null;
            ModClass.LogWarning("进群二维码读取失败：" + error.Message);
        }
        window.EnableResponsive(() =>
        {
            RectTransform content = window.Content;
            UiKit.Clear(content);
            float width = window.ContentWidth - 2f * Inset;
            float bottom = window.ContentHeight - UiPalette.TouchActionHeight - Gap;
            ClanScrollList list = ClanScrollList.Create(content, content, width, window.ContentHeight - bottom + Gap, Gap, "cn_group");
            UiKit.TopLeft((RectTransform)list.transform, Inset, 0f, width, bottom - Gap);
            list.content.GetComponent<VerticalLayoutGroup>().childControlHeight = true;
            float rowWidth = list.ListWidth - 4f;
            LayoutElement body = Row(list.content, rowWidth);
            float top = ModGuideWindow.PlaceParagraph((RectTransform)body.transform,
                UiKit.Localize("cn_welcome_reward_note", "欢迎来群里晒晒家谱和国史，聊聊你想改进的地方。《宗法制》全部功能免费开放。愿意赞助后续开发的朋友，可以在群里找我了解支持方式。"),
                UiPalette.ReaderBodySize, UiPalette.SlabInk, Inset, Gap, rowWidth - 2f * Inset) + Gap * 2f;
            if (texture != null)
            {
                float size = Mathf.Min(rowWidth, Mathf.Clamp(bottom - top - Gap, 280f, 420f));
                var image = new GameObject("cn_group_qr", typeof(RectTransform), typeof(RawImage));
                image.transform.SetParent(body.transform, false);
                RawImage code = image.GetComponent<RawImage>();
                code.texture = texture;
                code.uvRect = new Rect(0.1f, 0.48f - 0.4f * texture.width / texture.height, 0.8f, 0.8f * texture.width / texture.height);
                code.raycastTarget = false;
                UiKit.TopLeft(code.rectTransform, (rowWidth - size) * 0.5f, top, size, size);
                top += size;
            }
            body.preferredHeight = top;
            float buttonWidth = (width - Gap) * 0.5f;
            UiToolbar.CompactButton(content, "cn_group_join", UiKit.Localize("cn_group_join", "加入交流群"), Inset, bottom,
                () => Application.OpenURL(ModGuideEntry.FeedbackGroupUrl), UiToolbar.ButtonTone.Gold, buttonWidth, UiPalette.TouchActionHeight);
            UiToolbar.CompactButton(content, "cn_group_copy", UiKit.Localize("cn_mobile_copy_group", "复制群号"), Inset + buttonWidth + Gap, bottom,
                ModGuideEntry.CopyGroup, UiToolbar.ButtonTone.Stone, buttonWidth, UiPalette.TouchActionHeight);
            UiKit.ApplyFont(window.Frame);
        });
    }
}
