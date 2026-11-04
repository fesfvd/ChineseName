namespace Chinese_Name.lineage
{
    /// <summary>
    /// 王国法统的纯数据状态。None 表示无王朝；Provisional 只是临时持有人，
    /// 不是太祖；Dynastic 才允许立皇家氏族、称太祖。
    ///
    /// 这里不读 Kingdom、不读 DataS，运行时存取由 PolityStateStore 负责，
    /// 迁移规则由 PolityStateMachine 负责，方便 Tools/sim 直接推演。
    /// </summary>
    public readonly struct PolityState
    {
        public readonly PolityAuthority Authority;
        public readonly long ProvisionalHolderId;
        public readonly long DynastyFounderId;

        public PolityState(PolityAuthority pAuthority, long pProvisionalHolderId,
            long pDynastyFounderId)
        {
            Authority = pAuthority;

            if (pAuthority == PolityAuthority.None)
            {
                ProvisionalHolderId = -1L;
                DynastyFounderId = -1L;
                return;
            }

            if (pAuthority == PolityAuthority.Provisional)
            {
                ProvisionalHolderId = pProvisionalHolderId > 0L ? pProvisionalHolderId : -1L;
                DynastyFounderId = pDynastyFounderId > 0L ? pDynastyFounderId : -1L;
                return;
            }

            // Dynastic：旧档可能太祖不可考（-1），允许继续继承，但不伪造。
            ProvisionalHolderId = -1L;
            DynastyFounderId = pDynastyFounderId > 0L ? pDynastyFounderId : -1L;
        }

        public bool IsDynastic { get { return Authority == PolityAuthority.Dynastic; } }

        public bool IsProvisional { get { return Authority == PolityAuthority.Provisional; } }

        public static PolityState None
        {
            get { return new PolityState(PolityAuthority.None, -1L, -1L); }
        }

        public static PolityState Dynastic(long pFounderId)
        {
            return new PolityState(PolityAuthority.Dynastic, -1L, pFounderId);
        }

        public static PolityState Provisional(long pHolderId, long pDynastyFounderId = -1L)
        {
            return new PolityState(PolityAuthority.Provisional, pHolderId, pDynastyFounderId);
        }
    }

    /// <summary>
    /// 法统状态机的唯一迁移入口。所有方法都是纯函数：
    /// 不读游戏对象、不写 DataS，非法输入保持原状态，避免半套状态。
    /// </summary>
    public static class PolityStateMachine
    {
        /// <summary>男性开国且允许建朝：建立新王朝，产生新太祖。</summary>
        public static PolityState ApplyDynasticFounding(PolityState pCurrent, long pFounderId)
        {
            if (pFounderId <= 0L) return pCurrent;
            return PolityState.Dynastic(pFounderId);
        }

        /// <summary>
        /// 男性开国但当前配置禁止建朝：进入临时法统。
        /// 已有王朝时不得用这个入口覆盖旧朝；旧朝结束必须走 Clear 或新朝开国。
        /// </summary>
        public static PolityState ApplyProvisionalFounding(PolityState pCurrent, long pHolderId)
        {
            if (pHolderId <= 0L) return pCurrent;
            if (pCurrent.IsDynastic) return pCurrent;

            return PolityState.Provisional(pHolderId, pCurrent.DynastyFounderId);
        }

        /// <summary>
        /// 合法同性别继承人继位。王朝保持，太祖不重写；
        /// 临时法统若保留了旧朝太祖，则合法继承人出现即恢复王朝，清临时持有人。
        /// </summary>
        public static PolityState ApplyDynasticHeir(PolityState pCurrent, long pHeirId)
        {
            if (pHeirId <= 0L) return pCurrent;
            if (pCurrent.Authority == PolityAuthority.None) return pCurrent;

            if (pCurrent.IsDynastic)
            {
                return PolityState.Dynastic(pCurrent.DynastyFounderId);
            }

            if (pCurrent.DynastyFounderId > 0L)
            {
                return PolityState.Dynastic(pCurrent.DynastyFounderId);
            }

            // 从未建立过王朝的临时国家，不能凭一次继承追认太祖。
            return PolityState.Provisional(pHeirId, -1L);
        }

        /// <summary>
        /// 无同性别继承人、由异性承接：王朝保留太祖，但持有人转为临时法统。
        /// 这正是「女王/女系君主是正常王朝君主，而父系绝嗣女性只是临时执政」的分界。
        /// </summary>
        public static PolityState ApplyOppositeSexHeir(PolityState pCurrent, long pHolderId)
        {
            if (pHolderId <= 0L) return pCurrent;
            if (pCurrent.Authority == PolityAuthority.None) return pCurrent;

            return PolityState.Provisional(pHolderId, pCurrent.DynastyFounderId);
        }

        /// <summary>
        /// 无任何血亲、只能由城主维持国家：城主是临时持有人，不是太祖。
        /// 旧朝太祖保留在数据里，便于日后史书显示；不得把它改写成城主。
        /// </summary>
        public static PolityState ApplyCityFallback(PolityState pCurrent, long pHolderId)
        {
            if (pHolderId <= 0L) return pCurrent;
            return PolityState.Provisional(pHolderId, pCurrent.DynastyFounderId);
        }

        /// <summary>
        /// 临时法统中的一次继承。若找到旧朝同性别合法血亲且旧朝太祖可考，恢复王朝；
        /// 否则继续保持临时法统，只是换持有人。
        /// </summary>
        public static PolityState ApplyProvisionalHeir(PolityState pCurrent, long pHeirId,
            bool pSameSexHeir)
        {
            if (pHeirId <= 0L) return pCurrent;

            if (pSameSexHeir && pCurrent.DynastyFounderId > 0L)
            {
                return PolityState.Dynastic(pCurrent.DynastyFounderId);
            }

            return PolityState.Provisional(pHeirId, pCurrent.DynastyFounderId);
        }

        /// <summary>王国灭亡或换图：三个法统字段一起清空，不留半套状态。</summary>
        public static PolityState Clear()
        {
            return PolityState.None;
        }
    }
}
