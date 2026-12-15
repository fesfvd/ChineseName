using System;
using System.IO;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>触屏导出反馈：显示可读文本并提供复制；HTML 和整档导出显示保存位置。</summary>
internal static class UiExportPreview
{
    internal static void ShowFile(string path, string title)
    {
        CanvasMain main = CanvasMain.instance;
        if (main == null || main.canvas_windows == null) return;
        UiWindow window = UiWindow.OpenModal(main.canvas_windows.transform,
            title ?? UiKit.Localize("cn_mobile_open_export", "查看导出文件"), 640f, 620f, null);
        if (window == null) return;

        string text = null;
        string extension = Path.GetExtension(path ?? string.Empty);
        if (!string.Equals(extension, ".html", StringComparison.OrdinalIgnoreCase))
        {
            try { text = File.ReadAllText(path); }
            catch (Exception error) { Debug.LogWarning("[CN_Export] 无法预览导出文件：" + error.Message); }
        }
        if (string.IsNullOrEmpty(text))
            text = (Path.GetFileName(path) ?? string.Empty) + "\n\n" +
                UiKit.Localize("cn_mobile_export_location", "文件已保存到：") + "\n" + (path ?? string.Empty);
        string preview = text.Length > 24000 ? text.Substring(0, 24000) + "\n\n…" : text;
        BuildTextPreview(window, preview);
        AddCopyButton(window, text);
    }

    internal static void ShowDirectory(string path, string title)
    {
        CanvasMain main = CanvasMain.instance;
        if (main == null || main.canvas_windows == null) return;
        UiWindow window = UiWindow.OpenModal(main.canvas_windows.transform,
            title ?? UiKit.Localize("cn_mobile_open_export", "查看导出文件"), 640f, 360f, null);
        if (window == null) return;
        string text = UiKit.Localize("cn_mobile_export_location", "导出文件夹：") + "\n" + (path ?? string.Empty);
        Text label = UiKit.TextAt(window.Content, text, UiPalette.ReaderDetailSize,
            TextAnchor.UpperLeft, UiPalette.SlabInk, 18f, 18f, window.ContentWidth - 36f, 110f, UiFontRole.Body);
        label.supportRichText = false;
        label.raycastTarget = false;
        AddCopyButton(window, path ?? string.Empty);
    }

    private static void BuildTextPreview(UiWindow window, string text)
    {
        float bottom = 62f;
        float width = window.ContentWidth - 36f;
        float height = window.ContentHeight - bottom - 24f;
        GameObject viewportObject = new GameObject("cn_export_preview_viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        viewportObject.transform.SetParent(window.Content, false);
        RectTransform viewport = (RectTransform)viewportObject.transform;
        UiKit.TopLeft(viewport, 18f, 14f, width, height);
        Image image = viewportObject.GetComponent<Image>();
        image.sprite = UiChrome.RecessWell(false);
        image.type = Image.Type.Sliced;
        image.color = Color.white;
        image.raycastTarget = true;

        GameObject contentObject = new GameObject("cn_export_preview_content", typeof(RectTransform));
        contentObject.transform.SetParent(viewport, false);
        RectTransform content = (RectTransform)contentObject.transform;
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(0f, 1f);
        content.pivot = new Vector2(0f, 1f);
        content.anchoredPosition = Vector2.zero;

        Text body = UiKit.TextAt(content, text, UiPalette.ReaderDetailSize, TextAnchor.UpperLeft,
            UiPalette.SlabInk, 10f, 8f, width - 24f, 40f, UiFontRole.Body);
        body.supportRichText = false;
        body.raycastTarget = false;
        Canvas.ForceUpdateCanvases();
        float textHeight = Mathf.Max(height, body.preferredHeight + 16f);
        content.sizeDelta = new Vector2(width, textHeight);
        body.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, textHeight - 16f);

        ScrollRect scroll = viewportObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 24f;
    }

    private static void AddCopyButton(UiWindow window, string text)
    {
        UiToolbar.CompactButton(window.Content, "cn_export_preview_copy",
            UiKit.Localize("cn_mobile_copy_text", "复制正文"), 18f, window.ContentHeight - 54f,
            () =>
            {
                if (ModGuideEntry.TryCopy(text))
                    WorldTip.showNowTop(UiKit.Localize("cn_mobile_text_copied", "已复制"), false);
            }, UiToolbar.ButtonTone.Gold, window.ContentWidth - 36f, UiMobile.Touch ? UiPalette.TouchActionHeight : UiToolbar.ButtonHeight);
    }
}
