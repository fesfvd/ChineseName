using System;
using System.Collections.Generic;
using System.Text;
using Chinese_Name.constants;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal static partial class ChronicleExport
{
    private static string DeathInBook(ReignRecord record, string subject, bool brief)
    {
        string death = record.deathNarrative ?? string.Empty;
        if (record.reignEndYear > 0 && record.endKind != ReignEndKind.Death && record.deathYear > record.reignEndYear)
            return death.Length > 0 ? death : subject + "卒。";
        if (death.Length == 0 || record.deathCause == ChronicleText.DeathCauseUnknown)
            death = ChronicleText.DeathSentence(subject, string.Empty,
                new DeathFact { cause = record.deathCause, foe = record.deathFoe, foeId = record.deathFoeId },
                record.deathCity, record.deathAge, 0);
        if (!brief) return death;
        string formal = record.IsRebelLeader ? record.restorationRole
            : ChronicleText.WorldTitle(ReignTitling.RegnalFromInitial(record), string.Empty, record.realm);
        string full = formal + record.toName;
        if (full.Length > 0 && death.StartsWith(full, StringComparison.Ordinal)) death = subject + death.Substring(full.Length);
        return death.Replace("，享年", "，年");
    }

    private sealed class WarThread
    {
        internal WarRecord war;
        internal WarParticipantRecord country;
        internal int start, end;
        internal string enemyName, opponent, subject;
        internal bool attacker, distinguish;
        private WarThread earlierWar, laterWar;
        internal string Earlier => earlierWar == null ? string.Empty : earlierWar.subject + "未已，";
        internal string Later => laterWar == null ? string.Empty : "。时" + laterWar.subject + "犹未已";

        internal bool Covers(ReignEvent item, bool opening)
        {
            if (item == null || item.year != (opening ? start : end)) return false;
            if (!opening && item.kind == ReignEvent.DIPLOMACY && ReignTag.Has(item.tag, ReignTag.StopWar)
                && !string.IsNullOrWhiteSpace(war.name))
                for (int seed = 0; seed < 3; seed++)
                    if (item.text == ChronicleEvents.WarEndText(war.name, seed)) return true;
            if (enemyName.Length == 0 || item.kind != ReignEvent.WAR && item.kind != ReignEvent.PLOT) return false;
            return Echo(item, enemyName, opening) || enemyName != opponent && Echo(item, opponent, opening);
        }

        private bool Echo(ReignEvent item, string name, bool opening)
        {
            string text = item.text ?? string.Empty;
            if (item.kind == ReignEvent.PLOT)
                return text == PlotCatalog.Find(opening ? "new_war" : "attacker_stop_war").Build(name);
            if (opening)
            {
                if (text == "王帅师伐" + name + "。") return true;
                for (int seed = 0; seed < 3; seed++)
                    if (text == ChronicleEvents.AttackText(name, seed) || text == ChronicleEvents.DefendText(name, seed)) return true;
                return false;
            }
            bool late = ReignTag.Has(item.tag, ReignTag.AfterDeath);
            if (late) text = text.Substring(text.IndexOf('，') + 1);
            int loss = text.IndexOf("。我折 ", StringComparison.Ordinal);
            if (loss >= 0) text = text.Substring(0, loss + 1);
            int stance = attacker ? ReignTitling.STANCE_ATTACKER : ReignTitling.STANCE_DEFENDER;
            if (country == null || country.outcome < 0) return false;
            return text == ReignTitling.WarEventText(name, stance, country.outcome, late)
                || text == ReignTitling.WarEventText(name, ReignTitling.STANCE_UNKNOWN, country.outcome, late);
        }

        internal bool Continuing(int year) => start > 0 && start < year
            && (end > 0 ? end > year : !war.ended && country?.settled != true);

        internal static List<WarThread> Weave(long countryId, ICollection<WarRecord> wars)
        {
            var threads = new List<WarThread>(wars.Count);
            foreach (WarRecord war in wars)
            {
                if (war == null) continue;
                WarParticipantRecord participant = war.ParticipantOf(countryId);
                bool principal = countryId == war.attackerKingdomId || countryId == war.defenderKingdomId;
                if (participant == null && !principal) continue;
                bool attacking = participant == null || participant.stance == ReignTitling.STANCE_UNKNOWN
                    ? IsWarSide(war.attackerIds, war.attackerKingdomId, countryId)
                    : participant.stance == ReignTitling.STANCE_ATTACKER;
                string enemy = (attacking ? war.defenderName : war.attackerName)?.Trim() ?? string.Empty;
                string other = RealmName.FromName(enemy);
                if (other == RealmName.FromName(WarCountryName(war, participant, countryId, false))) other = enemy;
                threads.Add(new WarThread
                {
                    war = war, country = participant, opponent = other, enemyName = enemy, attacker = attacking,
                    start = CountryHistoryReport.WarJoinYear(war, participant),
                    end = CountryHistoryReport.WarExitYear(war, participant),
                    subject = other.Length > 0 ? "与" + other + "之役" : ChronicleText.WarTitle(war.name)
                });
            }
            threads.Sort((left, right) => left.start != right.start ? left.start.CompareTo(right.start) : left.war.id.CompareTo(right.war.id));
            var active = new List<WarThread>();
            foreach (WarThread current in threads)
            {
                if (current.start <= 0 || current.subject.Length == 0) continue;
                active.RemoveAll(prior => prior.end > 0 && prior.end < current.start);
                foreach (WarThread prior in active)
                {
                    if (prior.opponent == current.opponent && !string.IsNullOrWhiteSpace(prior.war.name)
                        && !string.IsNullOrWhiteSpace(current.war.name) && prior.war.name != current.war.name)
                    {
                        prior.distinguish = current.distinguish = true;
                        prior.subject = ChronicleText.WarTitle(prior.war.name);
                        current.subject = ChronicleText.WarTitle(current.war.name);
                    }
                    if (!prior.Continuing(current.start) || prior.subject == current.subject) continue;
                    current.earlierWar = prior;
                    if (prior.end > 0 && current.Continuing(prior.end)) prior.laterWar = current;
                }
                if (current.end >= current.start || !current.war.ended && current.country?.settled != true) active.Add(current);
            }
            return threads;
        }
    }

    private sealed class CityNotices
    {
        private readonly Dictionary<(int, string), Queue<(int index, ReignEvent entry)>> echoes = new();

        internal CityNotices(List<ReignRecord> reigns)
        {
            for (int index = 0; index < reigns.Count; index++)
            {
                ReignRecord record = reigns[index];
                if (record?.events == null) continue;
                foreach (ReignEvent entry in record.events)
                {
                    if (entry == null || string.IsNullOrWhiteSpace(entry.text) || entry.text.Contains("→")) continue;
                    if (entry.kind != ReignEvent.TERRITORY && !ReignTag.Has(entry.tag, ReignTag.CityRevolt)) continue;
                    var key = (entry.year, entry.text);
                    if (!echoes.TryGetValue(key, out var items)) echoes[key] = items = new Queue<(int, ReignEvent)>();
                    items.Enqueue((index, entry));
                }
            }
        }

        internal IEnumerable<(int index, ReignEvent entry)> Remaining()
        {
            foreach (var queue in echoes.Values)
                foreach (var notice in queue) yield return notice;
        }

        internal (int index, ReignEvent entry) Take(CountryEvent item)
        {
            string kind = CountryHistoryReport.TransferKind(item);
            bool taking = item.kind == CountryEventKind.CityTaken;
            if (string.IsNullOrWhiteSpace(item.cityName) || kind != CityTransferKind.Capture
                && (kind != CityTransferKind.Rebellion || taking)) return (-1, null);
            for (int seed = 0; seed < 3; seed++)
            {
                string text = kind == CityTransferKind.Rebellion ? ChronicleEvents.CityRevoltText(item.cityName, seed)
                    : taking ? ChronicleEvents.CityTakenText(item.cityName, RealmName.FromName(item.newName), seed)
                    : ChronicleEvents.CityLostText(item.cityName, seed);
                if (echoes.TryGetValue((item.year, text), out var items) && items.Count > 0) return items.Dequeue();
            }
            return (-1, null);
        }
    }

    internal sealed class KingBook
    {
        private readonly List<ReignRecord> reigns;
        private readonly Dictionary<int, PolityView> dynasties = new Dictionary<int, PolityView>();
        private readonly Dictionary<int, List<ChronicleEntry>> additions = new Dictionary<int, List<ChronicleEntry>>();
        private readonly Dictionary<int, List<string>> inherited = new Dictionary<int, List<string>>();
        private readonly Dictionary<long, int> reignIndex = new Dictionary<long, int>();
        private readonly int[] ends;
        private readonly bool registered;
        internal readonly HashSet<ReignEvent> told = new HashSet<ReignEvent>();

        internal KingBook(KingdomLedger ledger, int currentYear, int onlyDynasty = 0)
        {
            reigns = Records(ledger);
            registered = IsRegisteredLedger(ledger);
            ends = new int[reigns.Count];
            for (int index = 0; index < reigns.Count; index++)
            {
                ReignRecord record = reigns[index];
                if (record == null) continue;
                ends[index] = ChronicleLayout.EndYear(reigns, index, currentYear, !registered);
                if (record.reignId >= 0) reignIndex[record.reignId] = index;
            }
            if (!registered) return;
            foreach (PolityView dynasty in LineageLedger.PolitiesOf(ledger.kingdomId))
            {
                dynasties[dynasty.index] = dynasty;
                if (onlyDynasty > 0 && dynasty.index != onlyDynasty) continue;
                foreach (var account in CountryHistoryReport.MilitaryAccounts(ledger.kingdomId, dynasty.index))
                {
                    int index = account.reignId >= 0 && reignIndex.TryGetValue(account.reignId, out int known)
                        ? known : AtYear(account.year);
                    if (index < 0 || reigns[index].dynastyIndex != dynasty.index || account.year <= 0
                        || account.year < reigns[index].year || account.year > ends[index]) continue;
                    AddEntry(index, account.year, account.text, int.MinValue / 2);
                }
            }
            foreach (WarThread thread in WarThread.Weave(ledger.kingdomId, LineageLedger.GetWarsForKingdom(ledger.kingdomId)))
                IndexWar(ledger.kingdomId, thread, onlyDynasty);
            IndexCities(ledger.kingdomId, onlyDynasty);
        }

        private int AtYear(int year)
        {
            if (year <= 0) return -1;
            for (int index = reigns.Count - 1; index >= 0; index--)
            {
                ReignRecord record = reigns[index];
                if (record == null || record.year <= 0 || record.year > year) continue;
                return ends[index] >= year ? index : -1;
            }
            return -1;
        }

        private void AddEntry(int index, int year, string text, int order)
        {
            if (!additions.TryGetValue(index, out List<ChronicleEntry> entries))
                additions[index] = entries = new List<ChronicleEntry>();
            entries.Add(new ChronicleEntry { year = year, dated = true, order = order + entries.Count, text = text.TrimEnd('。') + "。" });
        }

        private void IndexWar(long countryId, WarThread thread, int onlyDynasty)
        {
            WarRecord war = thread.war;
            WarParticipantRecord participant = thread.country;
            int start = thread.start;
            int end = thread.end;
            int first = participant != null && participant.reignId >= 0 && reignIndex.TryGetValue(participant.reignId, out int known)
                ? known : AtYear(start);
            int last = AtYear(end);
            string opponent = thread.opponent;
            string subject = thread.subject;
            if (start > 0 && first >= 0 && reigns[first].year <= start && start <= ends[first])
            {
                string opening = opponent.Length == 0 ? "参战" : "与" + opponent + "战";
                if (start == war.startYear && !war.startUnknown && opponent.Length > 0 && participant?.source != "WarJoin")
                {
                    if (countryId == war.attackerKingdomId && war.starterKingdomId == countryId) opening = "伐" + opponent;
                    if (countryId == war.defenderKingdomId && war.starterKingdomId >= 0 && war.starterKingdomId == war.attackerKingdomId)
                        opening = opponent + "人来伐";
                }
                if (opponent.Length == 0 && subject.Length > 0) opening = "参预" + subject;
                if (thread.distinguish && opponent.Length > 0) opening += "，役曰" + ChronicleText.Quoted(war.name);
                if (opening != "参战")
                {
                    string link = thread.Earlier;
                    if (link.Length > 0 && !opening.EndsWith("来伐", StringComparison.Ordinal)) link += "又";
                    AddEntry(first, start, link + opening, int.MinValue);
                    CoverWarEvents(first, thread, true);
                }
            }
            if (start > 0 && subject.Length > 0 && (end > 0 || (!war.ended && participant?.settled != true)))
            {
                for (int index = Math.Max(0, first + 1); index < reigns.Count; index++)
                {
                    ReignRecord successor = reigns[index];
                    if (successor == null || successor.year <= start) continue;
                    if (end > 0 && successor.year >= end) break;
                    if (!inherited.TryGetValue(index, out List<string> titles)) inherited[index] = titles = new List<string>();
                    titles.Add(subject);
                }
            }
            if (last < 0 || (onlyDynasty > 0 && reigns[last].dynastyIndex != onlyDynasty)) return;
            CoverWarEvents(last, thread, false);
            if (first >= 0 && first != last) CoverWarEvents(first, thread, false);
            string closing = CountryWarEndText(war, participant, countryId, reigns[last].realm, subject);
            AddEntry(last, end, closing + thread.Later, int.MaxValue / 2);
        }

        private void CoverWarEvents(int index, WarThread thread, bool opening)
        {
            ReignRecord record = reigns[index];
            if (record.events == null) return;
            foreach (ReignEvent item in record.events)
                if (thread.Covers(item, opening)) told.Add(item);
        }

        private void IndexCities(long countryId, int onlyDynasty)
        {
            IReadOnlyList<CountryEvent> source = LineageLedger.CountryEvents(countryId);
            var notices = new CityNotices(reigns);
            var selected = new List<CountryEvent>();
            var owners = new Dictionary<CountryEvent, int>();
            foreach (CountryEvent item in source)
            {
                if (item == null || item.year <= 0) continue;
                bool taking = item.kind == CountryEventKind.CityTaken;
                if (!taking && item.kind != CountryEventKind.CityLost) { selected.Add(item); continue; }
                if (item.relatedKingdomId < 0 && string.IsNullOrWhiteSpace(item.relatedKingdomName)
                    && item.cityWasCapital != true && string.IsNullOrEmpty(item.removalEvidence)) continue;
                var notice = notices.Take(item);
                int index = notice.index >= 0 ? notice.index : AtYear(item.year);
                if (index < 0 || reigns[index].year > item.year || ends[index] < item.year
                    || onlyDynasty > 0 && reigns[index].dynastyIndex != onlyDynasty) continue;
                if (notice.entry != null) told.Add(notice.entry);
                selected.Add(item);
                owners[item] = index;
            }
            foreach (var passage in CityPassages(reigns, selected))
                AddEntry(owners[passage.item], passage.item.year, passage.text, int.MaxValue / 4);
        }

        private ReignRecord Adjacent(int index, int offset)
        {
            int other = index + offset;
            if (other < 0 || other >= reigns.Count || reigns[other] == null) return null;
            ReignRecord prior = offset < 0 ? reigns[other] : reigns[index];
            ReignRecord next = offset < 0 ? reigns[index] : reigns[other];
            return prior.toId >= 0 && prior.toId == next.fromId && next.year >= prior.year ? reigns[other] : null;
        }

        private static string PersonalName(ReignRecord record, string surname)
        {
            string name = (record.toName ?? string.Empty).Trim();
            return !string.IsNullOrEmpty(surname) && name.Length > surname.Length && name.StartsWith(surname, StringComparison.Ordinal)
                ? name.Substring(surname.Length) : name;
        }

        internal static string Relation(ReignRecord record)
        {
            if (record.fromId < 0 || record.restored || record.accessionKind == AccessionKinds.DynastyFounded
                || AccessionKinds.IsUsurpation(record.accessionKind)) return string.Empty;
            string term = LineageReport.TryCorrectLegacyKinship(record, out KinshipResult kin) ? kin.term : record.relation;
            return KinTermText.Normalize(term ?? string.Empty) ?? string.Empty;
        }

        private static string ShortTitle(ReignRecord record)
        {
            string title = KingTitles.Compose(string.Empty, string.Empty, record.TitledPosthumous, record.ImperialTitle);
            return string.IsNullOrEmpty(title) ? record.toName ?? string.Empty : title;
        }

        internal string Heading(int index, string temple)
        {
            ReignRecord record = reigns[index];
            string who = temple == "太祖" ? temple : ShortTitle(record);
            return "《" + record.realm + who + "本纪》";
        }

        private string Descent(ReignRecord record, ReignRecord prior, string relation, string surname)
        {
            if (!registered || prior == null || string.IsNullOrEmpty(relation)) return string.Empty;
            if (!LineageLedger.Graph.TryGet(record.toId, out KinNode child) || child.father < 0
                || !LineageLedger.Graph.TryGet(child.father, out KinNode father) || string.IsNullOrEmpty(father.name)) return string.Empty;
            if (father.father != prior.toId || prior.toId < 0) return string.Empty;
            string name = father.name;
            if (surname.Length > 0 && name.Length > surname.Length && name.StartsWith(surname, StringComparison.Ordinal))
                name = name.Substring(surname.Length);
            int priorEnd = prior.deathYear > 0 ? prior.deathYear : prior.reignEndYear;
            return "父" + name + (father.deathYear > 0 && father.deathYear < priorEnd ? "，先卒" : string.Empty) + "。";
        }

        private static string ReignDate(ReignRecord record, int year, bool showEra)
        {
            int start = record.EventEraYear(year);
            if (start <= 0 || year < start || string.IsNullOrEmpty(record.EffectiveEra)) return "世元" + ChronicleText.Year(year);
            return ChronicleText.EraYear(showEra ? record.EffectiveEra : string.Empty, year, start);
        }

        private static string Disposition(ReignRecord record)
        {
            if (record.reignId < 0 || record.toId < 0) return string.Empty;
            foreach (var fact in LineageLedger.ReadBiographyTraits(record.toId))
            {
                if (fact.year != record.year || fact.source != "Office" || fact.officeKind != "Reign"
                    || fact.officeId != record.reignId) continue;
                if (TraitMask.Has(fact.mask, TraitMask.SunFace)) return "有天日之表。";
                if (TraitMask.Has(fact.mask, TraitMask.Mandate)) return "有天子气。";
                if (TraitMask.Has(fact.mask, TraitMask.Hegemon)) return "有霸王之气。";
                if (TraitMask.Has(fact.mask, TraitMask.Thrifty)) return "性勤俭。";
                if (TraitMask.Has(fact.mask, TraitMask.Honest)) return "为人诚实。";
            }
            return string.Empty;
        }

        private string Opening(int index, string temple, string surname, PolityView polity)
        {
            ReignRecord record = reigns[index];
            ReignRecord prior = Adjacent(index, -1);
            bool founder = polity != null && polity.index > 0 && polity.founderId >= 0 && polity.founderId == record.toId
                && polity.foundedYear == record.year;
            string cause = founder ? polity.foundingCause : string.Empty;
            bool lord = cause == DynastyFoundingCause.LordSuccession;
            string name = PersonalName(record, surname);
            string relation = Relation(record);
            string ancestor = prior == null ? record.fromName : prior.EffectiveTemple == "太祖" ? "太祖" : ShortTitle(prior);
            string title = ShortTitle(record);
            string intro = string.IsNullOrEmpty(record.EffectivePosthumous) ? record.toName : (temple == "太祖" ? temple : string.Empty) + title;
            if (name.Length > 0 && !string.IsNullOrEmpty(record.EffectivePosthumous)) intro += "，讳" + name;
            if (surname.Length > 0 && founder) intro += "，" + surname + "氏";
            if (lord) intro += "，初为领主";
            if (relation.Length > 0 && !string.IsNullOrEmpty(ancestor)) intro += "，" + ancestor + relation + "也";
            string descent = Descent(record, prior, relation, surname);
            var text = new StringBuilder();
            string disposition = registered && !record.restored ? Disposition(record) : string.Empty;
            if (!string.IsNullOrEmpty(intro) && (intro != record.toName || disposition.Length > 0))
                text.Append(intro).Append('。').Append(descent).Append(disposition).Append('\n');
            if (prior != null && prior.endKind == ReignEndKind.Death && prior.deathYear > 0 && prior.deathYear <= record.year)
            {
                if (!lord) text.Append(ReignDate(prior, prior.deathYear, true)).Append('，');
                text.Append(lord ? prior.realm + ShortTitle(prior) : ancestor);
                if (prior.deathForeignWarId >= 0 || prior.deathCause == ChronicleText.DeathCauseBattle) text.Append("战殁");
                else text.Append("崩").Append(string.IsNullOrEmpty(prior.deathCity) ? string.Empty : "于" + prior.deathCity);
                if (lord) text.Append("，绝嗣");
                text.Append('。');
                if (record.year == prior.deathYear + 1) text.Append("明年，");
                else if (record.year > prior.deathYear) text.Append("世元").Append(ChronicleText.Year(record.year)).Append('，');
            }
            else if (record.year > 0) text.Append("世元").Append(ChronicleText.YearLabel(record.year, 1)).Append('，');
            if (lord)
            {
                string old = string.IsNullOrEmpty(polity.prevPolityRealm) ? prior?.realm : polity.prevPolityRealm;
                text.Append("诸城共推").Append(name);
                text.Append(string.IsNullOrEmpty(old) ? "为王" : "，遂代" + old + "而立");
            }
            else if (record.fromId < 0 && !record.IsRebelLeader && !record.restored) text.Append(name).Append(founder ? "立" : "即位");
            else if (relation.Length > 0 && !record.IsRebelLeader && record.accessionKind != AccessionKinds.Provisional)
                text.Append(name).Append(record.degree == (int)KinDegree.Collateral ? "入继" : "嗣位");
            else text.Append(name).Append(AccessionPhrase(record, cause));
            bool newHouse = record.accessionKind == AccessionKinds.DynastyFounded || record.accessionKind == AccessionKinds.CoupFoundedDynasty || lord;
            if ((newHouse || founder) && !record.IsRebelLeader)
            {
                if (!string.IsNullOrEmpty(record.realm)) text.Append(newHouse ? "，改国号曰" : "，国号曰").Append(record.realm);
                if (!string.IsNullOrEmpty(record.reignCapital)) text.Append("，都").Append(record.reignCapital);
            }
            if (!string.IsNullOrEmpty(record.EffectiveEra) && record.eraStartYear < 0 && !record.IsRebelLeader)
                text.Append(newHouse || record.fromId < 0 ? "，建元" : "，改元").Append(record.EffectiveEra);
            text.Append('。');
            if (registered && record.regentId > 0L)
            {
                string regent = LineageLedger.Graph.TryGet(record.regentId, out KinNode guardian) ? guardian.name : null;
                text.Append(string.IsNullOrEmpty(regent) ? "置辅政。" : regent + "辅政。");
            }
            if (inherited.TryGetValue(index, out List<string> wars)) text.Append("时").Append(string.Join("、", wars)).Append("未已。");
            return text.ToString();
        }

        internal string Body(int index, string temple)
        {
            ReignRecord record = reigns[index];
            dynasties.TryGetValue(record.dynastyIndex, out PolityView polity);
            string surname = polity?.houseSurname ?? string.Empty;
            var text = new StringBuilder(Opening(index, temple, surname, polity));
            int end = ends[index];
            List<ChronicleEntry> entries = ChronicleLayout.ReignEntries(record, end, covered: told);
            if (additions.TryGetValue(index, out List<ChronicleEntry> extra))
            {
                entries.AddRange(extra);
                entries.Sort((left, right) => left.year == right.year ? left.order.CompareTo(right.order) : left.year.CompareTo(right.year));
            }
            int previousYear = -1;
            bool showEra = true;
            bool vacancy = false;
            foreach (ChronicleEntry entry in entries)
            {
                if (entry.kind == ReignEvent.ACCESSION && !record.IsRebelLeader && record.eraStartYear < 0
                    && !AccessionKinds.IsActiveCoup(record.accessionKind)) continue;
                if (entry.year == record.deathYear && entry.text == record.deathNarrative) continue;
                if (entry.year == end && entry.kind == ReignEvent.LAW && (entry.text == ChronicleEvents.InterregnumText()
                    || entry.text == ChronicleEvents.InterregnumText(1)))
                {
                    vacancy = true;
                    continue;
                }
                if (previousYear != entry.year)
                {
                    text.Append('\n').Append(ReignDate(record, entry.year, showEra)).Append('，');
                    previousYear = entry.year;
                    if (record.EventEraYear(entry.year) > 0) showEra = false;
                }
                text.Append(entry.text);
            }
            bool died = record.deathYear > 0 && record.deathYear == end && record.endKind == ReignEndKind.Death;
            if (died)
            {
                if (previousYear != end) text.Append('\n').Append(ReignDate(record, end, showEra)).Append('，');
                string subject = record.IsRebelLeader ? record.restorationRole : record.imperial ? "帝" : "王";
                text.Append(DeathInBook(record, subject, true));
                int duration = ChronicleText.ReignYears(record.year, end);
                if (duration > 0) text.Append("在位").Append(ChronicleEvents.CountText(duration)).Append("年。");
            }
            ReignRecord next = Adjacent(index, 1);
            if (vacancy && (next == null || next.year > end)) text.Append("国无主。");
            if (next != null && record.reignEndYear > 0 && next.year >= end && !next.IsRebelLeader
                && next.accessionKind != AccessionKinds.Provisional && !AccessionKinds.IsUsurpation(next.accessionKind))
            {
                if (next.year > end) text.Append(next.year == end + 1 ? "明年，" : "世元" + ChronicleText.Year(next.year) + "，");
                bool newHouse = next.accessionKind == AccessionKinds.DynastyFounded;
                text.Append(Relation(next)).Append(PersonalName(next, newHouse ? string.Empty : surname))
                    .Append(newHouse ? "代立" : next.restored ? "复位" : "立");
                if (next.eraStartYear < 0 && !string.IsNullOrEmpty(next.EffectiveEra)) text.Append("，改元").Append(next.EffectiveEra);
                text.Append('。');
            }
            if (died)
            {
                var honors = new List<string>();
                if (!string.IsNullOrEmpty(record.EffectivePosthumous)) honors.Add("谥曰" + record.EffectivePosthumous);
                if (!string.IsNullOrEmpty(temple)) honors.Add("庙号" + temple);
                if (honors.Count > 0) text.Append('\n').Append(string.Join("，", honors)).Append('。');
            }
            return text.ToString();
        }
    }
}
