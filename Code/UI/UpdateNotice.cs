using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>更新提醒只在站点版本高于本地版本时显示，并提供下载站与交流群入口。</summary>
internal static class UpdateNotice
{
    private const string ModPageUrl = "https://xingkongshe.top/mods.html";

    internal static void Show(string pCurrentVersion, string pLatestVersion)
    {
        CanvasMain main = CanvasMain.instance;
        if (main == null || main.canvas_windows == null) return;

        string title = UiKit.Localize("cn_update_notice_title", "《宗法制》有新版本");
        float windowHeight = UiMobile.Touch ? 500f : 420f;
        UiWindow window = UiWindow.OpenModal(main.canvas_windows.transform, title, 540f, windowHeight, null);
        if (window == null) return;

        RectTransform textParent = window.Content;
        float textWidth = window.ContentWidth - 36f;
        if (UiMobile.Touch)
            textParent = CreateBodyScroll(window, out textWidth);

        float y = 12f;
        AddText(window, string.Format(UiKit.Localize("cn_update_notice_versions",
            "当前版本：{0}\n最新版本：{1}"), pCurrentVersion, pLatestVersion), textParent, textWidth, ref y, UiPalette.SlabGold);
        AddText(window, UiKit.Localize("cn_update_notice_body",
            "星空社已发布新版，可前往下载。\n使用 OWL 的玩家可在启动器模组页更新。"), textParent, textWidth, ref y, UiPalette.SlabInk);
        AddText(window, UiKit.Localize("cn_update_notice_group",
            "模组交流与反馈\nQQ群 1136063960"), textParent, textWidth, ref y, UiPalette.SlabInkMuted);

        if (UiMobile.Touch)
        {
            float buttonY = window.ContentHeight - 150f;
            UiToolbar.CompactButton(window.Content, "cn_update_notice_site",
                UiKit.Localize("cn_update_notice_site_button", "前往星空社下载"), 20f, buttonY,
                () => OpenAndClose(ModPageUrl, window), UiToolbar.ButtonTone.Gold, window.ContentWidth - 40f, UiPalette.TouchActionHeight);
            UiToolbar.CompactButton(window.Content, "cn_update_notice_group",
                UiKit.Localize("cn_update_notice_group_button", "模组交流群"), 20f, buttonY + 52f,
                () => OpenAndClose(ModGuideEntry.FeedbackGroupUrl, window), UiToolbar.ButtonTone.Stone, window.ContentWidth - 40f, UiPalette.TouchActionHeight);
            UiToolbar.CompactButton(window.Content, "cn_update_notice_copy_group",
                UiKit.Localize("cn_mobile_copy_group", "复制群号"), 20f, buttonY + 104f,
                ModGuideEntry.CopyGroup,
                UiToolbar.ButtonTone.Stone, window.ContentWidth - 40f, UiPalette.TouchActionHeight);
        }
        else
        {
            float buttonY = window.ContentHeight - UiToolbar.ButtonHeight - 14f;
            float buttonWidth = Mathf.Min(190f, (window.ContentWidth - 48f) * 0.5f);
            float gap = 10f;
            float left = (window.ContentWidth - buttonWidth * 2f - gap) * 0.5f;
            UiToolbar.CompactButton(window.Content, "cn_update_notice_site",
                UiKit.Localize("cn_update_notice_site_button", "前往星空社下载"), left, buttonY,
                () => OpenAndClose(ModPageUrl, window), UiToolbar.ButtonTone.Gold, buttonWidth);
            UiToolbar.CompactButton(window.Content, "cn_update_notice_group",
                UiKit.Localize("cn_update_notice_group_button", "模组交流群"), left + buttonWidth + gap, buttonY,
                () => OpenAndClose(ModGuideEntry.FeedbackGroupUrl, window), UiToolbar.ButtonTone.Stone, buttonWidth);
        }
    }

    private static RectTransform CreateBodyScroll(UiWindow pWindow, out float pWidth)
    {
        pWidth = pWindow.ContentWidth - 40f;
        float height = pWindow.ContentHeight - 178f;
        GameObject viewportObject = new GameObject("cn_update_body_viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        viewportObject.transform.SetParent(pWindow.Content, false);
        RectTransform viewport = (RectTransform)viewportObject.transform;
        UiKit.TopLeft(viewport, 20f, 12f, pWidth, height);
        Image background = viewportObject.GetComponent<Image>();
        background.sprite = UiChrome.RecessWell(false);
        background.type = Image.Type.Sliced;
        background.color = Color.white;
        background.raycastTarget = true;

        GameObject contentObject = new GameObject("cn_update_body_content", typeof(RectTransform));
        contentObject.transform.SetParent(viewport, false);
        RectTransform content = (RectTransform)contentObject.transform;
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(0f, 1f);
        content.pivot = new Vector2(0f, 1f);
        ScrollRect scroll = viewportObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 24f;
        return content;
    }

    private static void AddText(UiWindow pWindow, string pText, RectTransform pParent,
                                float pWidth, ref float pY, Color pColor)
    {
        Text text = UiKit.TextAt(pParent, pText, UiPalette.ReaderDetailSize,
            TextAnchor.UpperLeft, pColor, 10f, pY, pWidth - 20f, 24f, UiFontRole.Body);
        text.supportRichText = false;
        text.raycastTarget = false;
        float height = Mathf.Max(24f, Mathf.Ceil(text.preferredHeight) + 4f);
        text.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        if (pParent != pWindow.Content)
            (pParent as RectTransform).sizeDelta = new Vector2(pWidth, pY + height + 12f);
        pY += height + 12f;
    }

    private static void OpenAndClose(string pUrl, UiWindow pWindow)
    {
        Application.OpenURL(pUrl);
        if (!UiMobile.Touch && pWindow != null) pWindow.Close();
    }
}
