using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 人物家谱：在原版人物面板的家谱页上开一扇定尺小窗，画出「上三代—本世—子女」那一小棵树。
    ///
    /// 为什么不是清单：家谱本来就是树，上一代居中、下一代分叉；排成表就丢掉了「谁从谁那儿分出来」。
    /// 为什么定尺不铺满：这是看一个人，不是看一族；框仍走 UiWindow，遮罩/标题/关闭与其它浮层一致。
    /// 点任何一张卡都可以直接跳到整屏世系图，并把他放在中心——家谱只是入口，世系图才是全局。
    /// </summary>
    internal sealed class KinWindow : MonoBehaviour
    {
        private const float CardWidth = 78f;
        private const float CardHeight = 46f;
        private const float CardGap = 8f;
        private const float RowGap = 54f;
        private const float CardWidthMax = 420f;
        private const float CardHeightMax = 564f;
        private const int ChildrenPerRow = 3;
        private const int MaxChildren = 6;
        private const int MaxSiblings = 2;

        private static readonly Color MaleBand = new Color(0.55f, 0.73f, 0.86f, 0.95f);
        private static readonly Color FemaleBand = new Color(0.87f, 0.62f, 0.70f, 0.95f);
        private static readonly Color LinkColor = new Color(0.86f, 0.70f, 0.42f, 0.38f);
        private static readonly Color FocusPlate = new Color(0.26f, 0.22f, 0.15f, 0.98f);

        private static KinWindow _instance;

        private UiWindow _window;
        private Actor _actor;
        private ScrollWindow _owner;
        private RectTransform _root;
        private float _width;
        private float _height;
        private Text _note;

        internal static bool IsOpen { get { return _instance != null; } }

        internal static void Open(Actor pActor, Transform pAnchor)
        {
            if (pActor == null || pActor.data == null || pAnchor == null) return;
            if (_instance != null)
            {
                _instance.Rebind(pActor);
                return;
            }

            UiWindow window = UiWindow.OpenCard(pAnchor, Title(pActor), CardWidthMax, CardHeightMax,
                delegate { _instance = null; });
            if (window == null) return;

            KinWindow shell = window.gameObject.AddComponent<KinWindow>();
            shell._window = window;
            shell._actor = pActor;
            shell._owner = pAnchor.GetComponentInParent<ScrollWindow>();
            shell._root = window.Content;
            shell._width = window.ContentWidth;
            shell._height = window.ContentHeight;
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
        /// 在原版家谱页右上角挂一枚「家谱」键。挂 ignoreLayout 是因为那一页是对象池加原版排版，
        /// 插一个普通子物体进去会把几排头像挤走。
        /// </summary>
        internal static void AttachButton(Transform pPage)
        {
            if (pPage == null) return;
            Transform existing = pPage.Find("cn_kin_open");
            if (existing != null)
            {
                existing.gameObject.SetActive(true);
                return;
            }

            Button button = UiKit.Plate(pPage, "cn_kin_open", L("cn_kin_open", "家谱"), 0f, 0f,
                54f, 20f, delegate { Open(SelectedUnit.unit, pPage); }, UiPalette.Text, UiPalette.DetailSize);
            if (button == null) return;

            LayoutElement layout = button.gameObject.AddComponent<LayoutElement>();
            layout.ignoreLayout = true;

            RectTransform rect = button.transform as RectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-4f, -4f);
            rect.SetAsLastSibling();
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
            Render();
        }

        private void Render()
        {
            if (_root == null) return;
            UiKit.Clear(_root);
            _note = null;

            try { LineageLedger.CaptureLivingActors(); }
            catch (Exception e) { Debug.LogWarning("[CN_Lineage] 家谱取谱系失败：" + e); }

            long id = _actor == null || _actor.data == null ? -1L : _actor.data.id;
            long lover = _actor != null && _actor.lover != null && _actor.lover.data != null
                ? _actor.lover.data.id : -1L;
            KinTree tree = KinRelations.Of(LineageLedger.Graph, id, lover);

            BuildHeader(tree);
            if (tree.self.known) BuildTree(tree);
            else BuildEmpty();
            BuildFooter(id);
        }

        private void BuildHeader(KinTree pTree)
        {
            string name = pTree.self.known ? pTree.self.name : (_actor == null ? "?" : _actor.data.name);
            UiKit.AnchoredText(_root, name, UiPalette.TitleSize + 2, TextAnchor.MiddleLeft, UiPalette.Gold,
                2f, 0f, _width - 120f, 20f);

            string generation = pTree.self.generation > 0
                ? string.Format(L("cn_kin_generation", "第 {0} 世"), pTree.self.generation)
                : string.Empty;
            if (!string.IsNullOrEmpty(generation))
            {
                UiKit.AnchoredText(_root, generation, UiPalette.DetailSize, TextAnchor.MiddleRight, UiPalette.Muted,
                    _width - 122f, 3f, 120f, 16f);
            }

            string clan = _actor != null && _actor.hasClan() && _actor.clan != null ? _actor.clan.name : string.Empty;
            string years = KinRelations.Years(pTree.self);
            string sub = string.IsNullOrEmpty(clan) ? years : clan + " · " + years;
            UiKit.AnchoredText(_root, sub, UiPalette.DetailSize, TextAnchor.MiddleLeft, UiPalette.Muted,
                2f, 22f, _width - 8f, 14f);

            UiKit.Hairline(_root, 2f, 40f, _width - 4f, UiPalette.RuleDim);
        }

        private void BuildEmpty()
        {
            UiKit.AnchoredText(_root, L("cn_kin_empty", "谱系里还没有这个人：他出生时账本未开，或来自旧存档"),
                UiPalette.BodySize, TextAnchor.MiddleCenter, UiPalette.Muted, 2f, 120f, _width - 4f, 40f);
        }

        private void BuildTree(KinTree pTree)
        {
            float top = 52f;
            float W = _width;
            float pairWidth = CardWidth * 2f + CardGap;

            // ---- 先算位置：连线要压在卡片下面，所以先画线、后画卡。
            int lineCount = pTree.line.Length;
            float[] coupleX = new float[lineCount];
            float[] coupleY = new float[lineCount];
            for (int i = 0; i < lineCount; i++)
            {
                bool hasSpouse = pTree.line[i].spouse.known;
                coupleX[i] = (W - (hasSpouse ? pairWidth : CardWidth)) * 0.5f;
                coupleY[i] = top + i * RowGap;
            }

            float selfY = top + lineCount * RowGap;
            float selfX = (W - CardWidth) * 0.5f;

            List<KinPerson> siblings = new List<KinPerson>();
            for (int i = 0; i < pTree.siblings.Count && i < MaxSiblings; i++) siblings.Add(pTree.siblings[i]);
            int hiddenSiblings = pTree.siblings.Count - siblings.Count;

            List<KinPerson> kids = new List<KinPerson>();
            for (int i = 0; i < pTree.children.Count && i < MaxChildren; i++) kids.Add(pTree.children[i]);
            int hiddenKids = pTree.children.Count - kids.Count;

            float kidsTop = selfY + RowGap;
            int kidRows = kids.Count == 0 ? 0 : (kids.Count + ChildrenPerRow - 1) / ChildrenPerRow;
            float gridWidth = ChildrenPerRow * CardWidth + (ChildrenPerRow - 1) * CardGap;
            float gridX = (W - gridWidth) * 0.5f;

            // ---- 连线
            for (int i = 0; i + 1 < lineCount; i++)
            {
                Seg(W * 0.5f, coupleY[i] + CardHeight, 1f, RowGap - CardHeight);
            }
            if (lineCount > 0)
            {
                Seg(W * 0.5f, coupleY[lineCount - 1] + CardHeight, 1f, RowGap - CardHeight);
            }

            for (int i = 0; i < lineCount; i++)
            {
                if (!pTree.line[i].spouse.known) continue;
                Seg(coupleX[i] + CardWidth, coupleY[i] + CardHeight * 0.5f, CardGap, 1f);
            }

            if (pTree.spouse.known)
            {
                Seg(selfX + CardWidth, selfY + CardHeight * 0.5f, CardGap, 1f);
            }

            if (siblings.Count > 0)
            {
                // 同胞挂在同一条短横梁上：横梁比本人低 12，每个同胞往下落一段到卡顶。
                float busY = selfY - 12f;
                float firstX = selfX - CardGap - CardWidth;
                float lastX = firstX - (siblings.Count - 1) * (CardWidth + CardGap);
                Seg(selfX + CardWidth * 0.5f, busY, 1f, 12f);
                Seg(lastX + CardWidth * 0.5f, busY, selfX + CardWidth * 0.5f - (lastX + CardWidth * 0.5f), 1f);
                for (int i = 0; i < siblings.Count; i++)
                {
                    float x = firstX - i * (CardWidth + CardGap);
                    Seg(x + CardWidth * 0.5f, busY, 1f, 12f);
                }
            }

            if (kids.Count > 0)
            {
                float busY = selfY + CardHeight + 12f;
                float firstCentre = gridX + CardWidth * 0.5f;
                float lastCentre = gridX + (kids.Count - 1) % ChildrenPerRow * (CardWidth + CardGap) + CardWidth * 0.5f;
                Seg(selfX + CardWidth * 0.5f, selfY + CardHeight, 1f, 12f);
                Seg(Mathf.Min(firstCentre, selfX + CardWidth * 0.5f), busY,
                    Mathf.Abs(firstCentre - (selfX + CardWidth * 0.5f)) + 1f, 1f);
                if (kids.Count > 1)
                {
                    Seg(firstCentre, busY, lastCentre - firstCentre, 1f);
                }
                for (int i = 0; i < kids.Count; i++)
                {
                    float x = gridX + (i % ChildrenPerRow) * (CardWidth + CardGap);
                    float y = kidsTop + (i / ChildrenPerRow) * RowGap;
                    Seg(x + CardWidth * 0.5f, busY, 1f, y - busY);
                }
            }

            // ---- 卡片
            for (int i = 0; i < lineCount; i++)
            {
                Card(pTree.line[i].main, coupleX[i], coupleY[i], false);
                if (pTree.line[i].spouse.known)
                    Card(pTree.line[i].spouse, coupleX[i] + CardWidth + CardGap, coupleY[i], false);
            }

            for (int i = 0; i < siblings.Count; i++)
            {
                float x = selfX - CardGap - CardWidth - i * (CardWidth + CardGap);
                Card(siblings[i], x, selfY, false);
            }

            Card(pTree.self, selfX, selfY, true);

            if (pTree.spouse.known)
                Card(pTree.spouse, selfX + CardWidth + CardGap, selfY, false);

            for (int i = 0; i < kids.Count; i++)
            {
                float x = gridX + (i % ChildrenPerRow) * (CardWidth + CardGap);
                float y = kidsTop + (i / ChildrenPerRow) * RowGap;
                Card(kids[i], x, y, false);
            }

            if (hiddenSiblings > 0)
            {
                UiKit.AnchoredText(_root, "+" + hiddenSiblings, UiPalette.NoteSize, TextAnchor.MiddleCenter,
                    UiPalette.Muted, selfX - CardGap * 2f - (siblings.Count + 1) * (CardWidth + CardGap) - 4f,
                    selfY + 16f, 34f, 14f);
            }
            if (hiddenKids > 0)
            {
                UiKit.AnchoredText(_root, string.Format(L("cn_kin_more_children", "另有 {0} 人，见整屏世系图"), hiddenKids),
                    UiPalette.NoteSize, TextAnchor.MiddleRight, UiPalette.Muted,
                    _width - 122f, kidsTop + Mathf.Max(0, kidRows - 1) * RowGap + 30f, 118f, 12f);
            }
        }

        private void BuildFooter(long pId)
        {
            float y = _height - 24f;
            UiKit.Plate(_root, "cn_kin_lineage", L("cn_kin_open_lineage", "打开整屏世系图"), 2f, y, 118f, 22f,
                delegate { OpenLineage(pId); }, UiPalette.Text, UiPalette.DetailSize);
            UiKit.Plate(_root, "cn_kin_locate", L("cn_kin_locate", "定位此人"), _width - 120f, y, 118f, 22f,
                delegate { Locate(pId); }, UiPalette.Text, UiPalette.DetailSize);

            _note = UiKit.AnchoredText(_root, string.Empty, UiPalette.NoteSize, TextAnchor.MiddleLeft,
                UiPalette.Hint, 2f, y - 16f, _width - 4f, 12f);
        }

        private void Card(KinPerson pPerson, float pX, float pY, bool pFocus)
        {
            if (!pPerson.known) return;

            GameObject go = new GameObject("cn_kin_card", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(_root, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, CardWidth, CardHeight);

            Image plate = go.GetComponent<Image>();
            plate.color = pFocus ? FocusPlate : UiPalette.Lacquer;

            Image band = new GameObject("cn_kin_band", typeof(RectTransform), typeof(Image))
                .GetComponent<Image>();
            band.transform.SetParent(go.transform, false);
            band.color = pPerson.female ? FemaleBand : MaleBand;
            band.raycastTarget = false;
            RectTransform bandRect = band.transform as RectTransform;
            UiKit.TopLeft(bandRect, 0f, 0f, 3f, CardHeight);

            if (pFocus)
            {
                UiKit.Hairline(go.transform, 0f, 0f, CardWidth, UiPalette.Rule);
                UiKit.Hairline(go.transform, 0f, CardHeight - 1f, CardWidth, UiPalette.Rule);
            }

            Text name = UiKit.AnchoredText(go.transform, pPerson.name, UiPalette.BodySize, TextAnchor.MiddleCenter,
                pFocus ? UiPalette.Gold : UiPalette.Text, 4f, 3f, CardWidth - 8f, 17f);
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            name.verticalOverflow = VerticalWrapMode.Truncate;
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 5;
            name.resizeTextMaxSize = UiPalette.BodySize;
            name.raycastTarget = false;

            string years = KinRelations.Years(pPerson);
            string sub = string.IsNullOrEmpty(pPerson.rank) ? years : pPerson.rank + " · " + years;
            Text detail = UiKit.AnchoredText(go.transform, sub, UiPalette.NoteSize, TextAnchor.MiddleCenter,
                UiPalette.Muted, 4f, 24f, CardWidth - 8f, 14f);
            detail.horizontalOverflow = HorizontalWrapMode.Overflow;
            detail.raycastTarget = false;

            Button button = go.GetComponent<Button>();
            button.targetGraphic = plate;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = UiPalette.PlateTint();
            long id = pPerson.id;
            button.onClick.AddListener(delegate { OpenLineage(id); });
        }

        private void Seg(float pX, float pY, float pWidth, float pHeight)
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