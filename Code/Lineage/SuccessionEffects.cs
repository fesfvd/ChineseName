using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// P3 写世界的事务层（方案 7）：内核给出决定，只有这里能把决定落回游戏。
    ///
    ///   Install   —— Heir / 领主改朝 / 择贤改朝：立君、写法统、受控写皇家氏族、记即位事实；
    ///   Schism    —— 群雄逐鹿命中：走原版同一条自立路（makeOwnKingdom），旧国只余首都；
    ///   Pending   —— 空王位、保王国，等事件重试，不让原版裂国或单城旁路。
    ///
    /// 事务边界：InstallKing 期间 AccessionContextBridge.KingdomId 有效，setKing 的闸门放行、
    /// trySetRoyalClan 被抑制——皇家氏族由 ApplyRoyalClanPolicy 显式决定，
    /// 不再让原版在不知情的情况下改法统（方案 7.2）。
    /// </summary>
    internal static class SuccessionEffects
    {
        private static readonly HashSet<long> PendingLogged = new HashSet<long>();
        private static MethodInfo _makeOwnKingdom;
        private static MethodInfo _startWar;
        private static long _transactionCounter;

        // ── 事务状态（供 setKing 闸门与 trySetRoyalClan 抑制查询）────

        public static bool InTransaction(Kingdom pKingdom, Actor pActor)
        {
            if (AccessionContextBridge.KingdomId < 0L) return false;
            if (pKingdom == null || pKingdom.data == null || pKingdom.data.id != AccessionContextBridge.KingdomId) return false;
            return pActor != null && pActor.data != null && pActor.data.id == AccessionContextBridge.ActorId;
        }

        public static bool RoyalClanSuppressed(Kingdom pKingdom)
        {
            if (AccessionContextBridge.KingdomId < 0L) return false;
            return pKingdom != null && pKingdom.data != null && pKingdom.data.id == AccessionContextBridge.KingdomId;
        }

        internal static bool ActiveCoupInProgress(Kingdom kingdom) => kingdom?.data != null
            && kingdom.data.id == AccessionContextBridge.ActiveCoupKingdomId;

        internal static bool ApplyActiveCoup(Kingdom kingdom, CoupAttempt attempt)
        {
            if (kingdom?.data == null || attempt == null || AccessionContextBridge.ActiveCoupKingdomId >= 0
                || LineageLedger.ReadOnly || !LineageLedger.WorldReady) return false;
            using (AccessionContextBridge.Enter(AccessionContextBridge.Current.WithTransaction(attempt.attemptId),
                kingdom.getID(), attempt.instigatorId, kingdom.getID()))
            try
            {
                bool settled = LineageLedger.ApplyCoupEffects(kingdom, attempt, new ActiveCoupWorld());
                if (attempt.state == CoupStates.Cancelled)
                {
                    Plot plot = World.world.plots.get(attempt.plotId);
                    if (UsurpationPlots.IsOurs(plot) && plot.isActive()) plot.finishPlot(PlotState.Cancelled, null);
                }
                return settled;
            }
            catch (Exception error)
            {
                attempt.diagnostic = "主动谋位效果尚未完成：" + error.Message;
                LineageLedger.MarkCoupStateDirty();
                UnityEngine.Debug.LogWarning("[CN_Lineage] " + attempt.diagnostic);
                return false;
            }
        }

        private sealed class ActiveCoupWorld : ICoupWorld
        {
            public Actor FindActor(long id) => World.world?.units?.get(id);
            public bool CanCommit(CoupAttempt attempt) =>
                UsurpationSystem.ValidateBeforeEffects(World.world.kingdoms.get(attempt.kingdomId), attempt);
            public void FreezeLocalResponse(Kingdom kingdom, CoupAttempt attempt) =>
                LocalMilitaryRevoltSystem.FreezeCoup(kingdom, attempt);
            public bool RemoveKing(Kingdom kingdom)
            {
                MethodInfo remove = AccessTools.Method(typeof(Kingdom), "removeKing");
                if (remove == null) throw new MissingMethodException("Kingdom.removeKing");
                remove.Invoke(kingdom, null);
                return kingdom.king == null;
            }
            public bool InstallKing(Kingdom kingdom, Actor actor)
            {
                SuccessionEffects.InstallKing(kingdom, actor, announce: false);
                return kingdom.king == actor;
            }
            public void AnnounceAccession(Kingdom kingdom)
            {
                RealmCapacityService.RefreshAfterAccession(kingdom);
                try { WorldLog.logNewKing(kingdom); }
                catch (Exception error) { UnityEngine.Debug.LogWarning("[CN_Lineage] 主动谋位即位播报失败：" + error.Message); }
            }
            public bool Execute(Actor actor)
            {
                MethodInfo die = AccessTools.Method(typeof(Actor), "die",
                    new[] { typeof(bool), typeof(AttackType), typeof(bool), typeof(bool) });
                if (die == null) throw new MissingMethodException("Actor.die");
                // 真实死亡入口不经HP伤害，不能被高生命抵抗。
                die.Invoke(actor, new object[] { false, AttackType.Other, true, true });
                return !actor.isAlive();
            }
            public void ApplyPolity(Kingdom kingdom, Actor actor, bool newDynasty)
            {
                if (newDynasty)
                {
                    PolityStateStore.Write(kingdom, PolityState.Dynastic(actor.data.id));
                    DynastyPhaseSystem.RefreshAfterDynastyChange(kingdom, Date.getCurrentYear());
                }
                ApplyRoyalClanPolicy(kingdom, actor, newDynasty);
                MarkReigned(kingdom, actor.data.id);
                kingdom.data.set(DataS.last_king_id, actor.data.id);
                kingdom.data.set(DataS.last_king_father, KinUtils.GetFatherId(actor));
                kingdom.data.set(DataS.last_king_mother, KinUtils.GetMotherId(actor));
                kingdom.data.set(DataS.last_king_partner, KinUtils.GetPrimaryPartnerId(actor));
                kingdom.data.set(DataS.last_king_generation, actor.data.generation);
                PendingLogged.Remove(kingdom.getID());
                kingdom.data.set(DataS.king_vacant_since, -1);
                kingdom.data.set(DataS.last_dynastic_king, actor.data.id);
                kingdom.data.set(DataS.last_dynastic_father, KinUtils.GetFatherId(actor));
                kingdom.data.set(DataS.last_dynastic_mother, KinUtils.GetMotherId(actor));
                kingdom.data.set(DataS.last_dynastic_partner, KinUtils.GetPrimaryPartnerId(actor));
                kingdom.data.set(DataS.last_dynastic_generation, actor.data.generation);
                Chinese_Name.traits.TraitLifecycle.SyncKing(kingdom, actor);
                PatriarchalSystem.RefreshRoyalClanAfterCommit(kingdom);
                PatriarchalSystem.InvalidateHeirPreview(kingdom);
                PatriarchalSystem.MarkKingdomForRetry(kingdom);
            }

            public void PrepareAccession(Kingdom kingdom, Actor actor) => ApplyRegentRecord(kingdom, actor);
        }

        internal static Kingdom FoundMilitarySide(City city, Actor leader, long parentId)
        {
            LineageLedger.SetPendingOrigin(CountryOrigins.RebellionFounded, parentId);
            try { return InvokeMakeOwnKingdom(city, leader, true); }
            finally { LineageLedger.ClearPendingOrigin(); }
        }

        internal static void FoundCivilUprisingSide(City city, Actor leader)
        {
            try { InvokeMakeOwnKingdom(city, leader, true); }
            finally { LineageLedger.ClearPendingOrigin(); }
        }

        internal static bool ExecuteLocalClashLoser(Actor actor) => new ActiveCoupWorld().Execute(actor);

        internal static War StartMilitaryWar(Kingdom court, Kingdom side)
        {
            _startWar ??= AccessTools.Method(typeof(DiplomacyManager), "startWar",
                new[] { typeof(Kingdom), typeof(Kingdom), typeof(WarTypeAsset), typeof(bool) });
            return _startWar?.Invoke(World.world.diplomacy,
                new object[] { court, side, WarTypeLibrary.rebellion, true }) as War;
        }

        internal static bool TransferMilitaryThrone(Kingdom kingdom, Actor successor, MilitarySuccessionCase item)
        {
            if (AccessionContextBridge.KingdomId >= 0 || !LineageLedger.TryGetLastRecord(kingdom, out ReignRecord latest)) return false;
            var world = new ActiveCoupWorld();
            using (AccessionContextBridge.Enter(AccessionContextBridge.Current,
                kingdom.getID(), successor.getID(), kingdom.getID()))
                return LineageLedger.ApplyMilitaryTransfer(kingdom, successor, item, latest, world);
        }

        internal static bool ReleaseMilitarySideRuler(Kingdom side, Actor ruler)
        {
            if (side == null || side.king != ruler) return true;
            return new ActiveCoupWorld().RemoveKing(side);
        }

        // ── 提交 ────────────────────────────────────────────────────

        /// <summary>把内核决定写回世界。只依据 Outcome 分派，不再做任何礼制判断。</summary>
        public static void Commit(Kingdom pKingdom, KingdomSuccessionRequest pRequest,
            KingdomDecision pDecision)
        {
            if (pKingdom == null || pKingdom.data == null || pDecision == null) return;

            // P5：一次继承一个事务 id，账本事件与即位记录共用，事后能复盘「这次为什么这样走」。
            using (AccessionContextBridge.Enter(AccessionContextBridge.Current.WithTransaction(++_transactionCounter)))
            {
                switch (pDecision.Outcome)
                {
                    case KingdomOutcome.Heir:
                    case KingdomOutcome.LordReform:
                    case KingdomOutcome.SageReform:
                        Install(pKingdom, pRequest, pDecision);
                        break;

                    case KingdomOutcome.Schism:
                        PerformSchism(pKingdom, pRequest);
                        break;

                    case KingdomOutcome.Regency:
                        InstallRegency(pKingdom, pRequest, pDecision);
                        break;

                    case KingdomOutcome.Annex:
                        PerformAnnex(pKingdom, pRequest);
                        break;

                    case KingdomOutcome.Pending:
                        ReportPending(pKingdom, pRequest, pDecision);
                        break;
                }
            }

            // 原版 execute 在决定之前会 clearKingData；prefix 跳过了原方法，这里补上。
            // 王位确实空着（裂国 / Pending）时不能继续挂着已死的 king 引用：
            // 那会让 hasKing() 为真、UI 和原版行为都按「王还在」处理。
            if (!pKingdom.hasKing() || pKingdom.king == null || !pKingdom.king.isAlive())
            {
                pKingdom.clearKingData();
            }
        }

        // ── 空悬出路（宪法 5.4.2 / 5.5.5，v1.35）──────────────────────

        /// <summary>
        /// 空悬期满而分地计划为空：由境内男城主摄政。只是把王位交给现成的人，
        /// 不开新朝（不切朝界）、不算承统、不换皇家氏族；政权层记 Provisional，太祖仍归旧朝。
        /// </summary>
        private static void InstallRegency(Kingdom pKingdom, KingdomSuccessionRequest pRequest,
            KingdomDecision pDecision)
        {
            Actor actor = World.world.units.get(pDecision.KingId);
            if (actor == null || actor.data == null || !actor.isAlive() || !PoliticalEligibility.CanHoldOffice(actor))
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 空悬摄政者已失效：id=" + pDecision.KingId +
                    "（" + pKingdom.name + "）");
                return;
            }

            long actor_id = actor.data.id;
            // 临时执政不带朝代姓氏：朝界不动，账本也不该写朝表。
            using (AccessionContextBridge.Enter(
                AccessionContextBridge.Current.WithAccession(AccessionKinds.Provisional), pKingdom.data.id, actor_id))
            try
            {
                InstallKing(pKingdom, actor);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 空悬摄政立君失败：" + e.Message);
            }

            if (pKingdom.king != actor) return;

            PolityState next = SuccessionKernel.TransitionPolity(
                pRequest != null ? pRequest.Polity : PolityState.None, pDecision);
            PolityStateStore.Write(pKingdom, next);

            // 刻意不调 ApplyRoyalClanPolicy：临时执政不是新的王室，皇家氏族不该跟着换（宪法 5.4.2）。
            PatriarchalSystem.RefreshRoyalClanAfterCommit(pKingdom);
            if (pDecision.ConsumesReign) AppendReigned(pKingdom, actor_id);

            pKingdom.data.set(DataS.schism_rolled_for, -1L);
            PendingLogged.Remove(pKingdom.data.id);
            pKingdom.data.set(DataS.king_vacant_since, -1);
            PatriarchalSystem.InvalidateHeirPreview(pKingdom);
            PatriarchalSystem.MarkKingdomForRetry(pKingdom);

            UnityEngine.Debug.Log("[CN_Lineage] 空悬摄政：已即位（" + pKingdom.name +
                "），临时执政，不开新朝。");
        }

        /// <summary>
        /// 空悬期满且连男城主都没有：城市逐座和平易主给最近的有主邻国（宪法 5.5.5）。
        /// 易主本身由原版 joinAnotherKingdom 记账；这里只补一条国史「为什么并出去」，
        /// 本国一城不剩后仍交 5.6 跨年注销，不在这里销毁。
        /// </summary>
        private static void PerformAnnex(Kingdom pKingdom, KingdomSuccessionRequest pRequest)
        {
            long target_id = pRequest != null ? pRequest.VacancyAnnexKingdomId : -1L;
            Kingdom target = target_id > 0L ? World.world.kingdoms.get(target_id) : null;
            if (target == null || target.data == null || target == pKingdom || target.isRekt())
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 空悬并入目标已不存在：kingdom=" +
                    pKingdom.name + " target=" + target_id);
                return;
            }

            int year = Date.getCurrentYear();
            var cities = new List<City>(pKingdom.getCities());
            int moved = 0;
            for (int i = 0; i < cities.Count; i++)
            {
                City city = cities[i];
                if (city == null || city.data == null || city.kingdom != pKingdom) continue;
                city.joinAnotherKingdom(target, false, false);
                moved++;
            }

            if (pKingdom.countCities() == 0)
            {
                LineageLedger.RecordCountryAnnexed(pKingdom.getID(), pKingdom.name,
                    target.getID(), target.name, year);
                pKingdom.data.set(DataS.kingdom_landless_since, year);
            }

            UnityEngine.Debug.Log("[CN_Lineage] 无城主可摄政，并入：" + pKingdom.name + " → " +
                target.name + "（" + moved + " 城）");
        }

        // ── 立君与改朝 ──────────────────────────────────────────────

        private static void Install(Kingdom pKingdom, KingdomSuccessionRequest pRequest,
            KingdomDecision pDecision)
        {
            Actor actor = World.world.units.get(pDecision.KingId);
            if (actor == null || actor.data == null || !actor.isAlive() || !PoliticalEligibility.CanHoldOffice(actor))
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 继承内核选中的继承人已失效：id=" +
                    pDecision.KingId + "（" + pKingdom.name + "）");
                return;
            }

            long actor_id = actor.data.id;

            // 即位回调为新朝定名；先冻结前朝国名。
            string outgoing_realm = LineageLedger.CurrentDynastyRealm(pKingdom.getID());
            string outgoing_name = pKingdom.name ?? string.Empty;
            bool lordSuccession = pDecision.Outcome == KingdomOutcome.LordReform;
            string oldSurname = pRequest.OutgoingClanSurname;
            // 族姓可能还没写成（即位瞬间才立族）：回退到君主本人的姓，再空才交给账本退化。
            string newSurname = SurnameOf(actor);
            // 冻结原在任领主与忠诚，InstallKing会卸领主，royal clan提交会改变族姓证据。
            List<RebellionCity> cities = CaptureCities(pKingdom);
            foreach (var city in cities)
                if (city.LeaderId == actor_id) city.CanFound = false; // 新君保位，其原城不能再以他发起。

            // P5：幼主辅政记录。必须在 setKing 之前写，账本交接时才能读到。
            ApplyRegentRecord(pKingdom, actor);

            // 事务内调用 setKing：闸门放行、trySetRoyalClan 抑制，皇家氏族随后显式写。
            string accessionKind = pDecision.Outcome == KingdomOutcome.Heir
                ? AccessionKinds.LawfulAccession
                : AccessionKinds.DynastyFounded;
            string foundingCause = pDecision.Outcome == KingdomOutcome.Heir ? string.Empty
                : lordSuccession ? DynastyFoundingCause.LordSuccession : DynastyFoundingCause.SageSuccession;
            int oldDynastyIndex = LineageLedger.TryGetCountry(pKingdom.getID(), out CountryRecord before)
                ? before.Current()?.index ?? -1 : -1;
            // 朝代名要「姓＋氏＋国号＋国」（10.8.7）：王室姓氏随即位一起交给账本，由它写进朝表。
            using (AccessionContextBridge.Enter(
                AccessionContextBridge.Current.WithAccession(accessionKind, newSurname, foundingCause),
                pKingdom.data.id, actor_id))
            {
                InstallKing(pKingdom, actor);
            }

            // setKing 落账时还会核验复国资格，最终开朝事实须与本次法统事务一致。
            bool restorationWithdrawal = pDecision.Outcome == KingdomOutcome.Heir &&
                LineageLedger.TryGetReigningRecord(pKingdom, out ReignRecord accession) &&
                accession.toId == actor_id && accession.year == Date.getCurrentYear() &&
                accession.dynastyIndex != oldDynastyIndex &&
                accession.accessionKind == AccessionKinds.DynastyFounded;
            // 法统迁移是内核的另一个纯函数（Heir 保太祖、改朝换太祖）。
            PolityState next = SuccessionKernel.TransitionPolity(pRequest != null ? pRequest.Polity : PolityState.None,
                pDecision);
            if (restorationWithdrawal) next = PolityState.Dynastic(actor_id);
            PolityStateStore.Write(pKingdom, next);

            bool reform = pDecision.Outcome != KingdomOutcome.Heir || restorationWithdrawal;
            if (reform)
            {
                // 国史沿革与新朝国号都采用即位完成后的国名。
                LineageLedger.RecordCountryDynastyChanged(pKingdom.getID(), outgoing_realm,
                    outgoing_name, pKingdom.name, Date.getCurrentYear(),
                    restorationWithdrawal ? "故朝宗室失位，撤称改朝" : OutcomeWord(pDecision.Outcome),
                    CountryEndKind.DynastyFall, newSurname);
                DynastyPhaseSystem.RefreshAfterDynastyChange(pKingdom, Date.getCurrentYear());
            }

            ApplyRoyalClanPolicy(pKingdom, actor, reform);
            PatriarchalSystem.RefreshRoyalClanAfterCommit(pKingdom);

            if (pDecision.ConsumesReign) AppendReigned(pKingdom, actor_id);

            // 本轮继承结束：清掉旧版一次门标记（新规则不再掷骰，一次门由 RebellionPlanner 版本化键负责）。
            pKingdom.data.set(DataS.schism_rolled_for, -1L);
            PendingLogged.Remove(pKingdom.data.id);
            // 有人即位即清空悬计时（宪法 5.5），下一次空悬重新起算。
            pKingdom.data.set(DataS.king_vacant_since, -1);
            // 换王后王储缓存必须作废（P0-2）：旧王储可能仍在世，但已不是继承人。
            PatriarchalSystem.InvalidateHeirPreview(pKingdom);
            PatriarchalSystem.MarkKingdomForRetry(pKingdom);

            long previousId = pRequest != null ? pRequest.PreviousId : -1L;
            pKingdom.data.get(DataS.regent_id, out long regentId, -1L);
            pKingdom.data.get(DataS.regent_kind, out string regentKind, RegentKinds.None);
            Actor regent = regentId > 0 ? World.world.units.get(regentId) : null;
            bool actualRegent = regent != null && regent.isAlive() && !regent.isRekt();
            if (pKingdom.king == actor)
            {
                // 同人可以复位，同年也可能有多任；一次门只能用账本的稳定任期身份。
                // 此处仅新任 Commit 到达；读档与旧 v1 人物门不在装载时补掷。
                ReignRecord reign;
                if (LineageLedger.TryGetReigningRecord(pKingdom, out reign) && reign.reignId > 0L)
                {
                    long term = reign.reignId;
                    CheckAccessionRebellion(pKingdom, term, previousId, RebellionCause.MinorRegency, cities,
                        actor.isAdult(), actualRegent, regentKind, oldSurname, newSurname);
                    if (lordSuccession || restorationWithdrawal)
                        CheckAccessionRebellion(pKingdom, term, previousId, RebellionCause.ForeignReform, cities,
                            actor.isAdult(), actualRegent, regentKind, oldSurname, newSurname);
                }
                else
                {
                    UnityEngine.Debug.LogWarning("[CN_Lineage] 当前王任身份失载，未执行即位清君侧：" + pKingdom.name);
                }
            }

            RealmCapacityService.RefreshAfterAccession(pKingdom);
            UnityEngine.Debug.Log("[CN_Lineage] 继承内核：" + Describe(pKingdom, pDecision, actor));
        }

        /// <summary>
        /// 幼主辅政记录（宪法 11.9.1(3)）：只记录，不改变法统、行政权或 Kingdom.king。
        /// 先记母后，再退到宗子/族老；都没有就只留「幼主在位」。
        /// </summary>
        private static void ApplyRegentRecord(Kingdom pKingdom, Actor pKing)
        {
            pKingdom.data.set(DataS.regent_id, -1L);
            pKingdom.data.set(DataS.regent_kind, RegentKinds.None);
            pKingdom.data.set(DataS.regent_reason, string.Empty);

            if (pKing == null || pKing.data == null || pKing.isAdult()) return;

            Actor mother = World.world.units.get(KinUtils.GetMotherId(pKing));
            if (mother != null && mother.data != null && mother.isAlive() && !mother.isRekt() &&
                mother.kingdom == pKingdom && PoliticalEligibility.CanHoldOffice(mother))
            {
                pKingdom.data.set(DataS.regent_id, mother.data.id);
                pKingdom.data.set(DataS.regent_kind, RegentKinds.Mother);
                pKingdom.data.set(DataS.regent_reason, "幼主在位，母后辅政");
                return;
            }

            if (pKing.hasClan() && pKing.clan != null)
            {
                Actor chief = pKing.clan.getChief();
                if (chief != null && chief.data != null && chief.data.id != pKing.data.id &&
                    chief.isAlive() && !chief.isRekt() && chief.isAdult() && PoliticalEligibility.CanHoldOffice(chief))
                {
                    pKingdom.data.set(DataS.regent_id, chief.data.id);
                    pKingdom.data.set(DataS.regent_kind, RegentKinds.ClanElder);
                    pKingdom.data.set(DataS.regent_reason, "幼主在位，宗正辅政");
                    return;
                }
            }

            pKingdom.data.set(DataS.regent_kind, RegentKinds.RecordedCounsel);
            pKingdom.data.set(DataS.regent_reason, "幼主在位");
        }

        /// <summary>与原版 makeKingAndMoveToCapital 同步：卸城主、迁首都、setKing、写编年。</summary>
        private static void InstallKing(Kingdom pKingdom, Actor pActor, bool announce = true)
        {
            if (pActor.hasCity())
            {
                pActor.stopBeingWarrior();
                if (pActor.isCityLeader()) pActor.city.removeLeader();
            }

            if (pKingdom.hasCapital() && pActor.city != pKingdom.capital)
            {
                pActor.joinCity(pKingdom.capital);
            }

            LineageLedger.TryGetCountry(pKingdom.getID(), out CountryRecord country);
            int previousRegime = country?.regime ?? ImperialClaimCore.RegimeKingdom;
            pKingdom.setKing(pActor, false);
            if (pKingdom.king == pActor)
            {
                PatriarchalSystem.ClearHeirDesignation(pKingdom);
                // 两支 setKing 后置的顺序不固定；承统改变国体时，用结算后的身份。
                if (country != null && country.regime != previousRegime)
                    Chinese_Name.traits.TraitLifecycle.SyncKing(pKingdom, pActor);
            }
            if (announce) WorldLog.logNewKing(pKingdom);
        }

        /// <summary>
        /// 皇家氏族受控策略（方案 7.2）：立君后按计划写 royal_clan_id，带原版同款编年；
        /// 无氏族国王保留无族状态，等立族事务，不得继承旧朝氏族。
        /// </summary>
        private static void ApplyRoyalClanPolicy(Kingdom pKingdom, Actor pKing, bool pReform)
        {
            if (!pKing.hasClan())
            {
                // 改朝的新太祖尚无氏族：旧朝的皇家氏族绝不能自动沿袭（方案 7.2
                // 「无氏族国王保留无族状态」）。清 -1，等他日后立族，再由
                // on_check_king 的 trySetRoyalClan 接上；同朝血亲继承则保留旧氏族。
                if (pReform) pKingdom.data.royal_clan_id = -1L;
                return;
            }

            if (pKingdom.data.royal_clan_id == pKing.clan.id) return;

            Clan previous = World.world.clans.get(pKingdom.data.royal_clan_id);
            if (previous != null && previous.isAlive())
            {
                pKingdom.logNewRoyalClanChanged(previous, pKing.clan);
            }
            else if (pKing.clan.getRenown() >= 10)
            {
                pKingdom.logNewRoyalClan(pKing.clan);
            }

            pKingdom.data.royal_clan_id = pKing.clan.id;
        }

        // ── 群雄逐鹿 ────────────────────────────────────────────────

        /// <summary>
        /// 宪法 11.18.3/11.18.6：参与城 1–6/7–12/13+ 时取最多 2/3/4 家强藩（RebellionPlanner.Build）。
        /// 先对全部种子执行 makeOwnKingdom(leader, pRebellion:true, pFellApart:false) 并各开一场叛乱战争，
        /// 再沿邻接把其余参与城归附最近的强藩（joinAnotherKingdom）；种子失败的城留在旧国。
        /// 全部强藩加入同一场 rebellion 战争；旧国保留首都，不销毁、法统不置 None。
        /// 原版方法 internal，运行期经 AccessTools 调用。
        /// </summary>
        private static void PerformSchism(Kingdom pKingdom, KingdomSuccessionRequest pRequest)
        {
            // v1.35：Schism 只剩断统分地一种来源（绝嗣裂国已收口到空悬）。
            if (pRequest != null && pRequest.VacancyPartition != null)
            {
                PerformPartition(pKingdom, pRequest);
                return;
            }
            UnityEngine.Debug.LogWarning("[CN_Lineage] 群雄逐鹿缺少分地计划，未改动国家：" + pKingdom.name);
        }

        public static List<RebellionCity> CaptureCities(Kingdom kingdom)
        {
            var result = new List<RebellionCity>();
            if (!kingdom.hasCapital()) return result;
            foreach (City city in kingdom.getCities())
            {
                // 必须先重算：原版 neighbours_cities_kingdom 只在 updateCityStatus / capture 后刷新，
                // 走 joinAnotherKingdom 的归属变化不一定即时反映，直接读缓存会按旧国算邻城。
                city.recalculateNeighbourCities();
                var neighbours = new List<long>();
                foreach (City next in city.neighbours_cities)
                    if (next.kingdom == kingdom) neighbours.Add(next.getID());
                Actor leader = city.leader;
                result.Add(new RebellionCity { Id = city.getID(), Capital = city == kingdom.capital,
                    Loyalty = city.getLoyalty(true), Warriors = city.countWarriors(),
                    LeaderId = leader != null && leader.data != null ? leader.getID() : -1L,
                    CanFound = leader != null && leader.kingdom == kingdom &&
                        PatriarchalSystem.CanFoundKingdom(leader), Neighbours = neighbours });
            }
            return result;
        }

        private static string GateKey(RebellionCause cause)
        {
            if (cause == RebellionCause.MinorRegency) return DataS.rebellion_regency_v2;
            if (cause == RebellionCause.ForeignReform) return DataS.rebellion_reform_v2;
            // 绝嗣的旧清君侧路径随 v1.38 删除（空悬十年只走 5.5.5 的摄政／并入／分地），没有门键；
            // 走到这里说明有人又接了这条死路，宁可当场炸掉，也不要静默借用另外两门的记账。
            throw new System.ArgumentException("绝嗣不再有清君侧一次门（v1.38）：" + cause);
        }

        public static bool RebellionConsumed(Kingdom kingdom, long term, RebellionCause cause)
        {
            kingdom.data.get(GateKey(cause), out string saved, string.Empty);
            return RebellionPlanner.Consumed(saved, kingdom.getID(), term, cause);
        }

        public static void ConsumeRebellion(Kingdom kingdom, long term, RebellionCause cause)
        { kingdom.data.set(GateKey(cause), RebellionPlanner.Gate(kingdom.getID(), term, cause)); }

        /// <summary>
        /// 取一人的可写朝代姓：族姓优先，族姓还没写成时回退本人的姓（chinese_family_name）。
        /// 即位发生在立族之前，只读族姓会让新朝 houseSurname 为空，国史只能显示国号（2026-11-18 实机缺陷一）。
        /// 口径只有一份，在 <see cref="LineageLedger.ResolveHouseSurname"/>；这里只转发（ledger-sim 不链接本文件）。
        /// </summary>
        internal static string SurnameOf(Actor pActor)
        {
            return LineageLedger.ResolveHouseSurname(pActor);
        }

        internal static string ClanSurname(Clan clan)
        {
            if (clan == null || clan.data == null) return string.Empty;
            clan.data.get(DataS.clan_surname, out string surname, string.Empty);
            return surname ?? string.Empty;
        }

        private static void CheckAccessionRebellion(Kingdom kingdom, long term, long previousId,
            RebellionCause cause, List<RebellionCity> cities, bool adult, bool actualRegent,
            string regentKind, string oldSurname, string newSurname)
        {
            if (RebellionConsumed(kingdom, term, cause)) return;
            ConsumeRebellion(kingdom, term, cause); // 先消费，重入/保存重载不重做；仅新任提交入口调用。
            if (!RebellionPlanner.ShouldRise(cause, adult, actualRegent, regentKind, oldSurname, newSurname)) return;
            // term 只做「一次门」的键；账本里的前任另有其人，两者不能混用。
            ExecuteRebellion(kingdom, cities, RebellionPlanner.Build(cities), cause, previousId);
        }

        private static void ExecuteRebellion(Kingdom old, IReadOnlyList<RebellionCity> snapshots,
            RebellionPlan plan, RebellionCause cause, long previous)
        {
            // v1.35：绝嗣不再走这条裂国路径（改由空悬 → 分地／摄政／并入，宪法 5.5）。
            if (plan == null || plan.Seeds.Count == 0) return;
            var cities = new Dictionary<long, City>();
            foreach (City city in old.getCities()) cities.Add(city.getID(), city);
            var facts = new Dictionary<long, RebellionCity>();
            foreach (var city in snapshots) facts.Add(city.Id, city);
            var founded = new Dictionary<long, Kingdom>();
            var cityIds = new List<long>(); var kingdomIds = new List<long>();
            int wars = 0; int year = Date.getCurrentYear();
            // 国史的分裂事由按宪法 11.18.4 分写：绝嗣只记争立，不以清君侧为旗号。
            string splitNote = cause == RebellionCause.MinorRegency ? "幼主践祚，强藩争立" : "异姓承统，强藩争立";
            // 全部种子先执行，失败后不补选、不把其附城塞给其它强藩。
            foreach (long seed in plan.Seeds)
            {
                // 快照与实时城集合之间隔着立君、改名与皇家氏族提交，城可能已灭或易主。
                City city;
                RebellionCity fact;
                if (!cities.TryGetValue(seed, out city) || !facts.TryGetValue(seed, out fact)) continue;
                Actor leader = World.world.units.get(fact.LeaderId);
                // 先前种子可能已拥立此人为宗室首领；迁走或已为君者不得再用旧快照立第二国。
                if (city.kingdom != old || leader == null || leader.kingdom != old ||
                    leader.city != city || leader.isKing() || !PatriarchalSystem.CanFoundKingdom(leader)) continue;
                RestorationSystem.Attempt restoration = null;
                try { restoration = RestorationSystem.Begin(leader); }
                catch (Exception e) { UnityEngine.Debug.LogWarning("[CN_Restoration] 清君侧宗室提名失败：" + e.Message); }
                try
                {
                    // 与原版叛乱共用宣称事务，City.makeOwnKingdom 的限定前置在原种子城拥立宗室。
                    // 建国来源（v19）：起兵清君侧的产物，由旧国分出。原版建国钩子消费一次即清空。
                    LineageLedger.SetPendingOrigin(CountryOrigins.RebellionFounded, old.getID());
                    Kingdom next;
                    try { next = InvokeMakeOwnKingdom(city, leader, true); }
                    finally { LineageLedger.ClearPendingOrigin(); }
                    if (next == null) continue;
                    leader.joinCity(city);
                    founded.Add(seed, next); cityIds.Add(seed); kingdomIds.Add(next.getID());
                    if (InvokeStartRebellionWar(old, next))
                    {
                        wars++;
                        string text = ChronicleEvents.QingJunCeText(city.name, ChronicleEvents.Seed(old, year, "qingjunce|" + seed));
                        if (!ChronicleEvents.Register(old, year, ReignEvent.REVOLT, text, ReignTag.CivilWar))
                            ChronicleEvents.RegisterToLastRecord(old, year, ReignEvent.REVOLT, text, ReignTag.CivilWar);
                    }
                    LineageLedger.RecordCountrySplit(old.getID(), old.name, next.getID(), next.name, year, splitNote,
                        CountryOrigins.RebellionFounded);
                }
                finally
                {
                    try { RestorationSystem.Complete(restoration); }
                    catch (Exception e) { UnityEngine.Debug.LogWarning("[CN_Restoration] 清君侧复国宣称入账失败：" + e.Message); }
                }
            }
            var assignments = new List<long>(plan.Owners.Keys); assignments.Sort();
            foreach (long id in assignments)
            {
                long seed = plan.Owners[id]; Kingdom next;
                if (id == seed || !founded.TryGetValue(seed, out next)) continue;
                // 与种子循环同一类失效：快照城可能在执行期已灭或易主，取不到就跳过。
                City city;
                if (!cities.TryGetValue(id, out city)) continue;
                if (city.kingdom == old) city.joinAnotherKingdom(next, false, true);
            }
            if (founded.Count > 0)
            {
                WorldLog.logFracturedKingdom(old);
                LineageLedger.RecordSchism(old, previous, cityIds, kingdomIds, wars, (int)cause);
                // 只标脏：整份诊断快照的写盘交给帧边界（D183），别叠在裂国这一刻。
                GenealogyArchive.RequestFlush();
            }
            UnityEngine.Debug.Log("[CN_Lineage] rebellion kingdom=" + old.getID() + " cause=" + cause +
                " seeds=" + founded.Count + "/" + plan.Seeds.Count + " warParticipants=" + wars);
        }

        // ── 断统分地（宪法 5.7.4–5.7.7，v1.34） ─────────────────────

        /// <summary>
        /// 断统快照：全境每一城都参与，含首都（与清君侧相反，故不能复用 CaptureCities 的首都早退）。
        /// 忠诚不进规划——断统不看清君侧那套「负忠诚才起兵」。
        /// </summary>
        public static List<VacancyCity> CaptureVacancyCities(Kingdom pKingdom)
        {
            var result = new List<VacancyCity>();
            if (pKingdom == null || pKingdom.data == null) return result;
            foreach (City city in pKingdom.getCities())
            {
                if (city == null || city.data == null) continue;
                city.recalculateNeighbourCities();
                var neighbours = new List<long>();
                var foreign = new List<long>();
                foreach (City next in city.neighbours_cities)
                {
                    if (next == null || next.data == null) continue;
                    if (next.kingdom == pKingdom) neighbours.Add(next.getID());
                    else if (next.kingdom != null && next.data != null) foreign.Add(next.kingdom.getID());
                }
                Actor leader = city.leader;
                bool leader_here = leader != null && leader.data != null && leader.kingdom == pKingdom &&
                    PoliticalEligibility.CanHoldOffice(leader);
                result.Add(new VacancyCity
                {
                    Id = city.getID(),
                    Capital = city == pKingdom.capital,
                    Warriors = city.countWarriors(),
                    LeaderId = leader_here ? leader.getID() : -1L,
                    CanFound = leader_here && PatriarchalSystem.CanFoundKingdom(leader),
                    Male = leader_here && leader.data.sex != ActorSex.Female,
                    Neighbours = neighbours,
                    ForeignNeighbours = foreign
                });
            }
            return result;
        }

        /// <summary>
        /// 宪法 5.7.7：按分地计划落地。承接者继承旧国身份（kingdomId 与国号不变、开新朝），
        /// 其余各块随领主**和平自立**（不平叛、不互战，故不开战）；无承接者时旧国只剩残余城，
        /// 一城不剩则按 5.6 由年度巡检注销，这里不直接销毁国家。
        /// </summary>
        private static void PerformPartition(Kingdom pKingdom, KingdomSuccessionRequest pRequest)
        {
            VacancyPartition partition = pRequest != null ? pRequest.VacancyPartition : null;
            if (partition == null || partition.Blocks.Count == 0)
            {
                UnityEngine.Debug.Log("[CN_Lineage] 断统分地未发生：" +
                    (pKingdom != null ? pKingdom.name : "?") + " 无可分之地。");
                return;
            }

            int year = Date.getCurrentYear();
            string outgoing_realm = LineageLedger.CurrentDynastyRealm(pKingdom.getID());
            string outgoing_name = pKingdom.name ?? string.Empty;
            var live = new Dictionary<long, City>();
            foreach (City city in pKingdom.getCities()) live[city.getID()] = city;

            // 1. 首都随法统走：承接者若不据首都，先把首都这一城转回旧国，再谈即位。
            VacancyCity capital_fact = null;
            if (pRequest.VacancyCities != null)
                for (int i = 0; i < pRequest.VacancyCities.Count; i++)
                {
                    VacancyCity fact = pRequest.VacancyCities[i];
                    if (fact != null && fact.Capital) { capital_fact = fact; break; }
                }
            // 旧都这一城被钉住：既随法统走，就不能再被别的块拿去当种子或附城。
            long reserved_capital = -1L;
            if (partition.Claimant > 0 && capital_fact != null)
            {
                reserved_capital = capital_fact.Id;
                City capital;
                if (live.TryGetValue(capital_fact.Id, out capital) && capital.kingdom != pKingdom)
                    capital.joinAnotherKingdom(pKingdom, false, false);
            }

            // 2. 承接者即位，更号开朝。
            bool enthroned = partition.Claimant > 0 &&
                EnthronePartitionClaimant(pKingdom, partition.Claimant, year, outgoing_realm,
                    outgoing_name);
            // 立君没落地（人选已死或被原版拒收）时法统无主：释放旧都，让它按普通块参与自立，
            // 否则该块会被整体跳过、旧国留着一群城空转。
            long claimant = enthroned ? partition.Claimant : 0L;
            if (!enthroned) reserved_capital = -1L;

            // 3. 其余各块随领主自立。种子取该块里他本人当城主的那座城，失败的整块留旧国。
            var founded = new Dictionary<long, Kingdom>();
            var seed_ids = new Dictionary<long, long>();
            var cityIds = new List<long>();
            var kingdomIds = new List<long>();
            for (int i = 0; i < partition.Blocks.Count; i++)
            {
                VacancyBlock block = partition.Blocks[i];
                if (block.LeaderId == claimant) continue;
                Actor leader = World.world.units.get(block.LeaderId);
                if (leader == null || leader.data == null || !leader.isAlive()) continue;
                City seed = null;
                for (int c = 0; c < block.Cities.Count; c++)
                {
                    if (block.Cities[c] == reserved_capital) continue;
                    City city;
                    if (!live.TryGetValue(block.Cities[c], out city)) continue;
                    if (city.kingdom != pKingdom) continue;
                    if (city.leader == leader) { seed = city; break; }
                }
                if (seed == null || !PatriarchalSystem.CanFoundKingdom(leader)) continue;
                // 建国来源（v19）：断统分地，诸侯割据自立，由旧国分出。
                LineageLedger.SetPendingOrigin(CountryOrigins.Seceded, pKingdom.getID());
                Kingdom next = InvokeMakeOwnKingdom(seed, leader, false);
                LineageLedger.ClearPendingOrigin();
                if (next == null) continue;
                leader.joinCity(seed);
                founded[block.LeaderId] = next;
                seed_ids[block.LeaderId] = seed.getID();
                cityIds.Add(seed.getID());
                kingdomIds.Add(next.getID());
                LineageLedger.RecordCountrySplit(pKingdom.getID(), pKingdom.name, next.getID(),
                    next.name, year, "断统分地，诸侯自立", CountryOrigins.Seceded);
            }

            // 4. 各块的其余城随本块新国走；种子已随 makeOwnKingdom 转属，不重复搬。
            for (int i = 0; i < partition.Blocks.Count; i++)
            {
                VacancyBlock block = partition.Blocks[i];
                Kingdom next;
                if (!founded.TryGetValue(block.LeaderId, out next)) continue;
                long seed_id;
                seed_ids.TryGetValue(block.LeaderId, out seed_id);
                for (int c = 0; c < block.Cities.Count; c++)
                {
                    long id = block.Cities[c];
                    if (id == seed_id || id == reserved_capital) continue;
                    City city;
                    if (!live.TryGetValue(id, out city)) continue;
                    if (city.kingdom == pKingdom) city.joinAnotherKingdom(next, false, false);
                }
            }

            if (kingdomIds.Count > 0)
            {
                WorldLog.logFracturedKingdom(pKingdom);
                LineageLedger.RecordSchism(pKingdom, pRequest.PreviousId, cityIds, kingdomIds, 0,
                    (int)RebellionCause.Extinction, "国无嗣，断统分地，诸城自立");
                GenealogyArchive.RequestFlush();
            }

            // 5. 无承接者：旧国只余规划没分出去的城；一城不剩就交 5.6 跨年注销，不在这里销毁。
            if (claimant <= 0 && pKingdom.countCities() == 0)
            {
                LineageLedger.RecordCountryPartitionDissolved(pKingdom.getID(), pKingdom.name, year);
                pKingdom.data.set(DataS.kingdom_landless_since, year);
            }

            RecordPartitionNote(pKingdom, year, claimant > 0 ? pKingdom.king : null);
            // 同一空悬段只分一次地（5.7.11）：计时在落地之后才重置，落地抛异常就留旧计时，
            // 下一年巡检重算，而不是先记十年再见（审查 P1）。承接者即位时这里已是 -1，不再覆盖。
            if (claimant <= 0) pKingdom.data.set(DataS.king_vacant_since, year);
            UnityEngine.Debug.Log("[CN_Lineage] 断统分地 kingdom=" + pKingdom.getID() +
                " blocks=" + partition.Blocks.Count + " founded=" + founded.Count +
                " claimant=" + claimant + " seat=" + partition.Seat);
        }

        /// <summary>
        /// 承接者即位、更号、复称王，随后提交法统与皇家氏族。
        /// </summary>
        private static bool EnthronePartitionClaimant(Kingdom pKingdom, long pActorId, int pYear,
            string pOutgoingRealm, string pOutgoingName)
        {
            Actor actor = World.world.units.get(pActorId);
            if (actor == null || actor.data == null || !actor.isAlive() || !PoliticalEligibility.CanHoldOffice(actor))
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 断统承统者已失效：id=" + pActorId +
                    "（" + pKingdom.name + "）");
                return false;
            }

            long actor_id = actor.data.id;
            string house_surname = SurnameOf(actor);
            using (AccessionContextBridge.Enter(AccessionContextBridge.Current.WithAccession(
                AccessionKinds.DynastyFounded, house_surname, DynastyFoundingCause.PartitionSuccession),
                pKingdom.data.id, actor_id))
            try
            {
                InstallKing(pKingdom, actor);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 断统承统立君失败：" + e.Message);
            }

            if (pKingdom.king != actor) return false;

            PolityStateStore.Write(pKingdom, PolityState.Dynastic(actor_id));
            LineageLedger.RecordCountryDynastyChanged(pKingdom.getID(), pOutgoingRealm,
                pOutgoingName, pKingdom.name, pYear, "国无嗣，断统分地，强者受命",
                CountryEndKind.DynastyFall, house_surname);
            if (ImperialSystem.DethroneByPartition(pKingdom)) DynastyPhaseSystem.RefreshAfterDethrone(pKingdom);
            ApplyRoyalClanPolicy(pKingdom, actor, true);
            PatriarchalSystem.RefreshRoyalClanAfterCommit(pKingdom);
            AppendReigned(pKingdom, actor_id);
            pKingdom.data.set(DataS.schism_rolled_for, -1L);
            pKingdom.data.set(DataS.king_vacant_since, -1);
            PatriarchalSystem.InvalidateHeirPreview(pKingdom);
            PatriarchalSystem.MarkKingdomForRetry(pKingdom);
            return true;
        }

        private static void RecordPartitionNote(Kingdom pKingdom, int pYear, Actor pClaimant)
        {
            string text = pClaimant == null ? "国无嗣，断统分地，无人承统，诸城各自自立。"
                : "国无嗣，断统分地。" + pClaimant.getName() + "承统建「"
                    + RealmName.Derive(pKingdom.name) + "」，余诸城各自自立。";
            LineageLedger.RecordCountryEvent(pKingdom.getID(), CountryEventKind.Note, pYear,
                -1L, -1L, null, null, null, text);
        }

        /// <summary>
        /// 和平独立走 (pRebellion:false, pFellApart:true)；清君侧走 (pRebellion:true, pFellApart:false)，
        /// 与原版 <c>DiplomacyHelpersRebellion.startRebellion</c> 同参。
        /// </summary>
        private static Kingdom InvokeMakeOwnKingdom(City pCity, Actor pLeader, bool pRebellion)
        {
            if (_makeOwnKingdom == null)
            {
                _makeOwnKingdom = AccessTools.Method(typeof(City), "makeOwnKingdom");
            }

            if (_makeOwnKingdom == null || pCity == null) return null;

            try
            {
                return _makeOwnKingdom.Invoke(pCity,
                    new object[] { pLeader, pRebellion, !pRebellion }) as Kingdom;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 诸城自立失败：" + e.Message);
                return null;
            }
        }

        /// <summary>
        /// 清君侧开战：与原版 startRebellion 同序——旧国为进攻方、新国为叛乱方，战争类型 rebellion。
        /// startWar 是 internal，运行期经 AccessTools 调用；失败只记日志，不影响已成立的独立。
        /// </summary>
        private static bool InvokeStartRebellionWar(Kingdom pOld, Kingdom pNew)
        {
            if (pOld == null || pNew == null) return false;

            if (_startWar == null)
            {
                _startWar = AccessTools.Method(typeof(DiplomacyManager), "startWar",
                    new Type[] { typeof(Kingdom), typeof(Kingdom), typeof(WarTypeAsset), typeof(bool) });
            }

            if (_startWar == null)
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 清君侧开战失败：找不到 DiplomacyManager.startWar。");
                return false;
            }

            try
            {
                foreach (War existing in pOld.getWars(false))
                    if (existing.isMainAttacker(pOld) && existing.getAsset() == WarTypeLibrary.rebellion)
                    {
                        existing.joinDefenders(pNew);
                        return existing.data.list_defenders.Contains(pNew.getID());
                    }
                War war = _startWar.Invoke(World.world.diplomacy,
                    new object[] { pOld, pNew, WarTypeLibrary.rebellion, true }) as War;
                if (war == null) throw new InvalidOperationException("startWar returned null");
                if (pOld.hasAlliance())
                    foreach (Kingdom ally in pOld.getAlliance().kingdoms_hashset)
                        if (ally != pOld && ally.isOpinionTowardsKingdomGood(pOld)) war.joinAttackers(ally);
                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 清君侧开战失败：" + e.Message);
                return false;
            }
        }

        // ── 空位 ────────────────────────────────────────────────────

        /// <summary>
        /// SuccessionPending：保王国、不裂国、清空王位（execute prefix 已阻止原版），
        /// 等出生/成年/迁入/城主变化后下一轮重试。同一国家只报一次，免得每 tick 刷屏。
        /// </summary>
        private static void ReportPending(Kingdom pKingdom, KingdomSuccessionRequest pRequest,
            KingdomDecision pDecision)
        {
            // 年度节流：本游戏年不再重建候选池；事件或下一游戏年再试。
            PatriarchalSystem.BlockPendingRetry(pKingdom);

            if (!PendingLogged.Add(pKingdom.data.id)) return;

            LineageLedger.RecordPending(pKingdom,
                pRequest != null ? pRequest.PreviousId : -1L, pDecision.Reason);
            int year = Date.getCurrentYear();
            ChronicleEvents.RegisterToLastRecord(pKingdom, year,
                ReignEvent.LAW, ChronicleEvents.InterregnumText(
                    ChronicleEvents.Seed(pKingdom, year, "interregnum")));
            GenealogyArchive.RequestFlush();

            string detail = pDecision.Detail == null || pDecision.Detail.Length == 0
                ? string.Empty
                : "｜" + pDecision.Detail;
            UnityEngine.Debug.Log("[CN_Lineage] 王位空悬待续（" + pKingdom.name + "）：" +
                pDecision.Reason + detail + "。保王国、不裂国、不选路人、不越法度，等事件重试。");
        }

        // ── 已即位者历史事实（不参与候选资格）─────────────────────────

        /// <summary>
        /// 记录一次真实即位。除内核事务外，开国、读档恢复和受控闸门放行的直接 setKing
        /// 也要记。这里只保留「曾即位」事实，不再限制复位；逐任身份与次数由账本记录。
        /// 重复追加自动去重，旧键及其分号格式不变。
        /// </summary>
        public static void MarkReigned(Kingdom pKingdom, long pId)
        {
            // 读档也会回放 setKing。只有敕令绑定的君主已经换人时才清除。
            if (pKingdom?.data != null)
            {
                pKingdom.data.get(DataS.designated_heir_king_id, out long boundKingId, -1L);
                if (boundKingId != pId) PatriarchalSystem.ClearHeirDesignation(pKingdom);
            }
            AppendReigned(pKingdom, pId);
        }

        /// <summary>
        /// 读档/世界就绪时用账本里的即位记录补齐 reigned_ids（P5 的旧档迁移）。
        /// 只增不减：DataS 里已有的条目保留，账本只能证明「曾经即位」，不能反证「没即位」。
        /// </summary>
        public static void ReconcileReigned(Kingdom pKingdom)
        {
            if (pKingdom == null || pKingdom.data == null) return;

            List<long> ids = LineageLedger.AccessionIds(pKingdom.getID());
            if (ids.Count == 0) return;

            string raw = ReadReignedRaw(pKingdom);
            string merged = raw;
            for (int i = 0; i < ids.Count; i++)
            {
                merged = ReignedIds.Append(merged, ids[i]);
            }

            if (merged != raw) pKingdom.data.set(DataS.reigned_ids, merged);
        }

        private static void AppendReigned(Kingdom pKingdom, long pId)
        {
            if (pKingdom == null || pKingdom.data == null || pId <= 0L) return;
            pKingdom.data.set(DataS.reigned_ids, ReignedIds.Append(ReadReignedRaw(pKingdom), pId));
        }

        private static string ReadReignedRaw(Kingdom pKingdom)
        {
            if (pKingdom == null || pKingdom.data == null) return string.Empty;
            string raw;
            pKingdom.data.get(DataS.reigned_ids, out raw, string.Empty);
            return raw ?? string.Empty;
        }

        // ── 世界切换 ────────────────────────────────────────────────

        /// <summary>换图/读档：清掉跨世界缓存，避免旧世界的 kingdom id 撞上新的。</summary>
        public static void ResetWorld()
        {
            AccessionContextBridge.ResetWorld();
            _transactionCounter = 0L;
            PendingLogged.Clear();
        }

        // ── 日志 ────────────────────────────────────────────────────

        /// <summary>内核结局的中文说法：日志与国史 note 共用一处，不各写一套。</summary>
        private static string OutcomeWord(KingdomOutcome pOutcome)
        {
            switch (pOutcome)
            {
                case KingdomOutcome.Heir: return "血亲继位";
                case KingdomOutcome.LordReform: return "无嗣代立";
                case KingdomOutcome.SageReform: return "举国择贤改朝";
                default: return pOutcome.ToString();
            }
        }

        private static string Describe(Kingdom pKingdom, KingdomDecision pDecision, Actor pActor)
        {
            string kind = OutcomeWord(pDecision.Outcome);

            return kind + "：" + pActor.getName() + " 即位（" + pKingdom.name +
                "），档位=" + (string.IsNullOrEmpty(pDecision.TierName) ? pDecision.Tier.ToString() : pDecision.TierName) +
                "，原因=" + pDecision.Reason;
        }
    }
}
