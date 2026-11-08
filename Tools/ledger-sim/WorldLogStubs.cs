#if LEDGER_SIM
// 原版 WorldLogMessage 在 Assembly-CSharp 里是全局命名空间下的 [Serializable] 纯数据行：
// asset_id 与 special1..3 落盘，显示时才去资产表取本地化文案。
// 编年接管只读这几个落盘字段，所以替身照抄字段，再把 kingdom 反解接到 World.world.kingdoms 上，
// 不引入资产表与本地化——推演工程本就没有那两样东西。
internal sealed class WorldLogMessage
{
    public string asset_id = string.Empty;
    public int timestamp;
    public string special1;
    public string special2;
    public string special3;
    public long kingdom_id = -1L;
    // 原版为序列化属性；死亡源头作用域会把它改写成死者 id。
    public long unit_id = -1L;

    public WorldLogMessage() { }

    /// <summary>用例便利构造：一条只带 id 与三段 special 的播报。</summary>
    public WorldLogMessage(string pAssetId, string pSpecial1 = null, string pSpecial2 = null, string pSpecial3 = null)
    {
        asset_id = pAssetId;
        special1 = pSpecial1;
        special2 = pSpecial2;
        special3 = pSpecial3;
    }

    public Kingdom kingdom
    {
        get { return World.world.kingdoms.get(kingdom_id); }
        set { kingdom_id = value == null ? -1L : value.getID(); }
    }
}
#endif
