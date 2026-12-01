using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Chinese_Name.constants;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name.lineage;

/// <summary>都尉选任适配；任职仍由原版 Army.setCaptain 与既有将领事实层承载。</summary>
internal static class MilitaryOfficerService
{
    private static readonly MethodInfo UpdateStats = AccessTools.Method(typeof(Actor), "updateStats");

    internal static Actor ChooseForCity(City city)
    {
        if (!ValidCity(city)) return null;
        Actor best = null;
        MilitaryOfficerCandidate bestScore = default;
        List<Actor> units = city.units;
        for (int i = 0; i < units.Count; i++)
        {
            Actor actor = units[i];
            if (!Eligible(actor, city.kingdom) || actor.city != city) continue;
            if (actor.army != null && actor.army != city.army) continue;
            Consider(actor, ref best, ref bestScore, MilitaryOfficerCore.None);
        }
        return best;
    }

    internal static Actor ChooseForArmy(Army army)
    {
        if (army == null || army.data == null || army.isRekt() || army.isLocked()) return null;
        City city = army.getCity();
        if (!ValidCity(city) || city.army != army) return null;

        Actor incumbent = army.getCaptain();
        long incumbentId = Eligible(incumbent, city.kingdom) && incumbent.army == army
            ? incumbent.data.id : MilitaryOfficerCore.None;
        Actor best = null;
        MilitaryOfficerCandidate bestScore = default;
        // 现任可能尚未出现在待更新的成员列表；真实归属有效时也参与比较。
        if (incumbentId > 0) Consider(incumbent, ref best, ref bestScore, incumbentId);
        List<Actor> units = army.units;
        for (int i = 0; i < units.Count; i++)
        {
            Actor actor = units[i];
            if (actor == incumbent || !Eligible(actor, city.kingdom) || actor.army != army) continue;
            Consider(actor, ref best, ref bestScore, incumbentId);
        }
        return best;
    }

    private static bool Eligible(Actor actor, Kingdom kingdom)
    {
        return actor != null && actor.data != null && actor.data.id > 0 &&
               !actor.isRekt() && actor.isAlive() && actor.isWarrior() && actor.kingdom == kingdom;
    }

    private static void Consider(Actor actor, ref Actor best, ref MilitaryOfficerCandidate bestScore,
        long incumbentId)
    {
        RefreshStats(actor);
        if (!MilitaryCommandService.TryGetUnmodified(actor, out float health, out float damage))
        {
            // 首次观察或对象池复用时生成来源快照；不能退回已受身份、军令影响的面板。
            actor.setStatsDirty();
            RefreshStats(actor);
            if (!MilitaryCommandService.TryGetUnmodified(actor, out health, out damage))
                throw new InvalidOperationException("都尉候选无有效的身份与军令前属性快照");
        }
        MilitaryOfficerCandidate score = new MilitaryOfficerCandidate(actor.data.id,
            actor.stats["warfare"], MilitaryOfficerCore.CombatPower(health,
                damage, actor.stats["attack_speed"], actor.stats["armor"],
                actor.stats["critical_chance"], actor.stats["critical_damage_multiplier"],
                actor.stats["damage_range"]));
        if (MilitaryOfficerCore.Compare(score, bestScore, incumbentId) >= 0) return;
        best = actor;
        bestScore = score;
    }

    internal static void RefreshStats(Actor actor)
    {
        // 原版为 internal；Publicized 引用不代表运行时可直接调用。
        if (UpdateStats == null) throw new MissingMethodException("Actor.updateStats");
        try { UpdateStats.Invoke(actor, null); }
        catch (TargetInvocationException e) when (e.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            throw;
        }
    }

    /// <summary>军团安全调度只补严格失效的现任，不提前考课合格现任。</summary>
    internal static void RepairVacancy(Army army)
    {
        if (army == null || army.data == null || army.isRekt() || army.isLocked()) return;
        City city = army.getCity();
        if (ValidCity(city) && city.army == army && Current(city) == null) Review(army);
    }

    internal static void Review(Army army)
    {
        if (army == null || army.data == null || army.isRekt() || army.isLocked()) return;
        City city = army.getCity();
        if (!ValidCity(city) || city.army != army) return;
        Actor incumbent = Current(city);
        if (incumbent != null)
        {
            EnsureSchedule(army);
            army.data.get(DataS.military_review_year, out int due, -1);
            if (Date.getCurrentYear() < due || city.kingdom.hasEnemies()) return;
        }
        Actor next = ChooseForArmy(army);
        if (next != army.getCaptain())
        {
            army.setCaptain(next, false);
            EnsureSchedule(army);
        }
        else if (incumbent != null)
            SetSchedule(army, incumbent.data.id, Date.getCurrentYear());
    }

    /// <summary>真实任命重启十年；读档绑定只补缺，不制造新任期。</summary>
    internal static void OnCaptainSet(Army army, bool fromLoad)
    {
        if (army == null || army.data == null) return;
        if (fromLoad) { EnsureSchedule(army); return; }
        Actor captain = army.getCaptain();
        if (captain == null || captain.data == null || !captain.isAlive())
        {
            army.data.set(DataS.military_review_actor, -1L);
            army.data.set(DataS.military_review_year, -1);
            return;
        }
        SetSchedule(army, captain.data.id, Date.getCurrentYear());
    }

    internal static void EnsureSchedule(Army army)
    {
        if (army == null || army.data == null) return;
        Actor captain = army.getCaptain();
        if (captain == null || captain.data == null || !captain.isAlive()) return;
        army.data.get(DataS.military_review_actor, out long scheduled, -1L);
        army.data.get(DataS.military_review_year, out int due, -1);
        if (scheduled == captain.data.id && due > 0) return;

        int start = Date.getCurrentYear();
        List<LeaderEntry> past = army.data.past_captains;
        if (past != null && past.Count > 0)
        {
            LeaderEntry entry = past[past.Count - 1];
            if (entry != null && entry.id == captain.data.id && entry.timestamp_ago > 0 &&
                !double.IsNaN(entry.timestamp_ago) && !double.IsInfinity(entry.timestamp_ago) &&
                entry.timestamp_end < entry.timestamp_ago)
            {
                int known = Date.getYear(entry.timestamp_ago);
                if (known > 0 && known <= start) start = known;
            }
        }
        SetSchedule(army, captain.data.id, start);
    }

    private static void SetSchedule(Army army, long actorId, int start)
    {
        army.data.set(DataS.military_review_actor, actorId);
        army.data.set(DataS.military_review_year,
            start > int.MaxValue - MilitaryOfficerCore.ReviewYears ? int.MaxValue : start + MilitaryOfficerCore.ReviewYears);
    }

    internal static void ReviewAll()
    {
        if (World.world == null || World.world.armies == null) return;
        List<Army> armies = World.world.armies.list;
        for (int i = 0; i < armies.Count; i++)
        {
            try { Review(armies[i]); }
            catch (Exception e) { ModClass.LogWarning("都尉考课巡检失败：" + e.Message); }
        }
    }

    internal static Actor Current(City city)
    {
        if (!ValidCity(city)) return null;
        Army army = city.army;
        if (army == null || army.data == null || army.isRekt() || army.getCity() != city) return null;
        Actor actor = army.getCaptain();
        return Eligible(actor, city.kingdom) && actor.army == army ? actor : null;
    }

    internal static bool IsCurrent(Actor actor)
    {
        if (actor == null || actor.data == null || actor.army == null) return false;
        return Current(actor.army.getCity()) == actor;
    }

    private static bool ValidCity(City city)
    {
        return city != null && city.data != null && !city.isRekt() && city.kingdom != null &&
               city.kingdom.data != null && !city.kingdom.isRekt();
    }
}
