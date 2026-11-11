namespace Chinese_Name.constants
{
    /// <summary>
    /// 摄理类型：<see cref="DataS.regent_kind"/> 的取值。
    ///
    /// 写入在 <c>SuccessionEffects.ApplyRegentRecord</c>，判定在 <c>RebellionPlanner.ShouldRise</c>。
    /// 两处必须引用同一份常量——写成裸字符串时，任一处改拼法都会让「幼主期强藩举兵」静默失效，
    /// 而编译与推演都不会报错。
    /// </summary>
    internal static class RegentKinds
    {
        /// <summary>母后辅政。</summary>
        internal const string Mother = "Mother";

        /// <summary>宗子或族老辅政。</summary>
        internal const string ClanElder = "ClanElder";

        /// <summary>只记录、不执政的顾命。</summary>
        internal const string RecordedCounsel = "RecordedCounsel";

        /// <summary>没有摄理（成年君主或无人可托）。</summary>
        internal const string None = "";
    }
}
