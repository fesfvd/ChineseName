using System;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 人物面板「家谱」页的入口：不再另开一扇小树窗，直接打开共用的整屏世系图，
    /// 以本人为焦点、默认并进同胞与配偶（预设见 <see cref="ClanLineageCanvas.Show"/>）。
    ///
    /// 有族的人走氏族谱；没有族或不在当前世界的人走账本快照，不伪造 Clan。
    /// 玩家自己关掉后，同一人物在本次页面显示期间不再自动弹；换人、退出人物面板后重置。
    /// </summary>
    internal static class KinLineageEntry
    {
        // 面板选中项：换人就把「别再自动弹」清掉（原 KinWindow 的同一套行为）。
        private static long _lastSelected = -1L;
        // 玩家关掉的那一位：同一个人重复触发 showContent 时不再叠窗。
        private static long _dismissedId = -1L;

        /// <summary>每帧跟随人物面板的选中项；只改两个静态标记，不做界面工作。</summary>
        internal static void Tick()
        {
            Actor selected = SelectedUnit.unit;
            long id = selected == null || selected.data == null ? -1L : selected.data.id;
            if (id == _lastSelected) return;
            _lastSelected = id;
            _dismissedId = -1L;
        }

        /// <summary>
        /// 原版「家谱」页一显示就走这里。已经在看世系图时不再叠第二扇窗；
        /// 同一个人刚被玩家关掉时保持关闭，等换人再开。
        /// </summary>
        internal static void TakeOver(Transform pPage)
        {
            Actor actor = SelectedUnit.unit;
            if (actor == null || actor.data == null || pPage == null) return;

            long id = actor.data.id;
            if (id == _dismissedId) return;
            if (ClanLineageWindow.IsOpen) return;

            Clan clan = actor.hasClan() ? actor.clan : null;
            if (clan != null && clan.data != null)
            {
                ClanLineageWindow.Open(clan, pPage, OpenActor, id, false, true, delegate { Dismiss(id); });
                if (ClanLineageWindow.FocusReady(id)) return;

                // 族册里有他、本族世系里却接不到（外姓入族、旧档缺始祖线）：
                // 关掉氏族谱，退回账本快照，至少保住本人焦点与直接亲属。
                ClanLineageWindow.Close();
            }

            // 无族/死者走账本快照：先用本人这一圈亲属补一次采集，和原家谱同源。
            try { LineageLedger.CaptureKin(actor); }
            catch (Exception e) { Debug.LogWarning("[CN_Lineage] 家谱取谱系失败：" + e); }

            KinGraph graph = LineageLedger.Graph;
            long founder = graph == null ? -1L : KinRelations.RootAncestor(graph, id);
            if (graph == null || founder < 0L || !graph.TryGet(founder, out _))
            {
                WorldTip.showNowTop(UiKit.Localize("cn_kin_missing", "谱系档案缺失：未记录此人"), false);
                return;
            }

            ClanLineageWindow.OpenSnapshot(graph, founder, null, id, pPage, OpenActor, true, delegate { Dismiss(id); });
        }

        private static void Dismiss(long pId)
        {
            _dismissedId = pId;
        }

        /// <summary>双击谱里的人：收起世系图，打开人物面板；死者没有活 Actor，静默不动。</summary>
        private static void OpenActor(long pId)
        {
            Actor actor = ClanLineageCanvas.Live(pId);
            if (actor == null || actor.data == null) return;

            SelectedUnit.clear();
            SelectedUnit.select(actor, true);
            ScrollWindow.showWindow("unit");
        }
    }
}
