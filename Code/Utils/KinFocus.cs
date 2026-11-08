namespace Chinese_Name.utils;

/// <summary>
/// 家谱焦点的跟随规则（纯逻辑，不引用 Unity）。
///
/// 焦点有两个来源：人物面板选中的人，和玩家在家谱里点卡片后钉住的祖先/旁支。
/// 规则只有两条，但写反任何一条都会变成 Q38/Q49 那种「点了卡片下一帧又弹回去」：
///   1. 面板选中项没变，钉住的焦点就一直有效；
///   2. 面板真的换了人，钉子作废，焦点跟随面板。
/// 死者没有活 Actor，但仍然是合法的焦点——这一层完全按 ID 判断。
/// </summary>
public static class KinFocus
{
    /// <summary>面板选中项变化时，钉住的焦点应当解除。</summary>
    public static bool ReleasePin(long pLastSelected, long pSelected)
    {
        return pSelected != pLastSelected;
    }

    /// <summary>
    /// 这一帧应当显示谁：没有面板选中项就保持原焦点；
    /// 钉住的焦点正好是当前焦点且面板没换人 → 保持；其余情况跟随面板选中项。
    /// </summary>
    public static long Resolve(long pLastSelected, long pSelected, long pPinned, long pFocusId)
    {
        if (pSelected < 0L) return pFocusId;
        if (pPinned >= 0L && pPinned == pFocusId && pSelected == pLastSelected) return pPinned;
        return pSelected;
    }
}
