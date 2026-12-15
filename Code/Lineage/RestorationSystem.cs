using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using UnityEngine;

namespace Chinese_Name.lineage
{
    /// <summary>宪法9.5：仅在叛乱事件取证/提名；成败只消费逐国战果，旧国档永不复活。</summary>
    internal static class RestorationSystem
    {
        internal sealed class Attempt
        {
            internal RestorationCandidate candidate;
            internal long parentId;
            internal long originalActorId;
            internal long cityId;
            internal int year;
            internal KinGraph worldGraph;
            internal RestorationWarNameContext naming;
            internal RestorationCountryNames countryNames;
            internal long newWarId = -1L;
            internal bool merged;
            internal string newWarName = string.Empty;
            internal string name;
            internal RestorationBanner banner;
            internal long createdId = -1L;
            internal bool prepared;
        }

        [ThreadStatic] private static Stack<Attempt> _attempts;
        // 仅派生查找索引；账本换档时列表实例更换，索引随之清空，不保留第二份战果。
        private static IReadOnlyList<WarRecord> _warFacts;
        private static int _indexedWarCount;
        private static readonly Dictionary<long, WarRecord> WarById = new Dictionary<long, WarRecord>();

        internal static Attempt Begin(Actor actor, HashSet<long> otherLeaders = null)
        {
            if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || actor == null ||
                actor.data == null || actor.city == null || actor.kingdom == null) return null;
            Kingdom parent = actor.kingdom;
            if (actor.city.kingdom != parent) return null;
            var candidates = new List<RestorationCandidate>();
            List<long> actors = null;
            int year = Date.getCurrentYear();
            foreach (CountryRecord country in LineageLedger.Countries())
            {
                if (country?.dynasties == null) continue;
                foreach (DynastyRecord dynasty in country.dynasties)
                {
                    if (!LineageLedger.IsRestorableDynasty(country, dynasty) ||
                        !LineageLedger.CanRaiseRestorationBanner(country.kingdomId, dynasty.index, year, out _)) continue;
                    actors ??= ReadEligibleActors(parent, otherLeaders);
                    foreach (long actorId in actors)
                    {
                        if (!LineageLedger.IsRestorationRoyal(dynasty.founderId, actorId)) continue;
                        candidates.Add(new RestorationCandidate { ActorId = actorId,
                            SourceKingdomId = country.kingdomId, SourceDynastyIndex = dynasty.index,
                            EndedYear = dynasty.endedYear });
                    }
                }
            }
            if (candidates.Count == 0) return null;
            // 其余五成保持原首领；若他本来就是有据宗室，同样可提出显式复国宣称。
            long originalActorId = actor.getID();
            RestorationCandidate chosen = RestorationCore.SelectLeader(candidates, originalActorId,
                Randy.randomFloat(0f, 1f), Randy.randomFloat(0f, 1f));
            if (chosen == null) return null;
            Actor leader = World.world.units.get(chosen.ActorId);
            if (!Eligible(leader, parent)) return null;
            CountryRecord source;
            if (!LineageLedger.TryGetCountry(chosen.SourceKingdomId, out source)) return null;
            DynastyRecord sourceDynasty = LineageLedger.RestorationDynasty(source, chosen.SourceDynastyIndex);
            if (!LineageLedger.IsRestorableDynasty(source, sourceDynasty)) return null;
            var occupied = new HashSet<string>(StringComparer.Ordinal);
            foreach (CountryRecord known in LineageLedger.Countries())
            {
                if (known == null) continue;
                occupied.Add(known.Name());
                if (known.nameHistory != null) foreach (string historical in known.nameHistory) occupied.Add(historical);
                if (known.restoration?.naming == null) continue;
                occupied.Add(known.restoration.naming.uprisingName);
                occupied.Add(known.restoration.naming.restoredName);
            }
            RestorationCountryNames names = RestorationCountryNames.Create(sourceDynasty.realm,
                actor.city.name, leader.getName(), Date.getCurrentYear(), occupied);
            var attempt = new Attempt { candidate = chosen, parentId = parent.getID(),
                originalActorId = originalActorId, cityId = actor.city.getID(),
                year = Date.getCurrentYear(), worldGraph = LineageLedger.Graph,
                naming = new RestorationWarNameContext(sourceDynasty.realm, actor.city.name, leader.getName()),
                name = names?.uprising ?? sourceDynasty.lastName, countryNames = names, banner = BannerOf(source, sourceDynasty) };
            if (_attempts == null) _attempts = new Stack<Attempt>();
            _attempts.Push(attempt);
            return attempt;
        }

        internal static void PrepareFounding(City city, ref Actor actor, bool rebellion)
        {
            if (!rebellion || _attempts == null || _attempts.Count == 0 || city == null ||
                actor == null || actor.data == null || city.kingdom == null) return;
            Attempt attempt = _attempts.Peek();
            if (!IsCurrent(attempt) || attempt.prepared || city.getID() != attempt.cityId ||
                city.kingdom.getID() != attempt.parentId || actor.getID() != attempt.originalActorId) return;
            Actor leader = World.world.units.get(attempt.candidate.ActorId);
            if (!Eligible(leader, city.kingdom)) return;
            if (!LineageLedger.CanRaiseRestorationBanner(attempt.candidate.SourceKingdomId,
                attempt.candidate.SourceDynastyIndex, Date.getCurrentYear(), out _)) return;
            // startRebellion 的局部 city 与 pPlot 仍属于原起义；只在原城建国时拥立宗室。
            // 公共迁籍路径会清除其原城的领主关系，不割走候选人的原居城（包括首都）。
            leader.joinCity(city);
            if (leader.city != city || leader.kingdom != city.kingdom) return;
            actor = leader;
            attempt.prepared = true;
        }

        private static List<long> ReadEligibleActors(Kingdom parent, HashSet<long> otherLeaders)
        {
            var actors = new List<long>();
            var seen = new HashSet<long>();
            foreach (City city in parent.getCities())
                foreach (Actor member in city.units)
                {
                    if (member?.data == null || otherLeaders?.Contains(member.getID()) == true ||
                        !seen.Add(member.getID()) || !Eligible(member, parent) ||
                        !PatriarchalContextResolver.TryResolveExisting(member, out LineageContext context)) continue;
                    LineageLedger.StoreContext(context);
                    actors.Add(member.getID());
                }
            return actors;
        }

        private static bool Eligible(Actor actor, Kingdom parent)
        {
            return actor != null && actor.data != null && actor.kingdom == parent &&
                actor.city != null && actor.city.kingdom == parent && !actor.city.isRekt() &&
                !actor.isKing() && PatriarchalSystem.CanFoundKingdom(actor);
        }

        internal static bool TryFoundingName(Kingdom kingdom, Actor founder, out string name)
        {
            name = string.Empty;
            if (_attempts == null || _attempts.Count == 0 || kingdom == null) return false;
            Attempt attempt = _attempts.Peek();
            if (!IsCurrent(attempt) || !attempt.prepared || founder == null || founder.data == null ||
                founder.getID() != attempt.candidate.ActorId ||
                attempt.createdId > 0L || kingdom.getID() == attempt.parentId) return false;
            attempt.createdId = kingdom.getID();
            name = attempt.name;
            return !string.IsNullOrEmpty(name);
        }

        private static bool IsCurrent(Attempt attempt) =>
            LineageLedger.WorldReady && !LineageLedger.ReadOnly && ReferenceEquals(attempt.worldGraph, LineageLedger.Graph);

        internal static bool IsUprisingLeader(Kingdom kingdom, Actor actor)
        {
            if (_attempts == null || _attempts.Count == 0 || kingdom == null || actor?.data == null) return false;
            Attempt attempt = _attempts.Peek();
            return IsCurrent(attempt) && attempt.prepared && attempt.createdId == kingdom.getID()
                && attempt.candidate.ActorId == actor.getID();
        }

        /// <summary>仅消费当前起兵事务的新建叛乱战，包含资源失效时保留原名的情形。</summary>
        internal static bool TryNameNewWar(War war, Kingdom attacker, Kingdom defender, WarTypeAsset type)
        {
            if (_attempts == null || _attempts.Count == 0 || type != WarTypeLibrary.rebellion ||
                war?.data == null || war.data.id < 0L || attacker == null || defender == null) return false;
            Attempt attempt = _attempts.Peek();
            if (!IsCurrent(attempt) || !attempt.prepared || attempt.createdId <= 0L ||
                attacker.getID() != attempt.parentId || defender.getID() != attempt.createdId) return false;
            if (attempt.newWarId >= 0L) return attempt.newWarId == war.data.id;

            attempt.newWarId = war.data.id;
            if (RestorationWarNaming.TryGenerate(attempt.naming, out string name))
            {
                attempt.newWarName = name;
                war.data.name = name;
            }
            return true;
        }

        internal static void AfterWarMerge(War merged, War surviving)
        {
            LineageLedger.ContinueRestorationWars(merged, surviving);
            if (_attempts == null || _attempts.Count == 0) return;
            Attempt attempt = _attempts.Peek();
            if (!IsCurrent(attempt) || attempt.newWarId != merged.data.id
                || !LineageLedger.CanContinueRestorationWar(merged, surviving, attempt.createdId)) return;
            attempt.newWarId = surviving.data.id;
            attempt.merged = true;
        }

        internal static void Complete(Attempt attempt)
        {
            if (attempt == null) return;
            try
            {
                if (_attempts == null || _attempts.Count == 0 ||
                    !ReferenceEquals(_attempts.Peek(), attempt) || !IsCurrent(attempt) || attempt.createdId <= 0L) return;
                Kingdom created = World.world.kingdoms.get(attempt.createdId);
                if (created == null || created.data == null || created.getID() == attempt.parentId) return;
                if (!LineageLedger.CanRaiseRestorationBanner(attempt.candidate.SourceKingdomId,
                    attempt.candidate.SourceDynastyIndex, Date.getCurrentYear(), out _)) return;
                if (!LineageLedger.RecordRestorationClaim(created.getID(), attempt.candidate.SourceKingdomId,
                    attempt.candidate.SourceDynastyIndex, attempt.candidate.ActorId, attempt.year,
                    attempt.cityId, attempt.naming.Origin, attempt.naming.Claimant, attempt.countryNames)) return;
                foreach (War war in created.getWars(false))
                {
                    if (war?.data == null || war.hasEnded()) continue;
                    if (attempt.newWarId >= 0L && attempt.newWarId != war.data.id) continue;
                    if (!attempt.merged && (war.getAsset() != WarTypeLibrary.rebellion ||
                        war.data.list_attackers?.Contains(attempt.parentId) != true ||
                        war.data.list_defenders?.Contains(created.getID()) != true)) continue;
                    if (!LineageLedger.AttachRestorationWar(created.getID(), war.data.id)) break;
                    string purpose = attempt.newWarName;
                    if (attempt.newWarId < 0L) RestorationWarNaming.TryGenerate(attempt.naming, out purpose);
                    if (!string.IsNullOrEmpty(purpose))
                        LineageLedger.RecordRestorationPurpose(created.getID(), war.data.id, purpose,
                            attempt.naming.Realm, attempt.cityId, attempt.naming.Origin, attempt.naming.Claimant);
                    break;
                }
                GenealogyArchive.RequestFlush();
                created.data.motto = "兴复" + attempt.naming.Realm;
                try { ApplyBanner(created, attempt.banner); }
                catch (Exception e) { Debug.LogWarning("[CN_Restoration] 复国旗帜恢复失败，仅保留国名与宣称：" + e.Message); }
            }
            finally
            {
                if (_attempts != null && _attempts.Count > 0 && ReferenceEquals(_attempts.Peek(), attempt))
                    _attempts.Pop();
            }
        }

        internal static void CaptureBanner(Kingdom kingdom)
        {
            if (kingdom == null || kingdom.data == null) return;
            try { LineageLedger.RecordRestorationBanner(kingdom.getID(), SnapshotBanner(kingdom)); }
            catch (Exception e) { Debug.LogWarning("[CN_Restoration] 故国旗帜冻结失败，不影响亡国事实：" + e.Message); }
        }

        private static RestorationBanner SnapshotBanner(Kingdom source)
        {
            return new RestorationBanner { iconId = source.data.banner_icon_id,
                backgroundId = source.data.banner_background_id, colorId = source.data.color_id,
                bannerAsset = source.getActorAsset().banner_id };
        }

        private static RestorationBanner BannerOf(CountryRecord source, DynastyRecord dynasty)
        {
            if (source.banner != null) return source.banner;
            try
            {
                if (dynasty.endKind == CountryEndKind.Usurped)
                {
                    Kingdom live = World.world.kingdoms.get(source.kingdomId);
                    if (live?.data != null && !live.isRekt()) return SnapshotBanner(live);
                }
                // 旧国DB只补视觉，不用其人员或国名猜宣称与法统。
                if (Config.disable_db) return null;
                Kingdom visual = World.world.kingdoms.db_get(source.kingdomId);
                return visual == null || visual.data == null ? null : SnapshotBanner(visual);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CN_Restoration] 故国旗帜读取失败，仅跳过视觉恢复：" + e.Message);
                return null;
            }
        }

        private static void ApplyBanner(Kingdom kingdom, RestorationBanner banner)
        {
            if (banner == null) return;
            var colors = AssetManager.kingdom_colors_library.list;
            if (banner.colorId >= 0 && banner.colorId < colors.Count) kingdom.updateColor(colors[banner.colorId]);
            var asset = AssetManager.kingdom_banners_library.get(kingdom.getActorAsset().banner_id);
            if (asset == null || kingdom.getActorAsset().banner_id != banner.bannerAsset) return;
            if (banner.iconId >= 0 && banner.iconId < asset.icons.Count) kingdom.data.banner_icon_id = banner.iconId;
            if (banner.backgroundId >= 0 && banner.backgroundId < asset.backgrounds.Count)
                kingdom.data.banner_background_id = banner.backgroundId;
        }

        internal static void AfterWarFacts(War raw)
        {
            if (raw == null || raw.data == null || !LineageLedger.WorldReady || LineageLedger.ReadOnly) return;
            WarRecord war;
            if (TryGetWar(raw.data.id, out war)) Settle(war);
        }

        private static bool TryGetWar(long id, out WarRecord war)
        {
            IReadOnlyList<WarRecord> facts = LineageLedger.Wars();
            if (!ReferenceEquals(facts, _warFacts) || facts.Count < _indexedWarCount)
            {
                _warFacts = facts;
                _indexedWarCount = 0;
                WarById.Clear();
            }
            for (; _indexedWarCount < facts.Count; _indexedWarCount++)
            {
                WarRecord fact = facts[_indexedWarCount];
                if (fact != null) WarById[fact.id] = fact;
            }
            return WarById.TryGetValue(id, out war);
        }

        private static void Settle(WarRecord war)
        {
            if (war.participants == null) return;
            foreach (WarParticipantRecord participant in war.participants)
            {
                if (participant == null || !participant.settled || participant.outcome < 0) continue;
                CountryRecord country;
                if (!LineageLedger.TryGetCountry(participant.kingdomId, out country) || country.restoration == null) continue;
                Settle(country, war, participant);
            }
        }

        private static void Settle(CountryRecord country, WarRecord war, WarParticipantRecord participant)
        {
            if (participant == null || !participant.settled || participant.outcome < 0) return;
            Kingdom live = World.world.kingdoms.get(country.kingdomId);
            bool survives = live != null && !live.isRekt() && live.countCities() > 0 && !country.HasEnded();
            LineageLedger.SettleRestoration(country.kingdomId, war.id, participant.outcome, participant.endYear, survives);
            if (country.restoration.status == RestorationStatus.Confirmed) ApplyConfirmed(live, country);
        }

        internal static void Annual()
        {
            if (!LineageLedger.WorldReady || LineageLedger.ReadOnly) return;
            RestorationMandateSystem.Annual();
            // 读档或中途采集异常后按已冻结逐国战果幂等补结，不重新掷骰、不推断胜负。
            foreach (CountryRecord country in LineageLedger.Countries())
            {
                if (country == null || country.restoration == null) continue;
                RestorationClaim claim = country.restoration;
                Kingdom live = World.world.kingdoms.get(country.kingdomId);
                WarRecord war;
                if (claim.status == RestorationStatus.Claimed && claim.warId >= 0L &&
                    TryGetWar(claim.warId, out war))
                    Settle(country, war, war.ParticipantOf(country.kingdomId));
                if (live != null && !PolityStateStore.Read(live).IsProvisional)
                    LineageLedger.ReconcileRestorationRuler(live, Date.getCurrentYear(),
                        accept => RealmNamer.GenerateName(live, accept));
                if (claim.status == RestorationStatus.Confirmed)
                    ApplyConfirmed(live, country);
            }
        }

        private static void ApplyConfirmed(Kingdom live, CountryRecord country)
        {
            if (live == null || live.data == null || country.restoration == null ||
                country.restoration.confirmedYear < 0 || country.Current() == null ||
                country.Current().index != country.restoration.claimedDynastyIndex ||
                country.Current().founderId <= 0L || country.HasEnded()) return;
            PolityState current = PolityStateStore.Read(live);
            // 保留正在摄政的实际持有人，只恢复有据的太祖锚点。
            PolityStateStore.Write(live, current.IsProvisional
                ? PolityState.Provisional(current.ProvisionalHolderId, country.Current().founderId)
                : PolityState.Dynastic(country.Current().founderId));
            if (LineageLedger.TryConfirmRestorationName(live.getID(), live.name, Date.getCurrentYear(), out string name))
            {
                live.data.name = name;
                RealmNamer.SyncKingdomArmies(live);
            }
        }
    }
}
