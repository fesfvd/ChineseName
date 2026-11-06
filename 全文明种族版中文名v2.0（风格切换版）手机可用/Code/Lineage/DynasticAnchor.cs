namespace Chinese_Name.lineage
{
    /// <summary>
    /// 宗祧锚点（D62）：继承从「上一个合法在位者」起算，而不是从临时摄理者起算。
    /// 临时摄理者只保住王座，不改变宗祧；否则她在位期间的记录会变成下一任的血亲锚点，
    /// 「女王 → 按她的血亲/城主再挑女王」就会无限续期。
    ///
    /// 纯数据，不碰游戏对象，链进 Tools/sim 可推演。
    /// </summary>
    public readonly struct DynasticAnchor
    {
        public readonly long Id;
        public readonly long Father;
        public readonly long Mother;
        public readonly long Partner;
        public readonly int Generation;

        public DynasticAnchor(long pId, long pFather, long pMother, long pPartner, int pGeneration)
        {
            Id = pId;
            Father = pFather;
            Mother = pMother;
            Partner = pPartner;
            Generation = pGeneration;
        }

        public static DynasticAnchor None { get { return new DynasticAnchor(-1L, -1L, -1L, -1L, 0); } }

        public bool IsUsable { get { return Id > 0L; } }

        /// <summary>
        /// 临时法统且有合法朝代锚点时一律用朝代锚点；没有朝代锚点才退回上一任在位者
        /// （旧档、临时建国时本来就无从证明宗祧）。
        /// </summary>
        public static DynasticAnchor Choose(bool pProvisional, DynasticAnchor pLastKing,
            DynasticAnchor pLastDynastic)
        {
            if (pProvisional && pLastDynastic.IsUsable) return pLastDynastic;
            return pLastKing;
        }
    }
}
