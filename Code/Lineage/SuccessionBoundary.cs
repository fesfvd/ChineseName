using System;
using System.Collections.Generic;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// P3 边界层的纯逻辑：一生一次即位的流水字符串与群雄逐鹿「一次门」。
    /// 只做字符串与数值比较，不碰 DataS / 游戏对象（守门脚本把本文件列为纯规则）；
    /// 落盘键的读写在 SuccessionEffects，分号分隔流水与 ActingChiefs 同格式；注意 ActingChiefs 自 D117（2026-11-09）起条目带 @起始年（"id@年"），本类仍是纯 id（"id;id;..."）。
    /// </summary>
    public static class ReignedIds
    {
        /// <summary>
        /// 追加一次即位记录。同一人重复追加只留一条（读档补记、复位不应撑大流水）；
        /// 不设上限：一生一次是终身事实，丢了就有人能二次即位。
        /// </summary>
        public static string Append(string pRaw, long pId)
        {
            if (pId <= 0L) return pRaw ?? string.Empty;

            List<string> parts = new List<string>();
            string target = pId.ToString();

            if (!string.IsNullOrEmpty(pRaw))
            {
                string[] split = pRaw.Split(';');
                for (int i = 0; i < split.Length; i++)
                {
                    string item = split[i].Trim();
                    if (item.Length == 0 || item == target) continue;
                    parts.Add(item);
                }
            }

            parts.Add(target);
            return string.Join(";", parts.ToArray());
        }

        public static bool Contains(string pRaw, long pId)
        {
            if (string.IsNullOrEmpty(pRaw) || pId <= 0L) return false;

            string target = pId.ToString();
            string[] split = pRaw.Split(';');
            for (int i = 0; i < split.Length; i++)
            {
                if (split[i].Trim() == target) return true;
            }

            return false;
        }

        /// <summary>解析为 id 列表；空段与非法项跳过，保持单调（入序）。</summary>
        public static List<long> Parse(string pRaw)
        {
            List<long> result = new List<long>();
            if (string.IsNullOrEmpty(pRaw)) return result;

            string[] split = pRaw.Split(';');
            for (int i = 0; i < split.Length; i++)
            {
                string item = split[i].Trim();
                if (item.Length == 0) continue;

                long value;
                if (long.TryParse(item, out value) && value > 0L) result.Add(value);
            }

            return result;
        }
    }

    /// <summary>
    /// 群雄逐鹿的「一次门」（宪法 11.11.3）：每轮继承只掷一次骰。
    /// 边界层把「本轮是否已为同一前任掷过」的持久化标记换算成有效 roll：
    /// 已掷过 → 1f（等价不命中，直接走领主/择贤/Pending），未掷过 → 用本次掷出的值。
    /// </summary>
    public static class SchismGate
    {
        public static float EffectiveRoll(long pRolledForPreviousId, long pPreviousId, float pFreshRoll)
        {
            if (pPreviousId > 0L && pRolledForPreviousId == pPreviousId) return 1f;

            float roll = pFreshRoll;
            if (roll < 0f) roll = 0f;
            if (roll > 1f) roll = 1f;
            return roll;
        }
    }
}
