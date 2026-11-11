namespace Chinese_Name.debug
{
    /// <summary>
    /// 一条原版 plot 的账本写法：标签给谥法与统计用，成文句进本纪。
    ///
    /// 以前标签在 ReignTag 的 switch、文本在 PersonalChroniclePatch.PlotText，
    /// 两张表各写一份 plot id：新增或改名时漏改一处，事件会被静默丢弃（有标签却无文本）。
    /// 现在合成一张表，两件事在同一个条目里，不可能不同步。
    /// </summary>
    internal sealed class PlotEntry
    {
        /// <summary>原版 plot id。</summary>
        internal string Id;

        /// <summary>账本标签位（<see cref="ReignTag"/>）。</summary>
        internal int Tag;

        /// <summary>带目标的句子，"{0}" 为目标城/国/人名；为空表示这件事没有目标。</summary>
        internal string WithTarget;

        /// <summary>没有目标时的简句。</summary>
        internal string WithoutTarget;

        /// <summary>按目标出句；两种情况都空则返回空串，调用方据此不记这条。</summary>
        internal string Build(string pTarget)
        {
            if (!string.IsNullOrEmpty(pTarget) && !string.IsNullOrEmpty(WithTarget))
                return WithTarget.Replace("{0}", pTarget);
            return WithoutTarget ?? string.Empty;
        }
    }

    /// <summary>原版 plot → 标签与成文句的唯一表。</summary>
    internal static class PlotCatalog
    {
        private static readonly PlotEntry[] Entries =
        {
            E("new_war", ReignTag.NewWar, "王兴兵伐{0}。", "王兴兵。"),
            E("alliance_create", ReignTag.AllianceCreate, "王与{0}结盟。", "王结盟。"),
            E("alliance_join", ReignTag.AllianceJoin, "王与{0}合盟。", "王合盟。"),
            E("alliance_destroy", ReignTag.AllianceDestroy, "王与{0}绝盟。", "王绝盟。"),
            E("attacker_stop_war", ReignTag.StopWar, "王与{0}罢兵。", "王罢兵。"),
            E("new_language", ReignTag.NewLanguage, null, "王制新语。"),
            E("new_religion", ReignTag.NewReligion, null, "王立新教。"),
            E("new_culture", ReignTag.NewCulture, null, "王开新俗。"),
            E("clan_ascension", ReignTag.ClanAscension, null, "王行升族之礼。"),
            E("cause_rebellion", ReignTag.CauseRebellion, "王构乱于{0}。", "王构乱。"),

            // 破坏仪轨：召灾、召军。
            E("summon_meteor_rain", ReignTag.DestructiveRite, "王召陨星于{0}。", "王召陨星。"),
            E("summon_earthquake", ReignTag.DestructiveRite, "王召地震于{0}。", "王召地震。"),
            E("summon_thunderstorm", ReignTag.DestructiveRite, "王召雷暴于{0}。", "王召雷暴。"),
            E("summon_stormfront", ReignTag.DestructiveRite, "王召风暴于{0}。", "王召风暴。"),
            E("summon_hellstorm", ReignTag.DestructiveRite, "王召狱火于{0}。", "王召狱火。"),
            E("summon_demons", ReignTag.DestructiveRite, "王召魔军于{0}。", "王召魔军。"),
            E("summon_skeletons", ReignTag.DestructiveRite, "王召骸军于{0}。", "王召骸军。"),
            E("summon_living_plants", ReignTag.DestructiveRite, "王化草木为兵于{0}。", "王化草木为兵。"),
            E("big_cast_slowness", ReignTag.DestructiveRite, "王施迟滞于{0}。", "王施迟滞。"),

            E("big_cast_madness", ReignTag.MadnessRite, "王施狂乱于{0}。", "王施狂乱。"),

            // 宽仁仪轨：无目标。
            E("big_cast_coffee", ReignTag.MercifulRite, null, "王施咖啡之惠。"),
            E("big_cast_bubble_shield", ReignTag.MercifulRite, null, "王施护盾于军。"),
            E("summon_angles", ReignTag.MercifulRite, "王召天使于{0}。", "王召天使。"),
        };

        private static PlotEntry E(string pId, int pTag, string pWithTarget, string pWithoutTarget)
        {
            return new PlotEntry { Id = pId, Tag = pTag, WithTarget = pWithTarget, WithoutTarget = pWithoutTarget };
        }

        /// <summary>找不到返回 null；不在表里的 plot 等价于「不入账」。</summary>
        internal static PlotEntry Find(string pId)
        {
            if (string.IsNullOrEmpty(pId)) return null;
            for (int i = 0; i < Entries.Length; i++)
                if (string.Equals(Entries[i].Id, pId, System.StringComparison.Ordinal)) return Entries[i];
            return null;
        }
    }
}
