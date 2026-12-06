using System;
using System.Collections.Generic;

namespace Chinese_Name.utils
{
    internal enum TimelineFilter { All, Major, Alive, Ended }
    internal enum TimelineSort { Founded, Longest, Peak, RecentEnd }
    internal enum TimelineMarkerKind { Founded, DynastyChanged, Usurped, Imperial, LostMandate, ImperialWar, Ended, Uprising, Restoration, PalaceCoup }

    internal sealed class TimelineCountryInput
    {
        internal long kingdomId;
        internal string currentName = string.Empty;
        internal int firstSeenYear = -1;
        internal int earliestReignYear = -1;
        internal int lastObservedYear = -1;
        internal bool alive;
        internal int peakCities = -1;
        internal int peakPopulation = -1;
        internal int imperialSinceYear = -1;
        internal int imperialEndYear = -1;
        internal int imperialLostYear = -1;
        internal bool everImperial = false;
        internal readonly List<TimelineDynastyInput> dynasties = new List<TimelineDynastyInput>();
        internal readonly List<TimelineMarkerInput> markers = new List<TimelineMarkerInput>();
    }

    internal sealed class TimelineDynastyInput
    {
        internal int polityIndex;
        internal int openPosition;
        internal int firstObservedYear = -1;
        internal int lastObservedYear = -1;
        internal string label = string.Empty;
        internal string founderName = string.Empty;
        internal bool restored;
        internal int restorationYear = -1;
        internal string restorationSource = string.Empty;
        internal string restorationSuccessor = string.Empty;
        internal int startYear = -1;
        internal int endYear = -1;
        internal bool startKnown;
        internal bool endedKnown;
        internal bool current;
        internal string endKind = string.Empty;
        internal int reignCount = 0;
    }

    internal sealed class TimelineMarkerInput
    {
        internal int year = -1;
        internal TimelineMarkerKind kind;
        internal string detail = string.Empty;
    }

    internal sealed class TimelineSegment
    {
        internal int polityIndex;
        internal int openPosition;
        internal string label;
        internal string founderName;
        internal bool restored;
        internal int restorationYear;
        internal string restorationSource;
        internal string restorationSuccessor;
        internal string endKind;
        internal int startYear;
        internal int endYear;
        internal int reignCount = 0;
        internal bool startKnown;
        internal bool endKnown;
        internal bool current;
        internal float x0;
        internal float x1;
        // 极短段用独立透明命中层与“+”补命中，不伸长真实年代条带覆盖邻朝。
        internal float capWidth;
        internal bool hasImperial;
        internal float imperialX0;
        internal float imperialX1;
    }

    internal sealed class TimelineMarker
    {
        internal int year;
        internal TimelineMarkerKind kind;
        internal string detail;
        internal float x;
        internal int slot;
    }

    internal sealed class TimelineLane
    {
        internal long kingdomId;
        internal string displayName;
        internal bool alive;
        internal int currentPolityIndex;
        internal int dynastyCount;
        internal int spanStart;
        internal int spanEnd;
        internal bool startApproximate;
        internal bool endKnown;
        internal int spanYears;
        internal int peakCities;
        internal int peakPopulation;
        internal bool everImperial = false;
        internal readonly List<TimelineSegment> segments = new List<TimelineSegment>();
        internal readonly List<TimelineMarker> markers = new List<TimelineMarker>();
    }

    internal sealed class TimelineHitGroup
    {
        internal float left;
        internal float right;
        internal readonly List<int> segments = new List<int>();
    }

    internal sealed class WorldTimelineLayout
    {
        internal int minYear;
        internal int maxYear;
        internal int lastYear;
        internal bool HasTime { get { return minYear > 0; } }
        internal int tickStep;
        internal int totalCount;
        internal int omittedCount;
        internal readonly List<int> ticks = new List<int>();
        internal readonly List<TimelineLane> lanes = new List<TimelineLane>();
    }

    /// <summary>只读年表的日期、筛选与坐标。无游戏类型；缺证年份只作观测下限。</summary>
    internal static class WorldTimelineCore
    {
        internal const int MajorPeakCities = 3;
        internal const int MajorSpanYears = 50;
        internal const float MinSegmentWidth = 6f;
        internal const int MaxTicks = 256;
        private const float MinPixelsPerYear = 0.00000001f;
        internal const float MaxPixelsPerYear = 32f;
        private static readonly int[] Steps = { 5, 10, 25, 50, 100, 250, 500, 1000 };

        internal static float Scale(float pScale)
        {
            return float.IsNaN(pScale) || float.IsInfinity(pScale) ? 1f
                : Math.Max(MinPixelsPerYear, Math.Min(MaxPixelsPerYear, pScale));
        }

        internal static float FitScale(WorldTimelineLayout layout, float usableWidth)
        {
            return Scale(usableWidth / Math.Max(1, layout.maxYear - layout.minYear));
        }

        internal static int TickStep(float pPixelsPerYear)
        {
            float scale = Scale(pPixelsPerYear);
            for (int i = 0; i < Steps.Length; i++)
                if (Steps[i] * scale >= 60f) return Steps[i];
            int step = Steps[Steps.Length - 1];
            while (step * scale < 60f && step <= int.MaxValue / 2) step *= 2;
            return step;
        }

        internal static WorldTimelineLayout Build(IEnumerable<TimelineCountryInput> pCountries, int pNow,
            float pPixelsPerYear, TimelineFilter pFilter = TimelineFilter.All, TimelineSort pSort = TimelineSort.Founded)
        {
            var result = new WorldTimelineLayout();
            float scale = Scale(pPixelsPerYear);
            if (pCountries == null) return result;
            int min = int.MaxValue;
            long max = pNow;
            bool hasTime = false;
            foreach (TimelineCountryInput country in pCountries)
            {
                if (country == null) continue;
                result.totalCount++;
                TimelineLane lane = BuildLane(country, pNow);
                if (lane == null) { result.omittedCount++; continue; }
                hasTime = true;
                min = Math.Min(min, lane.spanStart);
                result.lastYear = Math.Max(result.lastYear, lane.spanEnd);
                max = Math.Max(max, (long)lane.spanEnd + 1);
                if (pFilter == TimelineFilter.Alive && !lane.alive || pFilter == TimelineFilter.Ended && lane.alive
                    || pFilter == TimelineFilter.Major && lane.peakCities < MajorPeakCities
                    && lane.spanYears < MajorSpanYears && !lane.everImperial) continue;
                result.lanes.Add(lane);
            }
            result.lanes.Sort((a, b) => Compare(a, b, pSort));
            if (!hasTime) return result;
            result.lastYear = Math.Max(result.lastYear, pNow);
            result.tickStep = TickStep(scale);
            result.minYear = pNow > 0 ? Math.Min(min, pNow) : min;
            result.maxYear = (int)Math.Min(int.MaxValue, max);
            long sparseStep = result.tickStep;
            while ((result.maxYear - (long)result.minYear) / sparseStep + 1 > MaxTicks)
                sparseStep *= 2;
            long firstTick = (result.minYear + sparseStep - 1) / sparseStep * sparseStep;
            for (long year = firstTick; year <= result.maxYear; year += sparseStep) result.ticks.Add((int)year);
            foreach (TimelineLane lane in result.lanes)
            {
                foreach (TimelineSegment segment in lane.segments)
                {
                    segment.x0 = (segment.startYear - result.minYear) * scale;
                    segment.x1 = (Math.Max((long)segment.startYear + 1, segment.endYear) - result.minYear) * scale;
                    segment.capWidth = Math.Max(MinSegmentWidth, segment.x1 - segment.x0);
                    // 帝制区间在 BuildLane 中已剪到每朝，暂存为绝对年份，统一映射像素。
                    if (segment.hasImperial)
                    {
                        segment.imperialX0 = (segment.imperialX0 - result.minYear) * scale;
                        segment.imperialX1 = (segment.imperialX1 - result.minYear) * scale;
                    }
                }
                foreach (TimelineMarker marker in lane.markers) marker.x = (marker.year - result.minYear) * scale;
            }
            return result;
        }

        internal static List<int> VisibleTicks(int pMinYear, int pMaxYear, float pPixelsPerYear,
            float pOffset, float pWidth)
        {
            var ticks = new List<int>();
            float scale = Scale(pPixelsPerYear);
            int step = TickStep(scale);
            double left = pMinYear + Math.Max(0f, pOffset) / (double)scale;
            double right = Math.Min(pMaxYear, pMinYear + (Math.Max(0f, pOffset) + Math.Max(0f, pWidth)) / (double)scale);
            long first = (long)Math.Ceiling(left / step) * step;
            for (long year = first; year <= right && ticks.Count < MaxTicks; year += step) ticks.Add((int)year);
            return ticks;
        }

        internal static List<TimelineHitGroup> ShortHitGroups(TimelineLane lane)
        {
            var groups = new List<TimelineHitGroup>();
            for (int index = 0; index < lane.segments.Count; index++)
            {
                TimelineSegment segment = lane.segments[index];
                if (segment.x1 - segment.x0 >= 22f) continue;
                float center = (segment.x0 + segment.x1) * 0.5f;
                var group = new TimelineHitGroup { left = center - 11f, right = center + 11f };
                groups.Add(group);
            }
            groups.Sort((a, b) => a.left.CompareTo(b.left));
            for (int i = 1; i < groups.Count;)
            {
                if (groups[i].left >= groups[i - 1].right) { i++; continue; }
                groups[i - 1].right = Math.Max(groups[i - 1].right, groups[i].right);
                groups.RemoveAt(i);
            }
            // 22px 补命中区可能伸入邻朝；选择器必须也列出被覆盖的长朝，不能静默跳错朝。
            int firstGroup = 0;
            for (int index = 0; index < lane.segments.Count && firstGroup < groups.Count; index++)
            {
                TimelineSegment segment = lane.segments[index];
                float left = segment.x0;
                float right = segment.x1;
                while (firstGroup < groups.Count && groups[firstGroup].right <= left) firstGroup++;
                for (int group = firstGroup; group < groups.Count && groups[group].left < right; group++)
                    groups[group].segments.Add(index);
            }
            return groups;
        }

        private static TimelineLane BuildLane(TimelineCountryInput pCountry, int pNow)
        {
            var lane = new TimelineLane { kingdomId = pCountry.kingdomId, displayName = pCountry.currentName,
                dynastyCount = pCountry.dynasties.Count,
                alive = pCountry.alive, peakCities = pCountry.peakCities, peakPopulation = pCountry.peakPopulation,
                everImperial = pCountry.everImperial || pCountry.imperialSinceYear > 0 };
            int fallback = pCountry.firstSeenYear > 0 ? pCountry.firstSeenYear : pCountry.earliestReignYear;
            int terminal = -1;
            foreach (TimelineDynastyInput dynasty in pCountry.dynasties)
                if (dynasty != null && dynasty.current && dynasty.endedKnown && dynasty.endYear > 0)
                    terminal = dynasty.endYear;
            foreach (TimelineMarkerInput marker in pCountry.markers)
                if (marker != null && marker.kind == TimelineMarkerKind.Ended && marker.year > 0)
                    terminal = Math.Max(terminal, marker.year);
            lane.endKnown = !pCountry.alive && terminal > 0;
            int last = pCountry.alive ? pNow : terminal;
            for (int dynastyPosition = 0; dynastyPosition < pCountry.dynasties.Count; dynastyPosition++)
            {
                TimelineDynastyInput dynasty = pCountry.dynasties[dynastyPosition];
                if (dynasty == null) continue;
                if (dynasty.current) lane.currentPolityIndex = dynasty.polityIndex;
                bool known = dynasty.startKnown && dynasty.startYear > 0;
                int observed = dynasty.firstObservedYear;
                if (dynastyPosition == 0 && fallback > 0)
                    observed = observed > 0 ? Math.Min(observed, fallback) : fallback;
                int start = known ? dynasty.startYear : observed;
                if (start <= 0) continue;
                int end = dynasty.endedKnown && dynasty.endYear >= start ? dynasty.endYear
                    : dynasty.current && pCountry.alive ? Math.Max(start, pNow)
                    : Math.Max(start, dynasty.current ? pCountry.lastObservedYear : dynasty.lastObservedYear);
                if (!dynasty.current && !dynasty.endedKnown)
                    for (int next = dynastyPosition + 1; next < pCountry.dynasties.Count; next++)
                    {
                        TimelineDynastyInput following = pCountry.dynasties[next];
                        if (following == null || !following.startKnown || following.startYear <= 0) continue;
                        end = Math.Min(end, Math.Max(start, following.startYear));
                        break;
                    }
                var segment = new TimelineSegment { polityIndex = dynasty.polityIndex, openPosition = dynasty.openPosition, label = dynasty.label,
                    founderName = dynasty.founderName, restored = dynasty.restored,
                    restorationYear = dynasty.restorationYear, restorationSource = dynasty.restorationSource,
                    restorationSuccessor = dynasty.restorationSuccessor, reignCount = dynasty.reignCount, startYear = start,
                    endYear = end, startKnown = known, endKnown = dynasty.endedKnown && dynasty.endYear >= start,
                    endKind = dynasty.endKind, current = dynasty.current };
                int impStart = Math.Max(start, pCountry.imperialSinceYear);
                int impEnd = pCountry.imperialEndYear > 0 ? Math.Min(end, pCountry.imperialEndYear) : end;
                if (pCountry.imperialSinceYear > 0 && impEnd >= impStart)
                {
                    segment.hasImperial = true;
                    segment.imperialX0 = impStart;
                    segment.imperialX1 = Math.Max(impStart + 1, impEnd);
                }
                lane.segments.Add(segment);
                last = Math.Max(last, end);
            }
            if (lane.segments.Count == 0) return null;
            lane.segments.Sort((a, b) => a.startYear != b.startYear
                ? a.startYear.CompareTo(b.startYear) : a.polityIndex.CompareTo(b.polityIndex));
            lane.spanStart = lane.segments[0].startYear;
            lane.spanEnd = last;
            lane.startApproximate = !lane.segments[0].startKnown;
            lane.spanYears = Math.Max(1, lane.spanEnd - lane.spanStart + 1);
            var markers = new List<TimelineMarkerInput>(pCountry.markers);
            markers.RemoveAll(x => x == null || x.year <= 0);
            markers.Sort((a, b) => a.year != b.year ? a.year.CompareTo(b.year) : a.kind != b.kind
                ? a.kind.CompareTo(b.kind) : string.CompareOrdinal(a.detail, b.detail));
            int previousYear = -1;
            int slot = 0;
            foreach (TimelineMarkerInput marker in markers)
            {
                if (marker.year < lane.spanStart || marker.year > lane.spanEnd) continue;
                slot = marker.year == previousYear ? slot + 1 : 0;
                previousYear = marker.year;
                lane.markers.Add(new TimelineMarker { year = marker.year, kind = marker.kind,
                    detail = marker.detail, slot = slot });
            }
            return lane;
        }

        private static int Compare(TimelineLane a, TimelineLane b, TimelineSort pSort)
        {
            int value = pSort == TimelineSort.Longest ? b.spanYears.CompareTo(a.spanYears)
                : pSort == TimelineSort.Peak ? b.peakCities.CompareTo(a.peakCities)
                : pSort == TimelineSort.RecentEnd ? EndYear(b).CompareTo(EndYear(a))
                : a.spanStart.CompareTo(b.spanStart);
            return value != 0 ? value : a.kingdomId.CompareTo(b.kingdomId);
        }

        private static int EndYear(TimelineLane pLane) { return !pLane.alive && pLane.endKnown ? pLane.spanEnd : -1; }
    }
}
