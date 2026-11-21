using System;
using System.Collections.Generic;
using Chinese_Name.ui;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 大宗小宗页的排序层：大宗置顶、小宗按代次缩进、失宗支系仍可见、成环不死循环。
        /// UI 本身靠编译与实机验证，这里只锁住数据顺序。
        /// </summary>
        private static void RunClanTreeModel()
        {
            List<ClanTreeEntry> tree = new List<ClanTreeEntry>
            {
                Clan(1, -1, "大宗", 1, 1),
                Clan(2, 1, "长支", 2, 2),
                Clan(3, 1, "次支", 2, 2),
                Clan(4, 2, "长孙支", 2, 3)
            };
            List<ClanTreeNode> nodes = ClanTreeModel.Build(tree, 4);

            Check("族树·节点数", nodes.Count == 4);
            Expect("族树·大宗在首", nodes[0].Id, 1);
            Expect("族树·长支次之", nodes[1].Id, 2);
            Expect("族树·长孙支随长支", nodes[2].Id, 4);
            Expect("族树·次支在后", nodes[3].Id, 3);
            Expect("族树·大宗深度", nodes[0].Depth, 0);
            Expect("族树·长支深度", nodes[1].Depth, 1);
            Expect("族树·长孙支深度", nodes[2].Depth, 2);
            Check("族树·大宗标记", nodes[0].IsRoot && !nodes[0].IsOrphan);
            Check("族树·小宗标记", !nodes[1].IsRoot && !nodes[1].IsOrphan);
            Check("族树·选中本宗", nodes[2].IsSelected && !nodes[1].IsSelected);

            List<ClanTreeEntry> orphan = new List<ClanTreeEntry>
            {
                Clan(10, 99, "失宗支", 2, 4)
            };
            List<ClanTreeNode> orphan_nodes = ClanTreeModel.Build(orphan, 10);
            Check("族树·父宗缺失仍显示", orphan_nodes.Count == 1);
            Check("族树·父宗缺失算失宗根",
                orphan_nodes[0].IsRoot && orphan_nodes[0].IsOrphan);

            List<ClanTreeEntry> cycle = new List<ClanTreeEntry>
            {
                Clan(20, 21, "环甲", 2, 2),
                Clan(21, 20, "环乙", 2, 2)
            };
            List<ClanTreeNode> cycle_nodes = ClanTreeModel.Build(cycle, 20);
            Check("族树·成环不死循环", cycle_nodes.Count == 2);
            int roots = 0;
            for (int i = 0; i < cycle_nodes.Count; i++)
            {
                if (cycle_nodes[i].IsRoot) roots++;
            }
            Check("族树·成环只取一个根", roots == 1);

            List<ClanTreeEntry> roots_tree = new List<ClanTreeEntry>
            {
                Clan(1, -1, "甲大宗", 1, 1),
                Clan(2, -1, "乙大宗", 1, 1),
                Clan(3, 2, "乙小宗", 2, 2)
            };
            List<ClanTreeNode> selected_root = ClanTreeModel.Build(roots_tree, 3);
            Expect("族树·本宗所在树优先", selected_root[0].Id, 2);
            Expect("族树·本宗随后", selected_root[1].Id, 3);

            List<ClanTreeEntry> siblings = new List<ClanTreeEntry>
            {
                Clan(1, -1, "大宗", 1, 1),
                Clan(5, 1, "晚代支", 2, 4),
                Clan(6, 1, "早代支", 2, 2)
            };
            List<ClanTreeNode> sibling_nodes = ClanTreeModel.Build(siblings, 1);
            Expect("族树·同辈按代次先长", sibling_nodes[1].Id, 6);
            Expect("族树·同辈按代次后幼", sibling_nodes[2].Id, 5);

            List<ClanTreeEntry> tiers = new List<ClanTreeEntry>
            {
                Clan(7, -1, "小宗根", 2, 1),
                Clan(8, -1, "大宗根", 1, 1)
            };
            List<ClanTreeNode> tier_nodes = ClanTreeModel.Build(tiers, -1);
            Expect("族树·大宗先于小宗", tier_nodes[0].Id, 8);

            // 分出层级：父宗是大宗 → 直分（1）；父宗是小宗 → 父层级 + 1；根宗不标。
            List<ClanTreeEntry> levels = new List<ClanTreeEntry>
            {
                Clan(1, -1, "大宗", 1, 1),
                Clan(2, 1, "长支", 2, 2),
                Clan(4, 2, "长孙支", 2, 3),
                Clan(5, 4, "曾孙支", 2, 4),
                Clan(3, 1, "次支", 2, 2)
            };
            ClanTreeModel.AssignBranchLevels(levels);
            Expect("族树·根宗不标层级", ClanById(levels, 1).BranchLevel, 0);
            Expect("族树·直分支层级 1", ClanById(levels, 2).BranchLevel, 1);
            Expect("族树·直分支层级 1·次支", ClanById(levels, 3).BranchLevel, 1);
            Expect("族树·再分支层级 2", ClanById(levels, 4).BranchLevel, 2);
            Expect("族树·三代分支层级 3", ClanById(levels, 5).BranchLevel, 3);

            // 断链：父宗不在表内（旧档没记父宗）按根处理，不猜层级。
            List<ClanTreeEntry> broken = new List<ClanTreeEntry>
            {
                Clan(6, 99, "断链支", 2, 4)
            };
            ClanTreeModel.AssignBranchLevels(broken);
            Expect("族树·断链支不标层级", ClanById(broken, 6).BranchLevel, 0);

            List<ClanTreeEntry> parentless = new List<ClanTreeEntry>
            {
                Clan(99, -1, "无父宗小宗", 2, 1)
            };
            ClanTreeModel.AssignBranchLevels(parentless);
            Expect("族树·无父宗小宗不标层级", ClanById(parentless, 99).BranchLevel, 0);

            // 成环是脏数据：必须终止且每个层级都落在合法区间，不允许挂死或负数。
            List<ClanTreeEntry> loop = new List<ClanTreeEntry>
            {
                Clan(20, 21, "环甲", 2, 2),
                Clan(21, 20, "环乙", 2, 2)
            };
            ClanTreeModel.AssignBranchLevels(loop);
            Check("族树·成环层级合法",
                ClanById(loop, 20).BranchLevel >= 0 && ClanById(loop, 20).BranchLevel <= 2 &&
                ClanById(loop, 21).BranchLevel >= 0 && ClanById(loop, 21).BranchLevel <= 2);

            // 已灭宗进连通分量：本宗在活支上，已灭父链与已灭旁支都要收进图。
            List<ClanTreeEntry> mixed = new List<ClanTreeEntry>
            {
                Clan(1, -1, "大宗", 1, 1),
                Clan(2, 1, "长支", 2, 2),
                Clan(3, 1, "灭掉的次支", 2, 2),
                Clan(4, 2, "活孙支", 2, 3),
                Clan(5, 2, "灭掉的长孙支", 2, 3)
            };
            ClanById(mixed, 3).Ended = true;
            ClanById(mixed, 5).Ended = true;
            List<ClanTreeEntry> component = ClanTreeModel.CollectComponent(mixed, 4);
            Check("族树·已灭父链仍连通", ContainsId(component, 1));
            Check("族树·已灭兄弟支进图", ContainsId(component, 3));
            Check("族树·已灭旁孙支进图", ContainsId(component, 5));
            Check("族树·本宗自身在图", ContainsId(component, 4));
            Check("族树·已灭标记保留",
                ClanById(mixed, 3).Ended && !ClanById(mixed, 4).Ended);

            // 大宗只有一个判据（宪法 8.5.6 / 8.5.14）：非已灭且 clan_tier < 2。
            // 概览、卡片标题、卡框颜色、卡片人数行四处都必须转调它，旧档缺键被纠正成 tier=2 的支系
            // 也不能因为「是根」就冒充大宗。
            Check("族树·大宗判据只认 tier<2",
                ClanTreeModel.IsMajor(Clan(1, -1, "大宗", 1, 1)) && ClanTreeModel.IsMajor(Clan(2, 1, "零阶", 0, 2)));
            Check("族树·小宗不是大宗", !ClanTreeModel.IsMajor(Clan(3, 1, "小宗", 2, 2)));
            ClanTreeEntry ended = Clan(4, 1, "已灭大宗", 1, 2);
            ended.Ended = true;
            Check("族树·已灭大宗不算大宗", !ClanTreeModel.IsMajor(ended));
            Check("族树·空条目不是大宗", !ClanTreeModel.IsMajor(null));

            Check("族树·空表", ClanTreeModel.Build(new List<ClanTreeEntry>(), -1).Count == 0);
        }

        private static ClanTreeEntry Clan(long pId, long pParent, string pName, int pTier, int pGeneration)
        {
            ClanTreeEntry entry = new ClanTreeEntry();
            entry.Id = pId;
            entry.ParentId = pParent;
            entry.Name = pName;
            entry.Tier = pTier;
            entry.Generation = pGeneration;
            entry.Members = 1;
            return entry;
        }

        private static ClanTreeEntry ClanById(List<ClanTreeEntry> pEntries, long pId)
        {
            for (int i = 0; i < pEntries.Count; i++)
            {
                if (pEntries[i] != null && pEntries[i].Id == pId) return pEntries[i];
            }
            return null;
        }

        private static bool ContainsId(List<ClanTreeEntry> pEntries, long pId)
        {
            return ClanById(pEntries, pId) != null;
        }
    }
}
