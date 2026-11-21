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
            Check("放射·卡片互不重叠", NoOverlap(layout, 158f, 72f, 210f, 96f));

            float max_radius;
            float min_radius;
            RadiusRange(layout, out min_radius, out max_radius);
            Check("放射·最大半径受限", max_radius <= 900f);

            // 24 支的小宗扇：旧算法按最小弧长把整环外推到半径 688，
            // 松弛算法允许同一环的卡片错落分布，最大半径必须明显小于旧值。
            List<ClanTreeEntry> wide = new List<ClanTreeEntry>();
            wide.Add(ClanTreeRadialEntry(500, -1, "本宗"));
            for (int i = 0; i < 24; i++) wide.Add(ClanTreeRadialEntry(600 + i, 500, "小宗" + i));
            ClanTreeRadialLayout wide_layout = ClanTreeRadialLayout.Build(wide, 500);
            Expect("放射·24 支齐全", wide_layout.positions.Count, wide.Count);
            Check("放射·24 支无重叠", NoOverlap(wide_layout, 158f, 72f, 210f, 96f));
            RadiusRange(wide_layout, out min_radius, out max_radius);
            Check("放射·24 支最大半径小于旧算法", max_radius < 620f);
            Check("放射·24 支半径有长短", max_radius - min_radius > 40f);
        }

        /// <summary>任意两张卡片在水平或垂直方向至少留出 CardGap，才算不重叠。</summary>
        private static bool NoOverlap(ClanTreeRadialLayout pLayout, float pCardWidth, float pCardHeight,
                                      float pFocusWidth, float pFocusHeight)
        {
            List<long> ids = new List<long>(pLayout.positions.Keys);
            ids.Sort();
            for (int i = 0; i < ids.Count; i++)
            {
                for (int j = i + 1; j < ids.Count; j++)
                {
                    ClanTreePoint a = pLayout.positions[ids[i]];
                    ClanTreePoint b = pLayout.positions[ids[j]];
                    float half_ax = (ids[i] == pLayout.centerId ? pFocusWidth : pCardWidth) * 0.5f;
                    float half_ay = (ids[i] == pLayout.centerId ? pFocusHeight : pCardHeight) * 0.5f;
                    float half_bx = (ids[j] == pLayout.centerId ? pFocusWidth : pCardWidth) * 0.5f;
                    float half_by = (ids[j] == pLayout.centerId ? pFocusHeight : pCardHeight) * 0.5f;
                    float gap = ClanTreeRadialLayout.CardGap;
                    bool apart_x = Math.Abs(a.X - b.X) >= half_ax + half_bx + gap - 1f;
                    bool apart_y = Math.Abs(a.Y - b.Y) >= half_ay + half_by + gap - 1f;
                    if (!apart_x && !apart_y) return false;
                }
            }
            return true;
        }

        private static void RadiusRange(ClanTreeRadialLayout pLayout, out float pMin, out float pMax)
        {
            pMin = float.MaxValue;
            pMax = 0f;
            foreach (KeyValuePair<long, ClanTreePoint> pair in pLayout.positions)
            {
                if (pair.Key == pLayout.centerId) continue;
                float radius = (float)Math.Sqrt(pair.Value.X * pair.Value.X + pair.Value.Y * pair.Value.Y);
                if (radius < pMin) pMin = radius;
                if (radius > pMax) pMax = radius;
            }
            if (pMin == float.MaxValue) pMin = 0f;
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
