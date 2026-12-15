namespace Chinese_Name.utils;

internal static class CapitalGuardSelectionCore
{
    internal static int Compare(int firstLoyalty, float firstCommand, double? firstMerit, long firstId,
        int secondLoyalty, float secondCommand, double? secondMerit, long secondId, long incumbentId)
    {
        int order = secondLoyalty.CompareTo(firstLoyalty);
        if (order != 0) return order;
        order = secondCommand.CompareTo(firstCommand);
        if (order != 0) return order;
        // 缺载不是零军功，两边都有可比事实时才据军功换人。
        if (firstMerit.HasValue && secondMerit.HasValue)
        {
            order = secondMerit.Value.CompareTo(firstMerit.Value);
            if (order != 0) return order;
        }
        if ((firstId == incumbentId) != (secondId == incumbentId)) return firstId == incumbentId ? -1 : 1;
        return firstId.CompareTo(secondId);
    }
}
