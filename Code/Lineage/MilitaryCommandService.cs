using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Chinese_Name.constants;
using Chinese_Name.debug;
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
        internal BaseStats GuardSource;
        internal bool Observing;
        internal bool Ready;
        internal int AppliedTier;
        internal int VeteranTier;
        internal SovereignSnapshot Sovereign;
        internal float PeaceSpeed;
        internal bool HasPeaceSpeed;
        internal float SpeedBase;
        internal float SpeedMultiplier;
        internal float HealthMultiplier;
        internal float DamageMultiplier;
        internal float AttackSpeedMultiplier;
        internal float GuardArmor;
        internal float CleanArmor;
        internal float CleanAttackSpeed;
        internal float Health;
        internal float Damage;
    }

    private sealed class ActorState
    {
        internal bool Valid;
        internal ActorSnapshot Published;
        internal readonly BaseStatsContainer Health = new BaseStatsContainer { id = "health" };
        internal BaseStatsContainer PeaceSpeed;
        internal readonly BaseStatsContainer Damage = new BaseStatsContainer { id = "damage" };
        internal readonly BaseStatsContainer Armor = new BaseStatsContainer { id = "armor" };
        internal readonly BaseStatsContainer AttackSpeed = new BaseStatsContainer { id = "attack_speed" };
    }

    private sealed class ActorSnapshot
    {
        internal readonly ActorData Data;
        internal readonly long Id;
        internal readonly float Health;
        internal readonly float Damage;
        internal readonly float Armor;
        internal readonly float AttackSpeed;
        internal readonly int CommandTier;
        internal readonly int AppliedTier;
        internal readonly int VeteranTier;
        internal readonly int WarfareTier;
        internal readonly int WorldEpoch;
        internal readonly SovereignSnapshot Sovereign;
        internal readonly float MovementFactor;
        internal readonly float SpeedBase;
        internal readonly float SpeedMultiplier;
        internal ActorSnapshot(Actor actor, StatsFrame frame)
        {
            Data = actor.data;
            Id = actor.data.id;
            Health = frame.Health;
            Damage = frame.Damage;
            Armor = frame.CleanArmor;
            AttackSpeed = frame.CleanAttackSpeed;
            CommandTier = frame.Observing
                ? MilitaryCommandCore.GetTier(actor.stats["warfare"], actor.hasTrait(TraitIds.HEGEMON)) : 0;
            AppliedTier = frame.AppliedTier;
            VeteranTier = frame.VeteranTier;
            WarfareTier = MilitaryCommandCore.GetWarfareTier(actor.stats["warfare"]);
            WorldEpoch = Volatile.Read(ref _worldEpoch);
            Sovereign = frame.Sovereign;
            MovementFactor = frame.PeaceSpeed > 0f ? frame.PeaceSpeed / actor.stats["speed"] : 1f;
            SpeedBase = frame.SpeedBase;
            SpeedMultiplier = frame.SpeedMultiplier;
        }
    }

    private sealed class SovereignState { internal SovereignSnapshot Published; }

    internal sealed class SovereignSnapshot
    {
        internal readonly Kingdom Kingdom;
        internal readonly KingdomData KingdomData;
        internal readonly Actor Ruler;
        internal readonly ActorData RulerData;
        internal readonly int Tier;
        internal readonly int WorldEpoch;

        internal SovereignSnapshot(Kingdom kingdom, Actor ruler, int tier)
        {
            Kingdom = kingdom;
            KingdomData = kingdom.data;
            Ruler = ruler;
            RulerData = ruler?.data;
            Tier = tier;
            WorldEpoch = Volatile.Read(ref _worldEpoch);
        }

        internal bool IsCurrent(Kingdom kingdom) =>
            WorldEpoch == Volatile.Read(ref _worldEpoch) && Kingdom == kingdom &&
            KingdomData == kingdom.data && Ruler == GetCurrentRuler(kingdom) && RulerData == Ruler?.data;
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
        internal readonly int WorldEpoch;
        internal ArmySnapshot(Army army, City city, Actor captain, int tier)
        {
            Data = army.data; Id = Data.id;
            Captain = captain; CaptainData = captain == null ? null : captain.data;
            CaptainId = CaptainData == null ? -1L : CaptainData.id;
            City = city; CityData = city == null ? null : city.data;
            Kingdom = city?.kingdom;
            KingdomData = Kingdom == null ? null : Kingdom.data;
            Tier = tier;
            WorldEpoch = Volatile.Read(ref _worldEpoch);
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

    private readonly struct KingdomRequest
    {
        internal readonly object WorldReference;
        internal readonly Kingdom Kingdom;
        internal readonly KingdomData Data;
        internal readonly int Epoch;

        internal KingdomRequest(Kingdom kingdom)
        {
            WorldReference = World.world;
            Kingdom = kingdom;
            Data = kingdom.data;
            Epoch = Volatile.Read(ref _worldEpoch);
        }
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
    private static readonly ConditionalWeakTable<Kingdom, SovereignState> Sovereigns =
        new ConditionalWeakTable<Kingdom, SovereignState>();
    private static readonly ConcurrentQueue<KingdomRequest> PendingKingdoms = new ConcurrentQueue<KingdomRequest>();
    private static int _worldEpoch;
    [ThreadStatic] private static StatsFrame _frame;
    internal static event Action<Actor> AppliedTierChanged;

    internal static void NotifyAppliedTierChanged(Actor actor) => AppliedTierChanged?.Invoke(actor);

    internal static int GetAppliedTier(Actor actor)
    {
        GetDisplayedTiers(actor, out int commandTier, out _);
        return commandTier;
    }

    internal static void GetDisplayedTiers(Actor actor, out int commandTier, out int sovereignTier)
    {
        commandTier = sovereignTier = 0;
        if (actor == null || actor.data == null || !actor.isAlive() || actor.isRekt() ||
            !Actors.TryGetValue(actor, out ActorState state)) return;
        ActorSnapshot snapshot = Volatile.Read(ref state.Published);
        if (snapshot == null || snapshot.WorldEpoch != Volatile.Read(ref _worldEpoch) ||
            !ReferenceEquals(snapshot.Data, actor.data) || snapshot.Id != actor.data.id) return;
        commandTier = snapshot.AppliedTier;
        if (IsSovereignCurrent(actor, snapshot)) sovereignTier = snapshot.Sovereign?.Tier ?? 0;
    }

    private static bool TryGetCleanSnapshot(Actor actor, out ActorSnapshot snapshot)
    {
        snapshot = null;
        if (actor?.data == null || !actor.isAlive() || actor.isRekt() || actor.isStatsDirty() ||
            !Actors.TryGetValue(actor, out ActorState state) || !Volatile.Read(ref state.Valid)) return false;
        snapshot = Volatile.Read(ref state.Published);
        return snapshot != null && snapshot.WorldEpoch == Volatile.Read(ref _worldEpoch) &&
               ReferenceEquals(snapshot.Data, actor.data) && snapshot.Id == actor.data.id;
    }

    internal static bool TryGetAppliedVeteranTier(Actor actor, out int tier)
    {
        bool known = TryGetCleanSnapshot(actor, out ActorSnapshot snapshot);
        tier = known ? snapshot.VeteranTier : 0;
        return known;
    }

    internal static bool TryGetAppliedMilitaryTiers(Actor actor, out int armyTier, out int sovereignTier)
    {
        armyTier = sovereignTier = 0;
        if (!TryGetCleanSnapshot(actor, out ActorSnapshot snapshot) ||
            snapshot.AppliedTier != RecipientTier(actor) || !IsSovereignCurrent(actor, snapshot))
            return false;
        armyTier = snapshot.AppliedTier;
        sovereignTier = snapshot.Sovereign?.Tier ?? 0;
        return true;
    }

    internal static bool TryGetSovereignMovement(Actor actor, out bool inCombat, out float factor)
    {
        inCombat = actor != null && actor.isFighting();
        factor = 1f;
        if (!TryGetCleanSnapshot(actor, out ActorSnapshot snapshot) || !IsSovereignCurrent(actor, snapshot))
            return false;
        if (!inCombat) factor = snapshot.MovementFactor;
        return true;
    }

    // Capture the same finalized speed for every possible sovereign tier. Marching
    // keeps these inputs even if a member subsequently dies or leaves the army.
    internal static void AddPeaceSpeedSamples(Actor actor, double[] totals, BaseStatsContainer sample)
    {
        ActorSnapshot snapshot = null;
        if (Actors.TryGetValue(actor, out ActorState state)) snapshot = Volatile.Read(ref state.Published);
        bool hasInputs = snapshot != null && snapshot.Data == actor.data &&
            snapshot.WorldEpoch == Volatile.Read(ref _worldEpoch) && snapshot.SpeedBase > 0f;
        for (int tier = 0; tier < totals.Length; tier++)
        {
            sample.value = hasInputs
                ? PeaceSpeed(snapshot.SpeedBase, snapshot.SpeedMultiplier, tier)
                : actor.stats["speed"];
            sample.normalize();
            totals[tier] += sample.value;
        }
    }

    private static float PeaceSpeed(float speed, float multiplier, int tier) =>
        speed + speed * (multiplier + MilitaryCommandCore.GetSovereignMovement(tier));

    private static bool IsSovereignCurrent(Actor actor, ActorSnapshot snapshot)
    {
        SovereignSnapshot current = GetSovereignFor(actor);
        return ReferenceEquals(snapshot.Sovereign, current);
    }

    private static Actor GetCurrentRuler(Kingdom kingdom)
    {
        if (kingdom?.data == null || kingdom.isRekt() || !kingdom.isCiv()) return null;
        Actor ruler = kingdom.king;
        return ruler?.data != null && ruler.kingdom == kingdom && ruler.isAlive() && !ruler.isRekt()
            ? ruler : null;
    }

    private static City GetArmyCity(Army army) => ArmyAffiliationService.ReadRegistryCity(army);

    private static SovereignSnapshot GetSovereignFor(Actor actor)
    {
        if (!actor.isWarrior() || GetArmyCity(actor.army)?.kingdom != actor.kingdom) return null;
        return ReadSovereign(actor.kingdom);
    }

    internal static int GetArmySovereignTier(Army army) => ReadSovereign(GetArmyCity(army)?.kingdom)?.Tier ?? 0;

    private static SovereignSnapshot ReadSovereign(Kingdom kingdom)
    {
        if (kingdom == null || !Sovereigns.TryGetValue(kingdom, out SovereignState state)) return null;
        SovereignSnapshot snapshot = Volatile.Read(ref state.Published);
        return snapshot != null && snapshot.IsCurrent(kingdom) ? snapshot : null;
    }

    internal static StatsFrame Begin(Actor actor)
    {
        StatsFrame previous = _frame;
        bool rebuilding = actor.isStatsDirty();
        ActorTrait office = TraitCatalog.GetActor(TraitIds.MILITARY_OFFICER);
        ActorTrait guard = TraitCatalog.GetActor(TraitIds.CAPITAL_GUARD);
        _frame = new StatsFrame { Actor = actor, Data = actor.data,
            Id = actor.data == null ? -1L : actor.data.id, Stats = actor.stats,
            Observing = rebuilding && actor.isAlive() && actor.isWarrior(),
            OfficeSource = office != null && actor.hasTrait(TraitIds.MILITARY_OFFICER)
                ? office.base_stats : null,
            GuardSource = guard != null && actor.hasTrait(TraitIds.CAPITAL_GUARD)
                ? guard.base_stats : null };
        // 原版脏更新会先清标记；失败或死亡早退时不能沿用旧快照。
        if (rebuilding && Actors.TryGetValue(actor, out ActorState state))
            Volatile.Write(ref state.Valid, false);
        return previous;
    }

    internal static void ObserveSource(BaseStats target, BaseStats source, float multiplier)
    {
        if (!_frame.Observing || _frame.Ready || !ReferenceEquals(_frame.Stats, target)) return;
        if (ReferenceEquals(_frame.GuardSource, source))
        {
            BaseStatsContainer armor = source.getContainer("armor");
            if (armor != null) _frame.GuardArmor += armor.value * multiplier;
            return;
        }
        if (ReferenceEquals(_frame.OfficeSource, source)) return;
        // 原版 mergeStats 按来源逐项 float 加算；不从聚合值减身份，避免消去误差改变整数战力。
        // 两项原版 multiplier 资产不做 normalize；其它来源、装备折损倍率保留真实顺序。
        BaseStatsContainer health = source.getContainer("multiplier_health");
        BaseStatsContainer damage = source.getContainer("multiplier_damage");
        if (health != null) _frame.HealthMultiplier += health.value * multiplier;
        if (damage != null) _frame.DamageMultiplier += damage.value * multiplier;
        BaseStatsContainer attackSpeed = source.getContainer("multiplier_attack_speed");
        if (attackSpeed != null) _frame.AttackSpeedMultiplier += attackSpeed.value * multiplier;
    }

    internal static void Apply(BaseStats stats)
    {
        Actor actor = _frame.Actor;
        if (_frame.Ready || actor == null || !ReferenceEquals(_frame.Stats, stats) ||
            !ReferenceEquals(actor.data, _frame.Data) || actor.data == null ||
            actor.data.id != _frame.Id || !actor.isAlive()) return;

        _frame.Ready = true;
        _frame.Observing = actor.isWarrior();
        _frame.VeteranTier = LineageRules.VETERAN_ENABLED && LineageLedger.WorldReady
            ? LineageLedger.ReadVeteran(_frame.Id).Tier : 0;
        float veteranDamage = VeteranCore.DamageBonus(_frame.VeteranTier);
        if (_frame.Observing)
        {
            // 择将保留人物自己的历练，排除现任都尉身份与随军军令。
            float health = stats["health"];
            float damage = stats["damage"];
            _frame.Health = health + health * _frame.HealthMultiplier;
            _frame.Damage = damage + damage * (_frame.DamageMultiplier + veteranDamage);
            _frame.CleanAttackSpeed = stats["attack_speed"] * (1f + _frame.AttackSpeedMultiplier);
            _frame.CleanArmor = stats["armor"] - _frame.GuardArmor;
            _frame.AppliedTier = RecipientTier(actor);
            _frame.Sovereign = GetSovereignFor(actor);
        }
        MilitaryCommandBonus bonus = MilitaryCommandCore.GetBonus(_frame.AppliedTier);
        float damageBonus = bonus.Damage + veteranDamage;
        float speedBonus = bonus.Speed + VeteranCore.SpeedBonus(_frame.VeteranTier);
        if (damageBonus != 0f) stats["multiplier_damage"] += damageBonus;
        if (bonus.Health != 0f) stats["multiplier_health"] += bonus.Health;
        if (speedBonus != 0f) stats["multiplier_speed"] += speedBonus;
        int sovereignTier = _frame.Sovereign?.Tier ?? 0;
        int armorBonus = VeteranCore.ArmorBonus(_frame.VeteranTier) + MilitaryCommandCore.GetSovereignArmor(sovereignTier);
        _frame.CleanArmor += armorBonus;
        if (armorBonus != 0) stats["armor"] += armorBonus;

        _frame.SpeedBase = stats["speed"];
        _frame.SpeedMultiplier = stats["multiplier_speed"];
        if (MilitaryCommandCore.GetSovereignMovement(sovereignTier) != 0f)
        {
            // 原版先归一基值，再加算 multiplier_speed，最后归一成品。
            _frame.PeaceSpeed = PeaceSpeed(_frame.SpeedBase, _frame.SpeedMultiplier, sovereignTier);
            _frame.HasPeaceSpeed = true;
        }
    }

    internal static void Complete(Actor actor)
    {
        if (!_frame.Ready) return;
        if (!ReferenceEquals(_frame.Actor, actor) || actor.data == null ||
            !ReferenceEquals(_frame.Data, actor.data) || _frame.Id != actor.data.id || !actor.isAlive()) return;
        Kingdom kingdom = actor.kingdom;
        bool reigning = GetCurrentRuler(kingdom) == actor;
        if (!_frame.Observing && !reigning && _frame.VeteranTier == 0 && !Actors.TryGetValue(actor, out _)) return;
        ActorState state = Actors.GetValue(actor, key => new ActorState());
        if (_frame.Observing)
        {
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
            state.Armor.value = _frame.CleanArmor;
            state.AttackSpeed.value = _frame.CleanAttackSpeed;
            state.Armor.normalize();
            state.AttackSpeed.normalize();
            _frame.Health = state.Health.value;
            _frame.Damage = state.Damage.value;
            _frame.CleanArmor = state.Armor.value;
            _frame.CleanAttackSpeed = state.AttackSpeed.value;
        }
        if (_frame.HasPeaceSpeed)
        {
            if (state.PeaceSpeed == null) state.PeaceSpeed = new BaseStatsContainer { id = "speed" };
            state.PeaceSpeed.value = _frame.PeaceSpeed;
            state.PeaceSpeed.normalize();
            _frame.PeaceSpeed = state.PeaceSpeed.value;
        }
        ActorSnapshot previous = Volatile.Read(ref state.Published);
        ActorSnapshot published = new ActorSnapshot(actor, _frame);
        Volatile.Write(ref state.Published, published);
        Volatile.Write(ref state.Valid, true);
        if (reigning && (previous == null || previous.WorldEpoch != published.WorldEpoch ||
            previous.Data != published.Data || previous.Id != published.Id || previous.WarfareTier != published.WarfareTier))
            Invalidate(kingdom);
        if ((previous?.AppliedTier ?? 0) != published.AppliedTier || previous?.Sovereign != published.Sovereign)
            NotifyAppliedTierChanged(actor);
        // updateStats 是原版 Parallel job：工作线程只写本人快照、入队，不读他人属性或标脏他人。
        if (actor.army != null && actor.army.getCaptain() == actor &&
            (previous == null || previous.Data != actor.data || previous.Id != actor.data.id ||
             previous.CommandTier != published.CommandTier))
            Invalidate(actor.army);
        Invalidate(GetArmyCity(actor.army)?.kingdom);
    }

    internal static void End(StatsFrame previous) { _frame = previous; }

    internal static bool TryGetUnmodified(Actor actor, out float health, out float damage)
    {
        health = damage = 0f;
        if (actor == null || !actor.isWarrior() || !TryGetCleanSnapshot(actor, out ActorSnapshot snapshot))
            return false;
        health = snapshot.Health;
        damage = snapshot.Damage;
        return true;
    }

    internal static bool TryGetUnmodifiedCombat(Actor actor, out float health, out float damage,
        out float armor, out float attackSpeed)
    {
        health = damage = armor = attackSpeed = 0;
        if (!TryGetCleanSnapshot(actor, out ActorSnapshot snapshot) || !actor.isWarrior()) return false;
        health = snapshot.Health;
        damage = snapshot.Damage;
        armor = snapshot.Armor;
        attackSpeed = snapshot.AttackSpeed;
        return true;
    }

    /// <summary>
    /// 军团的军令档（= 都尉统军档）。返回 false 表示快照未发布或与当前军团/都尉/城/国不符；
    /// 此时档位「未知」，不能当成「没有军令」。
    /// </summary>
    internal static bool TryGetArmyCommandTier(Actor actor, out int tier)
    {
        tier = 0;
        if (actor == null || actor.data == null || !actor.isAlive() || actor.isRekt() ||
            !actor.isWarrior() || actor.army == null) return false;
        Army army = actor.army;
        if (!Armies.TryGetValue(army, out ArmyState state)) return false;
        ArmySnapshot snapshot = Volatile.Read(ref state.Published);
        if (snapshot == null || snapshot.WorldEpoch != Volatile.Read(ref _worldEpoch) ||
            army.data == null || !ReferenceEquals(snapshot.Data, army.data) || snapshot.Id != army.data.id ||
            snapshot.Captain == null || actor.kingdom != snapshot.Kingdom ||
            snapshot.KingdomData != actor.kingdom?.data || snapshot.City != GetArmyCity(army) ||
            snapshot.CityData != snapshot.City?.data || snapshot.City?.kingdom != snapshot.Kingdom) return false;
        // 仅读安全点发布的不可变军令，不读取另一并行线程正在重建的 captain.stats。
        tier = snapshot.Tier;
        return true;
    }

    internal static int RecipientTier(Actor actor) =>
        TryGetArmyCommandTier(actor, out int tier) ? tier : 0;

    internal static void Invalidate(Army army)
    {
        if (army != null && army.data != null) PendingArmies.Enqueue(new ArmyRequest(army));
    }

    internal static void Invalidate(Actor actor)
    {
        if (actor != null && actor.data != null) PendingActors.Enqueue(new ActorRequest(actor));
    }

    internal static void Invalidate(Kingdom kingdom)
    {
        if (kingdom?.data != null) PendingKingdoms.Enqueue(new KingdomRequest(kingdom));
    }

    internal static void ResetWorld()
    {
        MilitaryOfficerService.ResetReviews();
        Interlocked.Increment(ref _worldEpoch);
        while (PendingActors.TryDequeue(out _)) { }
        while (PendingArmies.TryDequeue(out _)) { }
        while (PendingKingdoms.TryDequeue(out _)) { }
    }

    internal static void RefreshAfterLoad()
    {
        if (World.world?.armies == null) return;
        HashSet<Kingdom> kingdoms = new HashSet<Kingdom>();
        foreach (Army army in World.world.armies.list)
        {
            Kingdom kingdom = GetArmyCity(army)?.kingdom;
            if (kingdom != null && kingdoms.Add(kingdom)) ReconcileSovereign(kingdom);
            if (!ReconcileArmy(army)) DirtyMembers(army);
        }
    }

    private static bool ReconcileSovereign(Kingdom kingdom)
    {
        if (kingdom?.data == null) return false;
        Actor ruler = GetCurrentRuler(kingdom);
        int tier = 0;
        if (ruler != null)
        {
            if (!TryGetCleanSnapshot(ruler, out ActorSnapshot actorSnapshot))
            {
                ruler.setStatsDirty();
                MilitaryOfficerService.RefreshStats(ruler);
            }
            if (!TryGetCleanSnapshot(ruler, out actorSnapshot)) return false;
            tier = actorSnapshot.WarfareTier;
        }

        SovereignState state = Sovereigns.GetValue(kingdom, key => new SovereignState());
        SovereignSnapshot previous = Volatile.Read(ref state.Published);
        if (previous != null && previous.IsCurrent(kingdom) && previous.Tier == tier) return false;
        Volatile.Write(ref state.Published, new SovereignSnapshot(kingdom, ruler, tier));
        return true;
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
        MilitaryOfficerService.InvalidateVacancy(actor.army);
        Invalidate(actor);
        Invalidate(previous);
        Invalidate(actor.army);
    }

    internal static void Reconcile(Army army) => ReconcileArmy(army);

    private static bool ReconcileArmy(Army army)
    {
        if (army == null || army.data == null) return false;
        ArmyState state = Armies.GetValue(army, key => new ArmyState());
        City city = GetArmyCity(army);
        Actor captain = MilitaryOfficerService.CurrentInArmy(army);
        Kingdom kingdom = city?.kingdom;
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
            tier = Volatile.Read(ref actorState.Published).CommandTier;
        }
        ActorData captainData = captain == null ? null : captain.data;
        long captainId = captainData == null ? -1L : captainData.id;
        CityData cityData = city == null ? null : city.data;
        KingdomData kingdomData = kingdom == null ? null : kingdom.data;
        ArmySnapshot previous = Volatile.Read(ref state.Published);
        if (previous != null && previous.WorldEpoch == Volatile.Read(ref _worldEpoch) &&
            ReferenceEquals(previous.Data, army.data) && previous.Id == army.data.id &&
            ReferenceEquals(previous.Captain, captain) && ReferenceEquals(previous.CaptainData, captainData) &&
            previous.CaptainId == captainId && ReferenceEquals(previous.City, city) &&
            ReferenceEquals(previous.CityData, cityData) && ReferenceEquals(previous.Kingdom, kingdom) &&
            ReferenceEquals(previous.KingdomData, kingdomData) && previous.Tier == tier) return false;
        Volatile.Write(ref state.Published, new ArmySnapshot(army, city, captain, tier));
        DirtyMembers(army);
        return true;
    }

    /// <summary>MapBox 等待 Actor Parallel jobs 结束后调用 ArmyManager.update，此处才可写其它人物。</summary>
    internal static void Flush()
    {
        MilitaryOfficerService.ResumeReviews();
        if (PendingActors.IsEmpty && PendingArmies.IsEmpty && PendingKingdoms.IsEmpty) return;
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
        HashSet<Kingdom> changedKingdoms = new HashSet<Kingdom>();
        while (PendingKingdoms.TryDequeue(out KingdomRequest request))
        {
            if (ReferenceEquals(request.WorldReference, World.world) && request.Epoch == Volatile.Read(ref _worldEpoch) &&
                ReferenceEquals(request.Kingdom.data, request.Data))
                changedKingdoms.Add(request.Kingdom);
        }

        changedKingdoms.RemoveWhere(kingdom =>
        {
            try { return !ReconcileSovereign(kingdom); }
            catch (Exception e)
            {
                ModClass.LogWarning("全国统帅增益变更失败：" + e.Message);
                return true;
            }
        });

        foreach (Army army in changed)
        {
            try
            {
                MilitaryOfficerService.RepairVacancy(army);
                if (ReconcileArmy(army)) continue;
            }
            catch (Exception e) { ModClass.LogWarning("统军增益变更失败：" + e.Message); }
            if (changedKingdoms.Contains(GetArmyCity(army)?.kingdom)) DirtyMembers(army);
        }

        if (changedKingdoms.Count == 0 || World.world?.armies == null) return;
        foreach (Army army in World.world.armies.list)
            if (!changed.Contains(army) && changedKingdoms.Contains(GetArmyCity(army)?.kingdom))
                DirtyMembers(army);
    }

    internal static void ReconcileAll()
    {
        if (World.world == null || World.world.armies == null) return;
        HashSet<Kingdom> changedKingdoms = new HashSet<Kingdom>();
        HashSet<Kingdom> checkedKingdoms = new HashSet<Kingdom>();
        List<Army> armies = World.world.armies.list;
        for (int i = 0; i < armies.Count; i++)
        {
            try
            {
                Army army = armies[i];
                Kingdom kingdom = GetArmyCity(army)?.kingdom;
                if (kingdom != null && checkedKingdoms.Add(kingdom) && ReconcileSovereign(kingdom))
                    changedKingdoms.Add(kingdom);
                MilitaryOfficerService.RefreshVacancyEligibility(army);
                MilitaryOfficerService.RepairVacancy(army);
                if (!ReconcileArmy(army) && changedKingdoms.Contains(kingdom)) DirtyMembers(army);
            }
            catch (Exception e) { ModClass.LogWarning("统军增益对账失败：" + e.Message); }
        }
    }
}
