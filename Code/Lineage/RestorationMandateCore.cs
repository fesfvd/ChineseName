using System;
using System.Collections.Generic;
using Chinese_Name.constants;

namespace Chinese_Name.lineage
{
    internal sealed class RestorationScaleSample
    {
        public int year = -1;
        public long land;
        public long worldLand;
        public long population;
        public long worldPopulation;
        internal decimal Basis() => LineageRules.RESTORATION_LAND_WEIGHT * land / worldLand
            + (1m - LineageRules.RESTORATION_LAND_WEIGHT) * population / worldPopulation;
        internal bool Valid() => year >= 0 && worldLand > 0 && worldPopulation > 0 &&
            land >= 0 && land <= worldLand && population >= 0 && population <= worldPopulation;
    }

    /// <summary>9.5.17–19：纯数学；六边界五整年，同期最低，不拼峰。</summary>
    internal static class RestorationMandateCore
    {
        internal static decimal Stable(IList<RestorationScaleSample> samples)
        {
            if (samples == null || samples.Count != LineageRules.RESTORATION_STABLE_YEARS + 1) return -1m;
            decimal minimum = 1m;
            for (int i = 0; i < samples.Count; i++)
            {
                RestorationScaleSample sample = samples[i];
                if (sample == null || !sample.Valid() || i > 0 && sample.year != samples[i - 1].year + 1) return -1m;
                minimum = Math.Min(minimum, sample.Basis());
            }
            return minimum;
        }

        internal static int Term(decimal stable, int years, bool emperor) =>
            Math.Min(LineageRules.RESTORATION_MAX_TERM, LineageRules.RESTORATION_BASE_TERM +
                (int)decimal.Floor(LineageRules.RESTORATION_SCALE_YEARS * stable) +
                Math.Min(LineageRules.RESTORATION_AGE_MAX, Math.Max(0, years) / 2) +
                (emperor ? LineageRules.RESTORATION_EMPEROR_YEARS : 0));

        internal static int Deadline(int fall, int previous, decimal stable, int years, bool emperor, bool revival) =>
            revival && years < LineageRules.RESTORATION_SHORT_YEARS && stable < LineageRules.RESTORATION_WEAK_SCALE
                ? previous - LineageRules.RESTORATION_BASE_TERM : fall + Term(stable, years, emperor);
    }
}
