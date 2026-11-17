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
    ///   Install   —— Heir / 领主改朝 / 择贤改朝：立君、写法统、受控写皇家氏族、记一生一次；
    ///   Schism    —— 群雄逐鹿命中：走原版同一条自立路（makeOwnKingdom），旧国只余首都；
    ///   Pending   —— 空王位、保王国，等事件重试，不让原版裂国或单城旁路。
    ///
    /// 事务边界：InstallKing 期间 _txKingdomId 有效，setKing 的闸门放行、
    /// trySetRoyalClan 被抑制——皇家氏族由 ApplyRoyalClanPolicy 显式决定，
    /// 不再让原版在不知情的情况下改法统（方案 7.2）。
    /// </summary>
    internal static class SuccessionEffects
    {
        private static long _txKingdomId = -1L;
        private static long _txActorId = -1L;

        private static readonly HashSet<long> PendingLogged = new HashSet<long>();
        private static MethodInfo _makeOwnKingdom;
        private static MethodInfo _startWar;
        private static long _transactionCounter;

        // ── 事务状态（供 setKing 闸门与 trySetRoyalClan 抑制查询）────

        public static bool InTransaction(Kingdom pKingdom, Actor pActor)
        {
            if (_txKingdomId < 0L) return false;
            if (pKingdom == null || pKingdom.data == null || pKingdom.data.id != _txKingdomId) return false;
            return pActor != null && pActor.data != null && pActor.data.id == _txActorId;
        }

        public static bool RoyalClanSuppressed(Kingdom pKingdom)
        {
            if (_txKingdomId < 0L) return false;
            return pKingdom != null && pKingdom.data != null && pKingdom.data.id == _txKingdomId;
        }

        // ── 提交 ────────────────────────────────────────────────────

        /// <summary>把内核决定写回世界。只依据 Outcome 分派，不再做任何礼制判断。</summary>
        public static void Commit(Kingdom pKingdom, KingdomSuccessionRequest pRequest,
            KingdomDecision pDecision)
        {
            if (pKingdom == null || pKingdom.data == null || pDecision == null) return;

            // P5：一次继承一个事务 id，账本事件与即位记录共用，事后能复盘「这次为什么这样走」。
            LineageLedger.CurrentTransactionId = ++_transactionCounter;
            try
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

                    case KingdomOutcome.Pending:
                        ReportPending(pKingdom, pRequest, pDecision);
                        break;
                }
            }
            finally
            {
                LineageLedger.CurrentTransactionId = -1L;
            }

            // 原版 execute 在决定之前会 clearKingData；prefix 跳过了原方法，这里补上。
            // 王位确实空着（裂国 / Pending）时不能继续挂着已死的 king 引用：
            // 那会让 hasKing() 为真、UI 和原版行为都按「王还在」处理。
            if (!pKingdom.hasKing() || pKingdom.king == null || !pKingdom.king.isAlive())
            {
                pKingdom.clearKingData();
            }
        }

        // ── 立君与改朝 ──────────────────────────────────────────────

        private static void Install(Kingdom pKingdom, KingdomSuccessionRequest pRequest,
            KingdomDecision pDecision)
        {
            Actor actor = World.world.units.get(pDecision.KingId);
            if (actor == null || actor.data == null)
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 继承内核选中的继承人已不存在：id=" +
                    pDecision.KingId + "（" + pKingdom.name + "）");
                return;
            }

            long actor_id = actor.data.id;

            // 改朝会同时换国号与国名，旧值必须在立君／改名之前取到：
            // InstallKing 内部的 RecordAccession 会用本任国号覆盖，RenameKingdom 会覆盖国名，
            // 之后再读就只能拿到新值，前朝会被贴上下一朝的名字（D111）。
            string outgoing_realm = LineageLedger.CurrentDynastyRealm(pKingdom.getID());
            string outgoing_name = pKingdom.name ?? string.Empty;
            string oldSurname = pRequest.OutgoingClanSurname;
            string newSurname = ClanSurname(actor.clan);
            // 冻结原在任领主与忠诚，InstallKing会卸领主，royal clan提交会改变族姓证据。
            List<RebellionCity> cities = CaptureCities(pKingdom);
            foreach (var city in cities)
                if (city.LeaderId == actor_id) city.CanFound = false; // 新君保位，其原城不能再以他发起。

            // P5：幼主辅政记录。必须在 setKing 之前写，账本交接时才能读到。
            ApplyRegentRecord(pKingdom, actor);

            // 事务内调用 setKing：闸门放行、trySetRoyalClan 抑制，皇家氏族随后显式写。
            _txKingdomId = pKingdom.data.id;
            _txActorId = actor_id;
            LineageLedger.CurrentAccessionKind = pDecision.Outcome == KingdomOutcome.Heir
                ? AccessionKinds.LawfulAccession
                : AccessionKinds.DynastyFounded;

            try
            {
                InstallKing(pKingdom, actor);
            }
            finally
            {
                _txKingdomId = -1L;
                _txActorId = -1L;
                LineageLedger.CurrentAccessionKind = string.Empty;
            }

            // 法统迁移是内核的另一个纯函数（Heir 保太祖、改朝换太祖）。
            PolityState next = SuccessionKernel.TransitionPolity(pRequest != null ? pRequest.Polity : PolityState.None,
                pDecision);
            PolityStateStore.Write(pKingdom, next);

            // 改朝必须在立君之后改国号：新太祖就位，getActorAsset 才会取到他的种族模板。
            bool reform = pDecision.Outcome != KingdomOutcome.Heir;
            if (reform)
            {
                Chinese_Name.utils.RealmNamer.RenameKingdom(pKingdom);
                // 新国号由账本从改名后的国名剥出；这里只交旧朝的国号与国名，供封朝使用。
                LineageLedger.RecordCountryDynastyChanged(pKingdom.getID(), outgoing_realm,
                    outgoing_name, pKingdom.name, Date.getCurrentYear(),
                    "改朝：" + OutcomeWord(pDecision.Outcome));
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

            long term = actor_id; // 一生一次即位使actor id在本国唯一标识此任。
            long previousId = pRequest != null ? pRequest.PreviousId : -1L;
            pKingdom.data.get(DataS.regent_id, out long regentId, -1L);
            pKingdom.data.get(DataS.regent_kind, out string regentKind, RegentKinds.None);
            Actor regent = regentId > 0 ? World.world.units.get(regentId) : null;
            bool actualRegent = regent != null && regent.isAlive() && !regent.isRekt();
            if (pKingdom.king == actor)
            {
                CheckAccessionRebellion(pKingdom, term, previousId, RebellionCause.MinorRegency, cities,
                    actor.isAdult(), actualRegent, regentKind, oldSurname, newSurname);
                if (pDecision.Outcome == KingdomOutcome.LordReform)
                    CheckAccessionRebellion(pKingdom, term, previousId, RebellionCause.ForeignReform, cities,
                        actor.isAdult(), actualRegent, regentKind, oldSurname, newSurname);
            }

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
                mother.kingdom == pKingdom)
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
                    chief.isAlive() && !chief.isRekt() && chief.isAdult())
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
        private static void InstallKing(Kingdom pKingdom, Actor pActor)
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

            pKingdom.setKing(pActor, false);
            WorldLog.logNewKing(pKingdom);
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
            ExecuteRebellion(pKingdom, pRequest.RebellionCities, pRequest.RebellionPlan,
                RebellionCause.Extinction, pRequest.PreviousId);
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
            return cause == RebellionCause.Extinction ? DataS.rebellion_extinction_v1 :
                cause == RebellionCause.MinorRegency ? DataS.rebellion_regency_v1 : DataS.rebellion_reform_v1;
        }

        public static bool RebellionConsumed(Kingdom kingdom, long term, RebellionCause cause)
        {
            kingdom.data.get(GateKey(cause), out string saved, string.Empty);
            return RebellionPlanner.Consumed(saved, kingdom.getID(), term, cause);
        }

        public static void ConsumeRebellion(Kingdom kingdom, long term, RebellionCause cause)
        { kingdom.data.set(GateKey(cause), RebellionPlanner.Gate(kingdom.getID(), term, cause)); }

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
            if (plan == null || plan.Seeds.Count == 0)
            {
                // 绝嗣裂国本应至少有一个可立之城；为空说明无首都或全城忠诚不为负，留一条线索。
                if (cause == RebellionCause.Extinction)
                    UnityEngine.Debug.Log("[CN_Lineage] 分国未发生：" + old.name +
                        " 无可立之城（首都或忠诚条件不满足），保王国等下一轮。");
                return;
            }
            var cities = new Dictionary<long, City>();
            foreach (City city in old.getCities()) cities.Add(city.getID(), city);
            var facts = new Dictionary<long, RebellionCity>();
            foreach (var city in snapshots) facts.Add(city.Id, city);
            var founded = new Dictionary<long, Kingdom>();
            var cityIds = new List<long>(); var kingdomIds = new List<long>();
            int wars = 0; int year = Date.getCurrentYear();
            // 国史的分裂事由按宪法 11.18.4 分写：绝嗣只记争立，不以清君侧为旗号。
            string splitNote = cause == RebellionCause.Extinction ? "强藩争立" :
                cause == RebellionCause.MinorRegency ? "幼主践祚，强藩争立" : "异姓承统，强藩争立";
            // 全部种子先执行，失败后不补选、不把其附城塞给其它强藩。
            foreach (long seed in plan.Seeds)
            {
                // 快照与实时城集合之间隔着立君、改名与皇家氏族提交，城可能已灭或易主。
                City city;
                RebellionCity fact;
                if (!cities.TryGetValue(seed, out city) || !facts.TryGetValue(seed, out fact)) continue;
                Actor leader = World.world.units.get(fact.LeaderId);
                if (city.kingdom != old || leader == null || !PatriarchalSystem.CanFoundKingdom(leader)) continue;
                Kingdom next = InvokeMakeOwnKingdom(city, leader, true);
                if (next == null) continue;
                leader.joinCity(city);
                founded.Add(seed, next); cityIds.Add(seed); kingdomIds.Add(next.getID());
                if (InvokeStartRebellionWar(old, next))
                {
                    wars++;
                    string text = cause == RebellionCause.Extinction
                        ? ChronicleEvents.ContestedSuccessionText(city.name, ChronicleEvents.Seed(old, year, "contested|" + seed))
                        : ChronicleEvents.QingJunCeText(city.name, ChronicleEvents.Seed(old, year, "qingjunce|" + seed));
                    if (!ChronicleEvents.Register(old, year, ReignEvent.REVOLT, text, ReignTag.CivilWar))
                        ChronicleEvents.RegisterToLastRecord(old, year, ReignEvent.REVOLT, text, ReignTag.CivilWar);
                }
                LineageLedger.RecordCountrySplit(old.getID(), old.name, next.getID(), next.name, year, splitNote);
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

        // ── 一生一次即位 ────────────────────────────────────────────

        public static bool HasReigned(Kingdom pKingdom, long pId)
        {
            return ReignedIds.Contains(ReadReignedRaw(pKingdom), pId);
        }

        /// <summary>
        /// 记录一次真实即位。除内核事务外，开国、读档恢复和受控闸门放行的直接 setKing
        /// 也要记：一生一次是终身事实，不能只覆盖内核走过的路径。重复追加自动去重。
        /// </summary>
        public static void MarkReigned(Kingdom pKingdom, long pId)
        {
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
            _txKingdomId = -1L;
            _txActorId = -1L;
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
                case KingdomOutcome.LordReform: return "领主改朝";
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
