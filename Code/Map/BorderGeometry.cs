using System;

namespace Chinese_Name.map;

// Adapted from Diplomacy Overhaul v0.15.0 by Lapis0x0. See LICENSE.DiplomacyOverhaul.
internal static class BorderGeometry
{
    internal const int ZoneSize = 8;
    internal const int Reach = 2;
    private const float Warp = 3f;

    // Scratch space is reused on the map render thread.
    private static readonly int[] Candidates = new int[9];
    private static readonly float[] Weights = new float[9];
    private static readonly float[] XWeights = new float[3];
    private static readonly float[] YWeights = new float[3];

    internal static int Owner(int x, int y, int[] zones, int columns, int rows)
    {
        float fx = (x + 0.5f + Warp * (Noise(x, y, 0x2F1) * 2f - 1f)) / ZoneSize;
        float fy = (y + 0.5f + Warp * (Noise(x, y, 0x6A7) * 2f - 1f)) / ZoneSize;
        int zx = (int)Math.Floor(fx);
        int zy = (int)Math.Floor(fy);
        Spline(fx - zx, XWeights);
        Spline(fy - zy, YWeights);
        int count = 0;
        for (int j = 0; j < 3; j++)
        {
            int row = Math.Clamp(zy + j - 1, 0, rows - 1) * columns;
            for (int i = 0; i < 3; i++)
            {
                int slot = zones[row + Math.Clamp(zx + i - 1, 0, columns - 1)];
                int k = 0;
                while (k < count && Candidates[k] != slot) k++;
                if (k == count)
                {
                    Candidates[k] = slot;
                    Weights[k] = 0f;
                    count++;
                }
                Weights[k] += XWeights[i] * YWeights[j];
            }
        }
        int best = 0;
        for (int k = 1; k < count; k++)
            if (Weights[k] > Weights[best] || Weights[k] == Weights[best] && Candidates[k] < Candidates[best])
                best = k;
        return Candidates[best];
    }

    private static void Spline(float offset, float[] weights)
    {
        weights[0] = 0.5f * (1f - offset) * (1f - offset);
        weights[1] = 0.75f - (offset - 0.5f) * (offset - 0.5f);
        weights[2] = 0.5f * offset * offset;
    }

    internal static float Noise(int x, int y, int seed) =>
        0.7f * ValueNoise(x / 14f, y / 14f, seed) + 0.3f * ValueNoise(x / 6f, y / 6f, seed + 0x51);

    private static float ValueNoise(float x, float y, int seed)
    {
        int ix = (int)Math.Floor(x);
        int iy = (int)Math.Floor(y);
        float sx = x - ix;
        float sy = y - iy;
        sx *= sx * (3f - 2f * sx);
        sy *= sy * (3f - 2f * sy);
        float a = Hash(ix, iy, seed);
        float c = Hash(ix, iy + 1, seed);
        float top = a + (Hash(ix + 1, iy, seed) - a) * sx;
        float bottom = c + (Hash(ix + 1, iy + 1, seed) - c) * sx;
        return top + (bottom - top) * sy;
    }

    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)x * 0x9E3779B1u ^ (uint)y * 0x85EBCA77u ^ (uint)seed * 0xC2B2AE3Du;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            h *= 0x297A2D39u;
            h ^= h >> 15;
            return (h & 0xFFFFFF) / 16777215f;
        }
    }
}
