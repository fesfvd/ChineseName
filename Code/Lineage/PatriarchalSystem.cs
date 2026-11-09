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
        // P3 继承内核接管（宪法 11.9–11.11）
        // ------------------------------------------------------------------

        /// <summary>P3 总开关：true 走 SuccessionKernel + SuccessionEffects，false 走旧补丁路径。</summary>
        internal static bool KernelTakeover { get { return Config.KernelTakeover; } }

        /// <summary>
        /// 无王流程的统一入口（KingdomBehCheckKing.execute 的 prefix 转发到这里）。
        /// 组装请求 → 内核决定 → SuccessionEffects 提交。
        ///
        /// 只有入参缺失（Kingdom / data 为 null）才返回 false，其余一律返回 true，调用方必须拦下原版。
        /// 内核异常也不放行原版：原版基线在无王时并不安全——它会走 checkKingdomChaos，
        /// 对每个非首都活城主城无条件 makeOwnKingdom（不经宪法 11.11 的骰门，也不经 11.9 的
        /// 领主/择贤阶梯），等于绕过内核直接裂国。异常时改为 BlockPendingRetry 年节流：
        /// 本轮保持原状、来年再试，既不会一个坏档永久锁死，也不会在没有决定时裂国。
        /// 没有前任锚点的旧档同样不回退：改由内核按「无血亲 → 领主 → 择贤 → Pending」处理，
        /// 既不伪造血统，也不销毁王国（方案 8.1）。
        /// </summary>
        public static bool CheckKinglessKingdom(Kingdom pKingdom)
        {
            if (pKingdom == null || pKingdom.data == null) return false;

            // Pending 年度节流：同一游戏年内不重复跑候选池，等出生/成年/死亡/城主事件
            // 或每游戏年兜底解除。仍返回 true 拦下原版，王国保持原状。
            if (IsPendingRetryBlocked(pKingdom)) return true;

            try
            {
                // 原版 execute 末尾会把已灭绝的皇家氏族清成 -1；prefix 跳过原方法，
                // 这里补做同一件事。必须在立君之前，否则会抹掉 Effects 刚写的新皇家氏族。
                ClearDeadRoyalClan(pKingdom);

                KingdomSuccessionRequest request;
                long previous_id;
                bool fresh_roll;
                if (!TryBuildKingdomRequest(pKingdom, null, false, out request, out previous_id,
                        out fresh_roll))
                {
                    return false;
                }

                KingdomDecision decision = SuccessionKernel.SelectKing(request);

                if (fresh_roll)
                {
                    // 本轮已掷（命中与否）：记下前任，立君成功后由 Effects 清回 -1。
                    pKingdom.data.set(DataS.schism_rolled_for, previous_id);
                }

                SuccessionEffects.Commit(pKingdom, request, decision);
                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 继承内核执行失败（" + pKingdom.name + "）：" + e);

                // 绝不把无王交给原版基线：原版 KingdomBehCheckKing.execute 在皇家氏族拿不到人时
                // 会走 checkKingdomChaos，对每个非首都活城主城无条件 makeOwnKingdom（裂国），
                // 既不经 11.11 的骰门，也不经 11.9 的领主/择贤阶梯。宁可本轮保持原状。
                // BlockPendingRetry 只封本游戏年（OnGameYear 会清），不会永久锁死。
                BlockPendingRetry(pKingdom);
                return true;
            }
        }

        /// <summary>
        /// 只读预览：给 SuccessionTool 适配器与 UI 的「下一任继承人」。
        /// 不写法统、不掷群雄、不记一生一次——只有 execute 接管里的 Commit 才有副作用。
        /// </summary>
        public static bool TryPreviewKing(Kingdom pKingdom, Actor pExcludeActor, out Actor pResult)
        {
            pResult = null;
            if (pKingdom == null || pKingdom.data == null) return false;

            KingdomSuccessionRequest request;
            long previous_id;
            bool ignored;
            if (!TryBuildKingdomRequest(pKingdom, pExcludeActor, true, out request, out previous_id,
                    out ignored))
            {
                return false;
            }

            KingdomDecision decision = SuccessionKernel.SelectKing(request);
            if (decision.Outcome != KingdomOutcome.Heir || decision.KingId <= 0L) return false;

            Actor pick = World.world.units.get(decision.KingId);
            if (pick == null || pick.data == null) return false;

            pResult = pick;
            return true;
        }

        /// <summary>
        /// setKing 闸门（方案 8.3）：只放行事务内的立君、读档恢复与开国；
        /// 其余调用一律按礼制审查——法度性别不合或已即位过的人，写入被拒，
        /// 王位继续空悬，等 execute 的下一轮接管。
        /// </summary>
        public static bool AllowSetKing(Kingdom pKingdom, Actor pActor, bool pFromLoad)
        {
            if (pKingdom == null || pKingdom.data == null) return true;
            if (pActor == null || pActor.data == null) return true;
            if (pFromLoad) return true;
            if (SuccessionEffects.InTransaction(pKingdom, pActor)) return true;

            // 开国（新王国第一任）由 KingdomFoundingPatch 的六处入口把守，这里放行。
            if (pKingdom.data.total_kings == 0) return true;

            bool female = pActor.data.sex == ActorSex.Female;
            GenderLaw law = ResolveKingdomGender(pKingdom, pActor);

            if (!SexMatchesLaw(law, female))
            {
                UnityEngine.Debug.Log("[CN_Lineage] 未经审查的即位已阻止（性别不合礼法 " + law +
                    "）：" + pActor.getName() + " → " + pKingdom.name + "，王位空悬等内核重选。");
                return false;
            }

            if (SuccessionEffects.HasReigned(pKingdom, pActor.data.id))
            {
                UnityEngine.Debug.Log("[CN_Lineage] 未经审查的即位已阻止（一生一次）：" +
                    pActor.getName() + " → " + pKingdom.name + "，王位空悬等内核重选。");
                return false;
            }

            return true;
        }

        /// <summary>
        /// 组装王位继承请求：锚定前任（临时法统走宗祧锚点，D62 口径不变）、
        /// 固化法度、收血亲/领主/择贤三个候选池、群雄逐鹿一次门。
        /// pPreview 时绝不掷骰、不落标记。
        /// </summary>
        private static bool TryBuildKingdomRequest(Kingdom pKingdom, Actor pExcludeActor, bool pPreview,
            out KingdomSuccessionRequest pRequest, out long pPreviousId, out bool pFreshRoll)
        {
            pRequest = null;
            pPreviousId = -1L;
            pFreshRoll = false;

            Actor previous = pExcludeActor;
            if (previous == null || previous.data == null)
            {
                previous = pKingdom.king != null && pKingdom.king.data != null ? pKingdom.king : null;
            }

            long previous_id = previous != null && previous.data != null
                ? previous.data.id
                : ReadLong(pKingdom, DataS.last_king_id);

            // D62：临时法统（旧档遗留）从宗祧锚点起算，不顺着摄理者的血亲续。
            DynasticAnchor anchor = ChooseAnchor(pKingdom);
            if (anchor.IsUsable && anchor.Id != previous_id)
            {
                previous = null;
                previous_id = anchor.Id;
            }

            // 没有前任锚点 = 旧档/残档，不伪造血统（宪法：Unknown 不补亲缘）。
            // 但要继续组装请求：内核会按 11.9 的改朝阶梯（领主 → 择贤 → Pending）处置，
            // 绝不把无王流程交回原版。
            if (previous_id > 0L)
            {
                // 旧档的现任国王可能是模组安装前即位的，没有 last_king_* 快照。
                // 不在这里补写，Pending 清空 king 引用后下一 tick 就再也找不到前任锚点。
                if (!pPreview) PersistPreviousSnapshot(pKingdom, previous_id, previous);
                SeedPrevious(previous_id, previous, pKingdom, anchor);
            }

            GenderLaw gender;
            DescentLaw descent;
            ResolveLaws(pKingdom, previous, out gender, out descent);

            long partner = previous != null ? KinUtils.GetPrimaryPartnerId(previous) : -1L;
            if (partner < 0L && anchor.IsUsable) partner = anchor.Partner;
            if (partner < 0L) partner = ReadLong(pKingdom, DataS.last_king_partner);

            KingdomSuccessionRequest request = new KingdomSuccessionRequest();
            request.PreviousId = previous_id;
            request.PrimaryPartnerId = partner;
            request.PreviousGeneration = previous != null && previous.data != null
                ? previous.data.generation
                : (anchor.IsUsable ? anchor.Generation : (int)ReadLong(pKingdom, DataS.last_king_generation));
            request.Gender = gender;
            request.Descent = descent;
            request.Polity = PolityStateStore.Read(pKingdom);
            request.Candidates = previous_id > 0L
                ? CollectKingdomCandidates(pKingdom, previous_id, partner, descent)
                : new List<KingdomCandidate>();

            // 即位流水只解析一次：候选池里逐人读字符串会把 O(单位数) 放大成
            // O(单位数 × 历代国王数)，Pending 每 tick 重试时尤其明显。
            List<long> reigned = ReignedIds.Parse(ReadReignedRaw(pKingdom));
            request.Lords = CollectLords(pKingdom, reigned);
            request.Sages = CollectSages(pKingdom, reigned);
            request.ReignedIds = reigned;
            request.CityCount = pKingdom.countCities();
            request.NonCapitalCitiesWithLeader = CountNonCapitalLeaders(pKingdom);

            // 群雄逐鹿一次门：本轮已为同一前任掷过就不再掷（含读档后，保证同一份历史）。
            // 没有前任时不掷：既没有「本轮」的键，也不能让每 tick 重试变成反复开奖。
            long rolled_for = ReadLong(pKingdom, DataS.schism_rolled_for);
            if (pPreview || previous_id <= 0L || rolled_for == previous_id)
            {
                // 已为同一前任掷过（或根本没有可掷的轮次）：按「不命中」交给领主/择贤/Pending。
                // 这里不能再调 Randy.randomFloat——白掷会扰动全局随机流，而本轮结论用不到这个值。
                request.SchismRoll = 1f;
            }
            else
            {
                request.SchismRoll = SchismGate.EffectiveRoll(rolled_for, previous_id,
                    Randy.randomFloat(0f, 1f));
                pFreshRoll = true;
            }

            pRequest = request;
            pPreviousId = previous_id;
            return true;
        }

        /// <summary>
        /// 血亲候选池 = 本国全部活人，血缘只认 GenealogyArchive 的合法单线证明；
        /// Unknown/Unrelated 不进池。嫡庶、房秩、档位全部由内核算，这里只给事实。
        ///
        /// 不再叠加 Clan.units：那是脏缓存（Q1 分宗 0 次的根因），而且它收录的人
        /// 本来就在「本国活人」里，叠加只会多跑一遍证明。
        /// </summary>
        private static List<KingdomCandidate> CollectKingdomCandidates(Kingdom pKingdom,
            long pPreviousId, long pPartner, DescentLaw pDescent)
        {
            List<KingdomCandidate> result = new List<KingdomCandidate>();
            HashSet<long> seen = new HashSet<long>();

            List<Actor> alive = World.world.units.units_only_alive;
            for (int i = 0; i < alive.Count; i++)
            {
                AddKingdomCandidate(result, seen, alive[i], pKingdom, pPreviousId, pPartner,
                    pDescent);
            }

            return result;
        }

        private static void AddKingdomCandidate(List<KingdomCandidate> pResult, HashSet<long> pSeen,
            Actor pActor, Kingdom pKingdom, long pPreviousId, long pPartner, DescentLaw pDescent)
        {
            if (pActor == null || pActor.data == null) return;

            long id = pActor.data.id;
            if (id <= 0L || id == pPreviousId) return;
            if (!pSeen.Add(id)) return;
            if (pActor.kingdom != pKingdom) return;

            GenealogyProof proof = GenealogyArchive.Prove(pPreviousId, id, pDescent);
            if (proof.Kind != RelationKind.Direct && proof.Kind != RelationKind.Collateral) return;

            bool alive_ok = pActor.isAlive() && !pActor.isRekt();

            KingdomCandidate candidate = new KingdomCandidate();
            candidate.Id = id;
            candidate.Generation = pActor.data.generation;
            candidate.Female = pActor.data.sex == ActorSex.Female;
            candidate.Adult = pActor.isAdult();
            candidate.Alive = alive_ok;
            candidate.Eligible = alive_ok && pActor.isUnitFitToRule() && !pActor.isKing();
            candidate.InKingdom = true;
            candidate.Proof = proof;
            FillPathFacts(candidate, pActor, pPreviousId, pDescent, pPartner);

            pResult.Add(candidate);
        }

        /// <summary>证明路径上的事实：与 Proof.Path 等长的嫡庶/出生序数组 + 本人两键。</summary>
        private sealed class PathFacts
        {
            public int[] Consorts;
            public int[] Orders;
            public int ConsortClass;
            public int BirthOrder;
        }

        /// <summary>
        /// 填证明路径上每一层的嫡庶与出生序（内核房秩/旁支序的数据来源）。
        /// 本人那层：另一亲长 == 前任 primary_partner 才算嫡；更深的祖先层伴侣不可考
        /// （KinNode 不存 partner），按 0 交内核跳过，不猜。
        /// </summary>
        private static PathFacts BuildPathFacts(GenealogyProof pProof, Actor pActor,
            long pPreviousId, DescentLaw pDescent, long pPartner)
        {
            long[] path = pProof.Path;
            int length = path.Length;
            PathFacts facts = new PathFacts();
            facts.Consorts = new int[length];
            facts.Orders = new int[length];

            for (int i = 1; i < length; i++)
            {
                long parent_id = path[i - 1];
                long node_id = path[i];

                int order;
                if (GenealogyArchive.Index.TryGetBirthOrder(parent_id, pDescent, node_id, out order))
                {
                    facts.Orders[i] = order;
                }

                // 嫡庶只对「前任的亲生子女」可判：父/母是前任，另一亲长等于前任正妻。
                // 更深的祖先层没有伴侣证据（KinNode 不存 partner），保持 0 交内核跳过；
                // 绝不能拿「候选人的另一个亲长」去和「前任的正妻」比，那是两代人。
                if (i == length - 1 && parent_id == pPreviousId && pPartner > 0L &&
                    GenealogyArchive.TryGetNode(node_id, out KinNode node))
                {
                    long other = node.father == parent_id ? node.mother
                        : (node.mother == parent_id ? node.father : -1L);
                    if (other > 0L) facts.Consorts[i] = other == pPartner ? 1 : 2;
                }
            }

            facts.ConsortClass = facts.Consorts[length - 1];
            facts.BirthOrder = facts.Orders[length - 1];
            if (facts.BirthOrder <= 0 && pActor != null)
            {
                facts.BirthOrder = KinUtils.GetStoredBirthOrder(pActor);
            }

            return facts;
        }

        /// <summary>旧档宗子占位：只补身份与父母快照，不猜姓名、不猜性别。</summary>
        private static void SeedClanChief(long pChiefId, Actor pChief, Clan pClan)
        {
            if (pChiefId <= 0L || GenealogyArchive.ContainsNode(pChiefId)) return;

            KinNode node = new KinNode();
            node.id = pChiefId;
            node.alive = false;
            node.birth = KinNode.UNKNOWN_BIRTH;

            if (pChief != null && pChief.data != null)
            {
                node.father = KinUtils.GetFatherId(pChief);
                node.mother = KinUtils.GetMotherId(pChief);
                node.generation = pChief.data.generation;
                node.female = pChief.data.sex == ActorSex.Female;
                node.name = pChief.getName();
            }
            else
            {
                node.father = ReadClanLong(pClan, DataS.last_chief_father);
                node.mother = ReadClanLong(pClan, DataS.last_chief_mother);
                node.generation = (int)ReadClanLong(pClan, DataS.last_chief_generation);
            }

            GenealogyArchive.SeedNode(node);
        }

        private sealed class ActingPick
        {
            public long Id;
            public int Distance;
            public int BirthOrder;
            public bool Adult;
            public bool FounderProof;
        }

        /// <summary>
        /// 摄理候选（宪法 6.4.1）：必须是 Direct/Collateral 证明，性别按族法。
        /// 先找相对前任宗子的近亲；前任一支确实断绝时，再收本族始祖名下的其他可证宗亲。
        /// 这样「大宗绝嗣但有足够男丁」不会年年只能让原版挑女性尊长。
        /// </summary>
        private static List<long> CollectActingCandidates(Clan pClan, long pPreviousId,
            long pFounderId, GenderLaw pGender, DescentLaw pDescent)
        {
            List<ActingPick> picks = new List<ActingPick>();
            List<Actor> members = CollectClanMembers(pClan);

            for (int i = 0; i < members.Count; i++)
            {
                Actor member = members[i];
                if (member == null || member.data == null) continue;
                if (member.data.id == pPreviousId) continue;
                if (!member.isAlive() || member.isRekt()) continue;
                if (!SuccessionKernel.SexAllowed(member.data.sex == ActorSex.Female, pGender))
                    continue;

                GenealogyProof proof = GenealogyArchive.Prove(pPreviousId, member.data.id, pDescent);
                bool founder_proof = false;

                if (proof.Kind != RelationKind.Direct && proof.Kind != RelationKind.Collateral)
                {
                    if (pFounderId <= 0L) continue;
                    proof = GenealogyArchive.Prove(pFounderId, member.data.id, pDescent);
                    founder_proof = true;
                    if (proof.Kind != RelationKind.Direct &&
                        proof.Kind != RelationKind.Collateral) continue;
                }

                ActingPick pick = new ActingPick();
                pick.Id = member.data.id;
                pick.Distance = proof.UpDepth + proof.DownDepth;
                pick.BirthOrder = KinUtils.GetStoredBirthOrder(member);
                pick.Adult = member.isAdult();
                pick.FounderProof = founder_proof;
                picks.Add(pick);
            }

            picks.Sort(delegate(ActingPick pA, ActingPick pB)
            {
                // 前任近亲优先于始祖名下的远支；再比距离、出生序、成人、id。
                if (pA.FounderProof != pB.FounderProof) return pA.FounderProof ? 1 : -1;
                if (pA.Distance != pB.Distance) return pA.Distance.CompareTo(pB.Distance);
                if (pA.BirthOrder != pB.BirthOrder)
                {
                    if (pA.BirthOrder <= 0) return 1;
                    if (pB.BirthOrder <= 0) return -1;
                    return pA.BirthOrder.CompareTo(pB.BirthOrder);
                }
                if (pA.Adult != pB.Adult) return pA.Adult ? -1 : 1;
                return pA.Id.CompareTo(pB.Id);
            });

            List<long> result = new List<long>(picks.Count);
            for (int i = 0; i < picks.Count; i++) result.Add(picks[i].Id);
            return result;
        }

        private static void FillPathFacts(KingdomCandidate pCandidate, Actor pActor,
            long pPreviousId, DescentLaw pDescent, long pPartner)
        {
            PathFacts facts = BuildPathFacts(pCandidate.Proof, pActor, pPreviousId, pDescent,
                pPartner);
            pCandidate.PathConsort = facts.Consorts;
            pCandidate.PathBirthOrder = facts.Orders;
            pCandidate.ConsortClass = facts.ConsortClass;
            pCandidate.BirthOrder = facts.BirthOrder;
        }

        /// <summary>
        /// 宗祧候选池：本族活人，证明相对前任（不是相对始祖）——
        /// 宗祧只认「相对前任的纵向关系」，祖孙三代的房秩由路径数组给内核。
        /// </summary>
        private static List<ChiefCandidate> CollectClanChiefCandidates(Clan pClan,
            long pPreviousId, long pPartner, DescentLaw pDescent)
        {
            List<ChiefCandidate> result = new List<ChiefCandidate>();
            List<Actor> members = CollectClanMembers(pClan);

            for (int i = 0; i < members.Count; i++)
            {
                Actor member = members[i];
                if (member == null || member.data == null) continue;
                if (member.data.id == pPreviousId) continue;
                if (!member.isAlive() || member.isRekt()) continue;

                GenealogyProof proof = GenealogyArchive.Prove(pPreviousId, member.data.id, pDescent);
                if (proof.Kind != RelationKind.Direct && proof.Kind != RelationKind.Collateral)
                    continue;

                PathFacts facts = BuildPathFacts(proof, member, pPreviousId, pDescent, pPartner);

                ChiefCandidate candidate = new ChiefCandidate();
                candidate.Id = member.data.id;
                candidate.BirthOrder = facts.BirthOrder;
                candidate.Female = member.data.sex == ActorSex.Female;
                candidate.Adult = member.isAdult();
                candidate.Alive = true;
                candidate.InClan = true;
                candidate.ConsortClass = facts.ConsortClass;
                candidate.Proof = proof;
                candidate.PathConsort = facts.Consorts;
                candidate.PathBirthOrder = facts.Orders;
                result.Add(candidate);
            }

            return result;
        }

        /// <summary>领主候选 = 本国各城现任城主（一人至多领一城，排序键退化为 id）。</summary>
        private static List<LordCandidate> CollectLords(Kingdom pKingdom, IReadOnlyList<long> pReigned)
        {
            List<LordCandidate> lords = new List<LordCandidate>();

            foreach (City city in pKingdom.getCities())
            {
                if (city == null || !city.hasLeader()) continue;

                Actor leader = city.leader;
                if (leader == null || leader.data == null) continue;
                if (!leader.isAlive() || leader.isRekt()) continue;
                if (leader.kingdom != pKingdom) continue;

                LordCandidate lord = new LordCandidate();
                lord.Id = leader.data.id;
                lord.CityCount = 1;
                lord.Female = leader.data.sex == ActorSex.Female;
                lord.Adult = leader.isAdult();
                lord.Alive = true;
                lord.Reigned = ContainsId(pReigned, lord.Id);
                lords.Add(lord);
            }

            return lords;
        }

        /// <summary>
        /// 择贤候选 = 本国存活成年文明成员。四维一律取 Actor.stats 原值，
        /// 公式与平票次序在内核里（宪法 11.10.2/11.10.3）。
        /// </summary>
        private static List<SageCandidate> CollectSages(Kingdom pKingdom, IReadOnlyList<long> pReigned)
        {
            List<SageCandidate> sages = new List<SageCandidate>();

            List<Actor> alive = World.world.units.units_only_alive;
            for (int i = 0; i < alive.Count; i++)
            {
                Actor actor = alive[i];
                if (actor == null || actor.data == null) continue;
                if (actor.kingdom != pKingdom) continue;
                if (!actor.isAlive() || actor.isRekt()) continue;
                if (!actor.isAdult() || !actor.isSapient()) continue;

                SageCandidate sage = new SageCandidate();
                sage.Id = actor.data.id;
                sage.Warfare = actor.warfare;
                sage.Stewardship = actor.stewardship;
                sage.Diplomacy = actor.diplomacy;
                sage.Intelligence = actor.intelligence;
                sage.Age = (int)actor.getAge();
                sage.Female = actor.data.sex == ActorSex.Female;
                sage.Adult = true;
                sage.Alive = true;
                sage.InKingdom = true;
                sage.Reigned = ContainsId(pReigned, sage.Id);
                sages.Add(sage);
            }

            return sages;
        }

        private static bool ContainsId(IReadOnlyList<long> pIds, long pId)
        {
            if (pIds == null) return false;
            for (int i = 0; i < pIds.Count; i++)
            {
                if (pIds[i] == pId) return true;
            }
            return false;
        }

        private static int CountNonCapitalLeaders(Kingdom pKingdom)
        {
            int count = 0;
            foreach (City city in pKingdom.getCities())
            {
                if (city == null || city == pKingdom.capital) continue;
                if (city.hasLeader() && city.leader != null && city.leader.isAlive()) count++;
            }
            return count;
        }

        private static string ReadReignedRaw(Kingdom pKingdom)
        {
            if (pKingdom == null || pKingdom.data == null) return string.Empty;
            string raw;
            pKingdom.data.get(DataS.reigned_ids, out raw, string.Empty);
            return raw ?? string.Empty;
        }

        // ------------------------------------------------------------------
        // P4 宗祧与分宗调度（事件脏集 + 每游戏年处理 + 每 20 年维护）
        // ------------------------------------------------------------------

        // 队列入、集合去重：每年只处理前 MAX 支，剩下的留到下一游戏年，
        // 不因为 HashSet 的固定桶序让同一批大族年年饿死后面的族。
        private static readonly Queue<long> DirtyClanQueue = new Queue<long>();
        private static readonly HashSet<long> DirtyClanSet = new HashSet<long>();
        private static readonly HashSet<long> PendingKingdoms = new HashSet<long>();
        private static readonly HashSet<long> ChiefBlocked = new HashSet<long>();
        private static readonly Dictionary<long, int> LastSplitYear = new Dictionary<long, int>();
        private static int _lastMaintenanceYear = -1;

        private const int MAINTENANCE_INTERVAL_YEARS = 20;
        private const int MAX_DIRTY_CLANS_PER_YEAR = 24;
        private const int MAINTENANCE_MIN_MEMBERS = 16;

        /// <summary>事件只把氏族放进脏集；真正的分宗在每游戏年统一处理。</summary>
        public static void MarkClanDirty(Clan pClan)
        {
            if (pClan == null || pClan.data == null || pClan.isRekt()) return;

            long id = pClan.getID();
            if (DirtyClanSet.Add(id)) DirtyClanQueue.Enqueue(id);

            // 族里有人出生/入族/成年/死亡：可能出现了合法宗子或合法摄理人，
            // 解除「无宗子」封锁，下一次 ClanManager 检查时重新算。
            ChiefBlocked.Remove(id);
        }

        public static void MarkClanDirty(Actor pActor)
        {
            if (pActor == null || pActor.data == null) return;
            if (pActor.hasClan() && pActor.clan != null) MarkClanDirty(pActor.clan);
        }

        /// <summary>换图/读档：清掉跨世界的调度缓存，避免旧 clan/kingdom id 撞上新的。</summary>
        public static void ResetWorldState()
        {
            DirtyClanQueue.Clear();
            DirtyClanSet.Clear();
            PendingKingdoms.Clear();
            ChiefBlocked.Clear();
            LastSplitYear.Clear();
            NoChiefReason.Clear();
            NoChiefLogged.Clear();
            _lastMaintenanceYear = -1;
        }

        /// <summary>王位空悬（Pending）时，事件可提前解除「本年不再重试」的封锁。</summary>
        public static void MarkKingdomForRetry(Actor pActor)
        {
            if (pActor == null || pActor.data == null) return;
            MarkKingdomForRetry(pActor.kingdom);
        }

        public static void MarkKingdomForRetry(Kingdom pKingdom)
        {
            if (pKingdom == null || pKingdom.data == null) return;
            PendingKingdoms.Remove(pKingdom.data.id);
        }

        public static void BlockPendingRetry(Kingdom pKingdom)
        {
            if (pKingdom == null || pKingdom.data == null) return;
            PendingKingdoms.Add(pKingdom.data.id);
        }

        public static bool IsPendingRetryBlocked(Kingdom pKingdom)
        {
            if (pKingdom == null || pKingdom.data == null) return false;
            return PendingKingdoms.Contains(pKingdom.data.id);
        }

        /// <summary>
        /// 宗祧：没有合法宗子、也没有合法摄理人时，拦下原版随便挑人。
        /// 标记保留到年度维护或该族有新成员/成年/死亡事件（MarkClanDirty）时再解除，
        /// 否则无宗子的族会被 ClanManager 每 tick 拉去全图重扫一遍。
        /// </summary>
        public static bool IsChiefBlocked(Clan pClan)
        {
            if (pClan == null || pClan.data == null) return false;
            return ChiefBlocked.Contains(pClan.getID());
        }

        /// <summary>
        /// 每游戏年一次（MapBox.updateObjectAge postfix）：
        /// 清零 Pending 重试封锁；处理分宗脏集；每 20 年补一次一致性维护。
        /// </summary>
        public static void OnGameYear()
        {
            // 年度兜底：即便没有出生/成年/死亡/城主事件，空悬王国也会重新问一次内核。
            PendingKingdoms.Clear();

            int year = Date.getCurrentYear();
            if (_lastMaintenanceYear < 0) _lastMaintenanceYear = year;

            if (year - _lastMaintenanceYear >= MAINTENANCE_INTERVAL_YEARS)
            {
                _lastMaintenanceYear = year;
                MarkMaintenanceClans();
            }

            ProcessDirtyClans();
        }

        /// <summary>
        /// 20 年一致性维护：只挑「人够多、可能有五服旁支」的活族，不重算全世界全部证明。
        /// 单个族是否真的分宗仍由 TrySplitBranches 的谱系证明决定。
        /// </summary>
        private static void MarkMaintenanceClans()
        {
            List<Actor> alive = World.world.units.units_only_alive;
            HashSet<long> counted = new HashSet<long>();
            for (int i = 0; i < alive.Count; i++)
            {
                Actor actor = alive[i];
                if (actor == null || actor.data == null) continue;
                if (!actor.hasClan() || actor.clan == null) continue;
                if (actor.clan.isRekt()) continue;

                long id = actor.clan.getID();
                if (!counted.Add(id)) continue;
                if (CountMembers(actor.clan) >= MAINTENANCE_MIN_MEMBERS)
                {
                    MarkClanDirty(actor.clan);
                }
            }
        }

        private static void ProcessDirtyClans()
        {
            if (DirtyClanQueue.Count == 0) return;

            int limit = DirtyClanQueue.Count < MAX_DIRTY_CLANS_PER_YEAR
                ? DirtyClanQueue.Count
                : MAX_DIRTY_CLANS_PER_YEAR;

            for (int i = 0; i < limit; i++)
            {
                long id = DirtyClanQueue.Dequeue();
                DirtyClanSet.Remove(id);

                Clan clan = World.world.clans.get(id);
                if (clan == null || clan.data == null || clan.isRekt()) continue;
                if (!IsUsableClan(clan)) continue;
                TrySplitBranches(clan);
            }

            // 超预算的留在队列里，下一游戏年继续；不在一帧里把整张地图的证明跑完。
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
        /// 返回 false 表示连合法摄理人都没有：调用方必须拦下原版 getNextChief，
        /// 氏族进入「无宗子」，绝不能再按「族内最年长」挑人冒充宗子。
        /// </summary>
        public static bool TrySelectClanChief(Clan pClan, Actor pExcludeActor, out Actor pResult)
        {
            if (Config.ChiefKernelTakeover)
            {
                return TrySelectClanChiefKernel(pClan, pExcludeActor, out pResult);
            }

            return TrySelectClanChiefLegacy(pClan, pExcludeActor, out pResult);
        }

        /// <summary>
        /// P4 宗祧内核接线：候选池只收本族活人，血缘证明相对前任；
        /// 合法宗子由 SuccessionKernel.SelectChief 的纵向档位决定。
        /// 无合法宗子 → 同一内核从摄理候选里按 6.4.1 选尊长；连摄理人都没有才返回 false，
        /// 由调用方拦下原版。摄理只记 acting_chiefs，不写成合法宗子。
        /// </summary>
        private static bool TrySelectClanChiefKernel(Clan pClan, Actor pExcludeActor,
            out Actor pResult)
        {
            pResult = null;
            if (!IsUsableClan(pClan) || pClan.data == null) return false;

            // 无宗子状态：本年度不再重复全图扫描；事件或年度维护会清掉封锁。
            if (ChiefBlocked.Contains(pClan.getID())) return false;

            // 区分「真交接」与「UI 预览」：真交接前 Clan.checkMembersForNewChief
            // 会先 setChief(null)，所以这里 getChief() 为空；预览时现任宗子还活着。
            // 预览不能写 NoChief/ChiefBlocked，否则下一次合法交接会被这次的预览标记
            // 误记成摄理。
            Actor current_chief = pClan.getChief();
            bool preview = current_chief != null && current_chief.data != null &&
                           current_chief.isAlive();

            // 皇家氏族的宗子即国君：国君在本族就是合法宗子；国君缺位则按 6.4.1
            // 由内核出摄理，不再把选人交回原版。
            Kingdom royal = Config.RoyalChiefIsKing ? KinUtils.FindRoyalKingdom(pClan) : null;
            if (royal != null && royal.data != null)
            {
                Actor king = royal.king;
                // D21：皇家氏族的宗主就是国君。这里不能再用 Clan.fitToRule——原版那条末尾是
                // !pActor.isKing()，现任国君恒为 false，D21 的正路会被它永远挡在门外。
                // 族属已由 FindRoyalKingdom 证成（该国的 royal_clan_id == 本族），这里只补国君自身的可用性。
                if (king != null && king.data != null && !king.isRekt() && king.isAlive() &&
                    king.hasClan() && king.clan == pClan)
                {
                    // 国君是皇家氏族的唯一合法宗主；此前若留下过 NoChief 标记，
                    // 不能让它把国君记成摄理。
                    ClearNoChief(pClan);
                    pResult = king;
                    return true;
                }

                // 国君死/离族 = 皇家氏族空位。以前这里 return false，原版 getNextChief
                // 就按「族内最年长」挑人，父系法度下会挑出女性摄理（宪法 6.5.1），
                // 记账也分不清是礼制摄理还是年龄兜底。现在把合法候选清空，只让内核
                // 按 6.4.1 从尊长里选摄理；新王即位后 after_king_set 再把同人转正。
                // 皇家氏族的合法宗子只有国君，所以 Candidates 必须为空。
                long royal_previous_id = king != null && king.data != null
                    ? king.data.id
                    : ReadClanLong(pClan, DataS.last_chief_id);
                if (royal_previous_id <= 0L)
                {
                    // 连前任都锚不住，摄理的 Direct/Collateral 证明没有起点：
                    // 进入「无宗子」，等新王即位（6.4.5），绝不放回原版按年龄选人。
                    if (!preview)
                    {
                        NoteNoChief(pClan, "ROYAL_NO_PREVIOUS");
                        ChiefBlocked.Add(pClan.getID());
                    }
                    return false;
                }

                SeedClanChief(royal_previous_id, king, pClan);
                GenderLaw royal_gender;
                DescentLaw royal_descent;
                ResolveClanLaws(pClan, king, out royal_gender, out royal_descent);

                ChiefRequest royal_request = new ChiefRequest();
                royal_request.PreviousId = royal_previous_id;
                royal_request.Gender = royal_gender;
                royal_request.Descent = royal_descent;
                royal_request.Candidates = null;
                royal_request.ActingCandidates = CollectActingCandidates(pClan, royal_previous_id,
                    pClan.data.founder_actor_id, royal_gender, royal_descent);
                royal_request.KingId = -1L;

                ChiefDecision royal_decision = SuccessionKernel.SelectChief(royal_request);
                if (royal_decision.Outcome == ChiefOutcome.Acting &&
                    royal_decision.ActingId > 0L)
                {
                    Actor acting = World.world.units.get(royal_decision.ActingId);
                    if (acting != null && acting.data != null && acting.isAlive() &&
                        acting.hasClan() && acting.clan == pClan)
                    {
                        // 真交接才落 NoChief：setChief 的 postfix 据此写摄理流水。
                        // 预览只回答「会选谁」，不能改标记，否则下一次真交接会被误记。
                        if (!preview) NoteNoChief(pClan, "ROYAL_KING_VACANT");
                        ChiefBlocked.Remove(pClan.getID());
                        pResult = acting;
                        return true;
                    }
                }

                // 连合法摄理人都没有：拦下原版，进入「无宗子」（6.4.5）。预览不落标记。
                if (!preview)
                {
                    NoteNoChief(pClan, "ROYAL_VACANT_NO_ACTING");
                    ChiefBlocked.Add(pClan.getID());
                }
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

            // 旧档的前任宗子可能没有谱系节点（模组安装前就任、节点又已被销毁）：
            // 先按 last_chief_* 快照补一个死者占位，否则 Prove 全返回 Unknown，
            // 明明有合法下一辈也会被误判成无宗子。
            SeedClanChief(previous_id, previous, pClan);

            GenderLaw gender;
            DescentLaw descent;
            ResolveClanLaws(pClan, previous, out gender, out descent);

            long partner = previous != null ? KinUtils.GetPrimaryPartnerId(previous) : -1L;
            if (partner < 0L) partner = ReadClanLong(pClan, DataS.last_chief_partner);

            ChiefRequest request = new ChiefRequest();
            request.PreviousId = previous_id;
            request.Gender = gender;
            request.Descent = descent;
            request.Candidates = CollectClanChiefCandidates(pClan, previous_id, partner, descent);
            request.ActingCandidates = CollectActingCandidates(pClan, previous_id, founder_id,
                gender, descent);
            request.KingId = -1L;

            ChiefDecision decision = SuccessionKernel.SelectChief(request);
            if (decision.Outcome == ChiefOutcome.Chief && decision.ChiefId > 0L)
            {
                Actor pick = World.world.units.get(decision.ChiefId);
                if (pick == null || pick.data == null) return false;
                if (!pick.hasClan() || pick.clan != pClan) return false;

                ChiefBlocked.Remove(pClan.getID());
                ClearNoChief(pClan);
                pResult = pick;
                return true;
            }

            // 没有合法宗子：由内核从摄理候选里取第一个（按法度性别、证明距离、
            // 出生序、成人、id 排好）。这取代原版「族内最年长」——原版会挑女性，
            // 而父系法度下女性连摄理都不许（宪法 6.5.1）。
            if (!preview) NoteNoChief(pClan, decision.Reason);
            if (decision.Outcome == ChiefOutcome.Acting && decision.ActingId > 0L)
            {
                Actor acting = World.world.units.get(decision.ActingId);
                if (acting != null && acting.data != null && acting.isAlive() &&
                    acting.hasClan() && acting.clan == pClan)
                {
                    ChiefBlocked.Remove(pClan.getID());
                    pResult = acting;
                    return true;
                }
            }

            // 连合法摄理人都没有：拦下原版，氏族进入「无宗子」状态（6.4.5）。
            // 预览不落拦截标记，避免把下一次真交接也拦掉。
            if (!preview) ChiefBlocked.Add(pClan.getID());
            return false;
        }

        /// <summary>本轮「无合法宗子」的族。内核接着从尊长里选摄理，交接时按摄理记账。</summary>
        private static readonly Dictionary<long, string> NoChiefReason = new Dictionary<long, string>();

        // 日志只在「进入无宗子状态」时报一次；摄理交接会消费 NoChiefReason，
        // 但不能因此让每次打开氏族页预览都再刷一行日志。
        private static readonly HashSet<long> NoChiefLogged = new HashSet<long>();

        private static void NoteNoChief(Clan pClan, string pReason)
        {
            if (pClan == null || pClan.data == null) return;

            long id = pClan.getID();
            NoChiefReason[id] = pReason ?? string.Empty;

            if (!NoChiefLogged.Add(id)) return;

            UnityEngine.Debug.Log("[CN_Lineage] 无合法宗子：" + pClan.data.name +
                "，原因=" + (string.IsNullOrEmpty(pReason) ? "NO_CHIEF" : pReason) +
                "；由内核按礼制选尊长摄理，不写成合法宗子。");
        }

        internal static void ClearNoChief(Clan pClan)
        {
            if (pClan == null || pClan.data == null) return;
            long id = pClan.getID();
            NoChiefReason.Remove(id);
            NoChiefLogged.Remove(id);
            ChiefBlocked.Remove(id);
        }

        public static bool IsNoChiefPending(Clan pClan)
        {
            return pClan != null && pClan.data != null && NoChiefReason.ContainsKey(pClan.getID());
        }

        /// <summary>
        /// 交接时消费 NoChief：返回 true 表示这一任是「尊长摄理」，不是合法宗子。
        /// 同时写 acting_chief_id，分宗补丁据此跳过（两个 postfix 的执行顺序不保证）。
        /// </summary>
        public static bool ConsumeNoChief(Clan pClan, Actor pChief)
        {
            if (pClan == null || pClan.data == null) return false;
            bool had = NoChiefReason.Remove(pClan.getID());
            if (had && pChief != null && pChief.data != null)
            {
                pClan.data.set(DataS.acting_chief_id, pChief.data.id);
            }
            return had;
        }

        /// <summary>当前宗子是否只是摄理（不是合法宗子）。分宗不得从摄理者起算。</summary>
        public static bool IsActingChief(Clan pClan, Actor pActor)
        {
            if (pClan == null || pClan.data == null) return false;
            if (IsNoChiefPending(pClan)) return true;
            if (pActor == null || pActor.data == null) return false;
            return ReadClanLong(pClan, DataS.acting_chief_id) == pActor.data.id;
        }

        /// <summary>
        /// 这一任已按合法宗子记账：撤掉同一任期的摄理标记，并清掉「现任摄理」指针。
        /// 只动 pChief 当前这一任（按 past_chiefs 末条起始年定位）；他早年真正摄理的
        /// 任期仍保留标记，不能因为今天转正就把旧史一起洗白。
        /// </summary>
        public static void ClearActingTerm(Clan pClan, Actor pChief)
        {
            if (pClan == null || pClan.data == null) return;
            if (pChief == null || pChief.data == null) return;

            int start_year = ChiefTermStartYear(pClan, pChief);
            pClan.data.get(DataS.acting_chiefs, out string raw, string.Empty);
            string cleaned = ActingChiefs.Remove(raw, pChief.data.id, start_year);
            if (!string.Equals(cleaned, raw ?? string.Empty, StringComparison.Ordinal))
            {
                pClan.data.set(DataS.acting_chiefs, cleaned);
            }

            // 现任摄理指针只服务「当前这一任」；合法册立后不能再让分宗/UI 当成摄理。
            pClan.data.set(DataS.acting_chief_id, -1L);
        }

        /// <summary>
        /// 现任宗子这一任在 past_chiefs 里的起始年；旧档没有任期记录时返回 -1。
        /// 用原版 addChief 写入的 timestamp_ago 换算，与历代表的起年同一口径。
        /// </summary>
        private static int ChiefTermStartYear(Clan pClan, Actor pChief)
        {
            if (pClan == null || pClan.data == null) return -1;
            if (pChief == null || pChief.data == null) return -1;

            List<LeaderEntry> past = pClan.data.past_chiefs;
            if (past == null) return -1;

            for (int i = past.Count - 1; i >= 0; i--)
            {
                LeaderEntry entry = past[i];
                if (entry == null || entry.id != pChief.data.id) continue;
                return Date.getYear(entry.timestamp_ago);
            }
            return -1;
        }

        /// <summary>
        /// P4 旧宗祧路径（CHIEF_KERNEL_TAKEOVER = false 时回退）。保留原样，便于对照排错。
        /// </summary>
        private static bool TrySelectClanChiefLegacy(Clan pClan, Actor pExcludeActor,
            out Actor pResult)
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
                // 同内核路径：fitToRule 末尾 !isKing() 会把现任国君判成不合格，
                // 族属改由 FindRoyalKingdom 证成，这里只判国君是否还可用。
                if (king != null && king.data != null && !king.isRekt() && king.isAlive() &&
                    king.hasClan() && king.clan == pClan)
                {
                    pResult = king;
                    return true;
                }

                // 国君不在本族或已不堪任：不另立一个「宗主」出来，
                // 交回原版与王位路径，避免宗祧和君统各挂一个人。
                // 原版接下来挑的尊长只记摄理；国君一旦回到本族，上面的分支会清掉此标记。
                NoteNoChief(pClan, "ROYAL_KING_NOT_IN_CLAN");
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

            // 宪法 11.9.1(6)：每族每游戏年最多分出 1 支。宗子更替与年度脏集
            // 可能在同一年各叫一次，这里统一记住最后一次分宗的年份。
            int current_year = Date.getCurrentYear();
            int last_year;
            if (LastSplitYear.TryGetValue(pClan.getID(), out last_year) &&
                last_year == current_year)
            {
                return 0;
            }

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
            else LastSplitYear[pClan.getID()] = current_year;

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

            int members = CountMembers(pClan);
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
            // 不再读 pClan.units：那是脏缓存（刚建族时只剩 1 人，Q1 零分宗的根因）。
            // 以「活人 + actor.clan == pClan」为族籍真相，谱系再由 BuildSplitRequest 证明。
            List<Actor> members = CollectClanMembers(pClan);
            if (members.Count == 0) return null;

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

            // 宗支 5 键只在 KinUtils.BindBranchClan 一处写（立族与分宗共用同一口径）。
            KinUtils.BindBranchClan(pOrigin, founded, pCandidate.data.generation);

            int left = MigrateBranch(pOrigin, founded, pCandidate, pDescent);
            if (left > 0)
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 分宗人数已满，" + left +
                    " 名后代留在原族：" + (pOrigin.data == null ? "?" : pOrigin.data.name));
            }

            KinUtils.RenameAsBranch(founded, pCandidate, pOrigin);

            // P5：分宗事件入账（顶层 clanEvents），便于事后核对每支是谁分出去的。
            LineageLedger.RecordClanEvent(pOrigin, "BranchSplit", pOrigin.getID(),
                founded.getID(), "别子：" + pCandidate.getName() +
                "，新族：" + founded.data.name);
            ChronicleEvents.RegisterForRoyalClan(pOrigin, Date.getCurrentYear(), ReignEvent.DIVISION,
                ChronicleEvents.BranchSplitText(pCandidate.getName(), founded.data.name));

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

        /// <summary>
        /// 族籍真相：活人里 actor.clan == pClan 的全部成员。clan.units 是引擎脏缓存，
        /// 只在 setClan 时置脏标记，刚建族 / 刚收族时不能当成员名单用（Q1）。
        /// 需要 Actor 对象（宗祧、分宗）时用它；只需要人数时用 CountMembers。
        /// </summary>
        private static List<Actor> CollectClanMembers(Clan pClan)
        {
            List<Actor> result = new List<Actor>();
            if (pClan == null) return result;

            List<Actor> alive = World.world.units.units_only_alive;
            for (int i = 0; i < alive.Count; i++)
            {
                Actor actor = alive[i];
                if (actor == null || actor.data == null) continue;
                if (!actor.isAlive() || actor.isRekt()) continue;
                if (!actor.hasClan() || actor.clan != pClan) continue;
                result.Add(actor);
            }

            return result;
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

            // 族籍真相走活人扫描，不用 clan.units 脏缓存；否则新族/刚收族后的
            // getNextChief 只看到一两个成员，宗祧会漏掉真正的继承人。
            List<Actor> members = CollectClanMembers(pClan);
            if (members.Count == 0) return result;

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

        /// <summary>族法性别方向（只读入口，补丁层用来判断女性宗子是否合法）。</summary>
        internal static GenderLaw ResolveClanGender(Clan pClan, Actor pPrevious)
        {
            GenderLaw gender;
            DescentLaw descent;
            ResolveClanLaws(pClan, pPrevious, out gender, out descent);
            return gender;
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

        /// <summary>
        /// 旧档补写前任快照。只在 missing/不一致时写，正常路径 on_set_king 已经写过。
        /// 没有这一步，Pending 清掉已死的 king 引用后，下一轮就失去全部前任证据。
        /// </summary>
        private static void PersistPreviousSnapshot(Kingdom pKingdom, long pPreviousId,
            Actor pPrevious)
        {
            if (pPreviousId <= 0L) return;
            if (pPrevious == null || pPrevious.data == null || pPrevious.data.id != pPreviousId) return;
            if (ReadLong(pKingdom, DataS.last_king_id) == pPreviousId) return;

            pKingdom.data.set(DataS.last_king_id, pPreviousId);
            pKingdom.data.set(DataS.last_king_father, KinUtils.GetFatherId(pPrevious));
            pKingdom.data.set(DataS.last_king_mother, KinUtils.GetMotherId(pPrevious));
            pKingdom.data.set(DataS.last_king_partner, KinUtils.GetPrimaryPartnerId(pPrevious));
            pKingdom.data.set(DataS.last_king_generation, pPrevious.data.generation);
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

        /// <summary>已灭绝/已不存在的皇家氏族清 -1，与原版 execute 末尾一致。</summary>
        private static void ClearDeadRoyalClan(Kingdom pKingdom)
        {
            if (pKingdom == null || pKingdom.data == null) return;
            if (!pKingdom.data.royal_clan_id.hasValue()) return;

            Clan clan = World.world.clans.get(pKingdom.data.royal_clan_id);
            if (clan == null || clan.isRekt()) pKingdom.data.royal_clan_id = -1L;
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
