using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Chinese_Name.constants;
using Chinese_Name.traits;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

/// <summary>
/// 宪法 2.11.7–8：军令作为属性来源参加原版结算；不写永久属性、不摘授生命状态。
/// 每次重建按真实来源顺序旁算两项无身份、无军令输入，择将不触碰人物的实际生命。
/// </summary>
internal static class MilitaryCommandService
{
    internal struct StatsFrame
    {
        internal Actor Actor;
        internal ActorData Data;
        internal long Id;
        internal BaseStats Stats;
        internal BaseStats OfficeSource;
        internal bool Observing;
        internal bool Ready;
        internal float HealthMultiplier;
        internal float DamageMultiplier;
        internal float Health;
        internal float Damage;
    }

    private sealed class ActorState
    {
        internal bool Valid;
        internal ActorSnapshot Published;
        internal readonly BaseStatsContainer Health = new BaseStatsContainer { id = "health" };
        internal readonly BaseStatsContainer Damage = new BaseStatsContainer { id = "damage" };
    }

    private sealed class ActorSnapshot
    {
        internal readonly ActorData Data;
        internal readonly long Id;
        internal readonly float Health;
        internal readonly float Damage;
        internal readonly float Warfare;
        internal ActorSnapshot(Actor actor, float health, float damage)
        {
            Data = actor.data;
            Id = actor.data.id;
            Health = health;
            Damage = damage;
            Warfare = actor.stats["warfare"];
        }
    }

    private sealed class ArmyState { internal ArmySnapshot Published; }

    private sealed class ArmySnapshot
    {
        internal readonly ArmyData Data;
        internal readonly long Id;
        internal readonly Actor Captain;
        internal readonly ActorData CaptainData;
        internal readonly long CaptainId;
        internal readonly City City;
        internal readonly CityData CityData;
        internal readonly Kingdom Kingdom;
        internal readonly KingdomData KingdomData;
        internal readonly int Tier;
        internal ArmySnapshot(Army army, City city, Actor captain, int tier)
        {
            Data = army.data; Id = Data.id;
            Captain = captain; CaptainData = captain == null ? null : captain.data;
            CaptainId = CaptainData == null ? -1L : CaptainData.id;
            City = city; CityData = city == null ? null : city.data;
            Kingdom = captain == null ? null : captain.kingdom;
            KingdomData = Kingdom == null ? null : Kingdom.data;
            Tier = tier;
        }
    }

    private readonly struct ArmyRequest
    {
        internal readonly object WorldReference;
        internal readonly Army Army;
        internal readonly ArmyData Data;
        internal readonly long Id;
        internal ArmyRequest(Army army) { WorldReference = World.world; Army = army; Data = army.data; Id = Data.id; }
    }

    private readonly struct ActorRequest
    {
        internal readonly object WorldReference;
        internal readonly Actor Actor;
        internal readonly ActorData Data;
        internal readonly long Id;
        internal ActorRequest(Actor actor) { WorldReference = World.world; Actor = actor; Data = actor.data; Id = Data.id; }
    }

    private static readonly ConditionalWeakTable<Actor, ActorState> Actors =
        new ConditionalWeakTable<Actor, ActorState>();
    private static readonly ConditionalWeakTable<Army, ArmyState> Armies =
        new ConditionalWeakTable<Army, ArmyState>();
    private static readonly ConcurrentQueue<ArmyRequest> PendingArmies = new ConcurrentQueue<ArmyRequest>();
    private static readonly ConcurrentQueue<ActorRequest> PendingActors = new ConcurrentQueue<ActorRequest>();
    [ThreadStatic] private static StatsFrame _frame;

    internal static StatsFrame Begin(Actor actor)
    {
        StatsFrame previous = _frame;
        ActorTrait office = TraitCatalog.GetActor(TraitIds.MILITARY_OFFICER);
        _frame = new StatsFrame { Actor = actor, Data = actor.data,
            Id = actor.data == null ? -1L : actor.data.id, Stats = actor.stats,
            Observing = actor.isStatsDirty() && actor.isAlive() && actor.isWarrior(),
            OfficeSource = office != null && actor.hasTrait(TraitIds.MILITARY_OFFICER)
                ? office.base_stats : null };
        // 原版脏更新会先清标记；失败或死亡早退时不能沿用旧快照。
        if (actor.isStatsDirty() && Actors.TryGetValue(actor, out ActorState state))
            Volatile.Write(ref state.Valid, false);
        return previous;
    }

    internal static void ObserveSource(BaseStats target, BaseStats source, float multiplier)
    {
        if (!_frame.Observing || _frame.Ready || !ReferenceEquals(_frame.Stats, target) ||
            ReferenceEquals(_frame.OfficeSource, source)) return;
        // 原版 mergeStats 按来源逐项 float 加算；不从聚合值减身份，避免消去误差改变整数战力。
        // 两项原版 multiplier 资产不做 normalize；其它来源、装备折损倍率保留真实顺序。
        BaseStatsContainer health = source.getContainer("multiplier_health");
        BaseStatsContainer damage = source.getContainer("multiplier_damage");
        if (health != null) _frame.HealthMultiplier += health.value * multiplier;
        if (damage != null) _frame.DamageMultiplier += damage.value * multiplier;
    }

    internal static void Apply(BaseStats stats)
    {
        Actor actor = _frame.Actor;
        if (_frame.Ready || actor == null || !ReferenceEquals(_frame.Stats, stats) ||
            !ReferenceEquals(actor.data, _frame.Data) || actor.data == null ||
            actor.data.id != _frame.Id || !actor.isAlive() || !actor.isWarrior()) return;

        // 真实 stats 保留身份倍率；只有择将旁路排除身份，并在军令注入前抓取。
        float health = stats["health"];
        float damage = stats["damage"];
        _frame.Health = health + health * _frame.HealthMultiplier;
        _frame.Damage = damage + damage * _frame.DamageMultiplier;
        _frame.Ready = true;

        int tier = RecipientTier(actor);
        MilitaryCommandBonus bonus = MilitaryCommandCore.GetBonus(tier);
        if (bonus.Damage != 0f) stats["multiplier_damage"] += bonus.Damage;
        if (bonus.Health != 0f) stats["multiplier_health"] += bonus.Health;
        if (bonus.Speed != 0f) stats["multiplier_speed"] += bonus.Speed;
    }

    internal static void Complete(Actor actor)
    {
        if (!_frame.Ready || !ReferenceEquals(_frame.Actor, actor) || actor.data == null ||
            !ReferenceEquals(_frame.Data, actor.data) || _frame.Id != actor.data.id ||
            !actor.isAlive() || !actor.isWarrior()) return;
        ActorState state = Actors.GetValue(actor, key => new ActorState());
        state.Health.value = _frame.Health;
        state.Damage.value = _frame.Damage + actor.stats["warfare"] / 5f;
        if (actor.isBaby())
        {
            state.Health.value *= 0.5f;
            state.Damage.value *= 0.5f;
        }
        // 使用原版资产的规范边界，不复制或猜测上下限。
        state.Health.normalize();
        state.Damage.normalize();
        ActorSnapshot previous = Volatile.Read(ref state.Published);
        ActorSnapshot published = new ActorSnapshot(actor, state.Health.value, state.Damage.value);
        Volatile.Write(ref state.Published, published);
        Volatile.Write(ref state.Valid, true);
        // updateStats 是原版 Parallel job：工作线程只写本人快照、入队，不读他人属性或标脏他人。
        if (actor.army != null && actor.army.getCaptain() == actor &&
            (previous == null || previous.Data != actor.data || previous.Id != actor.data.id ||
             MilitaryCommandCore.GetTier(previous.Warfare) != MilitaryCommandCore.GetTier(published.Warfare)))
            Invalidate(actor.army);
    }

    internal static void End(StatsFrame previous) { _frame = previous; }

    internal static bool TryGetUnmodified(Actor actor, out float health, out float damage)
    {
        health = damage = 0f;
        if (actor == null || actor.data == null || actor.isStatsDirty() ||
            !Actors.TryGetValue(actor, out ActorState state) || !Volatile.Read(ref state.Valid)) return false;
        ActorSnapshot snapshot = Volatile.Read(ref state.Published);
        if (snapshot == null || !ReferenceEquals(snapshot.Data, actor.data) || snapshot.Id != actor.data.id) return false;
        health = snapshot.Health;
        damage = snapshot.Damage;
        return true;
    }

    internal static int RecipientTier(Actor actor)
    {
        if (actor == null || actor.data == null || !actor.isAlive() || actor.isRekt() ||
            !actor.isWarrior() || actor.army == null) return 0;
        Army army = actor.army;
        if (!Armies.TryGetValue(army, out ArmyState state)) return 0;
        ArmySnapshot snapshot = Volatile.Read(ref state.Published);
        if (snapshot == null || !ReferenceEquals(snapshot.Data, army.data) || snapshot.Id != army.data.id ||
            snapshot.Captain == null || actor.kingdom != snapshot.Kingdom) return 0;
        // 仅读安全点发布的不可变军令，不读取另一并行线程正在重建的 captain.stats。
        return snapshot.Tier;
    }

    internal static void Invalidate(Army army)
    {
        if (army != null && army.data != null) PendingArmies.Enqueue(new ArmyRequest(army));
    }

    internal static void Invalidate(Actor actor)
    {
        if (actor != null && actor.data != null) PendingActors.Enqueue(new ActorRequest(actor));
    }

    private static void DirtyMembers(Army army)
    {
        if (army == null || army.data == null || army.isRekt()) return;
        Actor captain = army.getCaptain();
        bool captainDirtied = false;
        List<Actor> units = army.units;
        for (int i = 0; i < units.Count; i++)
        {
            Actor actor = units[i];
            if (actor != null && actor.data != null && actor.army == army && actor.isAlive())
            {
                actor.setStatsDirty();
                if (actor == captain) captainDirtied = true;
            }
        }
        // 原版成员缓存可能尚未包含新任；都尉也分享本军军令，跨档时同样须重算。
        if (!captainDirtied && captain != null && captain.data != null &&
            captain.army == army && captain.isAlive()) captain.setStatsDirty();
    }

    internal static void MembershipChanged(Actor actor, Army previous)
    {
        if (actor == null || actor.data == null) return;
        Invalidate(actor);
        Invalidate(previous);
        Invalidate(actor.army);
    }

    internal static void Reconcile(Army army)
    {
        if (army == null || army.data == null) return;
        ArmyState state = Armies.GetValue(army, key => new ArmyState());
        City city = army.isRekt() ? null : army.getCity();
        Actor captain = MilitaryOfficerService.Current(city);
        Kingdom kingdom = captain == null ? null : captain.kingdom;
        // 只可从 ArmyManager.update 的串行安全点调用；必要时在此补建队长快照。
        int tier = 0;
        if (captain != null)
        {
            if (!TryGetUnmodified(captain, out _, out _))
            {
                captain.setStatsDirty();
                MilitaryOfficerService.RefreshStats(captain);
            }
            if (!Actors.TryGetValue(captain, out ActorState actorState) || !Volatile.Read(ref actorState.Valid))
                throw new InvalidOperationException("统军增益无有效队长属性快照");
            tier = MilitaryCommandCore.GetTier(Volatile.Read(ref actorState.Published).Warfare);
        }
        ActorData captainData = captain == null ? null : captain.data;
        long captainId = captainData == null ? -1L : captainData.id;
        CityData cityData = city == null ? null : city.data;
        KingdomData kingdomData = kingdom == null ? null : kingdom.data;
        ArmySnapshot previous = Volatile.Read(ref state.Published);
        if (previous != null && ReferenceEquals(previous.Data, army.data) && previous.Id == army.data.id &&
            ReferenceEquals(previous.Captain, captain) && ReferenceEquals(previous.CaptainData, captainData) &&
            previous.CaptainId == captainId && ReferenceEquals(previous.City, city) &&
            ReferenceEquals(previous.CityData, cityData) && ReferenceEquals(previous.Kingdom, kingdom) &&
            ReferenceEquals(previous.KingdomData, kingdomData) && previous.Tier == tier) return;
        Volatile.Write(ref state.Published, new ArmySnapshot(army, city, captain, tier));
        DirtyMembers(army);
    }

    /// <summary>MapBox 等待 Actor Parallel jobs 结束后调用 ArmyManager.update，此处才可写其它人物。</summary>
    internal static void Flush()
    {
        if (PendingActors.IsEmpty && PendingArmies.IsEmpty) return;
        while (PendingActors.TryDequeue(out ActorRequest request))
        {
            Actor actor = request.Actor;
            if (ReferenceEquals(request.WorldReference, World.world) && ReferenceEquals(actor.data, request.Data) &&
                actor.data.id == request.Id && actor.isAlive())
                actor.setStatsDirty();
        }
        HashSet<Army> changed = new HashSet<Army>();
        while (PendingArmies.TryDequeue(out ArmyRequest request))
            if (ReferenceEquals(request.WorldReference, World.world) &&
                ReferenceEquals(request.Army.data, request.Data) && request.Army.data.id == request.Id)
                changed.Add(request.Army);
        foreach (Army army in changed)
        {
            try { MilitaryOfficerService.RepairVacancy(army); Reconcile(army); }
            catch (Exception e) { ModClass.LogWarning("统军增益变更失败：" + e.Message); }
        }
    }

    internal static void ReconcileAll()
    {
        if (World.world == null || World.world.armies == null) return;
        List<Army> armies = World.world.armies.list;
        for (int i = 0; i < armies.Count; i++)
        {
            try { MilitaryOfficerService.RepairVacancy(armies[i]); Reconcile(armies[i]); }
            catch (Exception e) { ModClass.LogWarning("统军增益对账失败：" + e.Message); }
        }
    }
}
