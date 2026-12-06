using System;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.debug;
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

            List<MagistrateCandidate> candidates = CollectCandidates(kingdom, pCity, king, leader_id);
            long pick = MagistrateCore.Pick(candidates, equal_law, king_id, leader_id);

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

            TransferToCity(chosen, pCity);

            string previous_name = leader != null && leader.data != null ? leader.getName() : string.Empty;
            pCity.setLeader(chosen, true);
            if (leader != null && leader.data != null)
            {
                UnityEngine.Debug.Log("[CN_Lineage] 改任太守：" + pCity.name + " · " + previous_name +
                    " → " + chosen.getName());
            }

            return false;
        }

        internal static void ReviewRetirements()
        {
            if (!PatriarchalSystem.MagistrateTakeover || !LineageLedger.WorldReady ||
                LineageLedger.ReadOnly || World.world?.cities == null) return;
            List<City> cities = World.world.cities.list;
            for (int i = 0; i < cities.Count; i++)
            {
                try { TryRetire(cities[i]); }
                catch (Exception e) { ModClass.LogWarning("太守致仕巡检失败：" + e); }
            }
        }

        private static void TryRetire(City city)
        {
            if (city == null || city.data == null || city.isRekt() || city.isGettingCaptured()) return;
            Kingdom kingdom = city.kingdom;
            if (kingdom == null || kingdom.data == null || kingdom.isRekt()) return;
            Actor incumbent = city.leader;
            if (!IsResident(incumbent, city, kingdom) || incumbent.isKing() ||
                !incumbent.isAdult() || !OfficeRetirement.IsWilling(incumbent)) return;
            Actor king = kingdom.king;
            bool equalLaw = PatriarchalSystem.ResolveKingdomGender(kingdom, king) == GenderLaw.Equal;
            if (!MagistrateCore.KeepsSeat(true, incumbent.data.sex == ActorSex.Female, equalLaw,
                incumbent == king)) return;

            long kingId = king?.data?.id ?? -1L;
            long incumbentId = incumbent.data.id;
            long pick = MagistrateCore.Pick(CollectCandidates(kingdom, city, king, incumbentId),
                equalLaw, kingId, incumbentId);
            if (pick == MagistrateCore.None) return;
            Actor next = World.world.units.get(pick);
            if (next == null || next.data == null || next.isRekt() || !next.isAlive() ||
                next.isKing() || next.isCityLeader() || next.kingdom != kingdom ||
                LineageLedger.HasOfficeRetirement(pick, false)) return;
            if (SetProfession == null) throw new MissingMethodException("Actor.setProfession");

            TransferToCity(next, city);
            if (!IsResident(next, city, kingdom) || city.leader != incumbent ||
                !IsResident(incumbent, city, kingdom) || city.isGettingCaptured() ||
                next.isKing() || next.isCityLeader() || !LineageLedger.WorldReady ||
                LineageLedger.ReadOnly) return;
            city.setLeader(next, true);
            if (city.leader != next || !IsResident(next, city, kingdom)) return;

            LineageLedger.RecordOfficeRetirement(incumbentId, false, kingdom.data.id,
                city.data.id, pick, Date.getCurrentYear());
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

        /// <summary>从本国收集王族、直接姻亲及本城居民；分档与排序只在纯规则里做。</summary>
        private static List<MagistrateCandidate> CollectCandidates(Kingdom pKingdom, City pCity,
            Actor pKing, long pLeaderId)
        {
            List<MagistrateCandidate> candidates = new List<MagistrateCandidate>();
            Clan royal = World.world.clans.get(pKingdom.data.royal_clan_id);
            long royal_id = royal != null && !royal.isRekt() ? royal.getID() : -1L;
            HashSet<long> in_law_clans = CollectRoyalInLaws(royal_id);
            foreach (City city in pKingdom.getCities())
            {
                if (city == null || city.data == null || city.isRekt()) continue;
                foreach (Actor actor in city.units)
                {
                    if (actor == null || actor.data == null || actor.isRekt() || !actor.isAlive()) continue;
                    if (actor.kingdom != pKingdom || !PoliticalEligibility.CanHoldOffice(actor)) continue;
                    if (actor == pKing || actor.isKing()) continue;
                    // 别城的太守不能调任：原版同样排除，否则一座城会把另一座城的城主挖空。
                    if (actor.isCityLeader()) continue;
                    long actor_id = actor.data.id;
                    if (actor_id == pLeaderId || LineageLedger.HasOfficeRetirement(actor_id, false)) continue;

                    long clan_id = actor.hasClan() && !actor.clan.isRekt() ? actor.clan.getID() : -1L;
                    bool royal_member = royal_id > 0L && clan_id == royal_id;
                    bool in_law = !royal_member && in_law_clans.Contains(clan_id);
                    candidates.Add(new MagistrateCandidate(actor_id, actor.isAdult(),
                        actor.data.sex == ActorSex.Female, actor.city == pCity, royal_member,
                        in_law, actor.stewardship, actor.getAge()));
                }
            }

            return candidates;
        }

        private static HashSet<long> CollectRoyalInLaws(long pRoyalClanId)
        {
            HashSet<long> result = new HashSet<long>();
            if (pRoyalClanId <= 0L) return result;
            IReadOnlyList<ClanTie> ties = LineageLedger.ClanTies(pRoyalClanId);
            for (int i = 0; i < ties.Count; i++)
            {
                ClanTie tie = ties[i];
                if (tie == null || tie.kind != ClanTieKind.Marriage) continue;
                long other_id = MagistrateCore.DirectMarriageClan(pRoyalClanId,
                    tie.fromClanId, tie.toClanId);
                if (other_id > 0L) result.Add(other_id);
            }
            return result;
        }
    }
}
