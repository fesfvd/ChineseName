using System.Collections.Generic;
using UnityEngine;

namespace Chinese_Name.ui.kit;

/// <summary>
/// 双指捏合的「够格」判定：两指都必须在本视口内**起手**，另一根手指按在工具条或窗外不算数。
///
/// 这条判定原本在三处各写一份（谱面页 KinPanInput、世系画布 ClanLineageCanvas、大宗小宗窗
/// ClanTreeWindow）。前两处逐行相同，第三处漏了「在视口内起手」这一条与触点跟踪，
/// 于是两指落在窗外也会缩放平移。判定只认本视口，缩放与平移怎么做留给各视图——坐标口径不同
/// （谱面用 raw local，画布用左上原点翻转），共用到这里为止。
/// </summary>
internal sealed class PinchTouches
{
    /// <summary>在视口内起手、尚未抬起的触点 fingerId。</summary>
    private readonly HashSet<int> _touches = new HashSet<int>();

    /// <summary>视图关闭或禁用时清表，避免上一轮的触点残留到下一次打开。</summary>
    internal void Reset()
    {
        _touches.Clear();
    }

    /// <summary>
    /// 取本帧够格的两指。返回 true 表示正好两指在捏合；
    /// 否则 pHeld 是仍在视口内的手指数（0 或 1），调用方据此决定「续拖」或收尾。
    /// </summary>
    internal bool Sample(RectTransform pViewport, Camera pCamera,
        out Touch pFirst, out Touch pSecond, out int pHeld)
    {
        pFirst = default(Touch);
        pSecond = default(Touch);
        int count = 0;
        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch touch = Input.GetTouch(i);
            bool inside = pViewport != null &&
                          RectTransformUtility.RectangleContainsScreenPoint(pViewport, touch.position, pCamera);
            if (touch.phase == TouchPhase.Began && inside) _touches.Add(touch.fingerId);
            if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
            {
                _touches.Remove(touch.fingerId);
                continue;
            }
            if (!_touches.Contains(touch.fingerId) || !inside) continue;
            if (count == 0) pFirst = touch;
            else if (count == 1) pSecond = touch;
            count++;
        }

        pHeld = count;
        if (Input.touchCount == 0) _touches.Clear();
        return count == 2;
    }
}
