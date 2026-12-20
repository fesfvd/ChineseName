using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.debug;
#if !CN_SHARE
using Chinese_Name.diagnostics;
#endif
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// 太守任命（宪法 2.7 / v1.28）：把王国里的 Actor 翻译成 MagistrateCandidate，
    /// 交给纯逻辑 MagistrateCore 定人，再走原版 City.setLeader 落笔。
    ///
    /// 为什么要接管：原版 CityBehCheckLeader 的三条来源（皇家氏族池、带族池、市民掷骰）
    /// 都没有性别门，父系国因此会出现女太守；而继承内核又排除女性，
    /// 「各城皆女太守」就成了永久无君（宪法 2.3.2、11.32）。
    ///
    /// 这里只决定「谁当太守」，不复制原版的 profession / addRuler / 忠诚变化——
    /// 这些都留在 City.setLeader 里，保证与原版同一套副作用。
    /// </summary>
    internal static class MagistrateService
    {
        // 每城每年最多算一次：没有合格人选的城会被 AI 每个 tick 问一遍，
        // 不节流就要每 tick 扫全国单位（城数 × 人口）。年度清表见 ResetYear。
        private static readonly HashSet<long> AttemptedThisYear = new HashSet<long>();
        private static readonly MethodInfo SetProfession = AccessTools.Method(typeof(Actor),
            "setProfession", new[] { typeof(UnitProfession), typeof(bool) });

        internal static void ResetYear()
        {
            AttemptedThisYear.Clear();
        }

        /// <summary>
        /// 按宪法 2.7 维持一座城的太守。
        /// 返回 true = 在位者合资格，原版可继续走（checkLeaderClan 会替无族太守立族）；
        /// 返回 false = 本 tick 由宗法接管，不放行原版任选（含「允许空缺」的情形）。
        /// </summary>
        internal static bool Maintain(City pCity)
        {
            if (pCity == null || pCity.data == null || pCity.isRekt()) return true;
            Kingdom kingdom = pCity.kingdom;
            if (kingdom == null || kingdom.data == null) return true;
            // 攻城期间城主由占领流程接管，原版 checkFindLeader 也在这里早退。
            if (pCity.isGettingCaptured()) return true;

            Actor king = kingdom.king;
            if (king != null && (king.data == null || king.isRekt())) king = null;
            long king_id = king != null ? king.data.id : -1L;

            Actor leader = pCity.hasLeader() ? pCity.leader : null;
            bool leader_in_kingdom = leader != null && leader.city == pCity && leader.kingdom == kingdom &&
                PoliticalEligibility.CanHoldOffice(leader);
            if (leader_in_kingdom && leader.data != null && !leader.isRekt() && leader.isAdult() &&
                leader.data.id != king_id && leader.data.sex != ActorSex.Female)
            {
                // 成年男子既合父系也合平权，不必读法度（稳态快路径，每 tick 只做几次判断）。
                return true;
            }

            long city_id = pCity.data.id;
            if (!AttemptedThisYear.Add(city_id)) return false;

            bool equal_law = PatriarchalSystem.ResolveKingdomGender(kingdom, king) == GenderLaw.Equal;
            long leader_id = leader != null && leader.data != null ? leader.data.id : -1L;

            if (leader != null && leader.data != null)
            {
                bool leader_is_king = leader.data.id == king_id;
                if (leader_in_kingdom && !leader.isRekt() &&
                    MagistrateCore.KeepsSeat(leader.isAdult(), leader.data.sex == ActorSex.Female,
                        equal_law, leader_is_king))
                {
                    return true;
                }
            }

            List<MagistrateCandidate> candidates = CollectCandidates(kingdom, pCity, king, leader_id, out var current);
            long pick = MagistrateCore.Pick(candidates, equal_law, king_id, leader_id);
#if !CN_SHARE
            using var audit = RuntimeAuditBridge.ObserveMagistrate(pCity, candidates, equal_law, king_id,
                leader_id, current, pick, leader == null ? "vacancy" : "ineligible");
#endif

            if (pick == MagistrateCore.None)
            {
                // 宪法 2.7.5：没有合格人选就允许空缺，绝不退回去留一位不合族法的太守。
                if (leader != null)
                {
                    pCity.removeLeader();
                    UnityEngine.Debug.Log("[CN_Lineage] 无合资格太守，城守空缺：" + pCity.name);
                }
                return false;
            }

            Actor chosen = World.world.units.get(pick);
            if (chosen == null || chosen.data == null || chosen.isRekt() || !PoliticalEligibility.CanHoldOffice(chosen)) return false;

            City previousCity = chosen.city;
            TransferToCity(chosen, pCity);

            string previous_name = leader != null && leader.data != null ? leader.getName() : string.Empty;
            pCity.setLeader(chosen, true);
            if (pCity.leader == chosen) ClanBranchMigration.FollowOffice(chosen, previousCity, pCity);
            if (leader != null && leader.data != null)
            {
                UnityEngine.Debug.Log("[CN_Lineage] 改任太守：" + pCity.name + " · " + previous_name +
                    " → " + chosen.getName());
            }

            return false;
        }

        internal static void ReviewAll()
        {
            if (!PatriarchalSystem.MagistrateTakeover || !LineageLedger.WorldReady ||
                LineageLedger.ReadOnly || World.world?.cities == null) return;
            List<City> cities = World.world.cities.list;
            for (int i = 0; i < cities.Count; i++)
            {
                try { Review(cities[i]); }
                catch (Exception e) { ModClass.LogWarning("太守考课巡检失败：" + e); }
            }
        }

        private static void Review(City city)
        {
            if (city == null || city.data == null || city.isRekt() || city.isGettingCaptured()) return;
            Kingdom kingdom = city.kingdom;
            if (kingdom == null || kingdom.data == null || kingdom.isRekt()) return;
            Actor incumbent = city.leader;
            if (!IsResident(incumbent, city, kingdom) || incumbent.isKing() || !incumbent.isAdult()) return;
            int year = Date.getCurrentYear();
            long incumbentId = incumbent.data.id;
            int appointment = LocalOfficeTerm.Appointment(city.data.past_rulers, incumbentId, year);
            int since = LocalOfficeTerm.Observe(incumbent, city, appointment, year);
            city.data.get(DataS.civil_review_actor, out long scheduled, -1L);
            city.data.get(DataS.civil_review_year, out int due, -1);
            if (scheduled != incumbentId || due < 0)
            {
                due = OfficeTermCore.Next(appointment);
                city.data.set(DataS.civil_review_actor, incumbentId);
                city.data.set(DataS.civil_review_year, due);
            }
            if (kingdom.hasEnemies()) return;
            bool retire = OfficeRetirement.IsWilling(incumbent);
            OfficeReview review = OfficeTermCore.Review(year, since, due, false);
            if (!retire && review == OfficeReview.Wait) return;
            Actor king = kingdom.king;
            bool equalLaw = PatriarchalSystem.ResolveKingdomGender(kingdom, king) == GenderLaw.Equal;
            if (!MagistrateCore.KeepsSeat(true, incumbent.data.sex == ActorSex.Female, equalLaw,
                incumbent == king)) return;

            long kingId = king?.data?.id ?? -1L;
            var candidates = CollectCandidates(kingdom, city, king, incumbentId, out var current);
            bool mustLeave = retire || review == OfficeReview.Replace;
            long pick = MagistrateCore.Review(candidates, equalLaw, kingId, current, mustLeave);
#if !CN_SHARE
            using var audit = RuntimeAuditBridge.ObserveMagistrate(city, candidates, equalLaw, kingId,
                incumbentId, current, pick, retire ? "retirement" : mustLeave ? "term_limit" : "review", since);
#endif
            if (pick == MagistrateCore.None)
            {
                if (!mustLeave) city.data.set(DataS.civil_review_year, OfficeTermCore.Next(year));
                return;
            }
            Actor next = World.world.units.get(pick);
            if (next == null || next.data == null || next.isRekt() || !next.isAlive() ||
                next.isKing() || next.isCityLeader() || next.kingdom != kingdom ||
                LineageLedger.HasOfficeRetirement(pick, false)) return;
            if (SetProfession == null) throw new MissingMethodException("Actor.setProfession");

            City previousCity = next.city;
            TransferToCity(next, city);
            if (!IsResident(next, city, kingdom) || city.leader != incumbent ||
                !IsResident(incumbent, city, kingdom) || city.isGettingCaptured() ||
                next.isKing() || next.isCityLeader() || !LineageLedger.WorldReady ||
                LineageLedger.ReadOnly) return;
            city.setLeader(next, true);
            if (city.leader != next || !IsResident(next, city, kingdom)) return;
            ClanBranchMigration.FollowOffice(next, previousCity, city);

            if (retire) LineageLedger.RecordOfficeRetirement(incumbentId, false, kingdom.data.id,
                city.data.id, pick, year);
            else LocalOfficeTerm.Release(incumbent, city, year);
            SetProfession.Invoke(incumbent, new object[] { UnitProfession.Unit, true });
        }

        private static bool IsResident(Actor actor, City city, Kingdom kingdom)
        {
            return actor != null && actor.data != null && !actor.isRekt() && actor.isAlive() &&
                actor.city == city && actor.kingdom == kingdom && city.kingdom == kingdom &&
                PoliticalEligibility.CanHoldOffice(actor);
        }

        private static void TransferToCity(Actor actor, City city)
        {
            if (actor.city == city) return;
            // 与 tryGetClanLeader 同一套调任手续：先卸武士，再落城。
            actor.stopBeingWarrior();
            actor.joinCity(city);
        }

        private static List<MagistrateCandidate> CollectCandidates(Kingdom pKingdom, City pCity,
            Actor pKing, long pLeaderId, out MagistrateCandidate current)
        {
            List<MagistrateCandidate> candidates = new List<MagistrateCandidate>();
            Clan royal = World.world.clans.get(pKingdom.data.royal_clan_id);
            long royal_id = royal != null && !royal.isRekt() ? royal.getID() : -1L;
            pKingdom.data.get(DataS.designated_heir_id, out long heirId, -1L);
            Actor declaredHeir = null;
            if (heirId > 0)
            {
                Actor heir = PatriarchalSystem.ReadCourtHeir(pKingdom, out bool declared, out _);
                if (declared) declaredHeir = heir;
            }
            HashSet<long> in_law_clans = CollectRoyalInLaws(pKingdom, declaredHeir);
            current = pCity.leader?.data != null ? Describe(pCity.leader, false) : default;
            MagistrateCandidate Describe(Actor actor, bool former)
            {
                long clanId = actor.hasClan() && !actor.clan.isRekt() ? actor.clan.getID() : -1L;
                bool royalMember = royal_id > 0L && clanId == royal_id;
                return new MagistrateCandidate(actor.data.id, actor.isAdult(), actor.data.sex == ActorSex.Female,
                    actor.city == pCity, royalMember, !royalMember && in_law_clans.Contains(clanId),
                    actor.stewardship, actor.getAge(), former);
            }
            foreach (City city in pKingdom.getCities())
            {
                if (city == null || city.data == null || city.isRekt()) continue;
                foreach (Actor actor in city.units)
                {
                    if (actor == null || actor.data == null || actor.isRekt() || !actor.isAlive()) continue;
                    if (actor.kingdom != pKingdom || !PoliticalEligibility.CanHoldOffice(actor)) continue;
                    if (actor == pKing || actor.isKing()) continue;
                    // 别城的太守不能调任：原版同样排除，否则一座城会把另一座城的城主挖空。
                    if (actor.isCityLeader() || actor.army?.getCaptain() == actor) continue;
                    long actor_id = actor.data.id;
                    if (actor_id == pLeaderId || LineageLedger.HasOfficeRetirement(actor_id, false)) continue;

                    var candidate = Describe(actor, actor.city != pCity && LineageLedger.HasLordship(actor_id));
                    if (!candidate.Resident && !candidate.RoyalClan && !candidate.RoyalInLaw && !candidate.FormerGovernor) continue;
                    if (!LocalOfficeTerm.Avoids(actor, pCity)) candidates.Add(candidate);
                }
            }

            return candidates;
        }

        internal static HashSet<long> CollectRoyalInLaws(Kingdom kingdom, Actor declaredHeir)
        {
            Actor ruler = kingdom.king;
            if (ruler?.data == null || !ruler.isAlive() || ruler.isRekt() || ruler.kingdom != kingdom)
                return new HashSet<long>();
            Actor spouse = ruler.lover;
            long spouseClan = spouse?.data != null && spouse.isAlive() && spouse.lover == ruler
                ? CurrentClan(spouse) : -1L;
            bool matrilineal = PatriarchalSystem.ResolveKingdomGender(kingdom, ruler) == GenderLaw.FemaleOnly;
            return MagistrateCore.RoyalInLawClans(CurrentClan(ruler), spouseClan, matrilineal,
                Family(ruler), declaredHeir == null ? (KinNode?)null : Family(declaredHeir), ParentClan);
        }

        private static KinNode Family(Actor actor)
        {
            if (!GenealogyArchive.TryGetNode(actor.getID(), out KinNode node))
                node = new KinNode { id = actor.getID() };
            if (node.mother <= 0) actor.data.get(DataS.mother_id, out node.mother, -1L);
            if (node.father <= 0) actor.data.get(DataS.father_id, out node.father, -1L);
            return node;
        }

        private static long CurrentClan(Actor actor) =>
            actor.clan?.data != null && !actor.clan.isRekt() ? actor.clan.getID() : -1L;

        private static long ParentClan(long parentId)
        {
            Actor parent = World.world.units.get(parentId);
            return parent?.data != null && parent.isAlive() && !parent.isRekt()
                ? CurrentClan(parent) : LineageLedger.UniqueRecordedClan(parentId);
        }
    }
}
