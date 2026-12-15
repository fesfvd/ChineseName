using System;
using System.Collections;
using Newtonsoft.Json.Linq;
using UnityEngine.Networking;

namespace Chinese_Name;

/// <summary>启动后读取星空社公开目录，只提醒版本，不下载或安装文件。</summary>
internal static class UpdateChecker
{
    private const string CatalogUrl = "https://xingkongshe.top/wb-v2/client/catalog.json";
    private const string ModGuid = "BoxZongFaZhi";
    private const string SupportedGame = "0.51.x";
    private static bool _checked;

    internal static IEnumerator CheckAndShow()
    {
        if (_checked) yield break;
        _checked = true;
        var declaration = ModClass.Instance == null ? null : ModClass.Instance.GetDeclaration();
        string localVersion = declaration == null ? null : declaration.Version;
        if (!TryParseVersion(localVersion, out _)) yield break;

        UnityWebRequest request = null;
        UnityWebRequestAsyncOperation operation;
        try
        {
            request = UnityWebRequest.Get(CatalogUrl);
            request.timeout = 10;
            operation = request.SendWebRequest();
        }
        catch
        {
            request?.Dispose();
            yield break;
        }

        string catalogJson = null;
        using (request)
        {
            yield return operation;
            try
            {
                if (request.result == UnityWebRequest.Result.Success)
                    catalogJson = request.downloadHandler == null ? null : request.downloadHandler.text;
            }
            catch
            {
                // 更新检查失败不影响游戏。
            }
        }

        string latestVersion = FindLatestVersion(catalogJson);
        if (latestVersion == null || !IsNewerVersion(latestVersion, localVersion)) yield break;

        while (ui.kit.UiWindow.HasOpenWindow || ui.ModGuideTour.Active) yield return null;
        Chinese_Name.ui.UpdateNotice.Show(localVersion, latestVersion);
    }

    internal static string FindLatestVersion(string catalogJson)
    {
        if (string.IsNullOrWhiteSpace(catalogJson)) return null;

        try
        {
            JObject root = JObject.Parse(catalogJson);
            if ((int?)root["schema"] != 1) return null;
            JArray mods = root.SelectToken("categories.mods") as JArray;
            if (mods == null) return null;

            Version latest = null;
            foreach (JToken mod in mods)
            {
                JArray versions = mod["versions"] as JArray;
                if (versions == null) continue;

                foreach (JToken entry in versions)
                {
                    if (!string.Equals((string)entry["guid"], ModGuid, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!string.Equals((string)entry["game"], SupportedGame, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!string.Equals((string)entry["ready"], "true", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!TryParseVersion((string)entry["modVer"], out Version candidate)) continue;
                    if (latest == null || candidate.CompareTo(latest) > 0) latest = candidate;
                }
            }

            return latest?.ToString(latest.Revision == 0 ? 3 : 4);
        }
        catch
        {
            return null;
        }
    }

    internal static bool IsNewerVersion(string pCandidate, string pCurrent)
    {
        return TryParseVersion(pCandidate, out Version candidate)
            && TryParseVersion(pCurrent, out Version current)
            && candidate.CompareTo(current) > 0;
    }

    private static bool TryParseVersion(string pValue, out Version pVersion)
    {
        pVersion = null;
        if (string.IsNullOrWhiteSpace(pValue)) return false;
        string value = pValue.Trim();
        if (value.StartsWith("v", StringComparison.OrdinalIgnoreCase)) value = value.Substring(1);
        if (!Version.TryParse(value, out Version parsed)) return false;
        pVersion = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build), Math.Max(0, parsed.Revision));
        return true;
    }
}
