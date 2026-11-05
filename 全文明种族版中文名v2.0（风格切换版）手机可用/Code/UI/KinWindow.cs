using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 人物家谱：在原版人物面板的家谱页上开一扇定尺小窗，画出「上三代—本世—子女」那一小棵树。
    ///
    /// 为什么不是清单：家谱本来就是树，上一代居中、下一代分叉；排成表就丢掉了「谁从谁那儿分出来」。
    /// 为什么定尺不铺满：这是看一个人，不是看一族；框仍走 UiWindow，遮罩/标题/关闭与其它浮层一致。
    /// 点任何一张卡都可以直接跳到整屏世系图，并把他放在中心——家谱只是入口，世系图才是全局。
    ///
    /// 版式（D48）：左侧一条「世次」窄栏（曾祖/祖/父/本世/子女），右侧是树；卡片三行
    /// （名 / 生卒 / 身份·第几世），夫妻之间一道横线，父子之间走「竖—横—竖」的折线。
    /// 所有文字用 UiKit.TextAt（y 向下）—— AnchoredText 的正 y 是朝上，会把字丢出卡片。
    /// </summary>
    internal sealed class KinWindow : MonoBehaviour
    {
        private const float CardWidth = 80f;
        private const float CardHeight = 36f;
        private const float CardGap = 8f;
        private const float CoupleGap = 14f;
        private const float RowStride = 54f;
        private const float RailWidth = 34f;
        private const float HeaderHeight = 56f;
        private const float FooterHeight = 54f;
        private const float WindowWidth = 430f;
        private const int MaxChildren = 3;
        private const int MaxSiblings = 2;

        private static readonly Color MaleBand = new Color(0.55f, 0.73f, 0.86f, 0.95f);
        private static readonly Color FemaleBand = new Color(0.87f, 0.62f, 0.70f, 0.95f);
        private static readonly Color LinkColor = new Color(0.86f, 0.70f, 0.42f, 0.42f);
        private static readonly Color FocusPlate = new Color(0.26f, 0.22f, 0.15f, 0.98f);

        private static KinWindow _instance;

        private UiWindow _window;
        private Actor _actor;
        private ScrollWindow _owner;
        private RectTransform _root;
        private float _width;
        private float _height;
        private Text _note;
        private KinTree _tree;

        internal static bool IsOpen { get { return _instance != null; } }

        internal static void Open(Actor pActor, Transform pAnchor)
        {
            if (pActor == null || pActor.data == null || pAnchor == null) return;
            if (_instance != null)
            {
                _instance.Rebind(pActor);
                return;
            }

            KinTree tree = BuildTree(pActor);
            UiWindow window = UiWindow.OpenCard(pAnchor, Title(pActor), WindowWidth, Measure(tree),
                delegate { _instance = null; });
            if (window == null) return;

            KinWindow shell = window.gameObject.AddComponent<KinWindow>();
            shell._window = window;
            shell._actor = pActor;
            shell._owner = pAnchor.GetComponentInParent<ScrollWindow>();
            shell._root = window.Content;
            shell._width = window.ContentWidth;
            shell._height = window.ContentHeight;
            shell._tree = tree;
            _instance = shell;
            shell.Render();
        }

        internal static void Close()
        {
            KinWindow shell = _instance;
            _instance = null;
            if (shell == null) return;
            if (shell._window != null) shell._window.Close();
            else Destroy(shell.gameObject);
        }

        /// <summary>
        /// 在原版家谱页上挂一枚「展开家谱」键。
        /// 挂在窗口右下角、而不是页签条上：那一排是原版 TabbedWindow 的页签，再插一块同色方牌
        /// 会看成一个重复的「家谱」页签（上一版就是这样）。
        /// </summary>
        internal static void AttachButton(Transform pPage)
        {
            if (pPage == null) return;

            ScrollWindow owner = pPage.GetComponentInParent<ScrollWindow>();
            Transform host = owner != null ? owner.transform : pPage;

            Transform existing = host.Find("cn_kin_open");
            if (existing != null)
            {
                existing.gameObject.SetActive(true);
                return;
            }

            Button button = UiKit.Plate(host, "cn_kin_open", L("cn_kin_open_wide", "展开家谱"), 0f, 0f,
                84f, 20f, delegate { Open(SelectedUnit.unit, pPage); }, UiPalette.Text, UiPalette.DetailSize);
            if (button == null) return;

            LayoutElement layout = button.gameObject.AddComponent<LayoutElement>();
            layout.ignoreLayout = true;

            RectTransform rect = button.transform as RectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = new Vector2(-26f, 8f);
            rect.SetAsLastSibling();
        }

        private static KinTree BuildTree(Actor pActor)
        {
            try { LineageLedger.CaptureLivingActors(); }
            catch (Exception e) { Debug.LogWarning("[CN_Lineage] 家谱取谱系失败：" + e); }

            long id = pActor == null || pActor.data == null ? -1L : pActor.data.id;
            long lover = pActor != null && pActor.lover != null && pActor.lover.data != null
                ? pActor.lover.data.id : -1L;
            return KinRelations.Of(LineageLedger.Graph, id, lover);
        }

        /// <summary>整窗高度 = 标题条 + 卷首 + 各行 + 页脚；行数固定，不靠布局组推。</summary>
        private static float Measure(KinTree pTree)
        {
            int rows = 1;
            if (pTree != null && pTree.self.known)
            {
                rows = Mathf.Max(1, pTree.line == null ? 0 : pTree.line.Length) + 1;
                if (pTree.children != null && pTree.children.Count > 0) rows += 1;
            }

            float height = UiWindow.TitleHeight + HeaderHeight + rows * RowStride + FooterHeight + 8f;
            return Mathf.Clamp(height, 320f, 560f);
        }

        private static string Title(Actor pActor)
        {
            string name = pActor == null || pActor.data == null ? string.Empty : pActor.data.name;
            if (string.IsNullOrEmpty(name)) name = "?";
            return name + " · " + L("cn_kin_title", "家谱");
        }

        private void Rebind(Actor pActor)
        {
            _actor = pActor;
            if (_window != null) _window.SetTitle(Title(pActor));
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            _tree = BuildTree(pActor);
            Render();
        }

        private void Render()
        {
            if (_root == null) return;
            UiKit.Clear(_root);
            _note = null;

            KinTree tree = _tree;
            if (tree == null || !tree.self.known)
            {
                BuildHeader(tree);
                BuildEmpty();
                BuildFooter(-1L, string.Empty);
                return;
            }

            BuildHeader(tree);

            float W = _width;
            float areaLeft = RailWidth + 2f;
            float areaRight = W - 6f;
            float cx = (areaLeft + areaRight) * 0.5f;

            KinCouple[] line = tree.line == null ? new KinCouple[0] : tree.line;
            int n = line.Length;
            int sibCount = tree.siblings == null ? 0 : Mathf.Min(MaxSiblings, tree.siblings.Count);
            int kidCount = tree.children == null ? 0 : Mathf.Min(MaxChildren, tree.children.Count);

            float cur = HeaderHeight;
            float[] ancY = new float[Mathf.Max(1, n)];
            if (n == 0)
            {
                RowLabel(L("cn_kin_ancestors", "上三代"), cur);
                UiKit.TextAt(_root, L("cn_kin_no_ancestors", "上三代失载：谱系自本世起"), UiPalette.NoteSize,
                    TextAnchor.MiddleCenter, UiPalette.Muted, RailWidth, cur + 12f, W - RailWidth - 8f, 14f);
                cur += RowStride;
            }
            else
            {
                for (int i = 0; i < n; i++)
                {
                    ancY[i] = cur + i * RowStride;
                    RowLabel(LineageTerms.Relative(-(n - i)), ancY[i]);
                }
                cur += n * RowStride;
            }

            float selfY = cur;
            RowLabel(LineageTerms.Self, selfY);
            cur += RowStride;

            float kidsY = cur;
            if (kidCount > 0) RowLabel(L("cn_kin_children", "子女"), kidsY);

            bool spouse = tree.spouse.known;
            float blockWidth = spouse ? CardWidth * 2f + CoupleGap : CardWidth;
            float selfX = cx - blockWidth * 0.5f;
            float spouseX = selfX + CardWidth + CoupleGap;

            // ---- 同胞位：先占本人两侧的空位，占不下就只画得下的（其余在脚注里说）。
            List<float> sibX = new List<float>();
            if (sibCount > 0)
            {
                float left = selfX - CardGap - CardWidth;
                while (sibX.Count < sibCount && left >= areaLeft)
                {
                    sibX.Add(left);
                    left -= CardWidth + CardGap;
                }

                float right = selfX + blockWidth + CardGap;
                while (sibX.Count < sibCount && right + CardWidth <= areaRight)
                {
                    sibX.Add(right);
                    right += CardWidth + CardGap;
                }
            }

            // ---- 连线：夫妻一道横线，父子走「竖—横—竖」，全部压在卡片下面。
            for (int i = 0; i < n; i++)
            {
                float mainX = line[i].spouse.known ? cx - CoupleGap * 0.5f - CardWidth : cx - CardWidth * 0.5f;
                if (line[i].spouse.known)
                    Link(mainX + CardWidth, ancY[i] + CardHeight * 0.5f, CoupleGap, 1f);
                if (i + 1 < n) Link(cx - 0.5f, ancY[i] + CardHeight, 1f, RowStride - CardHeight);
            }

            float busY = selfY - 9f;
            if (n > 0)
            {
                float fatherBottom = ancY[n - 1] + CardHeight;
                Link(cx - 0.5f, fatherBottom, 1f, busY - fatherBottom);
                if (sibX.Count > 0)
                {
                    float min = cx;
                    float max = cx;
                    for (int i = 0; i < sibX.Count; i++)
                    {
                        float centre = sibX[i] + CardWidth * 0.5f;
                        min = Mathf.Min(min, centre);
                        max = Mathf.Max(max, centre);
                    }

                    Link(min, busY, max - min + 1f, 1f);
                    for (int i = 0; i < sibX.Count; i++)
                        Link(sibX[i] + CardWidth * 0.5f, busY, 1f, selfY - busY);
                }

                Link(cx - 0.5f, busY, 1f, selfY - busY);
            }

            if (spouse) Link(selfX + CardWidth, selfY + CardHeight * 0.5f, CoupleGap, 1f);

            if (kidCount > 0)
            {
                float kidBus = kidsY - 9f;
                Link(cx - 0.5f, selfY + CardHeight, 1f, kidBus - (selfY + CardHeight));
                float total = kidCount * CardWidth + (kidCount - 1) * CardGap;
                float start = cx - total * 0.5f;
                float min = cx;
                float max = cx;
                for (int i = 0; i < kidCount; i++)
                {
                    float centre = start + i * (CardWidth + CardGap) + CardWidth * 0.5f;
                    min = Mathf.Min(min, centre);
                    max = Mathf.Max(max, centre);
                }

                Link(min, kidBus, max - min + 1f, 1f);
                for (int i = 0; i < kidCount; i++)
                {
                    Link(start + i * (CardWidth + CardGap) + CardWidth * 0.5f, kidBus, 1f, kidsY - kidBus);
                }
            }

            // ---- 卡片
            for (int i = 0; i < n; i++)
            {
                float mainX = line[i].spouse.known ? cx - CoupleGap * 0.5f - CardWidth : cx - CardWidth * 0.5f;
                Card(line[i].main, mainX, ancY[i], false, LineageTerms.Relative(-(n - i)));
                if (line[i].spouse.known)
                    Card(line[i].spouse, mainX + CardWidth + CoupleGap, ancY[i], false, string.Empty);
            }

            for (int i = 0; i < sibX.Count; i++)
            {
                Card(tree.siblings[i], sibX[i], selfY, false,
                    string.IsNullOrEmpty(tree.siblings[i].rank) ? L("cn_kin_siblings", "同胞") : tree.siblings[i].rank);
            }

            Card(tree.self, selfX, selfY, true, LineageTerms.Self);
            if (spouse) Card(tree.spouse, spouseX, selfY, false, string.Empty);

            if (kidCount > 0)
            {
                float total = kidCount * CardWidth + (kidCount - 1) * CardGap;
                float start = cx - total * 0.5f;
                for (int i = 0; i < kidCount; i++)
                {
                    Card(tree.children[i], start + i * (CardWidth + CardGap), kidsY, false,
                        string.IsNullOrEmpty(tree.children[i].rank) ? L("cn_kin_children", "子女") : tree.children[i].rank);
                }
            }

            int hiddenSibs = tree.siblings == null ? 0 : tree.siblings.Count - sibX.Count;
            int hiddenKids = tree.children == null ? 0 : tree.children.Count - kidCount;
            string hidden = string.Empty;
            if (hiddenKids > 0)
                hidden = string.Format(L("cn_kin_more_children", "另有 {0} 人，见整屏世系图"), hiddenKids);
            if (hiddenSibs > 0)
                hidden = (hidden.Length == 0 ? string.Empty : hidden + "；") + string.Format(L("cn_kin_more_siblings", "另有 {0} 位同胞"), hiddenSibs);

            BuildFooter(tree.self.id, hidden);
        }

        private void BuildHeader(KinTree pTree)
        {
            bool known = pTree != null && pTree.self.known;
            string name = known ? pTree.self.name : (_actor == null || _actor.data == null ? "?" : _actor.data.name);

            string clan = _actor != null && _actor.hasClan() && _actor.clan != null ? _actor.clan.name : string.Empty;
            string years = known ? KinRelations.Years(pTree.self) : string.Empty;
            string sub = string.IsNullOrEmpty(clan) ? years : (string.IsNullOrEmpty(years) ? clan : clan + " · " + years);
            UiKit.TextAt(_root, sub, UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.Muted,
                2f, 0f, _width - 96f, 12f);

            UiKit.TextAt(_root, name, UiPalette.TitleSize + 2, TextAnchor.MiddleLeft, UiPalette.Gold,
                2f, 12f, _width - 96f, 18f);

            string generation = known && pTree.self.generation > 0
                ? string.Format(L("cn_kin_generation", "第 {0} 世"), pTree.self.generation)
                : string.Empty;
            if (generation.Length > 0)
            {
                UiKit.TextAt(_root, generation, UiPalette.DetailSize, TextAnchor.MiddleRight, UiPalette.Muted,
                    _width - 94f, 14f, 92f, 14f);
            }

            UiKit.Hairline(_root, 2f, 32f, _width - 4f, UiPalette.RuleDim);

            string parents = ParentsLine(pTree);
            if (parents.Length > 0)
            {
                UiKit.TextAt(_root, parents, UiPalette.NoteSize, TextAnchor.MiddleLeft,
                    UiPalette.Muted, 2f, 36f, _width - 4f, 12f);
            }
        }

        /// <summary>卷首第二行：父 X · 母 Y · 配偶 Z。取不到就少写一段，不留空标签。</summary>
        private string ParentsLine(KinTree pTree)
        {
            if (pTree == null || pTree.line == null || pTree.line.Length == 0) return string.Empty;

            KinCouple father = pTree.line[pTree.line.Length - 1];
            List<string> parts = new List<string>();
            if (father.main.known) parts.Add(L("cn_kin_father", "父") + " " + father.main.name);
            if (father.spouse.known) parts.Add(L("cn_kin_mother", "母") + " " + father.spouse.name);
            if (pTree.spouse.known) parts.Add(L("cn_kin_spouse", "配偶") + " " + pTree.spouse.name);
            return string.Join(" · ", parts.ToArray());
        }

        private void RowLabel(string pText, float pY)
        {
            if (string.IsNullOrEmpty(pText)) return;

            UiKit.TextAt(_root, pText, UiPalette.NoteSize, TextAnchor.MiddleCenter, UiPalette.Muted,
                0f, pY + 11f, RailWidth - 4f, 13f);
            UiKit.VLine(_root, RailWidth - 1f, pY + 4f, CardHeight - 8f, UiPalette.RuleDim);
        }

        private void BuildEmpty()
        {
            UiKit.TextAt(_root, L("cn_kin_empty", "谱系里还没有这个人：他出生时账本未开，或来自旧存档"),
                UiPalette.BodySize, TextAnchor.MiddleCenter, UiPalette.Muted, 2f, 120f, _width - 4f, 40f);
        }

        private void BuildFooter(long pId, string pHidden)
        {
            float y = _height - 26f;

            if (!string.IsNullOrEmpty(pHidden))
            {
                UiKit.TextAt(_root, pHidden, UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.Hint,
                    2f, y - 16f, _width - 4f, 12f);
            }

            UiKit.Plate(_root, "cn_kin_lineage", L("cn_kin_open_lineage", "打开整屏世系图"), 2f, y, 122f, 22f,
                delegate { OpenLineage(pId); }, UiPalette.Text, UiPalette.DetailSize);
            UiKit.Plate(_root, "cn_kin_locate", L("cn_kin_locate", "定位此人"), _width - 100f, y, 96f, 22f,
                delegate { Locate(pId); }, UiPalette.Text, UiPalette.DetailSize);

            _note = UiKit.TextAt(_root, string.Empty, UiPalette.NoteSize, TextAnchor.MiddleLeft,
                UiPalette.Hint, 2f, y - 28f, _width - 4f, 12f);
        }

        private void Card(KinPerson pPerson, float pX, float pY, bool pFocus, string pTerm)
        {
            if (!pPerson.known) return;

            GameObject go = new GameObject("cn_kin_card", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(_root, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, CardWidth, CardHeight);

            Image plate = go.GetComponent<Image>();
            plate.color = pFocus ? FocusPlate : UiPalette.Lacquer;

            Image band = new GameObject("cn_kin_band", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            band.transform.SetParent(go.transform, false);
            band.color = pPerson.female ? FemaleBand : MaleBand;
            band.raycastTarget = false;
            UiKit.TopLeft(band.transform as RectTransform, 0f, 0f, 3f, CardHeight);

            if (pFocus)
            {
                UiKit.Hairline(go.transform, 0f, 0f, CardWidth, UiPalette.Rule);
                UiKit.Hairline(go.transform, 0f, CardHeight - 1f, CardWidth, UiPalette.Rule);
                UiKit.VLine(go.transform, 0f, 0f, CardHeight, UiPalette.Rule);
                UiKit.VLine(go.transform, CardWidth - 1f, 0f, CardHeight, UiPalette.Rule);
            }

            Text name = UiKit.TextAt(go.transform, pPerson.name, UiPalette.BodySize, TextAnchor.MiddleCenter,
                pFocus ? UiPalette.Gold : UiPalette.Text, 4f, 2f, CardWidth - 8f, 13f);
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            name.verticalOverflow = VerticalWrapMode.Truncate;
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 5;
            name.resizeTextMaxSize = UiPalette.BodySize;
            name.raycastTarget = false;

            Text years = UiKit.TextAt(go.transform, KinRelations.Years(pPerson), UiPalette.NoteSize,
                TextAnchor.MiddleCenter, UiPalette.Muted, 4f, 15f, CardWidth - 8f, 10f);
            years.horizontalOverflow = HorizontalWrapMode.Overflow;
            years.raycastTarget = false;

            string identity = pTerm;
            if (pPerson.generation > 0)
            {
                string generation = string.Format(L("cn_kin_generation", "第 {0} 世"), pPerson.generation);
                identity = string.IsNullOrEmpty(identity) ? generation : identity + " · " + generation;
            }

            Text note = UiKit.TextAt(go.transform, identity, UiPalette.NoteSize, TextAnchor.MiddleCenter,
                UiPalette.Muted, 4f, 25f, CardWidth - 8f, 10f);
            note.horizontalOverflow = HorizontalWrapMode.Overflow;
            note.raycastTarget = false;

            Button button = go.GetComponent<Button>();
            button.targetGraphic = plate;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = UiPalette.PlateTint();
            long id = pPerson.id;
            button.onClick.AddListener(delegate { OpenLineage(id); });
        }

        /// <summary>折线的一段。pHeight &gt; 1 就是竖线，pWidth &gt; 1 就是横线。</summary>
        private void Link(float pX, float pY, float pWidth, float pHeight)
        {
            GameObject go = new GameObject("cn_kin_link", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_root, false);
            Image image = go.GetComponent<Image>();
            image.color = LinkColor;
            image.raycastTarget = false;
            UiKit.TopLeft(go.transform as RectTransform, pX, pY, Mathf.Max(1f, pWidth), Mathf.Max(1f, pHeight));
        }

        private void OpenLineage(long pId)
        {
            Actor actor = ClanLineageCanvas.Live(pId);
            Clan clan = actor != null && actor.hasClan() ? actor.clan : null;
            if (clan == null || clan.data == null)
            {
                Say(L("cn_kin_no_clan", "此人不在任何氏族，世系图无从展开"));
                return;
            }

            Transform anchor = _owner != null ? _owner.transform : transform;
            Close();
            ClanLineageWindow.Open(clan, anchor, OpenActor, pId);
        }

        private void Locate(long pId)
        {
            if (ClanLineageCanvas.Live(pId) == null)
            {
                Say(L("cn_kin_gone", "此人已不在世，无法在地图上定位"));
                return;
            }

            Close();
            OpenActor(pId);
        }

        private static void OpenActor(long pId)
        {
            Actor actor = ClanLineageCanvas.Live(pId);
            if (actor == null) return;

            SelectedUnit.clear();
            SelectedUnit.select(actor, true);
            ScrollWindow.showWindow("unit");
        }

        private void Say(string pText)
        {
            if (_note == null) return;
            _note.text = pText ?? string.Empty;
        }

        private void Update()
        {
            if (_actor == null || _actor.data == null || SelectedUnit.unit != _actor) Close();
        }

        private static string L(string pKey, string pFallback)
        {
            string text = LocalizedTextManager.getText(pKey);
            return string.IsNullOrEmpty(text) || text == pKey ? pFallback : text;
        }
    }
}
