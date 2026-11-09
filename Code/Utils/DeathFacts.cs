using System;
using System.Collections.Generic;
using UnityEngine;

namespace Chinese_Name.utils;

/// <summary>
/// 死因取证（D108）：从死亡现场取一次证，供 <see cref="ChronicleText.DeathSentence"/> 造句。
///
/// 这是全模组唯一把「谁杀了他」翻译成政权口径的地方，与 LineageRanker 同构：
/// 游戏类型只在这里出现，造句与落盘只认 <see cref="DeathFact"/>。
///
/// 判据只认现场可证的事实，不做推断：
///   - 凶手属他国且两国在册交战 → 战殁（带战名）；
///   - 凶手属他国但无在册交战     → 兵害（写敌国兵）；
///   - 凶手属本国                 → 被弑（写本国兵 + 姓名）；
///   - 凶手不是人物               → 兽害；
///   - 无凶手且带疫病状态         → 疫；否则 → 自然死亡。
/// 任何一步取不到只降级，不抛：死亡播报不能因为取证失败而消失。
/// </summary>
internal static class DeathFacts
{
    /// <summary>只在死亡前缀调一次：每任君主一次，不在逐帧路径上。</summary>
    internal static DeathFact Collect(Kingdom pKingdom, Actor pVictim)
    {
        DeathFact fact = new DeathFact { cause = ChronicleText.DeathCauseNatural };
        if (pVictim == null || pVictim.data == null)
        {
            fact.cause = ChronicleText.DeathCauseUnknown;
            return fact;
        }

        try { fact.away = AwayFromCapital(pKingdom, pVictim); }
        catch (Exception e) { Debug.LogWarning("[CN_Chronicle] 死亡地点取证失败：" + e.Message); }

        try
        {
            var attacker = pVictim.attackedBy;
            if (attacker == null || attacker.isRekt())
            {
                if (Plagued(pVictim)) fact.cause = ChronicleText.DeathCausePlague;
                return fact;
            }

            if (!attacker.isActor() || attacker.a == null)
            {
                fact.cause = ChronicleText.DeathCauseBeast;
                return fact;
            }

            ClassifyKiller(pKingdom, attacker.a, ref fact);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Chronicle] 死因取证失败，按自然死亡记账：" + e.Message);
        }

        return fact;
    }

    /// <summary>按凶手所属政权与战事定档。</summary>
    private static void ClassifyKiller(Kingdom pKingdom, Actor pKiller, ref DeathFact pFact)
    {
        pFact.killer = SafeName(pKiller);

        Kingdom kingdom = pKiller.kingdom;
        bool foreign = kingdom != null && kingdom.data != null
                       && (pKingdom == null || pKingdom.data == null
                           || kingdom.getID() != pKingdom.getID());

        if (!foreign)
        {
            // 本国之兵、部曲、宗室：国名只作「某国兵」的前缀，不称敌国。
            pFact.cause = ChronicleText.DeathCauseSlain;
            pFact.force = pKingdom != null ? (pKingdom.name ?? string.Empty) : string.Empty;
            return;
        }

        pFact.force = kingdom.name ?? string.Empty;

        War war = FindWar(pKingdom, kingdom);
        if (war == null)
        {
            pFact.cause = ChronicleText.DeathCauseRaid;
            return;
        }

        pFact.cause = ChronicleText.DeathCauseBattle;
        pFact.war = war.data == null ? string.Empty : (war.data.name ?? string.Empty);
    }

    /// <summary>两国之间仍在册的交战；没有就返回 null（不拿「有仇」当交战）。</summary>
    private static War FindWar(Kingdom pKingdom, Kingdom pEnemy)
    {
        if (pKingdom == null || pKingdom.data == null) return null;

        IEnumerable<War> wars = pKingdom.getWars();
        if (wars == null) return null;

        foreach (War war in wars)
        {
            if (war == null || war.data == null || !war.isAlive()) continue;
            // 同一场战里分属攻守两侧才算交战；同侧是友军。
            if (war.isAttacker(pKingdom) != war.isAttacker(pEnemy)) return war;
        }

        return null;
    }

    /// <summary>死在都城之外：都城与死亡城都有据且不同。取不到一律 false，不写「行在」。</summary>
    private static bool AwayFromCapital(Kingdom pKingdom, Actor pVictim)
    {
        if (pKingdom == null || pKingdom.data == null) return false;
        if (!pKingdom.hasCapital() || pKingdom.capital == null) return false;

        City capital = pKingdom.capital;
        City city = pVictim.city;
        if (capital.data == null || city == null || city.data == null) return false;

        return capital.data.id != city.data.id;
    }

    /// <summary>
    /// 疫病：走原版自己的判据（`Actor.isSick` 内核就是这两个特质）。
    /// 不用 BaseSimObject.hasStatus：它是 internal，运行期真实程序集会抛 MethodAccessException。
    /// </summary>
    private static bool Plagued(Actor pVictim)
    {
        return HasTrait(pVictim, "plague") || HasTrait(pVictim, "infected");
    }

    private static bool HasTrait(Actor pVictim, string pTraitId)
    {
        try { return pVictim.hasTrait(pTraitId); }
        catch (Exception e)
        {
            // 静默吞掉会让「疫病误判成自然死亡」这类偏差永远查不到；留一条现场日志，照常降级。
            Debug.LogWarning("[CN_Chronicle] 疫病特质取证失败（trait=" + pTraitId + "）：" + e.Message);
            return false;
        }
    }

    private static string SafeName(Actor pActor)
    {
        try { return pActor.getName() ?? string.Empty; }
        catch (Exception e)
        {
            // 姓名取不到不影响记账主体，但必须留痕，便于对照日志定位是哪具尸体触发的。
            Debug.LogWarning("[CN_Chronicle] 死者姓名取证失败（actor="
                             + (pActor == null ? "null" : pActor.getID().ToString()) + "）：" + e.Message);
            return string.Empty;
        }
    }
}
