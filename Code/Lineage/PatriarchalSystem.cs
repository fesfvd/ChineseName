using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using Chinese_Name.traits;
using Chinese_Name.utils;

namespace Chinese_Name.lineage
{
    internal struct DesignatedHeirOption
    {
        internal long actorId;
        internal string name;
        internal string tierName;
        internal int naturalRank;
        internal bool isDesignated;
        internal bool isEffectiveHeir;
    }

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
        internal static int ClanSweepIntervalYears { get { return Config.ClanSweepIntervalYears; } }
        internal static int ClanFullRecalcIntervalYears { get { return Config.ClanFullRecalcIntervalYears; } }
        internal static bool KinshipMarriageBan { get { return Config.EnableKinshipMarriageBan; } }
        internal static int MarriageBanMaxDistance { get { return Config.MarriageBanMaxDistance; } }
        internal static int KingVacancyMaxYears { get { return Config.KingVacancyMaxYears; } }
        internal static bool CultureTakeover { get { return Config.EnableCultureTakeover; } }
        internal static bool MagistrateTakeover { get { return Config.EnableMagistrateTakeover; } }
        internal static bool ConscriptionLaw { get { return Config.EnableConscriptionLaw; } }

        /// <summary>硬保险丝：软水位 ×1.5（宪法 8.1.5），只做纯算术，规则在 ClanSweepCore。</summary>
        internal static int ClanHardLimit(int pSoftLimit)
        {
            return ClanSweepCore.HardLimit(pSoftLimit);
        }

        // ── 礼制内部建族作用域 ──────────────────────────────────────
        // 五服分宗（Split）与别子立族（FoundClan）在调 newClan 之前都已经过宪法判定
        // （DecideClanSplit / DecideClanFounding），建族单入口
        // （ClanFoundingPatch.before_new_clan）不得再用「软水位满没满」裁决一次。
        // 候选人此刻按定义仍在原族、原族人数远不到软水位，二次裁决必然判归宗，
        // 把 newClan 拦成「返回原族本身」；调用方若照常写宗支键，就会把原族
        // 改成自己的小宗并逐轮改名（存档 7 天水镇范氏案）。
        // 只在礼制自己的建族调用期间生效，可嵌套，异常也必须归零。
        private static int _ceremonial_founding;

        internal static bool CeremonialFoundingInProgress { get { return _ceremonial_founding > 0; } }

        internal static void BeginCeremonialFounding()
        {
            _ceremonial_founding++;
        }

        internal static void EndCeremonialFounding()
        {
            if (_ceremonial_founding > 0) _ceremonial_founding--;
        }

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
                request.CivilizationMember = PoliticalEligibility.CanHoldOffice(pFounder);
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
            if (!PoliticalEligibility.CanHoldOffice(pActor) || pActor.data.sex == ActorSex.Female) return false;
            if (pActor.hasClan() && IsActingChief(pActor.clan, pActor)) return false;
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

            if (!TryBuildKingdomRequest(pKingdom, pExcludeActor, true, out var request, out long previous_id))
                return false;
            if (previous_id <= 0L) return TryPickSeniorClanMember(pKingdom, out pResult);

            Actor previous = ResolvePreviousActor(pKingdom, pExcludeActor);
            if (previous?.data?.id != previous_id) previous = null;
            if (!TryResolveBloodHeir(request, out Actor pick))
                return TryExtinction(pKingdom, previous, previous_id, request.Gender, request.Descent, out pResult);

            ApplyBloodHeir(pKingdom, pick, request.Gender);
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

            if (!TryBuildKingdomRequest(pKingdom, null, true, out var request, out long previous_id)
                || previous_id <= 0L) return false;

            if (TryResolveBloodHeir(request, out pResult))
            {
                ApplyBloodHeir(pKingdom, pResult, request.Gender);
                return true;
            }

            Actor previous = ResolvePreviousActor(pKingdom, null);
            if (previous?.data?.id != previous_id) previous = null;
            return TryExtinction(pKingdom, previous, previous_id, request.Gender, request.Descent, out pResult);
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
            bool same_sex = SuccessionKernel.SexAllowed(female, pGender);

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
                if (!PoliticalEligibility.CanHoldOffice(member) || !member.isUnitFitToRule()) continue;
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
        // P3 继承内核接管（宪法 11.9–11.11、11.18、11.21）
        // ------------------------------------------------------------------

        /// <summary>P3 总开关：true 走 SuccessionKernel + SuccessionEffects，false 走旧补丁路径。</summary>
        internal static bool KernelTakeover { get { return Config.KernelTakeover; } }

        /// <summary>
        /// 无王流程的统一入口（KingdomBehCheckKing.execute 的 prefix 转发到这里）。
        /// 组装请求 → 内核决定 → SuccessionEffects 提交。
        ///
        /// 只有入参缺失（Kingdom / data 为 null）才返回 false，其余一律返回 true，调用方必须拦下原版。
        /// 内核异常也不放行原版：原版基线在无王时并不安全——它会走 checkKingdomChaos，
        /// 对每个非首都活城主城无条件 makeOwnKingdom（不经宪法 11.18 的确定性规划，也不经 11.9 的
        /// 领主/择贤阶梯），等于绕过内核直接裂国。异常时改为 BlockPendingRetry 年节流：
        /// 本轮保持原状、来年再试，既不会一个坏档永久锁死，也不会在没有决定时裂国。
        /// 没有前任锚点的旧档同样不回退：改由内核按「无血亲 → 领主 → 择贤 → Pending」处理，
        /// 既不伪造血统，也不销毁王国（方案 8.1）。
        /// </summary>
        public static bool CheckKinglessKingdom(Kingdom pKingdom)
        {
            if (pKingdom == null || pKingdom.data == null) return false;

            // 宪法 5.6：已无城的王国不是「空悬」，由年度巡检跨年确认后按原版 removeObject 注销。
            // 这里拦下原版：它的 checkKingdomChaos 对无城国本来也做不了什么，只会静默空转。
            if (pKingdom.countCities() == 0) return true;

            // Pending 年度节流：同一游戏年内不重复跑候选池，等出生/成年/死亡/城主事件
            // 或每游戏年兜底解除。仍返回 true 拦下原版，王国保持原状。
            if (IsPendingRetryBlocked(pKingdom)) return true;

            try
            {
                // 原版 execute 末尾会把已灭绝的皇家氏族清成 -1；prefix 跳过原方法，
                // 这里补做同一件事。必须在立君之前，否则会抹掉 Effects 刚写的新皇家氏族。
                string outgoingSurname = SuccessionEffects.ClanSurname(
                    World.world.clans.get(pKingdom.data.royal_clan_id));
                ClearDeadRoyalClan(pKingdom);

                KingdomSuccessionRequest request;
                long previous_id;
                if (!TryBuildKingdomRequest(pKingdom, null, false, out request, out previous_id))
                {
                    return false;
                }

                request.OutgoingClanSurname = outgoingSurname;
                KingdomDecision decision = SuccessionKernel.SelectKing(request);

                // 入继先于临时执政与断统（宪法 9.1.7，v1.41）：皇家氏族无合法继承人时，
                // 先从直系小宗、再从根宗其他支迎立昭穆相当者入皇家氏族，再判一次。
                if (decision.Outcome == KingdomOutcome.Pending && Config.EnableClanAdoption)
                {
                    Clan royal = World.world.clans.get(pKingdom.data.royal_clan_id);
                    long adopted_id;
                    if (TryAdoptHeirForKingdom(pKingdom, royal, request.PreviousId, request.Gender,
                        request.Descent, out adopted_id))
                    {
                        // 入继即位（9.1.7）是 Heir，不是改朝也不是临时执政：royal_clan_id 与
                        // dynasty_founder_id 都不动，SuccessionEffects 按 Heir 正常记即位。
                        decision = new KingdomDecision {
                            Outcome = KingdomOutcome.Heir,
                            KingId = adopted_id,
                            ConsumesReign = true,
                            Tier = 0,
                            TierName = "入继",
                            Reason = "ADOPTED_HEIR"
                        };
                    }
                }

                // 宪法 5.5：空悬满年限不再无限等事件，直接按 5.7 判一次断统（摄政／并入／分地）。
                if (decision.Outcome == KingdomOutcome.Pending)
                    decision = ApplyVacancyLimit(pKingdom, request, decision);

                SuccessionEffects.Commit(pKingdom, request, decision);
                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 继承内核执行失败（" + pKingdom.name + "）：" + e);

                // 绝不把无王交给原版基线：原版 KingdomBehCheckKing.execute 在皇家氏族拿不到人时
                // 会走 checkKingdomChaos，对每个非首都活城主城无条件 makeOwnKingdom（裂国），
                // 既不经 11.18 的确定性规划，也不经 11.9 的领主/择贤阶梯。宁可本轮保持原状。
                // BlockPendingRetry 只封本游戏年（OnGameYear 会清），不会永久锁死。
                BlockPendingRetry(pKingdom);
                return true;
            }
        }

        /// <summary>
        /// 王位空悬年限（宪法 5.5、5.7，v1.34）：空悬满 KING_VACANCY_MAX_YEARS 个游戏年仍无人即位，
        /// 才按 5.7 断统分地——全境含首都都参与，不再保留旧国首都与法统（5.7.3–5.7.7）。
        /// 承接者继承 kingdomId 与国号、开新朝；无人承统则旧国无地，交 5.6 跨年注销。
        /// 没有合格城主时保持空悬，到期记一条过期，不伪造承统者（5.5.5）。
        /// </summary>
        private static KingdomDecision ApplyVacancyLimit(Kingdom pKingdom,
            KingdomSuccessionRequest pRequest, KingdomDecision pDecision)
        {
            // 宪法 5.5.9：没有前任（从没有过国王、或档里没有前任快照）同样是空悬——
            // 法统无主就是空悬，只是这一次的分地一次门以前任 0 记账。
            int year = Date.getCurrentYear();
            pKingdom.data.get(DataS.king_vacant_since, out int since, -1);
            if (since < 0)
            {
                // 第一次被判空悬：从今年起算。旧档没有此键也从这里开始，不猜历史空悬了多少年。
                pKingdom.data.set(DataS.king_vacant_since, year);
                return pDecision;
            }

            if (!KingdomVacancyCore.Expired(year, since, KingVacancyMaxYears)) return pDecision;

            // 宪法 5.7.2：分地快照一次性冻结，含首都、不看忠诚，之后按它复算（不再重读世界）。
            List<VacancyCity> cities = SuccessionEffects.CaptureVacancyCities(pKingdom);
            VacancyPartition partition = VacancyPartitionPlanner.Build(cities,
                delegate { return Randy.random(); });
            if (partition.Blocks.Count == 0)
            {
                // 宪法 5.5.5（v1.35）：没有能立国的城主时先让境内男城主摄政——不开新朝、不算承统。
                long regent = VacancyPartitionPlanner.PickRegent(cities);
                if (regent > 0L)
                {
                    // 摄政只提交一次、保存重载不重做：靠重置空悬计时（下一个十年周期再判），
                    // 不再写 ConsumeRebellion——那条「一次门」全仓只剩写入、没有读方（v1.38 删死写）。
                    pKingdom.data.set(DataS.king_vacant_since, year);
                    KingdomDecision regency = KingdomDecision.Of(KingdomOutcome.Regency, "VACANCY_REGENCY");
                    regency.KingId = regent;
                    regency.ConsumesReign = true;
                    regency.FounderId = pRequest.Polity.DynastyFounderId;
                    regency.NextPolity = PolityState.Provisional(regent, pRequest.Polity.DynastyFounderId);
                    regency.Tier = 0;
                    UnityEngine.Debug.Log("[CN_Lineage] 王位空悬满 " + (year - since) +
                        " 年，由境内男城主摄政：" + pKingdom.name + " regent=" + regent);
                    return regency;
                }

                // 城主皆女或无人：并入最近的有主邻国（快照兵力最多、同分 id 升序）。
                var foreign = new Dictionary<long, int>();
                foreach (VacancyCity city in cities)
                {
                    if (city.ForeignNeighbours == null) continue;
                    foreach (long kingdom_id in city.ForeignNeighbours)
                    {
                        if (kingdom_id <= 0L || foreign.ContainsKey(kingdom_id)) continue;
                        Kingdom neighbour = World.world.kingdoms.get(kingdom_id);
                        if (neighbour != null && neighbour.data != null)
                            foreign[kingdom_id] = SumWarriors(neighbour);
                    }
                }
                long annex = VacancyPartitionPlanner.PickAnnex(cities, foreign);
                if (annex > 0L)
                {
                    // 并入同样只做一次：重置计时，不是靠 ConsumeRebellion（见上）。
                    pKingdom.data.set(DataS.king_vacant_since, year);
                    KingdomDecision merged = KingdomDecision.Of(KingdomOutcome.Annex, "VACANCY_ANNEX");
                    // 目标落在请求上：KingdomDecision 只管档位，执行细节由请求携带。
                    pRequest.VacancyAnnexKingdomId = annex;
                    merged.FounderId = pRequest.Polity.DynastyFounderId;
                    merged.NextPolity = pRequest.Polity;
                    merged.Tier = 0;
                    UnityEngine.Debug.Log("[CN_Lineage] 王位空悬满 " + (year - since) +
                        " 年，无城主可摄政，并入邻国：" + pKingdom.name + " -> " + annex);
                    return merged;
                }

                // 连邻国都没有（孤岛残档）：保持空悬、到期记一条过期，重置计时后下一个十年周期再判（5.5.5）。
                NoteVacancyExpired(pKingdom, year - since,
                    cities.Count <= 1 ? "NO_SEED_SINGLE" : "NO_SEED_INELIGIBLE");
                pKingdom.data.set(DataS.king_vacant_since, year);
                return pDecision;
            }

            // 同一空悬段只分一次地、保存重载不重做（5.7.11）：靠重置计时，不是一次门。
            // 计时不在这里重置：分地若在落地时抛异常，先记十年等于把这次断统吞掉。
            // 重置放在 SuccessionEffects.PerformPartition 真正落完地之后（审查 P1）。
            pRequest.VacancyCities = cities;
            pRequest.VacancyPartition = partition;

            KingdomDecision schism = KingdomDecision.Of(KingdomOutcome.Schism, "VACANCY_PARTITION");
            schism.Tier = 0;
            schism.NextPolity = pRequest.Polity;
            schism.FounderId = pRequest.Polity.DynastyFounderId;
            UnityEngine.Debug.Log("[CN_Lineage] 王位空悬满 " + (year - since) + " 年，断统分地：" +
                pKingdom.name + " blocks=" + partition.Blocks.Count +
                " claimant=" + partition.Claimant);
            return schism;
        }

        /// <summary>
        /// 宪法 5.5.8／5.6：每游戏年主动巡检全部王国，不依赖原版 AI 心跳。
        /// 原版 KingdomBehCheckKing.execute 有两处静默早退（timer_new_king &gt; 0、已有活王），
        /// 一旦长期命中，5.5 的计时与到期就永远不执行；无地之国则按 5.6 跨年注销。
        /// 本方法只做「清计时 / 起算 / 到期触发 / 无地注销」，立谁、裂不裂仍由内核决定。
        /// </summary>
        public static void SweepVacancies()
        {
            if (World.world == null || World.world.kingdoms == null) return;
            List<Kingdom> list = World.world.kingdoms.list;
            if (list == null || list.Count == 0) return;

            int year = Date.getCurrentYear();
            var landless = new List<Kingdom>();
            var expired = new List<Kingdom>();
            for (int i = 0; i < list.Count; i++)
            {
                Kingdom kingdom = list[i];
                if (kingdom == null || kingdom.data == null) continue;
                if (kingdom.isRekt()) continue;

                if (kingdom.countCities() == 0)
                {
                    landless.Add(kingdom);
                    continue;
                }

                kingdom.data.get(DataS.kingdom_landless_since, out int landless_since, -1);
                if (landless_since >= 0) kingdom.data.set(DataS.kingdom_landless_since, -1);

                if (kingdom.hasKing())
                {
                    // 5.5.6：有人即位即清空悬计时。
                    kingdom.data.get(DataS.king_vacant_since, out int occupied, -1);
                    if (occupied >= 0) kingdom.data.set(DataS.king_vacant_since, -1);
                    continue;
                }

                // 原版刚移除国王会设 5–20 秒冷却（Kingdom.removeKing），本年跳过，下一游戏年再来。
                if (kingdom.data.timer_new_king > 0f) continue;

                kingdom.data.get(DataS.king_vacant_since, out int since, -1);
                if (since < 0)
                {
                    // 5.5.2：从第一次判定为空悬的那一游戏年起算。
                    kingdom.data.set(DataS.king_vacant_since, year);
                    continue;
                }
                if (KingdomVacancyCore.Expired(year, since, KingVacancyMaxYears)) expired.Add(kingdom);
            }

            // 注销与立君都在循环外做：removeObject 会改 kingdoms.list，边遍历边删会越界。
            for (int i = 0; i < expired.Count; i++)
            {
                Kingdom kingdom = expired[i];
                try
                {
                    if (kingdom == null || kingdom.data == null || kingdom.isRekt()) continue;
                    if (kingdom.hasKing()) continue;
                    CheckKinglessKingdom(kingdom);
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning("[CN_Lineage] 空悬年度巡检异常（" +
                        (kingdom == null ? "?" : kingdom.name) + "）：" + e.Message);
                }
            }

            for (int i = 0; i < landless.Count; i++)
            {
                Kingdom kingdom = landless[i];
                try
                {
                    if (kingdom == null || kingdom.data == null || kingdom.isRekt()) continue;
                    if (kingdom.countCities() != 0) continue;
                    SweepLandlessKingdom(kingdom, year);
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning("[CN_Lineage] 无地之国巡检异常（" +
                        (kingdom == null ? "?" : kingdom.name) + "）：" + e.Message);
                }
            }
        }

        /// <summary>
        /// 宪法 5.6：无地之国跨一个游戏年确认后，走原版唯一注销入口 removeObject。
        /// 不手写销毁：removeObject 会把残民转游民、清外交与战争，再由 KingdomEndPatch 记终局。
        /// </summary>
        private static void SweepLandlessKingdom(Kingdom pKingdom, int pYear)
        {
            pKingdom.data.get(DataS.kingdom_landless_since, out int since, -1);
            if (since < 0)
            {
                pKingdom.data.set(DataS.kingdom_landless_since, pYear);
                if (LandlessLogged.Add(pKingdom.data.id))
                {
                    UnityEngine.Debug.Log("[CN_Lineage] 无地之国：" + pKingdom.name +
                        "（已无城），下一游戏年仍无城即按亡国注销。");
                }
                return;
            }

            // 城市归属在攻城/易主过程中会瞬时为空，必须跨年确认（宪法 5.6.2）。
            if (pYear - since < 1) return;

            UnityEngine.Debug.Log("[CN_Lineage] 无地之国注销：" + pKingdom.name +
                "（无城已 " + (pYear - since) + " 年）。");
            World.world.kingdoms.removeObject(pKingdom);
        }

        /// <summary>邻国快照兵力：原版只在城上给 countWarriors，国级就按全境城池求和。</summary>
        private static int SumWarriors(Kingdom pKingdom)
        {
            int total = 0;
            foreach (City city in pKingdom.getCities())
            {
                if (city != null && city.data != null) total += city.countWarriors();
            }
            return total;
        }

        /// <summary>空悬到期但无处可去（孤岛残档）：每国每次到期至多记一条，不按年刷屏（宪法 5.5.5）。</summary>
        private static void NoteVacancyExpired(Kingdom pKingdom, int pYears, string pReason)
        {
            if (pKingdom == null || pKingdom.data == null) return;
            if (!KingdomVacancyExpired.Add(pKingdom.data.id)) return;
            UnityEngine.Debug.Log("[CN_Lineage] 王位空悬已满 " + pYears + " 年，无法断统分地（" +
                pReason + "）：" + pKingdom.name);
        }

        /// <summary>
        /// 只读预览：给 SuccessionTool 适配器与 UI 的「下一任继承人」。
        /// 不写法统、不掷群雄、不记即位流水——只有 execute 接管里的 Commit 才有副作用。
        /// </summary>
        public static bool TryPreviewKing(Kingdom pKingdom, Actor pExcludeActor, out Actor pResult)
        {
            pResult = null;
            if (pKingdom == null || pKingdom.data == null) return false;

            // P0-2：空悬国的每人出生都会问一次「王储是谁」，而一次预览要建整份王位候选池
            // 并逐人做血缘证明。按「王国 + 本游戏年 + 现任国王」缓存；换王、换图即清，
            // 缓存的王储本人若已死/成年状态变了就当场重算（缓存只会偏旧一年，不会留着死人）。
            if (pExcludeActor == null && TryGetCachedHeir(pKingdom, out pResult))
            {
                YearlyPerfDump.NotePreview(true);
                return pResult != null;
            }
            YearlyPerfDump.NotePreview(false);

            // 现算一次的成本（整份候选池 + 逐人血缘证明）按年累计，见 perf-yearly3.csv 的 seg.preview_all。
            long preview_stamp = YearlyPerfDump.Stamp();
            try
            {
                return PreviewKingUncached(pKingdom, pExcludeActor, out pResult);
            }
            finally
            {
                YearlyPerfDump.Mark(YearlyPerfDump.SegPreviewAll, preview_stamp);
            }
        }

        private static bool PreviewKingUncached(Kingdom pKingdom, Actor pExcludeActor, out Actor pResult)
        {
            pResult = null;
            KingdomSuccessionRequest request;
            long previous_id;
            if (!TryBuildKingdomRequest(pKingdom, pExcludeActor, true, out request, out previous_id))
            {
                return false;
            }

            bool found = TryResolveBloodHeir(request, out pResult);
            if (pExcludeActor == null) StoreHeir(pKingdom, pResult);
            return found;
        }

        private static bool TryResolveBloodHeir(KingdomSuccessionRequest pRequest, out Actor pHeir)
        {
            pHeir = null;
            KingdomDecision decision = SuccessionKernel.SelectKing(pRequest);
            if (decision.Outcome != KingdomOutcome.Heir || decision.KingId <= 0L) return false;
            Actor actor = World.world.units.get(decision.KingId);
            if (actor == null || actor.data == null) return false;
            pHeir = actor;
            return true;
        }

        internal static bool CanDesignateHeir(Kingdom pKingdom)
        {
            return LineageLedger.HeavenlyPenAvailable && HasLegalReigningKing(pKingdom);
        }

        internal static List<DesignatedHeirOption> ListEligibleHeirOptions(Kingdom pKingdom, out long pDesignatedActorId)
        {
            pDesignatedActorId = -1L;
            var options = new List<DesignatedHeirOption>();
            if (!CanDesignateHeir(pKingdom)
                || !TryBuildKingdomRequest(pKingdom, null, true, out var request, out _, pSeedPrevious: false))
                return options;

            var pool = SuccessionKernel.RankKingPool(request);
            if (pool.Exists(entry => entry.Candidate.Id == request.DesignatedHeirId))
                pDesignatedActorId = request.DesignatedHeirId;
            long effectiveId = SuccessionKernel.SelectKing(request).KingId;
            for (int i = 0; i < pool.Count; i++)
            {
                var entry = pool[i];
                long id = entry.Candidate.Id;
                options.Add(new DesignatedHeirOption
                {
                    actorId = id,
                    name = World.world.units.get(id)?.data?.name ?? string.Empty,
                    tierName = SuccessionKernel.KingTierName(entry.Tier),
                    naturalRank = i + 1,
                    isDesignated = id == pDesignatedActorId,
                    isEffectiveHeir = id == effectiveId
                });
            }
            return options;
        }

        internal static bool TryDesignateHeir(Kingdom pKingdom, long pActorId, out string pError)
        {
            if (!CheckHeirDecreeTarget(pKingdom, out pError)) return false;
            if (!TryBuildKingdomRequest(pKingdom, null, true, out var request, out _)
                || !HasEligibleHeir(request, pActorId))
            {
                pError = "heavenly_pen_target_changed";
                return false;
            }

            if (request.DesignatedHeirId == pActorId) return true;
            pKingdom.data.set(DataS.designated_heir_king_id, request.PreviousId);
            pKingdom.data.set(DataS.designated_heir_id, pActorId);
            FinishHeirDecree(pKingdom, "HeirDesignated", request.PreviousId, pActorId, "敕立储君");
            return true;
        }

        private static bool HasEligibleHeir(KingdomSuccessionRequest pRequest, long pActorId)
        {
            foreach (KingdomCandidate candidate in pRequest.Candidates)
                if (candidate.Id == pActorId && SuccessionKernel.EligibleKingTier(candidate, pRequest) > 0)
                    return true;
            return false;
        }

        internal static bool TryClearDesignatedHeir(Kingdom pKingdom, out string pError)
        {
            if (!CheckHeirDecreeTarget(pKingdom, out pError)) return false;
            long heirId = ReadLong(pKingdom, DataS.designated_heir_id);
            if (ClearHeirDesignation(pKingdom))
                FinishHeirDecree(pKingdom, "HeirRevoked", pKingdom.king.data.id, heirId, "废除敕储");
            return true;
        }

        private static bool CheckHeirDecreeTarget(Kingdom pKingdom, out string pError)
        {
            pError = "heavenly_pen_unavailable";
            if (!LineageLedger.HeavenlyPenAvailable) return false;
            pError = "heavenly_pen_target_changed";
            if (!HasLegalReigningKing(pKingdom)) return false;
            pError = string.Empty;
            return true;
        }

        private static bool HasLegalReigningKing(Kingdom pKingdom)
        {
            if (pKingdom == null || pKingdom.data == null || pKingdom.isRekt() || !pKingdom.isAlive()
                || World.world?.kingdoms?.get(pKingdom.data.id) != pKingdom || IsProvisional(pKingdom))
                return false;

            Actor king = pKingdom.king;
            return king != null && king.data != null && king.data.id > 0L
                && king.isAlive() && !king.isRekt() && king.kingdom == pKingdom
                && SuccessionKernel.SexAllowed(king.data.sex == ActorSex.Female, ResolveKingdomGender(pKingdom, king));
        }

        private static void FinishHeirDecree(Kingdom pKingdom, string pKind, long pKingId, long pHeirId, string pNote)
        {
            InvalidateHeirPreview(pKingdom);
            LineageLedger.RecordLedgerEvent(pKingdom, pKind, pKingId, pHeirId, pNote);
            LineageLedger.RequestChronicleFlush();
            TraitLifecycle.ReconcileKingdomHeir(pKingdom);
        }

        internal static bool ClearHeirDesignation(Kingdom pKingdom)
        {
            if (ReadLong(pKingdom, DataS.designated_heir_id) == -1L
                && ReadLong(pKingdom, DataS.designated_heir_king_id) == -1L) return false;
            pKingdom.data.set(DataS.designated_heir_id, -1L);
            pKingdom.data.set(DataS.designated_heir_king_id, -1L);
            InvalidateHeirPreview(pKingdom);
            return true;
        }

        internal static void SweepHeirDesignations()
        {
            if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || World.world?.kingdoms == null) return;
            foreach (Kingdom kingdom in World.world.kingdoms)
            {
                if (kingdom == null || kingdom.data == null || kingdom.isRekt()) continue;
                long heirId = ReadLong(kingdom, DataS.designated_heir_id);
                long boundKingId = ReadLong(kingdom, DataS.designated_heir_king_id);
                if (heirId == -1L && boundKingId == -1L) continue;

                // 空悬仍可能在等待本次即位，继续用故王快照核对敕令。
                long currentOrOutgoingId = kingdom.king?.data?.id ?? ReadLong(kingdom, DataS.last_king_id);
                long boundHeir = SuccessionKernel.ResolveDesignatedHeirId(
                    PolityStateStore.Read(kingdom), currentOrOutgoingId, boundKingId, heirId);
                Actor heir = boundHeir > 0L ? World.world.units.get(boundHeir) : null;
                if (boundHeir > 0L)
                {
                    ResolveLaws(kingdom, kingdom.king, out GenderLaw gender, out DescentLaw descent);
                    KingdomCandidate candidate = BuildKingdomCandidate(heir, kingdom, currentOrOutgoingId, descent, gender);
                    var request = new KingdomSuccessionRequest { PreviousId = currentOrOutgoingId, Gender = gender, Descent = descent };
                    if (SuccessionKernel.EligibleKingTier(candidate, request) > 0) continue;
                }

                ClearHeirDesignation(kingdom);
                LineageLedger.RecordLedgerEvent(kingdom, "HeirRevoked", boundKingId, heirId, "敕储失效");
                LineageLedger.RequestChronicleFlush();
            }
        }

        // ── 王储预览缓存（P0-2）────────────────────────────────────

        private sealed class HeirPreview
        {
            public int Year;
            public long KingId;
            public Actor Heir;
        }

        private static readonly Dictionary<long, HeirPreview> HeirPreviews =
            new Dictionary<long, HeirPreview>();

        /// <summary>清某一国的王储缓存（换王、立君、该国重建时调用）。</summary>
        internal static void InvalidateHeirPreview(Kingdom pKingdom)
        {
            if (pKingdom == null || pKingdom.data == null) return;
            HeirPreviews.Remove(pKingdom.data.id);
        }

        /// <summary>国家注销：条目随国家一起删，别让缓存攥着已销毁的 Actor（N2）。</summary>
        internal static void ForgetHeirPreview(long pKingdomId)
        {
            if (pKingdomId >= 0L) HeirPreviews.Remove(pKingdomId);
        }

        private static void StoreHeir(Kingdom pKingdom, Actor pHeir)
        {
            long king_id = pKingdom.hasKing() && pKingdom.king != null && pKingdom.king.data != null
                ? pKingdom.king.data.id
                : -1L;
            HeirPreview preview;
            if (!HeirPreviews.TryGetValue(pKingdom.data.id, out preview))
            {
                preview = new HeirPreview();
                HeirPreviews[pKingdom.data.id] = preview;
            }
            preview.Year = Date.getCurrentYear();
            preview.KingId = king_id;
            preview.Heir = pHeir;
        }

        /// <summary>命中返回 true（pHeir 可能为 null，表示「今年确无王储」）。</summary>
        private static bool TryGetCachedHeir(Kingdom pKingdom, out Actor pHeir)
        {
            pHeir = null;
            HeirPreview preview;
            if (!HeirPreviews.TryGetValue(pKingdom.data.id, out preview)) return false;
            // 过期条目当场删：只 return false 会把已销毁的 Actor 一直攥在字典里（N2）。
            if (preview.Year != Date.getCurrentYear())
            {
                HeirPreviews.Remove(pKingdom.data.id);
                return false;
            }

            long king_id = pKingdom.hasKing() && pKingdom.king != null && pKingdom.king.data != null
                ? pKingdom.king.data.id
                : -1L;
            if (preview.KingId != king_id)
            {
                HeirPreviews.Remove(pKingdom.data.id);
                return false;
            }

            Actor heir = preview.Heir;
            // 缓存的王储必须仍然活着、仍在本国；否则当场重算（死人不当继承人）。
            if (heir != null
                && (heir.data == null || !heir.isAlive() || heir.isRekt()
                    || !heir.hasKingdom() || heir.kingdom != pKingdom))
            {
                HeirPreviews.Remove(pKingdom.data.id);
                return false;
            }

            pHeir = heir;
            return true;
        }

        /// <summary>
        /// setKing 闸门（方案 8.3）：只放行事务内的立君、读档恢复与开国；
        /// 其余调用一律按礼制审查——法度性别不合的人，写入被拒，
        /// 王位继续空悬，等 execute 的下一轮接管。
        /// </summary>
        public static bool AllowSetKing(Kingdom pKingdom, Actor pActor, bool pFromLoad)
        {
            if (pKingdom == null || pKingdom.data == null) return true;
            if (pActor == null || pActor.data == null) return true;
            if (pFromLoad) return true;
            if (SuccessionEffects.InTransaction(pKingdom, pActor)) return true;
            if (!PoliticalEligibility.CanHoldOffice(pActor)) return false;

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

            return true;
        }

        /// <summary>
        /// 组装王位继承请求：锚定前任（临时法统走宗祧锚点，D62 口径不变）、
        /// 固化法度、收血亲/领主/择贤三个候选池、群雄逐鹿一次门。
        /// pPreview 时不查群雄逐鹿门、不落标记。
        /// </summary>
        private static bool TryBuildKingdomRequest(Kingdom pKingdom, Actor pExcludeActor, bool pPreview,
            out KingdomSuccessionRequest pRequest, out long pPreviousId, bool pSeedPrevious = true)
        {
            pRequest = null;
            pPreviousId = -1L;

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
                if (pSeedPrevious) SeedPrevious(previous_id, previous, pKingdom, anchor);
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
            long reigningId = pKingdom.king?.data?.id ?? previous_id;
            if (reigningId == previous_id)
                request.DesignatedHeirId = SuccessionKernel.ResolveDesignatedHeirId(request.Polity, previous_id,
                    ReadLong(pKingdom, DataS.designated_heir_king_id), ReadLong(pKingdom, DataS.designated_heir_id));
            request.Candidates = previous_id > 0L
                ? CollectKingdomCandidates(pKingdom, previous_id, descent, gender)
                : new List<KingdomCandidate>();

            if (!pPreview)
            {
                request.Lords = CollectLords(pKingdom);
                request.Sages = CollectSages(pKingdom);
            }

            // v1.35：绝嗣不再在即位 tick 裂国（宪法 5.5）。空悬到期由 ApplyVacancyLimit 统一
            // 决定分地／摄政／并入，旧的一次门只保留给那一条路径。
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
            long pPreviousId, DescentLaw pDescent, GenderLaw pGender)
        {
            List<KingdomCandidate> result = new List<KingdomCandidate>();
            HashSet<long> seen = new HashSet<long>();

            List<Actor> alive = World.world.units.units_only_alive;
            for (int i = 0; i < alive.Count; i++)
            {
                KingdomCandidate candidate = BuildKingdomCandidate(alive[i], pKingdom, pPreviousId, pDescent, pGender);
                if (candidate != null && seen.Add(candidate.Id)) result.Add(candidate);
            }

            return result;
        }

        private static KingdomCandidate BuildKingdomCandidate(Actor pActor, Kingdom pKingdom,
            long pPreviousId, DescentLaw pDescent, GenderLaw pGender)
        {
            if (pActor == null || pActor.data == null) return null;

            long id = pActor.data.id;
            if (id <= 0L || id == pPreviousId || pActor.kingdom != pKingdom) return null;

            // 纯字段前置筛：这几条在 KingEligible 里与档位无关地必判不合格，证明再好也进不了池。
            // 幼主不在这里挡——KingTier 明确「不因未成年降档」，成年只是同档并列时的次序。
            if (!pActor.isAlive() || pActor.isRekt()) return null;
            if (!PoliticalEligibility.CanHoldOffice(pActor) || !pActor.isUnitFitToRule() || pActor.isKing()) return null;
            if (!SuccessionKernel.SexAllowed(pActor.data.sex == ActorSex.Female, pGender)) return null;

            GenealogyProof proof = GenealogyArchive.Prove(pPreviousId, id, pDescent);
            if (proof.Kind != RelationKind.Direct && proof.Kind != RelationKind.Collateral) return null;

            KingdomCandidate candidate = new KingdomCandidate();
            candidate.Id = id;
            candidate.Generation = pActor.data.generation;
            candidate.Female = pActor.data.sex == ActorSex.Female;
            candidate.Adult = pActor.isAdult();
            candidate.Alive = true;
            candidate.Eligible = true;
            candidate.InKingdom = true;
            candidate.Proof = proof;
            FillPathFacts(candidate);

            return candidate;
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
            else if (pChiefId == ReadClanLong(pClan, DataS.last_chief_id))
            {
                // 三个 last_chief_* 快照只属于「上一任宗子」；回填到的锚点若不是他，
                // 沿用快照就会把上一任的父母安到别人头上（宪法 11.25.5）。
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
        }

        /// <summary>
        /// 摄理池排序（宪法 6.4.1）：距离 → 可靠出生序 → 成人 → id，只取第一名。
        /// </summary>
        private static List<long> RankActing(List<ActingPick> pPicks)
        {
            pPicks.Sort(delegate(ActingPick pA, ActingPick pB)
            {
                // 相对同一合法锚点：距离、可靠出生序、成人、id。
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

            List<long> result = new List<long>(pPicks.Count);
            for (int i = 0; i < pPicks.Count; i++) result.Add(pPicks[i].Id);
            return result;
        }

        /// <summary>
        /// 把证明路径上的嫡庶与出生序填进候选（王位排序用）。
        /// Prove 的返回值已由 Accept 规范化，这里不再逐边复核第二遍。
        /// </summary>
        private static void FillPathFacts(KingdomCandidate pCandidate)
        {
            GenealogyPathFacts facts = GenealogyPathFacts.BuildVerified(
                GenealogyArchive.Repository, pCandidate.Proof);
            pCandidate.PathConsort = facts.Consorts;
            pCandidate.PathBirthOrder = facts.Orders;
            pCandidate.ConsortClass = facts.ConsortClass;
            pCandidate.BirthOrder = facts.BirthOrder;
        }

        /// <summary>
        /// 宗祧与摄理共用一次取证（宪法 6.4.1 / 6.4.2）：本族每人只对前任 Prove 一次，
        /// 两个池从同一份证明派生。原先两池各扫一遍全活人、各 Prove 一遍，
        /// 而且宗祧池先给已被族法排除性别的人取证，再在核心里丢掉。
        /// 宗祧只认「相对前任的纵向关系」，房秩由路径数组给内核。
        /// </summary>
        private static void CollectClanPools(Clan pClan, long pPreviousId, GenderLaw pGender,
            DescentLaw pDescent, List<ChiefCandidate> pChiefs, List<ActingPick> pActing)
        {
            List<Actor> members = CollectClanMembers(pClan);

            for (int i = 0; i < members.Count; i++)
            {
                Actor member = members[i];
                if (member == null || member.data == null) continue;
                if (member.data.id == pPreviousId) continue;
                if (!member.isAlive() || member.isRekt() || !PoliticalEligibility.CanHoldOffice(member)) continue;
                // 性别挡在取证之前：宗祧与摄理同一条族法（ChiefEligible 与摄理池都用它）。
                if (!SuccessionKernel.SexAllowed(member.data.sex == ActorSex.Female, pGender))
                    continue;

                GenealogyProof proof = GenealogyArchive.Prove(pPreviousId, member.data.id, pDescent);
                if (proof.Kind != RelationKind.Direct && proof.Kind != RelationKind.Collateral)
                    continue;

                GenealogyPathFacts facts = GenealogyPathFacts.BuildVerified(
                    GenealogyArchive.Repository, proof);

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
                pChiefs.Add(candidate);

                ActingPick pick = new ActingPick();
                pick.Id = member.data.id;
                pick.Distance = proof.UpDepth + proof.DownDepth;
                pick.BirthOrder = facts.BirthOrder;
                pick.Adult = member.isAdult();
                pActing.Add(pick);
            }
        }

        /// <summary>领主候选 = 本国各城现任城主（一人至多领一城，排序键退化为 id）。</summary>
        private static List<LordCandidate> CollectLords(Kingdom pKingdom)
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
                lord.CityId = city.getID();
                lord.Warriors = city.countWarriors();
                lord.Female = leader.data.sex == ActorSex.Female;
                lord.Adult = leader.isAdult();
                lord.Alive = true;
                lord.PoliticalIneligible = !PoliticalEligibility.CanHoldOffice(leader);
                lords.Add(lord);
            }

            return lords;
        }

        /// <summary>
        /// 择贤候选 = 本国存活成年文明成员。四维一律取 Actor.stats 原值，
        /// 公式与平票次序在内核里（宪法 11.10.2/11.10.3）。
        /// </summary>
        private static List<SageCandidate> CollectSages(Kingdom pKingdom)
        {
            List<SageCandidate> sages = new List<SageCandidate>();

            List<Actor> alive = World.world.units.units_only_alive;
            for (int i = 0; i < alive.Count; i++)
            {
                Actor actor = alive[i];
                if (actor == null || actor.data == null) continue;
                if (actor.kingdom != pKingdom) continue;
                if (!actor.isAlive() || actor.isRekt()) continue;
                if (!actor.isAdult() || !PoliticalEligibility.CanHoldOffice(actor)) continue;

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
                sages.Add(sage);
            }

            return sages;
        }

        // ------------------------------------------------------------------
        // P4 宗祧与分宗调度（事件脏集 + 每 10 游戏年巡检 + 每 60 年/读档全量复算）
        // ------------------------------------------------------------------

        // 队列入、集合去重：每年只处理前 MAX 支，剩下的留到下一游戏年，
        // 不因为 HashSet 的固定桶序让同一批大族年年饿死后面的族。
        private static readonly Queue<long> DirtyClanQueue = new Queue<long>();
        private static readonly HashSet<long> DirtyClanSet = new HashSet<long>();

        // 年度批内待办：年度 tick 只从脏队列里挑出这一年要巡检的族（上限见下），
        // 逐族的重活（宗子刷新 + 分宗判定，单族约 10–15 ms）交给帧泵在随后几帧里做完。
        // 旧做法在 tick 里连着跑完 24 族，实测 438–472 ms 主线程停顿（2026-11-21 巡检）。
        private static readonly Queue<long> PendingClanSweeps = new Queue<long>();

        private static readonly HashSet<long> PendingKingdoms = new HashSet<long>();

        // 空悬国每年最多提前解封一次（P0-3）：出生、城主更替等事件一年里成百上千，
        // 若每个事件都解封，空悬国会反复重跑全图候选池。年度兜底仍由 OnGameYear 清表给出。
        private static readonly HashSet<long> KingdomUnblockedThisYear = new HashSet<long>();

        /// <summary>空悬过期但无法执行的国，每国每次空悬只记一条（有人即位即清，见 RefreshRoyalClanAfterCommit）。</summary>
        private static readonly HashSet<long> KingdomVacancyExpired = new HashSet<long>();
        private static readonly HashSet<long> ChiefBlocked = new HashSet<long>();

        /// <summary>无地之国：每国只在首次发现（记年）时提示一条，注销时再记一条（宪法 5.6）。</summary>
        private static readonly HashSet<long> LandlessLogged = new HashSet<long>();

        // 今年已经被「新成员事件」解除过一次封锁的族：无宗子的族每年最多让 ClanManager
        // 重算一次（OnGameYear 统一清封锁），不因为族里每次出生/成年/死亡都拉一次全图重扫。
        private static readonly HashSet<long> ChiefUnblockedThisYear = new HashSet<long>();

        // 处理脏族时抛过异常的族：只报一次日志，避免同一条失败每年刷屏。
        private static readonly HashSet<long> DirtyFaultLogged = new HashSet<long>();

        // 族 id → 最近一次分宗所在的巡检周期（宪法 8.5.2：每族每周期最多 1 支）。
        private static readonly Dictionary<long, int> LastSplitPeriod = new Dictionary<long, int>();

        // 巡检节拍（宪法 8.5.2）：周期号去重，不用累计计数，读档重放也不会重复分宗。
        // _loadRecalcPending 在换图/读档后置真，让第一年补一次全量复算（旧档脏状态不可知）。
        private static int _lastSweepPeriod = -1;
        private static int _lastFullRecalcYear = -1;
        private static bool _loadRecalcPending = true;

        private const int MAX_DIRTY_CLANS_PER_YEAR = 24;

        /// <summary>事件只把氏族放进脏集；真正的分宗在每游戏年统一处理。</summary>
        public static void MarkClanDirty(Clan pClan)
        {
            if (pClan == null || pClan.data == null || pClan.isRekt()) return;

            long id = pClan.getID();
            if (DirtyClanSet.Add(id)) DirtyClanQueue.Enqueue(id);

            // 族里有人出生/入族/成年/死亡：可能出现了合法宗子或合法摄理人，
            // 解除「无宗子」封锁重新算——但每族每年只解一次：事件在一年里会有很多次
            // （每次出生、成年、死亡都标脏），无条件解除等于让封锁失效，ClanManager
            // 每 tick 都把该族拉去全图重扫。年度维护在 OnGameYear 里统一清一次。
            if (ChiefBlocked.Contains(id) && ChiefUnblockedThisYear.Add(id)) ChiefBlocked.Remove(id);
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
            PendingClanSweeps.Clear();
            PendingKingdoms.Clear();
            KingdomUnblockedThisYear.Clear();
            MagistrateService.ResetYear();
            ClanMemberCounts.Clear();
            ClanMemberCountYear = int.MinValue;
            HeirPreviews.Clear();
            ChiefBlocked.Clear();
            ChiefUnblockedThisYear.Clear();
            DirtyFaultLogged.Clear();
            LastSplitPeriod.Clear();
            ChiefTransfers.Clear();
            NoChiefReason.Clear();
            NoChiefLogged.Clear();
            no_split_reported.Clear();
            _lastSweepPeriod = -1;
            _lastFullRecalcYear = -1;
            _loadRecalcPending = true;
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
            long id = pKingdom.data.id;
            // 没被封就不消耗配额：立君等调用是常态，不能把当年的唯一一次提前解封用掉。
            if (!PendingKingdoms.Contains(id)) return;
            // 每国每年最多提前解封一次（与 ChiefUnblockedThisYear 同一套年配额口径）：
            // 空悬国会因此每年最多评估两次（一次事件触发、一次年度兜底），而不是每个出生都重跑。
            if (!KingdomUnblockedThisYear.Add(id)) return;
            PendingKingdoms.Remove(id);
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
        /// 清零 Pending 重试封锁；到巡检周期就把超软水位的族放进脏集；
        /// 每 60 游戏年与每次读档后的第一年做一次全量复算；最后挑出今年要巡检的脏族
        /// （逐族执行由帧泵 PumpPendingClanSweep 摊到随后几帧，不在这一个 tick 里跑完）。
        /// 不做每帧扫描（宪法 8.5.2 / 11.9.1(6)）。
        /// </summary>
        public static void OnGameYear()
        {
            // 年度兜底：即便没有出生/成年/死亡/城主事件，空悬王国也会重新问一次内核。
            PendingKingdoms.Clear();
            KingdomUnblockedThisYear.Clear();
            // 太守任命同样按年给一次重算机会：去年没合格人选的城，今年人口变了要能补上。
            MagistrateService.ResetYear();

            // 年度维护：解除上一年的「无宗子」封锁，让 ClanManager 每年最多重试一次。
            // 不能靠每个活人每年 MarkClanDirty 来解除——那会把脏集塞满、把 10 年巡检
            // 退化成 FIFO；真正的分宗仍由事件 + 巡检 + 60 年复算驱动（宪法 8.5.2）。
            // MarkClanDirty 里的解除同样按年配额（ChiefUnblockedThisYear），这里一并清零。
            ChiefBlocked.Clear();
            ChiefUnblockedThisYear.Clear();

            int year = Date.getCurrentYear();
            bool full_recalc = _loadRecalcPending ||
                ClanSweepCore.FullRecalcDue(year, Config.ClanFullRecalcIntervalYears,
                    _lastFullRecalcYear);

            if (full_recalc)
            {
                // 全量复算：活族全部入脏集，证明重算后再由每族上限决定分不分。
                using (PerfProbe.Measure("Yearly.MarkClans"))
                using (YearlyPerfDump.Sub(YearlyPerfDump.SegKernelMark)) MarkAllClans();
                _lastFullRecalcYear = year;
                _loadRecalcPending = false;
                _lastSweepPeriod = ClanSweepCore.PeriodIndex(year, Config.ClanSweepIntervalYears);
            }
            else if (ClanSweepCore.PeriodDue(year, Config.ClanSweepIntervalYears, _lastSweepPeriod))
            {
                // 常规巡检：只把「人已过软水位」的族标脏，没超的族不重算证明。
                using (PerfProbe.Measure("Yearly.MarkClans"))
                using (YearlyPerfDump.Sub(YearlyPerfDump.SegKernelMark)) MarkClansOverSoft();
                _lastSweepPeriod = ClanSweepCore.PeriodIndex(year, Config.ClanSweepIntervalYears);
            }

            // 这里只挑选、不算证明：逐族的宗子刷新与分宗判定交给帧泵（PumpPendingClanSweep）
            // 在随后几帧摊开做。所以本段几乎为零，脏族耗时记在帧泵里；
            // YearlyPerfDump 按年切行，帧泵的耗时因此落在下一年的那一行。
            using (PerfProbe.Measure("Yearly.SelectDirtyClans"))
            using (YearlyPerfDump.Sub(YearlyPerfDump.SegKernelDirty)) SelectDirtyClansForSweep();
        }

        /// <summary>
        /// 一次遍历统计各活族的活人数（族籍真相），避免每族各扫一遍全世界（O(N×C)）。
        /// 键用 Clan 引用；同一个族对象在一个世界里唯一。
        /// </summary>
        private static Dictionary<Clan, int> CountLivingByClan()
        {
            Dictionary<Clan, int> counts = new Dictionary<Clan, int>();
            List<Actor> alive = World.world.units.units_only_alive;
            for (int i = 0; i < alive.Count; i++)
            {
                Actor actor = alive[i];
                if (actor == null || actor.data == null || actor.isRekt()) continue;

                Clan clan = actor.clan;
                if (clan == null || clan.data == null || clan.isRekt()) continue;

                int count;
                counts.TryGetValue(clan, out count);
                counts[clan] = count + 1;
            }

            return counts;
        }

        /// <summary>常规巡检：活人数达到软水位的族才需要重算证明（宪法 8.5.2）。</summary>
        private static void MarkClansOverSoft()
        {
            Dictionary<Clan, int> counts = CountLivingByClan();
            foreach (KeyValuePair<Clan, int> pair in counts)
            {
                Clan clan = pair.Key;
                if (!IsUsableClan(clan)) continue;
                if (!ClanSweepCore.ShouldSweep(pair.Value, clan.getMaxMembers())) continue;
                MarkClanDirty(clan);
            }
        }

        /// <summary>全量复算：所有有活人的族都重算一遍（每 60 年 / 读档后首年）。</summary>
        private static void MarkAllClans()
        {
            Dictionary<Clan, int> counts = CountLivingByClan();
            foreach (KeyValuePair<Clan, int> pair in counts)
            {
                if (!IsUsableClan(pair.Key)) continue;
                MarkClanDirty(pair.Key);
            }
        }

        /// <summary>
        /// 年度挑选：只把这一年要巡检的族从脏队列搬进待办（上限 MAX_DIRTY_CLANS_PER_YEAR），
        /// 不在这里算证明。逐族的宗子刷新与分宗判定由 <see cref="PumpPendingClanSweep"/>
        /// 在随后的帧里每帧一族做完——单族 10–15 ms，一次跑满 24 族就是 0.4 s 的主线程停顿
        /// （2026-11-21 巡检实测 seg.kernel_dirty max 548 ms）。
        /// 分宗年号取自当前游戏年，批跨的是帧不是年，分宗仍落在同一年。
        /// </summary>
        private static void SelectDirtyClansForSweep()
        {
            // 上一年的批还没走完（暂停、掉帧、热重载）：原样退回脏队列，
            // 由今年的挑选统一重排，避免两批同时占当年的名额。
            while (PendingClanSweeps.Count > 0) RequeueDirtyClan(PendingClanSweeps.Dequeue());

            if (DirtyClanQueue.Count == 0) return;

            int limit = DirtyClanQueue.Count < MAX_DIRTY_CLANS_PER_YEAR
                ? DirtyClanQueue.Count
                : MAX_DIRTY_CLANS_PER_YEAR;

            for (int i = 0; i < limit; i++)
            {
                // id 留在 DirtyClanSet 里直到这一族真正处理完：待办期间再标脏不会重复入队
                // （那一族本来马上要重算，重算的就是最新状态）。
                PendingClanSweeps.Enqueue(DirtyClanQueue.Dequeue());
            }

            // 超预算的留在队列里，下一游戏年继续；不在一帧里把整张地图的证明跑完。
        }

        /// <summary>把 id 放回脏队列队尾（集合里已有也照样入队一次，出队时再清）。</summary>
        private static void RequeueDirtyClan(long pId)
        {
            DirtyClanSet.Add(pId);
            DirtyClanQueue.Enqueue(pId);
        }

        /// <summary>
        /// 年度批的帧泵（before_mapbox_update 每帧一次）：取一族做宗子刷新 + 分宗判定。
        /// 只在有待办时才有开销，其余帧是一次队列计数判断。
        /// 君统快照按族现算，不跨帧复用：批跨多帧，复用会让后几族按上一帧的王位判定，
        /// 而王位在帧间可能已经换了人。
        /// </summary>
        internal static void PumpPendingClanSweep()
        {
            if (PendingClanSweeps.Count == 0) return;

            // 换图/读档中途：整批退回脏队列（不丢工作），世界就绪后由下一年的挑选重排；
            // 换了世界时这些 id 查不到，出队时会自然丢弃。
            if (World.world == null || World.world.clans == null)
            {
                while (PendingClanSweeps.Count > 0) RequeueDirtyClan(PendingClanSweeps.Dequeue());
                return;
            }

            long id = PendingClanSweeps.Dequeue();
            DirtyClanSet.Remove(id);

            Clan clan = World.world.clans.get(id);
            if (clan == null || clan.data == null || clan.isRekt()) return;
            if (!IsUsableClan(clan)) return;

            // 单族失败不能吃掉当年剩下的名额：异常时把 id 放回队尾（下一年重试）并记一次日志。
            try
            {
                using (YearlyPerfDump.Sub(YearlyPerfDump.SegKernelDirty))
                {
                    YearlyPerfDump.NoteDirtyClan();
                    using (YearlyPerfDump.Sub(YearlyPerfDump.SegKernelChief)) RefreshClanChief(clan);
                    using (YearlyPerfDump.Sub(YearlyPerfDump.SegKernelSplit)) TrySplitBranches(clan);
                }
            }
            catch (Exception pError)
            {
                if (DirtyFaultLogged.Add(id))
                {
                    ModClass.LogWarning("[CN_Lineage] 处理脏族失败，" + clan.data.name + "（#" + id +
                        "）：" + pError.GetType().Name + " " + pError.Message + "；下一年重试。");
                }
                MarkClanDirty(clan);
            }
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
            // 宪法 8.1.5：「满」是活人数达到软水位，不再用 Clan.isFull()（它读 clan.units 脏缓存）。
            request.OriginFull = IsUsableClan(pOrigin) && IsOverSoftLimit(pOrigin);
            request.HasBranchClan = IsUsableClan(pBranch);
            request.BranchFull = IsUsableClan(pBranch) && IsOverSoftLimit(pBranch);
            request.EligibleAsFounder = false;
            request.IsLegitFounder = false;

            if (pActor == null || pActor.data == null)
            {
                return PatriarchalConstitution.DecideClanFounding(request);
            }

            request.ActorId = pActor.data.id;
            request.Female = pActor.data.sex == ActorSex.Female;
            request.HasClan = pActor.hasClan();
            pActor.data.get(DataS.ever_clan, out int ever_clan, 0);
            request.EverHadClan = ever_clan != 0;

            GenderLaw gender = GenderLaw.MaleOnly;
            LineageContext context;
            if (PatriarchalContextResolver.TryResolveExisting(pActor, out context))
            {
                gender = context.Gender;
            }

            bool sex_matches = SuccessionKernel.SexAllowed(request.Female, gender);
            request.IsKing = pActor.isKing();
            request.EligibleAsFounder = CanFoundClan(pActor) && sex_matches &&
                                        ClanSweepCore.MeetsFoundingAge(pActor.isAdult(), request.IsKing) &&
                                        pActor.hasKingdom() && pActor.kingdom != null &&
                                        pActor.kingdom.isCiv();
            // 宪法 8.3.7：实际在任太守另有立根族资格，不冒充太祖；本宗/别支仍先分流。
            request.IsLegitFounder = IsLegitFounder(pActor);
            request.IsCityLeader = pActor.isCityLeader() && pActor.city.kingdom == pActor.kingdom;
            request.IsMilitaryOfficer = !request.IsKing && MilitaryOfficerService.IsCurrent(pActor);

            return PatriarchalConstitution.DecideClanFounding(request);
        }

        // ------------------------------------------------------------------
        // 宗祧与分宗（Task 8）
        // ------------------------------------------------------------------

        /// <summary>
        /// 宗子选择的唯一入口。所有氏族独立依宗祧法度评估，王位不覆盖合法宗子。
        /// 返回值仅表示请求是否可处理；空位也由本入口处理，调用方始终拦截原版。
        /// </summary>
        private static readonly Dictionary<long, ChiefDecision> ChiefTransfers = new Dictionary<long, ChiefDecision>();

        public static bool TrySelectClanChief(Clan pClan, Actor pExcludeActor, out Actor pResult)
        {
            pResult = null;
            if (!IsUsableClan(pClan) || pClan.data == null) return false;
            Actor current = pClan.getChief();
            bool preview = current != null && current.data != null && current.isAlive();
            ChiefDecision decision = EvaluateClanChief(pClan, pExcludeActor);
            long id = decision.Outcome == ChiefOutcome.Chief ? decision.ChiefId : decision.ActingId;
            if (id > 0) pResult = World.world.units.get(id);
            if (!preview)
            {
                ChiefTransfers[pClan.getID()] = decision;
                // 只要重新有人在位（宗子或摄理），视作离开空位：下一次空位重新记一条。
                if (decision.Outcome != ChiefOutcome.Vacant) VacancyLogged.Remove(pClan.getID());
                if (decision.Outcome == ChiefOutcome.Chief) ClearNoChief(pClan);
                else NoteNoChief(pClan, decision.Reason);
                if (decision.Outcome == ChiefOutcome.Vacant) ChiefBlocked.Add(pClan.getID());
            }
            return true; // 已处理；Vacant 也禁止交回原版。
        }

        private static ChiefDecision EvaluateClanChief(Clan pClan, Actor pExcludeActor)
        {
            if (ChiefBlocked.Contains(pClan.getID()))
                return ChiefDecision.Of(ChiefOutcome.Vacant, "CHIEF_BLOCKED");
            long previousId = ReadClanLong(pClan, DataS.last_chief_id);
            Actor previous = previousId > 0 ? World.world.units.get(previousId) : null;
            Actor current = pClan.getChief();
            if (previousId <= 0 && current != null && current.data != null && !IsActingChief(pClan, current))
            {
                previous = current;
                previousId = current.data.id;
            }
            if (previousId <= 0 && pExcludeActor != null && pExcludeActor.data != null &&
                !IsActingChief(pClan, pExcludeActor))
            {
                previous = pExcludeActor;
                previousId = previous.data.id;
            }
            long founderId = pClan.data.founder_actor_id;
            // 首任只允许可考始祖本人成为宗子，不把原版挑人追认为合法。
            if (previousId <= 0)
            {
                Actor founder = founderId > 0 ? World.world.units.get(founderId) : null;
                if (founder != null && founder.data != null && founder.isAlive() && !founder.isRekt() &&
                    founder.clan == pClan && CanFoundClan(founder))
                    return new ChiefDecision { Outcome = ChiefOutcome.Chief, ChiefId = founderId, Reason = "FOUNDER" };
            }
            if (previousId <= 0)
            {
                // 锚点回填（宪法 6.4.7）：last_chief_id 缺失时，按原版 past_chiefs 找回可考宗子。
                Actor anchor;
                previousId = BackfillChiefAnchor(pClan, out anchor);
                previous = anchor;
            }
            SeedClanChief(previousId, previous, pClan);
            GenderLaw gender;
            DescentLaw descent;
            ResolveClanLaws(pClan, previous, out gender, out descent);
            if (previousId <= 0)
            {
                // 连锚点都没有：仍要有人在位，走兜底摄理（宪法 6.4.6）。
                return FallbackChief(pClan, 0L, gender, "NO_ANCHOR_FALLBACK", "NO_LEGAL_ANCHOR");
            }
            List<ChiefCandidate> chiefs = new List<ChiefCandidate>();
            List<ActingPick> acting = new List<ActingPick>();
            CollectClanPools(pClan, previousId, gender, descent, chiefs, acting);
            ChiefDecision decision = SuccessionKernel.SelectChief(new ChiefRequest {
                PreviousId = previousId, Gender = gender, Descent = descent,
                Candidates = chiefs,
                ActingCandidates = RankActing(acting)
            });
            if (decision.Outcome != ChiefOutcome.Vacant) return decision;

            // 入继先于摄理（宪法 6.6 / 9.3.1，v1.41）：宗祧无合法候选人时，先直系小宗、
            // 再根宗其他支迎立昭穆相当者入大宗。入继者即真宗子（6.6.4），不再交内核二次排序：
            // 宗祧档位只认「相对前任宗子」的纵向亲等，跨支入继者必然落榜，重排只会落回摄理。
            if (Config.EnableClanAdoption)
            {
                Actor adopted = TryAdoptHeir(pClan, previousId, previous, gender, descent);
                if (adopted != null && adopted.data != null)
                {
                    return new ChiefDecision {
                        Outcome = ChiefOutcome.Chief,
                        ChiefId = adopted.data.id,
                        Tier = 0,
                        TierName = "入继",
                        Reason = "ADOPTED_HEIR"
                    };
                }
            }

            // 池空不是「没人可当」：无血缘可证时也让尊长摄理，香火不断（宪法 6.4.6）。
            return FallbackChief(pClan, previousId, gender, "SENIOR_FALLBACK", decision.Reason);
        }

        /// <summary>
        /// 宗祧入继（宪法 6.6，v1.41）：大宗无合法候选人时，先从直系小宗、再从根宗其他支
        /// 迎立昭穆相当者，改族籍入大宗承嗣。只动族籍与承嗣资格，不改 father_id、
        /// 不改 parent 槽、不改 founder_actor_id；无小宗可入继返回 null，交 6.4 摄理。
        /// </summary>
        private static Actor TryAdoptHeir(Clan pClan, long pPreviousId, Actor pPrevious,
            GenderLaw pGender, DescentLaw pDescent)
        {
            if (pClan == null || pClan.data == null || pPreviousId <= 0L) return null;
            if (pPrevious == null || pPrevious.data == null) return null;

            // 只有真正空位才入继：TrySelectClanChief 在现任宗子还活着时也会跑一遍评估（预览下一任），
            // 那条路径一个字节都不许改——入继要改族籍、写账，不能在预览里发生。
            Actor current = pClan.getChief();
            if (current != null && current.data != null && current.isAlive() &&
                !IsActingChief(pClan, current)) return null;

            Clan root = KinUtils.FindRootClan(pClan);
            if (root == null || root.data == null) return null;
            long root_founder = root.data.founder_actor_id;
            if (root_founder <= 0L || !GenealogyArchive.ContainsNode(root_founder)) return null;

            // 昭穆以大宗始祖为根的世次为准（宪法 6.6.3）：前任宗子不可考就不入继，
            // 宁可按 6.4 摄理，也不猜一个世次相当的人。
            GenealogyProof previous_proof = GenealogyArchive.Prove(root_founder, pPreviousId, pDescent);
            if (previous_proof.Kind != RelationKind.Direct || previous_proof.DownDepth < 1) return null;
            int previous_generation = LineageRuleCore.GenerationRank(previous_proof.DownDepth);

            HeirGenderMode mode = ToHeirMode(pGender);
            Actor adopted;
            // 来源分档（宪法 6.6.2）：直系小宗有人就不再往根宗找。
            if (!TryFindAdoptionCandidate(pClan, root, root_founder, previous_generation, pDescent, mode, true, null, pPreviousId, out adopted) &&
                !TryFindAdoptionCandidate(pClan, root, root_founder, previous_generation, pDescent, mode, false, null, pPreviousId, out adopted))
                return null;
            if (adopted == null || adopted.data == null) return null;

            CommitAdoption(pClan, adopted, pPreviousId, previous_generation + 1, string.Empty);
            return adopted;
        }

        /// <summary>
        /// 入继的动作只有四项（宪法 6.6.4）：改族籍、记原族于 adopted_from_clan、
        /// 记昭穆世次于 adopted_generation、账本记 AdoptedHeir。
        /// 宗祧与君统共用这一处写侧，免得两边漂移成两套口径。
        /// 世次是给世系图的占位用的：入继者不进谱（不改 father_id），没有这条就画不出他在第几世。
        /// </summary>
        private static void CommitAdoption(Clan pTarget, Actor pAdopted, long pPreviousId,
            int pGeneration, string pNoteSuffix)
        {
            long source_id = -1L;
            string source_name = string.Empty;
            Clan source = pAdopted.clan;
            if (source != null && source.data != null)
            {
                source_id = source.getID();
                source_name = string.IsNullOrEmpty(source.data.name) ? "别支" : source.data.name;
            }

            pAdopted.setClan(pTarget);   // 同宗同姓，族姓不变；ClanLineagePatch 照常归一。
            pAdopted.data.set(DataS.adopted_from_clan, source_id);
            if (pGeneration > 0) pAdopted.data.set(DataS.adopted_generation, pGeneration);
            LineageLedger.RecordClanEvent(pTarget, ClanEventKinds.AdoptedHeir, pPreviousId, pAdopted.data.id,
                "自" + source_name + "入继" + pNoteSuffix);
        }

        /// <summary>
        /// 王位入继（宪法 9.1.7，v1.41）：王位 Pending 时，先从皇家氏族的直系小宗、
        /// 再从根宗其他支迎立昭穆相当者入皇家氏族，再判一次；入继即位是 Heir，
        /// 不改 royal_clan_id、不改 dynasty_founder_id，也不是临时执政。
        /// 入继者须在本王国境内（9.1.4）。不改 SuccessionKernel / SuccessionEffects。
        /// </summary>
        private static bool TryAdoptHeirForKingdom(Kingdom pKingdom, Clan pRoyal, long pPreviousId,
            GenderLaw pGender, DescentLaw pDescent, out long pAdoptedId)
        {
            pAdoptedId = -1L;
            if (pKingdom == null || pRoyal == null || pRoyal.data == null) return false;
            if (pPreviousId <= 0L) return false;

            Clan root = KinUtils.FindRootClan(pRoyal);
            if (root == null || root.data == null) return false;
            long root_founder = root.data.founder_actor_id;
            if (root_founder <= 0L || !GenealogyArchive.ContainsNode(root_founder)) return false;

            GenealogyProof previous_proof = GenealogyArchive.Prove(root_founder, pPreviousId, pDescent);
            if (previous_proof.Kind != RelationKind.Direct || previous_proof.DownDepth < 1) return false;
            int previous_generation = LineageRuleCore.GenerationRank(previous_proof.DownDepth);

            HeirGenderMode mode = ToHeirMode(pGender);
            Actor adopted;
            if (!TryFindAdoptionCandidate(pRoyal, root, root_founder, previous_generation, pDescent, mode, true, pKingdom, pPreviousId, out adopted) &&
                !TryFindAdoptionCandidate(pRoyal, root, root_founder, previous_generation, pDescent, mode, false, pKingdom, pPreviousId, out adopted))
                return false;
            if (adopted == null || adopted.data == null) return false;

            CommitAdoption(pRoyal, adopted, pPreviousId, previous_generation + 1, "（王位）");
            pAdoptedId = adopted.data.id;
            return true;
        }

        /// <summary>在某一档来源里挑一位合格入继者；pDirectOnly 只找直系小宗（6.6.2 第一档）。</summary>
        private static bool TryFindAdoptionCandidate(Clan pClan, Clan pRoot, long pRootFounder,
            int pPreviousGeneration, DescentLaw pDescent, HeirGenderMode pGender, bool pDirectOnly,
            Kingdom pRequireKingdom, long pExcludeId, out Actor pResult)
        {
            pResult = null;
            List<Clan> clans = CollectAdoptionClans(pClan, pRoot, pDirectOnly);
            if (clans.Count == 0) return false;

            int rank = pDirectOnly ? AdoptionCore.SOURCE_DIRECT_BRANCH : AdoptionCore.SOURCE_ROOT_CLAN;
            List<AdoptionCandidate> pool = new List<AdoptionCandidate>();
            for (int i = 0; i < clans.Count; i++)
            {
                List<Actor> members = CollectClanMembers(clans[i]);
                for (int j = 0; j < members.Count; j++)
                {
                    Actor member_actor = members[j];
                    if (member_actor == null || member_actor.data == null) continue;
                    // 君统入继要求入继者在本王国境内（宪法 9.1.4、9.1.7）；宗祧不设此限。
                    if (pRequireKingdom != null)
                    {
                        if (!member_actor.hasCity() || member_actor.city == null ||
                            member_actor.city.kingdom != pRequireKingdom) continue;
                    }
                    // 前任宗子/国王本人不得被迎立来「继承自己」。
                    if (pExcludeId > 0L && member_actor.data.id == pExcludeId) continue;

                    AdoptionCandidate candidate;
                    if (!BuildAdoptionCandidate(clans[i], member_actor, pRootFounder, pDescent, rank, pGender, out candidate))
                        continue;
                    pool.Add(candidate);
                }
            }

            long id = AdoptionCore.PickBest(pool, pPreviousGeneration, pGender);
            if (id <= 0L) return false;
            pResult = World.world.units.get(id);
            return pResult != null && pResult.data != null && pResult.isAlive() && !pResult.isRekt();
        }

        /// <summary>可入继的源族：第一档只取 parent_clan_id 指向本族的直系小宗，第二档取根宗及其全部支。</summary>
        private static List<Clan> CollectAdoptionClans(Clan pClan, Clan pRoot, bool pDirectOnly)
        {
            List<Clan> result = new List<Clan>();
            if (pClan == null || World.world == null || World.world.clans == null ||
                World.world.clans.list == null) return result;

            long own_id = pClan.getID();
            List<Clan> all = World.world.clans.list;
            for (int i = 0; i < all.Count; i++)
            {
                Clan clan = all[i];
                if (clan == null || clan == pClan || clan.data == null || clan.isRekt()) continue;
                if (pDirectOnly)
                {
                    long parent_id;
                    clan.data.get(DataS.parent_clan_id, out parent_id, -1L);
                    if (parent_id != own_id) continue;
                    result.Add(clan);
                    continue;
                }
                if (IsClanWithinRoot(clan, pRoot)) result.Add(clan);
            }
            return result;
        }

        /// <summary>沿 parent_clan_id 上溯，判断该族是否挂在根宗之下（带环检测，64 层封顶）。</summary>
        private static bool IsClanWithinRoot(Clan pClan, Clan pRoot)
        {
            if (pClan == null || pRoot == null) return false;
            HashSet<long> seen = new HashSet<long>();
            Clan current = pClan;
            for (int depth = 0; depth < 64; depth++)
            {
                if (current == null || current.data == null) return false;
                if (current == pRoot) return true;
                if (!seen.Add(current.getID())) return false;
                long parent_id;
                current.data.get(DataS.parent_clan_id, out parent_id, -1L);
                if (parent_id < 0L) return false;
                current = World.world.clans.get(parent_id);
            }
            return false;
        }

        private static bool BuildAdoptionCandidate(Clan pSource, Actor pActor, long pRootFounder,
            DescentLaw pDescent, int pSourceRank, HeirGenderMode pGender, out AdoptionCandidate pCandidate)
        {
            pCandidate = default(AdoptionCandidate);
            if (pActor == null || pActor.data == null) return false;
            if (!pActor.isAlive() || pActor.isRekt() || !pActor.isAdult()) return false;
            // 与王位候选同一道通用闸门：不能治国者不入继（僵尸、现行国王等）。
            if (!PoliticalEligibility.CanHoldOffice(pActor) || !pActor.isUnitFitToRule() || pActor.isKing()) return false;

            GenealogyProof proof = GenealogyArchive.Prove(pRootFounder, pActor.data.id, pDescent);
            if (proof.Kind != RelationKind.Direct || proof.DownDepth < 1) return false;

            Actor source_chief = pSource != null ? pSource.getChief() : null;
            pCandidate.id = pActor.data.id;
            pCandidate.alive = true;
            pCandidate.adult = true;
            pCandidate.female = pActor.data.sex == ActorSex.Female;
            pCandidate.isSourceChief = source_chief != null && source_chief.data != null &&
                source_chief.data.id == pActor.data.id && !IsActingChief(pSource, source_chief);
            pCandidate.isSoleSon = IsSoleOnlySon(pActor, pGender);
            pCandidate.hasCommonAncestor = true;
            pCandidate.generation = LineageRuleCore.GenerationRank(proof.DownDepth);
            pCandidate.upDepth = proof.UpDepth;
            pCandidate.downDepth = proof.DownDepth;
            pCandidate.birthOrder = KinUtils.GetStoredBirthOrder(pActor);
            pCandidate.age = pActor.getAge();
            pCandidate.sourceRank = pSourceRank;
            return true;
        }

        /// <summary>
        /// 本生父唯一在世的男嗣（宪法 6.6.3）：出继即绝本生父之嗣，不许。
        /// 母系不判此条。只在**确证**「父只有他一个活着的男嗣」时拦：
        /// 父不可考、或谱系里根本没有这一房的下代记录，都判不出独子，按放行处理——
        /// 否则旧档缺世系时全族无人可入继，与 6.6 的用意相反。
        /// </summary>
        private static bool IsSoleOnlySon(Actor pActor, HeirGenderMode pGender)
        {
            if (pGender == HeirGenderMode.Female) return false;
            long father_id = KinUtils.GetFatherId(pActor);
            if (father_id < 0L) return false;
            IReadOnlyList<long> sons = GenealogyArchive.LegalChildren(father_id, DescentLaw.Patrilineal);
            if (sons == null || sons.Count == 0) return false;

            int living = 0;
            for (int i = 0; i < sons.Count; i++)
            {
                Actor son = World.world.units.get(sons[i]);
                if (son == null || son.data == null) continue;
                if (!son.isAlive() || son.isRekt()) continue;
                if (son.data.sex != ActorSex.Male) continue;
                living++;
            }
            // 只在他本人就是那一支唯一的活男嗣时拦；0 表示他不在父名下（谱系缺环），放行。
            return living == 1;
        }

        private static HeirGenderMode ToHeirMode(GenderLaw pGender)
        {
            switch (pGender)
            {
                case GenderLaw.MaleOnly: return HeirGenderMode.Male;
                case GenderLaw.FemaleOnly: return HeirGenderMode.Female;
                default: return HeirGenderMode.Equal;
            }
        }

        /// <summary>
        /// 兜底摄理（宪法 6.4.6）：合法候选与 6.4.1 摄理候选都空时，由本族尊长在位。
        /// 只为不断香火，不写 last_chief_id，不称宗子；族中无人可摄理才记空位事件。
        /// </summary>
        private static ChiefDecision FallbackChief(Clan pClan, long pPreviousId, GenderLaw pGender,
            string pFallbackReason, string pVacantReason)
        {
            List<Actor> members = CollectClanMembers(pClan);
            List<ChiefVacancyCore.Member> pool = new List<ChiefVacancyCore.Member>(members.Count);
            for (int i = 0; i < members.Count; i++)
            {
                Actor member = members[i];
                if (member == null || member.data == null) continue;
                if (!member.isAlive() || member.isRekt() || !PoliticalEligibility.CanHoldOffice(member)) continue;

                ChiefVacancyCore.Member pick = new ChiefVacancyCore.Member();
                pick.Id = member.data.id;
                pick.Adult = member.isAdult();
                pick.Age = member.getAge();
                pick.Female = member.data.sex == ActorSex.Female;
                pool.Add(pick);
            }

            bool relaxed;
            long id = ChiefVacancyCore.PickSenior(pool, pPreviousId, pGender, out relaxed);
            if (id <= 0L)
            {
                RecordVacancy(pClan, pPreviousId, pVacantReason);
                return ChiefDecision.Of(ChiefOutcome.Vacant, pVacantReason);
            }

            ChiefDecision decision = new ChiefDecision();
            decision.Outcome = ChiefOutcome.Acting;
            decision.ActingId = id;
            decision.Reason = string.IsNullOrEmpty(pFallbackReason) ? "SENIOR_FALLBACK" : pFallbackReason;
            return decision;
        }

        /// <summary>
        /// 锚点回填（宪法 6.4.7）：last_chief_id 缺失或不可用时，按 past_chiefs 自末向前
        /// 取第一位可考宗子作证明锚点。可考 = 账本有节点或世界里还能取到本人。
        /// </summary>
        private static long BackfillChiefAnchor(Clan pClan, out Actor pAnchor)
        {
            pAnchor = null;
            if (pClan == null || pClan.data == null) return 0L;

            List<LeaderEntry> past = pClan.data.past_chiefs;
            if (past == null || past.Count == 0) return 0L;

            List<long> ids = new List<long>(past.Count);
            for (int i = 0; i < past.Count; i++)
            {
                if (past[i] != null) ids.Add(past[i].id);
            }

            long id = ChiefVacancyCore.PickLastKnown(ids, IsKnownChiefAnchor);
            if (id <= 0L) return 0L;

            pAnchor = World.world.units.get(id);
            return id;
        }

        private static bool IsKnownChiefAnchor(long pId)
        {
            if (pId <= 0L) return false;
            if (GenealogyArchive.ContainsNode(pId)) return true;
            return World.world.units.get(pId) != null;
        }

        /// <summary>
        /// 空位事件（宪法 6.4.5）：每族每次进入空位只记一条，直到重新有人上任。
        /// 逐年记会把 800 条宗族流水挤爆，反而让 ChiefAccession 先被裁掉。
        /// </summary>
        private static void RecordVacancy(Clan pClan, long pPreviousId, string pReason)
        {
            if (pClan == null || pClan.data == null) return;

            long id = pClan.getID();
            if (!VacancyLogged.Add(id)) return;

            string reason = string.IsNullOrEmpty(pReason) ? "NO_CHIEF" : pReason;
            LineageLedger.RecordClanEvent(pClan, ClanEventKinds.ChiefVacant, pPreviousId, -1L, reason);
            UnityEngine.Debug.Log("[CN_Lineage] 宗祧空位：" + pClan.data.name + "，原因=" + reason +
                "；本族已无可摄理之人，年后再试。");
        }

        public static ChiefOutcome ConsumeChiefTransfer(Clan pClan, Actor pActor)
        {
            ChiefDecision decision;
            long clanId = pClan.getID();
            if (ChiefTransfers.TryGetValue(clanId, out decision))
            {
                ChiefTransfers.Remove(clanId);
                if (decision.Outcome == ChiefOutcome.Chief && decision.ChiefId == pActor.data.id)
                    return ChiefOutcome.Chief;
                if (decision.Outcome == ChiefOutcome.Acting && decision.ActingId == pActor.data.id)
                    return ChiefOutcome.Acting;
            }
            if (ReadClanLong(pClan, DataS.last_chief_id) == pActor.data.id &&
                !IsActingChief(pClan, pActor)) return ChiefOutcome.Chief;
            if (ReadClanLong(pClan, DataS.last_chief_id) <= 0 &&
                pClan.data.founder_actor_id == pActor.data.id && CanFoundClan(pActor))
                return ChiefOutcome.Chief;
            return ChiefOutcome.Acting; // 未经显式决定的 setChief 不能伪装成合法宗子。
        }

        public static void RefreshClanChief(Clan pClan)
        {
            if (!IsUsableClan(pClan) || pClan.data == null) return;
            Actor current = pClan.getChief();
            if (current != null && current.data != null && current.isAlive() &&
                !IsActingChief(pClan, current)) return;
            ChiefBlocked.Remove(pClan.getID());
            ChiefDecision decision = EvaluateClanChief(pClan, null);
            long id = decision.Outcome == ChiefOutcome.Chief ? decision.ChiefId : decision.ActingId;
            if (id <= 0) { ChiefBlocked.Add(pClan.getID()); return; }
            Actor next = World.world.units.get(id);
            if (next == null || next.data == null || !next.isAlive() || next.clan != pClan) return;
            if (current == next && decision.Outcome == ChiefOutcome.Acting) return;
            ChiefTransfers[pClan.getID()] = decision;
            if (decision.Outcome == ChiefOutcome.Chief) ClearNoChief(pClan);
            else NoteNoChief(pClan, decision.Reason);
            pClan.setChief(next);
        }

        public static void RefreshRoyalClanAfterCommit(Kingdom pKingdom)
        {
            // 有人即位：空悬计时与「过期已记」都作废，下一次空悬重新起算（宪法 5.5）。
            if (pKingdom != null && pKingdom.data != null) KingdomVacancyExpired.Remove(pKingdom.data.id);
            Clan royal = GetRoyalClan(pKingdom);
            if (royal != null) RefreshClanChief(royal);
        }

        /// <summary>本轮「无合法宗子」的族。内核接着从尊长里选摄理，交接时按摄理记账。</summary>
        private static readonly Dictionary<long, string> NoChiefReason = new Dictionary<long, string>();

        // 日志只在「进入无宗子状态」时报一次；摄理交接会消费 NoChiefReason，
        // 但不能因此让每次打开氏族页预览都再刷一行日志。
        private static readonly HashSet<long> NoChiefLogged = new HashSet<long>();

        // 空位事件同理：每族每次「进入空位」一条账，重新有人上任后清掉（宪法 6.4.5）。
        private static readonly HashSet<long> VacancyLogged = new HashSet<long>();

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
            VacancyLogged.Remove(id);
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
        /// 五服别族：族中旁支距始祖满五世，就不再与大宗同宗，另立小宗。
        /// pCandidate 传 null 表示由这里按礼制挑一支（世数更远 → 年龄更长 → 出生序 → id）。
        /// 返回 false 表示这次不分宗（未满五服、在宗子直系、性别/成年不合、或建族失败），
        /// 调用方不得自行迁移成员。
        /// </summary>
        public static bool TrySplitBranch(Clan pClan, Actor pCandidate, out Actor pNewChief)
        {
            pNewChief = null;
            string ignored_reason;
            return TrySplitBranchAt(pClan, pCandidate, 0, out pNewChief, out ignored_reason);
        }

        /// <summary>
        /// 宗子更替时的分宗入口：每次至多分出 MaxBranchSplitPerChief 支。
        /// 循环与计数都留在门面里，补丁只负责转发。
        /// </summary>
        public static int TrySplitBranches(Clan pClan)
        {
            if (!Config.EnableBranchSplit) return 0;
            if (!IsUsableClan(pClan) || pClan.data == null) return 0;

            // 宪法 8.5.2：每族每巡检周期最多分 1 支；到硬保险丝当年破例再试一次。
            int year = Date.getCurrentYear();
            int period = ClanSweepCore.PeriodIndex(year, Config.ClanSweepIntervalYears);
            int last_period;
            bool split_before = LastSplitPeriod.TryGetValue(pClan.getID(), out last_period);

            int soft = pClan.getMaxMembers();
            bool at_hard_limit = soft > 0 && CountMembersExact(pClan) >= ClanSweepCore.HardLimit(soft);

            if (split_before && !at_hard_limit &&
                !ClanSweepCore.SplitAllowedInPeriod(period, last_period))
            {
                return 0;
            }

            int budget = ClanSweepCore.SplitQuota(Config.MaxBranchSplitPerChief);
            int splits = 0;
            string reason = string.Empty;
            while (splits < budget)
            {
                Actor new_chief;
                if (!TrySplitBranchAt(pClan, null, splits, out new_chief, out reason)) break;
                splits++;

                // 没到硬线就只分这一支，等下一个巡检周期（8.5.2）。
                if (!at_hard_limit) break;
            }

            // 零分宗是最难自查的静默失败（Q1）：上千人、传了十几代，一支都没分出去，
            // 而界面上只说「没有分宗」。每个氏族只报一次原因，免得每次巡检刷一行。
            if (splits == 0) ReportNoSplit(pClan, reason);
            else LastSplitPeriod[pClan.getID()] = period;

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
            // 常规状态不是错误：走普通日志，免得整份 Player.log 看着像一堆报错（2026-11-20）。
            UnityEngine.Debug.Log("[CN_Lineage] 五服别族未分宗：" +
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
            if (chief == null || IsActingChief(pClan, chief))
            { pReason = "无合法宗子或摄理期间不得分宗"; return false; }
            GenderLaw gender;
            DescentLaw descent;
            ResolveClanLaws(pClan, chief, out gender, out descent);

            // 宪法 8.5.14：承嗣候补保护在未到硬保险丝时生效。人数只精确数一次，
            // 逐候选再数会把一次巡检放大成 O(n²)（上千人的族每帧跑不完）。
            bool protection = AdoptionCore.ProtectionActive(Config.EnableHeirPresumptionProtection,
                CountMembersExact(pClan), ClanSweepCore.HardLimit(pClan.getMaxMembers()));

            // 宪法 8.5.14（v1.42）：承嗣线 L(r) 每族每次巡检只算一次——以现任宗子为前任
            // 只读预览宗祧第一顺位，再取宗子到 r 的证明路径。保护关或族到硬保险丝时整条短路
            // （r 不求、逐候选的那次 IsLegalDescendant 也不做）。
            long heir_id = -1L;
            long[] heir_path = null;
            if (protection)
            {
                heir_id = PreviewFirstHeir(pClan, chief, gender, descent);
                if (heir_id > 0L)
                {
                    GenealogyProof heir_proof = GenealogyArchive.Prove(chief.data.id, heir_id, descent);
                    if (heir_proof.Kind == RelationKind.Direct ||
                        heir_proof.Kind == RelationKind.Collateral)
                    {
                        heir_path = heir_proof.Path;
                    }
                    else
                    {
                        heir_id = -1L;
                    }
                }
            }

            // 君统事实只收集一次：本次巡检的所有候选共用同一份国王/王储快照，
            // 避免逐候选预览王储。只在真正要判分宗时才建（王储预览有缓存，见 HeirPreviews）。
            long stamp_facts = YearlyPerfDump.Stamp();
            KingshipFacts kingship = CollectKingshipFacts();
            YearlyPerfDump.Mark(YearlyPerfDump.SegKernelFacts, stamp_facts);

            Actor candidate = pCandidate;
            if (candidate == null)
            {
                long stamp_find = YearlyPerfDump.Stamp();
                string find_reason;
                candidate = FindBranchCandidate(pClan, chief, founder_id, descent, pSplitsUsed,
                    kingship, protection, heir_id, heir_path, out find_reason);
                YearlyPerfDump.Mark(YearlyPerfDump.SegKernelFind, stamp_find);
                if (candidate == null)
                {
                    // 宪法 8.5.5 / 8.5.12：报「离放行最近」的那个原因（房祖不可考 / 未满五服 /
                    // 承嗣候补不分），不要再写死一句话，否则换轴有没有生效从日志看不出来。
                    // 空原因 = 连候选池都是空的，与「未满五服」是两件事，别混报。
                    pReason = string.IsNullOrEmpty(find_reason)
                        ? "族内没有在册的合法男性旁支"
                        : find_reason;
                    return false;
                }
            }

            ClanSplitRequest request;
            long stamp_build = YearlyPerfDump.Stamp();
            bool build_ok = BuildSplitRequest(pClan, chief, candidate, founder_id, descent,
                pSplitsUsed, kingship, protection, heir_id, heir_path, out request);
            YearlyPerfDump.Mark(YearlyPerfDump.SegKernelBuild, stamp_build);
            if (!build_ok)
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

        /// <summary>
        /// 宗祧第一顺位预览（宪法 8.5.14，v1.42）：以现任宗子为前任、只读跑一次 6.2 排序，
        /// 返回 r 的 id；摄理或空悬返回 -1。与 EvaluateClanChief 同池同序，但绝不写状态：
        /// 不 SeedClanChief、不 BackfillChiefAnchor、不 TryAdoptHeir、不标脏、不记事件。
        /// 摄理池传空，保证只有真正的宗祧第一顺位才算承嗣线。
        /// </summary>
        private static long PreviewFirstHeir(Clan pClan, Actor pChief, GenderLaw pGender,
            DescentLaw pDescent)
        {
            if (pClan == null || pChief == null || pChief.data == null) return -1L;

            List<ChiefCandidate> chiefs = new List<ChiefCandidate>();
            List<ActingPick> acting = new List<ActingPick>();
            CollectClanPools(pClan, pChief.data.id, pGender, pDescent, chiefs, acting);

            ChiefDecision decision = SuccessionKernel.SelectChief(new ChiefRequest {
                PreviousId = pChief.data.id,
                Gender = pGender,
                Descent = pDescent,
                Candidates = chiefs,
                ActingCandidates = new List<long>()
            });

            return decision.Outcome == ChiefOutcome.Chief ? decision.ChiefId : -1L;
        }

        /// <summary>
        /// 一次巡检用的君统快照：活文明王国 + 各自的内核预览王储。
        /// 只读，不写法统；王储由 SuccessionKernel 预览得出，不改任何状态。
        /// </summary>
        internal sealed class KingshipFacts
        {
            public readonly List<Kingdom> Kingdoms = new List<Kingdom>();
            public readonly List<Actor> Heirs = new List<Actor>();
        }

        private static KingshipFacts CollectKingshipFacts()
        {
            YearlyPerfDump.NoteFactsCall();
            KingshipFacts facts = new KingshipFacts();
            if (World.world == null || World.world.kingdoms == null) return facts;

            foreach (Kingdom kingdom in World.world.kingdoms)
            {
                if (kingdom == null || kingdom.data == null) continue;
                if (kingdom.isRekt() || !kingdom.isCiv()) continue;

                facts.Kingdoms.Add(kingdom);

                Actor heir;
                facts.Heirs.Add(TryPreviewKing(kingdom, null, out heir) ? heir : null);
            }

            return facts;
        }

        /// <summary>
        /// 君统直系（宪法 8.5.13 / 2.1.4 C2）：现任国王本人、国王的君统直系祖先与合法
        /// 单线后代、王储本人。命中者不得被分出——王位一系与宗祧独立，王位继承人不该
        /// 因为宗祧旁支的身份被迁进小宗（苗修贤一案的形状）。
        /// </summary>
        private static bool IsOnKingshipLine(Actor pCandidate, KingshipFacts pFacts)
        {
            if (pCandidate == null || pCandidate.data == null) return false;
            if (pFacts == null) return false;

            long id = pCandidate.data.id;
            for (int i = 0; i < pFacts.Kingdoms.Count; i++)
            {
                Actor king = pFacts.Kingdoms[i].king;
                if (king != null && king.data != null)
                {
                    if (king.data.id == id) return true;
                    if (IsLineAncestorOrDescendant(id, king)) return true;
                }

                Actor heir = pFacts.Heirs[i];
                if (heir != null && heir.data != null)
                {
                    if (heir.data.id == id) return true;
                    if (IsLineAncestorOrDescendant(id, heir)) return true;
                }
            }

            return false;
        }

        /// <summary>两人是否在同一条君统直线上（互为祖先或后代），法度取后者出生固化的法度。</summary>
        private static bool IsLineAncestorOrDescendant(long pCandidateId, Actor pAnchor)
        {
            if (pAnchor == null || pAnchor.data == null) return false;

            GenderLaw gender;
            DescentLaw descent;
            ResolveLineLaws(pAnchor, out gender, out descent);

            long anchor_id = pAnchor.data.id;
            if (anchor_id == pCandidateId) return true;
            if (GenealogyArchive.IsLegalDescendant(pCandidateId, anchor_id, descent)) return true;
            if (GenealogyArchive.IsLegalDescendant(anchor_id, pCandidateId, descent)) return true;
            return false;
        }

        private static bool BuildSplitRequest(Clan pClan, Actor pChief, Actor pCandidate,
            long pFounderId, DescentLaw pDescent, int pSplitsUsed, KingshipFacts pKingship,
            bool pProtectionActive, long pHeirId, long[] pHeirPath, out ClanSplitRequest pRequest)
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
            request.CandidateOnKingshipLine = IsOnKingshipLine(pCandidate, pKingship);

            // 宪法 8.5.15：房祖由「宗子↔候选」的谱系证明派生，不落任何数据键。
            // 旁支且深度自洽才算得出；算不出就是房祖不可考，宪法层 Keep（不得按始祖兜底）。
            long chief_id = pChief != null && pChief.data != null ? pChief.data.id : -1L;
            GenealogyProof relation = chief_id > 0L
                ? GenealogyArchive.Prove(chief_id, pCandidate.data.id, pDescent)
                : default(GenealogyProof);

            int house_generation = 0;
            int house_index = -1;
            bool house_known = false;
            if (relation.Kind == RelationKind.Collateral && relation.DownDepth >= 1)
            {
                if (relation.DownDepth <= proof.DownDepth)
                {
                    house_known = AdoptionCore.ResolveHouse(proof.DownDepth, relation.DownDepth,
                        out house_index, out house_generation);
                }
                else
                {
                    // 宪法 8.5.15 降级：共同祖先在始祖之上（入继 / 归宗来的宗子，D > Q），房祖不落在
                    // 本族谱系里，算不出「距房祖几世」。整族锁死在「房祖不可考」会让这类族在整个宗子
                    // 任内零分宗（入继过的族必中），故显式退回旧轴「距始祖」，不猜房祖、不按始祖兜底。
                    house_known = true;
                    house_generation = request.GenerationFromFounder;
                }
            }
            request.HouseKnown = house_known;
            request.HouseGeneration = house_generation;
            request.HouseAncestorId = house_known && relation.Path != null &&
                relation.UpDepth + 1 >= 0 && relation.UpDepth + 1 < relation.Path.Length
                    ? relation.Path[relation.UpDepth + 1]
                    : -1L;

            // 宪法 8.5.14：保护未生效（开关关 / 到硬保险丝）或没有第一顺位时整条短路，
            // 连 IsLegalDescendant 都不做。参数顺序易错：IsLegalDescendant(祖先, 后代)，
            // 要问的是「候选是不是 r 的后代」（L(r) 的后代闭包），即 r 作祖先、候选作后代。
            request.CandidateOnHeirLine = pProtectionActive && pHeirId > 0L &&
                AdoptionCore.IsOnHeirLine(pCandidate.data.id, pHeirId, pHeirPath,
                    GenealogyArchive.IsLegalDescendant(pHeirId, pCandidate.data.id, pDescent));

            // 与始祖的关系按证明填（此路径只放行 Direct），不写死，免得宪法「谱系证明不足」成死守卫。
            request.CandidateRelation = proof.Kind;
            request.CandidateFemale = false;

            pRequest = request;
            return true;
        }

        /// <summary>
        /// 挑一支分出去：世数更远 → 年龄更长 → 出生序更前 → id 更小。
        /// 世数一律取 founder→candidate 的证明深度，不用 Actor.generation。
        /// </summary>
        private static Actor FindBranchCandidate(Clan pClan, Actor pChief, long pFounderId,
            DescentLaw pDescent, int pSplitsUsed, KingshipFacts pKingship, bool pProtectionActive,
            long pHeirId, long[] pHeirPath, out string pBestReason)
        {
            pBestReason = null;
            int best_reason_generation = -1;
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
                        pKingship, pProtectionActive, pHeirId, pHeirPath, out request))
                {
                    continue;
                }

                ClanSplitDecision decision = PatriarchalConstitution.DecideClanSplit(request);
                if (decision.Kind != ClanSplitDecisionKind.Split)
                {
                    // 宪法 8.5.5：留「离放行最近」的那个失败原因（房内世次最大的候选）给调用方记日志。
                    if (request.HouseGeneration > best_reason_generation &&
                        !string.IsNullOrEmpty(decision.Reason))
                    {
                        best_reason_generation = request.HouseGeneration;
                        pBestReason = decision.Reason;
                    }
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

            // 礼制已判定该分宗，闸门不得再裁决一次（见 _ceremonial_founding 注释）。
            Clan founded;
            long split_clan_stamp = YearlyPerfDump.Stamp();
            BeginCeremonialFounding();
            try
            {
                founded = World.world.clans.newClan(pCandidate, true);
            }
            finally
            {
                EndCeremonialFounding();
            }
            YearlyPerfDump.Mark(YearlyPerfDump.SegSplitClan, split_clan_stamp);

            if (founded == null || founded.data == null) return false;

            // 防御：闸门若被改回二次裁决，newClan 会把原族当结果返回。
            // 此时继续写宗支键等于把原族改成自己的小宗（tier / parent / 名字全脏），
            // 宁可这次不分宗，也不许污染本宗。
            if (founded == pOrigin || pOrigin != null && founded.getID() == pOrigin.getID())
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 分宗建族被驳回（newClan 返回原族），" +
                    "本次不分宗：" + (pOrigin.data == null ? "?" : pOrigin.data.name));
                return false;
            }

            // 宗支 5 键只在 KinUtils.BindBranchClan 一处写（立族与分宗共用同一口径）。
            KinUtils.BindBranchClan(pOrigin, founded, pCandidate.data.generation);

            int left = MigrateBranch(pOrigin, founded, pCandidate, pDescent);
            if (left > 0)
            {
                UnityEngine.Debug.Log("[CN_Lineage] 分宗人数已满，" + left +
                    " 名后代留在原族：" + (pOrigin.data == null ? "?" : pOrigin.data.name));
            }

            long ledger_stamp = YearlyPerfDump.Stamp();
            KinUtils.RenameAsBranch(founded, pCandidate, pOrigin);

            // P5：分宗事件入账（顶层 clanEvents），便于事后核对每支是谁分出去的。
            LineageLedger.RecordClanEvent(pOrigin, ClanEventKinds.BranchSplit, pOrigin.getID(),
                founded.getID(), "别子：" + pCandidate.getName() +
                "，新族：" + founded.data.name);
            int split_year = Date.getCurrentYear();
            ChronicleEvents.RegisterForRoyalClan(pOrigin, split_year, ReignEvent.DIVISION,
                ChronicleEvents.BranchSplitText(pCandidate.getName(), founded.data.name,
                    ChronicleEvents.ActorSeed(pCandidate.getID(), split_year, "branch_split")),
                ReignTag.None);
            YearlyPerfDump.Mark(YearlyPerfDump.SegSplitLedger, ledger_stamp);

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
            long plan_stamp = YearlyPerfDump.Stamp();
            IReadOnlyList<long> descendants =
                GenealogyArchive.LegalDescendants(pCandidate.data.id, pDescent, -1);

            ClanBranchPlanner.Plan plan = ClanBranchPlanner.Build(descendants,
                CountMembersExact(pFounded), pFounded.getMaxMembers(), delegate(long id)
                {
                    Actor member = World.world.units.get(id);
                    return member != null && member.data != null && member.isAlive() && !member.isRekt() &&
                        member.clan == pOrigin;
                });
            YearlyPerfDump.Mark(YearlyPerfDump.SegSplitPlan, plan_stamp);

            long apply_stamp = YearlyPerfDump.Stamp();
            for (int i = 0; i < plan.Move.Count; i++)
            {
                Actor actor = World.world.units.get(plan.Move[i]);
                if (actor == null || actor.data == null) continue;
                if (actor.isRekt() || !actor.isAlive()) continue;
                if (!actor.hasClan() || actor.clan != pOrigin) continue;

                actor.setClan(pFounded);
            }
            YearlyPerfDump.Mark(YearlyPerfDump.SegSplitApply, apply_stamp);

            // 成批迁出后两侧人数都变了：作废缓存，下次访问重扫一次该族。
            InvalidateClanMemberCount(pOrigin);
            InvalidateClanMemberCount(pFounded);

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

        /// <summary>
        /// 族籍人数缓存（P0-1）。族籍真相仍是「活人里 actor.clan == pClan」，但出生热路径
        /// 一年数千次逐次扫全图不可接受：缓存按游戏年重建一次，出生在缓存上 +1，
        /// 立族/分家等批量迁移显式作废对应族；年内死亡不回写缓存（只会多算、不会少算，
        /// 宁可早一点标「待分家」），靠近硬保险丝时改用精确扫描兜住规则边界。
        /// </summary>
        private static int CountMembers(Clan pClan)
        {
            if (pClan == null) return 0;

            EnsureClanMemberCounts();
            int count;
            if (ClanMemberCounts.TryGetValue(pClan.getID(), out count)) return count;

            // 缓存里没有（新族、或刚被批量迁移作废）：只重扫这一族，不重建整张表。
            return CountMembersExact(pClan);
        }

        /// <summary>精确人数：扫全图并回写缓存。只在规则边界（硬保险丝、分宗规划）用。</summary>
        private static int CountMembersExact(Clan pClan)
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

            EnsureClanMemberCounts();
            ClanMemberCounts[pClan.getID()] = count;
            return count;
        }

        private static void EnsureClanMemberCounts()
        {
            int year = Date.getCurrentYear();
            if (year == ClanMemberCountYear) return;

            ClanMemberCounts.Clear();
            ClanMemberCountYear = year;
            List<Actor> alive = World.world.units.units_only_alive;
            for (int i = 0; i < alive.Count; i++)
            {
                Actor actor = alive[i];
                if (actor == null || actor.data == null || actor.isRekt()) continue;
                if (!actor.hasClan() || actor.clan == null) continue;
                long id = actor.clan.getID();
                int count;
                ClanMemberCounts.TryGetValue(id, out count);
                ClanMemberCounts[id] = count + 1;
            }
        }

        /// <summary>出生入族成功后 +1；缓存不是今年时不必记，下一次访问会整体重建。</summary>
        private static void BumpClanMemberCount(Clan pClan)
        {
            if (pClan == null || ClanMemberCountYear != Date.getCurrentYear()) return;

            // 只做算术：调用点已经 setClan（婴儿已在真相里），重扫会把本人再算一次。
            long id = pClan.getID();
            int count;
            ClanMemberCounts[id] = ClanMemberCounts.TryGetValue(id, out count) ? count + 1 : 1;
        }

        /// <summary>批量迁移（立族、分家、入别支、并族）后作废，下次访问重新扫一次该族。</summary>
        internal static void InvalidateClanMemberCount(Clan pClan)
        {
            if (pClan == null) return;
            ClanMemberCounts.Remove(pClan.getID());
        }

        private static readonly Dictionary<long, int> ClanMemberCounts = new Dictionary<long, int>();
        private static int ClanMemberCountYear = int.MinValue;

        /// <summary>靠近硬保险丝时改用精确扫描的余量：年内死亡只让缓存偏大，越靠边越不能忍。</summary>
        private const int ClanMemberCountExactMargin = 8;

        /// <summary>
        /// 出生入族（宪法 8.4.4）：软水位以下直接入；到软水位入族并标脏「待分家」；
        /// 到硬保险丝时只有直系（宗子直系 / 君统直系 / 王储）例外入族，其余暂缓、
        /// 由调用方照旧记 origin_clan，成年后再走 8.3 立族判定。
        /// 出生与一岁结算共用本入口，避免两处各写一套门槛（旧写法用 clan.isFull() 脏缓存）。
        /// </summary>
        internal static bool TryJoinClanAtBirth(Actor pBaby, Clan pClan, Actor pLineParent)
        {
            if (pBaby == null || pBaby.data == null) return false;
            if (pClan == null || pClan.data == null || pClan.isRekt()) return false;

            int soft = pClan.getMaxMembers();
            int count = CountMembers(pClan);
            int hard = soft > 0 ? ClanSweepCore.HardLimit(soft) : 0;

            // 年内死亡不回写缓存，缓存只会偏大；靠近硬保险丝时改用精确人数，
            // 免得「实际已降到线下、缓存仍在线以上」拒掉本该收的旁支。
            if (soft > 0 && count >= hard - ClanMemberCountExactMargin)
            {
                count = CountMembersExact(pClan);
            }

            // 直系例外只在硬保险丝才需要判定：DecideAdmission 只在 count >= HardLimit(soft)
            // 时读 pProtectedLine。软线到硬线之间不做 CollectKingshipFacts，省掉出生热路径。
            bool protected_line = false;
            if (soft > 0 && count >= hard)
            {
                protected_line = IsProtectedLine(pBaby, pClan);
            }

            ClanAdmissionOutcome outcome = ClanSweepCore.DecideAdmission(count, soft, protected_line);
            if (outcome == ClanAdmissionOutcome.Refuse) return false;

            pBaby.setClan(pClan);
            BumpClanMemberCount(pClan);

            // 已过软水位：标脏待分家，但人先留在族里（软水位不是入族门槛）。
            if (outcome == ClanAdmissionOutcome.JoinAndQueue) MarkClanDirty(pClan);
            return true;
        }

        /// <summary>
        /// 婴儿是否属于直系（宪法 8.4.4 的例外）：现任宗子的合法后代、现任国王的君统
        /// 直系后代、王储本人及其合法后代。只认谱系证明与只读预览，不改法统。
        /// </summary>
        private static bool IsProtectedLine(Actor pBaby, Clan pClan)
        {
            if (pBaby == null || pBaby.data == null) return false;
            long baby_id = pBaby.data.id;

            Actor chief = pClan != null ? pClan.getChief() : null;
            if (chief != null && chief.data != null && !IsActingChief(pClan, chief))
            {
                GenderLaw gender;
                DescentLaw descent;
                ResolveClanLaws(pClan, chief, out gender, out descent);
                if (chief.data.id == baby_id ||
                    GenealogyArchive.IsLegalDescendant(baby_id, chief.data.id, descent))
                {
                    return true;
                }
            }

            KingshipFacts facts = CollectKingshipFacts();
            for (int i = 0; i < facts.Kingdoms.Count; i++)
            {
                Actor king = facts.Kingdoms[i].king;
                if (king != null && king.data != null && IsLineAncestorOrDescendant(baby_id, king))
                {
                    return true;
                }

                Actor heir = facts.Heirs[i];
                if (heir != null && heir.data != null &&
                    IsLineAncestorOrDescendant(baby_id, heir))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 是否已达软水位（宪法 8.1.5）：按活人数，不用 clan.isFull() 的脏缓存；
        /// 上限 0 在原版是「无上限」，这里同样视为不满。
        /// </summary>
        private static bool IsOverSoftLimit(Clan pClan)
        {
            if (pClan == null || pClan.data == null) return false;
            int soft = pClan.getMaxMembers();
            if (soft <= 0) return false;
            return CountMembers(pClan) >= soft;
        }

        /// <summary>
        /// 王朝来源的根族资格（宪法 8.3.7）：开国之君本人或现任国王补立。
        /// 太守资格另由建族请求传递，不在这里授予太祖身份。
        /// 旧档没有太祖记录（dynasty_founder_id&lt;=0）时，只放行现任国王补立根族，
        /// 其他人保持无族——不猜祖先、不伪造太祖。
        /// </summary>
        private static bool IsLegitFounder(Actor pActor)
        {
            if (pActor == null || pActor.data == null) return false;
            if (!pActor.hasKingdom() || pActor.kingdom == null || !pActor.kingdom.isCiv())
                return false;

            PolityState state = PolityStateStore.Read(pActor.kingdom);
            bool isKing = pActor.kingdom.king == pActor;
            bool founderCannotFound = isKing && state.DynastyFounderId > 0L &&
                !HasUsableRoyalClan(pActor.kingdom) && CannotFoundAnyMore(
                    state.DynastyFounderId, pActor.kingdom);
            return ClanSweepCore.IsLegitFounder(state.Authority, state.DynastyFounderId,
                pActor.data.id, isKing, founderCannotFound);
        }

        /// <summary>
        /// 太祖是否再也不可能立族：已亡、已不在本国、或本身已无国。
        /// 太祖记录指向一个还在本国的活人时不补立——他本人随时可以立族，补立会造出两个根。
        /// </summary>
        private static bool CannotFoundAnyMore(long pFounderId, Kingdom pKingdom)
        {
            Actor founder = World.world.units.get(pFounderId);
            if (founder == null || founder.data == null) return true;
            if (!founder.isAlive()) return true;

            return !founder.hasKingdom() || founder.kingdom != pKingdom;
        }

        /// <summary>族法性别方向（只读入口，补丁层用来判断女性宗子是否合法）。</summary>
        internal static GenderLaw ResolveClanGender(Clan pClan, Actor pPrevious)
        {
            GenderLaw gender;
            DescentLaw descent;
            ResolveClanLaws(pClan, pPrevious, out gender, out descent);
            return gender;
        }

        /// <summary>族法承嗣方向（只读入口，宗谱/世系图算世次用；证据链与继承共用 ResolveClanLaws）。</summary>
        public static DescentLaw ResolveClanDescent(Clan pClan, Actor pPrevious)
        {
            GenderLaw gender;
            DescentLaw descent;
            ResolveClanLaws(pClan, pPrevious, out gender, out descent);
            return descent;
        }

        /// <summary>
        /// 族法只由始祖种族决定（宪法 2.4 / v1.28）；族文化已退出判定。
        /// 前任的固化上下文只作证明方向证据，不得盖过种族预设（2.4.4）。
        /// </summary>
        private static void ResolveClanLaws(Clan pClan, Actor pPrevious, out GenderLaw pGender,
            out DescentLaw pDescent)
        {
            string species = pClan != null && pClan.data != null
                ? pClan.data.original_actor_asset
                : null;
            FromHeirMode(LineageRules.ResolveGenderMode(species), out pGender, out pDescent);

            LineageContext context;
            if (pPrevious == null ||
                !PatriarchalContextResolver.TryResolveExisting(pPrevious, out context) ||
                !context.Valid)
            {
                return;
            }

            if (context.Gender == pGender)
            {
                pDescent = context.Descent;
                return;
            }

            UnityEngine.Debug.Log("[CN_Lineage] 族法证据与种族预设冲突，按预设执行（" +
                (pClan != null ? pClan.name : "?") + " " + context.Gender + " → " + pGender + "）");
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

            string species = pActor != null && pActor.asset != null ? pActor.asset.id : null;

            FromHeirMode(LineageRules.ResolveGenderMode(species), out pGender, out pDescent);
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
        /// 法度只由种族决定（宪法 2.4.1 / v1.28）：精灵平权、其余一律父系；文化不参与。
        /// 种族绝不能传 null——精灵没有皇家氏族时也要保住平权。
        ///
        /// 前任上下文只作方向证据，<b>不得盖过种族预设</b>。旧实现以前任上下文优先，
        /// 一旦某一任的 line_mode 被写错，整条继位链都会沿用错误方向，且没有任何一处
        /// 会把它纠回来（save11 商王朝 1854/5304 的 line_mode=1 即此，
        /// 见 docs/audit/save11_audit.md §4.5）。冲突时按预设执行并留痕，便于追查污染源。
        /// </summary>
        private static void ResolveLaws(Kingdom pKingdom, Actor pPrevious,
            out GenderLaw pGender, out DescentLaw pDescent)
        {
            FromHeirMode(LineageRules.ResolveGenderMode(pKingdom.getSpecies()),
                out pGender, out pDescent);

            LineageContext context;
            if (pPrevious == null || !PatriarchalContextResolver.TryResolveExisting(pPrevious,
                    out context) || !context.Valid)
            {
                return;
            }

            if (context.Gender == pGender)
            {
                // 方向一致才采信上下文的证明方向：旧档可能只有它是可信的。
                pDescent = context.Descent;
                return;
            }

            UnityEngine.Debug.Log("[CN_Lineage] 法度证据与种族预设冲突，按预设执行（" +
                pKingdom.name + " " + context.Gender + " → " + pGender + "）");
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
            return SuccessionKernel.SexAllowed(pFemale, pLaw);
        }
    }
}
