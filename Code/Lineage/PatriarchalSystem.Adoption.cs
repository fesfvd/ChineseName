using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static partial class PatriarchalSystem
{
    internal static void AdoptAtDeath(Clan clan, long id, Actor spouse, int year)
    {
        if (!Config.EnableClanAdoption || !LineageLedger.WorldReady || LineageLedger.ReadOnly ||
            !IsUsableClan(clan)) return;
        new AdoptionSearch(clan).TryPlace(id, spouse, year, "Death", true);
    }

    private static void SweepAdoptions(Clan clan)
    {
        if (LineageLedger.ReadOnly || !LineageLedger.WorldReady) return;
        var search = new AdoptionSearch(clan);
        int year = Date.getCurrentYear();
        foreach (var member in ClanMembershipService.CollectMembers(clan))
        {
            int age = member.getAge();
            if (age >= LineageRules.ADOPTION_AGE && member.clan == clan)
                search.TryPlace(member.getID(), member.lover, year, "Living", age >= LineageRules.ADOPTION_EXTENDED_AGE);
        }
        // 续房只追有死亡生育记录、曾经成家且可证属本支的绝房。
        var record = LineageLedger.FindClan(clan.getID());
        if (record?.memberIds == null) return;
        foreach (long id in new List<long>(record.memberIds))
        {
            if (!LineageLedger.Graph.TryGet(id, out var node) || node.alive || node.partner <= 0 ||
                LineageLedger.RecordedBirths(id) < 0 || LineageLedger.HasAdoptedChild(id)) continue;
            var spouse = World.world.units.get(node.lastPartner > 0 ? node.lastPartner : node.partner);
            if (spouse?.clan == clan && spouse.isAlive() && spouse.lover == null &&
                LineageLedger.Graph.TryGet(spouse.getID(), out var partner) &&
                (partner.lastPartner > 0 ? partner.lastPartner : partner.partner) == id)
                search.TryPlace(id, spouse, year, "RestoreHouse", true);
        }
    }

    private static bool CommittedHeir(Actor actor)
    {
        long id = actor.getID();
        actor.data.get(DataS.adopted_from_clan, out long original, -1L);
        if (original >= 0 || LineageLedger.IsAdopted(id) || LineageLedger.HasAdoptedChild(id) ||
            actor.isKing() || actor.clan?.getChief() == actor || LineageLedger.HasCurrentPeerage29(id)) return true;
        var country = actor.kingdom;
        if (country?.data == null) return false;
        country.data.get(DataS.designated_heir_id, out long designated, -1L);
        return designated == id || (country.king != null && TryPreviewKing(country, null, out var heir) && heir == actor);
    }

    private sealed class AdoptionSearch
    {
        private readonly Clan target;
        private readonly GenderLaw gender;
        private readonly DescentLaw descent;
        private readonly Dictionary<Clan, bool> related = new Dictionary<Clan, bool>();
        private readonly Dictionary<Clan, long> protectedHeirs = new Dictionary<Clan, long>();

        internal AdoptionSearch(Clan clan)
        {
            target = clan;
            ResolveClanLaws(clan, clan.getChief(), out gender, out descent);
        }

        private bool MissingHeir(long id)
        {
            if (LineageLedger.HasAdoptedChild(id)) return false;
            var actor = World.world.units.get(id);
            int births = actor?.isAlive() == true ? actor.data.births : LineageLedger.RecordedBirths(id);
            GenealogyArchive.Index.TryGetAllChildren(id, out var known);
            if (births != (known?.Count ?? 0) || known != null && known.Exists(child =>
                !LineageLedger.Graph.TryGet(child, out var node) || node.father != id && node.mother != id)) return false;
            var repository = LineageLedger.Houses;
            foreach (long child in repository.LegalDescendants(id, descent, -1))
            {
                if (!repository.Graph.TryGet(child, out var node)) return false;
                if (SuccessionKernel.SexAllowed(node.female, gender) &&
                    (node.alive || World.world.units.get(child)?.isAlive() == true)) return false;
            }
            return true;
        }

        private bool Related(Clan source)
        {
            if (source == target) return true;
            if (related.TryGetValue(source, out bool same)) return same;
            var own = ClanOriginService.Resolve(target.getID());
            var other = ClanOriginService.Resolve(source.getID());
            return related[source] = own.Complete && other.Complete && own.RootId == other.RootId;
        }

        // 沿上行路径找同辈的子女。死亡结算也只查有亲缘的房，避免每次扫全世界。
        private IEnumerable<Actor> Relatives(long id, bool extended)
        {
            var repository = LineageLedger.Houses;
            var seen = new HashSet<long> { id };
            var ancestors = new List<long> { id };
            var offered = new HashSet<long>();
            for (int depth = 1; ancestors.Count > 0; depth++)
            {
                var next = new List<long>();
                foreach (long person in ancestors)
                {
                    if (!repository.Graph.TryGet(person, out var node)) continue;
                    if (descent != DescentLaw.Matrilineal && node.father > 0 && seen.Add(node.father)) next.Add(node.father);
                    if (descent != DescentLaw.Patrilineal && node.mother > 0 && seen.Add(node.mother)) next.Add(node.mother);
                }
                var level = next;
                for (int step = 0; step <= depth && level.Count > 0; step++)
                {
                    var down = new HashSet<long>();
                    foreach (long parent in level)
                        foreach (long child in repository.LegalChildren(parent, descent))
                            if (!seen.Contains(child)) down.Add(child);
                    level = new List<long>(down);
                }
                foreach (long candidate in level)
                {
                    if (!offered.Add(candidate)) continue;
                    var actor = World.world.units.get(candidate);
                    if (actor?.clan == null || actor.data == null || actor.data.births > 0 || !actor.isAlive() || actor.isRekt()) continue;
                    if (SuccessionKernel.SexAllowed(actor.data.sex == ActorSex.Female, gender) && Related(actor.clan)) yield return actor;
                }
                if (!extended) yield break;
                ancestors = next;
            }
        }

        private bool CanLeave(Actor candidate, long donor)
        {
            var source = candidate.clan;
            if (source?.data == null || CommittedHeir(candidate) || !PoliticalEligibility.CanHoldOffice(candidate)) return false;
            var chief = source.getChief();
            ResolveClanLaws(source, chief, out var sourceGender, out var sourceDescent);
            var repository = LineageLedger.Houses;
            var siblings = repository.LegalChildren(donor, sourceDescent);
            bool other = false;
            foreach (long id in siblings)
            {
                if (id == candidate.getID()) continue;
                var sibling = World.world.units.get(id);
                if (sibling?.clan == source && sibling.isAlive() && !sibling.isRekt() &&
                    SuccessionKernel.SexAllowed(sibling.data.sex == ActorSex.Female, sourceGender)) other = true;
            }
            if (!other) return false;
            if (chief == null) return true;
            if (!protectedHeirs.TryGetValue(source, out long heir))
                protectedHeirs[source] = heir = PreviewFirstHeir(source, chief, sourceGender, sourceDescent, null);
            return candidate.getID() != heir;
        }

        internal void TryPlace(long id, Actor spouse, int year, string cause, bool extended)
        {
            var repository = LineageLedger.Houses;
            if (!repository.Graph.TryGet(id, out var parent) || !SuccessionKernel.SexAllowed(parent.female, gender) ||
                !MissingHeir(id)) return;
            long partner = spouse?.data != null && spouse.isAlive() && spouse.data.sex == (parent.female ? ActorSex.Male : ActorSex.Female)
                ? spouse.getID() : -1;
            if (partner > 0 && (!repository.Graph.Contains(partner) || LineageLedger.HasAdoptedChild(partner))) return;
            Actor best = null;
            var rank = (int.MaxValue, int.MaxValue, int.MaxValue, long.MaxValue);
            foreach (var child in Relatives(id, extended))
            {
                if (child.clan == null || LineageLedger.IsAdopted(child.getID())) continue;
                var proof = repository.Prove(id, child.getID(), descent);
                if (proof.Kind != RelationKind.Collateral || proof.DownDepth != proof.UpDepth + 1 ||
                    (!extended && proof.UpDepth != 1)) continue;
                long donor = proof.Path[proof.Path.Length - 2];
                if (!repository.Graph.TryGet(child.getID(), out var node) || donor == partner ||
                    repository.Index.EvidenceOf(child.getID()) == EvidenceQuality.Conflicted ||
                    (partner > 0 && (node.father == partner || node.mother == partner)) ||
                    (node.father != donor && node.mother != donor) || !CanLeave(child, donor)) continue;
                int distance = proof.UpDepth;
                if (distance > 2 && child.clan != target) distance = int.MaxValue - 1;
                var order = (distance, child.lover == null ? 0 : 1, child.getAge(), child.getID());
                if (order.CompareTo(rank) >= 0) continue;
                best = child;
                rank = order;
            }
            if (best == null) return;
            var source = best.clan;
            var item = new HouseAdoptionRecord { childId = best.getID(), fatherId = parent.female ? partner : id,
                motherId = parent.female ? id : partner, year = year, cause = cause,
                fromClanId = source.getID(), toClanId = target.getID() };
            try
            {
                if (source != target) best.setClan(target);
                if (best.clan != target || !LineageLedger.TryRecordAdoption(item)) return;
            }
            finally
            {
                if (!LineageLedger.IsAdopted(item.childId) && best.clan != source) best.setClan(source);
            }
            protectedHeirs.Clear();
            MarkClanDirty(source);
            MarkClanDirty(target);
            LineageLedger.RecordClanEvent(target, ClanEventKinds.AdoptedHeir, id, best.getID(), "立嗣");
        }
    }
}
