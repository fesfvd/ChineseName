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
    /// 人物家谱：原版人物面板「家谱」页打开的这扇窗，画的是「上三代—本世—子女」那一小棵树。
    ///
    /// 版式（U51 / D57）：与族谱（世系图）同一套卡片——80×104、顶部三条色带、方头像框、
    /// 右上性别徽记、姓名/生卒/身份三行；左侧一列竖排世次（曾祖/祖父/父/本世/子女）。
    /// 上一版是 430 宽的定尺小窗 + 36 高的扁卡片，与族谱完全两个面孔，用户要求「改族谱同款」。
    ///
    /// 尺寸按 1180×880 的设计单位给（UiWindow.OpenCardDesign），屏小整体等比缩，不裁行不压字。
    /// 七成以上代码不在本文件：卡片本身复用了 ClanLineageNode，配色与连线沿用 ClanPanelUi。
    /// </summary>
    internal sealed class KinWindow : MonoBehaviour
    {
        /// <summary>设计宽：720 是样稿里这扇窗的宽度，留出 5 张卡片并排（本世 + 配偶 + 两侧同胞）。</summary>
        private const float DesignWidth = 720f;

        /// <summary>
        /// 卡片整体缩到 0.85（Q16/Q22）：范围是「上下两代」不能砍，能动的只有尺寸。
        /// ClanLineageNode 原生 80×104，按 0.85 缩放后 68×88.4，五排也塞得进 880 高。
        /// </summary>
        private const float NodeScale = 0.85f;

        private const float CardWidth = 80f * NodeScale;
        private const float CardHeight = 104f * NodeScale;
        private const float CardGap = 12f;
        private const float CoupleGap = 14f;
        private const float RowStride = 118f;
        private const float RailWidth = 40f;
        private const float HeaderHeight = 76f;
        private const float FooterHeight = 60f;
        private const int MaxChildren = 4;
        private const int MaxSiblings = 4;

        private static readonly Color LinkColor = new Color(0.86f, 0.70f, 0.42f, 0.42f);

        private static KinWindow _instance;
        private static UiUnitAvatarElement _prefab;
        private static bool _prefabLoaded;

        private UiWindow _window;
        private Actor _actor;
        private ScrollWindow _owner;
        private RectTransform _root;
        private float _width;
        private float _height;
        private Text _note;
        private KinTree _tree;

        internal static bool IsOpen { get { return _instance != null; } }

        /// <summary>同一人物重复触发（页签重绘）时只刷新，不再叠一扇窗。</summary>
        private static long _dismissedId = -1L;

        /// <summary>上一帧的人物面板选中的是谁；换了人就清掉「不再自动弹」的标记。</summary>
        private static long _last_selected = -1L;

        internal static void Open(Actor pActor, Transform pAnchor)
        {
            if (pActor == null || pActor.data == null || pAnchor == null) return;
            if (_instance != null)
            {
                // 同一个人重开（页签切回来）只刷新；换人则连锚点一起换，
                // 否则窗还挂在上一张人物面板上，关掉时把旧面板一起带走。
                _instance._owner = pAnchor.GetComponentInParent<ScrollWindow>();
                _instance.Rebind(pActor);
                return;
            }

            KinTree tree = BuildTree(pActor);
            UiWindow window = UiWindow.OpenCardDesign(pAnchor, Title(pActor), DesignWidth, Measure(tree),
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
            _dismissedId = -1L;
            shell.Render();
        }

        /// <summary>
        /// 关窗。pRemember 决定要不要记「这个人别再自动弹」：
        /// 只有用户自己关（X／Esc／面板被关掉）才该记；我们为了进世系图、定位而主动关的
        /// 不能记，否则同一个人再点族谱就被这个标记挡住了（Q12）。
        /// </summary>
        internal static void Close(bool pRemember)
        {
            KinWindow shell = _instance;
            _instance = null;
            if (shell == null) return;
            if (pRemember && shell._actor != null && shell._actor.data != null)
                _dismissedId = shell._actor.data.id;
            if (shell._window != null) shell._window.Close();
            else Destroy(shell.gameObject);
        }

        /// <summary>
        /// 接管原版「家谱」页：那一页一显示就直接开这扇窗，不再另挂按钮。
        /// 关掉之后不再弹（_dismissedId 记着这个人），换人再看才重开。
        /// </summary>
        internal static void TakeOver(Transform pPage)
        {
            if (pPage == null) return;
            Actor actor = SelectedUnit.unit;
            if (actor == null || actor.data == null) return;
            if (actor.data.id == _dismissedId) return;
            Open(actor, pPage);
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

        /// <summary>整窗高度 = 卷首 + 各行 + 页脚；行数固定，不靠布局组推。</summary>
        private static float Measure(KinTree pTree)
        {
            int rows = 1;
            if (pTree != null && pTree.self.known)
            {
                rows = Mathf.Max(1, pTree.line == null ? 0 : pTree.line.Length) + 1;
                if (pTree.children != null && pTree.children.Count > 0) rows += 1;
            }

            // 上限必须 ≤ 880 的设计基准：量出来比基准还高，OpenCardDesign 的缩放就会溢出屏幕（Q10）。
            float height = HeaderHeight + rows * RowStride + FooterHeight + 8f;
            return Mathf.Clamp(height, 460f, 860f);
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

            // 行距不是常量：窗高由内容定、可用的设计高度又随缩放变（标题条是屏幕像素），
            // 所以把行距摊满剩余高度，卡片 104 高、行距夹在 130..170 之间。
            int rows = Mathf.Max(1, n) + 1 + (kidCount > 0 ? 1 : 0);
            float stride = Mathf.Clamp((_height - HeaderHeight - FooterHeight) / rows, 104f, 150f);

            float cur = HeaderHeight;
            float[] ancY = new float[Mathf.Max(1, n)];
            if (n == 0)
            {
                RowLabel(L("cn_kin_ancestors", "上三代"), cur);
                UiKit.TextAt(_root, L("cn_kin_no_ancestors", "上三代失载：谱系自本世起"), UiPalette.NoteSize,
                    TextAnchor.MiddleLeft, UiPalette.Muted, areaLeft + 6f, cur + 44f, W - areaLeft - 12f, 16f);
                cur += stride;
            }
            else
            {
                for (int i = 0; i < n; i++)
                {
                    ancY[i] = cur + i * stride;
                    RowLabel(LineageTerms.Relative(-(n - i)), ancY[i]);
                }
                cur += n * stride;
            }

            float selfY = cur;
            RowLabel(LineageTerms.Self, selfY);
            cur += stride;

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
                if (i + 1 < n) Link(cx - 0.5f, ancY[i] + CardHeight, 1f, stride - CardHeight);
            }

            float busY = selfY - 16f;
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
                float kidBus = kidsY - 16f;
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
                    Link(start + i * (CardWidth + CardGap) + CardWidth * 0.5f, kidBus, 1f, kidsY - kidBus);
            }

            // ---- 卡片（族谱同款 ClanLineageNode）
            for (int i = 0; i < n; i++)
            {
                float mainX = line[i].spouse.known ? cx - CoupleGap * 0.5f - CardWidth : cx - CardWidth * 0.5f;
                Card(line[i].main, mainX, ancY[i], false, LineageTerms.Relative(-(n - i)), false);
                if (line[i].spouse.known)
                    Card(line[i].spouse, mainX + CardWidth + CoupleGap, ancY[i], false,
                        AncestorSpouse(-(n - i)), false);
            }

            for (int i = 0; i < sibX.Count; i++)
            {
                Card(tree.siblings[i], sibX[i], selfY, false,
                    string.IsNullOrEmpty(tree.siblings[i].rank) ? L("cn_kin_siblings", "同胞") : tree.siblings[i].rank,
                    true);
            }

            Card(tree.self, selfX, selfY, true, LineageTerms.Self, false);
            if (spouse) Card(tree.spouse, spouseX, selfY, false, L("cn_kin_spouse", "配偶"), false);

            if (kidCount > 0)
            {
                float total = kidCount * CardWidth + (kidCount - 1) * CardGap;
                float start = cx - total * 0.5f;
                for (int i = 0; i < kidCount; i++)
                {
                    Card(tree.children[i], start + i * (CardWidth + CardGap), kidsY, false,
                        string.IsNullOrEmpty(tree.children[i].rank) ? L("cn_kin_children", "子女") : tree.children[i].rank,
                        false);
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

            UiKit.TextAt(_root, name, UiPalette.TitleSize + 6, TextAnchor.MiddleLeft, UiPalette.Gold,
                RailWidth + 2f, 0f, _width - RailWidth - 120f, 26f);

            if (sub.Length > 0)
            {
                UiKit.TextAt(_root, sub, UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.Muted,
                    RailWidth + 2f, 27f, _width - RailWidth - 120f, 16f);
            }

            string generation = known && pTree.self.generation > 0
                ? string.Format(L("cn_kin_generation", "第 {0} 世"), pTree.self.generation)
                : string.Empty;
            if (generation.Length > 0)
            {
                UiKit.TextAt(_root, generation, UiPalette.DetailSize, TextAnchor.MiddleRight, UiPalette.Muted,
                    _width - 124f, 6f, 118f, 18f);
            }

            UiKit.Hairline(_root, 2f, 48f, _width - 4f, UiPalette.Rule);

            string parents = ParentsLine(pTree);
            if (parents.Length > 0)
            {
                UiKit.TextAt(_root, parents, UiPalette.NoteSize, TextAnchor.MiddleLeft,
                    UiPalette.Muted, RailWidth + 2f, 52f, _width - RailWidth - 8f, 18f);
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

        /// <summary>
        /// 祖先配偶的称谓：父的配偶是「母」，祖父的是「祖母」，再往上「曾祖母」……
        /// 以前这一格是空的，卡片只有姓名生卒，看不出是谁（Q18）。
        /// </summary>
        private static string AncestorSpouse(int pDelta)
        {
            if (pDelta == -1) return L("cn_kin_mother", "母");
            string term = LineageTerms.Relative(pDelta);
            return term.Length == 0 ? L("cn_kin_spouse", "配偶") : term + "母";
        }

        /// <summary>左栏竖排世次：中文竖排不能靠旋转，逐字插换行。</summary>
        private void RowLabel(string pText, float pY)
        {
            if (string.IsNullOrEmpty(pText)) return;

            Text label = UiKit.TextAt(_root, Stack(pText), 10, TextAnchor.MiddleCenter, UiPalette.Muted,
                0f, pY + 8f, RailWidth - 6f, CardHeight - 16f);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.lineSpacing = 1.0f;
            UiKit.VLine(_root, RailWidth - 2f, pY + 6f, CardHeight - 12f, UiPalette.RuleDim);
        }

        private static string Stack(string pText)
        {
            if (string.IsNullOrEmpty(pText)) return pText;
            System.Text.StringBuilder builder = new System.Text.StringBuilder(pText.Length * 2);
            for (int i = 0; i < pText.Length; i++)
            {
                char c = pText[i];
                if (c == ' ') continue;
                if (builder.Length > 0) builder.Append('\n');
                builder.Append(c);
            }
            return builder.ToString();
        }

        private void BuildEmpty()
        {
            UiKit.TextAt(_root, L("cn_kin_empty", "谱系里还没有这个人：他出生时账本未开，或来自旧存档"),
                UiPalette.BodySize, TextAnchor.MiddleCenter, UiPalette.Muted, 2f, 150f, _width - 4f, 40f);
        }

        private void BuildFooter(long pId, string pHidden)
        {
            float y = _height - 30f;

            if (!string.IsNullOrEmpty(pHidden))
            {
                UiKit.TextAt(_root, pHidden, UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.Hint,
                    2f, y - 18f, _width - 4f, 14f);
            }

            UiKit.Plate(_root, "cn_kin_lineage", L("cn_kin_open_lineage", "打开整屏世系图"), 2f, y, 150f, 26f,
                delegate { OpenLineage(pId); }, UiPalette.Text, UiPalette.BodySize);
            UiKit.Plate(_root, "cn_kin_locate", L("cn_kin_locate", "定位此人"), _width - 116f, y, 112f, 26f,
                delegate { Locate(pId); }, UiPalette.Text, UiPalette.BodySize);

            _note = UiKit.TextAt(_root, string.Empty, UiPalette.NoteSize, TextAnchor.MiddleLeft,
                UiPalette.Hint, 2f, y - 34f, _width - 4f, 14f);
        }

        /// <summary>
        /// 一张卡：直接复用族谱的 ClanLineageNode（80×104、顶色条、方头像框、性别徽记）。
        /// 生者给头像 prefab，亡者只留原版灰图标——Node.Bind 会自己分辨，绝不对死 Actor 调 show。
        /// </summary>
        private void Card(KinPerson pPerson, float pX, float pY, bool pFocus, string pTerm, bool pSibling)
        {
            if (!pPerson.known) return;

            ClanLineageNode node = ClanLineageNode.Create(_root, AvatarPrefab());
            string identity = pTerm;
            if (pPerson.generation > 0)
            {
                string generation = string.Format(L("cn_kin_generation", "第 {0} 世"), pPerson.generation);
                identity = string.IsNullOrEmpty(identity) ? generation : identity + " · " + generation;
            }

            // 点卡片＝把焦點换成这个人（重画家谱），不再直接跳整屏世系图（Q14：
            // 想看兄弟的父母子女，一点就被甩进大谱里，回不来）。整屏入口留在页脚。
            node.Bind(pPerson.id, ClanLineageCanvas.Live(pPerson.id), pPerson.name, KinRelations.Years(pPerson),
                identity, pPerson.female, FocusOn, pSibling);
            node.Position(new Vector2(pX + CardWidth * 0.5f, pY + CardHeight * 0.5f), NodeScale, pFocus);
        }

        private static UiUnitAvatarElement AvatarPrefab()
        {
            if (!_prefabLoaded)
            {
                _prefabLoaded = true;
                _prefab = Resources.Load<UiUnitAvatarElement>("ui/UnitAvatarElement");
            }
            return _prefab;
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

        /// <summary>把家谱的焦点换成 pId（卡片点击）。亡者无法成为焦点，只在页脚提示。</summary>
        private void FocusOn(long pId)
        {
            if (_actor != null && _actor.data != null && _actor.data.id == pId)
            {
                Say(string.Empty);
                return;
            }

            Actor actor = ClanLineageCanvas.Live(pId);
            if (actor == null || actor.data == null)
            {
                Say(L("cn_kin_gone", "此人已不在世，无法在地图上定位"));
                return;
            }

            Say(string.Empty);
            Rebind(actor);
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
            Close(false);
            ClanLineageWindow.Open(clan, anchor, OpenActor, pId);
        }

        private void Locate(long pId)
        {
            if (ClanLineageCanvas.Live(pId) == null)
            {
                Say(L("cn_kin_gone", "此人已不在世，无法在地图上定位"));
                return;
            }

            Close(false);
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

        /// <summary>
        /// 跟随人物面板的选中项。
        ///
        /// 以前是「选中项一变就关窗」：原版人物面板是池化的，showContent 有可能在
        /// SelectedUnit 换人之前就跑到我们的后置，于是 TakeOver 拿到的还是上一个人，
        /// 窗就停在上一个人的家谱上（Q11）。现在改成换人即重绑，两条时序都能收敛。
        /// </summary>
        private void Update()
        {
            Actor selected = SelectedUnit.unit;
            long selected_id = selected == null || selected.data == null ? -1L : selected.data.id;

            if (selected_id != _last_selected)
            {
                // 换了人，「别再自动弹」的标记就失效：回到旧人时应当能再打开。
                _last_selected = selected_id;
                _dismissedId = -1L;
            }

            if (selected == null || selected.data == null)
            {
                Close(false);
                return;
            }

            if (selected == _actor) return;

            // 人物面板在同一扇窗里换了人：把这扇家谱换成新人的。
            Rebind(selected);
        }

        private static string L(string pKey, string pFallback)
        {
            string text = LocalizedTextManager.getText(pKey);
            return string.IsNullOrEmpty(text) || text == pKey ? pFallback : text;
        }
    }
}
