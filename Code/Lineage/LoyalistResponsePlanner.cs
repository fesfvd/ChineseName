using System.Collections.Generic;
using Chinese_Name.utils;

namespace Chinese_Name.lineage
{
    /// <summary>按事发时的快照评议地方响应，结果供事务层执行。</summary>
    public static class LoyalistResponsePlanner
    {
        private const int LegalTitleBonus = 8;
        private const int FirstAppointmentBonus = 10;
        private const int PublicSupportMargin = 6;
        internal const int MaximumPersonalPrestige = 40;
        internal const int MaximumAuthoritySupport = MaximumPersonalPrestige + LegalTitleBonus + 20 + FirstAppointmentBonus;

        internal static int? AuthoritySupport(int? prestige, bool hasLegalTitle, int? kinship, bool? firstAppointed)
        {
            if (!prestige.HasValue && !hasLegalTitle && !kinship.HasValue && firstAppointed != true) return null;
            return System.Math.Max(0, System.Math.Min(MaximumPersonalPrestige, prestige ?? 0)) +
                (hasLegalTitle ? LegalTitleBonus : 0) + (kinship ?? 0) +
                (firstAppointed == true ? FirstAppointmentBonus : 0);
        }

        public enum Side { None, Court, Opposition }
        public enum Participation { None, Court, Opposition, Other, Unknown }
        public enum ResponseAction { Watch, VoiceSupport, TakeArms }
        public enum SupportReason
        {
            DuplicateCity, NoLivingLeader, NoEligibleTarget, CommitmentTargetUnavailable,
            InsufficientEvidence, NarrowMargin, Commitment, ScoreLead, LoyaltyPreference
        }
        public enum ActionReason
        {
            NoSupport, NoTroops, TroopsUnknown, CannotMobilize, AlreadyParticipating,
            AssignedElsewhere, ParticipationUnknown, Ready
        }

        public sealed class Candidate
        {
            public long ActorId { get; }
            public int? PersonalPrestige { get; }
            public bool HasLegalTitle { get; }
            public bool Eligible { get; }

            // HasLegalTitle 合并旧君在位名分与法定首顺位，同一个人最多加一次。
            public Candidate(long actorId, int? personalPrestige, bool hasLegalTitle, bool eligible = true)
            {
                ActorId = actorId;
                PersonalPrestige = personalPrestige;
                HasLegalTitle = hasLegalTitle;
                Eligible = eligible;
            }
        }

        public readonly struct SupportEvidence
        {
            public int? Kinship { get; }
            public bool FirstAppointed { get; }
            public int? PersonalFactors { get; }
            public int? Reach { get; }
            public int? ActionModifier { get; }

            internal static SupportEvidence Legacy(int? prestige, bool closeKin, bool appointed) =>
                new SupportEvidence(personalFactors: (prestige ?? 0) + (closeKin ? 6 : 0) + (appointed ? 4 : 0),
                    reach: null);

            public SupportEvidence(int? kinship = null, bool firstAppointed = false,
                int? personalFactors = 0, int? reach = 100, int? actionModifier = 0)
            {
                Kinship = kinship;
                FirstAppointed = firstAppointed;
                PersonalFactors = personalFactors;
                Reach = reach;
                ActionModifier = actionModifier;
            }
        }

        public sealed class City
        {
            public long CityId { get; }
            public long LeaderId { get; }
            public bool LeaderAlive { get; }
            public int? AvailableTroops { get; }
            public Side Commitment { get; }
            public Participation Participation { get; }
            public SupportEvidence CourtSupport { get; }
            public SupportEvidence OppositionSupport { get; }
            public bool CanMobilize { get; }
            public Side LoyaltyPreference { get; }

            // 主谋同党由采集者冻结为对主谋所在一方的 Commitment。
            public City(long cityId, long leaderId, int? availableTroops, Side commitment = Side.None,
                Participation participation = Participation.None, SupportEvidence courtSupport = default,
                SupportEvidence oppositionSupport = default, bool leaderAlive = true, bool canMobilize = true,
                Side loyaltyPreference = Side.None)
            {
                CityId = cityId;
                LeaderId = leaderId;
                AvailableTroops = availableTroops;
                Commitment = commitment;
                Participation = participation;
                CourtSupport = courtSupport;
                OppositionSupport = oppositionSupport;
                LeaderAlive = leaderAlive;
                CanMobilize = canMobilize;
                LoyaltyPreference = loyaltyPreference;
            }

            internal City WithAvailableTroops(int? troops) => new City(CityId, LeaderId, troops, Commitment,
                Participation, CourtSupport, OppositionSupport, LeaderAlive, CanMobilize, LoyaltyPreference);
        }

        public sealed class CityResponse
        {
            public long CityId { get; }
            public long? LeaderId { get; }
            public Side SupportedSide { get; }
            public long? SupportedActorId { get; }
            public SupportReason SupportReason { get; }
            public ResponseAction Action { get; }
            public ActionReason ActionReason { get; }
            public long? CourtScore { get; }
            public long? OppositionScore { get; }

            internal CityResponse(long cityId, long? leaderId, SupportReason reason,
                Side supportedSide = Side.None, long? supportedActorId = null,
                ResponseAction action = ResponseAction.Watch, ActionReason actionReason = ActionReason.NoSupport,
                long? courtScore = null, long? oppositionScore = null)
            {
                CityId = cityId;
                LeaderId = leaderId;
                SupportedSide = supportedSide;
                SupportedActorId = supportedActorId;
                SupportReason = reason;
                Action = action;
                ActionReason = actionReason;
                CourtScore = courtScore;
                OppositionScore = oppositionScore;
            }
        }

        /// <summary>
        /// Court 是已经在位的一方。宫变后 Opposition 由调用方提供生还且可复位的旧君，
        /// 或旧君已死时另有法定依据且不同于新君的目标。地方兵变中 Court 为旧朝，
        /// Opposition 为该场既有争位战的目标。缺少目标时传 null。
        /// </summary>
        public static IReadOnlyList<CityResponse> Plan(Candidate court, Candidate opposition, IReadOnlyList<City> cities)
        {
            if (!IsEligible(court)) court = null;
            if (!IsEligible(opposition) || opposition.ActorId == court?.ActorId) opposition = null;

            var plans = new List<CityResponse>(cities.Count);
            var citySlots = new Dictionary<long, int>(cities.Count);
            foreach (var city in cities)
            {
                if (citySlots.TryGetValue(city.CityId, out int slot))
                {
                    plans[slot] = new CityResponse(city.CityId, null, SupportReason.DuplicateCity);
                    continue;
                }

                citySlots.Add(city.CityId, plans.Count);
                plans.Add(EvaluateCity(court, opposition, city));
            }
            return plans.AsReadOnly();
        }

        private static bool IsEligible(Candidate person) => person != null && person.ActorId >= 0 && person.Eligible;

        internal static CityResponse PlanCity(Candidate court, Candidate opposition, City city)
        {
            if (!IsEligible(court)) court = null;
            if (!IsEligible(opposition) || opposition.ActorId == court?.ActorId) opposition = null;
            return EvaluateCity(court, opposition, city);
        }

        private static CityResponse EvaluateCity(Candidate court, Candidate opposition, City city)
        {
            if (city.LeaderId < 0 || !city.LeaderAlive)
                return new CityResponse(city.CityId, null, SupportReason.NoLivingLeader);

            long? courtScore = Score(court, city.CourtSupport);
            long? oppositionScore = Score(opposition, city.OppositionSupport);
            Side side = city.Commitment;
            SupportReason reason;
            if (side != Side.None)
            {
                reason = SupportReason.Commitment;
                if ((side == Side.Court ? court : opposition) == null)
                {
                    side = Side.None;
                    reason = SupportReason.CommitmentTargetUnavailable;
                }
            }
            else if (city.LoyaltyPreference != Side.None &&
                (city.LoyaltyPreference == Side.Court ? court : opposition) != null)
            {
                side = city.LoyaltyPreference;
                reason = SupportReason.LoyaltyPreference;
            }
            else if (!courtScore.HasValue && !oppositionScore.HasValue)
            {
                reason = SupportReason.NoEligibleTarget;
            }
            else if (courtScore.HasValue && oppositionScore.HasValue)
            {
                long margin = courtScore.Value - oppositionScore.Value;
                if (margin >= PublicSupportMargin) side = Side.Court;
                if (margin <= -PublicSupportMargin) side = Side.Opposition;
                reason = side == Side.None ? SupportReason.NarrowMargin : SupportReason.ScoreLead;
            }
            else
            {
                // 仅存一方时，同一公开门槛也要求有足够的正面证据。
                if (courtScore >= PublicSupportMargin) side = Side.Court;
                if (oppositionScore >= PublicSupportMargin) side = Side.Opposition;
                reason = side == Side.None ? SupportReason.InsufficientEvidence : SupportReason.ScoreLead;
            }

            if (side == Side.None)
                return new CityResponse(city.CityId, city.LeaderId, reason, courtScore: courtScore, oppositionScore: oppositionScore);

            var (action, actionReason) = DecideAction(city, side, opposition != null && court != null);
            return new CityResponse(city.CityId, city.LeaderId, reason, side,
                side == Side.Court ? court.ActorId : opposition.ActorId, action, actionReason, courtScore, oppositionScore);
        }

        private static long? Score(Candidate person, SupportEvidence support)
        {
            if (person == null) return null;
            long score = (long)(LocalOfficeLoyaltyCore.LocalPrestige(person.PersonalPrestige, support.Reach) ?? 0) +
                (support.PersonalFactors ?? 0) + (support.ActionModifier ?? 0) + (support.Kinship ?? 0);
            if (person.HasLegalTitle) score += LegalTitleBonus;
            if (support.FirstAppointed) score += FirstAppointmentBonus;
            return score;
        }

        internal static bool HasKnownSupport(Candidate candidate, SupportEvidence evidence) =>
            IsEligible(candidate) && (candidate.HasLegalTitle || candidate.PersonalPrestige.HasValue && evidence.Reach.HasValue ||
                evidence.Kinship > 0 || evidence.FirstAppointed || evidence.PersonalFactors.HasValue);

        internal static long? LocalSupportMargin(Candidate court, SupportEvidence courtSupport,
            Candidate challenger, SupportEvidence challengerSupport, int cityLoyalty, bool opposesCourt = false)
        {
            if (!HasKnownSupport(challenger, challengerSupport)) return null;
            long challengerScore = Score(challenger, challengerSupport).Value;
            if (opposesCourt) return challengerScore >= PublicSupportMargin ? challengerScore : null;
            long margin = challengerScore - (IsEligible(court) ? Score(court, courtSupport).Value : 0);
            // 安稳环境提高公开倒戈门槛，城市忠诚不写入个人分或候选分。
            int threshold = cityLoyalty < 0 ? PublicSupportMargin : 2 * PublicSupportMargin;
            return margin >= threshold ? margin : null;
        }

        private static (ResponseAction, ActionReason) DecideAction(City city, Side side, bool hasOpponent)
        {
            switch (city.Participation)
            {
                case Participation.Court:
                case Participation.Opposition:
                    bool sameSide = (city.Participation == Participation.Court) == (side == Side.Court);
                    return sameSide ? (ResponseAction.VoiceSupport, ActionReason.AlreadyParticipating)
                        : (ResponseAction.Watch, ActionReason.AssignedElsewhere);
                case Participation.Other:
                    return (ResponseAction.Watch, ActionReason.AssignedElsewhere);
                case Participation.Unknown:
                    return (ResponseAction.VoiceSupport, ActionReason.ParticipationUnknown);
            }
            if (!city.AvailableTroops.HasValue)
                return (ResponseAction.VoiceSupport, ActionReason.TroopsUnknown);
            if (city.AvailableTroops.Value <= 0)
                return (ResponseAction.VoiceSupport, ActionReason.NoTroops);
            if (!city.CanMobilize || !hasOpponent)
                return (ResponseAction.VoiceSupport, ActionReason.CannotMobilize);
            return (ResponseAction.TakeArms, ActionReason.Ready);
        }
    }
}
