using System;

namespace Chinese_Name;

/// <summary>命名独享随机流，不跟随原版按小时、对象 ID 或帧重置；重复词条仍按原数量加权。</summary>
internal static class NamingRandom
{
    private static readonly object sync = new();
    private static Random source = new(Guid.NewGuid().GetHashCode());

    internal static int Range(int min, int max)
    {
        lock (sync) return source.Next(min, max);
    }

    internal static float Range(float min, float max)
    {
        lock (sync) return min + (float)source.NextDouble() * (max - min);
    }
}
