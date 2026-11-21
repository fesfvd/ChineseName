using System.Collections.Generic;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>横向连线轨道分配：间距恒 6，x 不重叠才允许共用一条轨道。</summary>
        private static void RunLaneAllocatorScenarios()
        {
            Check("轨道·空输入不炸", LaneAllocator.Allocate(new List<LaneSpan>(), 10f, 60f, 6f).Length == 0);

            List<LaneSpan> single = new List<LaneSpan> { new LaneSpan { minX = 0f, maxX = 40f, preferredY = 20f } };
            Check("轨道·只有一条就落在顶端", LaneAllocator.Allocate(single, 10f, 60f, 6f)[0] == 10f);

            List<LaneSpan> overlapping = new List<LaneSpan>
            {
                new LaneSpan { minX = 0f, maxX = 40f, preferredY = 20f },
                new LaneSpan { minX = 20f, maxX = 60f, preferredY = 22f }
            };
            float[] two = LaneAllocator.Allocate(overlapping, 10f, 60f, 6f);
            Check("轨道·x 重叠必须错开", two[0] != two[1] && two[1] - two[0] == 6f);

            List<LaneSpan> apart = new List<LaneSpan>
            {
                new LaneSpan { minX = 0f, maxX = 40f, preferredY = 20f },
                new LaneSpan { minX = 60f, maxX = 90f, preferredY = 22f }
            };
            float[] shared = LaneAllocator.Allocate(apart, 10f, 60f, 6f);
            Check("轨道·x 不重叠可以共用", shared[0] == shared[1] && shared[0] == 10f);

            List<LaneSpan> touching = new List<LaneSpan>
            {
                new LaneSpan { minX = 0f, maxX = 40f, preferredY = 20f },
                new LaneSpan { minX = 40f, maxX = 80f, preferredY = 20f }
            };
            Check("轨道·首尾相接不算重叠", LaneAllocator.Allocate(touching, 10f, 60f, 6f)[0] ==
                  LaneAllocator.Allocate(touching, 10f, 60f, 6f)[1]);

            List<LaneSpan> three = new List<LaneSpan>
            {
                new LaneSpan { minX = 0f, maxX = 60f, preferredY = 20f },
                new LaneSpan { minX = 10f, maxX = 70f, preferredY = 20f },
                new LaneSpan { minX = 20f, maxX = 80f, preferredY = 20f }
            };
            float[] stacked = LaneAllocator.Allocate(three, 10f, 60f, 6f);
            Check("轨道·三条互相压着就三层", stacked[0] == 10f && stacked[1] == 16f && stacked[2] == 22f);

            List<LaneSpan> sticky = new List<LaneSpan>
            {
                new LaneSpan { minX = 0f, maxX = 40f, preferredY = 50f },
                new LaneSpan { minX = 0f, maxX = 40f, preferredY = 10f }
            };
            float[] ordered = LaneAllocator.Allocate(sticky, 10f, 60f, 6f);
            Check("轨道·按偏好 y 排，结果回到原序号", ordered[0] == 16f && ordered[1] == 10f);

            List<LaneSpan> overflow = new List<LaneSpan>();
            for (int i = 0; i < 20; i++)
                overflow.Add(new LaneSpan { minX = 0f, maxX = 40f, preferredY = 10f + i });
            float[] clamped = LaneAllocator.Allocate(overflow, 10f, 30f, 6f);
            bool allWithin = true;
            foreach (float y in clamped) if (y > 30f || y < 10f) allWithin = false;
            Check("轨道·超出下界一律夹住不越界", allWithin);

            Check("轨道·间距可调", LaneAllocator.Allocate(overlapping, 10f, 60f, 8f)[1] == 18f);
            Check("轨道·零间距回落到默认 6", LaneAllocator.Allocate(overlapping, 10f, 60f, 0f)[1] == 16f);

            // 只回答轨道号的那一半：布局用它（y 还没定），Allocate 也用它，判定只能有一份。
            int laneCount;
            int[] lanes = LaneAllocator.AssignLanes(overlapping, out laneCount);
            Check("轨道·AssignLanes 对压叠的两条给出不同轨道", laneCount == 2 && lanes[0] != lanes[1]);
            lanes = LaneAllocator.AssignLanes(apart, out laneCount);
            Check("轨道·AssignLanes 让不重叠的两条共用一条", laneCount == 1 && lanes[0] == 0 && lanes[1] == 0);
            lanes = LaneAllocator.AssignLanes(new List<LaneSpan>(), out laneCount);
            Check("轨道·AssignLanes 空输入回空", laneCount == 0 && lanes.Length == 0);
        }
    }
}
