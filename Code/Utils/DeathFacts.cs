using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name.utils;

/// <summary>死亡前一次采集现场；分类与成文只消费可证事实。</summary>
internal static class DeathFacts
{
    // attackedBy/isActor 是运行期 internal，不能因 Publicized 引用可见就直接调用。
    private static readonly FieldInfo AttackedBy = AccessTools.Field(typeof(Actor), "attackedBy");
    private static readonly MethodInfo IsActor = AccessTools.Method(typeof(BaseSimObject), "isActor", Type.EmptyTypes);

    internal static DeathFact Collect(Kingdom pKingdom, Actor pVictim)
    {
        return Collect(pKingdom, pVictim, "Unknown");
    }

    internal static DeathFact Collect(Kingdom pKingdom, Actor pVictim, string pAttackType)
    {
        DeathFact fact = new DeathFact
        {
            cause = ChronicleText.DeathCauseUnknown,
            detail = pAttackType ?? string.Empty
        };
        if (pVictim == null || pVictim.data == null) return fact;
        try
        {
            fact.year = Date.getCurrentYear();
            fact.age = pVictim.getAge();
            fact.city = pVictim.city == null ? string.Empty : (pVictim.city.name ?? string.Empty);
            fact.away = AwayFromCapital(pKingdom, pVictim);
            bool plagued = pVictim.hasTrait("plague") || pVictim.hasTrait("infected");
            BaseSimObject attacker = DeathClassification.IgnoresAttacker(pAttackType)
                ? null : AttackedBy == null ? null : AttackedBy.GetValue(pVictim) as BaseSimObject;
            bool actorAttacker = attacker != null && IsActor != null && (bool)IsActor.Invoke(attacker, null);
            Actor killer = actorAttacker ? attacker as Actor : null;
            bool civilized = killer != null && killer.asset != null && killer.asset.civ;
            Kingdom enemy = killer == null ? null : killer.kingdom;
            bool victimKnown = IsCountry(pKingdom);
            bool enemyKnown = IsCountry(enemy);
            bool same = victimKnown && enemyKnown && pKingdom.getID() == enemy.getID();
            War war = !same && victimKnown && enemyKnown ? FindWar(pKingdom, enemy) : null;
            fact.cause = DeathClassification.Classify(pAttackType, attacker != null, actorAttacker,
                civilized, victimKnown, enemyKnown, same, war != null, plagued);
            // 不把旧 attackedBy 的姓名与政权附到年龄、疫病等清攻击者的死亡上。
            if (attacker != null && civilized)
            {
                fact.killer = killer.getName() ?? string.Empty;
                fact.force = enemyKnown ? (enemy.name ?? string.Empty) : string.Empty;
            }
            fact.war = war == null || war.data == null ? string.Empty : (war.data.name ?? string.Empty);
        }
        catch (Exception e)
        {
            fact.cause = ChronicleText.DeathCauseUnknown;
            Debug.LogWarning("[CN_Chronicle] 死亡取证不全，死因保持未知：" + e.Message);
        }
        return fact;
    }

    private static bool IsCountry(Kingdom pKingdom)
    {
        return pKingdom != null && pKingdom.data != null && !pKingdom.wild;
    }

    private static War FindWar(Kingdom pKingdom, Kingdom pEnemy)
    {
        IEnumerable<War> wars = pKingdom.getWars();
        if (wars == null) return null;
        foreach (War war in wars)
            if (war != null && war.data != null && war.isAlive() && !war.hasEnded()
                && war.isInWarWith(pKingdom, pEnemy)) return war;
        return null;
    }

    private static bool AwayFromCapital(Kingdom pKingdom, Actor pVictim)
    {
        if (pKingdom == null || pKingdom.data == null || !pKingdom.hasCapital()
            || pKingdom.capital == null || pKingdom.capital.data == null
            || pVictim.city == null || pVictim.city.data == null) return false;
        return pKingdom.capital.data.id != pVictim.city.data.id;
    }
}
