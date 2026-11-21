using System;
using System.Collections.Generic;
using Chinese_Name.lineage;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void RunVacancyPartition()
        {
            // 宪法 5.7.4–5.7.6：断统分地看全境（含首都），参与者只有在任且能立国的城主。
            var cities = new List<VacancyCity> {
                VCity(1, 10, true, 5, 2),
                VCity(2, 20, false, 20, 1, 3),
                VCity(3, 30, false, 3, 2, 4),
                VCity(4, 0, false, 0, 3)
            };
            VacancyPartition p = VacancyPartitionPlanner.Build(cities, Rolls(0.05));
            Expect("断统块数", p.Blocks.Count, 3);
            Expect("断统强者在前", p.Blocks[0].LeaderId, 20);
            Expect("断统无主城归附", p.Blocks[2].Cities.Count, 2);
            Check("断统无地残余为空", p.Landless.Count == 0);
            Expect("断统首都城主承统", p.Claimant, 10);
            Check("断统首席是首都持有者", p.Seat == VacancyClaimSeat.CapitalHolder);
            Expect("断统首席只掷一次", p.Rolls.Count, 1);
            Expect("断统概率为兵力占比", (int)Math.Round(p.Rolls[0].Chance * 28), 5);
            Check("断统首都未转手", !p.CapitalTransferred);

            // 首席（首都持有者）失败后由次席（最强块）承统，首都随法统转给他。
            var transfer = new List<VacancyCity> {
                VCity(1, 30, true, 2, 2),
                VCity(2, 10, false, 40, 1, 3),
                VCity(3, 20, false, 3, 2)
            };
            VacancyPartition moved = VacancyPartitionPlanner.Build(transfer, Rolls(0.9, 0.0));
            Expect("断统次席承统", moved.Claimant, 10);
            Check("断统次席标记", moved.Seat == VacancyClaimSeat.Strongest);
            Expect("断统两次掷骰", moved.Rolls.Count, 2);
            Check("断统首都随法统走", moved.CapitalTransferred);
            Check("断统首都已归承统者", moved.Blocks[0].Cities.Contains(1) && moved.Blocks[0].HoldsCapital);
            Expect("断统无城之块不立国", moved.Blocks.Count, 2);

            // v1.38（宪法 5.7.6）：最强席按快照战士数取首，与 5.7.5 分地和宣称概率同一把尺；
            // 城数只作同数破平。这里 20 号城主城最多（4 城）但兵力最少（32），最强席必须是 30 号（40）。
            var by_warriors = new List<VacancyCity> {
                VCity(1, 10, true, 5, 2),
                VCity(2, 30, false, 40, 1, 3),
                VCity(3, 20, false, 8, 2, 4),
                VCity(4, 20, false, 8, 3, 5),
                VCity(5, 20, false, 8, 4, 6),
                VCity(6, 20, false, 8, 5)
            };
            VacancyPartition strong = VacancyPartitionPlanner.Build(by_warriors, Rolls(0.99, 0.5));
            int cities20 = 0, cities30 = 0;
            foreach (VacancyBlock block in strong.Blocks)
            {
                if (block.LeaderId == 20L) cities20 = block.Cities.Count;
                if (block.LeaderId == 30L) cities30 = block.Cities.Count;
            }
            Check("夹具：20 号城数多于 30 号、兵力更少", cities20 > cities30);
            Expect("断统最强席按兵力不按城数", strong.Claimant, 30);
            Check("断统最强席标记", strong.Seat == VacancyClaimSeat.Strongest);
            Expect("断统最强席两次掷骰", strong.Rolls.Count, 2);
            // 分母＝各参与者快照战士数之和（VacancyBlock.Warriors 口径：多城取最高一城），40+8+5＝53。
            Expect("断统最强席概率按兵力", (int)Math.Round(strong.Rolls[1].Chance * 53), 40);

            // 两席皆败：无人承统，各块仍随领主分立。
            VacancyPartition none = VacancyPartitionPlanner.Build(transfer, Rolls(0.99, 0.99));
            Expect("断统无人承统", none.Claimant, 0);
            Check("断统无人时席位为空", none.Seat == VacancyClaimSeat.None);
            Expect("断统无人仍掷两次", none.Rolls.Count, 2);
            Expect("断统无人仍分三块", none.Blocks.Count, 3);

            // 同一人兼两席只掷一次。
            var single = new List<VacancyCity> {
                VCity(1, 10, true, 7, 2),
                VCity(2, 0, false, 0, 1, 3),
                VCity(3, 0, false, 0, 2)
            };
            VacancyPartition one = VacancyPartitionPlanner.Build(single, Rolls(0.0, 0.0));
            Expect("断统兼两席只掷一次", one.Rolls.Count, 1);
            Expect("断统单城主得全境", one.Blocks[0].Cities.Count, 3);

            // 无参与者：一城都分不出去，全部留给旧国。
            var empty = new List<VacancyCity> {
                VCity(1, 0, true, 0, 2),
                VCity(2, 0, false, 0, 1)
            };
            VacancyPartition blank = VacancyPartitionPlanner.Build(empty, Rolls(0.0));
            Expect("断统无参与者无块", blank.Blocks.Count, 0);
            Expect("断统无参与者无宣称", blank.Claimant, 0);
            Expect("断统无参与者全留旧国", blank.Landless.Count, 2);

            // 无开国资格的城主不当参与者（5.7.4）。
            var unqualified = new List<VacancyCity> {
                VCity(1, 10, true, 5, 2),
                VCity(2, 20, false, 9, 1)
            };
            unqualified[0].CanFound = false;
            unqualified[1].CanFound = false;
            VacancyPartition no_seat = VacancyPartitionPlanner.Build(unqualified, Rolls(0.0));
            Expect("断统无资格不分地", no_seat.Blocks.Count, 0);
            Expect("断统无资格留旧国", no_seat.Landless.Count, 2);

            // 输入顺序不影响结果（快照顺序不稳定，计划必须可复算）。
            var shuffled = new List<VacancyCity>(cities);
            shuffled.Reverse();
            VacancyPartition again = VacancyPartitionPlanner.Build(shuffled, Rolls(0.05));
            Expect("断统乱序承统一致", again.Claimant, p.Claimant);
            Expect("断统乱序块数一致", again.Blocks.Count, p.Blocks.Count);
            for (int i = 0; i < p.Blocks.Count; i++)
                Check("断统乱序城集一致" + i,
                    string.Join(",", again.Blocks[i].Cities) == string.Join(",", p.Blocks[i].Cities));

            // 随机图不变量：每城恰归一处，宣称至多两席。
            var random = new Random(20261118);
            for (int round = 0; round < 200; round++)
            {
                int n = random.Next(1, 21);
                var graph = new List<VacancyCity>();
                for (int i = 1; i <= n; i++)
                {
                    long leader = random.Next(0, 4) == 0 ? 0 : random.Next(100, 104);
                    var city = new VacancyCity {
                        Id = i, LeaderId = leader, Warriors = random.Next(0, 50),
                        Capital = false, CanFound = random.Next(0, 5) != 0
                    };
                    var neighbours = new List<long>();
                    if (i > 1) neighbours.Add(i - 1);
                    if (i < n) neighbours.Add(i + 1);
                    city.Neighbours = neighbours;
                    graph.Add(city);
                }
                graph[random.Next(0, n)].Capital = true; // 一国一座首都
                VacancyPartition part = VacancyPartitionPlanner.Build(graph, Rolls(0.3, 0.7));
                var seen = new HashSet<long>();
                int assigned = 0;
                foreach (VacancyBlock block in part.Blocks)
                {
                    Check("断统块非空" + round, block.Cities.Count > 0);
                    foreach (long id in block.Cities)
                    {
                        Check("断统城不重复" + round, seen.Add(id));
                        assigned++;
                    }
                }
                foreach (long id in part.Landless) Check("断统残余不重复" + round, seen.Add(id));
                Expect("断统全城有归属" + round, assigned + part.Landless.Count, n);
                Check("断统宣称至多两掷" + round, part.Rolls.Count <= 2);
                if (part.Claimant > 0)
                {
                    bool found = false;
                    foreach (VacancyBlock block in part.Blocks)
                    {
                        if (block.LeaderId != part.Claimant) continue;
                        found = true;
                        Check("断统承统者据首都" + round, block.HoldsCapital);
                    }
                    Check("断统承统者是块主" + round, found);
                }
            }
        }

        private static VacancyCity VCity(long pId, long pLeader, bool pCapital, int pWarriors, params long[] pNeighbours)
        {
            return new VacancyCity {
                Id = pId, LeaderId = pLeader, Capital = pCapital, Warriors = pWarriors,
                CanFound = pLeader > 0, Neighbours = pNeighbours
            };
        }

        private static Func<double> Rolls(params double[] pValues)
        {
            int index = 0;
            return delegate { return index < pValues.Length ? pValues[index++] : 1.0; };
        }
    }
}
