using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using Chinese_Name.utils;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// 宗法门面：生产代码只允许通过这里问礼制问题。
    ///
    /// 分工：
    ///   PatriarchalConstitution 是纯规则，回答「谁该继位/能不能立族」；
    ///   LineageExtinctionSearch 是纯遍历，回答「绝嗣后谁还流着故王的血」；
    ///   PolityStateMachine 是纯状态迁移，回答「法统怎么变」；
    ///   PolityStateStore 只负责把状态读写到 DataS；
    ///   本类负责把游戏对象翻译成纯数据、再把决定写回游戏。
    /// </summary>
    internal static class PatriarchalSystem
    {
        private static readonly PatriarchalConfig Config = PatriarchalConfig.FromRules();

        // 补丁层不许直接读 LineageRules（守门脚本会拦）。需要开关时问门面，
        // 这样配置只有一处来源，将来加难度选项也只改这里。
        internal static int MaxRecruit { get { return Config.MaxRecruit; } }
        internal static bool RoyalChiefIsKing { get { return Config.RoyalChiefIsKing; } }
        internal static bool FindClanOnNewKingdom { get { return Config.FindClanOnNewKingdom; } }
        internal static bool NormalizeSurnameOnClanJoin { get { return Config.NormalizeSurnameOnClanJoin; } }
        internal static bool ShatteredCrownDisabled { get { return Config.DisableShatteredCrown; } }
        internal static int ClanSizeSmall { get { return Config.ClanSizeSmall; } }
        internal static int ClanSizeMedium { get { return Config.ClanSizeMedium; } }
        internal static int ClanSizeLarge { get { return Config.ClanSizeLarge; } }
        internal static int ClanSizeDefault { get { return Config.ClanSizeDefault; } }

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

        /// <summary>
        /// 建国门禁：女性、死者、非文明成员一律不得开国。
        /// 与 DecideFounding 同源，避免门禁和法统状态机各写一套规则。
        /// </summary>
        public static bool CanFoundKingdom(Actor pActor)
        {
            return EvaluateFounding(pActor).Kind == FoundingDecisionKind.Dynastic;
        }

        /// <summary>
        /// 立族门禁：女性不得成为新氏族/小宗始祖。
        /// 归宗、入别支仍允许女性，这里只拦「新建」。
        /// </summary>
        public static bool CanFoundClan(Actor pActor)
        {
            if (pActor == null || pActor.data == null) return false;
            if (pActor.data.sex == ActorSex.Female) return false;
            return pActor.isAlive() && !pActor.isRekt();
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
        // 王位继承（Task 6）
        // ------------------------------------------------------------------

        /// <summary>
        /// 王位选择的唯一入口。返回 false 表示礼制没有给出人，
        /// 调用方必须回退原版，绝不能把继承卡死。
        /// </summary>
        public static bool TrySelectKing(Kingdom pKingdom, Actor pExcludeActor, out Actor pResult)
        {
            pResult = null;
            if (pKingdom == null || pKingdom.data == null) return false;

            Actor previous = ResolvePreviousActor(pKingdom, pExcludeActor);
            long previous_id = previous != null && previous.data != null
                ? previous.data.id
                : ReadLong(pKingdom, DataS.last_king_id);

            // D62：临时摄理者只保住王座，不改变宗祧。锚点仍是上一个合法在位者，
            // 否则「女王在位 → 按她的血亲与城主再挑女王」会无限续期。
            DynasticAnchor anchor = ChooseAnchor(pKingdom);
            if (anchor.IsUsable && anchor.Id != previous_id)
            {
                previous = null;
                previous_id = anchor.Id;
            }

            if (previous_id <= 0L)
            {
                // 旧档/新国没有前任可锚定：只能从皇家氏族里按宗法长幼取，
                // 但这种情况下无法证明法统，Provisional 一律不碰。
                return TryPickSeniorClanMember(pKingdom, out pResult);
            }

            GenderLaw gender;
            DescentLaw descent;
            ResolveLaws(pKingdom, previous, out gender, out descent);

            SeedPrevious(previous_id, previous, pKingdom, anchor);

            long partner = previous != null ? KinUtils.GetPrimaryPartnerId(previous) : -1L;
            if (partner < 0L && anchor.IsUsable) partner = anchor.Partner;
            if (partner < 0L) partner = ReadLong(pKingdom, DataS.last_king_partner);

            List<SuccessionCandidate> candidates =
                CollectCandidates(pKingdom, previous_id, partner, descent);

            if (candidates.Count == 0)
            {
                return TryExtinction(pKingdom, previous, previous_id, gender, descent, out pResult);
            }

            SuccessionRequest request = new SuccessionRequest();
            request.PreviousId = previous_id;
            request.PreviousFatherId = previous != null
                ? KinUtils.GetFatherId(previous)
                : (anchor.IsUsable ? anchor.Father : ReadLong(pKingdom, DataS.last_king_father));
            request.PreviousMotherId = previous != null
                ? KinUtils.GetMotherId(previous)
                : (anchor.IsUsable ? anchor.Mother : ReadLong(pKingdom, DataS.last_king_mother));
            request.PreviousPartnerId = partner;
            request.PreviousGeneration = previous != null && previous.data != null
                ? previous.data.generation
                : (anchor.IsUsable ? anchor.Generation : (int)ReadLong(pKingdom, DataS.last_king_generation));
            request.Gender = gender;
            request.Descent = descent;
            request.Scope = SuccessionScope.Kingship;
            // C21（2026-11-05）：君统只在法度许可的本性别内产生，取消异性承接这一档。
            // 无本性别继承人时交 TryExtinction：绝嗣搜索也只认同性别血亲，
            // 再往下才是城主摄政（临时执政）与国除，见 11.7.3。
            request.AllowOppositeSex = false;
            request.Candidates = candidates;

            SuccessionDecision decision = PatriarchalConstitution.SelectSuccessor(request,
                delegate(long pId) { return GenealogyArchive.Prove(previous_id, pId, descent); });

            if (decision.Kind != SuccessionDecisionKind.Selected || decision.CandidateId <= 0L)
            {
                return TryExtinction(pKingdom, previous, previous_id, gender, descent, out pResult);
            }

            Actor pick = World.world.units.get(decision.CandidateId);
            if (pick == null || pick.data == null)
            {
                return TryExtinction(pKingdom, previous, previous_id, gender, descent, out pResult);
            }

            ApplyBloodHeir(pKingdom, pick, gender);
            pResult = pick;
            return true;
        }

        /// <summary>
        /// getKingFromLeaders 的安全壳：原版按掷骰选城主，礼制要求先找故王血亲或女儿线，
        /// 一个都没有才允许无血缘城主维持国家（临时法统）。
        /// </summary>
        public static bool TrySelectFromLeaders(Kingdom pKingdom, out Actor pResult)
        {
            pResult = null;
            if (pKingdom == null || pKingdom.data == null) return false;

            Actor previous = ResolvePreviousActor(pKingdom, null);
            long previous_id = previous != null && previous.data != null
                ? previous.data.id
                : ReadLong(pKingdom, DataS.last_king_id);

            DynasticAnchor anchor = ChooseAnchor(pKingdom);
            if (anchor.IsUsable && anchor.Id != previous_id)
            {
                previous = null;
                previous_id = anchor.Id;
            }

            if (previous_id <= 0L) return false;

            GenderLaw gender;
            DescentLaw descent;
            ResolveLaws(pKingdom, previous, out gender, out descent);

            return TryExtinction(pKingdom, previous, previous_id, gender, descent, out pResult);
        }

        /// <summary>绝嗣立后：血亲永远高于城主；城主继位只能写入临时法统。</summary>
        public static Actor FindExtinctionHeir(Kingdom pKingdom, Actor pPrevious)
        {
            if (pKingdom == null || pKingdom.data == null) return null;

            Actor previous = ResolvePreviousActor(pKingdom, pPrevious);
            long previous_id = previous != null && previous.data != null
                ? previous.data.id
                : ReadLong(pKingdom, DataS.last_king_id);

            DynasticAnchor anchor = ChooseAnchor(pKingdom);
            if (anchor.IsUsable && anchor.Id != previous_id)
            {
                previous = null;
                previous_id = anchor.Id;
            }

            if (previous_id <= 0L) return null;

            GenderLaw gender;
            DescentLaw descent;
            ResolveLaws(pKingdom, previous, out gender, out descent);

            SeedPrevious(previous_id, previous, pKingdom, anchor);

            Actor pick;
            if (TryExtinction(pKingdom, previous, previous_id, gender, descent, out pick))
            {
                return pick;
            }

            return null;
        }

        private static bool TryExtinction(Kingdom pKingdom, Actor pPrevious, long pPreviousId,
            GenderLaw pGender, DescentLaw pDescent, out Actor pResult)
        {
            pResult = null;

            // 绝嗣遍历会扫全国活人（性能计划 H9/H11），单独计时，与 30ms 预算对照。
            bool provisional;
            Actor pick;
            using (PerfProbe.Measure("Extinction"))
            {
                pick = ExtinctionFinder.Pick(pKingdom, pPrevious, pPreviousId, pGender, pDescent,
                    out provisional);
            }
            if (pick == null || pick.data == null) return false;

            PolityState current = PolityStateStore.Read(pKingdom);
            PolityState next;

            if (provisional)
            {
                next = PolityStateMachine.ApplyCityFallback(current, pick.data.id);
            }
            else
            {
                next = ResolveBloodHeirState(current, pick, pGender);
            }

            PolityStateStore.Write(pKingdom, next);

            if (next.IsDynastic && current.Authority == PolityAuthority.None)
            {
                EnsureDynasticInstitutions(pKingdom, pick);
            }

            pResult = pick;
            return true;
        }

        private static void ApplyBloodHeir(Kingdom pKingdom, Actor pHeir, GenderLaw pGender)
        {
            PolityState current = PolityStateStore.Read(pKingdom);
            PolityState next = ResolveBloodHeirState(current, pHeir, pGender);
            PolityStateStore.Write(pKingdom, next);

            // 只有从「无法统」第一次立朝时才补设皇家氏族；跨代传承由 on_set_king 兜底。
            if (next.IsDynastic && current.Authority == PolityAuthority.None)
            {
                EnsureDynasticInstitutions(pKingdom, pHeir);
            }
        }

        private static PolityState ResolveBloodHeirState(PolityState pCurrent, Actor pHeir,
            GenderLaw pGender)
        {
            bool female = pHeir.data.sex == ActorSex.Female;
            bool same_sex = sex_matches_law(pGender, female);

            if (pCurrent.Authority == PolityAuthority.None)
            {
                return same_sex
                    ? PolityState.Dynastic(-1L)
                    : PolityState.Provisional(pHeir.data.id, -1L);
            }

            if (pCurrent.IsDynastic)
            {
                return same_sex
                    ? PolityStateMachine.ApplyDynasticHeir(pCurrent, pHeir.data.id)
                    : PolityStateMachine.ApplyOppositeSexHeir(pCurrent, pHeir.data.id);
            }

            return PolityStateMachine.ApplyProvisionalHeir(pCurrent, pHeir.data.id, same_sex);
        }

        /// <summary>
        /// 候选池 = 皇家氏族成员 + 本国全部存活血亲。血缘判定一律走 GenealogyArchive，
        /// 族籍只是线索；Unknown/Unrelated 绝不进候选。
        /// </summary>
        private static List<SuccessionCandidate> CollectCandidates(Kingdom pKingdom, long pPreviousId,
            long pPartner, DescentLaw pDescent)
        {
            List<SuccessionCandidate> result = new List<SuccessionCandidate>();
            HashSet<long> seen = new HashSet<long>();

            Clan royal = GetRoyalClan(pKingdom);
            if (royal != null && royal.units != null)
            {
                foreach (Actor member in royal.units)
                {
                    AddCandidate(result, seen, member, pKingdom, pPreviousId, pPartner, pDescent);
                }
            }

            List<Actor> alive = World.world.units.units_only_alive;
            for (int i = 0; i < alive.Count; i++)
            {
                AddCandidate(result, seen, alive[i], pKingdom, pPreviousId, pPartner, pDescent);
            }

            return result;
        }

        private static void AddCandidate(List<SuccessionCandidate> pResult, HashSet<long> pSeen,
            Actor pActor, Kingdom pKingdom, long pPreviousId, long pPartner, DescentLaw pDescent)
        {
            if (pActor == null || pActor.data == null) return;

            long id = pActor.data.id;
            if (id <= 0L || id == pPreviousId) return;
            if (!pSeen.Add(id)) return;
            if (pActor.kingdom != pKingdom) return;

            if (!IsBloodRelative(pPreviousId, id, pDescent))
            {
                // 皇家氏族里的无血缘成员（联姻、收族）不是宗亲，不能继承。
                return;
            }

            bool eligible = pActor.isAlive() && !pActor.isRekt() &&
                            pActor.isUnitFitToRule() && !pActor.isKing();

            pResult.Add(LineageRanker.ToSuccessionCandidate(pActor, pPartner, pDescent, eligible));
        }

        private static bool IsBloodRelative(long pRootId, long pCandidateId, DescentLaw pDescent)
        {
            GenealogyProof proof = GenealogyArchive.Prove(pRootId, pCandidateId, pDescent);
            return proof.Kind == RelationKind.Direct || proof.Kind == RelationKind.Collateral;
        }

        /// <summary>
        /// 没有前任可锚定时只从皇家氏族取最年长者；Provisional 下不碰，避免把临时国家
        /// 误升成王朝。这是旧档兼容路径，正常路径都会先写 last_king_id。
        /// </summary>
        private static bool TryPickSeniorClanMember(Kingdom pKingdom, out Actor pResult)
        {
            pResult = null;

            PolityState current = PolityStateStore.Read(pKingdom);
            if (current.IsProvisional) return false;

            Clan royal = GetRoyalClan(pKingdom);
            if (royal == null || royal.units == null) return false;

            // D62：这条旧档兜底路径过去完全不看法度性别，是「君统不立女」的另一个后门。
            GenderLaw gender;
            DescentLaw descent;
            ResolveLaws(pKingdom, null, out gender, out descent);

            List<Actor> candidates = new List<Actor>();
            foreach (Actor member in royal.units)
            {
                if (member == null || member.data == null) continue;
                if (member.kingdom != pKingdom) continue;
                if (!member.isAlive() || member.isRekt()) continue;
                if (member.isKing()) continue;
                if (!member.isUnitFitToRule()) continue;
                if (!SexMatchesLaw(gender, member.data.sex == ActorSex.Female)) continue;
                candidates.Add(member);
            }

            if (candidates.Count == 0) return false;

            candidates.Sort(delegate(Actor pA, Actor pB)
            {
                if (pA.isAdult() != pB.isAdult()) return pA.isAdult() ? -1 : 1;

                int order_a = KinUtils.GetStoredBirthOrder(pA);
                int order_b = KinUtils.GetStoredBirthOrder(pB);
                if (order_a != order_b) return order_a.CompareTo(order_b);

                return pA.data.id.CompareTo(pB.data.id);
            });

            Actor pick = candidates[0];
            PolityState next = current.IsDynastic
                ? PolityStateMachine.ApplyDynasticHeir(current, pick.data.id)
                : PolityState.Dynastic(-1L);

            PolityStateStore.Write(pKingdom, next);
            pResult = pick;
            return true;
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
        // 宗祧与分宗（Task 8）
        // ------------------------------------------------------------------

        /// <summary>
        /// 宗子选择的唯一入口。皇家氏族的宗子只能是本族国君；普通氏族走宗祧法度
        /// （父子相承、承重孙、侄；同辈堂亲与长辈不承继）。
        /// 返回 false 表示礼制没给出人，调用方必须回退原版 getNextChief——
        /// 绝不能拿「族内最年长」冒充宗子。
        /// </summary>
        public static bool TrySelectClanChief(Clan pClan, Actor pExcludeActor, out Actor pResult)
        {
            pResult = null;
            if (!IsUsableClan(pClan) || pClan.data == null) return false;

            // units 是懒重建的脏缓存：原版 getNextChief 在脏的时候直接返回 null，
            // 这里也不越过它去读一份过期的成员表。
            if (pClan.isDirtyUnits()) return false;

            // 是否皇族由王国的 royal_clan_id 决定，补丁不必自己判。
            Kingdom royal = Config.RoyalChiefIsKing ? KinUtils.FindRoyalKingdom(pClan) : null;
            if (royal != null && royal.data != null)
            {
                Actor king = royal.king;
                if (king != null && king.data != null && !king.isRekt() &&
                    king.hasClan() && king.clan == pClan && pClan.fitToRule(king, royal))
                {
                    pResult = king;
                    return true;
                }

                // 国君不在本族或已不堪任：不另立一个「宗主」出来，
                // 交回原版与王位路径，避免宗祧和君统各挂一个人。
                return false;
            }

            long founder_id = pClan.data.founder_actor_id;
            if (founder_id <= 0L || !GenealogyArchive.ContainsNode(founder_id)) return false;

            Actor previous = pExcludeActor;
            if (previous == null || previous.data == null)
            {
                Actor chief = pClan.getChief();
                if (chief != null && chief.data != null) previous = chief;
            }

            long previous_id = previous != null && previous.data != null
                ? previous.data.id
                : ReadClanLong(pClan, DataS.last_chief_id);

            // 首任宗子没有可锚定的前任：交原版选一次，选完血缘会写进 DataS。
            if (previous_id <= 0L) return false;

            GenderLaw gender;
            DescentLaw descent;
            ResolveClanLaws(pClan, previous, out gender, out descent);

            long partner = previous != null ? KinUtils.GetPrimaryPartnerId(previous) : -1L;
            if (partner < 0L) partner = ReadClanLong(pClan, DataS.last_chief_partner);

            List<SuccessionCandidate> candidates =
                CollectClanCandidates(pClan, previous_id, partner, descent);
            if (candidates.Count == 0) return false;

            SuccessionRequest request = new SuccessionRequest();
            request.RootId = founder_id;
            request.PreviousId = previous_id;
            request.PreviousFatherId = previous != null && previous.data != null
                ? KinUtils.GetFatherId(previous)
                : ReadClanLong(pClan, DataS.last_chief_father);
            request.PreviousMotherId = previous != null && previous.data != null
                ? KinUtils.GetMotherId(previous)
                : ReadClanLong(pClan, DataS.last_chief_mother);
            request.PreviousPartnerId = partner;
            request.PreviousGeneration = previous != null && previous.data != null
                ? previous.data.generation
                : (int)ReadClanLong(pClan, DataS.last_chief_generation);
            request.Gender = gender;
            request.Descent = descent;
            request.Scope = SuccessionScope.ClanHeadship;
            // 宗祧不立女：女子只有在整条合法线都断了才轮到，那已不属于宗祧，
            // 交回原版「族内尊长」摄理，不在这里放宽性别。
            request.AllowOppositeSex = false;
            request.Candidates = candidates;

            SuccessionDecision decision = PatriarchalConstitution.SelectSuccessor(request,
                delegate(long pId) { return GenealogyArchive.Prove(founder_id, pId, descent); });

            if (decision.Kind != SuccessionDecisionKind.Selected || decision.CandidateId <= 0L)
                return false;

            Actor pick = World.world.units.get(decision.CandidateId);
            if (pick == null || pick.data == null) return false;
            if (!pick.hasClan() || pick.clan != pClan) return false;

            pResult = pick;
            return true;
        }

        /// <summary>
        /// 五服别族：族中旁支距始祖满五世，就不再与大宗同宗，另立小宗。
        /// pCandidate 传 null 表示由这里按礼制挑一支（世数更远 → 年龄更长 → 出生序 → id）。
        /// 返回 false 表示这次不分宗（未满五服、在宗子直系、性别/成年不合、或建族失败），
        /// 调用方不得自行迁移成员。
        /// </summary>
        public static bool TrySplitBranch(Clan pClan, Actor pCandidate, out Actor pNewChief)
        {
            pNewChief = null;
            Actor ignored;
            string ignored_reason;
            return TrySplitBranchAt(pClan, pCandidate, 0, out ignored, out ignored_reason);
        }

        /// <summary>
        /// 宗子更替时的分宗入口：每次至多分出 MaxBranchSplitPerChief 支。
        /// 循环与计数都留在门面里，补丁只负责转发。
        /// </summary>
        public static int TrySplitBranches(Clan pClan)
        {
            if (!Config.EnableBranchSplit) return 0;
            if (!IsUsableClan(pClan) || pClan.data == null) return 0;

            int splits = 0;
            string reason = string.Empty;
            while (splits < Config.MaxBranchSplitPerChief)
            {
                Actor new_chief;
                if (!TrySplitBranchAt(pClan, null, splits, out new_chief, out reason)) break;
                splits++;
            }

            // 零分宗是最难自查的静默失败（Q1）：上千人、传了十几代，一支都没分出去，
            // 而界面上只说「没有分宗」。每个氏族只报一次原因，免得每次宗子更替刷一行。
            if (splits == 0) ReportNoSplit(pClan, reason);

            return splits;
        }

        private static readonly HashSet<long> no_split_reported = new HashSet<long>();

        /// <summary>
        /// 零分宗时补一条日志，写明卡在哪一步（始祖缺记录／无合格候选／未满五服…）。
        /// 同一氏族只报一次；只用于排障，不改任何游戏状态。
        /// </summary>
        private static void ReportNoSplit(Clan pClan, string pReason)
        {
            if (pClan == null || !no_split_reported.Add(pClan.getID())) return;

            int members = pClan.units == null ? 0 : pClan.units.Count;
            UnityEngine.Debug.LogWarning("[CN_Lineage] 五服别族未分宗：" +
                (string.IsNullOrEmpty(pReason) ? "未命中任何分宗条件" : pReason) +
                "（族=" + (pClan.data == null ? "?" : pClan.data.name) +
                "，始祖=" + (pClan.data == null ? 0L : pClan.data.founder_actor_id) +
                "，成员=" + members + "）");
        }

        private static bool TrySplitBranchAt(Clan pClan, Actor pCandidate, int pSplitsUsed,
            out Actor pNewChief, out string pReason)
        {
            pNewChief = null;
            pReason = string.Empty;

            if (!Config.EnableBranchSplit)
            {
                pReason = "五服别族已关闭";
                return false;
            }

            if (!IsUsableClan(pClan) || pClan.data == null)
            {
                pReason = "氏族不可用";
                return false;
            }

            long founder_id = pClan.data.founder_actor_id;
            if (founder_id <= 0L)
            {
                pReason = "氏族没有始祖记录";
                return false;
            }

            if (!GenealogyArchive.ContainsNode(founder_id))
            {
                pReason = "始祖不在谱系快照里（旧档常见）";
                return false;
            }

            Actor chief = pClan.getChief();
            GenderLaw gender;
            DescentLaw descent;
            ResolveClanLaws(pClan, chief, out gender, out descent);

            Actor candidate = pCandidate;
            if (candidate == null)
            {
                candidate = FindBranchCandidate(pClan, chief, founder_id, descent, pSplitsUsed);
                if (candidate == null)
                {
                    pReason = "没有满五服的合法男性旁支";
                    return false;
                }
            }

            ClanSplitRequest request;
            if (!BuildSplitRequest(pClan, chief, candidate, founder_id, descent, pSplitsUsed,
                    out request))
            {
                pReason = "候选人不合分宗条件（成年/在族/男性/谱系证明）";
                return false;
            }

            ClanSplitDecision decision = PatriarchalConstitution.DecideClanSplit(request);
            if (decision.Kind != ClanSplitDecisionKind.Split)
            {
                pReason = string.IsNullOrEmpty(decision.Reason) ? "判定不分宗" : decision.Reason;
                return false;
            }

            if (!Split(pClan, candidate, descent, out pNewChief))
            {
                pReason = "建小宗失败";
                return false;
            }

            return true;
        }

        /// <summary>
        /// 候选是否落在宗子直系：本人、宗子的祖先、宗子的后代都算。
        /// 只认谱系证明，不看 Actor.generation。
        /// </summary>
        private static bool IsOnChiefLine(Actor pChief, Actor pCandidate, DescentLaw pDescent)
        {
            if (pChief == null || pChief.data == null) return false;
            if (pCandidate == null || pCandidate.data == null) return false;

            long chief_id = pChief.data.id;
            long candidate_id = pCandidate.data.id;
            if (chief_id == candidate_id) return true;

            // 候选是宗子的长辈（含父、祖）：长辈不迁出去另立小宗。
            if (GenealogyArchive.IsLegalDescendant(candidate_id, chief_id, pDescent)) return true;

            // 候选是宗子的后代：这就是宗子本支，永远留在原族。
            if (GenealogyArchive.IsLegalDescendant(chief_id, candidate_id, pDescent)) return true;

            return false;
        }

        private static bool BuildSplitRequest(Clan pClan, Actor pChief, Actor pCandidate,
            long pFounderId, DescentLaw pDescent, int pSplitsUsed, out ClanSplitRequest pRequest)
        {
            pRequest = null;

            if (pCandidate == null || pCandidate.data == null) return false;
            if (pCandidate.isRekt() || !pCandidate.isAlive()) return false;
            if (!pCandidate.isAdult()) return false;
            if (pCandidate.data.sex != ActorSex.Male) return false;
            if (!pCandidate.hasClan() || pCandidate.clan != pClan) return false;
            if (pChief != null && pChief.data != null && pChief.data.id == pCandidate.data.id)
                return false;

            GenealogyProof proof = GenealogyArchive.Prove(pFounderId, pCandidate.data.id, pDescent);
            if (proof.Kind != RelationKind.Direct || proof.DownDepth < 1) return false;

            ClanSplitRequest request = new ClanSplitRequest();
            request.ChiefId = pChief != null && pChief.data != null ? pChief.data.id : -1L;
            request.FounderId = pFounderId;
            request.CandidateRootId = pCandidate.data.id;
            // 宪法 8.5.1 的世次是 1 基（始祖 = 第一世），谱系证明的 DownDepth 是 0 基：
            // 直接相减会把「满五世」读成「满六世」，一族传十代也分不出宗（Q1）。
            request.GenerationFromFounder = LineageRuleCore.GenerationRank(proof.DownDepth);
            request.Threshold = Config.BranchSplitGeneration;
            request.SplitsUsed = pSplitsUsed;
            request.MaxSplits = Config.MaxBranchSplitPerChief;
            request.CandidateOnChiefLine = IsOnChiefLine(pChief, pCandidate, pDescent);
            request.CandidateRelation = RelationKind.Direct;
            request.CandidateFemale = false;

            pRequest = request;
            return true;
        }

        /// <summary>
        /// 挑一支分出去：世数更远 → 年龄更长 → 出生序更前 → id 更小。
        /// 世数一律取 founder→candidate 的证明深度，不用 Actor.generation。
        /// </summary>
        private static Actor FindBranchCandidate(Clan pClan, Actor pChief, long pFounderId,
            DescentLaw pDescent, int pSplitsUsed)
        {
            List<Actor> members = pClan.units;
            if (members == null) return null;

            Actor best = null;
            int best_depth = -1;
            int best_age = -1;
            int best_order = int.MaxValue;
            long best_id = long.MaxValue;

            for (int i = 0; i < members.Count; i++)
            {
                Actor member = members[i];

                ClanSplitRequest request;
                if (!BuildSplitRequest(pClan, pChief, member, pFounderId, pDescent, pSplitsUsed,
                        out request))
                {
                    continue;
                }

                if (PatriarchalConstitution.DecideClanSplit(request).Kind !=
                    ClanSplitDecisionKind.Split)
                {
                    continue;
                }

                int depth = request.GenerationFromFounder;
                int age = member.getAge();
                int order = KinUtils.GetStoredBirthOrder(member);
                long id = member.data.id;

                bool better = best == null
                    || depth > best_depth
                    || (depth == best_depth && age > best_age)
                    || (depth == best_depth && age == best_age && order < best_order)
                    || (depth == best_depth && age == best_age && order == best_order && id < best_id);

                if (!better) continue;

                best = member;
                best_depth = depth;
                best_age = age;
                best_order = order;
                best_id = id;
            }

            return best;
        }

        /// <summary>
        /// 建小宗。先建族再迁移：建族失败就一个人也不动（宁可这次不分宗）。
        /// </summary>
        private static bool Split(Clan pOrigin, Actor pCandidate, DescentLaw pDescent,
            out Actor pNewChief)
        {
            pNewChief = null;

            Clan founded = World.world.clans.newClan(pCandidate, true);
            if (founded == null || founded.data == null) return false;

            // 宗支关系：新族是原族的小宗，始祖从别子这一代重新起算。
            founded.data.set(DataS.parent_clan_id, pOrigin.getID());
            founded.data.set(DataS.clan_tier, 2);
            founded.data.set(DataS.founder_generation, pCandidate.data.generation);
            pOrigin.data.set(DataS.branch_clan, founded.getID());

            int left = MigrateBranch(pOrigin, founded, pCandidate, pDescent);
            if (left > 0)
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 分宗人数已满，" + left +
                    " 名后代留在原族：" + (pOrigin.data == null ? "?" : pOrigin.data.name));
            }

            KinUtils.RenameAsBranch(founded, pCandidate, pOrigin);

            pNewChief = pCandidate;
            return true;
        }

        /// <summary>
        /// 把别子及其全部合法后代迁进新族：不设「向下四代」截断，只迁当前仍在原族的活人；
        /// 新族满员即停，未迁者留在原族。
        /// </summary>
        private static int MigrateBranch(Clan pOrigin, Clan pFounded, Actor pCandidate,
            DescentLaw pDescent)
        {
            IReadOnlyList<long> descendants =
                GenealogyArchive.LegalDescendants(pCandidate.data.id, pDescent, 0);

            ClanBranchPlanner.Plan plan = ClanBranchPlanner.Build(descendants,
                CountMembers(pFounded), pFounded.getMaxMembers());

            for (int i = 0; i < plan.Move.Count; i++)
            {
                Actor actor = World.world.units.get(plan.Move[i]);
                if (actor == null || actor.data == null) continue;
                if (actor.isRekt() || !actor.isAlive()) continue;
                if (!actor.hasClan() || actor.clan != pOrigin) continue;

                actor.setClan(pFounded);
            }

            return plan.LeftBehind;
        }

        /// <summary>人数上限只算活人；clan.units 是脏缓存，刚建族时不可信。</summary>
        private static int CountMembers(Clan pClan)
        {
            if (pClan == null) return 0;

            List<Actor> alive = World.world.units.units_only_alive;
            int count = 0;
            for (int i = 0; i < alive.Count; i++)
            {
                Actor actor = alive[i];
                if (actor == null || actor.data == null || actor.isRekt()) continue;
                if (actor.clan == pClan) count++;
            }

            return count;
        }

        private static List<SuccessionCandidate> CollectClanCandidates(Clan pClan,
            long pPreviousId, long pPartner, DescentLaw pDescent)
        {
            List<SuccessionCandidate> result = new List<SuccessionCandidate>();
            List<Actor> members = pClan.units;
            if (members == null) return result;

            for (int i = 0; i < members.Count; i++)
            {
                Actor member = members[i];
                if (member == null || member.data == null) continue;
                if (member.data.id == pPreviousId) continue;

                bool eligible = member.isAlive() && !member.isRekt();
                result.Add(LineageRanker.ToSuccessionCandidate(member, pPartner, pDescent,
                    eligible));
            }

            return result;
        }

        /// <summary>族法：宗子出生时的固化上下文优先，旧档再按本族文化 + 始祖种族重算。</summary>
        private static void ResolveClanLaws(Clan pClan, Actor pPrevious, out GenderLaw pGender,
            out DescentLaw pDescent)
        {
            LineageContext context;
            if (pPrevious != null &&
                PatriarchalContextResolver.TryResolveExisting(pPrevious, out context) &&
                context.Valid)
            {
                pGender = context.Gender;
                pDescent = context.Descent;
                return;
            }

            bool matriarchy = pClan != null && KinUtils.IsMatriarchy(pClan.getClanCulture());
            string species = pClan != null && pClan.data != null
                ? pClan.data.original_actor_asset
                : null;

            FromHeirMode(LineageRules.ResolveGenderMode(matriarchy, species), out pGender,
                out pDescent);
        }

        /// <summary>取某人所属法统的承嗣方向（出生固化优先，旧档按王国文化/种族重算）。</summary>
        public static void ResolveLineLaws(Actor pActor, out GenderLaw pGender,
            out DescentLaw pDescent)
        {
            LineageContext context;
            if (pActor != null && PatriarchalContextResolver.TryResolveExisting(pActor,
                    out context) && context.Valid)
            {
                pGender = context.Gender;
                pDescent = context.Descent;
                return;
            }

            bool matriarchy = pActor != null && pActor.hasKingdom() && pActor.kingdom != null &&
                              pActor.kingdom.hasCulture() && pActor.kingdom.culture != null &&
                              KinUtils.IsMatriarchy(pActor.kingdom.culture);
            string species = pActor != null && pActor.asset != null ? pActor.asset.id : null;

            FromHeirMode(LineageRules.ResolveGenderMode(matriarchy, species), out pGender,
                out pDescent);
        }

        private static void FromHeirMode(HeirGenderMode pMode, out GenderLaw pGender,
            out DescentLaw pDescent)
        {
            if (pMode == HeirGenderMode.Equal)
            {
                pGender = GenderLaw.Equal;
                pDescent = DescentLaw.Bilateral;
                return;
            }

            if (pMode == HeirGenderMode.Female)
            {
                pGender = GenderLaw.FemaleOnly;
                pDescent = DescentLaw.Matrilineal;
                return;
            }

            pGender = GenderLaw.MaleOnly;
            pDescent = DescentLaw.Patrilineal;
        }

        private static long ReadClanLong(Clan pClan, string pKey)
        {
            long value = -1L;
            if (pClan == null || pClan.data == null) return value;
            pClan.data.get(pKey, out value, -1L);
            return value;
        }

        // ------------------------------------------------------------------
        // 上下文与小工具
        // ------------------------------------------------------------------

        private static Actor ResolvePreviousActor(Kingdom pKingdom, Actor pExcludeActor)
        {
            if (pExcludeActor != null && pExcludeActor.data != null) return pExcludeActor;
            if (pKingdom.king != null && pKingdom.king.data != null) return pKingdom.king;
            return null;
        }

        /// <summary>
        /// 法度优先取前任出生时固化的上下文；旧档没有证据时，按「种族 > 文化 > 父系」重算，
        /// 且种族绝不能传 null——精灵没有皇家氏族时也要保住平权。
        /// </summary>
        private static void ResolveLaws(Kingdom pKingdom, Actor pPrevious,
            out GenderLaw pGender, out DescentLaw pDescent)
        {
            LineageContext context;
            if (pPrevious != null && PatriarchalContextResolver.TryResolveExisting(pPrevious,
                    out context) && context.Valid)
            {
                pGender = context.Gender;
                pDescent = context.Descent;
                return;
            }

            bool matriarchy = pKingdom.hasCulture() && pKingdom.culture != null &&
                              KinUtils.IsMatriarchy(pKingdom.culture);
            HeirGenderMode mode = LineageRules.ResolveGenderMode(matriarchy, pKingdom.getSpecies());

            if (mode == HeirGenderMode.Equal)
            {
                pGender = GenderLaw.Equal;
                pDescent = DescentLaw.Bilateral;
                return;
            }

            if (mode == HeirGenderMode.Female)
            {
                pGender = GenderLaw.FemaleOnly;
                pDescent = DescentLaw.Matrilineal;
                return;
            }

            pGender = GenderLaw.MaleOnly;
            pDescent = DescentLaw.Patrilineal;
        }

        /// <summary>
        /// 王国当前法度（只取性别方向）。给补丁层的只读入口，避免补丁自己读文化重算一遍。
        /// 证据链与继承判定走同一个 ResolveLaws，不会出现两套法度。
        /// </summary>
        internal static GenderLaw ResolveKingdomGender(Kingdom pKingdom, Actor pPrevious)
        {
            GenderLaw gender;
            DescentLaw descent;
            ResolveLaws(pKingdom, pPrevious, out gender, out descent);
            return gender;
        }

        /// <summary>旧档可能只有 DataS 里的 last_king_*，没有图谱节点；补一个死者占位。</summary>
        /// <summary>
        /// D62：临时法统下返回朝代锚点；非临时法统返回 None，让原路径继续用现任国王。
        /// </summary>
        private static DynasticAnchor ChooseAnchor(Kingdom pKingdom)
        {
            if (pKingdom == null || pKingdom.data == null) return DynasticAnchor.None;
            if (!PolityStateStore.Read(pKingdom).IsProvisional) return DynasticAnchor.None;

            return DynasticAnchor.Choose(true, ReadAnchor(pKingdom, false), ReadAnchor(pKingdom, true));
        }

        private static DynasticAnchor ReadAnchor(Kingdom pKingdom, bool pDynastic)
        {
            if (pDynastic)
            {
                return new DynasticAnchor(
                    ReadLong(pKingdom, DataS.last_dynastic_king),
                    ReadLong(pKingdom, DataS.last_dynastic_father),
                    ReadLong(pKingdom, DataS.last_dynastic_mother),
                    ReadLong(pKingdom, DataS.last_dynastic_partner),
                    (int)ReadLong(pKingdom, DataS.last_dynastic_generation));
            }

            return new DynasticAnchor(
                ReadLong(pKingdom, DataS.last_king_id),
                ReadLong(pKingdom, DataS.last_king_father),
                ReadLong(pKingdom, DataS.last_king_mother),
                ReadLong(pKingdom, DataS.last_king_partner),
                (int)ReadLong(pKingdom, DataS.last_king_generation));
        }

        private static void SeedPrevious(long pPreviousId, Actor pPrevious, Kingdom pKingdom,
            DynasticAnchor pAnchor)
        {
            if (pPreviousId <= 0L || GenealogyArchive.ContainsNode(pPreviousId)) return;

            bool use_anchor = pAnchor.IsUsable && pAnchor.Id == pPreviousId;

            KinNode node = new KinNode();
            node.id = pPreviousId;
            node.alive = false;
            node.birth = KinNode.UNKNOWN_BIRTH;

            if (pPrevious != null && pPrevious.data != null)
            {
                node.father = KinUtils.GetFatherId(pPrevious);
                node.mother = KinUtils.GetMotherId(pPrevious);
                node.generation = pPrevious.data.generation;
                node.female = pPrevious.data.sex == ActorSex.Female;
                node.name = pPrevious.getName();
            }
            else if (use_anchor)
            {
                node.father = pAnchor.Father;
                node.mother = pAnchor.Mother;
                node.generation = pAnchor.Generation;
            }
            else
            {
                node.father = ReadLong(pKingdom, DataS.last_king_father);
                node.mother = ReadLong(pKingdom, DataS.last_king_mother);
                node.generation = (int)ReadLong(pKingdom, DataS.last_king_generation);
            }

            GenealogyArchive.SeedNode(node);
        }

        private static Clan GetRoyalClan(Kingdom pKingdom)
        {
            if (pKingdom == null || pKingdom.data == null) return null;
            if (!pKingdom.data.royal_clan_id.hasValue()) return null;

            Clan clan = World.world.clans.get(pKingdom.data.royal_clan_id);
            return IsUsableClan(clan) ? clan : null;
        }

        private static long ReadLong(Kingdom pKingdom, string pKey)
        {
            long value = -1L;
            if (pKingdom == null || pKingdom.data == null) return value;
            pKingdom.data.get(pKey, out value, -1L);
            return value;
        }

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

        /// <summary>
        /// C21：君统的性别门。绝嗣适配层（ExtinctionFinder）也要用同一条判断，
        /// 否则血亲层会把异性放进候选，等于把 C21 又从后门绕开。
        /// </summary>
        internal static bool SexMatchesLaw(GenderLaw pLaw, bool pFemale)
        {
            return sex_matches_law(pLaw, pFemale);
        }

        private static bool sex_matches_law(GenderLaw pLaw, bool pFemale)
        {
            if (pLaw == GenderLaw.Equal) return true;
            if (pLaw == GenderLaw.FemaleOnly) return pFemale;
            return !pFemale;
        }
    }
}
