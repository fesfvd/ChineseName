using Chinese_Name.constants;

namespace Chinese_Name;

/// <summary>按首都身份校正军团番号：成为或不再是首都直属军时按身份换号。</summary>
internal static class ArmyDesignationService
{
    internal static bool IsIdentityMismatch(Army army, string designation)
    {
        if (army?.data == null || string.IsNullOrWhiteSpace(designation)) return false;
        City city = army.getCity();
        if (city == null) return false;
        bool isCapital = city.kingdom != null && city.kingdom.capital == city;
        return isCapital
            ? WordLibraryManager.HasWord(ArmyNaming.LocalLibrary, designation)
            : WordLibraryManager.HasWord(ArmyNaming.GuardLibrary, designation);
    }

    internal static void Refresh(Army army)
    {
        if (army?.data == null || army.isRekt() || !army.isAlive() || army.data.custom_name) return;
        if (army.getCity() == null) return;
        army.data.get(DataS.army_designation, out string recorded);
        if (!IsIdentityMismatch(army, recorded)) return;
        army.onKingdomNameChange();
    }
}
