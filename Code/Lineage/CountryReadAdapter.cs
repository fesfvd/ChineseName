using System.Collections.Generic;
using Chinese_Name.debug;

namespace Chinese_Name.lineage
{
    /// <summary>国家只读投影的游戏边界：一次采集当前年与活国存在性，不读取视觉。</summary>
    internal static class CountryReadAdapter
    {
        internal static CountryReadContext Capture()
        {
            var states = new Dictionary<long, CountryLiveState>();
            if (!LineageLedger.WorldReady) return new CountryReadContext(0, states);
            int year = Date.getCurrentYear();
            foreach (CountryRecord record in LineageLedger.Countries())
            {
                if (record == null || record.kingdomId < 0L || record.HasEnded()) continue;
                states[record.kingdomId] = ReadLiveState(record.kingdomId);
            }
            return new CountryReadContext(year, states);
        }

        private static CountryLiveState ReadLiveState(long pKingdomId)
        {
            try
            {
                Kingdom live = World.world == null || World.world.kingdoms == null
                    ? null : World.world.kingdoms.get(pKingdomId);
                return live == null || live.isRekt() || live.hasDied()
                    ? CountryLiveState.Absent : CountryLiveState.Alive;
            }
            catch
            {
                // 世界切换/对象释放时无法确认活态；投影沿用原目录的保守收录行为。
                return CountryLiveState.Unknown;
            }
        }
    }
}
