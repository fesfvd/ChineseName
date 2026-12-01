using System;
using System.Collections.Generic;
using System.Globalization;
using Chinese_Name.constants;

namespace Chinese_Name.lineage
{
    public enum RebellionCause { Extinction, MinorRegency, ForeignReform }

    public sealed class RebellionCity
    {
        public long Id;
        public long LeaderId;
        public bool Capital;
        public int Loyalty;
        public int Warriors;
        public bool CanFound;
        public IReadOnlyList<long> Neighbours;
    }

    public sealed class RebellionPlan
    {
        public readonly List<long> Seeds = new List<long>();
        public readonly Dictionary<long, long> Owners = new Dictionary<long, long>();
    }

    /// <summary>宪法11.18：事件快照的确定性规划；复杂度 O(K(V+E))，K至多4。</summary>
    public static class RebellionPlanner
    {
        /// <summary>
        /// 宪法 11.18：首都与忠诚未低于门槛的城留旧国，只有明显离心的非首都城才参与规划。
        /// 门槛由 <see cref="LineageRules.REBELLION_LOYALTY_FLOOR"/> 控制（默认 -10）：
        /// 旧口径是「任何负忠诚都算」，实测改朝几乎必裂国，故收紧。
        /// 王位空悬到期（5.5.3）也走这一条判据——空悬只免除「血亲为空才可裂」这个前置，
        /// 不是免除忠诚。
        /// </summary>
        public static RebellionPlan Build(IReadOnlyList<RebellionCity> cities)
        {
            var plan = new RebellionPlan();
            var eligible = new Dictionary<long, RebellionCity>();
            var seeds = new List<RebellionCity>();
            if (cities == null) return plan;
            foreach (var city in cities)
            {
                if (city.Capital) continue;
                if (city.Loyalty >= LineageRules.REBELLION_LOYALTY_FLOOR) continue;
                eligible.Add(city.Id, city);
                if (city.CanFound && city.LeaderId > 0) seeds.Add(city);
            }
            seeds.Sort(delegate(RebellionCity a, RebellionCity b) {
                int power = b.Warriors.CompareTo(a.Warriors);
                return power != 0 ? power : a.Id.CompareTo(b.Id);
            });
            int limit = eligible.Count <= 6 ? 2 : eligible.Count <= 12 ? 3 : 4;
            var distances = new Dictionary<long, int>();
            for (int i = 0; i < Math.Min(limit, seeds.Count); i++) plan.Seeds.Add(seeds[i].Id);
            // Seeds are visited strongest first: equal-distance ownership never replaces an earlier seed.
            foreach (long seed in plan.Seeds)
            {
                var visited = new HashSet<long>();
                var queue = new Queue<long>();
                var depths = new Queue<int>();
                visited.Add(seed); queue.Enqueue(seed); depths.Enqueue(0);
                while (queue.Count > 0)
                {
                    long id = queue.Dequeue(); int depth = depths.Dequeue();
                    int before;
                    if (!distances.TryGetValue(id, out before) || depth < before)
                    { distances[id] = depth; plan.Owners[id] = seed; }
                    var neighbours = eligible[id].Neighbours;
                    if (neighbours == null) continue;
                    foreach (long next in neighbours)
                        if (eligible.ContainsKey(next) && visited.Add(next))
                        { queue.Enqueue(next); depths.Enqueue(depth + 1); }
                }
            }
            return plan;
        }

        public static bool ShouldRise(RebellionCause cause, bool adult, bool actualRegent,
            string regentKind, string oldSurname, string newSurname)
        {
            if (cause == RebellionCause.MinorRegency)
                return !adult && actualRegent &&
                    (regentKind == RegentKinds.Mother || regentKind == RegentKinds.ClanElder);
            return !string.IsNullOrEmpty(oldSurname) && !string.IsNullOrEmpty(newSurname) &&
                !string.Equals(oldSurname, newSurname, StringComparison.Ordinal);
        }

        public static string Gate(long kingdom, long term, RebellionCause cause)
        {
            // v2 的 term 是稳定 reignId；v1 的人物 id 不能冒充同数值的新任期。
            return "2|" + kingdom.ToString(CultureInfo.InvariantCulture) + "|" +
                term.ToString(CultureInfo.InvariantCulture) + "|" + ((int)cause).ToString(CultureInfo.InvariantCulture);
        }

        public static bool Consumed(string saved, long kingdom, long term, RebellionCause cause)
        { return string.Equals(saved, Gate(kingdom, term, cause), StringComparison.Ordinal); }
    }
}
