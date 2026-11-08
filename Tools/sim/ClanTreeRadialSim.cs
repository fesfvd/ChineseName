using System;
using System.Collections.Generic;
using Chinese_Name.ui;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 大宗小宗放射布局：本宗中心、祖先在上、旁支与后代分到四周；
        /// 同环半径带确定性偏移，父→子连线不能全是一样长。
        /// </summary>
        private static void RunClanTreeRadial()
        {
            List<ClanTreeEntry> entries = new List<ClanTreeEntry>
            {
                ClanTreeRadialEntry(100, -1, "祖父宗"),
                ClanTreeRadialEntry(1, 100, "本宗"),
                ClanTreeRadialEntry(2, 100, "伯宗"),
                ClanTreeRadialEntry(3, 100, "叔宗"),
                ClanTreeRadialEntry(10, 1, "长支"),
                ClanTreeRadialEntry(11, 1, "次支"),
                ClanTreeRadialEntry(12, 1, "三支"),
                ClanTreeRadialEntry(13, 1, "四支"),
                ClanTreeRadialEntry(20, 10, "长支子")
            };

            ClanTreeRadialLayout layout = ClanTreeRadialLayout.Build(entries, 1);
            Expect("放射·节点数", layout.positions.Count, entries.Count);
            Expect("放射·中心为本宗", layout.centerId, 1L);

            ClanTreePoint center;
            Check("放射·本宗在原点", layout.positions.TryGetValue(1L, out center) &&
                  Math.Abs(center.X) < 0.01f && Math.Abs(center.Y) < 0.01f);

            bool left = false;
            bool right = false;
            bool up = false;
            bool down = false;
            HashSet<string> unique = new HashSet<string>();
            foreach (ClanTreePoint point in layout.positions.Values)
            {
                if (point.X < -8f) left = true;
                if (point.X > 8f) right = true;
                if (point.Y < -8f) up = true;
                if (point.Y > 8f) down = true;
                string key = point.X.ToString("0.0") + "," + point.Y.ToString("0.0");
                Check("放射·节点位置不重叠 " + key, unique.Add(key));
            }
            Check("放射·有左侧节点", left);
            Check("放射·有右侧节点", right);
            Check("放射·有上方祖先", up);
            Check("放射·有下方后代", down);

            // 同一环不再等距：向外 0–15% 的确定性偏移必须让至少两条父子边长度不同。
            HashSet<int> lengths = new HashSet<int>();
            for (int i = 0; i < layout.edges.Count; i++)
            {
                ClanTreeRadialEdge edge = layout.edges[i];
                ClanTreePoint parent;
                ClanTreePoint child;
                if (!layout.positions.TryGetValue(edge.ParentId, out parent) ||
                    !layout.positions.TryGetValue(edge.ChildId, out child)) continue;
                float dx = child.X - parent.X;
                float dy = child.Y - parent.Y;
                lengths.Add((int)Math.Round(Math.Sqrt(dx * dx + dy * dy) / 4f));
            }
            Check("放射·父子线有长短差异", lengths.Count > 1);
        }

        private static ClanTreeEntry ClanTreeRadialEntry(long pId, long pParent, string pName)
        {
            return new ClanTreeEntry
            {
                Id = pId,
                ParentId = pParent,
                Name = pName,
                Tier = pParent < 0L ? 1 : 2,
                Generation = 1
            };
        }
    }
}
