using System;
using System.Globalization;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed partial class HeavenlyPenModal
{
    internal static string HonorActionLabel(bool deceased) => deceased
        ? CareerHistoryText29.L("pen_posthumous", "天命之笔 · 追赠")
        : CareerHistoryText29.L("pen_grant", "天命之笔 · 赐荣");

    internal static void OpenHonor(Transform anchor, long kingdomId, int dynastyIndex, MeritCandidate candidate,
        Func<bool> originalDetailOpen, Action applied)
    {
        if (!Available || candidate == null || !originalDetailOpen()) return;
        HeavenlyPenModal modal = Open(anchor, HonorActionLabel(candidate.deceased), 500f, 390f);
        if (modal == null) return;

        long actorId = candidate.actorId;
        Actor actor = World.world?.units?.get(actorId);
        object graph = LineageLedger.Graph;
        HonorKind29 kind = HonorKind29.Civil;
        string title = LineageLedger.PersonDisplayName(actorId, candidate.actorName);
        if (LineageLedger.TryGetCountry(kingdomId, out CountryRecord country)) title += " · " + country.Name();
        Text target = modal.Label(title, 4f, 16, 40f);
        target.horizontalOverflow = HorizontalWrapMode.Wrap;
        UiRowTip.Attach(target.gameObject, title, string.Empty);
        target.raycastTarget = true;

        Text gradeHint = modal.Label(string.Empty, 87f, 13, 24f);
        InputField grade = modal.HonorInput(115f, 2, true,
            CareerHistoryText29.L("pen_grade", "输入荣等"));
        modal.Label(CareerHistoryText29.L("pen_reason", "敕授事由"), 159f, 13, 25f);
        InputField reason = modal.HonorInput(189f, 120, false,
            CareerHistoryText29.L("pen_reason_hint", "填写事由，随授荣记入履历"));
        modal._error = modal.Label(string.Empty, 267f, 13, 42f);
        modal._error.color = UiPalette.SealInk;
        modal._error.horizontalOverflow = HorizontalWrapMode.Wrap;

        var kinds = new[] { HonorKind29.Civil, HonorKind29.Military, HonorKind29.MilitaryTitle, HonorKind29.Gallery };
        var buttons = new UiToolbar.StoneButton[kinds.Length];
        float buttonWidth = (modal.Width - 18f) / kinds.Length;
        for (int i = 0; i < kinds.Length; i++)
        {
            HonorKind29 option = kinds[i];
            buttons[i] = UiToolbar.CompactButton(modal._window.Content, "cn_pen_honor_kind_" + option,
                HonorKindLabel(option), 12f + i * (buttonWidth + 6f), 50f,
                () => Select(option), UiToolbar.ButtonTone.Stone, buttonWidth, 29f, 12);
        }
        Select(HonorKind29.Civil);
        modal.Button(CareerHistoryText29.L("pen_confirm", "确认授荣"), 12f, 232f, Apply, UiToolbar.ButtonTone.Gold);
        UiKit.ApplyFont(modal._window.Frame);

        void Select(HonorKind29 option)
        {
            kind = option;
            gradeHint.text = option switch
            {
                HonorKind29.Civil => CareerHistoryText29.L("pen_civil_grades", "一至五等，由中散大夫至金紫光禄大夫"),
                HonorKind29.Military => CareerHistoryText29.L("pen_military_grades", "一至十二转，由武骑尉至上柱国"),
                HonorKind29.MilitaryTitle => CareerHistoryText29.L("pen_general_grades", "一等车骑将军，二等骠骑将军"),
                _ => CareerHistoryText29.L("pen_gallery_grades", "一至三等，依授予时的文武主轨定荣名")
            };
            for (int i = 0; i < kinds.Length; i++)
                buttons[i].SetTone(kinds[i] == kind ? UiToolbar.ButtonTone.Gold : UiToolbar.ButtonTone.Stone);
            grade.text = string.Empty;
            modal._error.text = string.Empty;
        }

        void Apply()
        {
            if (!Available || !originalDetailOpen() || !ReferenceEquals(graph, LineageLedger.Graph)
                || !ReferenceEquals(actor, World.world?.units?.get(actorId))
                || candidate.deceased == (actor != null && actor.isAlive()))
            {
                modal.Error("heavenly_pen_target_changed");
                return;
            }
            if (!int.TryParse(grade.text, NumberStyles.None, CultureInfo.InvariantCulture, out int requestedGrade))
            {
                modal.Error("cn_pen_honor_invalid");
                return;
            }
            if (!LineageLedger.TryGrantHonorDecree29(kingdomId, dynastyIndex, actorId, kind, requestedGrade, reason.text, out string error))
            {
                modal.Error(error);
                return;
            }
            modal._window.Close();
            applied();
            WorldTip.showNowTop(CareerHistoryText29.L("pen_saved", "授荣已记入履历。请保存游戏。"), false);
        }
    }

    private static string HonorKindLabel(HonorKind29 kind) => kind switch
    {
        HonorKind29.Civil => CareerHistoryText29.L("pen_civil", "文官荣衔"),
        HonorKind29.Military => CareerHistoryText29.L("pen_military", "勋官"),
        HonorKind29.MilitaryTitle => CareerHistoryText29.L("pen_general", "将军晋号"),
        _ => CareerHistoryText29.L("pen_gallery", "凌烟殊荣")
    };

    private InputField HonorInput(float y, int limit, bool numeric, string placeholder)
    {
        GameObject box = new GameObject("cn_pen_honor_input", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(InputField));
        box.transform.SetParent(_window.Content, false);
        UiKit.TopLeft(box.transform as RectTransform, 12f, y, Width, 34f);
        Image bg = box.GetComponent<Image>();
        bg.sprite = UiChrome.RecessWell(true);
        bg.type = Image.Type.Sliced;
        var input = box.GetComponent<InputField>();
        input.targetGraphic = bg;
        input.colors = UiPalette.StoneTint();
        input.contentType = numeric ? InputField.ContentType.IntegerNumber : InputField.ContentType.Standard;
        input.characterLimit = limit;
        input.textComponent = TextField(string.Empty, UiPalette.SlabGold);
        input.placeholder = TextField(placeholder, UiPalette.SlabInkFaint);
        return input;

        Text TextField(string text, Color color)
        {
            Text field = UiKit.TextAt(box.transform, text, 14, TextAnchor.MiddleLeft, color,
                8f, 2f, Width - 16f, 30f, UiFontRole.Body);
            field.supportRichText = false;
            field.raycastTarget = false;
            return field;
        }
    }
}
