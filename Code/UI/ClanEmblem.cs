using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal static class ClanEmblem
{
    internal static void Draw(Transform parent, long clanId, string surname, float left, float top, float size)
    {
        Clan live = ClanIndexData.FindLiveClan(clanId);
        if (live?.data != null && !live.isRekt() && live.getID() == clanId)
        {
            var asset = AssetManager.meta_customization_library.get(live.getType());
            if (asset?.get_banner?.Invoke(asset, live, parent) is ClanBanner banner)
            {
                var rect = (RectTransform)banner.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = new Vector2(left + size * 0.5f, -top - size * 0.5f);
                rect.localScale = Vector3.one * (size / Mathf.Max(1f, Mathf.Max(rect.rect.width, rect.rect.height)));
                foreach (Graphic graphic in banner.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
                return;
            }
        }

        surname ??= LineageLedger.FindClan(clanId)?.surname;
        if (string.IsNullOrWhiteSpace(surname)) surname = UiKit.Localize("cn_clan_emblem_fallback", "族");
        var seal = UiKit.TextAt(parent, surname, UiPalette.ReaderBodySize, TextAnchor.MiddleCenter,
            UiPalette.SlabGold, left, top, size, size, UiFontRole.Title);
        seal.supportRichText = false;
        seal.resizeTextForBestFit = true;
        seal.resizeTextMinSize = 8;
        seal.resizeTextMaxSize = UiPalette.ReaderBodySize;
        seal.raycastTarget = false;
    }
}
