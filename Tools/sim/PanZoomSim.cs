using System;
using Chinese_Name.ui.kit;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 家谱缩放/平移的纯几何（Q54）：倍率夹取、滚轮换挡、指针锚定、单轴夹取。
        /// 这里只证明算式对；滚轮事件是否真的落在 viewport 上、卡片是否转发，仍须实机验收。
        /// </summary>
        private static void RunPanZoomScenarios()
        {
            // 倍率上下限。
            ExpectFloat("谱面缩放·低于下限夹住", PanZoomMath.ClampZoom(0.1f), PanZoomMath.MinZoom);
            ExpectFloat("谱面缩放·高于上限夹住", PanZoomMath.ClampZoom(9f), PanZoomMath.MaxZoom);
            ExpectFloat("谱面缩放·限内原样", PanZoomMath.ClampZoom(1.4f), 1.4f);

            // 滚轮：一格放大 ScrollStep，反向一格缩回，到顶到底都不越界。
            ExpectFloat("谱面缩放·滚轮一格放大", PanZoomMath.ZoomByWheel(1f, 1f), PanZoomMath.ScrollStep);
            ExpectFloat("谱面缩放·滚轮一格缩小", PanZoomMath.ZoomByWheel(1f, -1f), 1f / PanZoomMath.ScrollStep);
            ExpectFloat("谱面缩放·滚轮回到原倍率", PanZoomMath.ZoomByWheel(
                PanZoomMath.ZoomByWheel(1f, 3f), -3f), 1f);
            ExpectFloat("谱面缩放·放大到上限停住", PanZoomMath.ZoomByWheel(PanZoomMath.MaxZoom, 5f),
                PanZoomMath.MaxZoom);
            ExpectFloat("谱面缩放·缩小到下限停住", PanZoomMath.ZoomByWheel(PanZoomMath.MinZoom, -5f),
                PanZoomMath.MinZoom);

            // 指针锚定：指针压着的那一点在缩放前后位置不变。
            const float offset = 283f;   // 1000 宽的视口里放 434 宽的内容，居中
            float anchor = (500f - offset) / 1f;
            float zoomed = PanZoomMath.OffsetForPoint(500f, offset, 1f, 2f);
            ExpectFloat("谱面缩放·指针下的谱面点不动", zoomed + anchor * 2f, 500f);
            // 指针正好落在内容原点（offset 处）时，原点不动，偏移原样保留。
            ExpectFloat("谱面缩放·指针在原点时偏移不变", PanZoomMath.OffsetForPoint(offset, offset, 1f, 2.2f),
                offset);
            // 旧倍率为 0 属于异常输入，不做除法。
            ExpectFloat("谱面缩放·旧倍率为零不换算", PanZoomMath.OffsetForPoint(10f, 7f, 0f, 2f), 7f);

            // 单轴夹取：不再「内容不满一屏就锁死」——家谱谱面永远比视口窄，
            // 旧规则等于把中键/左键拖动整条禁掉（Q54）。现在任何方向都能拖，
            // 只保证两端各留 KeepVisible 的内容在视口里。
            ExpectFloat("谱面平移·短谱也能拖（旧版锁零点）",
                PanZoomMath.ClampAxis(180f, 0f, 1000f, 0f, 434f, 1f), 180f);
            ExpectFloat("谱面平移·向右拖到底留一条边",
                PanZoomMath.ClampAxis(999f, 0f, 1000f, 0f, 434f, 1f), 944f);
            ExpectFloat("谱面平移·向左拖到底留一条边",
                PanZoomMath.ClampAxis(-999f, 0f, 1000f, 0f, 434f, 1f), -378f);

            // 放大三倍：内容 1302 宽，两端贴边时同样各留 56。
            ExpectFloat("谱面平移·放大后贴右边界",
                PanZoomMath.ClampAxis(9999f, 0f, 1000f, 0f, 434f, 3f), 944f);
            ExpectFloat("谱面平移·放大后贴左边界",
                PanZoomMath.ClampAxis(-9999f, 0f, 1000f, 0f, 434f, 3f), -1246f);
            ExpectFloat("谱面平移·放大后限内原样",
                PanZoomMath.ClampAxis(-150f, 0f, 1000f, 0f, 434f, 3f), -150f);

            // 竖轴用负坐标：视口 [-744, 0]，内容 [-676, 0]（五排卡片约高 676）。
            ExpectFloat("谱面平移·竖轴短谱也能拖",
                PanZoomMath.ClampAxis(-120f, -744f, 0f, -676f, 0f, 1f), -120f);
            ExpectFloat("谱面平移·竖轴拖到顶留一条边",
                PanZoomMath.ClampAxis(-9999f, -744f, 0f, -676f, 0f, 1f), -688f);
            ExpectFloat("谱面平移·竖轴拖到底留一条边",
                PanZoomMath.ClampAxis(9999f, -744f, 0f, -676f, 0f, 1f), 620f);

            // 居中只管初始位置与「复位视角」，与夹取分开。
            ExpectFloat("谱面平移·横轴居中",
                PanZoomMath.CenterAxis(0f, 1000f, 0f, 434f, 1f), 283f);
            ExpectFloat("谱面平移·竖轴居中",
                PanZoomMath.CenterAxis(-744f, 0f, -676f, 0f, 1f), -34f);

            // 视口还没量出来（首帧、被隐藏）时原样返回，不把谱面推到奇怪的位置。
            ExpectFloat("谱面平移·视口未量不动作",
                PanZoomMath.ClampAxis(37f, 0f, 0f, 0f, 434f, 1f), 37f);

            // 缩放全程：光标下那一点始终跟着光标（未触边时），否则放大就会「跑焦」。
            bool stable = true;
            for (int i = 0; i <= 20; i++)
            {
                float zoom = 1f + i * 0.06f;
                float point = 120f + i * 20f;
                float cursorAnchor = (point - offset) / 1f;
                float moved = PanZoomMath.OffsetForPoint(point, offset, 1f, zoom);
                if (Math.Abs(moved + cursorAnchor * zoom - point) > 0.001f) stable = false;
            }

            Check("谱面缩放·换任意倍率都不跑焦", stable);

            // 滚轮连续向上不会越放大越抖：倍率单调不减且不越过上限。
            bool monotonic = true;
            float previous = 0f;
            float current = PanZoomMath.MinZoom;
            for (int i = 0; i < 12; i++)
            {
                current = PanZoomMath.ZoomByWheel(current, 1f);
                if (current < previous) monotonic = false;
                previous = current;
            }

            Check("谱面缩放·连续放大单调且到顶停住", monotonic && Math.Abs(current - PanZoomMath.MaxZoom) < 0.0001f);
        }
    }
}
