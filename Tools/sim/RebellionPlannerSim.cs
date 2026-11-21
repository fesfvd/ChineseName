using System.Collections.Generic;
using Chinese_Name.lineage;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void RunRebellionPlanner()
        {
            foreach (int n in new[] { 1, 6, 7, 12, 13 })
            {
                var cities = new List<RebellionCity>();
                for (int i = n; i > 0; i--) cities.Add(RCity(i, -70, true, i));
                var plan = RebellionPlanner.Build(cities);
                Expect("强藩分档" + n, plan.Seeds.Count, n == 1 ? 1 : n <= 6 ? 2 : n <= 12 ? 3 : 4);
                Expect("兵力排序" + n, plan.Seeds[0], n);
            }
            var input = new List<RebellionCity> {
                RCity(1, -70, true, 20, 3), RCity(2, -70, true, 20, 3),
                RCity(3, -70, false, 0, 1, 2, 4), RCity(4, -70, false, 0, 3),
                RCity(5, 0, true, 999, 4, 6), RCity(6, -70, false, 0, 5),
                RCity(7, -70, false, 0), RCity(8, -70, true, 999, 4) };
            input[7].Capital = true;
            var result = RebellionPlanner.Build(input);
            Expect("军力同分id", result.Seeds[0], 1);
            Expect("争城唯一归属", result.Owners[3], 1);
            Expect("多跳无领主归附", result.Owners[4], 1);
            Check("忠诚零留国", !result.Owners.ContainsKey(5));
            Check("满意城阻断", !result.Owners.ContainsKey(6));
            Check("孤城留国", !result.Owners.ContainsKey(7));
            Check("首都留国", !result.Owners.ContainsKey(8));
            input.Reverse();
            var reverse = RebellionPlanner.Build(input);
            foreach (var pair in result.Owners) Expect("输入乱序" + pair.Key, reverse.Owners[pair.Key], pair.Value);
            input[1].Warriors = 21; // original city 7; no leader remains unable to initiate.
            Check("无领主不发起", !RebellionPlanner.Build(input).Seeds.Contains(7));
            Check("幼主实际母后", RebellionPlanner.ShouldRise(RebellionCause.MinorRegency, false, true, "Mother", "", ""));
            Check("幼主实际宗正", RebellionPlanner.ShouldRise(RebellionCause.MinorRegency, false, true, "ClanElder", "", ""));
            // 上面两条刻意用字面量：regent_kind 已随存档落盘，常量值一改旧档就读不出来。
            Check("摄理常量与存档值一致", Chinese_Name.constants.RegentKinds.Mother == "Mother"
                && Chinese_Name.constants.RegentKinds.ClanElder == "ClanElder"
                && Chinese_Name.constants.RegentKinds.RecordedCounsel == "RecordedCounsel"
                && Chinese_Name.constants.RegentKinds.None == "");
            Check("纯记录不触发", !RebellionPlanner.ShouldRise(RebellionCause.MinorRegency, false, true, "RecordedCounsel", "", ""));
            Check("无辅政不触发", !RebellionPlanner.ShouldRise(RebellionCause.MinorRegency, false, false, "Mother", "", ""));
            Check("成人不触发", !RebellionPlanner.ShouldRise(RebellionCause.MinorRegency, true, true, "Mother", "", ""));
            Check("外姓触发", RebellionPlanner.ShouldRise(RebellionCause.ForeignReform, true, false, "", "刘", "曹"));
            Check("同姓不触发", !RebellionPlanner.ShouldRise(RebellionCause.ForeignReform, true, false, "", "刘", "刘"));
            Check("失载不猜", !RebellionPlanner.ShouldRise(RebellionCause.ForeignReform, true, false, "", "", "曹"));
            var distance = new List<RebellionCity> { RCity(1, -70, true, 4, 3),
                RCity(2, -70, true, 9, 4), RCity(3, -70, false, 0, 1, 4),
                RCity(4, -70, false, 0, 2, 3) };
            Expect("较近弱种子胜远强", RebellionPlanner.Build(distance).Owners[3], 1);
            var sparse = new List<RebellionCity>();
            for (int i = 1; i <= 13; i++) sparse.Add(RCity(i, -70, i <= 3, i));
            Expect("七不满含无领主仅三合格", RebellionPlanner.Build(sparse.GetRange(0, 7)).Seeds.Count, 3);
            Expect("候选少于四额度仍三", RebellionPlanner.Build(sparse).Seeds.Count, 3);
            var power = new List<RebellionCity> { RCity(1, -70, true, 4, 3),
                RCity(2, -70, true, 9, 3), RCity(3, -70, false, 0, 1, 2) };
            Expect("争城同距军力优先", RebellionPlanner.Build(power).Owners[3], 2);
            power[0].CanFound = false; power[1].CanFound = false;
            Expect("无开国资格不发起", RebellionPlanner.Build(power).Seeds.Count, 0);
            string gate = RebellionPlanner.Gate(42, 7, RebellionCause.MinorRegency);
            Check("读档一次门", RebellionPlanner.Consumed(gate, 42, 7, RebellionCause.MinorRegency));
            Check("不同任期门", !RebellionPlanner.Consumed(gate, 42, 8, RebellionCause.MinorRegency));
            Check("不同类型门", !RebellionPlanner.Consumed(gate, 42, 7, RebellionCause.ForeignReform));

            // 宪法 11.18 / 5.5.3：忠诚未低于门槛的城留旧国，空悬到期也走同一判据（v1.27 订正后不再另开一口）。
            var vacant = new List<RebellionCity> {
                RCity(1, -70, true, 10, 2), RCity(2, 30, true, 10, 1), RCity(3, 5, true, 10, 2) };
            vacant[0].Capital = true;
            Check("忠诚未低于门槛的非首都城不参与规划", RebellionPlanner.Build(vacant).Seeds.Count == 0);
            var negative = new List<RebellionCity> {
                RCity(1, -70, true, 10, 2), RCity(2, -70, true, 10, 1) };
            negative[0].Capital = true;
            RebellionPlan planned = RebellionPlanner.Build(negative);
            Check("明显离心非首都城可发起", planned.Seeds.Contains(2L) && !planned.Seeds.Contains(1L));
            var light = new List<RebellionCity> {
                RCity(1, -70, true, 10, 2), RCity(2, -40, true, 10, 1) };
            light[0].Capital = true;
            Check("未到门槛不参与", RebellionPlanner.Build(light).Seeds.Count == 0);
            var edge = new List<RebellionCity> {
                RCity(1, -70, true, 10, 2), RCity(2, -50, true, 10, 1) };
            edge[0].Capital = true;
            Check("恰在门槛留国", RebellionPlanner.Build(edge).Seeds.Count == 0);
            var only_capital = new List<RebellionCity> { RCity(1, -70, true, 10) };
            only_capital[0].Capital = true;
            Check("单城国无种子", RebellionPlanner.Build(only_capital).Seeds.Count == 0);
            var no_qualifier = new List<RebellionCity> {
                RCity(1, -70, true, 10, 2), RCity(2, -70, false, 10, 1) };
            no_qualifier[0].Capital = true;
            Check("负忠诚但无开国资格无种子", RebellionPlanner.Build(no_qualifier).Seeds.Count == 0);
        }

        private static RebellionCity RCity(long id, int loyalty, bool canFound, int warriors, params long[] neighbours)
        {
            return new RebellionCity { Id = id, Loyalty = loyalty, CanFound = canFound,
                LeaderId = canFound ? id + 100 : -1, Warriors = warriors, Neighbours = neighbours };
        }
    }
}
