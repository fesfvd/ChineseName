using System;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「从某位君主的记载进宗谱」的唯一出口。
    ///
    /// 本纪（卷内君主格）、纪略页签、纪略宽窗三处都点同一份账本行，
    /// 所以校验、提示与日志只写在这里——三处各写一份必然分叉：一处改了始祖口径，
    /// 另外两处还在按旧规则找始祖（D23/D101/D167）。
    ///
    /// 不要求活 Clan：历史君主、已灭族、旧档都走得通；始祖无从确定时明确提示，
    /// 不从族名猜 clanId。
    /// </summary>
    internal static class LineageEntry
    {
        /// <summary>
        /// 按这一任的账本节点找可考始祖，用快照开宗谱并定位到本人。
        /// pParent 决定浮层挂在哪扇窗下（本纪画布 / 纪略页签视口 / 纪略宽窗内容根）。
        /// pSource 只进日志，便于实机排查是哪一扇窗没接上。
        /// </summary>
        internal static void Open(LedgerRow pRow, Transform pParent, string pSource)
        {
            if (pRow == null || pParent == null) return;

            if (pRow.toId <= 0L)
            {
                Tip("cn_chronicle_no_snapshot", "谱系档案缺失：未记录这位君主");
                return;
            }

            KinGraph graph = LineageLedger.HouseGraph;
            KinNode node;
            if (graph == null || !graph.TryGet(pRow.toId, out node))
            {
                Tip("cn_chronicle_no_snapshot", "谱系档案缺失：未记录这位君主");
                return;
            }

            long founder = KinRelations.RootAncestor(graph, pRow.toId);
            if (founder < 0L || !graph.TryGet(founder, out _))
            {
                Tip("cn_chronicle_no_founder", "始祖身份缺失，无法展开宗谱");
                return;
            }

            long roomClanId = pRow.reignId >= 0L || pRow.kingdomId >= 0L
                ? LineageLedger.ReignClanId(pRow.reignId, pRow.toId) : -1L;
            ClanLineageWindow.OpenSnapshot(graph, founder, null, pRow.toId, pParent, ShowActor, pRoomClanId: roomClanId);
            Debug.Log("[CN_Lineage] " + pSource + " 宗谱入口：toId=" + pRow.toId + " founder=" + founder);
        }

        /// <summary>双击宗谱里的人：收起世系图，打开人物面板；死者没有活 Actor，静默不动。</summary>
        private static void ShowActor(long pId)
        {
            Actor actor = ClanLineageCanvas.Live(pId);
            if (actor == null || actor.data == null) return;

            SelectedUnit.clear();
            SelectedUnit.select(actor, true);
            ScrollWindow.showWindow("unit");
        }

        private static void Tip(string pKey, string pFallback)
        {
            WorldTip.showNowTop(UiKit.Localize(pKey, pFallback), false);
        }
    }
}
