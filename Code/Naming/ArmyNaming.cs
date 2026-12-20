using System.Collections.Generic;

namespace Chinese_Name;

internal static class ArmyNaming
{
    internal const string GuardLibrary = "禁军军号";
    internal const string LocalLibrary = "军号";

    internal static bool TryGenerate(CN_NameGeneratorAsset generator, string country, string city,
        bool isCapital, string recorded, out string name, out string designation)
    {
        name = null;
        designation = recorded;
        if (generator == null || string.IsNullOrWhiteSpace(country) || string.IsNullOrWhiteSpace(city)) return false;
        if (isCapital)
        {
            if (string.IsNullOrWhiteSpace(designation) || WordLibraryManager.HasWord(LocalLibrary, designation))
            {
                string guard = WordLibraryManager.GetRandomWord(GuardLibrary);
                if (!string.IsNullOrWhiteSpace(guard)) designation = guard;
                else if (string.IsNullOrWhiteSpace(designation)) return false;
            }
        }
        else if (WordLibraryManager.HasWord(GuardLibrary, designation) && WordLibraryManager.HasWords(LocalLibrary))
        {
            designation = WordLibraryManager.GetRandomWord(LocalLibrary);
        }

        var parameters = new Dictionary<string, string>
        {
            ["kingdom"] = country, ["city"] = city, ["designation"] = designation
        };
        name = generator.GenerateName(parameters);
        return !string.IsNullOrWhiteSpace(name) && parameters.TryGetValue("designation", out designation) &&
            !string.IsNullOrWhiteSpace(designation);
    }
}
