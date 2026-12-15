using System.Collections.Generic;
using UnityEngine;

namespace Chinese_Name.ui.kit;

internal enum PlaqueStyle
{
    Plain, Court, History, Clan, Army, Index, Hall, Lineage, Timeline
}

internal sealed class UiPlaque
{
    private const int Width = 112;
    private const int Height = 34;
    private static readonly Dictionary<PlaqueStyle, UiPlaque> Cache = new Dictionary<PlaqueStyle, UiPlaque>();

    internal readonly Sprite Face;
    internal readonly Texture2D Ornament;

    internal static UiPlaque Get(PlaqueStyle style)
    {
        if (!Cache.TryGetValue(style, out UiPlaque plaque) || plaque.Face == null)
            Cache[style] = plaque = new UiPlaque(style);
        return plaque;
    }

    private UiPlaque(PlaqueStyle style)
    {
        UiPalette.PlaqueTones tones = UiPalette.Plaque(style);
        const int size = 16;
        var pixels = new Color32[size * size];
        for (int row = 0; row < size; row++)
        for (int column = 0; column < size; column++)
        {
            int inset = Mathf.Min(Mathf.Min(row, size - 1 - row), Mathf.Min(column, size - 1 - column));
            pixels[row * size + column] = inset < 2 ? (Color32)UiPalette.EdgeDark :
                inset == 2 ? tones.Rim : inset == 6 ? tones.Lining : tones.Panel;
        }
        Face = UiChrome.BuildPointSprite(size, size, pixels, new Vector4(7, 7, 7, 7));
        if (style != PlaqueStyle.Plain) Ornament = Draw(style, tones.Ornament);
    }

    private static Texture2D Draw(PlaqueStyle style, Color32 ink)
    {
        var pixels = new Color32[Width * Height];
        Color32 transparent = ink;
        transparent.a = 0;
        for (int index = 0; index < pixels.Length; index++) pixels[index] = transparent;

        void Stroke(Color32 color, params int[] points)
        {
            for (int index = 2; index < points.Length; index += 2)
            {
                int fromX = points[index - 2], fromY = points[index - 1];
                int deltaX = points[index] - fromX, deltaY = points[index + 1] - fromY;
                int steps = Mathf.Max(Mathf.Abs(deltaX), Mathf.Abs(deltaY));
                for (int step = 0; step <= steps; step++)
                {
                    int column = fromX + deltaX * step / steps;
                    int row = fromY + deltaY * step / steps;
                    int offset = (Height - row - 1) * Width + column;
                    pixels[offset - 1] = pixels[offset] = color;
                    pixels[offset + Width - 1] = pixels[offset + Width] = color;
                }
            }
        }

        switch (style)
        {
            case PlaqueStyle.Court:
                Stroke(UiPalette.CourtBronze, 2,22, 2,12, 32,12, 32,8, 61,8, 61,4, 76,4);
                Stroke(UiPalette.CourtBronze, 10,16, 28,16, 28,20, 49,20, 49,16, 58,16);
                Stroke(UiPalette.CourtBronze, 4,27, 38,27, 38,31, 66,31);
                Stroke(ink, 21,23, 42,23, 42,27, 77,27, 77,31, 89,31, 89,23, 65,23, 65,12,
                    82,12, 82,3, 104,3, 104,16, 91,16, 91,10, 96,10);
                Stroke(ink, 83,18, 99,18, 99,22, 110,22, 105,27, 97,27);
                Stroke(UiPalette.CourtHighlight, 75,17, 78,17, 78,20, 75,20, 75,17);
                break;
            case PlaqueStyle.History:
                Stroke(ink, 6,17, 31,17);
                Stroke(ink, 43,16, 43,12, 50,12, 50,25, 35,25, 35,8, 46,8, 49,5, 63,5,
                    66,8, 77,8, 77,27, 62,27, 62,16, 69,16, 69,20);
                Stroke(ink, 81,17, 106,17);
                break;
            case PlaqueStyle.Clan:
                Stroke(ink, 4,17, 27,17, 37,9, 57,25, 77,9, 87,17, 77,25, 57,9, 37,25, 27,17);
                Stroke(ink, 37,9, 47,1, 67,17, 47,33, 37,25);
                Stroke(ink, 77,9, 67,1, 47,17, 67,33, 77,25);
                Stroke(ink, 87,17, 108,17);
                break;
            case PlaqueStyle.Army:
                Stroke(ink, 5,17, 26,17);
                for (int top = 3; top <= 21; top += 9)
                    Stroke(ink, 26,top+10, 36,top, 46,top+10, 56,top, 66,top+10, 76,top, 86,top+10);
                Stroke(ink, 86,17, 107,17);
                break;
            case PlaqueStyle.Index:
                Stroke(ink, 12,5, 98,5, 98,29, 12,29, 12,5);
                Stroke(ink, 23,5, 23,29);
                Stroke(ink, 87,5, 87,29);
                Stroke(ink, 12,17, 23,17);
                Stroke(ink, 87,17, 98,17);
                Stroke(ink, 35,5, 35,29);
                Stroke(ink, 75,5, 75,29);
                Stroke(ink, 23,11, 87,11);
                Stroke(ink, 23,23, 87,23);
                Stroke(ink, 35,17, 75,17);
                break;
            case PlaqueStyle.Hall:
                Stroke(ink, 2,31, 2,3, 28,3, 42,17, 23,17, 23,10, 30,10);
                Stroke(ink, 9,10, 9,24, 48,24, 61,11, 79,11, 79,23, 68,23, 68,17, 73,17);
                Stroke(ink, 42,31, 87,31, 87,3, 67,3, 60,10);
                Stroke(ink, 95,4, 95,30);
                Stroke(ink, 101,8, 101,26);
                Stroke(UiPalette.HallVermilion, 49,3, 55,9, 49,15, 43,9, 49,3);
                break;
            case PlaqueStyle.Lineage:
                Stroke(ink, 5,5, 34,5, 58,29, 29,29, 29,14, 36,21, 45,21, 23,1);
                Stroke(ink, 5,29, 18,29, 26,21);
                Stroke(ink, 54,17, 106,17);
                Stroke(ink, 46,9, 72,9);
                break;
            case PlaqueStyle.Timeline:
                Stroke(ink, 3,17, 43,17);
                Stroke(ink, 69,17, 109,17);
                Stroke(ink, 43,5, 69,5, 69,29, 43,29, 43,5);
                Stroke(ink, 51,5, 51,29);
                Stroke(ink, 61,5, 61,29);
                Stroke(ink, 43,12, 69,12);
                Stroke(ink, 43,22, 69,22);
                for (int start = 14; start <= 80; start += 66)
                {
                    Stroke(ink, start,12, start,22);
                    Stroke(ink, start+9,14, start+9,20);
                    Stroke(ink, start+18,12, start+18,22);
                }
                break;
        }
        return UiChrome.BuildTexture(Width, Height, pixels, FilterMode.Bilinear);
    }
}
