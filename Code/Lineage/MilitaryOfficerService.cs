using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.CompilerServices;
using Chinese_Name.constants;
using Chinese_Name.diagnostics;
using Chinese_Name.debug;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name.lineage;

/// <summary>都尉选任适配；任职仍由原版 Army.setCaptain 与既有将领事实层承载。</summary>
internal static class MilitaryOfficerService
{
    private static readonly MethodInfo UpdateStats = AccessTools.Method(typeof(Actor), "updateStats");
    private static readonly ConditionalWeakTable<ArmyData, FallenCaptain> FallenCaptains = new();
    private static readonly ConditionalWeakTable<ArmyData, EmptyVacancy> EmptyVacancies = new();
    private static readonly Queue<(Army Army, ArmyData Data, long Id)> PendingReviews = new();

    private sealed class FallenCaptain
    {
        internal WorldTile Tile;
        internal Kingdom Kingdom;
        internal object World;
    }

    // 只记录地方军全军无人可选。火线附近无人、年度跨军调任和禁军均有各自的候选范围。
    private sealed class EmptyVacancy
    {
        internal object World;
        internal City Registry;
        internal Kingdom Kingdom;
        internal int Members;
        internal int Year;
    }

    internal static void InvalidateVacancy(Army army)
    {
        if (army?.data != null) EmptyVacancies.Remove(army.data);
    }

    private static bool WaitingForCandidate(Army army, City city)
    {
        return EmptyVacancies.TryGetValue(army.data, out EmptyVacancy empty) &&
            ReferenceEquals(empty.World, World.world) && empty.Registry == city && empty.Kingdom == city.kingdom &&
            empty.Members == army.units.Count && empty.Year == Date.getCurrentYear();
    }

    internal static Actor ChooseForCity(City city)
    {
        if (!ValidCity(city)) return null;
        Actor best = null;
        MilitaryOfficerCandidate bestScore = default;
        List<object> pool = OfficerSample();
        List<Actor> units = city.units;
        for (int i = 0; i < units.Count; i++)
        {
            Actor actor = units[i];
            if (!Eligible(actor, city.kingdom) || actor.city != city || IsRetired(actor) || LocalOfficeTerm.Avoids(actor, city)) continue;
            if (actor.army != null && actor.army != city.army) continue;
            Consider(actor, ref best, ref bestScore, MilitaryOfficerCore.None, pool);
        }
        LogOfficerSample(pool, city, null, "city", MilitaryOfficerCore.None, best);
        return best;
    }

    // ArmyManager needs a first soldier even when the new army has no eligible captain.
    internal static Actor FindFirstSoldier(City city)
    {
        if (!ValidCity(city)) return null;
        foreach (Actor actor in city.units)
            if (IsServingWarrior(actor, city.kingdom) && actor.city == city && actor.army == null &&
                (!PoliticalEligibility.CanHoldOffice(actor) || IsRetired(actor) || LocalOfficeTerm.Avoids(actor, city))) return actor;
        return null;
    }

    internal static Actor ChooseForArmy(Army army) => CapitalGuardService.IsArmy(army)
        ? CapitalGuardService.Choose(army) : PickArmyCandidate(army, false);

    internal static void ObserveCaptainRemoval(Army army, Actor outgoing)
    {
        if (army?.data == null || outgoing == null) return;
        FallenCaptains.Remove(army.data);
        Kingdom kingdom = ArmyAffiliationService.ReadKingdom(army);
        if (outgoing.isAlive() || outgoing.current_tile == null || kingdom == null ||
            outgoing.kingdom != kingdom || !kingdom.hasEnemies()) return;
        FallenCaptains.Add(army.data, new FallenCaptain
        {
            Tile = outgoing.current_tile, Kingdom = kingdom, World = World.world
        });
    }

    internal static Actor ChooseVacancy(Army army)
    {
        if (army?.data == null || army.isLocked() || World.world?.armies == null || World.world.armies.isUnitsDirty()) return null;
        City city = ArmyAffiliationService.ReadRegistryCity(army);
        if (!ValidArmyCity(army, city) || CurrentInArmy(army) != null) return null;
        if (CapitalGuardService.IsArmy(army)) return CapitalGuardService.Choose(army);
        if (WaitingForCandidate(army, city)) return null;
        InvalidateVacancy(army);
        if (army.getCaptain() is Actor outgoing && !outgoing.isAlive()) ObserveCaptainRemoval(army, outgoing);
        if (FallenCaptains.TryGetValue(army.data, out FallenCaptain fallen))
        {
            if (ReferenceEquals(fallen.World, World.world) && fallen.Kingdom == ArmyAffiliationService.ReadKingdom(army) &&
                fallen.Kingdom.hasEnemies())
            {
                Actor nearby = PickArmyCandidate(army, false, fallen.Tile);
                if (nearby != null) return nearby;
            }
            else FallenCaptains.Remove(army.data);
        }
        Actor selected = PickArmyCandidate(army, false);
        if (selected == null)
        {
            EmptyVacancies.Add(army.data, new EmptyVacancy
            {
                World = World.world, Registry = city, Kingdom = city.kingdom,
                Members = army.units.Count, Year = Date.getCurrentYear()
            });
        }
        return selected;
    }

    private static bool LocalCandidate(Actor actor, Army army, City city, Actor incumbent) =>
        actor != incumbent && Eligible(actor, city.kingdom) && actor.army == army &&
        !IsRetired(actor) && !LocalOfficeTerm.Avoids(actor, city);

    private static Actor PickArmyCandidate(Army army, bool excludeIncumbent, WorldTile near = null,
        bool allowTransfer = false)
    {
        if (army == null || army.data == null || army.isRekt() || army.isLocked()) return null;
        City city = ArmyAffiliationService.ReadRegistryCity(army);
        Kingdom kingdom = ArmyAffiliationService.ReadKingdom(army);
        if (!ValidArmyCity(army, city) || kingdom == null) return null;

        Actor incumbent = army.getCaptain();
        long incumbentId = !excludeIncumbent && Eligible(incumbent, kingdom) &&
            incumbent.army == army && !IsRetired(incumbent)
            ? incumbent.data.id : MilitaryOfficerCore.None;
        Actor best = null;
        MilitaryOfficerCandidate bestScore = default;
        long bestDistance = 0;
        List<object> pool = OfficerSample();
        // 现任可能尚未出现在待更新的成员列表；真实归属有效时也参与比较。
        if (incumbentId > 0) Consider(incumbent, ref best, ref bestScore, incumbentId, pool);
        List<Actor> units = army.units;
        for (int i = 0; i < units.Count; i++)
        {
            Actor actor = units[i];
            if (!LocalCandidate(actor, army, city, incumbent)) continue;
            long distance = 0;
            if (near != null)
            {
                WorldTile tile = actor.current_tile;
                if (tile == null) continue;
                long dx = (long)tile.x - near.x;
                long dy = (long)tile.y - near.y;
                int radius = LineageRules.FIRELINE_CAPTAIN_RADIUS;
                if (Math.Abs(dx) > radius || Math.Abs(dy) > radius) continue;
                distance = dx * dx + dy * dy;
                if (distance > (long)radius * radius) continue;
            }
            if (Consider(actor, ref best, ref bestScore, incumbentId, pool, distance, bestDistance)) bestDistance = distance;
        }
        if (allowTransfer && CapitalGuardService.HasOfficerOpening(army, city))
        {
            foreach (Actor actor in kingdom.units)
            {
                if (actor?.data == null || actor.army == army || !LineageLedger.HasGeneralship(actor.data.id) ||
                    !CanTransfer(actor, city)) continue;
                Consider(actor, ref best, ref bestScore, incumbentId, pool, transfer: true);
            }
        }
        LogOfficerSample(pool, city, army, near != null ? "fireline" : allowTransfer ? "annual" : "army", incumbentId, best,
            excludeIncumbent);
        return best;
    }

    private static List<object> OfficerSample()
    {
#if !LEDGER_SIM
#if !CN_SHARE
        if (RuntimeAuditBridge.ObserveEstates) return new List<object>();
#endif
#endif
        return null;
    }

    private static void LogOfficerSample(List<object> pool, City city, Army army, string path, long incumbentId, Actor best,
        bool excludeIncumbent = false)
    {
#if !LEDGER_SIM
#if !CN_SHARE
        if (pool != null)
            RuntimeAuditBridge.QueueEstate("officers", new
            {
                stage = "selection", cityId = city.data.id, armyId = army?.data?.id, kingdomId = city.kingdom.data.id,
                path, incumbentId, previousCaptainId = army?.getCaptain()?.data?.id, excludeIncumbent,
                pick = best?.data?.id, candidates = pool
            });
#endif
#endif
    }

    private static bool CanTransfer(Actor actor, City city)
    {
        if (!Eligible(actor, city.kingdom) || actor.isKing() || actor.isCityLeader() || actor.city == city ||
            actor.city?.kingdom != city.kingdom || IsRetired(actor) || LocalOfficeTerm.Avoids(actor, city)) return false;
        Army source = actor.army;
        return source?.data != null && source.isAlive() && !source.isRekt() && !source.isLocked() &&
            source.getCaptain() != actor && !CapitalGuardService.IsArmy(source) &&
            ArmyAffiliationService.ReadRegistryCity(source) == actor.city &&
            ArmyAffiliationService.ReadKingdom(source) == city.kingdom;
    }

    private static bool IsRetired(Actor actor) => LineageLedger.HasOfficeRetirement(actor.data.id, true);

    private static bool Eligible(Actor actor, Kingdom kingdom) =>
        IsServingWarrior(actor, kingdom) && PoliticalEligibility.CanHoldOffice(actor);

    private static bool IsServingWarrior(Actor actor, Kingdom kingdom)
    {
        return actor != null && actor.data != null && actor.data.id > 0 &&
               !actor.isRekt() && actor.isAlive() && actor.isWarrior() && actor.kingdom == kingdom;
    }

    private static bool Consider(Actor actor, ref Actor best, ref MilitaryOfficerCandidate bestScore,
        long incumbentId, List<object> pool, long distance = 0, long bestDistance = 0, bool transfer = false)
    {
        RefreshStats(actor);
        if (!MilitaryCommandService.TryGetUnmodifiedCombat(actor, out float health, out float damage,
            out float armor, out float attackSpeed))
        {
            // 首次观察或对象池复用时生成来源快照；不能退回已受身份、军令影响的面板。
            actor.setStatsDirty();
            RefreshStats(actor);
            if (!MilitaryCommandService.TryGetUnmodifiedCombat(actor, out health, out damage, out armor, out attackSpeed))
                throw new InvalidOperationException("都尉候选无有效的身份与军令前属性快照");
        }
        MilitaryOfficerCandidate score = new MilitaryOfficerCandidate(actor.data.id,
            actor.stats["warfare"], MilitaryOfficerCore.CombatPower(health,
                damage, attackSpeed, armor,
                actor.stats["critical_chance"], actor.stats["critical_damage_multiplier"],
                actor.stats["damage_range"]));
        bool better = MilitaryOfficerCore.Compare(score, bestScore, incumbentId, distance, bestDistance) < 0;
#if !LEDGER_SIM
#if !CN_SHARE
        if (pool != null)
        {
            var clan = actor.clan?.data;
            pool.Add(new
            {
                id = score.Id, clanId = clan?.id, renown = clan?.renown,
                tier = ClanRenownCore.Tier(clan?.renown ?? 0, clan != null),
                warfare = score.Warfare, power = score.CombatPower, distance,
                incumbent = score.Id == incumbentId, transfer, betterThanPreviousBest = better
            });
        }
#endif
#endif
        if (!better) return false;
        best = actor;
        bestScore = score;
        return true;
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
        if (!MilitaryAiCompat.CanChooseOfficers) return;
        if (army == null || army.data == null || army.isRekt() || army.isLocked()) return;
        City city = ArmyAffiliationService.ReadRegistryCity(army);
        if (!ValidArmyCity(army, city) || CurrentInArmy(army) != null) return;
        if (army.getCaptain() == null && !CapitalGuardService.IsArmy(army) && WaitingForCandidate(army, city)) return;
        Review(army);
    }

    // 职业和智慧变化可能没有换军回调。在军团定期对账时检查资格，有人可选才恢复比选。
    internal static void RefreshVacancyEligibility(Army army)
    {
        if (army?.data == null || !EmptyVacancies.TryGetValue(army.data, out EmptyVacancy empty) ||
            army.isRekt() || army.isLocked() || World.world?.armies?.isUnitsDirty() != false) return;
        City city = ArmyAffiliationService.ReadRegistryCity(army);
        if (!ValidArmyCity(army, city) || city != empty.Registry) return;
        Actor incumbent = army.getCaptain();
        foreach (Actor actor in army.units)
        {
            if (!LocalCandidate(actor, army, city, incumbent)) continue;
            InvalidateVacancy(army);
            return;
        }
    }

    internal static void Review(Army army) => ReviewCore(army, false);

    private static void ReviewCore(Army army, bool annual)
    {
        using (RuntimePerformance.Measure(annual ? "Yearly.Officers.ReviewArmy" : "Officers.ReviewArmy"))
            ReviewCoreMeasured(army, annual);
    }

    private static void ReviewCoreMeasured(Army army, bool annual)
    {
        if (!MilitaryAiCompat.CanChooseOfficers) return;
        if (army == null || army.data == null || army.isRekt() || army.isLocked()) return;
        City city = ArmyAffiliationService.ReadRegistryCity(army);
        Kingdom kingdom = ArmyAffiliationService.ReadKingdom(army);
        if (!ValidArmyCity(army, city) || kingdom == null) return;
        Actor incumbent = CurrentInArmy(army);
        bool guard = CapitalGuardService.IsArmy(army);
        int year = Date.getCurrentYear();
        bool replace = false;
        bool retire = false;
        if (incumbent != null)
        {
            EnsureSchedule(army);
            if (!annual || !LineageLedger.WorldReady || LineageLedger.ReadOnly) return;
            int since = guard ? -1 : LocalOfficeTerm.Observe(incumbent, city,
                LocalOfficeTerm.Appointment(army.data.past_captains, incumbent.data.id, year), year, army);
            army.data.get(DataS.military_review_year, out int due, -1);
            bool atWar = kingdom.hasEnemies();
            OfficeReview review = OfficeTermCore.Review(year, since, due, atWar);
            if (atWar)
            {
                RuntimePerformance.Count("Yearly.Officers.WarDeferred");
                return;
            }
            retire = OfficeRetirement.IsWilling(incumbent);
            if (!retire && review == OfficeReview.Wait) return;
            replace = retire || review == OfficeReview.Replace;
        }
        if (World.world?.armies?.isUnitsDirty() != false)
        {
            if (annual) PendingReviews.Enqueue((army, army.data, army.getID()));
            return;
        }
        bool transfer = annual && !guard && !kingdom.hasEnemies() && LineageLedger.WorldReady && !LineageLedger.ReadOnly;
        Actor next = transfer ? PickArmyCandidate(army, replace, allowTransfer: true) :
            incumbent == null ? ChooseVacancy(army) : CapitalGuardService.Choose(army, excludeIncumbent: retire);
        if (next == null && incumbent != null)
        {
            LogOfficerReview(army, city, guard, incumbent, next, "no-successor", replace);
            return;
        }
        if (next != army.getCaptain())
        {
            if (incumbent != null && (CurrentInArmy(army) != incumbent || kingdom.hasEnemies() ||
                army.isLocked() || World.world.armies.isUnitsDirty() || ArmyAffiliationService.ReadRegistryCity(army) != city))
            {
                LogOfficerReview(army, city, guard, incumbent, next, "conditions-changed", replace);
                return;
            }
            if (next != null && guard &&
                !CapitalGuardService.PrepareAppointment(army, next, relocateIncumbent: !retire)) return;
            if (next != null && !guard && next.army != army)
            {
                if (!transfer || !CanTransfer(next, city) || World.world.armies.isUnitsDirty() ||
                    CurrentInArmy(army) != incumbent || !CapitalGuardService.HasOfficerOpening(army, city))
                {
                    LogOfficerReview(army, city, guard, incumbent, next, "transfer-blocked", replace);
                    return;
                }
                CapitalGuardService.TransferOfficer(next, army, city);
            }
            army.setCaptain(next, false);
            if (next != null && CurrentInArmy(army) != next)
            {
                LogOfficerReview(army, city, guard, incumbent, next, "appointment-blocked", replace, "captain-unconfirmed");
                return;
            }
            if (retire) LineageLedger.RecordOfficeRetirement(incumbent.data.id, true, kingdom.data.id,
                army.data.id, next.data.id, year);
            else if (!guard && incumbent != null) LocalOfficeTerm.Release(incumbent, city, year);
            EnsureSchedule(army);
            if (annual) RuntimePerformance.Count("Yearly.Officers.ActualHandoffs");
            LogOfficerReview(army, city, guard, incumbent, next, "handoff", replace);
        }
        else if (incumbent != null)
        {
            SetSchedule(army, incumbent.data.id, Date.getCurrentYear());
            LogOfficerReview(army, city, guard, incumbent, next, "renewed", replace);
        }
    }

    internal static void LogOfficerReview(Army army, City city, bool guard, Actor incumbent, Actor pick,
        string outcome, bool replace, string blockedReason = null)
    {
#if !LEDGER_SIM
#if !CN_SHARE
        if (!RuntimeAuditBridge.ObserveEstates) return;
        RuntimeAuditBridge.QueueEstate("officers", new
        {
            stage = "review", path = guard ? "guard" : incumbent == null ? "vacancy" : "annual",
            cityId = city.data.id, armyId = army.data.id, kingdomId = city.kingdom.data.id,
            incumbentId = incumbent?.data?.id, pick = pick?.data?.id,
            actualCaptainId = CurrentInArmy(army)?.data?.id, outcome, blockedReason, excludeIncumbent = replace
        });
#endif
#endif
    }

    internal static void ResetReviews() => PendingReviews.Clear();

    internal static void ResumeReviews()
    {
        while (PendingReviews.Count > 0 && World.world?.armies?.isUnitsDirty() == false)
        {
            var request = PendingReviews.Dequeue();
            if (ReferenceEquals(request.Army.data, request.Data) && request.Data.id == request.Id)
                ReviewSafely(request.Army);
        }
    }

    /// <summary>真实任命重启十年；读档绑定只补缺，不制造新任期。</summary>
    internal static void OnCaptainSet(Army army, bool fromLoad)
    {
        if (army == null || army.data == null) return;
        CapitalGuardService.ClearBlockedAppointment(army);
        CapitalGuardService.FinishTransfer(army, fromLoad);
        if (fromLoad || army.getCaptain() != null) InvalidateVacancy(army);
        if (fromLoad) { FallenCaptains.Remove(army.data); EnsureSchedule(army); return; }
        Actor captain = army.getCaptain();
        if (captain == null || captain.data == null || !captain.isAlive())
        {
            army.data.set(DataS.military_review_actor, -1L);
            army.data.set(DataS.military_review_year, -1);
            return;
        }
        FallenCaptains.Remove(army.data);
        SetSchedule(army, captain.data.id, Date.getCurrentYear());
#if !LEDGER_SIM
#if !CN_SHARE
        if (RuntimeAuditBridge.ObserveEstates)
        {
            City city = ArmyAffiliationService.ReadRegistryCity(army);
            RuntimeAuditBridge.QueueEstate("officers", new
            {
                stage = "appointment", cityId = city?.data?.id ?? captain.city?.data?.id, armyId = army.data.id,
                kingdomId = captain.kingdom?.data?.id, actualCaptainId = captain.data.id,
                officeValidated = city != null && CurrentInArmy(army) == captain
            });
        }
#endif
#endif
    }

    internal static void EnsureSchedule(Army army)
    {
        if (army == null || army.data == null) return;
        Actor captain = army.getCaptain();
        if (captain == null || captain.data == null || !captain.isAlive()) return;
        army.data.get(DataS.military_review_actor, out long scheduled, -1L);
        army.data.get(DataS.military_review_year, out int due, -1);
        if (scheduled == captain.data.id && due > 0) return;

        int start = LocalOfficeTerm.Appointment(army.data.past_captains, captain.data.id, Date.getCurrentYear());
        SetSchedule(army, captain.data.id, start);
    }

    private static void SetSchedule(Army army, long actorId, int start)
    {
        army.data.set(DataS.military_review_actor, actorId);
        army.data.set(DataS.military_review_year, OfficeTermCore.Next(start));
    }

    internal static void ReviewAll()
    {
        ResetReviews();
        if (World.world == null || World.world.armies == null) return;
        List<Army> armies = World.world.armies.list;
        for (int index = 0; index < armies.Count; index++) ReviewSafely(armies[index]);
    }

    private static void ReviewSafely(Army army)
    {
        try { ReviewCore(army, annual: true); }
        catch (Exception e) { ModClass.LogWarning("都尉考课巡检失败：" + e.Message); }
    }

    internal static Actor Current(City city)
    {
        if (!ValidCity(city)) return null;
        Army army = city.army;
        if (army == null || army.data == null || army.isRekt() || army.getCity() != city) return null;
        return CurrentInArmy(army);
    }

    internal static Actor CurrentInArmy(Army army)
    {
        Kingdom kingdom = ArmyAffiliationService.ReadRegistryCity(army)?.kingdom;
        if (kingdom == null) return null;
        Actor actor = army.getCaptain();
        return Eligible(actor, kingdom) && actor.army == army ? actor : null;
    }

    internal static bool IsCurrent(Actor actor)
    {
        if (actor == null || actor.data == null || actor.army == null) return false;
        return CurrentInArmy(actor.army) == actor;
    }

    private static bool ValidCity(City city)
    {
        return city != null && city.data != null && !city.isRekt() && city.kingdom != null &&
               city.kingdom.data != null && !city.kingdom.isRekt();
    }

    private static bool ValidArmyCity(Army army, City city) =>
        army?.data != null && !army.isRekt() && ValidCity(city) &&
        ArmyAffiliationService.ReadKingdom(army) == city.kingdom;
}
