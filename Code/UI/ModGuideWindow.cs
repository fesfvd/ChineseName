using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>从宗页签直接阅读模组介绍与玩法，不依赖世界档案。</summary>
internal static class ModGuideWindow
{
    private const float Inset = 14f;
    private const float ToolbarGap = 8f;

    private static UiWindow _window;

    internal static void Open(Transform anchor)
    {
        if (_window != null) return;

        _window = UiWindow.OpenReader(anchor,
            UiKit.Localize("cn_patriarchal_guide", "介绍与玩法"), 720f, 660f, () => _window = null);
        if (_window == null) return;

        RectTransform content = _window.Content;
        UiToolbar.CompactButton(content, "cn_mod_guide_web",
            UiKit.Localize("cn_mod_guide_reader_web", "打开完整网页"), Inset, 0f,
            () => ModGuideEntry.OpenGuide(content));

        float top = UiToolbar.ButtonHeight + ToolbarGap;
        float scrollWidth = _window.ContentWidth - Inset * 2f;
        ClanScrollList list = ClanScrollList.Create(content, content, scrollWidth,
            top, 8f, "cn_mod_guide_scroll");
        UiKit.TopLeft((RectTransform)list.transform, Inset, top, scrollWidth, _window.ContentHeight - top);
        float rowWidth = list.ListWidth - 4f; // 滚动列左右各有 2 单位内边距

        UiSectionHeader.Centered(list.content, rowWidth, UiKit.Localize("cn_mod_guide_title", "模组介绍"));
        AddParagraph(list.content, rowWidth,
            UiKit.Localize("cn_mod_guide_reader_overview", "宗法制为世界补上中文命名、氏族传承与列国史书。"));

        UiSectionHeader.Centered(list.content, rowWidth,
            UiKit.Localize("cn_mod_guide_reader_gameplay", "玩法指南"));
        AddParagraph(list.content, rowWidth,
            UiKit.Localize("cn_mod_guide_reader_naming", "从「宗 → 设置」调整种族命名风格。"));
        AddParagraph(list.content, rowWidth,
            UiKit.Localize("cn_mod_guide_reader_clan", "从氏族窗的「世系」查宗谱和字辈。"));
        AddParagraph(list.content, rowWidth,
            UiKit.Localize("cn_mod_guide_reader_history", "从「天下年表」选择一段朝代，打开国史。"));
        AddParagraph(list.content, rowWidth,
            UiKit.Localize("cn_mod_guide_reader_merit", "从国家统计页进入太庙或凌烟阁。"));
        AddParagraph(list.content, rowWidth,
            UiKit.Localize("cn_mod_guide_reader_restoration", "在国史里查看复国记录。"));
        AddParagraph(list.content, rowWidth,
            UiKit.Localize("cn_mod_guide_reader_export", "从世界全史可以导出离线史书。"));
        list.ResetToTop();
    }

    private static void AddParagraph(RectTransform column, float rowWidth, string value)
    {
        GameObject row = new GameObject("cn_mod_guide_paragraph", typeof(RectTransform), typeof(LayoutElement));
        row.transform.SetParent(column, false);

        int size = UiPalette.ReaderBodySize;
        float textWidth = rowWidth - Inset * 2f;
        Text body = UiKit.TextAt(row.transform, value, size, TextAnchor.UpperLeft,
            UiPalette.SlabInk, Inset, 0f, textWidth, Mathf.Ceil(size * 1.45f));
        body.supportRichText = false;
        body.raycastTarget = false;

        LayoutElement layout = row.GetComponent<LayoutElement>();
        layout.preferredWidth = rowWidth;
        float height = ReaderParagraph.Place(body, Inset, 0f, textWidth);
        layout.preferredHeight = height;
        // 公共纵向列表不拉伸子项，滚动范围按实际行高计算。
        UiKit.TopLeft((RectTransform)row.transform, 0f, 0f, rowWidth, height);
    }
}
