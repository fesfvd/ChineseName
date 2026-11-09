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
                    "改朝：" + pDecision.Reason);
            }

            ApplyRoyalClanPolicy(pKingdom, actor, reform);

            if (pDecision.ConsumesReign) AppendReigned(pKingdom, actor_id);

            // 本轮继承结束：清群雄「一次门」，下一次绝嗣重新掷。
            pKingdom.data.set(DataS.schism_rolled_for, -1L);
            PendingLogged.Remove(pKingdom.data.id);
            PatriarchalSystem.MarkKingdomForRetry(pKingdom);

            UnityEngine.Debug.Log("[CN_Lineage] 继承内核：" + Describe(pKingdom, pDecision, actor));
        }

        /// <summary>
        /// 幼主辅政记录（宪法 11.9.1(3)）：只记录，不改变法统、行政权或 Kingdom.king。
        /// 先记母后，再退到宗子/族老；都没有就只留「幼主在位」。
        /// </summary>
        private static void ApplyRegentRecord(Kingdom pKingdom, Actor pKing)
        {
            pKingdom.data.set(DataS.regent_id, -1L);
            pKingdom.data.set(DataS.regent_kind, string.Empty);
            pKingdom.data.set(DataS.regent_reason, string.Empty);

            if (pKing == null || pKing.data == null || pKing.isAdult()) return;

            Actor mother = World.world.units.get(KinUtils.GetMotherId(pKing));
            if (mother != null && mother.data != null && mother.isAlive() && !mother.isRekt() &&
                mother.kingdom == pKingdom)
            {
                pKingdom.data.set(DataS.regent_id, mother.data.id);
                pKingdom.data.set(DataS.regent_kind, "Mother");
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
                    pKingdom.data.set(DataS.regent_kind, "ClanElder");
                    pKingdom.data.set(DataS.regent_reason, "幼主在位，宗正辅政");
                    return;
                }
            }

            pKingdom.data.set(DataS.regent_kind, "RecordedCounsel");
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
        /// 宪法 11.11.6：非首都、有活城主的城按兵力从强到弱排序，最强的 1–2 家走原版清君侧——
        /// makeOwnKingdom(leader, pRebellion:true, pFellApart:false) + 叛乱战争；其余仍按 pFellApart:true
        /// 和平独立。旧国保留首都，不销毁、法统不置 None。原版方法 internal，运行期经 AccessTools 调用。
        /// </summary>
        private static void PerformSchism(Kingdom pKingdom, KingdomSuccessionRequest pRequest)
        {
            // 没有首都就没有「旧国只余首都」可言；宁可留给下一轮 Pending，也不把全部城市拆走。
            if (!pKingdom.hasCapital() || pKingdom.capital == null)
            {
                UnityEngine.Debug.LogWarning("[CN_Lineage] 群雄逐鹿跳过：王国没有首都（" +
                    pKingdom.name + "），保王国等下一轮。");
                return;
            }

            List<City> rebels = new List<City>();
            foreach (City city in pKingdom.getCities())
            {
                if (city == pKingdom.capital || !city.hasLeader()) continue;
                rebels.Add(city);
            }

            // 强藩先反：城内兵力多者先，同兵力 id 小者先（确定性，不掷骰）。
            rebels.Sort(CompareRebelPower);

            List<long> city_ids = new List<long>();
            List<long> new_kingdom_ids = new List<long>();
            int year = Date.getCurrentYear();

            int founded = 0;
            int rebellions = 0;
            int wars = 0;
            for (int i = 0; i < rebels.Count; i++)
            {
                Actor leader = rebels[i].leader;
                if (leader == null || !leader.isAlive()) continue;

                City city = rebels[i];
                bool rebellion = rebellions < LineageRules.SCHISM_WAR_REBELS;
                Kingdom founded_kingdom = InvokeMakeOwnKingdom(city, leader, rebellion);
                if (founded_kingdom == null) continue;

                founded++;
                city_ids.Add(city.getID());
                new_kingdom_ids.Add(founded_kingdom.getID());

                if (rebellion)
                {
                    rebellions++;
                    if (InvokeStartRebellionWar(pKingdom, founded_kingdom)) wars++;
                }

                // 裂国关系双侧落账：母国 SplitOff、子国 SplitFrom + 子国 Founded（D103/c）。
                LineageLedger.RecordCountrySplit(pKingdom.getID(), pKingdom.name,
                    founded_kingdom.getID(), founded_kingdom.name, year, "群雄逐鹿");
            }

            if (founded > 0)
            {
                if (pKingdom.hasAlliance()) pKingdom.getAlliance().leave(pKingdom, true);
                WorldLog.logFracturedKingdom(pKingdom);

                // 宪法 11.11.6：账本记旧王、roll、自立城清单、新国 id 与开战家数。
                LineageLedger.RecordSchism(pKingdom,
                    pRequest != null ? pRequest.PreviousId : -1L,
                    pRequest != null ? pRequest.SchismRoll : -1f,
                    city_ids, new_kingdom_ids, wars);
                GenealogyArchive.Flush();
            }

            UnityEngine.Debug.Log("[CN_Lineage] 群雄逐鹿命中（" + pKingdom.name + "）：roll=" +
                (pRequest != null ? pRequest.SchismRoll.ToString("0.###") : "?") +
                "，自立 " + founded + "/" + rebels.Count + " 城（清君侧开战 " + wars + " 家），" +
                "旧国只余首都，下一轮按领主改朝或空位收尾。");
        }

        /// <summary>城内兵力多者先；同兵力按 id 升序，保证同一存档反复重算次序一致。</summary>
        private static int CompareRebelPower(City pLeft, City pRight)
        {
            int left = pLeft != null ? pLeft.countUnits() : 0;
            int right = pRight != null ? pRight.countUnits() : 0;
            if (left != right) return right.CompareTo(left);
            long left_id = pLeft != null ? pLeft.getID() : 0L;
            long right_id = pRight != null ? pRight.getID() : 0L;
            return left_id.CompareTo(right_id);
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
                object war = _startWar.Invoke(World.world.diplomacy,
                    new object[] { pOld, pNew, WarTypeLibrary.rebellion, true });
                return war != null;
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
            ChronicleEvents.RegisterToLastRecord(pKingdom, Date.getCurrentYear(),
                ReignEvent.LAW, ChronicleEvents.InterregnumText());
            GenealogyArchive.Flush();

            UnityEngine.Debug.Log("[CN_Lineage] 王位空悬待续（" + pKingdom.name + "）：" +
                pDecision.Reason + "。保王国、不裂国、不选路人、不立女性，等事件重试。");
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

        private static string Describe(Kingdom pKingdom, KingdomDecision pDecision, Actor pActor)
        {
            string kind;
            switch (pDecision.Outcome)
            {
                case KingdomOutcome.Heir: kind = "血亲继位"; break;
                case KingdomOutcome.LordReform: kind = "领主改朝"; break;
                case KingdomOutcome.SageReform: kind = "举国择贤改朝"; break;
                default: kind = pDecision.Outcome.ToString(); break;
            }

            return kind + "：" + pActor.getName() + " 即位（" + pKingdom.name +
                "），档位=" + (string.IsNullOrEmpty(pDecision.TierName) ? pDecision.Tier.ToString() : pDecision.TierName) +
                "，原因=" + pDecision.Reason;
        }
    }
}
