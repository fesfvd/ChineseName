using System.Collections.Generic;
using Chinese_Name.naming;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 字辈表（D209 · UI 3.4 口径 A）：把本族字辈诗一行一世排开，标出当代用字与拼名示例。
    ///
    /// - 消灭旧版 5 条通栏黑砖按钮，收口为顶部 L-1 单行凹槽操作条 + L-1 内凹编辑区（含 L-2 输入槽与实时校验）
    ///   + L-1 滚动谱面（固定「一世 · 始祖 · 本人不排字」、右缘 36×36 辈字方格、当代暖金高亮与「今」标、完整姓名示例）。
    /// - 自定义诗先留在草稿中预览逐世对照，确认保存前不写入本族；输入法组词回调不重建控件；取消/关窗/换族自动作废。
    /// </summary>
    internal sealed class GenerationTableWindow : MonoBehaviour
    {
        private const float DesignWidth = UiWindow.ReaderDesignWidth;
        private const float DesignHeight = UiWindow.ReaderDesignHeight;
        private const float PageInset = 12f;
        private const float SectionGap = 8f;
        private const float WellPad = 4f;
        private const float TileSize = 36f;
        // 硬约束：36×36 辈字方格内放 20 号字，文本框高 32（32/20=1.6 >= 1.375），绝不触发 Truncate 零顶点。
        private const int GlyphSize = 20;
        private const float OrderWidth = 76f;
        private const float NowWidth = 28f;
        private const float MinGlyphRowHeight = 54f;

        private static GenerationTableWindow _instance;

        private Clan _clan;
        private UiWindow _window;
        private RectTransform _toolbarHost;
        private RectTransform _topSlot;
        private RectTransform _listWell;
        private ClanScrollList _scroll;
        private Transform _column;

        private bool _editing;
        private bool _previewing;
        private string _draft = string.Empty;
        private string _preview = string.Empty;
        private string _notice = string.Empty;
        private InputField _input;
        private Text _feedback;

        internal static void Open(Clan pClan, Transform pAnchor)
        {
            if (pClan == null || pClan.data == null || pAnchor == null) return;
            if (_instance != null && _instance._clan == pClan)
            {
                _instance.transform.SetAsLastSibling();
                return;
            }

            if (_instance != null) Close();

            UiWindow window = UiWindow.OpenReader(pAnchor, PlaqueStyle.Clan, L("cn_generation_table_title", "字辈"),
                DesignWidth, DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            GenerationTableWindow shell = window.gameObject.AddComponent<GenerationTableWindow>();
            shell._window = window;
            shell._clan = pClan;
            _instance = shell;

            shell.Build();
            shell.Render();
        }

        internal static void Close()
        {
            GenerationTableWindow shell = _instance;
            _instance = null;
            if (shell != null && shell._window != null) shell._window.Close();
        }

        private void Build()
        {
            float width = Mathf.Max(200f, _window.ContentWidth - PageInset * 2f);

            GameObject barHost = new GameObject("cn_generation_toolbar_host", typeof(RectTransform));
            barHost.transform.SetParent(_window.Content, false);
            _toolbarHost = barHost.transform as RectTransform;
            UiKit.TopLeft(_toolbarHost, PageInset, 4f, width, UiToolbar.BarHeight);

            GameObject topGo = new GameObject("cn_generation_top_slot", typeof(RectTransform));
            topGo.transform.SetParent(_window.Content, false);
            _topSlot = topGo.transform as RectTransform;
            UiKit.TopLeft(_topSlot, PageInset, 4f + UiToolbar.BarHeight, width, 0f);

            _listWell = MakeRecess(_window.Content, "cn_generation_well", PageInset, 56f, width, 200f, false);
            float scrollW = Mathf.Max(120f, width - WellPad * 2f);
            _scroll = ClanScrollList.Create(_listWell, _listWell, scrollW, WellPad * 2f, 0f,
                "cn_generation_scroll", 14f);
            _column = _scroll.content;
            _scroll.scroll.viewport.GetComponent<Image>().color = UiPalette.Transparent;
        }

        private void Render()
        {
            if (_window == null || _column == null || _clan == null || _clan.data == null) return;

            string poem = _previewing ? _preview : GenerationName.GetPoem(_clan);
            int current = CurrentIndex(poem);
            string glyph = current >= 0 && current < poem.Length ? poem[current].ToString() : string.Empty;

            string clanTitle = string.IsNullOrEmpty(_clan.name)
                ? L("cn_generation_table_title", "字辈")
                : _clan.name + " · " + L("cn_generation_table_title", "字辈");
            _window.SetTitle(clanTitle);
            _window.SetSubtitle(_previewing
                ? L("cn_generation_preview_title", "字辈诗预览 · 尚未保存")
                : poem.Length == 0
                    ? L("cn_generation_empty", "本族尚未立字辈")
                    : current < 0
                        ? L("cn_generation_current_unknown", "每世一字 · 当前世次未知")
                        : string.Format(L("cn_generation_cycle", "每世一字 · 今用「{0}」"), glyph));

            _input = null;
            _feedback = null;

            float width = Mathf.Max(200f, _window.ContentWidth - PageInset * 2f);
            float y = 4f;

            float toolbarH = BuildToolbar(width, poem.Length);
            UiKit.TopLeft(_toolbarHost, PageInset, y, width, toolbarH);
            y += toolbarH;

            float topSlotH = BuildTopSlot(width);
            UiKit.TopLeft(_topSlot, PageInset, y + (topSlotH > 0f ? SectionGap : 0f), width, topSlotH);
            if (topSlotH > 0f) y += SectionGap + topSlotH;
            y += SectionGap;

            float wellH = Mathf.Max(140f, _window.ContentHeight - y - 4f);
            UiKit.TopLeft(_listWell, PageInset, y, width, wellH);

            float scrollW = Mathf.Max(120f, width - WellPad * 2f);
            float scrollH = Mathf.Max(100f, wellH - WellPad * 2f);
            UiKit.TopLeft(_scroll.transform as RectTransform, WellPad, WellPad, scrollW, scrollH);
            _scroll.SetWidth(scrollW);
            _scroll.SetSource(_listWell, WellPad * 2f);

            UiKit.Clear(_column);
            float listW = _scroll.ListWidth - 2f;

            AncestorRow(listW);

            if (poem.Length == 0)
            {
                EmptyPoemNiche(listW);
            }
            else
            {
                SubHintRow(listW, L("cn_generation_example_hint",
                    "姓名示例：按本族姓氏与该世辈字拼合，供预览用，不代表已有人物或保证未来抽得此名。"));
                for (int i = 0; i < poem.Length; i++)
                    GlyphRow(listW, poem, i, poem[i], i == current);
                WrapNoteRow(listW, string.Format(L("cn_generation_wrap",
                    "第 {0} 世起再从「{1}」起算。既有名字保留，之后生成或重新生成用当前诗；分宗另立一首。"),
                    poem.Length + 2, poem[0]));
            }

            if (_editing && !_previewing) DraftChanged(_draft);

            UiKit.ApplyFont(_window.Frame);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            _scroll.ResetToTop();
        }

        // ------------------------------------------------------------ 顶部单行凹槽操作条 & 编辑区

        private float BuildToolbar(float pWidth, int pPoemLen)
        {
            UiKit.Clear(_toolbarHost);
            RectTransform bar = UiToolbar.CreateBar(_toolbarHost, 0f, 0f, pWidth, UiToolbar.BarHeight, "cn_gen_bar");

            if (!_editing)
            {
                UiToolbar.StoneButton editBtn = UiToolbar.CompactButton(bar, "cn_generation_edit",
                    L("cn_generation_edit", "自定义本族字辈诗"), 0f, 0f, BeginEdit,
                    UiToolbar.ButtonTone.Gold, 0f, UiToolbar.ButtonHeight, 12);
                UiToolbar.StoneButton presetBtn = UiToolbar.CompactButton(bar, "cn_generation_preset",
                    L("cn_generation_preset", "从预设换一首 · 先预览"), 0f, 0f, NextPreset,
                    UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 12);

                float need = 10f + editBtn.width + 8f + presetBtn.width + 10f;
                if (need <= pWidth)
                {
                    float rowY = (UiToolbar.BarHeight - editBtn.height) * 0.5f;
                    editBtn.SetPosition(10f, rowY);
                    presetBtn.SetPosition(10f + editBtn.width + 8f, rowY);

                    float rightStart = 10f + editBtn.width + 8f + presetBtn.width + 12f;
                    float rightW = pWidth - 10f - rightStart;
                    if (rightW >= 72f)
                    {
                        string meta = pPoemLen > 0
                            ? string.Format(L("cn_generation_cycle_count", "共 {0} 字循环"), pPoemLen)
                            : L("cn_generation_empty", "本族尚未立字辈");
                        MakeText(bar, meta, 12, TextAnchor.MiddleRight, UiPalette.SlabInkMuted,
                            rightStart, rowY, rightW, editBtn.height, UiFontRole.Body);
                    }
                    return UiToolbar.BarHeight;
                }

                // 窄屏两行收口
                editBtn.SetPosition(10f, 6f);
                presetBtn.SetPosition(10f, 6f + editBtn.height + 6f);
                float h = 6f + editBtn.height + 6f + presetBtn.height + 6f;
                UiKit.TopLeft(bar, 0f, 0f, pWidth, h);
                return h;
            }

            if (_previewing)
            {
                UiToolbar.StoneButton[] btns =
                {
                    UiToolbar.CompactButton(bar, "cn_generation_save", L("cn_generation_save", "确认保存"),
                        0f, 0f, SavePoem, UiToolbar.ButtonTone.Gold, 0f, UiToolbar.ButtonHeight, 12),
                    UiToolbar.CompactButton(bar, "cn_generation_edit_again", L("cn_generation_edit_again", "返回编辑"),
                        0f, 0f, EditAgain, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 12),
                    UiToolbar.CompactButton(bar, "cn_generation_preset_next", L("cn_generation_preset_next", "换下一首预设诗"),
                        0f, 0f, NextPreset, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 12),
                    UiToolbar.CompactButton(bar, "cn_generation_cancel", L("cn_generation_cancel", "取消修改"),
                        0f, 0f, CancelEdit, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 12)
                };
                float h = FlowButtons(btns, pWidth, 10f, 6f, 7f, 6f);
                float finalH = Mathf.Max(UiToolbar.BarHeight, h);
                if (finalH <= UiToolbar.BarHeight + 1f)
                {
                    float rowY = (UiToolbar.BarHeight - UiToolbar.ButtonHeight) * 0.5f;
                    for (int i = 0; i < btns.Length; i++) btns[i].SetPosition(btns[i].rect.anchoredPosition.x, rowY);
                }
                UiKit.TopLeft(bar, 0f, 0f, pWidth, finalH);
                return finalH;
            }

            // 编辑态顶栏只放简洁输入提示
            string hint = string.Format(L("cn_generation_edit_hint",
                "输入 1–{0} 个汉字，可用空白与分句标点分隔；预览后确认保存。"), GenerationCore.MaxPoemLength);
            Text hintText = MakeText(bar, hint, 12, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted,
                12f, 6f, Mathf.Max(60f, pWidth - 24f), 20f, UiFontRole.Body);
            float hintH = Mathf.Max(22f, ReaderParagraph.Place(hintText, 12f, 8f, Mathf.Max(60f, pWidth - 24f)));
            float editBarH = Mathf.Max(UiToolbar.BarHeight, hintH + 14f);
            UiKit.TopLeft(bar, 0f, 0f, pWidth, editBarH);
            return editBarH;
        }

        private float BuildTopSlot(float pWidth)
        {
            UiKit.Clear(_topSlot);

            if (!_editing)
            {
                if (_notice.Length == 0) return 0f;
                return BuildNoticeStrip(pWidth, _notice, UiPalette.SlabGold);
            }

            if (_previewing)
            {
                // 预览态：薄提示带 + 供 SavePoem 缺字校验展示的反馈行
                float h = 0f;
                GameObject bannerGo = new GameObject("cn_gen_preview_banner", typeof(RectTransform), typeof(Image));
                bannerGo.transform.SetParent(_topSlot, false);
                RectTransform bannerRect = bannerGo.transform as RectTransform;
                Image bg = bannerGo.GetComponent<Image>();
                bg.color = UiPalette.SlabButtonGold;
                bg.raycastTarget = false;

                string previewText = L("cn_generation_preview_title", "字辈诗预览 · 尚未保存")
                    + " — " + L("cn_generation_edit_effects",
                        "仅应用本族。既有名字保留，后续生成或重新生成的名字用新诗；改诗长会改变循环对应，分宗仍另立诗。");
                Text label = MakeText(bannerRect, previewText, 12, TextAnchor.UpperLeft, UiPalette.SlabGold,
                    12f, 6f, Mathf.Max(60f, pWidth - 24f), 20f, UiFontRole.Body);
                float lh = Mathf.Max(20f, ReaderParagraph.Place(label, 12f, 6f, Mathf.Max(60f, pWidth - 24f)));
                h = lh + 12f;
                UiKit.TopLeft(bannerRect, 0f, 0f, pWidth, h);
                UiKit.Hairline(bannerRect, 0f, 0f, pWidth, UiPalette.BronzeHi);
                UiKit.Hairline(bannerRect, 0f, h - 1f, pWidth, UiPalette.EdgeDark);

                // 缺字校验反馈槽（默认空文本，仅失败时显字）
                _feedback = MakeText(_topSlot, string.Empty, 12, TextAnchor.MiddleLeft,
                    UiPalette.MartialInk, 12f, h + 4f, Mathf.Max(60f, pWidth - 24f), 20f, UiFontRole.Body);
                return h + 26f;
            }

            // 自定义编辑态：L-1 内凹编辑区（L-2 输入槽 + 实时校验反馈 + 紧凑操作按钮 + 影响说明）
            const float pad = 11f;
            float innerW = Mathf.Max(100f, pWidth - pad * 2f);
            RectTransform box = MakeRecess(_topSlot, "cn_gen_editor_box", 0f, 0f, pWidth, 160f, false);

            // L-2 深凹多行输入框
            float inputH = 68f;
            RectTransform inputBox = MakeRecess(box, "cn_generation_input", pad, pad, innerW, inputH, true);
            inputBox.gameObject.AddComponent<RectMask2D>();
            Image inputBg = inputBox.GetComponent<Image>();
            inputBg.raycastTarget = true;

            _input = inputBox.gameObject.AddComponent<InputField>();
            _input.targetGraphic = inputBg;
            _input.transition = Selectable.Transition.ColorTint;
            _input.colors = UiPalette.StoneTint();
            _input.lineType = InputField.LineType.MultiLineNewline;

            Text inputText = UiKit.TextAt(inputBox, string.Empty, 16, TextAnchor.UpperLeft,
                UiPalette.SlabInk, 10f, 8f, Mathf.Max(40f, innerW - 20f), inputH - 16f, UiFontRole.Body);
            inputText.supportRichText = false;
            inputText.raycastTarget = false;
            inputText.lineSpacing = 1.35f;
            _input.textComponent = inputText;
            _input.text = _draft;
            _input.onValueChanged.AddListener(DraftChanged);

            float cy = pad + inputH + 6f;
            _feedback = MakeText(box, string.Empty, 12, TextAnchor.MiddleLeft, UiPalette.SlabGold,
                pad, cy, innerW, 20f, UiFontRole.Body);
            cy += 24f;

            UiToolbar.StoneButton[] editBtns =
            {
                UiToolbar.CompactButton(box, "cn_generation_preview", L("cn_generation_preview", "预览逐世用字"),
                    0f, 0f, PreviewPoem, UiToolbar.ButtonTone.Gold, 0f, UiToolbar.ButtonHeight, 12),
                UiToolbar.CompactButton(box, "cn_generation_preset_next", L("cn_generation_preset_next", "换下一首预设诗"),
                    0f, 0f, NextPreset, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 12),
                UiToolbar.CompactButton(box, "cn_generation_cancel", L("cn_generation_cancel", "取消修改"),
                    0f, 0f, CancelEdit, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, 12)
            };
            float btnsEnd = FlowButtons(editBtns, pWidth, pad, cy, 7f, 6f);
            cy = btnsEnd + 4f;

            string effects = L("cn_generation_edit_effects",
                "仅应用本族。既有名字保留，后续生成或重新生成的名字用新诗；改诗长会改变循环对应，分宗仍另立诗。");
            Text effText = MakeText(box, effects, 12, TextAnchor.UpperLeft, UiPalette.SlabInkFaint,
                pad, cy, innerW, 20f, UiFontRole.Body);
            float effH = Mathf.Max(18f, ReaderParagraph.Place(effText, pad, cy, innerW));
            float totalH = cy + effH + pad;
            UiKit.TopLeft(box, 0f, 0f, pWidth, totalH);
            return totalH;
        }

        private float BuildNoticeStrip(float pWidth, string pText, Color pColor)
        {
            GameObject go = new GameObject("cn_gen_notice", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_topSlot, false);
            RectTransform rect = go.transform as RectTransform;
            Image bg = go.GetComponent<Image>();
            bg.color = UiPalette.SlabButtonGold;
            bg.raycastTarget = false;

            Text text = MakeText(rect, pText, 12, TextAnchor.MiddleLeft, pColor,
                12f, 5f, Mathf.Max(60f, pWidth - 24f), 20f, UiFontRole.Body);
            float h = Mathf.Max(20f, ReaderParagraph.Place(text, 12f, 6f, Mathf.Max(60f, pWidth - 24f))) + 10f;
            UiKit.TopLeft(rect, 0f, 0f, pWidth, h);
            UiKit.Hairline(rect, 0f, 0f, pWidth, UiPalette.Bronze);
            UiKit.Hairline(rect, 0f, h - 1f, pWidth, UiPalette.EdgeDark);
            return h;
        }

        private static float FlowButtons(UiToolbar.StoneButton[] pButtons, float pMaxWidth,
                                         float pStartX, float pStartY, float pGapX, float pGapY)
        {
            float x = pStartX;
            float y = pStartY;
            float rowH = UiToolbar.ButtonHeight;
            for (int i = 0; i < pButtons.Length; i++)
            {
                UiToolbar.StoneButton btn = pButtons[i];
                if (x > pStartX && x + btn.width + pStartX > pMaxWidth)
                {
                    x = pStartX;
                    y += rowH + pGapY;
                }
                btn.SetPosition(x, y);
                x += btn.width + pGapX;
                if (btn.height > rowH) rowH = btn.height;
            }
            return y + rowH + pGapY;
        }

        // ------------------------------------------------------------ 当代位次

        private int CurrentIndex(string pPoem)
        {
            if (pPoem.Length == 0 || _clan == null || _clan.data == null) return -1;
            if (World.world == null || World.world.units == null) return -1;

            int youngest = -1;
            List<Actor> alive = World.world.units.units_only_alive;
            for (int i = 0; i < alive.Count; i++)
            {
                Actor unit = alive[i];
                if (unit == null || unit.data == null || unit.isRekt()) continue;
                if (unit.clan != _clan) continue;
                if (GenerationName.TryResolveRank(unit, _clan, out int rank) && rank > youngest)
                    youngest = rank;
            }
            if (youngest < 0) return -1;

            return GenerationCore.IndexFor(youngest, 1, pPoem.Length);
        }

        // ------------------------------------------------------------ 列表行

        private void AncestorRow(float pWidth)
        {
            const float h = 42f;
            RectTransform row = NewRow(pWidth, h, "cn_generation_ancestor", UiPalette.SlabDeep);
            MakeText(row, L("cn_generation_ancestor_label", "一世"), 14, TextAnchor.MiddleLeft,
                UiPalette.SlabInkMuted, 14f, 10f, OrderWidth, 22f, UiFontRole.Body);
            MakeText(row, L("cn_generation_ancestor_value", "始祖 · 本人不排字"), 14, TextAnchor.MiddleLeft,
                UiPalette.SlabInkMuted, 14f + OrderWidth, 10f,
                Mathf.Max(60f, pWidth - OrderWidth - 28f), 22f, UiFontRole.Body);
            UiKit.Hairline(row, 0f, h - 1f, pWidth, UiPalette.EdgeDark);
        }

        private void SubHintRow(float pWidth, string pText)
        {
            RectTransform row = NewRow(pWidth, 30f, "cn_generation_hint_row", UiPalette.SlabDeep);
            Text text = MakeText(row, pText, 12, TextAnchor.UpperLeft, UiPalette.SlabInkFaint,
                14f, 6f, Mathf.Max(60f, pWidth - 28f), 20f, UiFontRole.Body);
            float h = Mathf.Max(20f, ReaderParagraph.Place(text, 14f, 6f, Mathf.Max(60f, pWidth - 28f))) + 12f;
            SetRowHeight(row, h);
            UiKit.Hairline(row, 0f, h - 1f, pWidth, UiPalette.EdgeDark);
        }

        private void GlyphRow(float pWidth, string pPoem, int pIndex, char pGlyph, bool pCurrent)
        {
            Color band = pCurrent
                ? UiPalette.SlabRowSelected
                : (pIndex % 2 == 0 ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven);
            RectTransform row = NewRow(pWidth, MinGlyphRowHeight, "cn_generation_row_" + pIndex, band);

            float tileX = Mathf.Max(14f + OrderWidth + 60f, pWidth - 14f - TileSize);
            float sampleRight = tileX - 10f;
            if (pCurrent) sampleRight -= NowWidth + 8f;

            float sampleX = 14f + OrderWidth;
            float sampleW = Mathf.Max(60f, sampleRight - sampleX);

            string example = GenerationName.PreviewName(_clan, pPoem, pIndex + 2, out string name)
                ? string.Format(L("cn_generation_example", "姓名示例：{0}"), name)
                : L("cn_generation_example_missing", "姓名示例暂缺：未记录族姓或缺少可用名字词库。");

            Text sampleText = MakeText(row, example, 14, TextAnchor.UpperLeft,
                pCurrent ? UiPalette.SlabInk : UiPalette.SlabInkMuted,
                sampleX, 14f, sampleW, 22f, UiFontRole.Body);
            float sampleH = Mathf.Max(22f, ReaderParagraph.Place(sampleText, sampleX, 14f, sampleW));
            float rowH = Mathf.Max(MinGlyphRowHeight, sampleH + 26f);
            SetRowHeight(row, rowH);

            // 垂直居中重摆示例行
            float sampleY = (rowH - sampleH) * 0.5f;
            UiKit.TopLeft(sampleText.rectTransform, sampleX, sampleY, sampleW, sampleH);

            if (pCurrent)
            {
                GameObject accent = new GameObject("cn_gen_current_bar", typeof(RectTransform), typeof(Image));
                accent.transform.SetParent(row, false);
                UiKit.TopLeft(accent.transform as RectTransform, 0f, 0f, 3f, rowH - 1f);
                Image barImg = accent.GetComponent<Image>();
                barImg.color = UiPalette.BronzeHi;
                barImg.raycastTarget = false;
                UiKit.Hairline(row, 3f, 0f, Mathf.Max(0f, pWidth - 3f), UiPalette.BronzeDim);
            }

            MakeText(row, string.Format(L("cn_generation_world", "第 {0} 世"), pIndex + 2),
                14, TextAnchor.MiddleLeft, pCurrent ? UiPalette.SlabGold : UiPalette.SlabInkMuted,
                14f, (rowH - 22f) * 0.5f, OrderWidth, 22f, UiFontRole.Body);

            if (pCurrent)
            {
                float nowX = tileX - 8f - NowWidth;
                float nowY = (rowH - 22f) * 0.5f;
                GameObject tagGo = new GameObject("cn_gen_now_tag", typeof(RectTransform), typeof(Image));
                tagGo.transform.SetParent(row, false);
                RectTransform tagRect = tagGo.transform as RectTransform;
                UiKit.TopLeft(tagRect, nowX, nowY, NowWidth, 22f);
                Image tagBg = tagGo.GetComponent<Image>();
                tagBg.color = UiPalette.SlabButtonGold;
                tagBg.raycastTarget = false;
                UiKit.Hairline(tagRect, 0f, 0f, NowWidth, UiPalette.BronzeHi);
                UiKit.Hairline(tagRect, 0f, 21f, NowWidth, UiPalette.BronzeDim);

                MakeText(tagRect, L("cn_generation_current", "今"), 12, TextAnchor.MiddleCenter,
                    UiPalette.SlabGold, 0f, 1f, NowWidth, 20f, UiFontRole.Body);
            }

            // 右缘 36×36 L-2 深凹辈字方格（高 32 / 字号 20 = 1.6x，杜绝零顶点空白）
            float tileY = (rowH - TileSize) * 0.5f;
            RectTransform tile = MakeRecess(row, "cn_gen_glyph_tile", tileX, tileY, TileSize, TileSize, true);
            if (pCurrent)
            {
                UiKit.Hairline(tile, 1f, 0f, TileSize - 2f, UiPalette.BronzeHi);
                UiKit.Hairline(tile, 1f, TileSize - 1f, TileSize - 2f, UiPalette.Bronze);
            }
            MakeText(tile, pGlyph.ToString(), GlyphSize, TextAnchor.MiddleCenter,
                pCurrent ? UiPalette.SlabGold : UiPalette.SlabInk,
                0f, (TileSize - 32f) * 0.5f, TileSize, 32f, UiFontRole.Title);

            UiKit.Hairline(row, 0f, rowH - 1f, pWidth, UiPalette.EdgeDark);
        }

        private void EmptyPoemNiche(float pWidth)
        {
            float nicheW = Mathf.Max(120f, pWidth - 28f);
            float nicheH = _editing ? 92f : 132f;
            RectTransform row = NewRow(pWidth, nicheH + 24f, "cn_generation_empty_row", UiPalette.Transparent);
            RectTransform niche = MakeRecess(row, "cn_generation_empty_niche", 14f, 12f, nicheW, nicheH, true);

            MakeText(niche, L("cn_generation_empty", "本族尚未立字辈"), 16, TextAnchor.MiddleCenter,
                UiPalette.SlabInkMuted, 12f, 16f, nicheW - 24f, 24f, UiFontRole.Title);

            Text hint = MakeText(niche, L("cn_generation_empty_hint",
                "旧档氏族要等第一个新生儿降生才补定一首；新族在建族时就有。"),
                13, TextAnchor.UpperCenter, UiPalette.SlabInkFaint,
                16f, 46f, nicheW - 32f, 36f, UiFontRole.Body);
            float hh = Mathf.Max(22f, ReaderParagraph.Place(hint, 16f, 46f, nicheW - 32f));

            if (!_editing)
            {
                UiToolbar.StoneButton assignBtn = UiToolbar.CompactButton(niche, "cn_generation_assign",
                    L("cn_generation_assign", "为本族定一首字辈诗"), 0f, 0f, AssignPoem,
                    UiToolbar.ButtonTone.Gold, 0f, 30f, 13);
                assignBtn.SetPosition((nicheW - assignBtn.width) * 0.5f, 46f + hh + 10f);
                float totalH = 46f + hh + 10f + assignBtn.height + 16f;
                UiKit.TopLeft(niche, 14f, 12f, nicheW, totalH);
                SetRowHeight(row, totalH + 24f);
            }
            else
            {
                float totalH = Mathf.Max(nicheH, 46f + hh + 16f);
                UiKit.TopLeft(niche, 14f, 12f, nicheW, totalH);
                SetRowHeight(row, totalH + 24f);
            }
        }

        private void WrapNoteRow(float pWidth, string pText)
        {
            RectTransform row = NewRow(pWidth, 42f, "cn_generation_wrap_row", UiPalette.SlabDeep);
            Text text = MakeText(row, pText, 12, TextAnchor.UpperLeft, UiPalette.SlabInkMuted,
                14f, 8f, Mathf.Max(60f, pWidth - 28f), 20f, UiFontRole.Body);
            float h = Mathf.Max(22f, ReaderParagraph.Place(text, 14f, 8f, Mathf.Max(60f, pWidth - 28f))) + 16f;
            SetRowHeight(row, h);
        }

        // ------------------------------------------------------------ 编辑与保存交互

        private void AssignPoem()
        {
            if (_clan == null || _clan.data == null) return;
            GenerationName.AssignPoem(_clan);
            Render();
        }

        private void NextPreset()
        {
            if (_clan == null || _clan.data == null) return;
            string current = _editing ? _draft : GenerationName.GetPoem(_clan);
            if (!GenerationName.TryNextPreset(current, out string poem))
            {
                string message = L("cn_generation_preset_missing", "词库中没有其他可用的预设诗，可继续自定义。");
                if (_editing) SetFeedback(message, true);
                else { _notice = message; Render(); }
                return;
            }
            _draft = poem;
            _preview = poem;
            _editing = true;
            _previewing = true;
            _notice = string.Empty;
            Render();
        }

        private void BeginEdit()
        {
            _draft = GenerationName.GetPoem(_clan);
            _editing = true;
            _previewing = false;
            _notice = string.Empty;
            Render();
        }

        private void EditAgain()
        {
            _previewing = false;
            _preview = string.Empty;
            Render();
        }

        private void CancelEdit()
        {
            _editing = false;
            _previewing = false;
            _draft = string.Empty;
            _preview = string.Empty;
            Render();
        }

        private void DraftChanged(string pValue)
        {
            _draft = pValue ?? string.Empty;
            // 任何编辑都使已预览内容失效；回调不得 Render，避免销毁输入/组词中的 InputField。
            _previewing = false;
            _preview = string.Empty;
            string normalized;
            string errorKey;
            bool valid = GenerationCore.TryNormalizePoem(_draft, out normalized, out errorKey);
            if (valid)
            {
                SetFeedback(string.Format(L("cn_generation_valid_count", "已识别 {0} 字，可点「预览逐世用字」。"),
                    normalized.Length), false);
            }
            else
            {
                SetFeedback(ErrorText(errorKey), true);
            }
        }

        private void SetFeedback(string pText, bool pIsError)
        {
            if (_feedback == null) return;
            _feedback.text = pText ?? string.Empty;
            _feedback.color = pIsError ? UiPalette.MartialInk : UiPalette.SlabAlive;
        }

        private static string ErrorText(string pKey)
        {
            switch (pKey)
            {
                case "cn_generation_error_empty":
                    return L(pKey, "请输入至少一个汉字。");
                case "cn_generation_error_long":
                    return string.Format(L(pKey, "去掉分隔符后最多 {0} 个汉字。"), GenerationCore.MaxPoemLength);
                case "cn_generation_error_character":
                    return L(pKey, "只能使用汉字、空白与分句标点，请删除其他字符。");
                case "cn_generation_error_clan":
                    return L(pKey, "氏族已不可用，请重新打开字辈表。");
                default:
                    return L(pKey, "字辈诗未能保存，请检查输入。");
            }
        }

        private void PreviewPoem()
        {
            string normalized;
            string errorKey;
            if (!GenerationCore.TryNormalizePoem(_draft, out normalized, out errorKey))
            {
                SetFeedback(ErrorText(errorKey), true);
                return;
            }
            _preview = normalized;
            _previewing = true;
            Render();
        }

        private void SavePoem()
        {
            if (!_editing || !_previewing || _clan == null || _clan.data == null) return;
            if (SelectedMetas.selected_clan != _clan) { Close(); return; }
            string normalized;
            string errorKey;
            if (!GenerationCore.TryNormalizePoem(_draft, out normalized, out errorKey))
            {
                SetFeedback(ErrorText(errorKey), true);
                return;
            }

            if (!string.Equals(normalized, _preview, System.StringComparison.Ordinal))
            {
                EditAgain();
                return;
            }

            // 与 GlyphRow 的 Title 角色同源检查字体覆盖
            Font font = UiFont.Get(UiFontRole.Title);
            string missing = string.Empty;
            for (int i = 0; i < normalized.Length; i++)
            {
                char glyph = normalized[i];
                if ((font == null || !font.HasCharacter(glyph)) && missing.IndexOf(glyph) < 0)
                    missing += glyph;
            }
            if (missing.Length > 0)
            {
                SetFeedback(string.Format(L("cn_generation_error_font", "当前辈字字体缺少这些字：{0}。请修改后再保存。"), missing), true);
                return;
            }
            if (!GenerationName.TrySetCustomPoem(_clan, normalized, out errorKey))
            {
                SetFeedback(ErrorText(errorKey), true);
                return;
            }
            _notice = L("cn_generation_saved", "已应用本族，请保存游戏。");
            CancelEdit();
        }

        // ------------------------------------------------------------ 原语

        private static void SetRowHeight(RectTransform pRow, float pHeight)
        {
            pRow.sizeDelta = new Vector2(pRow.sizeDelta.x, pHeight);
            LayoutElement layout = pRow.GetComponent<LayoutElement>();
            layout.preferredHeight = pHeight;
            layout.minHeight = pHeight;
        }

        private RectTransform NewRow(float pWidth, float pHeight, string pName, Color pColor)
        {
            GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(_column, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, 0f, 0f, pWidth, pHeight);

            Image background = go.GetComponent<Image>();
            background.color = pColor;
            background.raycastTarget = false;

            LayoutElement layout = go.GetComponent<LayoutElement>();
            layout.preferredWidth = pWidth;
            layout.preferredHeight = pHeight;
            layout.minHeight = pHeight;
            return rect;
        }

        private static RectTransform MakeRecess(Transform pParent, string pName, float pX, float pY,
                                                float pWidth, float pHeight, bool pDeep)
        {
            GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, pHeight);
            Image img = go.GetComponent<Image>();
            img.sprite = UiChrome.RecessWell(pDeep);
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            img.raycastTarget = false;
            return rect;
        }

        private static Text MakeText(Transform pParent, string pText, int pSize, TextAnchor pAnchor,
                                     Color pColor, float pX, float pY, float pWidth, float pHeight,
                                     UiFontRole pRole)
        {
            float safeH = Mathf.Max(pHeight, Mathf.Ceil(pSize * 1.42f));
            Text text = UiKit.TextAt(pParent, pText, pSize, pAnchor, pColor, pX, pY, pWidth, safeH, pRole);
            text.supportRichText = false;
            text.raycastTarget = false;
            return text;
        }

        private void Update()
        {
            if (_window == null || _clan == null) { Close(); return; }
            if (SelectedMetas.selected_clan != _clan) Close();
        }

        private static string L(string pKey, string pFallback)
        {
            return UiKit.Localize(pKey, pFallback);
        }
    }
}
