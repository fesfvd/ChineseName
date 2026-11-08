using System;
using System.Collections.Generic;
using System.Diagnostics;
using Chinese_Name.lineage;

namespace SuccessionSim
{
    /// <summary>
    /// P6 性能基准：N=2000 候选、每候选带一条 1–4 代证明路径，
    /// 重复跑 SelectKing，量纯内核的选人成本。不参与 run-checks，只在 --bench 时跑。
    /// </summary>
    internal static partial class Program
    {
        private static void RunKernelBench()
        {
            const int N = 2000;
            const int Iterations = 100;

            List<KingdomCandidate> candidates = BuildBenchCandidates(N);

            KingdomSuccessionRequest request = new KingdomSuccessionRequest();
            request.PreviousId = 1L;
            request.PrimaryPartnerId = 2L;
            request.Gender = GenderLaw.MaleOnly;
            request.Descent = DescentLaw.Patrilineal;
            request.Polity = PolityState.Dynastic(1L);
            request.Candidates = candidates;
            request.Lords = new List<LordCandidate>();
            request.Sages = new List<SageCandidate>();
            request.ReignedIds = new List<long>();
            request.CityCount = 6;
            request.NonCapitalCitiesWithLeader = 4;
            request.SchismRoll = 1f;

            // 预热，避免把 JIT 计进基准。
            for (int i = 0; i < 5; i++) SuccessionKernel.SelectKing(request);

            Stopwatch watch = Stopwatch.StartNew();
            for (int i = 0; i < Iterations; i++) SuccessionKernel.SelectKing(request);
            watch.Stop();

            double per_call = watch.Elapsed.TotalMilliseconds / Iterations;
            Console.WriteLine();
            Console.WriteLine("== 内核性能基准 ==");
            Console.WriteLine($"候选数 {N}，迭代 {Iterations}，平均 {per_call:0.000} ms/次");
            Console.WriteLine("（参照：方案 P6 要求 N=2000 时选人不产生可感知卡顿）");
        }

        private static List<KingdomCandidate> BuildBenchCandidates(int pCount)
        {
            List<KingdomCandidate> result = new List<KingdomCandidate>(pCount);

            for (int i = 0; i < pCount; i++)
            {
                int depth = i % 7 == 0 ? 4 : (i % 3 == 0 ? 2 : 1);
                long[] path = new long[depth + 1];
                path[0] = 1L;
                for (int d = 1; d <= depth; d++) path[d] = 1000L + (long)i * 10L + d;

                GenealogyProof proof = new GenealogyProof(RelationKind.Direct, 1L, 1L, 0, depth,
                    path);

                int[] consorts = new int[path.Length];
                int[] orders = new int[path.Length];
                for (int d = 1; d < path.Length; d++)
                {
                    orders[d] = (i + d) % 8 + 1;
                    consorts[d] = i % 4 == 0 ? 1 : 2;
                }

                KingdomCandidate candidate = new KingdomCandidate();
                candidate.Id = 100000L + i;
                candidate.BirthOrder = i % 8 + 1;
                candidate.Generation = depth + 1;
                candidate.Female = i % 5 == 0;
                candidate.Adult = i % 4 != 0;
                candidate.Alive = true;
                candidate.Eligible = true;
                candidate.InKingdom = true;
                candidate.ConsortClass = i % 4 == 0 ? 1 : 2;
                candidate.Proof = proof;
                candidate.PathConsort = consorts;
                candidate.PathBirthOrder = orders;
                result.Add(candidate);
            }

            return result;
        }
    }
}
