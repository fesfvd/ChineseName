using System.IO;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.Events;

namespace Chinese_Name.ui;

internal static class TutorialWorld
{
    internal static void Confirm(UiWindow welcome, UnityAction leaveGuide)
    {
        UiWindow prompt = UiWindow.OpenReader(welcome.Content, PlaqueStyle.History,
            UiKit.Localize("cn_tour_demo", "进入教学世界"), 570f, 400f, null);
        if (prompt == null) return;
        prompt.EnableResponsive(() =>
        {
            RectTransform content = prompt.Content;
            UiKit.Clear(content);
            float width = prompt.ContentWidth - 24f;
            float top = ModGuideWindow.PlaceParagraph(content, UiKit.Localize("cn_demo_intro",
                "第 177 年，陈朝、苏国、毕朝与隋朝并立。四国共有二十九座城、二十五支军团。挑一家看它如何掌兵，再翻国史，看它的先人从何处起家。"),
                UiPalette.ReaderBodySize, UiPalette.SlabInk, 12f, 8f, width) + 24f;
            ModGuideWindow.PlaceParagraph(content, UiKit.Localize("cn_demo_warn",
                "进入后会切换世界，当前未保存的进度会丢失。需要保留进度，请先返回游戏存档。"),
                UiPalette.ReaderBodySize, UiPalette.SlabGold, 12f, top, width);
            float bottom = prompt.ContentHeight - UiPalette.TouchActionHeight - 8f;
            float buttonWidth = (width - 8f) * 0.5f;
            UiToolbar.CompactButton(content, "cn_demo_cancel", UiKit.Localize("cn_lineage_back", "返回"),
                12f, bottom, prompt.Close, UiToolbar.ButtonTone.Stone, buttonWidth, UiPalette.TouchActionHeight);
            UiToolbar.CompactButton(content, "cn_demo_load", UiKit.Localize("cn_demo_load", "确认切换"),
                20f + buttonWidth, bottom, () => Load(prompt, welcome, leaveGuide),
                UiToolbar.ButtonTone.Gold, buttonWidth, UiPalette.TouchActionHeight);
            UiKit.ApplyFont(prompt.Frame);
        });
    }

    private static void Load(UiWindow prompt, UiWindow welcome, UnityAction leaveGuide)
    {
        if (SmoothLoader.isLoading() || World.world == null) return;
        try
        {
            SaveManager manager = World.world.GetComponentInChildren<SaveManager>();
            string folder = Path.Combine(Path.GetDirectoryName(ModGuideEntry.PagePath()), "tutorial");
            if (manager == null || !File.Exists(Path.Combine(folder, LineageLedger.FILE_NAME)) ||
                !File.Exists(Path.Combine(folder, ClanChiefArchive.FILE_NAME))) throw new InvalidDataException(folder);
            SavedMap map = SaveManager.getMapFromPath(folder);
            if (map?.mapStats == null || map.width <= 0 || map.height <= 0) throw new InvalidDataException(folder);
            map.check();
            prompt.Close();
            welcome.Close();
            leaveGuide?.Invoke();
            SaveManager.clearCurrentSelectedWorld();
            SmoothLoader.prepare();
            manager.loadData(map, folder);
            SmoothLoader.add(OpenChapters, "ChineseName.Tutorial", true);
        }
        catch (System.Exception error)
        {
            ModClass.LogWarning("教学世界加载失败：" + error);
            WorldTip.showNowTop(UiKit.Localize("cn_demo_error", "教学世界读取失败，请检查模组的「介绍/tutorial」目录。"), false);
        }
    }

    private static void OpenChapters()
    {
        Config.paused = true;
        ModWelcomeWindow.Open(CanvasMain.instance.canvas_windows.transform, tutorial: true);
    }
}
