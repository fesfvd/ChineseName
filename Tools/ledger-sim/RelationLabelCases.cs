#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.utils;

namespace LedgerSim;

internal static partial class Program
{
    /// <summary>
    /// D146：关系列只写称谓，不写谱系证据。换族「异姓」、同族无血缘「同族疏属」、
    /// 首任「—」、复辟「复辟」；缺记录「未记录」；称谓缺失「关系失载」。
    /// </summary>
    private static IEnumerable<(string Name, Action<string> Run)> RelationLabelCases()
    {
        yield return ("D146：关系列术语——有称谓就写称谓，不附亲等", RelationLabelPlainTerms);
        yield return ("D146：关系列术语——无血缘写异姓或同族疏属，不写「无共同祖先」", RelationLabelNoKinship);
        yield return ("D146：关系列术语——首任/复辟/补录各有专词", RelationLabelSpecialRows);
    }

    private static void RelationLabelPlainTerms(string folder)
    {
        Equal("长子", ChronicleText.RelationLabel("长子", KinDegree.Direct, true, true, false, false, false),
            "a direct heir keeps the kinship term");
        Equal("堂兄", ChronicleText.RelationLabel("堂兄", KinDegree.Collateral, true, true, false, false, false),
            "a collateral heir keeps the kinship term");
        Equal("兄", ChronicleText.RelationLabel("兄", KinDegree.Sibling, true, true, false, false, false),
            "a sibling heir keeps the kinship term");
        // 旧档「第 2 子」先归一成「次子」，关系列不出现阿拉伯序号写法。
        Equal("次子", ChronicleText.RelationLabel("第 2 子", KinDegree.Direct, true, true, false, false, false),
            "legacy ordinals are normalised before display");
    }

    private static void RelationLabelNoKinship(string folder)
    {
        Equal("异姓", ChronicleText.RelationLabel("无共同祖先", KinDegree.Unrelated, false, true, false, false, false),
            "a different clan is written 异姓, not the evidence phrase");
        Equal("同族疏属", ChronicleText.RelationLabel("无共同祖先", KinDegree.Unrelated, true, true, false, false, false),
            "the same clan without traceable blood is written 同族疏属");
        Equal("异姓", ChronicleText.RelationLabel("无共同祖先", KinDegree.Unrelated, true, true, false, false, true),
            "a dynasty change is 异姓 even when the ledger still says same clan");
    }

    private static void RelationLabelSpecialRows(string folder)
    {
        Equal("未记录", ChronicleText.RelationLabel("无共同祖先", KinDegree.Unrelated, false, false, false, false, false),
            "a back-filled row is 未记录");
        Equal("—", ChronicleText.RelationLabel("", KinDegree.Direct, true, true, true, false, false),
            "the first reign has no predecessor, so no relation");
        Equal("复辟", ChronicleText.RelationLabel("", KinDegree.Direct, true, true, false, true, false),
            "a restoration is 复辟");
        Equal("关系失载", ChronicleText.RelationLabel("", KinDegree.Collateral, true, true, false, false, false),
            "a recorded row with no term says 关系失载 rather than inventing one");
    }
}
#endif
