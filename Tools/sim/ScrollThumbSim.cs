using System;
using Chinese_Name.ui.kit;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 滚动指示条的纯几何（Q43）：手柄高度、可拖范围、指针位置换算、上下边界夹取。
        /// 这里只证明「算得对」；UGUI 事件是否真的落在 viewport 上仍须实机验收。
        /// </summary>
        private static void RunScrollThumbScenarios()
        {
            // 不需要滚动：不画手柄，也没有可拖范围。
            Check("滚动条·内容不满不出条", !ScrollThumbMath.NeedsBar(200f, 199.8f));
            ExpectFloat("滚动条·内容不满手柄高为零", ScrollThumbMath.HandleHeight(200f, 199.8f), 0f);
            ExpectFloat("滚动条·无手柄无可拖范围", ScrollThumbMath.TrackRange(200f, 0f), 200f);

            // 长列表：手柄按视口占内容的比例缩，并且不小于最小可抓高度。
            Check("滚动条·内容超出要出条", ScrollThumbMath.NeedsBar(200f, 1000f));
            ExpectFloat("滚动条·手柄按比例", ScrollThumbMath.HandleHeight(200f, 1000f), 40f);
            ExpectFloat("滚动条·超长列表夹到最小高", ScrollThumbMath.HandleHeight(200f, 100000f),
                ScrollThumbMath.MinHandle);
            ExpectFloat("滚动条·可拖范围", ScrollThumbMath.TrackRange(200f, 40f), 160f);
            ExpectFloat("滚动条·手柄比轨还高时范围为零", ScrollThumbMath.TrackRange(10f, 12f), 0f);

            // 归一化位置 → 手柄中心：1 在顶、0 在底、0.5 居中。
            ExpectFloat("滚动条·顶端手柄中心", ScrollThumbMath.ThumbCentreFromTop(200f, 40f, 1f), 20f);
            ExpectFloat("滚动条·底端手柄中心", ScrollThumbMath.ThumbCentreFromTop(200f, 40f, 0f), 180f);
            ExpectFloat("滚动条·居中手柄中心", ScrollThumbMath.ThumbCentreFromTop(200f, 40f, 0.5f), 100f);
            ExpectFloat("滚动条·手柄顶不越过轨顶", ScrollThumbMath.ThumbTopFromTop(200f, 40f, 1f), 0f);
            ExpectFloat("滚动条·手柄底不越过轨底", ScrollThumbMath.ThumbTopFromTop(200f, 40f, 0f), 160f);
            // 越界的 normalized 先夹回 0..1，再算位置。
            ExpectFloat("滚动条·越界归一化夹到顶", ScrollThumbMath.ThumbCentreFromTop(200f, 40f, 3f), 20f);
            ExpectFloat("滚动条·越界归一化夹到底", ScrollThumbMath.ThumbCentreFromTop(200f, 40f, -3f), 180f);

            // 指针位置 → 归一化：点到轨顶回顶、点到轨底到底，中点是一半。
            ExpectFloat("滚动条·指针在顶", ScrollThumbMath.NormalizedFromPointer(0f, 200f, 40f), 1f);
            ExpectFloat("滚动条·指针在底", ScrollThumbMath.NormalizedFromPointer(200f, 200f, 40f), 0f);
            ExpectFloat("滚动条·指针居中", ScrollThumbMath.NormalizedFromPointer(100f, 200f, 40f), 0.5f);
            ExpectFloat("滚动条·指针超出轨顶仍夹住", ScrollThumbMath.NormalizedFromPointer(-500f, 200f, 40f), 1f);
            ExpectFloat("滚动条·指针超出轨底仍夹住", ScrollThumbMath.NormalizedFromPointer(900f, 200f, 40f), 0f);
            ExpectFloat("滚动条·无手柄时按顶处理", ScrollThumbMath.NormalizedFromPointer(80f, 200f, 0f), 1f);
            ExpectFloat("滚动条·轨高为零按顶处理", ScrollThumbMath.NormalizedFromPointer(80f, 0f, 0f), 1f);

            // 任一屏幕 Y 轨迹都应单调：指针越往下，normalized 越小，不会来回跳。
            bool monotonic = true;
            float previous = 2f;
            for (int i = 0; i <= 40; i++)
            {
                float fromTop = 200f * i / 40f;
                float normalized = ScrollThumbMath.NormalizedFromPointer(fromTop, 200f, 40f);
                if (normalized > previous + 0.0001f) monotonic = false;
                previous = normalized;
            }

            Check("滚动条·任意指针轨迹单调", monotonic);

            // 手柄中心 ↔ 指针位置互为反函数（把手柄中心当指针点回去，位置不变）。
            bool roundTrip = true;
            for (int i = 0; i <= 10; i++)
            {
                float normalized = i / 10f;
                float centre = ScrollThumbMath.ThumbCentreFromTop(200f, 40f, normalized);
                float back = ScrollThumbMath.NormalizedFromPointer(centre, 200f, 40f);
                if (Math.Abs(back - normalized) > 0.0002f) roundTrip = false;
            }

            Check("滚动条·手柄位置与指针换算互逆", roundTrip);

            // 相对拖拽：向下拖减小、向上拖增大，两端夹住。
            ExpectFloat("滚动条·向下拖上移", ScrollThumbMath.NormalizedFromDragDelta(0.5f, 80f, 200f, 40f), 0f);
            ExpectFloat("滚动条·向上拖下移", ScrollThumbMath.NormalizedFromDragDelta(0.5f, -80f, 200f, 40f), 1f);
            ExpectFloat("滚动条·小幅拖动按比例", ScrollThumbMath.NormalizedFromDragDelta(0.5f, 16f, 200f, 40f), 0.4f);
            ExpectFloat("滚动条·拖过顶端夹住", ScrollThumbMath.NormalizedFromDragDelta(0.9f, -800f, 200f, 40f), 1f);
            ExpectFloat("滚动条·拖过底端夹住", ScrollThumbMath.NormalizedFromDragDelta(0.1f, 800f, 200f, 40f), 0f);
            ExpectFloat("滚动条·无范围时原地不动", ScrollThumbMath.NormalizedFromDragDelta(0.37f, 80f, 10f, 12f), 0.37f);
        }

    }
}
