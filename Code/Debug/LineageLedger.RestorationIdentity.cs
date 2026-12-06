namespace Chinese_Name.debug;

internal readonly struct RestorationRootIdentity
{
    private readonly long _rootKingdomId;
    private readonly int _rootDynastyIndex;

    internal static RestorationRootIdentity Unknown => default;
    internal bool Known { get; }
    internal long RootKingdomId => Known ? _rootKingdomId : -1;
    internal int RootDynastyIndex => Known ? _rootDynastyIndex : 0;

    internal RestorationRootIdentity(long rootKingdomId, int rootDynastyIndex)
    {
        _rootKingdomId = rootKingdomId;
        _rootDynastyIndex = rootDynastyIndex;
        Known = true;
    }
}

internal static partial class LineageLedger
{
    // 只投影成功接统链的稳定根键；不补建期限记录，也不裁决复国或归并资格。
    internal static bool TryReadRestorationRoot(
        long sourceKingdomId, int sourceDynastyIndex, out RestorationRootIdentity identity)
    {
        if (MandateRoot(sourceKingdomId, sourceDynastyIndex, out CountryRecord root, out DynastyRecord dynasty))
        {
            identity = new RestorationRootIdentity(root.kingdomId, dynasty.index);
            return true;
        }

        identity = RestorationRootIdentity.Unknown;
        return false;
    }
}
