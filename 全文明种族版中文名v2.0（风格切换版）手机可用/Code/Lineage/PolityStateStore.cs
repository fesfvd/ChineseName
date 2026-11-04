using Chinese_Name.constants;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// 法统状态的运行时存取层。只读写 DataS 的三个键，不判断礼制；
    /// 迁移规则全部交给 PolityStateMachine，避免「存取层顺手改状态」。
    ///
    /// 写入是幂等的：状态未变不重复 set；清空时三个键一起写 -1。
    /// </summary>
    internal static class PolityStateStore
    {
        private const long NoId = -1L;

        public static PolityState Read(Kingdom pKingdom)
        {
            if (pKingdom == null || pKingdom.data == null) return PolityState.None;

            pKingdom.data.get(DataS.polity_authority, out int raw_authority, 0);
            PolityAuthority authority = ToAuthority(raw_authority);
            if (authority == PolityAuthority.None) return PolityState.None;

            pKingdom.data.get(DataS.provisional_holder_id, out long holder, NoId);
            pKingdom.data.get(DataS.dynasty_founder_id, out long founder, NoId);

            if (authority == PolityAuthority.Provisional && holder <= 0L)
            {
                // 半套状态：有临时法统却没有持有人，按无法统处理，等门面重写。
                return PolityState.None;
            }

            return new PolityState(authority, holder, founder);
        }

        public static void Write(Kingdom pKingdom, PolityState pState)
        {
            if (pKingdom == null || pKingdom.data == null) return;

            if (pState.Authority == PolityAuthority.None)
            {
                Clear(pKingdom);
                return;
            }

            if (Same(Read(pKingdom), pState)) return;

            pKingdom.data.set(DataS.polity_authority, (int)pState.Authority);
            pKingdom.data.set(DataS.provisional_holder_id, pState.ProvisionalHolderId);
            pKingdom.data.set(DataS.dynasty_founder_id, pState.DynastyFounderId);
        }

        public static void Clear(Kingdom pKingdom)
        {
            if (pKingdom == null || pKingdom.data == null) return;

            pKingdom.data.get(DataS.polity_authority, out int authority, 0);
            pKingdom.data.get(DataS.provisional_holder_id, out long holder, NoId);
            pKingdom.data.get(DataS.dynasty_founder_id, out long founder, NoId);

            if (authority != 0 || holder != NoId || founder != NoId)
            {
                pKingdom.data.set(DataS.polity_authority, 0);
                pKingdom.data.set(DataS.provisional_holder_id, NoId);
                pKingdom.data.set(DataS.dynasty_founder_id, NoId);
            }
        }

        private static bool Same(PolityState pA, PolityState pB)
        {
            return pA.Authority == pB.Authority &&
                   pA.ProvisionalHolderId == pB.ProvisionalHolderId &&
                   pA.DynastyFounderId == pB.DynastyFounderId;
        }

        private static PolityAuthority ToAuthority(int pRaw)
        {
            if (pRaw == (int)PolityAuthority.Provisional) return PolityAuthority.Provisional;
            if (pRaw == (int)PolityAuthority.Dynastic) return PolityAuthority.Dynastic;
            return PolityAuthority.None;
        }
    }
}
