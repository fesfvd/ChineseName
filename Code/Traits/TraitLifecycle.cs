using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace Chinese_Name.traits;

/// <summary>
/// 特质的授予/摘除（分则 T2、T3、T6）。
///
/// 两层机制：
///   1. 事件即时同步：即位、合法宗子上任、城主任命/离任，各自把当事人对齐一次；
///   2. 年度全量对账：世界状态是唯一真相，事件漏了（旧档、读档、外部模组改人）
///      由 ReconcileAll 按「此刻该有谁」补齐或摘除（分则 T2.7）。
///
/// 全部幂等：有则不重授、无则不摘；先得者胜由 Actor.addTrait 的相反特质门保证，
/// 本文件不传 addTrait(t, true)（分则 T1.4）。
/// </summary>
internal static class TraitLifecycle
{
    // ── 出生禀性 ────────────────────────────────────────────────

    /// <summary>
    /// 出生后置掷骰（分则 T3.3）。挂 Actor.checkTraitMutationOnBirth 的 postfix：
    /// 那时 BabyMaker 已完成遗传（:250），先得者胜偏向已遗传的特质；
    /// 而原版那条随机路被亚种 mutation=0 闸死，不能指望 pot_traits_birth。
    /// </summary>
    internal static void RollBirthTraits(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return;
        if (pActor.isRekt() || !pActor.isAlive()) return;
        if (!pActor.isSapient()) return;
        if (!TraitCatalog.IsReady) return;

        // 稀有在前，互斥时先得者优先。
        TryRoll(pActor, TraitIds.HEGEMON, LineageRules.TRAIT_CHANCE_HEGEMON);
        TryRoll(pActor, TraitIds.MANDATE, LineageRules.TRAIT_CHANCE_MANDATE);
        TryRoll(pActor, TraitIds.SUN_FACE, LineageRules.TRAIT_CHANCE_SUN_FACE);
        TryRoll(pActor, TraitIds.PRODIGY, LineageRules.TRAIT_CHANCE_PRODIGY);
        TryRoll(pActor, TraitIds.PHOENIX, LineageRules.TRAIT_CHANCE_PHOENIX);
        TryRoll(pActor, TraitIds.SAINT, LineageRules.TRAIT_CHANCE_SAINT);
        TryRoll(pActor, TraitIds.FIERCE, LineageRules.TRAIT_CHANCE_FIERCE);
        TryRoll(pActor, TraitIds.SUSPICIOUS, LineageRules.TRAIT_CHANCE_SUSPICIOUS);
    }

    internal static bool ShouldSkipGrowUpStrategist(Actor pActor)
    {
        return !pActor.hasTrait(TraitIds.STRATEGIST) &&
            !Randy.randomChance(LineageRules.TRAIT_STRATEGIST_GROWUP_ACCEPTANCE);
    }

    private static void TryRoll(Actor pActor, string pId, float pPerMille)
    {
        if (pPerMille <= 0) return;
        if (pActor.hasTrait(pId)) return;
        if (!Randy.randomChance(pPerMille / 1000f)) return;
        Grant(pActor, pId);
    }

    // ── 身份：事件同步 ──────────────────────────────────────────

    /// <summary>君主：按本国帝制事实授国君或皇帝，临时法统不授（分则 T2.2/T2.9）。</summary>
    internal static void SyncKing(Kingdom pKingdom, Actor pKing)
    {
        if (!TraitCatalog.IsReady) return;
        if (pKingdom == null || pKingdom.data == null) return;
        if (pKing == null || pKing.data == null) return;
        if (PatriarchalSystem.IsProvisional(pKingdom)) return;

        // 先摘后授：Actor.addTrait 遇到相反特质是静默丢弃（不回退、不报错），
        // 反序会让新王在即位当年「国君、储君」两个身份都没有，要等次年对账才补上；
        // 人若在次年巡检前死去，账本里这一任的 sovereign 事实就再也补不回来（T2.3）。
        Revoke(pKing, TraitIds.HEIR);
        Revoke(pKing, TraitIds.CROWN_PRINCE);
        // 国君高于太守：同一个人只显示国君（T2.5，2026-11-15 用户裁决）。
        Revoke(pKing, TraitIds.GOVERNOR);
        bool imperial = IsImperial(pKingdom, out _);
        Revoke(pKing, imperial ? TraitIds.SOVEREIGN : TraitIds.EMPEROR);
        Grant(pKing, imperial ? TraitIds.EMPEROR : TraitIds.SOVEREIGN);

        List<Actor> units = pKingdom.units;
        for (int i = 0; i < units.Count; i++)
        {
            Actor actor = units[i];
            if (actor == null || actor == pKing) continue;
            Revoke(actor, TraitIds.SOVEREIGN);
            Revoke(actor, TraitIds.EMPEROR);
        }
    }

    internal static void SyncCapitalGuard(Actor actor)
    {
        CapitalGuardIdentity.Sync(actor);
    }

    internal static void SyncCapitalGuardMembers(Army army)
    {
        CapitalGuardIdentity.SyncMembers(army);
    }

    internal static void ReconcileKingdomHeir(Kingdom pKingdom)
    {
        if (!TraitCatalog.IsReady) return;
        PatriarchalSystem.TryPreviewKing(pKingdom, null, out Actor heir);
        bool imperial = IsImperial(pKingdom, out _);
        List<Actor> units = pKingdom.units;
        for (int i = 0; i < units.Count; i++)
        {
            Actor actor = units[i];
            if (actor == null || actor.kingdom != pKingdom || actor == heir) continue;
            Revoke(actor, TraitIds.HEIR);
            Revoke(actor, TraitIds.CROWN_PRINCE);
        }
        if (heir == null) return;
        Revoke(heir, imperial ? TraitIds.HEIR : TraitIds.CROWN_PRINCE);
        Grant(heir, imperial ? TraitIds.CROWN_PRINCE : TraitIds.HEIR);
    }

    private static bool IsImperial(Kingdom pKingdom, out CountryRecord pCountry)
    {
        return LineageLedger.TryGetCountry(pKingdom.getID(), out pCountry)
            && pCountry != null && pCountry.regime == ImperialClaimCore.RegimeEmpire;
    }

    /// <summary>
    /// 宗子：判据只看现在——clan.data.last_chief_id == this.id（分则 T2.4）。
    /// 摄理不写 last_chief_id，所以摄理者天然不授；同人转正后再授。
    /// </summary>
    internal static void SyncChief(Clan pClan, Actor pChief)
    {
        if (!TraitCatalog.IsReady) return;
        if (pClan == null || pClan.data == null) return;
        if (pChief == null || pChief.data == null) return;

        pClan.data.get(DataS.last_chief_id, out long chief_id, -1L);
        if (chief_id != pChief.data.id)
        {
            Revoke(pChief, TraitIds.CLAN_HEAD);
            return;
        }

        Grant(pChief, TraitIds.CLAN_HEAD);

        List<Actor> units = pClan.units;
        for (int i = 0; i < units.Count; i++)
        {
            Actor actor = units[i];
            if (actor == null || actor == pChief) continue;
            Revoke(actor, TraitIds.CLAN_HEAD);
        }
    }

    /// <summary>
    /// 太守：随城主人选走（分则 T2.5）。pPrevious 可为 null（任命时不知道前任）。
    /// 现任一律读 <c>City.leader</c>，不读调用方传进来的参数：setLeader 有两个提前 return，
    /// 读档路径 loadLeader 传的名额未必就是最终生效的那一个。
    /// </summary>
    internal static void SyncGovernor(City pCity, Actor pPrevious)
    {
        if (!TraitCatalog.IsReady) return;
        if (pCity == null || pCity.data == null) return;

        Actor now = pCity.leader;
        if (now != null && now.data != null)
        {
            // 国君兼城主时只留国君（T2.5）：太守标记顺手摘掉，别让两份身份同时挂着。
            if (IsReigningKing(now)) Revoke(now, TraitIds.GOVERNOR);
            else Grant(now, TraitIds.GOVERNOR);
        }
        if (pPrevious != null && pPrevious != now) Revoke(pPrevious, TraitIds.GOVERNOR);

        // 兜底：同城其他持有者（旧档里换任没走事件的情况）。城内在册人数有限，事件期扫描可接受。
        List<Actor> units = pCity.units;
        for (int i = 0; i < units.Count; i++)
        {
            Actor actor = units[i];
            if (actor == null || actor == now) continue;
            Revoke(actor, TraitIds.GOVERNOR);
        }
    }

    // ── 身份：年度全量对账 ──────────────────────────────────────

    /// <summary>
    /// 年度对账（分则 T2.7）：先算「此刻该有谁」，再逐个活人对齐。
    /// 事实源全是现成状态（kingdom.king / last_chief_id / city.leader / 内核预览），不另存。
    /// </summary>
    internal static void ReconcileAll()
    {
        // 性能采样：临时诊断，见 Code/Diagnostics/YearlyPerfDump.cs。
        long setup = YearlyPerfDump.Stamp();
        bool ready;
        using (RuntimePerformance.Measure("Yearly.Traits.Setup"))
        {
            TraitCatalog.Ensure();
            ready = TraitCatalog.IsReady;
            if (ready) TraitCatalog.ValidateOnce();
        }
        YearlyPerfDump.Mark(YearlyPerfDump.SegSetup, setup);
        if (!ready) return;

        HashSet<long> sovereigns = new HashSet<long>();
        HashSet<long> heirs = new HashSet<long>();
        HashSet<long> chiefs = new HashSet<long>();
        HashSet<long> governors = new HashSet<long>();
        // 帝制身份（宪法 5.8）：与国君/储君同源，只是称号不同；帝号在账本，后妃看配偶。
        HashSet<long> emperors = new HashSet<long>();
        HashSet<long> empresses = new HashSet<long>();
        HashSet<long> crown_princes = new HashSet<long>();
        HashSet<long> usurpers = new HashSet<long>();
        HashSet<long> lost_mandates = new HashSet<long>();

        long collect = YearlyPerfDump.Stamp();
        using (RuntimePerformance.Measure("Yearly.Traits.IdentityCollect"))
        {
            List<Kingdom> kingdoms = World.world.kingdoms.list;
            for (int i = 0; i < kingdoms.Count; i++)
            {
                Kingdom kingdom = kingdoms[i];
                if (kingdom == null || kingdom.data == null || kingdom.isRekt()) continue;
                if (!kingdom.hasKing() || kingdom.king == null || kingdom.king.data == null) continue;
                // 临时法统不是正常即位，不授国君，也不立储（分则 T2.2/T2.3）。
                if (PatriarchalSystem.IsProvisional(kingdom)) continue;

                long king_id = kingdom.king.data.id;

                // 帝制身份（5.8）：帝号读账本；后妃读配偶；太子沿用同一份继承预览。
                // 先判帝号再入集合：帝不兼国君、太子不兼储君（互斥对，先得者胜会让后来者被静默丢弃）。
                bool imperial = IsImperial(kingdom, out CountryRecord country);
                if (!imperial) sovereigns.Add(king_id);

                // 储君与真实继承同源（分则 T2.3）：内核预览，口径不会与即位分叉。
                Actor next;
                long preview = YearlyPerfDump.Stamp();
                bool has_next = PatriarchalSystem.TryPreviewKing(kingdom, null, out next);
                YearlyPerfDump.Mark(YearlyPerfDump.SegHeirPreview, preview);
                if (!imperial && has_next && next != null && next.data != null && next.data.id != king_id)
                {
                    heirs.Add(next.data.id);
                }

                if (imperial)
                {
                    emperors.Add(king_id);
                    if (kingdom.king.lover != null && kingdom.king.lover.data != null)
                        empresses.Add(kingdom.king.lover.data.id);
                    if (has_next && next != null && next.data != null && next.data.id != king_id)
                        crown_princes.Add(next.data.id);
                    if (country.lostMandate) lost_mandates.Add(king_id);
                }

                // 僭主（T2.12）：看现任来路，不要求已经称帝。
                ReignRecord reign;
                if (LineageLedger.TryGetReigningRecord(kingdom, out reign) && reign != null
                    && AccessionKinds.IsUsurpation(reign.accessionKind))
                    usurpers.Add(king_id);
            }

            List<Clan> clans = World.world.clans.list;
            for (int i = 0; i < clans.Count; i++)
            {
                Clan clan = clans[i];
                if (clan == null || clan.data == null || clan.isRekt()) continue;
                clan.data.get(DataS.last_chief_id, out long chief_id, -1L);
                if (chief_id > 0L) chiefs.Add(chief_id);
            }

            List<City> cities = World.world.cities.list;
            for (int i = 0; i < cities.Count; i++)
            {
                City city = cities[i];
                if (city == null || city.data == null || city.isRekt()) continue;
                Actor leader = city.leader;
                if (leader == null || leader.data == null) continue;
                // 国君兼城主只认国君（T2.5）：不给太守档，下一年也不会被补回来。
                if (IsReigningKing(leader)) continue;
                governors.Add(leader.data.id);
            }

            YearlyPerfDump.Mark(YearlyPerfDump.SegIdentCollect, collect);
        }

        // 两趟：先把不该有的全摘掉，再补该有的。互斥对由 addTrait 静默丢弃，
        // 一趟里先授后摘会让「储君 → 国君」这类换位的人当年两边都没有（T2.6）。
        List<Actor> alive = World.world.units.units_only_alive;
        if (RuntimePerformance.Enabled) RuntimePerformance.Count("Yearly.Traits.AliveActors", alive.Count);
        long revoke = YearlyPerfDump.Stamp();
        using (RuntimePerformance.Measure("Yearly.Traits.IdentityRevoke"))
        {
            for (int i = 0; i < alive.Count; i++)
            {
                Actor actor = alive[i];
                if (actor == null || actor.data == null) continue;
                long id = actor.data.id;
                bool canReconcile = !actor.isRekt() && actor.isAlive();
                if (canReconcile)
                {
                    if (!sovereigns.Contains(id)) RevokeAlive(actor, TraitIds.SOVEREIGN, true);
                    if (!heirs.Contains(id)) RevokeAlive(actor, TraitIds.HEIR, true);
                    if (!chiefs.Contains(id)) RevokeAlive(actor, TraitIds.CLAN_HEAD, true);
                    if (!governors.Contains(id)) RevokeAlive(actor, TraitIds.GOVERNOR, true);
                }
                MilitaryOfficerIdentity.Sync(actor);
                SyncCapitalGuard(actor);
                if (!canReconcile) continue;
                if (!emperors.Contains(id)) RevokeAlive(actor, TraitIds.EMPEROR, true);
                if (!empresses.Contains(id)) RevokeAlive(actor, TraitIds.EMPRESS, true);
                if (!crown_princes.Contains(id)) RevokeAlive(actor, TraitIds.CROWN_PRINCE, true);
                if (!usurpers.Contains(id)) RevokeAlive(actor, TraitIds.USURPER, true);
                if (!lost_mandates.Contains(id)) RevokeAlive(actor, TraitIds.LOST_MANDATE, true);
            }

            YearlyPerfDump.Mark(YearlyPerfDump.SegIdentRevoke, revoke);
        }

        long grant = YearlyPerfDump.Stamp();
        using (RuntimePerformance.Measure("Yearly.Traits.IdentityGrant"))
        {
            for (int i = 0; i < alive.Count; i++)
            {
                Actor actor = alive[i];
                if (actor == null || actor.data == null || actor.isRekt() || !actor.isAlive()) continue;
                long id = actor.data.id;
                // 国君先于储君：同一个人两国一身时，让位高者先落地（先得者胜，T1.4）。
                if (sovereigns.Contains(id)) GrantAlive(actor, TraitIds.SOVEREIGN, true);
                if (heirs.Contains(id)) GrantAlive(actor, TraitIds.HEIR, true);
                if (chiefs.Contains(id)) GrantAlive(actor, TraitIds.CLAN_HEAD, true);
                if (governors.Contains(id)) GrantAlive(actor, TraitIds.GOVERNOR, true);
                // 帝号压国君、太子压储君、皇后压国夫人：互为相反特质，必须显式先摘后授——
                // addTrait 遇相反特质是「先得者胜」，后授的会被静默丢弃（T1.4）。
                if (emperors.Contains(id))
                {
                    RevokeAlive(actor, TraitIds.SOVEREIGN, true);
                    GrantAlive(actor, TraitIds.EMPEROR, true);
                }
                if (empresses.Contains(id))
                {
                    RevokeAlive(actor, TraitIds.CONSORT_QUEEN, true);
                    RevokeAlive(actor, TraitIds.CONSORT_HIGH, true);
                    RevokeAlive(actor, TraitIds.CONSORT, true);
                    GrantAlive(actor, TraitIds.EMPRESS, true);
                }
                if (crown_princes.Contains(id))
                {
                    RevokeAlive(actor, TraitIds.HEIR, true);
                    GrantAlive(actor, TraitIds.CROWN_PRINCE, true);
                }
                if (usurpers.Contains(id)) GrantAlive(actor, TraitIds.USURPER, true);
                if (lost_mandates.Contains(id)) GrantAlive(actor, TraitIds.LOST_MANDATE, true);
            }

            YearlyPerfDump.Mark(YearlyPerfDump.SegIdentGrant, grant);
        }

        long pedigree = YearlyPerfDump.Stamp();
        using (RuntimePerformance.Measure("Yearly.Traits.Pedigree"))
            ReconcilePedigree();
        YearlyPerfDump.Mark(YearlyPerfDump.SegPedigree, pedigree);
        using (RuntimePerformance.Measure("Yearly.Traits.Ethos"))
            ReconcileEthos();

        // 婚姻身份（T5.8/T5.9）排在门第之后：读的就是刚对齐过的门第。
        using (RuntimePerformance.Measure("Yearly.Traits.Consort"))
            ReconcileConsort();
    }

    // ── 门第分档（分则 T5）────────────────────────────────────

    /// <summary>
    /// 门第年度对账：把账本事实层按氏族聚合成「累计人王 / 累计太守」，加上此刻的
    /// 皇家与太守旗标，现算档位后摘旧授新。失位次年的降档就是这条路径的自然结果，
    /// 不另存历史最高档（分则 T5.4）。账本读不到时整段跳过，维持现状。
    /// </summary>
    internal static void ReconcilePedigree()
    {
        if (!TraitCatalog.IsReady) return;
        if (World.world == null || World.world.clans == null) return;

        Dictionary<long, int> reigns = new Dictionary<long, int>();
        Dictionary<long, int> lordships = new Dictionary<long, int>();
        long facts = YearlyPerfDump.Stamp();
        LineageLedger.CountClanFacts(reigns, lordships);
        YearlyPerfDump.Mark(YearlyPerfDump.SegPedigreeFacts, facts);

        long scan = YearlyPerfDump.Stamp();

        HashSet<long> royal_clans = new HashSet<long>();
        List<Kingdom> kingdoms = World.world.kingdoms.list;
        for (int i = 0; i < kingdoms.Count; i++)
        {
            Kingdom kingdom = kingdoms[i];
            if (kingdom == null || kingdom.data == null || kingdom.isRekt()) continue;
            if (!kingdom.hasKing() || kingdom.king == null || kingdom.king.clan == null) continue;
            royal_clans.Add(kingdom.king.clan.getID());
        }

        HashSet<long> governor_clans = new HashSet<long>();
        List<City> cities = World.world.cities.list;
        for (int i = 0; i < cities.Count; i++)
        {
            City city = cities[i];
            if (city == null || city.data == null || city.isRekt()) continue;
            Actor leader = city.leader;
            if (leader == null || leader.clan == null) continue;
            // 与 T2.5 同口径：国君兼城主不算太守，别让一个王把族抬进太守档。
            if (IsReigningKing(leader)) continue;
            governor_clans.Add(leader.clan.getID());
        }

        YearlyPerfDump.Mark(YearlyPerfDump.SegPedigreeScan, scan);

        long apply = YearlyPerfDump.Stamp();
        List<Clan> clans = World.world.clans.list;
        for (int i = 0; i < clans.Count; i++)
        {
            Clan clan = clans[i];
            if (clan == null || clan.data == null || clan.isRekt()) continue;
            long clan_id = clan.getID();
            if (clan_id < 0L) continue;

            int reign_count;
            int lordship_count;
            reigns.TryGetValue(clan_id, out reign_count);
            lordships.TryGetValue(clan_id, out lordship_count);

            // 帝室（T5.5/T5.7）：氏族累计出过称帝之君，只增不减；去帝号不降档。
            int imperial_count = 0;
            ClanRecord clan_record;
            if (LineageLedger.TryGetClan(clan_id, out clan_record) && clan_record != null)
                imperial_count = clan_record.imperialReigns;

            int tier = PedigreeTierCore.Compute(reign_count, lordship_count,
                royal_clans.Contains(clan_id), governor_clans.Contains(clan_id), imperial_count);
            SyncPedigree(clan, tier);
        }

        YearlyPerfDump.Mark(YearlyPerfDump.SegPedigreeApply, apply);
    }

    /// <summary>
    /// 门第特质对齐：四档里只该有当前那一档，其余摘掉（升降都走这一条）。
    /// 幂等；氏族已亡或资产缺失时什么都不做。
    /// </summary>
    private static void SyncPedigree(Clan pClan, int pTier)
    {
        for (int tier = PedigreeTierCore.Humble; tier <= PedigreeTierCore.Imperial; tier++)
        {
            string trait_id = PedigreeTierCore.TraitIdOf(tier);
            if (trait_id == null) continue;

            bool want = tier == pTier;
            bool has = pClan.hasTrait(trait_id);
            if (want == has) continue;

            ClanTrait trait = TraitCatalog.GetClan(trait_id);
            if (trait == null) continue;
            if (want) pClan.addTrait(trait, false);
            else pClan.removeTrait(trait);
        }
    }

    /// <summary>家风只读已对账的持久决定；先摘其余三条，再授目标，不触碰门第。</summary>
    internal static void ReconcileEthos()
    {
        if (!TraitCatalog.IsReady || !LineageLedger.ReconcileClanEthos()) return;
        foreach (Clan clan in World.world.clans.list)
        {
            if (clan == null || clan.data == null || clan.isRekt()) continue;
            ClanRecord record;
            if (!LineageLedger.TryGetClan(clan.getID(), out record) || record == null || record.ended) continue;
            RemoveOtherEthos(clan, TraitIds.ETHOS_MARTIAL, record.ethos);
            RemoveOtherEthos(clan, TraitIds.ETHOS_SCHOLAR, record.ethos);
            RemoveOtherEthos(clan, TraitIds.ETHOS_CIVIC, record.ethos);
            RemoveOtherEthos(clan, TraitIds.ETHOS_WARLORD, record.ethos);
            if (!TraitIds.IsEthos(record.ethos) || clan.hasTrait(record.ethos)) continue;
            ClanTrait trait = TraitCatalog.GetClan(record.ethos);
            if (trait != null) clan.addTrait(trait, false);
        }
    }

    private static void RemoveOtherEthos(Clan clan, string id, string want)
    {
        if (id == want || !clan.hasTrait(id)) return;
        ClanTrait trait = TraitCatalog.GetClan(id);
        if (trait != null) clan.removeTrait(trait);
    }

    /// <summary>
    /// 此刻确实在位、且不是临时法统的国王（T2.2）。授予国君与「太守让位」共用这一条，
    /// 两处口径因此不会分叉。
    /// </summary>
    private static bool IsReigningKing(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return false;
        Kingdom kingdom = pActor.kingdom;
        if (kingdom == null || kingdom.data == null || kingdom.isRekt()) return false;
        if (kingdom.king != pActor) return false;
        return !PatriarchalSystem.IsProvisional(kingdom);
    }

    // ── 婚姻身份（分则 T1.8 / T5.8 / T5.9）──────────────────────

    /// <summary>
    /// 成婚瞬间只对齐这两个人：重婚、继室、寡妇再嫁都由这一次落地，
    /// 漏掉的人由次年的 ReconcileAll 自愈（T1.8）。
    /// </summary>
    internal static void SyncCouple(Actor pA, Actor pB)
    {
        SyncConsort(pA);
        SyncConsort(pB);
    }

    /// <summary>
    /// 婚姻身份年度对账：配偶是唯一真相，逐人重算应得档位。
    /// 丧偶、失位、门第降档时次年即摘；与门第同一口径（T5.4：不留历史最高档）。
    /// </summary>
    internal static void ReconcileConsort()
    {
        if (!TraitCatalog.IsReady) return;
        if (World.world == null || World.world.units == null) return;
        List<Actor> alive = World.world.units.units_only_alive;
        for (int i = 0; i < alive.Count; i++)
        {
            SyncConsort(alive[i]);
        }
    }

    /// <summary>把一个人的婚姻身份对齐到应得档位：多余的先摘，缺的补上（幂等）。</summary>
    private static void SyncConsort(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return;
        if (pActor.isRekt() || !pActor.isAlive()) return;

        // 皇后压国夫人（T2.10）：帝制身份由身份对账授予，这里不再发国夫人档。
        if (pActor.hasTrait(TraitIds.EMPRESS)) return;

        int want = FertilityRanker.RankForSpouse(pActor);
        // 先摘后授：下档升上档时不会一时持有两条（互斥对会静默丢弃后授的那条）。
        if (want != FertilityRuleCore.Low) Revoke(pActor, TraitIds.CONSORT);
        if (want != FertilityRuleCore.High) Revoke(pActor, TraitIds.CONSORT_HIGH);
        if (want != FertilityRuleCore.Queen) Revoke(pActor, TraitIds.CONSORT_QUEEN);
        string id = FertilityRuleCore.TraitIdOf(want);
        if (id != null) Grant(pActor, id);
    }

    // ── 原子操作 ────────────────────────────────────────────────

    private static void Grant(Actor pActor, string pId)
    {
        if (pActor == null || pActor.data == null) return;
        if (pActor.isRekt() || !pActor.isAlive()) return;
        GrantAlive(pActor, pId, false);
    }

    private static void GrantAlive(Actor pActor, string pId, bool pMeasureAnnual)
    {
        if (pActor.hasTrait(pId)) return;
        ActorTrait trait = TraitCatalog.GetActor(pId);
        if (trait != null)
        {
            pActor.addTrait(trait, false);
            if (pMeasureAnnual && RuntimePerformance.Enabled && pActor.hasTrait(pId))
                RuntimePerformance.Count("Yearly.Traits.GrantWrites");
        }
    }

    private static void Revoke(Actor pActor, string pId)
    {
        if (pActor == null || pActor.data == null) return;
        if (pActor.isRekt() || !pActor.isAlive()) return;
        RevokeAlive(pActor, pId, false);
    }

    private static void RevokeAlive(Actor pActor, string pId, bool pMeasureAnnual)
    {
        if (!pActor.hasTrait(pId)) return;
        ActorTrait trait = TraitCatalog.GetActor(pId);
        if (trait != null)
        {
            pActor.removeTrait(trait);
            if (pMeasureAnnual && RuntimePerformance.Enabled)
                RuntimePerformance.Count("Yearly.Traits.RevokeWrites");
        }
    }
}
