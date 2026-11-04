using Chinese_Name.constants;
using Chinese_Name.utils;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// 宗法门面：生产代码只允许通过这里问礼制问题。
    ///
    /// 分工：
    ///   PatriarchalConstitution 是纯规则，回答「谁该继位/能不能立族」；
    ///   PolityStateMachine 是纯状态迁移，回答「法统怎么变」；
    ///   PolityStateStore 只负责把状态读写到 DataS；
    ///   本类负责把游戏对象翻译成纯数据、再把决定写回游戏。
    ///
    /// Task 5 只接通开国、法统查询与皇家氏族补设；
    /// 选王、选宗子、绝嗣搜索、分宗属于 Task 6/8，先保留保守的失败返回值，
    /// 让补丁继续走旧路径，避免半成品改变生产行为。
    /// </summary>
    internal static class PatriarchalSystem
    {
        private static readonly PatriarchalConfig Config = PatriarchalConfig.FromRules();

        public static PolityAuthority GetAuthority(Kingdom pKingdom)
        {
            return PolityStateStore.Read(pKingdom).Authority;
        }

        public static bool IsProvisional(Kingdom pKingdom)
        {
            return PolityStateStore.Read(pKingdom).IsProvisional;
        }

        // ------------------------------------------------------------------
        // 开国
        // ------------------------------------------------------------------

        public static FoundingDecision EvaluateFounding(Actor pFounder)
        {
            FoundingRequest request = new FoundingRequest();
            request.ActorId = -1L;
            request.Female = false;
            request.Alive = false;
            request.CivilizationMember = false;
            request.MaleFoundingAllowed = Config.MaleOnlyFounding;

            if (pFounder != null && pFounder.data != null)
            {
                request.ActorId = pFounder.data.id;
                request.Female = pFounder.data.sex == ActorSex.Female;
                request.Alive = pFounder.isAlive() && !pFounder.isRekt();
                request.CivilizationMember = pFounder.isSapient();
            }

            return PatriarchalConstitution.DecideFounding(request);
        }

        public static void ApplyFounding(Kingdom pKingdom, FoundingDecision pDecision)
        {
            if (pKingdom == null || pKingdom.data == null || pDecision == null) return;

            PolityState current = PolityStateStore.Read(pKingdom);

            if (pDecision.Kind == FoundingDecisionKind.Dynastic)
            {
                PolityState next = PolityStateMachine.ApplyDynasticFounding(current,
                    pDecision.FounderId);
                PolityStateStore.Write(pKingdom, next);

                if (next.IsDynastic)
                {
                    Actor founder = pDecision.FounderId > 0L
                        ? World.world.units.get(pDecision.FounderId)
                        : null;
                    EnsureDynasticInstitutions(pKingdom, founder);
                }

                return;
            }

            if (pDecision.Kind == FoundingDecisionKind.Provisional)
            {
                PolityState next = PolityStateMachine.ApplyProvisionalFounding(current,
                    pDecision.ProvisionalHolderId);
                PolityStateStore.Write(pKingdom, next);
                return;
            }

            // Rejected：礼制不允许，保持现状，由调用方回退原版或放弃建国。
        }

        /// <summary>
        /// 王朝建立后补设皇家氏族。必须幂等：已有可用皇家氏族立即返回；
        /// 无首都、太祖已死、或太祖当前不是国王时，只保留 dynasty_founder_id，等下一次调用。
        /// </summary>
        public static void EnsureDynasticInstitutions(Kingdom pKingdom, Actor pFounder)
        {
            if (pKingdom == null || pKingdom.data == null) return;
            if (!PolityStateStore.Read(pKingdom).IsDynastic) return;

            if (HasUsableRoyalClan(pKingdom)) return;
            if (!pKingdom.hasCapital()) return;

            if (pFounder == null || pFounder.data == null) return;
            if (!pFounder.isAlive() || pFounder.isRekt()) return;

            if (pKingdom.king == null || pKingdom.king.data == null) return;
            if (pKingdom.king.data.id != pFounder.data.id) return;
            if (!pFounder.hasClan()) return;

            pKingdom.trySetRoyalClan();
        }

        // ------------------------------------------------------------------
        // 氏族立族
        // ------------------------------------------------------------------

        public static ClanFoundingDecision EvaluateClanFounding(Actor pActor, Clan pOrigin,
            Clan pBranch)
        {
            ClanFoundingRequest request = new ClanFoundingRequest();
            request.ActorId = -1L;
            request.Female = false;
            request.HasOriginClan = IsUsableClan(pOrigin);
            request.OriginFull = IsUsableClan(pOrigin) && pOrigin.isFull();
            request.HasBranchClan = IsUsableClan(pBranch);
            request.BranchFull = IsUsableClan(pBranch) && pBranch.isFull();
            request.EligibleAsFounder = false;

            if (pActor == null || pActor.data == null)
            {
                return PatriarchalConstitution.DecideClanFounding(request);
            }

            request.ActorId = pActor.data.id;
            request.Female = pActor.data.sex == ActorSex.Female;

            GenderLaw gender = GenderLaw.MaleOnly;
            LineageContext context;
            if (PatriarchalContextResolver.TryResolveExisting(pActor, out context))
            {
                gender = context.Gender;
            }

            bool sex_matches = sex_matches_law(gender, request.Female);
            request.EligibleAsFounder = sex_matches && pActor.isAdult() &&
                                        pActor.hasKingdom() && pActor.kingdom != null &&
                                        pActor.kingdom.isCiv();

            return PatriarchalConstitution.DecideClanFounding(request);
        }

        // ------------------------------------------------------------------
        // 以下入口在 Task 6/8 接通；现在保守返回失败，补丁仍走旧路径。
        // ------------------------------------------------------------------

        public static bool TrySelectKing(Kingdom pKingdom, Actor pExcludeActor, out Actor pResult)
        {
            pResult = null;
            return false;
        }

        public static bool TrySelectClanChief(Clan pClan, bool pRoyalClan, Actor pExcludeActor,
            out Actor pResult)
        {
            pResult = null;
            return false;
        }

        public static Actor FindExtinctionHeir(Kingdom pKingdom, Actor pPrevious)
        {
            return null;
        }

        public static bool TrySplitBranch(Clan pClan, Actor pCandidate, out Actor pNewChief)
        {
            pNewChief = null;
            return false;
        }

        // ------------------------------------------------------------------
        // 小工具
        // ------------------------------------------------------------------

        private static bool HasUsableRoyalClan(Kingdom pKingdom)
        {
            if (!pKingdom.data.royal_clan_id.hasValue()) return false;

            Clan clan = World.world.clans.get(pKingdom.data.royal_clan_id);
            return clan != null && !clan.isRekt();
        }

        private static bool IsUsableClan(Clan pClan)
        {
            return pClan != null && !pClan.isRekt();
        }

        private static bool sex_matches_law(GenderLaw pLaw, bool pFemale)
        {
            if (pLaw == GenderLaw.Equal) return true;
            if (pLaw == GenderLaw.FemaleOnly) return pFemale;
            return !pFemale;
        }
    }
}
