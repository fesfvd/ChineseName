using Chinese_Name.constants;
using Chinese_Name.utils;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// 出生时固化法理上下文，之后只读已固化的证据。
    ///
    /// 这是「谁归谁的族、继承沿哪条线」的唯一入口：
    ///   - 出生补丁调用 ResolveForBirth；
    ///   - 一岁、成年立族、继承、收族、分宗调用 TryResolveExisting；
    ///   - 旧档没有证据时返回 false，调用方走保守分支，不得重新读文化猜父系/母系。
    ///
    /// 运行时写入 Actor DataS 的 line_mode / line_descent_law / line_clan_law /
    /// line_parent_id / line_evidence_version，并同步写入 LineageLedger 的 contexts；
    /// 死者只保留在账本里，活人两处都有。
    /// </summary>
    internal static class PatriarchalContextResolver
    {
        public static LineageContext ResolveForBirth(Actor pChild, Actor pFather, Actor pMother)
        {
            if (pChild == null || pChild.data == null) return LineageContext.Unknown(-1L);

            bool father_known = HasCulture(pFather);
            bool mother_known = HasCulture(pMother);
            bool child_known = HasCulture(pChild);

            bool father_egalitarian = IsEgalitarian(pFather);
            bool mother_egalitarian = IsEgalitarian(pMother);
            bool father_matriarchal = father_known && KinUtils.IsMatriarchy(pFather.culture);
            bool mother_matriarchal = mother_known && KinUtils.IsMatriarchy(pMother.culture);
            bool child_matriarchal = child_known && KinUtils.IsMatriarchy(pChild.culture);

            LineageLawSet laws = LineageCulturePolicy.Resolve(
                father_known, mother_known, child_known,
                father_egalitarian, mother_egalitarian,
                father_matriarchal, mother_matriarchal, child_matriarchal);

            long line_parent_id = ResolveLineParentId(pFather, pMother, laws.ClanLine);
            if (line_parent_id < 0L) return LineageContext.Unknown(pChild.data.id);

            LineageContext context = new LineageContext(
                pChild.data.id, laws.Gender, laws.Descent, laws.ClanLine,
                line_parent_id, LineageCulturePolicy.EVIDENCE_VERSION);

            Bind(pChild, context);
            return context;
        }

        /// <summary>
        /// 只读已固化证据：先看活人 Actor DataS，再看账本；证据版本高者优先。
        /// 找不到就返回 false，不重新推导。
        /// </summary>
        public static bool TryResolveExisting(Actor pActor, out LineageContext pContext)
        {
            pContext = LineageContext.Unknown(pActor != null && pActor.data != null ? pActor.data.id : -1L);
            if (pActor == null || pActor.data == null) return false;

            LineageContext actor_context;
            bool has_actor_context = TryReadActorContext(pActor, out actor_context);

            LineageContext ledger_context;
            bool has_ledger_context = GenealogyArchive.TryGetContext(pActor.data.id, out ledger_context) &&
                                      ledger_context.Valid;

            if (has_actor_context && has_ledger_context)
            {
                pContext = ledger_context.EvidenceVersion > actor_context.EvidenceVersion
                    ? ledger_context
                    : actor_context;
                return pContext.Valid;
            }

            if (has_actor_context)
            {
                pContext = actor_context;
                return pContext.Valid;
            }

            if (has_ledger_context)
            {
                pContext = ledger_context;
                return pContext.Valid;
            }

            return false;
        }

        /// <summary>写入三个法理轴、实际父/母和证据版本；已有更高版本证据时不降级。</summary>
        public static void Bind(Actor pActor, LineageContext pContext)
        {
            if (pActor == null || pActor.data == null || !pContext.Valid) return;

            LineageContext existing;
            if (TryReadActorContext(pActor, out existing))
            {
                if (existing.EvidenceVersion > pContext.EvidenceVersion) return;

                if (Same(existing, pContext))
                {
                    GenealogyArchive.StoreContext(pContext);
                    return;
                }
            }

            pActor.data.set(DataS.line_mode, (int)pContext.Gender);
            pActor.data.set(DataS.line_descent_law, (int)pContext.Descent);
            pActor.data.set(DataS.line_clan_law, (int)pContext.ClanLine);
            pActor.data.set(DataS.line_parent_id, pContext.LineParentId);
            pActor.data.set(DataS.line_evidence_version, pContext.EvidenceVersion);

            GenealogyArchive.StoreContext(pContext);
        }

        private static bool TryReadActorContext(Actor pActor, out LineageContext pContext)
        {
            pContext = LineageContext.Unknown(pActor != null && pActor.data != null ? pActor.data.id : -1L);
            if (pActor == null || pActor.data == null) return false;

            pActor.data.get(DataS.line_evidence_version, out int version, 0);
            if (version < LineageCulturePolicy.EVIDENCE_VERSION) return false;

            pActor.data.get(DataS.line_mode, out int gender, -1);
            pActor.data.get(DataS.line_descent_law, out int descent, -1);
            pActor.data.get(DataS.line_clan_law, out int clan_line, -1);
            pActor.data.get(DataS.line_parent_id, out long line_parent, -1L);

            if (gender < 0 || gender > 2) return false;
            if (descent < 0 || descent > 2) return false;
            if (clan_line < 0 || clan_line > 2) return false;
            if (line_parent < 0L) return false;

            pContext = new LineageContext(
                pActor.data.id, (GenderLaw)gender, (DescentLaw)descent,
                (ClanLineLaw)clan_line, line_parent, version);
            return pContext.Valid;
        }

        private static bool Same(LineageContext pA, LineageContext pB)
        {
            return pA.ActorId == pB.ActorId &&
                   pA.Gender == pB.Gender &&
                   pA.Descent == pB.Descent &&
                   pA.ClanLine == pB.ClanLine &&
                   pA.LineParentId == pB.LineParentId &&
                   pA.EvidenceVersion == pB.EvidenceVersion;
        }

        private static long ResolveLineParentId(Actor pFather, Actor pMother, ClanLineLaw pClanLine)
        {
            bool father_alive = KinUtils.IsAvailable(pFather);
            bool mother_alive = KinUtils.IsAvailable(pMother);

            if (!father_alive) return mother_alive ? pMother.data.id : -1L;
            if (!mother_alive) return pFather.data.id;

            if (pClanLine == ClanLineLaw.Matriarchal) return pMother.data.id;
            if (pClanLine == ClanLineLaw.Patrilineal) return pFather.data.id;

            // Ranked（精灵）：按法理层级选边，不看父系/母系硬方向。
            bool to_mother = LineageRuleCore.PickLineParent(
                pFather.hasClan(),
                pMother.hasClan(),
                KinUtils.TitleRank(pFather),
                KinUtils.TitleRank(pMother),
                HeirGenderMode.Equal);

            return to_mother ? pMother.data.id : pFather.data.id;
        }

        private static bool HasCulture(Actor pActor)
        {
            return pActor != null && pActor.data != null && pActor.hasCulture() && pActor.culture != null;
        }

        private static bool IsEgalitarian(Actor pActor)
        {
            if (pActor == null || pActor.data == null || pActor.asset == null) return false;
            return LineageRules.EQUAL_SUCCESSION_SPECIES.Contains(pActor.asset.id);
        }
    }
}
