using System.Collections.Generic;

namespace Chinese_Name;

internal static class ArmyNaming
{
    internal static bool TryGenerate(CN_NameGeneratorAsset generator, string country, string city,
        bool isCapital, string recorded, out string name, out string designation)
    {
        name = null;
        designation = recorded;
        if (generator == null || string.IsNullOrWhiteSpace(country) || string.IsNullOrWhiteSpace(city)) return false;
        if (isCapital && string.IsNullOrWhiteSpace(recorded))
        {
            designation = WordLibraryManager.GetRandomWord("禁军军号");
            if (string.IsNullOrWhiteSpace(designation)) return false;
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
