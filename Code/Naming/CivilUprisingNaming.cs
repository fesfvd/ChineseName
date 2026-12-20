namespace Chinese_Name;

internal static class CivilUprisingNaming
{
    internal static string ArmyName(string cityName) => cityName + "军";

    internal static string EventName(string cityName, string existingRoyalTitle = null) =>
        string.IsNullOrWhiteSpace(existingRoyalTitle) ? cityName + "起义" : existingRoyalTitle + "之变";

    internal static string Declaration(long cityId, int year, bool overCapacity)
    {
        if (overCapacity) return "斥朝廷苛暴，民不能堪";
        return (cityId ^ year) % 2 == 0 ? "言乡里困敝，请为民除害" : "以郡中生计日蹙，约众求自保";
    }

    internal static string Outbreak(string cityName, string leader, string governor, bool killed,
        string armyName, string eventName, string declaration) =>
        cityName + "民" + leader + declaration + "，聚众举事，" +
        (killed ? "杀太守" + governor + "，" : string.Empty) +
        "据城，号" + armyName + "。史称「" + eventName + "」。";

    internal static string Founding(string armyName, string founder, string realm, bool tookCourt) =>
        armyName + (tookCourt ? "攻取旧朝京师，据旧国半数以上城邑。" : "战胜朝廷，保有其地。") +
        founder + "立国，国号「" + realm + "」。";
}
