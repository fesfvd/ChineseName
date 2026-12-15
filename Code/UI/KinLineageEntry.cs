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
    /// 玩家关闭后回到原版默认属性页，同时更新原版记忆的页签。
    /// </summary>
    internal static class KinLineageEntry
    {
        /// <summary>
        /// 原版「家谱」页一显示就走这里。已经在看世系图时不再叠第二扇窗；
        /// 玩家关闭后回到属性页，下一次主动选择家谱页时重新打开。
        /// </summary>
        internal static void TakeOver(Transform pPage)
        {
            Actor actor = SelectedUnit.unit;
            if (actor == null || actor.data == null || pPage == null) return;

            long id = actor.data.id;
            if (ClanLineageWindow.IsOpen) return;

            Clan clan = actor.hasClan() ? actor.clan : null;
            if (clan != null && clan.data != null)
            {
                ClanLineageWindow.Open(clan, pPage, OpenActor, id, false, true, () => ReturnToAttributes(pPage));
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

            ClanLineageWindow.OpenSnapshot(graph, founder, null, id, pPage, OpenActor, true, () => ReturnToAttributes(pPage));
        }

        private static void ReturnToAttributes(Transform pPage)
        {
            ScrollWindow owner = pPage == null ? null : pPage.GetComponentInParent<ScrollWindow>();
            WindowMetaTabButtonsContainer tabs = owner == null ? null : owner.tabs;
            if (tabs != null && tabs.tab_default != null)
                tabs.showTab(tabs.tab_default);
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
