using System;
using System.Collections.Generic;

namespace Chinese_Name.lineage
{
    /// <summary>断统分地里"谁有资格承接法统"的两席。</summary>
    public enum VacancyClaimSeat { None, CapitalHolder, Strongest }

    /// <summary>断统快照里的一座城（宪法 5.7.2：只看快照，不在规划里重算）。</summary>
    public sealed class VacancyCity
    {
        public long Id;
        public long LeaderId;
        public bool Capital;
        public int Warriors;
        /// <summary>在任城主是否通过 CanFoundKingdom（能立国）。</summary>
        public bool CanFound;
        /// <summary>在任城主是否为男性（空悬摄政的资格，宪法 5.5.5）。</summary>
        public bool Male;
        public IReadOnlyList<long> Neighbours;
        /// <summary>相邻的境外有主城所属王国 id（空悬并入的候选，宪法 5.5.5）。</summary>
        public IReadOnlyList<long> ForeignNeighbours;
    }

    /// <summary>分地后的一块：一位城主的全部城。承接者的块留在旧国，其余各立新国。</summary>
    public sealed class VacancyBlock
    {
        public long LeaderId;
        public int Warriors;
        public readonly List<long> Cities = new List<long>();
        public bool HoldsCapital;
    }

    /// <summary>一次断统分地的完整结果（可复算、可入档审计）。</summary>
    public sealed class VacancyPartition
    {
        /// <summary>按实力降序排好的块；第一块是分地后最强者。</summary>
        public readonly List<VacancyBlock> Blocks = new List<VacancyBlock>();

        /// <summary>一处都归不到任何块的城：仍归旧国，留待下一轮（宪法 5.7.7）。</summary>
        public readonly List<long> Landless = new List<long>();

        /// <summary>承接法统的城主；0 表示无人宣称成功。</summary>
        public long Claimant;

        /// <summary>命中时的那一席（CapitalHolder / Strongest / None）。</summary>
        public VacancyClaimSeat Seat = VacancyClaimSeat.None;

        /// <summary>命中那一席的概率 p ＝ 该城主兵力 ÷ 参与者兵力之和。</summary>
        public double ClaimChance;

        /// <summary>命中那一席的骰值（0 ≤ 值 &lt; 1，小于 p 即成功）。</summary>
        public double ClaimRoll = -1;

        /// <summary>依次掷过的每一席：席位、概率、骰值。史录要能逐条复查。</summary>
        public readonly List<VacancyRoll> Rolls = new List<VacancyRoll>();

        /// <summary>承接者原本不据首都时，首都是否已随法统转归他（宪法 5.7.6，只转这一城）。</summary>
        public bool CapitalTransferred;
    }

    /// <summary>一次宣称掷骰的留痕。</summary>
    public sealed class VacancyRoll
    {
        public VacancyClaimSeat Seat;
        public long LeaderId;
        public double Chance;
        public double Value;
        public bool Succeeded;
    }

    /// <summary>
    /// 断统分地规划（宪法 5.7.4–5.7.6，v1.34）。纯数据：不碰 Actor/Clan/Kingdom，不发起战争，
    /// 也不改任何快照。调用方把冻结好的 <see cref="VacancyCity"/> 递进来，拿回一套可复算的分地计划。
    ///
    /// 与 <see cref="RebellionPlanner"/> 的区别是硬性的：
    ///   - 清君侧只看负忠诚的非首都城，旧国永远留首都与法统；
    ///   - 断统分地看**全境每一城（含首都）**，旧国可以一城不剩（宪法 5.7.7 再走 5.6 注销）。
    /// 两者共用"一次门"与快照，但不共用参与资格，不能合并成一个规划器。
    ///
    /// 分地（5.7.5）：参与者只有原国境内、在任且能立国的城主，一人一块，先占自己的城；
    /// 之后按实力（兵力降序、同分比 id 升序）逐轮各取一城，只取与自己地界相邻的城，
    /// 每轮取编号最小的那座。强者每轮先取，故所得城数不会少于弱者；相邻只认邻接表，
    /// 不造飞地。归附阶段：剩下没有相邻可取的城，归最近的有主块；一条路都走不到的
    /// 才留给旧国（<see cref="VacancyPartition.Landless"/>）。
    ///
    /// 宣称（5.7.6）：至多一位承统者，且只有两席——取得前朝首都者、分地后实力最强者
    /// （同一人则只有一席）。按此顺序各掷一次，第一个成功即锁定，其后不再掷；
    /// p ＝ 该城主兵力 ÷ 参与者兵力之和。承接者拿旧国身份（kingdomId 与国号不变），
    /// 其余各块随领主立新国；首都随法统走，只转这一城。
    /// </summary>
    public static class VacancyPartitionPlanner
    {
        /// <summary>
        /// 空悬到期但分地计划为空时的摄政人选（宪法 5.4.2／5.5.5，v1.35）：境内男性城主，
        /// 不要求建国资格；按兵力降序、城市 id 升序取第一人。0 表示境内没有男城主。
        /// </summary>
        public static long PickRegent(IReadOnlyList<VacancyCity> pCities)
        {
            if (pCities == null) return 0L;
            long best = 0L;
            int best_warriors = int.MinValue;
            long best_city = long.MaxValue;
            for (int i = 0; i < pCities.Count; i++)
            {
                VacancyCity city = pCities[i];
                if (city == null || city.LeaderId <= 0L || !city.Male) continue;
                if (best > 0L && (city.Warriors < best_warriors ||
                    (city.Warriors == best_warriors && city.Id > best_city))) continue;
                best = city.LeaderId;
                best_warriors = city.Warriors;
                best_city = city.Id;
            }
            return best;
        }

        /// <summary>
        /// 空悬到期且境内没有男城主时的并入对象（宪法 5.5.5，v1.35）：相邻有主王国里兵力最多的一家，
        /// 同分取 kingdomId 升序。0 表示没有可并入的邻国。
        /// </summary>
        public static long PickAnnex(IReadOnlyList<VacancyCity> pCities,
            IReadOnlyDictionary<long, int> pForeignWarriors)
        {
            if (pCities == null || pForeignWarriors == null) return 0L;
            long best = 0L;
            int best_warriors = int.MinValue;
            for (int i = 0; i < pCities.Count; i++)
            {
                VacancyCity city = pCities[i];
                if (city == null || city.ForeignNeighbours == null) continue;
                for (int n = 0; n < city.ForeignNeighbours.Count; n++)
                {
                    long id = city.ForeignNeighbours[n];
                    int warriors;
                    if (id <= 0L || !pForeignWarriors.TryGetValue(id, out warriors)) continue;
                    if (best > 0L && (warriors < best_warriors ||
                        (warriors == best_warriors && id > best))) continue;
                    best = id;
                    best_warriors = warriors;
                }
            }
            return best;
        }

        /// <summary>
        /// 规划一次断统分地。<paramref name="pRoll"/> 每调用一次代表掷一次骰，
        /// 必须返回 [0,1) 的值；调用方负责把骰值写进国史（宪法 5.7.6）。
        /// </summary>
        public static VacancyPartition Build(IReadOnlyList<VacancyCity> cities, Func<double> pRoll)
        {
            var partition = new VacancyPartition();
            if (cities == null || cities.Count == 0) return partition;

            var byId = new Dictionary<long, VacancyCity>();
            for (int i = 0; i < cities.Count; i++)
            {
                VacancyCity city = cities[i];
                if (city == null || byId.ContainsKey(city.Id)) continue;
                byId.Add(city.Id, city);
            }
            if (byId.Count == 0) return partition;

            // ── 1. 参与者：在任且有立国资格的城主，一人一块，先占自己的城 ──
            var blocks = new Dictionary<long, VacancyBlock>();
            foreach (VacancyCity city in byId.Values)
            {
                if (!IsParticipant(city)) continue;
                VacancyBlock block;
                if (!blocks.TryGetValue(city.LeaderId, out block))
                {
                    block = new VacancyBlock { LeaderId = city.LeaderId };
                    blocks.Add(city.LeaderId, block);
                }
                block.Warriors = Math.Max(block.Warriors, city.Warriors);
                block.Cities.Add(city.Id);
            }

            var ordered = new List<VacancyBlock>(blocks.Values);
            ordered.Sort(delegate(VacancyBlock a, VacancyBlock b) {
                int power = b.Warriors.CompareTo(a.Warriors);
                return power != 0 ? power : a.LeaderId.CompareTo(b.LeaderId);
            });
            partition.Blocks.AddRange(ordered);

            var owner = new Dictionary<long, long>();
            var frontier = new Dictionary<long, SortedSet<long>>();
            for (int i = 0; i < ordered.Count; i++)
            {
                VacancyBlock block = ordered[i];
                block.Cities.Sort();
                frontier[block.LeaderId] = new SortedSet<long>();
                for (int c = 0; c < block.Cities.Count; c++) owner[block.Cities[c]] = block.LeaderId;
            }
            for (int i = 0; i < ordered.Count; i++)
            {
                VacancyBlock block = ordered[i];
                for (int c = 0; c < block.Cities.Count; c++) OpenFrontier(byId, owner, frontier[block.LeaderId], block.Cities[c]);
            }

            // ── 2. 逐轮取城：强者先取，只取相邻，每轮一城 ──
            bool progress = true;
            while (progress && owner.Count < byId.Count)
            {
                progress = false;
                for (int i = 0; i < ordered.Count; i++)
                {
                    VacancyBlock block = ordered[i];
                    long pick = TakeNearest(frontier[block.LeaderId], owner);
                    if (pick <= 0) continue;
                    owner[pick] = block.LeaderId;
                    block.Cities.Add(pick);
                    OpenFrontier(byId, owner, frontier[block.LeaderId], pick);
                    progress = true;
                }
            }

            // ── 3. 归附：没有相邻可取的城，归最近的有主块；走不到的留给旧国 ──
            var leftovers = new List<long>();
            foreach (VacancyCity city in byId.Values)
                if (!owner.ContainsKey(city.Id)) leftovers.Add(city.Id);
            leftovers.Sort();
            for (int i = 0; i < leftovers.Count; i++)
            {
                VacancyBlock nearest = NearestBlock(byId, owner, blocks, ordered, leftovers[i]);
                if (nearest == null) partition.Landless.Add(leftovers[i]);
                else
                {
                    owner[leftovers[i]] = nearest.LeaderId;
                    nearest.Cities.Add(leftovers[i]);
                }
            }
            for (int i = 0; i < ordered.Count; i++) ordered[i].Cities.Sort();

            // 首都只有一座：前朝首都（编号最小者）。HoldsCapital 一律由这一座算，
            // 不按各城自带的 Capital 标记各自为政，否则多标记的快照会分不出首席。
            VacancyCity capital_city = CapitalCity(byId);
            MarkCapital(partition, capital_city == null ? -1 : capital_city.Id);

            // ── 4. 宣称：两席，各掷一次，首个成功即锁定 ──
            Claim(byId, partition, ordered, pRoll);

            // ── 5. 首都随法统走：只转这一城 ──
            if (partition.Claimant > 0 && capital_city != null)
            {
                long holder;
                if (!owner.TryGetValue(capital_city.Id, out holder) || holder != partition.Claimant)
                {
                    MoveCity(partition, ordered, capital_city.Id, partition.Claimant);
                    partition.CapitalTransferred = true;
                    MarkCapital(partition, capital_city.Id);
                }
            }

            // 空块（首都被转走的无地领主）不再立国。
            partition.Blocks.RemoveAll(delegate(VacancyBlock b) { return b.Cities.Count == 0; });
            return partition;
        }

        /// <summary>参与者：在任（LeaderId &gt; 0）且通过 CanFoundKingdom 的城主。</summary>
        public static bool IsParticipant(VacancyCity pCity)
        {
            return pCity != null && pCity.LeaderId > 0 && pCity.CanFound;
        }

        private static void Claim(Dictionary<long, VacancyCity> pById, VacancyPartition pPartition,
            List<VacancyBlock> pOrdered, Func<double> pRoll)
        {
            if (pOrdered.Count == 0) return;
            int total = 0;
            for (int i = 0; i < pOrdered.Count; i++) total += pOrdered[i].Warriors;

            VacancyBlock capital_seat = null;
            VacancyCity capital_city = CapitalCity(pById);
            if (capital_city != null)
            {
                for (int i = 0; i < pOrdered.Count; i++)
                {
                    if (!pOrdered[i].HoldsCapital) continue;
                    capital_seat = pOrdered[i];
                    break;
                }
            }

            // 「实力」以快照战士数为准（宪法 5.7.6，v1.38）：与 5.7.5 分地轮转同一把尺，
            // 也才和下面 p＝战士数占比是同一个量；城数只作同数破平，最后比 city id。
            VacancyBlock strongest = null;
            for (int i = 0; i < pOrdered.Count; i++)
            {
                VacancyBlock block = pOrdered[i];
                if (strongest == null) { strongest = block; continue; }
                if (block.Warriors > strongest.Warriors) { strongest = block; continue; }
                if (block.Warriors < strongest.Warriors) continue;
                if (block.Cities.Count > strongest.Cities.Count) { strongest = block; continue; }
                if (block.Cities.Count < strongest.Cities.Count) continue;
                if (block.LeaderId < strongest.LeaderId) strongest = block;
            }

            var seats = new List<VacancyBlock>();
            if (capital_seat != null) seats.Add(capital_seat);
            if (strongest != null && strongest != capital_seat) seats.Add(strongest);

            for (int i = 0; i < seats.Count; i++)
            {
                VacancyBlock seat = seats[i];
                var roll = new VacancyRoll
                {
                    Seat = seat == capital_seat ? VacancyClaimSeat.CapitalHolder : VacancyClaimSeat.Strongest,
                    LeaderId = seat.LeaderId,
                    Chance = total > 0 ? (double)seat.Warriors / total : 0.0,
                    Value = pRoll == null ? 1.0 : pRoll()
                };
                roll.Succeeded = roll.Value >= 0 && roll.Value < roll.Chance;
                pPartition.Rolls.Add(roll);
                pPartition.Seat = roll.Seat;
                pPartition.ClaimChance = roll.Chance;
                pPartition.ClaimRoll = roll.Value;
                if (roll.Succeeded)
                {
                    pPartition.Claimant = seat.LeaderId;
                    return;
                }
                pPartition.Seat = VacancyClaimSeat.None;
            }
        }

        private static VacancyCity CapitalCity(Dictionary<long, VacancyCity> pById)
        {
            VacancyCity found = null;
            foreach (VacancyCity city in pById.Values)
            {
                if (!city.Capital) continue;
                if (found == null || city.Id < found.Id) found = city;
            }
            return found;
        }

        private static long TakeNearest(SortedSet<long> pFrontier, Dictionary<long, long> pOwner)
        {
            while (pFrontier.Count > 0)
            {
                long candidate = pFrontier.Min;
                pFrontier.Remove(candidate);
                if (!pOwner.ContainsKey(candidate)) return candidate;
            }
            return 0;
        }

        private static void OpenFrontier(Dictionary<long, VacancyCity> pById, Dictionary<long, long> pOwner,
            SortedSet<long> pFrontier, long pCityId)
        {
            VacancyCity city;
            if (!pById.TryGetValue(pCityId, out city) || city.Neighbours == null) return;
            for (int i = 0; i < city.Neighbours.Count; i++)
            {
                long next = city.Neighbours[i];
                if (pById.ContainsKey(next) && !pOwner.ContainsKey(next)) pFrontier.Add(next);
            }
        }

        /// <summary>从一座无主城出发做 BFS，第一个碰到的有主块即归属；同距离比块序（强者优先）。</summary>
        private static VacancyBlock NearestBlock(Dictionary<long, VacancyCity> pById,
            Dictionary<long, long> pOwner, Dictionary<long, VacancyBlock> pBlocks,
            List<VacancyBlock> pOrdered, long pCityId)
        {
            var visited = new HashSet<long> { pCityId };
            var queue = new Queue<long>();
            queue.Enqueue(pCityId);
            while (queue.Count > 0)
            {
                int layer = queue.Count;
                VacancyBlock best = null;
                int bestRank = int.MaxValue;
                for (int n = 0; n < layer; n++)
                {
                    VacancyCity city;
                    if (!pById.TryGetValue(queue.Dequeue(), out city) || city.Neighbours == null) continue;
                    for (int i = 0; i < city.Neighbours.Count; i++)
                    {
                        long next = city.Neighbours[i];
                        if (!pById.ContainsKey(next)) continue;
                        long holder;
                        if (pOwner.TryGetValue(next, out holder))
                        {
                            VacancyBlock block;
                            if (!pBlocks.TryGetValue(holder, out block)) continue;
                            int rank = pOrdered.IndexOf(block);
                            if (rank >= 0 && rank < bestRank) { best = block; bestRank = rank; }
                            continue;
                        }
                        if (visited.Add(next)) queue.Enqueue(next);
                    }
                }
                if (best != null) return best;
            }
            return null;
        }

        private static void MoveCity(VacancyPartition pPartition, List<VacancyBlock> pOrdered,
            long pCityId, long pNewLeader)
        {
            VacancyBlock target = null;
            for (int i = 0; i < pOrdered.Count; i++)
            {
                VacancyBlock block = pOrdered[i];
                if (block.LeaderId == pNewLeader) { target = block; continue; }
                block.Cities.Remove(pCityId);
                if (block.Cities.Count == 0) block.HoldsCapital = false;
            }
            if (target != null && !target.Cities.Contains(pCityId)) target.Cities.Add(pCityId);
        }

        private static void MarkCapital(VacancyPartition pPartition, long pCapitalId)
        {
            for (int i = 0; i < pPartition.Blocks.Count; i++)
            {
                VacancyBlock block = pPartition.Blocks[i];
                block.HoldsCapital = block.Cities.Contains(pCapitalId);
            }
        }
    }
}
