using System.Collections.Generic;
using System.Diagnostics;
using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using Chinese_Name.utils;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// 运行时谱系档案的唯一入口。补丁不得直接摸 LineageLedger 的图或上下文：
    ///   - 生命周期（读档/换图/存读）只从这里走；
    ///   - 出生、销毁、立族时采集只从这里走；
    ///   - 证明一律经由 Repository，上下文一律经由 TryGetContext / StoreContext。
    ///
    /// 账本仍是落盘与亲等展示的底座；这一层只负责把「礼制可用的证据」收口，
    /// 避免各处补丁各拿一份图、各猜一次文化。
    /// </summary>
    internal static class GenealogyArchive
    {
        public static KinGraph Graph { get { return LineageLedger.Graph; } }

        /// <summary>当前图的谱系索引（邻接、出生序、证据等级、世代号）。按图版本缓存。</summary>
        public static KinIndex Index { get { return KinIndex.For(LineageLedger.Graph); } }

        /// <summary>证明层与索引共用同一份实例；图一变，索引自动重建。</summary>
        public static GenealogyRepository Repository { get { return Index.Repository; } }

        public static void Reset()
        {
            PerfProbe.Reset();
            LineageLedger.Reset();
        }

        public static void BeginWorldChange()
        {
            LineageLedger.BeginWorldChange();
        }

        public static void FinishWorldChange()
        {
            LineageLedger.FinishWorldChange();
        }

        public static void Load(string pFolder)
        {
            // 账本 2.2MB，读档是性能计划 H13 的入口，单独计时。
            using (PerfProbe.Measure("LedgerLoad"))
            {
                LineageLedger.Load(pFolder);
            }
        }

        /// <summary>写正式账本；返回 false 表示这一代没写进槽（只读态、无目录、写盘失败）。</summary>
        public static bool Save(string pFolder, out PerfProbe.SaveTiming pTiming)
        {
            using (PerfProbe.Measure("LedgerSave"))
            {
                return LineageLedger.Save(pFolder, out pTiming);
            }
        }

        public static void Flush()
        {
            LineageLedger.Flush();
        }

        /// <summary>
        /// 请求落盘诊断快照（不立即写）。分宗/即位这类事件走这里，写盘留给帧边界（D183）。
        /// </summary>
        public static void RequestFlush()
        {
            LineageLedger.RequestChronicleFlush();
        }

        /// <summary>帧边界上的延迟落盘；没标脏或仍在节流窗口内时是空操作。</summary>
        public static void FlushIfPending()
        {
            LineageLedger.FlushPending();
        }

        public static void PrepareSaveBlocks()
        {
            LineageLedger.PrepareGenealogyBlocks();
        }

        public static void CaptureActor(Actor pActor)
        {
            LineageLedger.Touch(pActor);
        }

        public static void RecordBirthEvidence(Actor pChild, Actor pFather, Actor pMother)
        {
            if (pChild == null || pChild.data == null) return;
            CaptureActor(pChild);
            // 嫡妻/嫡夫按「第一个为他/她生育的伴侣」确立（宪法 4.3.1），不是「首位伴侣」：
            // 无子的妻子视同不存在，否则首位无出就会让全族后代一起变庶。
            LineageLedger.RecordBirthEvidence(pChild.data.id,
                ConsortOf(pFather, pMother),
                ConsortOf(pMother, pFather),
                KinUtils.GetUnifiedBirthOrder(pChild, pFather),
                KinUtils.GetUnifiedBirthOrder(pChild, pMother));
        }

        /// <summary>
        /// 取该亲长的正室；尚未确立时由本次生育的伴侣占位，并把名下已取证的子女按新正室重判一次。
        /// </summary>
        private static long ConsortOf(Actor pParent, Actor pOther)
        {
            if (pParent == null || pParent.data == null) return -1L;
            long existing = KinUtils.GetConsortId(pParent);
            if (existing > 0L) return existing;

            long consort = KinUtils.EnsureConsortId(pParent, pOther);
            if (consort > 0L)
                LineageLedger.ReclassifyConsort(pParent.data.id, consort,
                    pParent.data.sex == ActorSex.Male);
            return consort;
        }

        public static void CaptureAncestry(Actor pActor)
        {
            LineageLedger.CaptureAncestry(pActor);
        }

        public static void CaptureBeforeDestroy(Actor pActor)
        {
            LineageLedger.CaptureBeforeDestroy(pActor);
        }

        public static void CaptureFounderLine(Actor pFounder)
        {
            LineageLedger.CaptureFounderLine(pFounder);
        }

        public static void CaptureForMapSave()
        {
            LineageLedger.CaptureForMapSave();
        }

        public static GenealogyProof Prove(long pRootId, long pCandidateId, DescentLaw pDescent)
        {
            using (var probe = PerfProbe.Measure("Prove"))
            {
#if !CN_SHARE
                if (probe.CaptureEpoch >= 0)
                {
                    int collections = System.GC.CollectionCount(0);
                    long start = Stopwatch.GetTimestamp();
                    var repository = Repository;
                    var timing = new GenealogyRepository.ProofTiming { IndexReady = Stopwatch.GetTimestamp() };
                    var proof = repository.Prove(pRootId, pCandidateId, pDescent, ref timing);
                    long end = Stopwatch.GetTimestamp();
                    if (end - start >= Stopwatch.Frequency / 100)
                    {
                        double ms = 1000.0 / Stopwatch.Frequency;
                        RuntimePerformance.RecordSlowProof(probe.CaptureEpoch, (end - start) * ms, new {
                            rootId = pRootId, candidateId = pCandidateId, law = pDescent.ToString(),
                            revision = repository.Index.Revision, kind = proof.Kind.ToString(), pathLength = proof.Path.Length,
                            indexMs = (timing.IndexReady - start) * ms,
                            rootMs = timing.RootReady == 0 ? 0 : (timing.RootReady - timing.IndexReady) * ms,
                            candidateMs = timing.CandidateReady == 0 ? 0 : (timing.CandidateReady - timing.RootReady) * ms,
                            searchMs = timing.SearchDone == 0 ? 0 : (timing.SearchDone - timing.CandidateReady) * ms,
                            finishMs = (end - System.Math.Max(timing.IndexReady, System.Math.Max(timing.SearchDone, timing.CandidateReady))) * ms,
                            timing.RootCached, timing.CandidateCached, timing.RootCount, timing.CandidateCount,
                            gc0 = System.GC.CollectionCount(0) - collections
                        });
                    }
                    return proof;
                }
#endif
                return Repository.Prove(pRootId, pCandidateId, pDescent);
            }
        }

        public static bool IsLegalDescendant(long pAncestorId, long pDescendantId, DescentLaw pDescent)
        {
            return Repository.IsLegalDescendant(pAncestorId, pDescendantId, pDescent);
        }

        public static IReadOnlyList<long> LegalChildren(long pParentId, DescentLaw pDescent)
        {
            return Repository.LegalChildren(pParentId, pDescent);
        }

        public static IReadOnlyList<long> LegalDescendants(long pRootId, DescentLaw pDescent, int pMaxDepth)
        {
            using (PerfProbe.Measure("LineageDescendants"))
            {
                return Repository.LegalDescendants(pRootId, pDescent, pMaxDepth);
            }
        }

        public static bool TryGetContext(long pActorId, out LineageContext pContext)
        {
            return LineageLedger.TryGetContext(pActorId, out pContext);
        }

        public static void StoreContext(LineageContext pContext)
        {
            LineageLedger.StoreContext(pContext);
        }

        public static bool TryGetNode(long pActorId, out KinNode pNode)
        {
            return LineageLedger.Graph.TryGet(pActorId, out pNode);
        }

        public static bool ContainsNode(long pActorId)
        {
            return LineageLedger.Graph.Contains(pActorId);
        }

        /// <summary>只给旧档补种死者占位节点用；活人快照仍走 CaptureActor。</summary>
        public static void SeedNode(KinNode pNode)
        {
            if (pNode.id < 0L) return;
            LineageLedger.Graph.Set(pNode);
        }
    }
}
