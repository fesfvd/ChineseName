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
    /// 右上性别徽记、姓名/生卒/身份三行；树左缘一列竖排世次（曾祖/祖父/父/本世/子女），
    /// 跟着谱面一起平移缩放，不钉在窗左沿（D132：钉死时宽窗上离卡片三百多像素）。
    ///
    /// Q48/Q49（2026-11-07）：窗口改成三层——卷首/页脚固定在 Content 上，中间是带 RectMask2D
    /// 的 viewport，谱面（卡片、连线、层标签）放在可平移的 content 根里。
    /// 手势由 <see cref="KinPanInput"/> 接中键/单指拖动；卡片上的手势经 <see cref="KinPanRelay"/> 转发。
    /// 焦点也从 Actor 改成账本 ID：死者照样能在谱内切换、查看亲属，只有「地图定位」明确不可用。
    /// </summary>
    internal sealed class KinWindow : MonoBehaviour
    {
        /// <summary>
        /// 设计尺寸与国史（CountryHistoryWindow 1000×880）一致：两扇阅读窗尺寸统一，
        /// 从国史切到家谱不再缩成一块小牌。宽度富余由谱面居中吸收，行距按视口摊开。
        /// </summary>
        private const float DesignWidth = UiWindow.ReaderDesignWidth;

        private const float DesignHeight = UiWindow.ReaderDesignHeight;

        /// <summary>
        /// 卡片整体缩到 0.78（Q16/Q22）：范围是「上下两代」不能砍，能动的只有尺寸。
        /// ClanLineageNode 原生 80×104，按 0.78 缩放后 62.4×81.1：一行最多 6 张
        /// （本世 + 配偶 + 两侧同胞）约 434 宽，在 1000 宽窗里居中。
        /// </summary>
        private const float NodeScale = 0.78f;

        private const float CardWidth = 80f * NodeScale;
        private const float CardHeight = 104f * NodeScale;
        private const float CardGap = 12f;
        private const float CoupleGap = 14f;
        private const float RailWidth = 40f;
        private const float PageInset = 10f;
        private const float StageGap = 8f;
        private const float WellPad = 4f;
        private const float HeaderHeight = 82f;
        private const float FooterHeight = 76f;
        private const int MaxChildren = 4;
        private const int MaxSiblings = 4;

        private static readonly Color LinkColor = UiPalette.Alpha(UiPalette.BronzeHi, 0.48f);

        private static KinWindow _instance;
        private static UiUnitAvatarElement _prefab;
        private static bool _prefabLoaded;

        private UiWindow _window;
        private Actor _actor;          // 谱焦点对应的活 Actor；死者为 null
        private ScrollWindow _owner;
        private RectTransform _fixed;     // 卷首与页脚的固定层
        private RectTransform _viewport;  // 裁切 + 手势层
        private RectTransform _root;      // 可平移的谱面
        private KinPanInput _pan;
        private float _width;
        private float _height;
        private float _wellY;
        private float _wellHeight;
        private float _viewportWidth;
        private float _viewportHeight;
        private Text _note;
        private KinTree _tree;

        // 家谱没有氏族参数，宗子身份靠焦点人物所在氏族补；焦点是死者时沿用上一次的族。
        private Clan _clanContext;
        private LineageIdentityIndex _identities;

        // 谱焦点：账本里的 ID，死者也能是焦点。UI 的其余部分不再要求这个 ID 有活 Actor。
        private long _focusId = -1L;

        // 打开时人物面板选中的是谁，关窗时用来记「这个人别再自动弹」。
        private long _panelId = -1L;

        /// <summary>
        /// 卡片点击后的焦点钉：家谱可以暂时看别人，但人物面板的选中项没变。
        /// 不钉住的话 Update() 下一帧就把焦点弹回原选中者（Q38）。
        /// 用户真的在面板里换了人（selected_id 变化）时解除。
        /// </summary>
        private long _pinnedId = -1L;

        internal static bool IsOpen { get { return _instance != null; } }

        /// <summary>同一人物重复触发（页签重绘）时只刷新，不再叠一扇窗。</summary>
        private static long _dismissedId = -1L;

        /// <summary>上一帧的人物面板选中的是谁；换了人就清掉「不再自动弹」的标记。</summary>
        private static long _last_selected = -1L;

        internal static void Open(Actor pActor, Transform pAnchor)
        {
            if (pActor == null || pActor.data == null || pAnchor == null) return;

            long id = pActor.data.id;

            if (_instance != null)
            {
                // 同一个人重开（页签切回来）只刷新；换人则连锚点一起换，
                // 否则窗还挂在上一张人物面板上，关掉时把旧面板一起带走。
                _instance._owner = pAnchor.GetComponentInParent<ScrollWindow>();
                _instance._panelId = id;
                _instance.ShowFocus(id, pActor);
                return;
            }

            try { LineageLedger.CaptureKin(pActor); }
            catch (Exception e) { Debug.LogWarning("[CN_Lineage] 家谱取谱系失败：" + e); }

            KinTree tree = BuildTree(id, LoverOf(pActor));
            UiWindow window = UiWindow.OpenReader(pAnchor, Title(tree), DesignWidth, DesignHeight,
                delegate { _instance = null; });
            if (window == null) return;

            KinWindow shell = window.gameObject.AddComponent<KinWindow>();
            shell._window = window;
            shell._panelId = id;
            shell._owner = pAnchor.GetComponentInParent<ScrollWindow>();
            shell._width = window.ContentWidth;
            shell._height = window.ContentHeight;
            _instance = shell;
            _dismissedId = -1L;

            shell.BuildStage();
            shell.ShowFocus(id, pActor);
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
            if (pRemember && shell._panelId >= 0L) _dismissedId = shell._panelId;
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

        /// <summary>按账本 ID 建树：不要求活 Actor，死者同样有姓名、生卒与亲属。</summary>
        private static KinTree BuildTree(long pId, long pLoverId)
        {
            if (pId < 0L) return new KinTree();
            return KinRelations.Of(LineageLedger.Graph, pId, pLoverId);
        }

        private static long LoverOf(Actor pActor)
        {
            return pActor != null && pActor.lover != null && pActor.lover.data != null
                ? pActor.lover.data.id
                : -1L;
        }

        private static string Title(KinTree pTree)
        {
            string name = pTree != null && pTree.self.known ? pTree.self.name : string.Empty;
            if (string.IsNullOrEmpty(name)) name = "?";
            return name + " · " + L("cn_kin_title", "家谱");
        }

        /// <summary>
        /// 建三层骨架：固定层（卷首/页脚）、裁切手势层、可平移谱面。
        /// 只对 <c>_window.Content</c> 加 RectMask2D 是不够的——那样所有东西都会被一起裁，
        /// 按钮也会跟着谱面漂走（Q48）。
        /// </summary>
        private void BuildStage()
        {
            Transform contentHost = _window.Content;
            float innerW = Mathf.Max(120f, _width - PageInset * 2f);
            _wellY = PageInset + HeaderHeight + StageGap;
            _wellHeight = Mathf.Max(100f, _height - PageInset * 2f - HeaderHeight - FooterHeight - StageGap * 2f);

            // L-1 浅凹谱面底槽：衬托世系卡片与金铜正交连线，不挡点击。
            GameObject wellGo = new GameObject("cn_kin_well", typeof(RectTransform), typeof(Image));
            wellGo.transform.SetParent(contentHost, false);
            UiKit.TopLeft(wellGo.transform as RectTransform, PageInset, _wellY, innerW, _wellHeight);
            Image wellImg = wellGo.GetComponent<Image>();
            wellImg.sprite = UiChrome.RecessWell(false);
            wellImg.type = Image.Type.Sliced;
            wellImg.color = Color.white;
            wellImg.raycastTarget = false;

            _viewportWidth = Mathf.Max(80f, innerW - WellPad * 2f);
            _viewportHeight = Mathf.Max(80f, _wellHeight - WellPad * 2f);

            GameObject viewport = new GameObject("cn_kin_viewport", typeof(RectTransform),
                typeof(Image), typeof(RectMask2D));
            viewport.transform.SetParent(contentHost, false);
            _viewport = viewport.transform as RectTransform;
            UiKit.TopLeft(_viewport, PageInset + WellPad, _wellY + WellPad, _viewportWidth, _viewportHeight);

            Image background = viewport.GetComponent<Image>();
            // 透明命中层，只为接手势：空白处也要能中键/单指拖动，同时透出 L-1 凹槽净面石色。
            background.color = new Color(0f, 0f, 0f, 0.001f);
            background.raycastTarget = true;

            GameObject content = new GameObject("cn_kin_content", typeof(RectTransform));
            content.transform.SetParent(viewport.transform, false);
            _root = content.transform as RectTransform;
            UiKit.TopLeft(_root, 0f, 0f, _viewportWidth, _viewportHeight);

            _pan = viewport.AddComponent<KinPanInput>();
            _pan.viewport = _viewport;
            _pan.content = _root;

            // 固定层压在 viewport 之后建：卷首摘要、页脚石钮与提示盖在谱面外框上，不被卡片吃掉点击。
            GameObject stage = new GameObject("cn_kin_stage", typeof(RectTransform));
            stage.transform.SetParent(contentHost, false);
            RectTransform stageRect = stage.transform as RectTransform;
            UiKit.TopLeft(stageRect, 0f, 0f, _width, _height);
            stageRect.SetAsLastSibling();
            _fixed = stageRect;
        }

        /// <summary>把焦点换成 pId 并重画（不要求活 Actor）。</summary>
        private void ShowFocus(long pId, Actor pLive)
        {
            _focusId = pId;
            _actor = pLive;
            if (pLive != null && pLive.clan != null) _clanContext = pLive.clan;
            _tree = BuildTree(pId, LoverOf(pLive));
            if (_window != null) _window.SetTitle(Title(_tree));
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            Render();
            if (_pan != null) _pan.ResetView();
            Say(string.Empty);
        }

        private void Render()
        {
            if (_root == null || _fixed == null) return;
            UiKit.Clear(_root);
            UiKit.Clear(_fixed);
            _note = null;
            // 每次重画建一次身份索引；卡片很多，但只在换焦点/开窗时走，不在每帧。
            _identities = new LineageIdentityIndex(_clanContext);

            KinTree tree = _tree;
            if (tree == null || !tree.self.known)
            {
                BuildHeader(tree);
                BuildEmpty();
                BuildFooter(_focusId, string.Empty);
                if (_window != null) UiKit.ApplyFont(_window.Frame);
                return;
            }

            BuildHeader(tree);

            // 称谓唯一来源：相对焦点算一遍，卡片只查表（已故者亦有称谓；嫡庶与同性别序次
            // 与整屏世系图同口径，见 KinAddress）。
            KinAddressIndex addresses = KinAddress.Index(LineageLedger.Graph, tree.self.id);

            float W = _viewportWidth;
            // 世次竖栏不再占窗左那一整条：它跟着谱面走（并排在树的左边），所以卡片
            // 可以用满窗口宽度。见下方 railX。
            float areaLeft = 6f;
            float areaRight = W - 6f;
            float cx = (areaLeft + areaRight) * 0.5f;

            KinCouple[] line = tree.line == null ? new KinCouple[0] : tree.line;
            int n = line.Length;
            int sibCount = tree.siblings == null ? 0 : Mathf.Min(MaxSiblings, tree.siblings.Count);
            int kidCount = tree.children == null ? 0 : Mathf.Min(MaxChildren, tree.children.Count);

            // 行距不是常量：可用的设计高度随缩放变（标题条是屏幕像素），
            // 所以把行距摊满视口，卡片 104 高、行距夹在卡片高 + 4 与 150 之间。
            int rows = n + 1 + (kidCount > 0 ? 1 : 0);
            // Q37：下限不能高于卡片实际高度太多，否则小屏上「按比例摊」的结论被 104 硬拉高，
            // 最后一行卡片会越过框底。裁剪是兜底，这里先把能算对的算对。
            float stride = Mathf.Clamp(_viewportHeight / Mathf.Max(1, rows),
                CardHeight + 4f, 150f);

            // 谱面坐标从 viewport 顶算起（卷首已经在固定层里，不再占谱面的第一段）。
            float cur = 0f;
            float[] ancY = new float[Mathf.Max(1, n)];
            if (n > 0)
            {
                for (int i = 0; i < n; i++) ancY[i] = cur + i * stride;
                cur += n * stride;
            }
            // n == 0 时「上三代失载」写在卷首副行（BuildHeader），不再单独占一行。

            float selfY = cur;
            cur += stride;

            float kidsY = cur;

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
            // 祖先那几排的横坐标先算好：连线、卡片、左侧世次栏都要用，不再各写一遍。
            float[] ancX = new float[Mathf.Max(1, n)];
            for (int i = 0; i < n; i++)
            {
                ancX[i] = line[i].spouse.known
                    ? cx - CoupleGap * 0.5f - CardWidth
                    : cx - CardWidth * 0.5f;
            }

            // ---- 世次竖栏：贴在整棵树的最左边，跟着谱面一起缩放、平移。
            // 以前它钉在 content 的 x=0（＝窗左沿），宽窗上离卡片三百多像素，读起来像
            // 把「本世」「子女」写死在左墙；现在按全树左缘定位（宗谱画法），与卡片同进同退。
            float treeLeft = selfX;
            for (int i = 0; i < sibX.Count; i++) treeLeft = Mathf.Min(treeLeft, sibX[i]);
            for (int i = 0; i < n; i++) treeLeft = Mathf.Min(treeLeft, ancX[i]);
            if (kidCount > 0)
                treeLeft = Mathf.Min(treeLeft,
                    cx - (kidCount * CardWidth + (kidCount - 1) * CardGap) * 0.5f);

            float railX = treeLeft - 10f - RailWidth;
            // 世次栏按「这一辈的主位是父还是母」取称谓：母系婚的谱上方两辈是母亲与外祖母，
            // 一律写「父／祖父」会让左栏与卡片的称谓互相打架。
            for (int i = 0; i < n; i++) RowLabel(KinshipRules.AncestorName(n - i, line[i].main.female), ancY[i], railX);
            RowLabel(LineageTerms.Self, selfY, railX);
            // 子女行标签保持「子女」不动：一排里有子有女，称谓属于某一张卡（嫡长子/庶次女），
            // 整排用「子女」才对；改写成某个人的称谓会以偏概全（D44 同一条理由）。
            if (kidCount > 0) RowLabel(L("cn_kin_children", "子女"), kidsY, railX);

            for (int i = 0; i < n; i++)
            {
                if (line[i].spouse.known)
                    Link(ancX[i] + CardWidth, ancY[i] + CardHeight * 0.5f, CoupleGap, 1f);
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
                Card(line[i].main, ancX[i], ancY[i], false, CardTerm(addresses, line[i].main), false);
                if (line[i].spouse.known)
                    Card(line[i].spouse, ancX[i] + CardWidth + CoupleGap, ancY[i], false,
                        AncestorSpouseTerm(n - i, line[i].spouse), false, true);
            }

            for (int i = 0; i < sibX.Count; i++)
            {
                Card(tree.siblings[i], sibX[i], selfY, false,
                    CardTerm(addresses, tree.siblings[i]), true);
            }

            Card(tree.self, selfX, selfY, true, CardTerm(addresses, tree.self), false);
            // 配偶卡用暖红描边（与族谱画布的配偶卫星卡同一套）：不标的话，外姓配偶会
            // 按他自己的官职落成灰或蓝，读者分不出「这是配偶」。
            if (spouse) Card(tree.spouse, spouseX, selfY, false, L("cn_kin_spouse", "配偶"), false, true);

            if (kidCount > 0)
            {
                float total = kidCount * CardWidth + (kidCount - 1) * CardGap;
                float start = cx - total * 0.5f;
                for (int i = 0; i < kidCount; i++)
                {
                    Card(tree.children[i], start + i * (CardWidth + CardGap), kidsY, false,
                        CardTerm(addresses, tree.children[i]), false);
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
            if (_window != null) UiKit.ApplyFont(_window.Frame);
        }

        private void BuildHeader(KinTree pTree)
        {
            bool known = pTree != null && pTree.self.known;
            string name = known ? pTree.self.name : "?";

            string clan = _actor != null && _actor.hasClan() && _actor.clan != null ? _actor.clan.name : string.Empty;
            string years = known ? KinRelations.Years(pTree.self) : string.Empty;
            string sub = string.IsNullOrEmpty(clan) ? years : (string.IsNullOrEmpty(years) ? clan : clan + " · " + years);
            if (_window != null) _window.SetSubtitle(sub);

            float boxW = Mathf.Max(120f, _width - PageInset * 2f);
            GameObject boxGo = new GameObject("cn_kin_summary", typeof(RectTransform), typeof(Image));
            boxGo.transform.SetParent(_fixed, false);
            RectTransform box = boxGo.transform as RectTransform;
            UiKit.TopLeft(box, PageInset, PageInset, boxW, HeaderHeight);

            Image boxImg = boxGo.GetComponent<Image>();
            boxImg.sprite = UiChrome.RecessWell(true);
            boxImg.type = Image.Type.Sliced;
            boxImg.color = Color.white;
            boxImg.raycastTarget = true;

            // 左侧古铜竖标，与本纪/帝系朝界横幅同语汇。
            Image stripe = UiKit.VLine(box, 4f, 6f, HeaderHeight - 12f, UiPalette.Bronze);
            stripe.rectTransform.sizeDelta = new Vector2(3f, HeaderHeight - 12f);

            // 世数只认 ClanChiefTable 的法理世次（族法父母边自始祖往下数），
            // 不读原版 Actor.generation（生物深度，含外嫁/入赘世系）；查不到时
            // 分开写「外系」与「世代未记录」，不拿生物深度猜。
            int rank = 0;
            GenerationLookup state = known && _clanContext != null
                ? ClanChiefTable.LookupGeneration(_clanContext, pTree.self.id, out rank)
                : GenerationLookup.NoEvidence;
            // 没有族上下文时与卡片同口径：不写世次（不把「不在本族图内」误写成没记）。
            string generation = !known || _clanContext == null
                ? string.Empty
                : state == GenerationLookup.Known
                    ? string.Format(L("cn_kin_generation", "第 {0} 世"), rank)
                    : ClanChiefTable.GenerationFallbackText(state);

            float badgeReserve = 14f;
            if (generation.Length > 0)
            {
                const int badgeFont = UiPalette.DetailSize;
                float badgeW = Mathf.Clamp(Mathf.Ceil(UiTextFit.Estimate(generation, badgeFont)) + 20f, 64f, 132f);
                const float badgeH = 24f;
                float badgeX = boxW - badgeW - 10f;

                GameObject badgeGo = new GameObject("cn_kin_gen_badge", typeof(RectTransform), typeof(Image));
                badgeGo.transform.SetParent(box, false);
                RectTransform badgeRect = badgeGo.transform as RectTransform;
                UiKit.TopLeft(badgeRect, badgeX, 11f, badgeW, badgeH);
                Image badgeImg = badgeGo.GetComponent<Image>();
                badgeImg.sprite = UiChrome.RaisedPlinth();
                badgeImg.type = Image.Type.Sliced;
                badgeImg.color = state == GenerationLookup.Known ? UiPalette.SlabButtonGold : UiPalette.SlabRowOdd;
                badgeImg.raycastTarget = false;
                UiKit.Hairline(badgeRect, 1f, 1f, Mathf.Max(0f, badgeW - 2f),
                    state == GenerationLookup.Known ? UiPalette.BronzeHi : UiPalette.LipTop);

                float badgeTextH = Mathf.Ceil(badgeFont * 1.55f);
                Text genText = UiKit.TextAt(badgeRect, generation, badgeFont, TextAnchor.MiddleCenter,
                    state == GenerationLookup.Known ? UiPalette.SlabGold : UiPalette.SlabInkMuted,
                    4f, (badgeH - badgeTextH) * 0.5f - 1f, badgeW - 8f, badgeTextH);
                genText.supportRichText = false;
                genText.raycastTarget = false;

                badgeReserve = badgeW + 22f;
            }

            float leftW = Mathf.Max(80f, boxW - 14f - badgeReserve);
            int nameFont = UiPalette.TitleSize + 2;
            float nameH = Mathf.Ceil(nameFont * 1.5f);
            Text nameText = UiKit.TextAt(box, UiTextFit.Truncate(name, leftW, nameFont),
                nameFont, TextAnchor.MiddleLeft, UiPalette.SlabGold,
                14f, 6f, leftW, nameH, UiFontRole.Title);
            nameText.supportRichText = false;
            nameText.raycastTarget = false;

            if (sub.Length > 0)
            {
                float subH = Mathf.Ceil(UiPalette.NoteSize * 1.45f);
                Text subText = UiKit.TextAt(box, UiTextFit.Truncate(sub, leftW, UiPalette.NoteSize),
                    UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted,
                    14f, 31f, leftW, subH);
                subText.supportRichText = false;
                subText.raycastTarget = false;
            }

            // 2px 阴刻横缝分隔卷首名录与亲属摘要行。
            UiKit.Hairline(box, 12f, 51f, Mathf.Max(20f, boxW - 24f), UiPalette.EdgeDark);
            UiKit.Hairline(box, 12f, 52f, Mathf.Max(20f, boxW - 24f), UiPalette.Alpha(UiPalette.LipRecessBottom, 0.55f));

            string parents = ParentsLine(pTree);
            bool noAncestors = parents.Length == 0 && (pTree == null || pTree.line == null || pTree.line.Length == 0);
            if (noAncestors)
            {
                parents = L("cn_kin_no_ancestors", "上三代失载：谱系自本世起");
            }
            if (parents.Length > 0)
            {
                float parentH = Mathf.Ceil(UiPalette.NoteSize * 1.6f);
                Text parentText = UiKit.TextAt(box, UiTextFit.Truncate(parents, boxW - 26f, UiPalette.NoteSize),
                    UiPalette.NoteSize, TextAnchor.MiddleLeft,
                    noAncestors ? UiPalette.Hint : UiPalette.SlabInk,
                    14f, 57f, Mathf.Max(40f, boxW - 26f), parentH);
                parentText.supportRichText = false;
                parentText.raycastTarget = false;
            }
        }

        /// <summary>
        /// 卷首第二行：父 X · 母 Y · 配偶 Z。取不到就少写一段，不留空标签。
        /// 父与母哪一位在前由主位（KinCouple.mainIsFather）决定：母系婚、入赘、精灵双系的谱
        /// 最上一辈是母亲，硬写「父」会把母亲的名字挂到父亲名下。
        /// </summary>
        private string ParentsLine(KinTree pTree)
        {
            if (pTree == null || pTree.line == null || pTree.line.Length == 0) return string.Empty;

            KinCouple parent = pTree.line[pTree.line.Length - 1];
            List<string> parts = new List<string>();
            if (parent.main.known)
                parts.Add(L(parent.mainIsFather ? "cn_kin_father" : "cn_kin_mother",
                           parent.mainIsFather ? "父" : "母") + " " + parent.main.name);
            if (parent.spouse.known)
                parts.Add(L(parent.mainIsFather ? "cn_kin_mother" : "cn_kin_father",
                           parent.mainIsFather ? "母" : "父") + " " + parent.spouse.name);
            if (pTree.spouse.known) parts.Add(L("cn_kin_spouse", "配偶") + " " + pTree.spouse.name);
            return string.Join(" · ", parts.ToArray());
        }

        /// <summary>
        /// 卡片身份行：相对焦点的称谓（KinAddress 单一来源）。查不到时才退回调用方给的旧文案，
        /// 不再各卡各拼「父/母/长子」——那正是同一个人在不同窗口说法不一致的来源。
        /// </summary>
        private static string CardTerm(KinAddressIndex pAddresses, KinPerson pPerson)
        {
            string term = pAddresses != null ? pAddresses.Term(pPerson.id) : string.Empty;
            if (!string.IsNullOrEmpty(term)) return term;
            return string.IsNullOrEmpty(pPerson.rank) ? string.Empty : pPerson.rank;
        }

        /// <summary>
        /// 祖先卡旁边那张配偶卡：称谓仍用 KinshipRules 的上代称谓（父的配偶＝母、祖父的配偶＝祖母），
        /// 不能走 KinAddress——配偶不是血亲，血亲索引会把它归到「旁支」。
        /// </summary>
        private static string AncestorSpouseTerm(int pDistance, KinPerson pSpouse)
        {
            // pDistance 恒 >= 1（祖先排数就是 line.Length）；0 走不到这里，留空不硬编称谓。
            return pDistance > 0 ? KinshipRules.AncestorName(pDistance, pSpouse.female) : string.Empty;
        }

        /// <summary>
        /// 左栏竖排世次：中文竖排不能靠旋转，逐字插换行。
        /// pX 由调用方给——竖栏贴在树的左边缘，不是窗口左边缘。
        /// </summary>
        private void RowLabel(string pText, float pY, float pX)
        {
            if (string.IsNullOrEmpty(pText)) return;

            Text label = UiKit.TextAt(_root, Stack(pText), 10, TextAnchor.MiddleCenter, UiPalette.SlabInkMuted,
                pX, pY + 8f, RailWidth - 6f, CardHeight - 16f);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.lineSpacing = 1.0f;
            label.supportRichText = false;
            // 竖栏也要能起手中键平移：字块自己吃射线就会挡住拖动。
            label.raycastTarget = false;
            UiKit.VLine(_root, pX + RailWidth - 2f, pY + 6f, CardHeight - 12f,
                UiPalette.Alpha(UiPalette.BronzeHi, 0.28f));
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
            float boxW = Mathf.Max(140f, _width - PageInset * 2f - 24f);
            UiCompactRow.EmptyRow(_fixed, boxW,
                L("cn_kin_empty", "谱系里还没有这个人：他出生时账本未开，或来自旧存档"),
                PageInset + 12f, _wellY + Mathf.Max(20f, (_wellHeight - 64f) * 0.35f), 64f);
        }

        private void BuildFooter(long pId, string pHidden)
        {
            float boxW = Mathf.Max(120f, _width - PageInset * 2f);
            float boxY = _height - PageInset - FooterHeight;

            GameObject barGo = new GameObject("cn_kin_footer", typeof(RectTransform), typeof(Image));
            barGo.transform.SetParent(_fixed, false);
            RectTransform bar = barGo.transform as RectTransform;
            UiKit.TopLeft(bar, PageInset, boxY, boxW, FooterHeight);

            Image barImg = barGo.GetComponent<Image>();
            barImg.sprite = UiChrome.RecessWell(false);
            barImg.type = Image.Type.Sliced;
            barImg.color = Color.white;
            barImg.raycastTarget = true;

            const float padX = 10f;
            float innerW = Mathf.Max(80f, boxW - padX * 2f);
            bool hasHidden = !string.IsNullOrEmpty(pHidden);
            float noteH = Mathf.Ceil(UiPalette.NoteSize * 1.45f); // 16px >= 11*1.375

            if (hasHidden)
            {
                Text hiddenText = UiKit.TextAt(bar, UiTextFit.Truncate(pHidden, innerW, UiPalette.NoteSize),
                    UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.Hint,
                    padX, 5f, innerW, noteH);
                hiddenText.supportRichText = false;
                hiddenText.raycastTarget = false;
            }

            float noteY = hasHidden ? 22f : 8f;
            float queryWidth = 72f;
            _note = UiKit.TextAt(bar, string.Empty, UiPalette.NoteSize, TextAnchor.MiddleLeft,
                UiPalette.SlabInkMuted, padX, noteY, Mathf.Max(40f, innerW - queryWidth - 6f), noteH);
            _note.supportRichText = false;
            _note.raycastTarget = false;
            UiToolbar.CompactButton(bar, "cn_patriarchal_relationship", L("cn_patriarchal_relationship", "查关系"),
                boxW - padX - queryWidth, noteY - 3f, () => WorldRelationshipSelection.Pick(bar, pId),
                UiToolbar.ButtonTone.Stone, queryWidth, 22f, 11);

            float btnY = FooterHeight - UiToolbar.ButtonHeight - 7f;
            bool isLive = ClanLineageCanvas.Live(pId) != null;

            string lineageLabel = L("cn_kin_open_lineage", "打开整屏世系图");
            string resetLabel = L("cn_kin_reset_view", "复位视角");
            string locateLabel = L("cn_kin_locate", "地图定位");

            int btnFont = innerW < 340f ? 12 : UiToolbar.DefaultFontSize;
            UiToolbar.StoneButton lineageBtn = UiToolbar.CompactButton(bar, "cn_kin_lineage", lineageLabel,
                padX, btnY, delegate { OpenLineage(pId); }, UiToolbar.ButtonTone.Gold, 0f, UiToolbar.ButtonHeight, btnFont);
            // 缩放/平移之后没有归位键就只能靠滚轮自己找回来，给一个明确的复位。
            UiToolbar.StoneButton resetBtn = UiToolbar.CompactButton(bar, "cn_kin_reset_view", resetLabel,
                padX + lineageBtn.width + UiToolbar.Gap, btnY,
                delegate { if (_pan != null) _pan.ResetView(); }, UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, btnFont);
            UiToolbar.StoneButton locateBtn = UiToolbar.CompactButton(bar, "cn_kin_locate", locateLabel,
                boxW - padX - 88f, btnY, delegate { LocateOnMap(pId); },
                UiToolbar.ButtonTone.Stone, 0f, UiToolbar.ButtonHeight, btnFont);

            // 窄屏安全收口：确保三枚石钮永不重叠或越出底槽右缘。
            float gap = UiToolbar.Gap;
            float needed = lineageBtn.width + resetBtn.width + locateBtn.width + gap * 2f;
            if (needed > innerW)
            {
                float scale = innerW / needed;
                lineageBtn.Resize(Mathf.Max(60f, Mathf.Floor(lineageBtn.width * scale)), UiToolbar.ButtonHeight);
                resetBtn.Resize(Mathf.Max(48f, Mathf.Floor(resetBtn.width * scale)), UiToolbar.ButtonHeight);
                locateBtn.Resize(Mathf.Max(48f, Mathf.Floor(locateBtn.width * scale)), UiToolbar.ButtonHeight);
                gap = Mathf.Max(4f, (innerW - lineageBtn.width - resetBtn.width - locateBtn.width) * 0.5f);
                lineageBtn.SetPosition(padX, btnY);
                resetBtn.SetPosition(padX + lineageBtn.width + gap, btnY);
                locateBtn.SetPosition(padX + lineageBtn.width + gap + resetBtn.width + gap, btnY);
            }
            else
            {
                lineageBtn.SetPosition(padX, btnY);
                resetBtn.SetPosition(padX + lineageBtn.width + gap, btnY);
                locateBtn.SetPosition(boxW - padX - locateBtn.width, btnY);
            }

            if (!isLive)
            {
                // 死者不可定位到地图，但保持按钮可点以在页脚给出明确说明（Q49），同时淡化字色并附提示。
                if (locateBtn.label != null) locateBtn.label.color = UiPalette.SlabInkFaint;
                if (locateBtn.topLip != null) locateBtn.topLip.color = UiPalette.Alpha(UiPalette.LipTop, 0.35f);
                UiRowTip.Attach(locateBtn.rect.gameObject, locateLabel,
                    L("cn_kin_gone_map", "此人只能在宗谱中查看，无法定位到地图"));
            }

            Say(string.Empty);
        }

        /// <summary>
        /// 一张卡：直接复用族谱的 ClanLineageNode（80×104、顶色条、方头像框、性别徽记）。
        /// 生者给头像 prefab，亡者只留原版灰图标——Node.Bind 会自己分辨，绝不对死 Actor 调 show。
        /// </summary>
        private void Card(KinPerson pPerson, float pX, float pY, bool pFocus, string pTerm, bool pSibling,
                          bool pSpouse = false)
        {
            if (!pPerson.known) return;

            ClanLineageNode node = ClanLineageNode.Create(_root, AvatarPrefab(), _pan);
            // 第三行 = 相对称谓 · 法理世次；查不到时族谱内分开写「外系」与「世代未记录」，
            // 没有族上下文（_clanContext 为空）就只留称谓，绝不回退 pPerson.generation 猜。
            string identity = pTerm;
            string generation = string.Empty;
            if (_clanContext != null)
            {
                int rank;
                GenerationLookup state = ClanChiefTable.LookupGeneration(_clanContext, pPerson.id, out rank);
                generation = state == GenerationLookup.Known
                    ? string.Format(L("cn_kin_generation", "第 {0} 世"), rank)
                    : ClanChiefTable.GenerationFallbackText(state);
            }
            if (generation.Length > 0)
                identity = string.IsNullOrEmpty(identity) ? generation : identity + " · " + generation;

            // 点卡片＝把焦点换成这个人（重画家谱），不再直接跳整屏世系图（Q14：
            // 想看兄弟的父母子女，一点就被甩进大谱里，回不来）。整屏入口留在页脚。
            Actor live = ClanLineageCanvas.Live(pPerson.id);
            node.Bind(pPerson.id, live, pPerson.name, KinRelations.Years(pPerson),
                identity, pPerson.female, FocusOn, pSibling, pSpouse);
            if (_identities != null) node.SetIdentity(_identities.Resolve(pPerson.id, live));
            node.Position(new Vector2(pX + CardWidth * 0.5f, pY + CardHeight * 0.5f), NodeScale, pFocus);

            // 卡片自带原版 TipButton 的 EventTrigger，会把拖拽吃掉：转发组件在 Create 里按
            // pPan 挂好（Q48），中键/按住拖动从卡片上起手也能平移谱面。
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

        /// <summary>
        /// 谱内切换焦点（卡片单击）。死者同样能切——只看账本图里有没有这个人，
        /// 不看地图上还有没有活 Actor（Q49）。缺失档案与「已不在世」是两回事，提示分开。
        /// </summary>
        private void FocusOn(long pId)
        {
            if (pId < 0L) return;
            if (_pan != null && _pan.ShouldSuppressClick) return;
            if (pId == _focusId)
            {
                Say(string.Empty);
                return;
            }

            KinNode node;
            if (!LineageLedger.Graph.TryGet(pId, out node))
            {
                Say(L("cn_kin_missing", "谱系档案缺失：未记录此人"));
                return;
            }

            Say(string.Empty);
            ShowFocus(pId, ClanLineageCanvas.Live(pId));

            // 钉住新焦点：人物面板的 SelectedUnit 仍是原来那个人，Update 不能把人弹回去。
            _pinnedId = pId;
        }

        /// <summary>整屏世系图入口：活着且有族就走氏族谱，死者/无族走账本快照（不伪造 Clan）。</summary>
        private void OpenLineage(long pId)
        {
            if (pId < 0L) return;

            Transform anchor = _owner != null ? _owner.transform : transform;
            Actor actor = ClanLineageCanvas.Live(pId);
            Clan clan = actor != null && actor.hasClan() ? actor.clan : null;
            if (clan != null && clan.data != null)
            {
                Close(false);
                // 家谱是从人物面板独立打开的：不跟氏族页签的选中族联动，否则下一帧就会被关掉。
                ClanLineageWindow.Open(clan, anchor, OpenActor, pId, false);
                return;
            }

            KinGraph graph = LineageLedger.Graph;
            long founder = KinRelations.RootAncestor(graph, pId);
            if (graph == null || founder < 0L || !graph.TryGet(founder, out _))
            {
                Say(L("cn_kin_missing", "谱系档案缺失：未记录此人"));
                return;
            }

            Close(false);
            ClanLineageWindow.OpenSnapshot(graph, founder, null, pId, anchor, OpenActor);
        }

        /// <summary>地图定位：只对活着的 Actor 有效，死者明确不可用，但家谱窗保持打开。</summary>
        private void LocateOnMap(long pId)
        {
            if (ClanLineageCanvas.Live(pId) == null)
            {
                Say(L("cn_kin_gone_map", "此人只能在宗谱中查看，无法定位到地图"));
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
            if (string.IsNullOrEmpty(pText))
            {
                _note.text = L("cn_kin_pan_hint", "滚轮缩放 · 中键拖动谱面 · 单击卡片换焦点");
                _note.color = UiPalette.SlabInkMuted;
                return;
            }

            _note.text = pText;
            _note.color = UiPalette.SlabGold;
        }

        /// <summary>
        /// 跟随人物面板的选中项。
        ///
        /// 以前是「选中项一变就关窗」：原版人物面板是池化的，showContent 有可能在
        /// SelectedUnit 换人之前就跑到我们的后置，于是 TakeOver 拿到的还是上一个人，
        /// 窗就停在上一个人的家谱上（Q11）。现在改成换人即重绑，两条时序都能收敛。
        /// 焦点钉住时（卡片点开的人）只在面板真的换人才解除，死者没有 Actor 也不会被弹回去（Q38/Q49）。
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
                _pinnedId = -1L;
            }

            if (selected == null || selected.data == null)
            {
                Close(false);
                return;
            }

            _panelId = selected_id;

            // 卡片点击钉住的焦点优先：面板选中项没变时，不把家谱弹回原人（Q38/Q49）。
            // 规则抽成纯函数 KinFocus，推演里逐条断言过。
            long next = KinFocus.Resolve(_last_selected, selected_id, _pinnedId, _focusId);
            if (next == _focusId)
            {
                if (selected_id == _focusId) _actor = selected;
                return;
            }

            // 人物面板在同一扇窗里换了人：把这扇家谱换成新人的（死者只从账本取）。
            ShowFocus(next, next == selected_id ? selected : ClanLineageCanvas.Live(next));
        }

        /// <summary>取词统一走 UiKit.Localize；旧版没挡 null key，漏 key 会抛异常崩窗口。</summary>
        private static string L(string pKey, string pFallback)
        {
            return UiKit.Localize(pKey, pFallback);
        }
    }
}
