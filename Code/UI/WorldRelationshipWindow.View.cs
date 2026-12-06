using System;
using System.Collections.Generic;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed partial class WorldRelationshipWindow
{
    private sealed class PersonView
    {
        internal RectTransform Portrait;
        internal Text Placeholder, Name, State;
        internal UiToolbar.StoneButton Pick;
        internal Button OpenProfile;
        internal UiUnitAvatarElement Avatar;
        internal long Id = long.MinValue;
    }

    private sealed class ResultSection
    {
        internal RectTransform Root;
        internal Text Summary;
        internal UiToolbar.StoneButton PathButton;
        internal Action OpenPath;

        internal void Show(string pText, Action pOpen = null)
        {
            OpenPath = pOpen;
            Put(Summary, pText, 2);
            Root.gameObject.SetActive(true);
            PathButton.rect.gameObject.SetActive(pOpen != null);
        }
    }

    private readonly PersonView[] _portraits = new PersonView[2];
    private static UiUnitAvatarElement _portraitPrefab;
    private UiToolbar.StoneButton _swapButton, _cancelPick;
    private RectTransform _picker, _results, _connection;
    private Text _resultStatus, _towardRight, _towardLeft, _pickTitle;
    private ResultSection _bloodSection, _affinitySection;
    private LineageIdentityIndex _identities;

    private void Build()
    {
        Transform content = _window.Content;
        float width = _window.ContentWidth;
        float personWidth = Mathf.Min(196f, (width - 94f) * 0.5f);
        float portraitSize = width < 440f ? 80f : 92f;
        float left = 12f;
        float right = width - 12f - personWidth;
        for (int i = 0; i < 2; i++)
        {
            int slot = i;
            RectTransform endpoint = Place(content, "cn_relationship_person", i == 0 ? left : right, 8f, personWidth, 222f);
            _portraits[i] = CreatePerson(endpoint, personWidth, portraitSize, 2f);
            PersonView view = _portraits[i];
            Image frame = view.Portrait.GetComponent<Image>();
            frame.raycastTarget = true;
            view.OpenProfile = view.Portrait.gameObject.AddComponent<Button>();
            view.OpenProfile.targetGraphic = frame;
            view.OpenProfile.onClick.AddListener(() => ShowPerson(_people[slot], _window));
            _portraits[i].Pick = Button(endpoint, (personWidth - 76f) * 0.5f, 194f, 76f, string.Empty, () => Pick(slot));
        }

        float lineStart = left + (personWidth + portraitSize) * 0.5f + 3f;
        float lineEnd = right + (personWidth - portraitSize) * 0.5f - 3f;
        float lineWidth = lineEnd - lineStart;
        _connection = Place(content, "cn_relationship_connection", lineStart, 8f, lineWidth, 150f);
        int arrowFont = lineWidth < 115f ? 12 : UiPalette.ReaderNoteSize;
        _towardRight = Caption(_connection, string.Empty, arrowFont, UiPalette.SlabGold, 0f, 1f, lineWidth, 38f);
        _towardLeft = Caption(_connection, string.Empty, arrowFont, UiPalette.SlabGold, 0f, 49f, lineWidth, 38f);
        DrawHorizontalArrow(_connection, lineWidth, 41f, true);
        DrawHorizontalArrow(_connection, lineWidth, 89f, false);

        _swapButton = Button(content, (width - 58f) * 0.5f, 202f, 58f, L("cn_relationship_swap_short", "交换"), Swap);
        const float detailsTop = 237f;
        UiKit.Hairline(content, 12f, detailsTop - 7f, width - 24f, UiPalette.Rule);
        _results = Place(content, "cn_relationship_results", 12f, detailsTop, width - 24f, _window.ContentHeight - detailsTop);
        _resultStatus = Caption(_results, string.Empty, UiPalette.ReaderBodySize, UiPalette.SlabInk,
            0f, 20f, width - 24f, 34f);
        _bloodSection = BuildSection(_results, BloodTitle(), L("cn_relationship_blood_path", "血亲路径"), width - 24f, 0f);
        _affinitySection = BuildSection(_results, AffinityTitle(), L("cn_relationship_affinity_path", "姻亲路径"), width - 24f, 103f);
        UiKit.Hairline(_affinitySection.Root, 0f, -4f, width - 24f, UiPalette.RuleDim);

        _picker = Place(content, "cn_relationship_picker", 12f, detailsTop, width - 24f, 85f);
        _pickTitle = Caption(_picker, string.Empty, UiPalette.ReaderNoteSize, UiPalette.SlabInk,
            0f, 0f, width - 92f, 24f, TextAnchor.MiddleLeft);
        _cancelPick = Button(_picker, width - 84f, 0f, 60f, L("cn_relationship_cancel", "取消"), ReturnFromPicker);
        RectTransform search = Place(_picker, "cn_relationship_search", 0f, 32f, width - 24f, 30f);
        Image background = search.gameObject.AddComponent<Image>();
        background.color = UiPalette.SlabDeep;
        _input = search.gameObject.AddComponent<InputField>();
        _input.textComponent = Caption(search, string.Empty, UiPalette.ReaderDetailSize, UiPalette.SlabInk,
            8f, 0f, width - 40f, 30f, TextAnchor.MiddleLeft);
        _input.placeholder = Caption(search, L("cn_lineage_search_hint", "已记录人物姓名 / ID"),
            UiPalette.ReaderNoteSize, UiPalette.SlabInkMuted, 8f, 0f, width - 40f, 30f, TextAnchor.MiddleLeft);
        _input.targetGraphic = background;
        _input.onValueChanged.AddListener(SearchFor);
        _status = Caption(_picker, string.Empty, UiPalette.ReaderNoteSize, UiPalette.SlabInkMuted,
            0f, 63f, width - 24f, 22f, TextAnchor.MiddleLeft);
        _list = new RelationshipList(_window, detailsTop + 87f);

        UiKit.ApplyFont(content);
        if (PairReady) Query();
        else Pick(_people[0] >= 0L ? 1 : 0);
    }

    private void SetPicker(bool pVisible)
    {
        _picker.gameObject.SetActive(pVisible);
        _results.gameObject.SetActive(!pVisible);
        _list.SetVisible(pVisible);
        _swapButton.rect.gameObject.SetActive(!pVisible && PairReady);
    }

    private void ReturnFromPicker()
    {
        Cancel();
        SetPicker(false);
        UpdateSelection();
        if (_resolving) Query();
    }

    private void UpdateSelection()
    {
        for (int i = 0; i < _portraits.Length; i++)
        {
            PersonView view = _portraits[i];
            long id = _people[i];
            BindPerson(view, id);
            view.OpenProfile.interactable = id >= 0L;
            view.Pick.SetText(id >= 0L ? L("cn_relationship_replace", "换人") : L("cn_relationship_choose", "选人"));
            view.Pick.SetTone(_picker.gameObject.activeSelf && _slot == i
                ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone);
        }
        _pickTitle.text = _slot == 0 ? L("cn_relationship_choose_first", "选择左边人物")
            : L("cn_relationship_choose_second", "选择右边人物");
        _cancelPick.rect.gameObject.SetActive(PairReady);
    }

    private void ClearResult()
    {
        SetConnection(string.Empty);
        _bloodSection.Root.gameObject.SetActive(false);
        _affinitySection.Root.gameObject.SetActive(false);
        _bloodSection.OpenPath = null;
        _affinitySection.OpenPath = null;
    }

    private void SetConnection(string pRight, string pLeft = "")
    {
        Put(_towardRight, pRight, 2);
        Put(_towardLeft, pLeft, 2);
        _connection.gameObject.SetActive(pRight.Length > 0 || pLeft.Length > 0);
    }

    private static string AddressText((string Term, string Plain) pAddress)
    {
        if (string.IsNullOrEmpty(pAddress.Term) && string.IsNullOrEmpty(pAddress.Plain)) return BloodTitle();
        if (string.IsNullOrEmpty(pAddress.Term) || pAddress.Term == pAddress.Plain) return pAddress.Plain;
        return pAddress.Term + "（" + pAddress.Plain + "）";
    }

    private static void DrawHorizontalArrow(Transform pHost, float pWidth, float pY, bool pRight)
    {
        UiKit.Hairline(pHost, 4f, pY, pWidth - 8f, UiPalette.SlabGold);
        DrawArrowhead(pHost, pRight ? pWidth - 4f : 4f, pY, pRight ? 0f : 180f);
    }

    private static void DrawArrowhead(Transform pHost, float pX, float pY, float pAngle)
    {
        RectTransform tip = Place(pHost, "cn_relationship_arrowhead", pX, pY, 1f, 1f);
        tip.localEulerAngles = new Vector3(0f, 0f, pAngle);
        const float headLength = 7f;
        UiKit.Hairline(tip, 0f, 0f, headLength, UiPalette.SlabGold).rectTransform.localEulerAngles = new Vector3(0f, 0f, 144f);
        UiKit.Hairline(tip, 0f, 0f, headLength, UiPalette.SlabGold).rectTransform.localEulerAngles = new Vector3(0f, 0f, 216f);
    }

    private static string Sex(Text pLabel, Actor pActor, KinNode? pSnapshot)
    {
        if (pActor == null && !pSnapshot.HasValue) return string.Empty;
        bool female = pActor != null ? pActor.data.sex == ActorSex.Female : pSnapshot.Value.female;
        return ClanLineageNode.SexMark(pLabel, female);
    }

    private static ResultSection BuildSection(Transform pHost, string pTitle, string pButton, float pWidth, float pY)
    {
        var section = new ResultSection { Root = Place(pHost, "cn_relationship_section", 0f, pY, pWidth, 96f) };
        Caption(section.Root, pTitle, UiPalette.ReaderBodySize, UiPalette.SlabGold,
            0f, 2f, pWidth - 94f, 26f, TextAnchor.MiddleLeft, UiFontRole.Title);
        section.PathButton = Button(section.Root, pWidth - 90f, 2f, 90f, pButton, () => section.OpenPath?.Invoke());
        section.Summary = Caption(section.Root, string.Empty, UiPalette.ReaderDetailSize, UiPalette.SlabInk,
            0f, 33f, pWidth, 48f, TextAnchor.UpperLeft);
        section.Root.gameObject.SetActive(false);
        return section;
    }

    private static PersonView CreatePerson(Transform pHost, float pWidth, float pSize, float pY)
    {
        var view = new PersonView
        {
            Portrait = Place(pHost, "cn_relationship_portrait", (pWidth - pSize) * 0.5f, pY, pSize, pSize),
            Name = Caption(pHost, string.Empty, pWidth < 140f ? UiPalette.ReaderBodySize + 2 : UiPalette.ReaderTitleSize,
                UiPalette.SlabInk, 0f, pY + 94f, pWidth, 49f, TextAnchor.MiddleCenter, UiFontRole.Title),
            State = Caption(pHost, string.Empty, UiPalette.ReaderNoteSize, UiPalette.SlabInkMuted,
                0f, pY + 143f, pWidth, 22f)
        };
        Image recess = view.Portrait.gameObject.AddComponent<Image>();
        recess.color = UiPalette.SlabDeep;
        recess.raycastTarget = false;
        UiKit.Hairline(view.Portrait, 1f, pSize - 2f, pSize - 2f, UiPalette.Rule);
        view.Placeholder = Caption(view.Portrait, string.Empty, UiPalette.ReaderNoteSize, UiPalette.SlabInkMuted,
            2f, 0f, pSize - 4f, pSize);
        return view;
    }

    private void BindPerson(PersonView pView, long pId)
    {
        if (pView.Id == pId) return;
        pView.Id = pId;
        Actor actor = pId >= 0L ? ClanLineageCanvas.Live(pId) : null;
        KinNode? node = pId >= 0L ? Read(pId) : null;
        Put(pView.Name, pId >= 0L ? Name(pId) : L("cn_relationship_not_selected", "未选人物"),
            pView.Name.fontSize < UiPalette.ReaderTitleSize ? 2 : 1);
        string sex = Sex(pView.State, actor, node);
        Put(pView.State, pId < 0L ? string.Empty :
            (sex.Length > 0 ? sex + " · " : string.Empty) + LifeState(actor, node));
        if (actor != null && _portraitPrefab == null)
            _portraitPrefab = Resources.Load<UiUnitAvatarElement>("ui/UnitAvatarElement");
        bool avatar = actor != null && _portraitPrefab != null;
        pView.Placeholder.gameObject.SetActive(!avatar);
        pView.Placeholder.text = pId >= 0L ? L("cn_relationship_no_portrait", "无留像") : string.Empty;
        if (!avatar)
        {
            if (pView.Avatar != null) pView.Avatar.gameObject.SetActive(false);
            return;
        }

        if (pView.Avatar == null)
        {
            pView.Avatar = Instantiate(_portraitPrefab, pView.Portrait);
            pView.Avatar.show_banner_clan = false;
            pView.Avatar.show_banner_kingdom = false;
            RectTransform rect = (RectTransform)pView.Avatar.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            Rect bounds = ((RectTransform)_portraitPrefab.transform).rect;
            rect.localScale = Vector3.one * ((pView.Portrait.rect.width - 10f) /
                Mathf.Max(1f, Mathf.Max(bounds.width, bounds.height)));
            foreach (Graphic graphic in pView.Avatar.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            foreach (Button button in pView.Avatar.GetComponentsInChildren<Button>(true)) button.enabled = false;
            foreach (TipButton tip in pView.Avatar.GetComponentsInChildren<TipButton>(true)) tip.enabled = false;
        }
        pView.Avatar.show(actor);
    }

    private static string LifeState(Actor pLive, KinNode? pNode)
    {
        if (pLive != null) return L("cn_lingyan_alive", "在世");
        return pNode.HasValue && !pNode.Value.alive
            ? L("cn_relationship_deceased", "已故") : L("cn_relationship_life_unknown", "存亡未载");
    }

    private static string BloodTitle() => L("cn_relationship_relative", "血亲");
    private static string AffinityTitle() => L("cn_relationship_affinity", "姻亲");

    private string BloodSummary(KinshipResult pBlood, long pA, long pB)
    {
        if (pBlood.lcaId == pA || pBlood.lcaId == pB)
            return string.Format(L("cn_relationship_direct_summary", "{0}是{1}的直系先祖，相隔 {2} 代"),
                Name(pBlood.lcaId), Name(pBlood.lcaId == pA ? pB : pA), pBlood.fromDistance + pBlood.toDistance);
        return string.Format(L("cn_relationship_shared_summary", "共祖 {0} · {1} 距共祖 {2} 代，{3} 距共祖 {4} 代"),
            Name(pBlood.lcaId), Name(pA), pBlood.fromDistance, Name(pB), pBlood.toDistance);
    }

    private static RectTransform Place(Transform pParent, string pName, float pX, float pY, float pWidth, float pHeight)
    {
        var rect = (RectTransform)ClanLineageCanvas.Box(pName, pParent, pWidth, pHeight).transform;
        UiKit.TopLeft(rect, pX, pY, pWidth, pHeight);
        return rect;
    }

    private static Text Caption(Transform pHost, string pText, int pSize, Color pColor, float pX, float pY,
        float pWidth, float pHeight, TextAnchor pAlign = TextAnchor.MiddleCenter, UiFontRole pRole = UiFontRole.Body)
    {
        Text text = UiKit.TextAt(pHost, pText, pSize, pAlign, pColor, pX, pY, pWidth, pHeight, pRole);
        text.supportRichText = false;
        text.raycastTarget = false;
        return text;
    }

    private static void Put(Text pText, string pValue, int pLines = 1)
    {
        float width = pText.rectTransform.rect.width;
        pText.text = UiTextFit.Wrap(pValue, width - 4f, pText.fontSize, pLines);
    }
}
