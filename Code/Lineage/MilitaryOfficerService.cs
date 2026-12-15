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
    private static readonly Queue<(Army Army, ArmyData Data, long Id)> PendingReviews = new();

    private sealed class FallenCaptain
    {
        internal WorldTile Tile;
        internal Kingdom Kingdom;
        internal object World;
    }

    internal static Actor ChooseForCity(City city)
    {
        if (!ValidCity(city)) return null;
        Actor best = null;
        MilitaryOfficerCandidate bestScore = default;
        List<Actor> units = city.units;
        for (int i = 0; i < units.Count; i++)
        {
            Actor actor = units[i];
            if (!Eligible(actor, city.kingdom) || actor.city != city || IsRetired(actor) || LocalOfficeTerm.Avoids(actor, city)) continue;
            if (actor.army != null && actor.army != city.army) continue;
            Consider(actor, ref best, ref bestScore, MilitaryOfficerCore.None);
        }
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
        if (army?.data == null || World.world?.armies == null || World.world.armies.isUnitsDirty()) return null;
        City city = ArmyAffiliationService.ReadRegistryCity(army);
        if (!ValidArmyCity(army, city) || CurrentInArmy(army) != null) return null;
        if (CapitalGuardService.IsArmy(army)) return CapitalGuardService.Choose(army);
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
        return ChooseForArmy(army);
    }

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
        // 现任可能尚未出现在待更新的成员列表；真实归属有效时也参与比较。
        if (incumbentId > 0) Consider(incumbent, ref best, ref bestScore, incumbentId);
        List<Actor> units = army.units;
        for (int i = 0; i < units.Count; i++)
        {
            Actor actor = units[i];
            if (actor == incumbent || !Eligible(actor, kingdom) || actor.army != army ||
                IsRetired(actor) || LocalOfficeTerm.Avoids(actor, city)) continue;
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
            if (Consider(actor, ref best, ref bestScore, incumbentId, distance, bestDistance)) bestDistance = distance;
        }
        if (allowTransfer && CapitalGuardService.HasOfficerOpening(army, city))
        {
            foreach (Actor actor in kingdom.units)
            {
                if (actor?.data == null || actor.army == army || !LineageLedger.HasGeneralship(actor.data.id) ||
                    !CanTransfer(actor, city)) continue;
                Consider(actor, ref best, ref bestScore, incumbentId);
            }
        }
        return best;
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
        long incumbentId, long distance = 0, long bestDistance = 0)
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
        if (MilitaryOfficerCore.Compare(score, bestScore, incumbentId, distance, bestDistance) >= 0) return false;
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
        if (ValidArmyCity(army, city) && CurrentInArmy(army) == null) Review(army);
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
        if (next == null && incumbent != null) return;
        if (next != army.getCaptain())
        {
            if (incumbent != null && (CurrentInArmy(army) != incumbent || kingdom.hasEnemies() ||
                army.isLocked() || World.world.armies.isUnitsDirty() || ArmyAffiliationService.ReadRegistryCity(army) != city)) return;
            if (next != null && guard &&
                !CapitalGuardService.PrepareAppointment(army, next, relocateIncumbent: !retire)) return;
            if (next != null && !guard && next.army != army)
            {
                if (!transfer || !CanTransfer(next, city) || World.world.armies.isUnitsDirty() ||
                    CurrentInArmy(army) != incumbent || !CapitalGuardService.HasOfficerOpening(army, city)) return;
                CapitalGuardService.TransferOfficer(next, army, city);
            }
            army.setCaptain(next, false);
            if (next != null && CurrentInArmy(army) != next) return;
            if (retire) LineageLedger.RecordOfficeRetirement(incumbent.data.id, true, kingdom.data.id,
                army.data.id, next.data.id, year);
            else if (!guard && incumbent != null) LocalOfficeTerm.Release(incumbent, city, year);
            EnsureSchedule(army);
            if (annual) RuntimePerformance.Count("Yearly.Officers.ActualHandoffs");
        }
        else if (incumbent != null)
            SetSchedule(army, incumbent.data.id, Date.getCurrentYear());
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
