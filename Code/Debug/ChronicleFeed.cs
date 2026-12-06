using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.utils;
using Newtonsoft.Json;

namespace Chinese_Name.debug;

/// <summary>
/// 原版世界播报的史官接管层：一条只管记账，一条只管显示。
///
///   1. Observe —— 挂在 WorldLogMessageExtensions.add 之后，把「有主之国」的播报登记进该王当前的本纪；
///   2. Render  —— 挂在 getFormatedText 之前，开关打开时把同一条播报的白话换成文言。
///
/// 为什么不读本地化文本：原版显示是 locale id 加替换器拼出来的白话，取它就得连带拖进
/// LocalizedTextManager 与整张资产表；这里只用 asset_id 与 special1..3 这些落盘字段，
/// 于是读档、换语言、模拟器推演读到的都是同一句文言。
///
/// 为什么战事胜负不在这里记：原版没有「某战获胜」的 asset，胜负早已由 KingdomWarPatch →
/// LineageLedger.RecordWarOutcome → ReignTitling.AddWarEvent 记成 kind=war 的文言。
/// 播报是事后公告，再记一遍就成了同一件事两行账，所以只做显示接管、不重记。
/// </summary>
internal static class ChronicleFeed
{
    /// <summary>灾异播报的 id 前缀：WorldLog.logDisaster 直接把 DisasterAsset.world_log 当 asset_id 用。</summary>
    private const string DisasterPrefix = "disaster_";
    private const string RebellionFoundingMarker = "cn_rebellion_founding_v1:";
    private const string AccessionSnapshotMarker = "cn_acc_v1:";
    private const string RebellionEraUnrecorded = "旧朝纪年失载";

    private sealed class RebellionFounding
    {
        public string formerRealm, era, initiator, founder;
        public bool selfFounded, restorationBanner, clearing;
    }

    private sealed class AccessionSnapshot
    {
        public string realm, oldRealm, kingName, era, accessionKind, foundingCause, restorationRole;
        public string coupIdentity, coupVictim, localDate;
        public bool imperial, restored, collateral, coupKill;
    }

    private static string L(string key, string fallback)
    {
#if !LEDGER_SIM
        if (!string.IsNullOrEmpty(key) && LocalizedTextManager.stringExists(key))
        {
            string value = LocalizedTextManager.getText(key);
            if (!string.IsNullOrEmpty(value)) return value;
        }
#endif
        return fallback;
    }

    // 原版 kingdom_new 的 special2/3 不参与原版格式化，随同一条消息入库。
    internal static void AttachRebellionFounding(WorldLogMessage message, string city, string formerRealm,
        string era, string initiator, string founder, bool selfFounded, bool restorationBanner,
        bool clearing = false)
    {
        string payload = JsonConvert.SerializeObject(new RebellionFounding
        {
            formerRealm = formerRealm, era = era, initiator = initiator, founder = founder,
            selfFounded = selfFounded, restorationBanner = restorationBanner, clearing = clearing
        });
        message.special2 = city;
        message.special3 = RebellionFoundingMarker + payload;
    }

    /// <summary>
    /// 冻结即位轻快照进原版 king_new 的空闲字段 special3，保证读档重渲染回放不回查实时账本。
    /// </summary>
    internal static void AttachAccessionSnapshot(WorldLogMessage message, ReignRecord record,
        string oldRealm = null, string foundingCause = null, CoupAttempt attempt = null,
        string localDate = null)
    {
        if (message == null || record == null || message.asset_id != "king_new") return;
        string realm = !string.IsNullOrEmpty(record.realm) ? record.realm : RealmOf(message.special1);
        string snapOld = !string.IsNullOrEmpty(oldRealm) ? oldRealm : string.Empty;
        string snapCause = !string.IsNullOrEmpty(foundingCause) ? foundingCause : string.Empty;
        if ((snapOld.Length == 0 || snapCause.Length == 0) && message.kingdom != null)
        {
            List<PolityView> polities = LineageLedger.PolitiesOf(message.kingdom.getID());
            PolityView matched = polities.Find(p => p != null && p.index == record.dynastyIndex);
            if (matched != null)
            {
                if (snapOld.Length == 0) snapOld = matched.prevPolityRealm ?? string.Empty;
                if (snapCause.Length == 0) snapCause = matched.foundingCause ?? string.Empty;
            }
        }
        if (attempt == null && record.coupAttemptId >= 0L)
            LineageLedger.TryGetCoupAttempt(record.coupAttemptId, out attempt);

        var snap = new AccessionSnapshot
        {
            realm = realm,
            oldRealm = snapOld,
            kingName = Name(record.toName, Name(message.special2, "其君")),
            era = record.EffectiveEra ?? string.Empty,
            accessionKind = record.accessionKind ?? string.Empty,
            foundingCause = snapCause,
            restorationRole = record.restorationRole ?? string.Empty,
            imperial = record.imperial,
            restored = record.restored,
            collateral = IsCollateral(record.relation),
            coupKill = attempt != null && attempt.killPredecessor,
            coupIdentity = attempt?.instigatorIdentity ?? string.Empty,
            coupVictim = attempt?.targetTitle ?? string.Empty,
            localDate = localDate ?? string.Empty
        };
        message.special3 = AccessionSnapshotMarker + JsonConvert.SerializeObject(snap);
    }

    private static bool HasAccessionSnapshot(WorldLogMessage message) =>
        message != null && message.asset_id == "king_new"
        && (message.special3?.StartsWith(AccessionSnapshotMarker, StringComparison.Ordinal) ?? false);

    private static AccessionSnapshot ReadAccessionSnapshot(WorldLogMessage message)
    {
        try { return JsonConvert.DeserializeObject<AccessionSnapshot>(message.special3.Substring(AccessionSnapshotMarker.Length)); }
        catch (JsonException) { return null; }
    }

    internal static string RebellionEra(Kingdom formerKingdom, int year)
    {
        if (LineageLedger.TryGetReigningRecord(formerKingdom, out ReignRecord reign)
            && !reign.IsRebelLeader && !string.IsNullOrWhiteSpace(reign.EffectiveEra)
            && reign.EraYear > 0 && year >= reign.EraYear)
            return ChronicleText.EraYear(reign.EffectiveEra, year, reign.EraYear);
        if (formerKingdom?.data != null && LineageLedger.TryGetCountry(formerKingdom.getID(), out CountryRecord country))
        {
            DynastyRecord dynasty = country.Current();
            if (dynasty != null && !dynasty.inferred && dynasty.foundedYear > 0 && year >= dynasty.foundedYear)
                return "旧朝" + ChronicleText.YearLabel(year, dynasty.foundedYear);
        }
        return RebellionEraUnrecorded;
    }

    private static bool HasRebellionFounding(WorldLogMessage message) =>
        message.asset_id == "kingdom_new"
        && (message.special3?.StartsWith(RebellionFoundingMarker, StringComparison.Ordinal) ?? false);

    private static string RebellionFoundingText(WorldLogMessage message, RebellionFounding facts,
        out string localDate)
    {
        string city = Name(message.special2, "失名之城");
        string realm = Name(facts.formerRealm, "旧国");
        string era = Name(facts.era, RebellionEraUnrecorded);
        localDate = era == RebellionEraUnrecorded ? era : realm + era;
        string initiator = Name(facts.initiator, "有一人");
        string newRealm = Nation(message.special1);
        if (facts.restorationBanner)
        {
            string first = realm + initiator + "于" + city + "起兵";
            string founding = facts.selfFounded
                ? "，自立"
                : "；" + Name(facts.founder, "继起者") + "立国";
            return first + founding + "，号" + message.special1 + "。";
        }
        if (facts.clearing)
        {
            if (facts.selfFounded)
                return string.Format(L("cn_wl_rebellion_clearing", "{0}宗室{1}以清君侧为名，起兵于{2}，自立为「{3}」。"),
                    realm, initiator, city, newRealm);
            return string.Format(L("cn_wl_rebellion_clearing_other", "{0}宗室{1}以清君侧为名，起兵于{2}；{3}立国，国号「{4}」。"),
                realm, initiator, city, Name(facts.founder, "继起者"), newRealm);
        }
        if (facts.selfFounded)
            return string.Format(L("cn_wl_rebellion_ordinary", "{0}将{1}据{2}起兵自立，国号「{3}」。"),
                realm, initiator, city, newRealm);
        return string.Format(L("cn_wl_rebellion_ordinary_other", "{0}将{1}据{2}起兵；{3}立国，国号「{4}」。"),
            realm, initiator, city, Name(facts.founder, "继起者"), newRealm);
    }

    internal static string CoupFailedBroadcastText(string pRealm, string pActor)
    {
        return string.Format(L("cn_wl_coup_failed", "{0}臣{1}图谋不轨，事败伏诛。"),
            Nation(pRealm), Name(pActor, "叛臣"));
    }

    internal static string RestorationSucceededBroadcastText(string pArmy, string pFounder, string pOldRealm, string pEra)
    {
        string eraClause = string.IsNullOrEmpty(pEra) ? string.Empty : string.Format(L("cn_wl_era_clause", "，改元{0}"), pEra);
        return string.Format(L("cn_wl_restoration_succeeded", "{0}大破强敌，宗室{1}奉先王社稷，复立「{2}」{3}。"),
            Name(pArmy, "义军"), Name(pFounder, "宗室"), Nation(pOldRealm), eraClause);
    }

    internal static string RestorationPeaceBroadcastText(string pArmy)
    {
        return string.Format(L("cn_wl_restoration_peace", "{0}与敌讲和罢兵，故国正统终未得复。"),
            Name(pArmy, "义军"));
    }

    internal static string RestorationWithdrawnBroadcastText(string pKing, string pOldRealm, string pNewRealm)
    {
        return string.Format(L("cn_wl_restoration_withdrawn", "{0}既非「{1}」之宗室，遂去复国之号，改立新朝曰「{2}」。"),
            Name(pKing, "其君"), Nation(pOldRealm), Nation(pNewRealm));
    }

    internal static string AnnexedBroadcastText(string pRealm, string pNeighbor)
    {
        return string.Format(L("cn_wl_annexed", "{0}绝嗣无主，百姓举城归附「{1}」，国遂除。"),
            Nation(pRealm), Nation(pNeighbor));
    }

    internal static string PartitionDissolvedBroadcastText(string pRealm)
    {
        return string.Format(L("cn_wl_partition_dissolved", "{0}久无君，王纲解纽，诸城各自自立，国遂除。"),
            Nation(pRealm));
    }

    /// <summary>
    /// asset_id → 编年 kind。表里没有的一律交还原版（返回 false）：
    /// 宁可漏记，也不把没读懂语义的播报硬塞进某一类。
    /// </summary>
    private static readonly Dictionary<string, string> KindMap = new Dictionary<string, string>
    {
        { "king_new", ReignEvent.ACCESSION },
        { "kingdom_royal_clan_new", ReignEvent.LAW },
        { "kingdom_royal_clan_changed", ReignEvent.LAW },
        { "kingdom_royal_clan_dead", ReignEvent.LAW },
        { "king_dead", ReignEvent.LAW },
        { "king_killed", ReignEvent.LAW },
        { "king_left", ReignEvent.LAW },
        { "king_fled_city", ReignEvent.LAW },
        { "king_fled_capital", ReignEvent.LAW },
        { "diplomacy_war_started", ReignEvent.WAR },
        { "diplomacy_war_ended", ReignEvent.DIPLOMACY },
        { "total_war_started", ReignEvent.DIPLOMACY },
        { "alliance_new", ReignEvent.DIPLOMACY },
        { "alliance_dissolved", ReignEvent.DIPLOMACY },
        { "log_city_revolted", ReignEvent.REVOLT },
        { "kingdom_fractured", ReignEvent.REVOLT },
        { "kingdom_shattered", ReignEvent.REVOLT },
        { "city_new", ReignEvent.BUILD },
        { "city_destroyed", ReignEvent.PEOPLE },
        { "kingdom_destroyed", ReignEvent.WAR },
        { "kingdom_new", ReignEvent.LAW }
    };

    /// <summary>
    /// 灾异 asset_id → 一句灾异。原版这些条目多数没有 text_replacer，special1 是肇事者名字
    /// （远龙、妖巫之类）而非灾名，直接拼进句里会读成「某某为祸某某」，所以按 id 另给一句。
    ///
    /// 两条硬约束（CHRONICLE_VOICE §四 G 组）：
    /// 1. **换外衣不换本体**。原版那些东西是有本体属性的——会杀人的凶物（寒冰恶魔、炎魔、
    ///    雪人、南瓜、远地之龙）、有形之怪（畸形怪、血肉、肉瘤）、起于人的邪术（法师、亡灵巫师）、
    ///    天象（地震、陨石、龙卷、热浪）、疫（疯狂念头）。凶物不许写成天气，天气不许写成凶物，
    ///    四类互不串门。曾把寒冰恶魔写成「大寒」，等于把会挑人杀的东西降格成气候。
    /// 2. **成对的素材成对写**：寒冰恶魔与炎魔是同一层级的一对（冰煞／火煞）。
    ///
    /// 模板占位：`{地}` 为地名，`{于地}` 为「于＋地名」整段（无地名时连「于」一起消失）。
    /// </summary>
    private static readonly Dictionary<string, string> DisasterNames = new Dictionary<string, string>
    {
        { "disaster_tornado", "{地}大风，拔木毁屋" },
        { "disaster_meteorite", "有星陨{于地}，光烛四野" },
        { "disaster_hellspawn", "{地}火煞起，焚其庐舍" },
        { "disaster_earthquake", "{地}地动，屋舍倾颓" },
        { "disaster_greg_abominations", "{地}出异兽，状诡，噬人" },
        { "disaster_ice_ones", "{地}冰煞至，人畜冻毙" },
        { "disaster_sudden_snowman", "{地}雪妖出，近之则僵" },
        { "disaster_garden_surprise", "{地}瓜田生妖，食人禾稼" },
        { "disaster_dragon_from_farlands", "{地}孽龙出，焚其城郭" },
        { "disaster_bandits", "群盗起{于地}，掠乡里" },
        { "disaster_alien_invasion", "妖星坠{于地}，化为异类焚掠" },
        { "disaster_biomass", "{地}地生异肉，蔓衍食人" },
        { "disaster_tumor", "{地}巨瘤破土，近之者病" },
        { "disaster_heatwave", "{地}亢旱，河渠尽涸" },
        { "disaster_evil_mage", "妖人作乱{于地}，纵火焚城" },
        { "disaster_underground_necromancer", "{地}地出妖人，驱尸为乱" },
        { "disaster_mad_thoughts", "狂疾流行{于地}，人相攻杀" }
    };

    /// <summary>
    /// 灾异成句：模板 + 地名。未收录的 asset_id 兜底「灾异」并打日志——
    /// 静默兜底是这张表长期补不上的原因，新灾一出就该在日志里看见。
    /// </summary>
    internal static string DisasterLine(string pAssetId, string pCity)
    {
        string template;
        if (string.IsNullOrEmpty(pAssetId) || !DisasterNames.TryGetValue(pAssetId, out template))
        {
            UnityEngine.Debug.LogWarning("[CN_Chronicle] 未收录的灾异 asset_id：" + pAssetId);
            template = L("cn_wl_disaster_fallback", "灾异");
        }
        else
        {
            template = L("cn_wl_" + pAssetId, template);
        }

        string city = (pCity ?? string.Empty).Trim();
        // 先换 {于地} 再换 {地}：前者含后者字形，顺序反了会留下半截「于」。
        return template
            .Replace("{于地}", city.Length > 0 ? "于" + city : string.Empty)
            .Replace("{地}", city);
    }

    /// <summary>
    /// asset_id → kind。未识别的返回 false，调用方继续走原版。
    /// 灾异是前缀匹配：WorldLogLibrary 里它们是一族克隆资产，日后加了新灾，
    /// 只要还叫 disaster_* 就会自动归到 DISASTER，不必回来改表。
    /// </summary>
    internal static bool TryMapKind(string pAssetId, out string pKind)
    {
        pKind = string.Empty;
        if (string.IsNullOrEmpty(pAssetId)) return false;

        if (IsDisaster(pAssetId))
        {
            pKind = ReignEvent.DISASTER;
            return true;
        }

        string mapped;
        if (KindMap.TryGetValue(pAssetId, out mapped))
        {
            pKind = mapped;
            return true;
        }
        return false;
    }

    /// <summary>原版播报 → 机器标签。只给谥法统计用，未识别的返回 None。</summary>
    private static int TagFor(string pAssetId, string pKind)
    {
        switch (pAssetId)
        {
            case "city_new": return ReignTag.NewCity;
            case "log_city_revolted": return ReignTag.CityRevolt;
            case "kingdom_fractured":
            case "kingdom_shattered": return ReignTag.CivilWar;
            case "alliance_new": return ReignTag.AllianceCreate;
            case "alliance_dissolved": return ReignTag.AllianceDestroy;
            case "diplomacy_war_ended": return ReignTag.StopWar;
            default:
                return pKind == ReignEvent.DISASTER ? ReignTag.OtherDisaster : ReignTag.None;
        }
    }

    /// <summary>
    /// 采一条播报进账本；返回是否真的落了账。
    ///
    /// 取不到 king 的播报（外交、联盟、灾异）不入账：本纪是「某王在位时的事」，
    /// 没有在位者就没有挂载点。这类只由 Render 接管显示，不动数据。
    /// </summary>
    internal static bool Observe(WorldLogMessage pMessage)
    {
        if (pMessage == null) return false;

        Kingdom kingdom = pMessage.kingdom;
        if (kingdom == null) return false;

        string kind;
        if (!TryMapKind(pMessage.asset_id, out kind)) return false;

        // 年份单一来源：Observe 与 Render 都走 YearOf（消息自带 timestamp），
        // 同一条播报的记账年与显示年才一致，读档回放也不会被「今天」改写。
        int year = YearOf(pMessage);
        string asset = pMessage.asset_id ?? string.Empty;
        int tag = TagFor(asset, kind);

        // 只有即位要用账本判「复国 / 旁支入继 / 改朝 / 篡位」，并顺手把轻快照冻结进 special3。
        ReignRecord record = null;
        if (kind == ReignEvent.ACCESSION)
        {
            LineageLedger.TryGetReigningRecord(kingdom, out record);
            if (record != null && !HasAccessionSnapshot(pMessage))
                AttachAccessionSnapshot(pMessage, record);
        }

        string text = Compose(pMessage, record, out _);
        if (string.IsNullOrEmpty(text)) return false;

        // 即位另有正路：RecordAccession → ReignTitling.Grant 已写过 ACCESSION。
        // 这里只在账本缺这一笔时补，否则同一句「即位」会出现两行。
        if (kind == ReignEvent.ACCESSION && ChronicleEvents.HasEvent(kingdom, year, kind)) return false;

        // 死亡播报：removeKing() 已把 king 置空。优先挂到死亡作用域冻结的那一任
        // （身份确定，不看姓名）；没有作用域时退回消息身份键，最后才按死者名找最近一任。
        if (asset == "king_dead" || asset == "king_killed")
        {
            ReignRecord deceased = ChronicleDeath.Active ? ChronicleDeath.Record : null;
            if (deceased == null) TryDeceasedRecord(pMessage, out deceased);
            if (deceased != null)
                return ChronicleEvents.Register(deceased, year, kind, text, tag);

            return ChronicleEvents.RegisterForDeceased(kingdom, pMessage.special2, year, kind, text, tag);
        }

        // 国体事件：有活王挂当前王，无王也值得记，退账本最后一任。
        if (asset == "kingdom_royal_clan_dead" || asset == "kingdom_destroyed"
            || asset == "kingdom_fractured" || asset == "kingdom_shattered")
        {
            ReignRecord current;
            if (LineageLedger.TryGetReigningRecord(kingdom, out current))
                return ChronicleEvents.Register(current, year, kind, text, tag);
            return ChronicleEvents.RegisterToLastRecord(kingdom, year, kind, text, tag);
        }

        // 公族新建/更替发生在 setKing 内部，此时新王的记录还没建；先挂起，建好再落。
        if (asset == "kingdom_royal_clan_new" || asset == "kingdom_royal_clan_changed")
        {
            ReignRecord current;
            if (LineageLedger.TryGetReigningRecord(kingdom, out current))
                return ChronicleEvents.Register(current, year, kind, text, tag);
            return ChronicleEvents.QueuePending(kingdom, year, kind, text, tag);
        }

        return ChronicleEvents.Register(kingdom, year, kind, text, tag);
    }

    /// <summary>
    /// 接管显示文本：仅当开关打开且该 asset 有文言模板时返回 true，pText 为整句。
    ///
    /// 这里刻意不查账本（也就不传 ReignRecord）：HistoryHud 会把读档前的旧播报重新排版，
    /// 若按「今天」的账本状态给旧行补「复国」「入继大统」，等于用后来事改写当年事。
    /// 年份也优先按消息自带的 timestamp 换算，理由同上。
    /// </summary>
    internal static bool Render(WorldLogMessage pMessage, out string pText)
    {
        pText = null;
        if (!LineageRules.CHRONICLE_TAKEOVER) return false;
        if (pMessage == null) return false;
        if (!TryMapKind(pMessage.asset_id, out _)) return false;

        int year = YearOf(pMessage);
        string sentence = Compose(pMessage, null, out string localDate);
        if (string.IsNullOrEmpty(sentence)) return false;

        string date = L("cn_wl_world_era_prefix", "世元") + ChronicleEvents.YearText(year);
        if (!string.IsNullOrEmpty(localDate)) date = date + "（" + localDate + "）";
        pText = date + "，" + sentence;
        return true;
    }

    private static RebellionFounding ReadRebellionFounding(WorldLogMessage message)
    {
        try { return JsonConvert.DeserializeObject<RebellionFounding>(message.special3.Substring(RebellionFoundingMarker.Length)); }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// 播报年份的唯一来源：Observe 记账与 Render 显示都调这里，不许再各写一套。
    /// 优先用消息自带的 timestamp 换算（新消息的 timestamp 即当前年，旧消息回放仍是当年）；
    /// 只有 timestamp 缺失（0，如手工构造的消息）才退回当前年。
    /// </summary>
    private static int YearOf(WorldLogMessage pMessage)
    {
        return pMessage.timestamp > 0 ? Date.getYear(pMessage.timestamp) : Date.getCurrentYear();
    }

    /// <summary>
    /// 播报变体的稳定种子：国 + 当事人 + 年 + 事件种类（asset_id）。
    /// 必须带上当事人名：同一国同年可能先后两人出奔，只按「年 + 种类」会把两件事写成同一句；
    /// 也必须带上 asset_id：同年同国「出奔都城」与「出奔他邑」是两件事，不许共用一副笔墨。
    /// 全部取自消息自身已落盘的字段，所以重开旧档、重渲染旧行都得到同一句。
    /// </summary>
    private static int VariantSeed(WorldLogMessage pMessage, string pKind)
    {
        return ChronicleText.StableSeed(pMessage.kingdom_id, pMessage.unit_id, YearOf(pMessage),
            (pKind ?? string.Empty) + "|" + (pMessage.special2 ?? string.Empty));
    }

    /// <summary>
    /// 按 asset_id 拼一句本纪体文言；返回空表示这一类暂不接管。
    ///
    /// 名字一律取自 special1..3 —— 它们是播报落盘时抄下的当时名字，
    /// 王国日后改名、君主日后换人，回放旧行也不会张冠李戴。
    /// pRecord 只有 Observe 会传（即位要写得位来路）；Render 传 null，见上面的理由。
    /// </summary>
    private static string Compose(WorldLogMessage pMessage, ReignRecord pRecord, out string rebellionLocalDate)
    {
        rebellionLocalDate = null;
        string asset = pMessage.asset_id ?? string.Empty;
        if (IsDisaster(asset)) return DisasterSentence(asset, pMessage);

        // 同一桩事备几种说法，按 VariantSeed（国 + 人 + 年 + asset）挑一句：
        // Observe 记账与 Render 显示都走这里，所以同一条播报落账与重渲染得到同一句。
        int seed = VariantSeed(pMessage, asset);

        switch (asset)
        {
            case "king_new":
                if (HasAccessionSnapshot(pMessage))
                {
                    AccessionSnapshot snap = ReadAccessionSnapshot(pMessage);
                    if (snap != null)
                    {
                        if (!string.IsNullOrEmpty(snap.localDate)) rebellionLocalDate = snap.localDate;
                        return AccessionSnapshotSentence(snap);
                    }
                }
                return AccessionSentence(pMessage.special1, pMessage.special2, pRecord);

            case "kingdom_royal_clan_new":
                return ChronicleEvents.RoyalClanNewText(Nation(pMessage.special1),
                    Name(pMessage.special2, "新族"), seed);

            case "kingdom_royal_clan_changed":
                return ChronicleEvents.RoyalClanChangedText(Nation(pMessage.special1),
                    Name(pMessage.special2, "旧族"), Name(pMessage.special3, "新族"), seed);

            case "kingdom_royal_clan_dead":
                return ChronicleEvents.RoyalClanDeadText(Nation(pMessage.special1),
                    Name(pMessage.special2, "宗室"), seed);

            case "king_dead":
            case "king_killed":
                return DeathSentence(pMessage);

            case "king_left":
                // 去位（未死）：「去位」「退位」两说，种子同上，见 VariantSeed。
                return ChronicleText.AbdicationSentence(Throne(pMessage.special1, pMessage.special2, IsImperial(pMessage)),
                    VariantSeed(pMessage, asset));

            case "king_fled_city":
                // special3 是出走时所在城（原版 pActor.city.name），不是都城。
                return ChronicleText.ExileSentence(Throne(pMessage.special1, pMessage.special2, IsImperial(pMessage)),
                    pMessage.special3, false, VariantSeed(pMessage, asset));

            case "king_fled_capital":
                // special3 是都城（原版 pKingdom.capital.name）；没有城名时只说「出奔都城」。
                return ChronicleText.ExileSentence(Throne(pMessage.special1, pMessage.special2, IsImperial(pMessage)),
                    pMessage.special3, true, VariantSeed(pMessage, asset));

            case "diplomacy_war_started":
                return ChronicleEvents.WarBeginText(Nation(pMessage.special1), Nation(pMessage.special2), seed);

            case "diplomacy_war_ended":
                // 这条播报只带战争名（s1），没有交战方，故用「某役罢」而不是「与某罢兵」。
                // 空名由 WarEndText 统一兜底；这里传原文，避免占位词被当成专名括起。
                return ChronicleEvents.WarEndText(pMessage.special1, seed);

            case "total_war_started":
                return ChronicleEvents.TotalWarNationText(Nation(pMessage.special1), seed);

            case "alliance_new":
                return ChronicleEvents.AllianceNewText(pMessage.special1, seed);

            case "alliance_dissolved":
                return ChronicleEvents.AllianceEndText(pMessage.special1, seed);

            case "log_city_revolted":
                return NationOf(pMessage) + ChronicleEvents.CityRevoltText(Name(pMessage.special1, "城"), seed);

            case "kingdom_fractured":
                return ChronicleEvents.FractureText(Nation(pMessage.special1), seed);

            case "kingdom_shattered":
                return ChronicleEvents.ShatterText(Nation(pMessage.special1), seed);

            case "city_new":
                return NationOf(pMessage) + ChronicleEvents.BuildText(pMessage.special1, 0, seed);

            case "city_destroyed":
                // 战争胜负另有 war 通道；城毁记的是人事——城破则民散，故归 PEOPLE 而不归 WAR。
                return NationOf(pMessage)
                    + ChronicleEvents.PeopleText(Name(pMessage.special1, "城") + "陷，民散", 0);

            case "kingdom_destroyed":
                return ChronicleEvents.KingdomFallText(Nation(pMessage.special1), seed);

            case "kingdom_new":
                if (HasRebellionFounding(pMessage))
                {
                    RebellionFounding facts = ReadRebellionFounding(pMessage);
                    if (facts == null) return ChronicleEvents.KingdomFoundText(Nation(pMessage.special1), seed);
                    return RebellionFoundingText(pMessage, facts, out rebellionLocalDate);
                }
                if (!string.IsNullOrEmpty(pMessage.special2) && !string.IsNullOrEmpty(pMessage.special3))
                    return Nation(pMessage.special3) + pMessage.special2 + "起兵，立" + Nation(pMessage.special1) + "。";
                return ChronicleEvents.KingdomFoundText(Nation(pMessage.special1), seed);
        }

        return string.Empty;
    }

    /// <summary>
    /// 死亡播报（Q47）：能唯一确定死者那一任时，直接用它冻结下来的终句
    /// （庙号 + 谥号王号 + 姓名、死亡城、享年都在里面）。
    ///
    /// 认定身份只走两条可靠途径，绝不按姓名硬补：
    ///   1. 消息上的 unit_id —— 死亡源头作用域补的死者 id；
    ///   2. 没有 unit_id（读档回放的老消息）时，按「王国 + 死亡年」找唯一一任。
    /// 零命中或多命中一律退回旧的朴素句。
    /// </summary>
    private static string DeathSentence(WorldLogMessage pMessage)
    {
        // 死亡作用域在 add() 内仍然有效：原版先 newHistory → getFormatedText，
        // 之后 WorldLogPatch.add 的后置才补死者 unit_id。此刻直接取作用域冻结的那一任，
        // 与下方 Render 的登记路径同一事实源，绝不按凶手 id 猜死者（D107）。
        ReignRecord record = ChronicleDeath.Active ? ChronicleDeath.Record : null;
        if (record == null) TryDeceasedRecord(pMessage, out record);
        if (record != null && !string.IsNullOrEmpty(record.deathNarrative))
            return record.deathNarrative;

        bool killed = pMessage.asset_id == "king_killed";
#if !LEDGER_SIM
        UnityEngine.Debug.Log("[CN_Chronicle] 死亡播报退回朴素句：asset=" + pMessage.asset_id
            + " kingdom=" + pMessage.kingdom_id + " unit=" + pMessage.unit_id
            + " year=" + YearOf(pMessage));
#endif
        return ChronicleEvents.LawText(Throne(pMessage.special1, pMessage.special2, IsImperial(pMessage))
            + (killed ? "为" + Name(pMessage.special3, "乱兵") + "所弑" : "崩"));
    }

    /// <summary>按消息与账本定位死者的那一任；不能唯一确定时返回 false。</summary>
    internal static bool TryDeceasedRecord(WorldLogMessage pMessage, out ReignRecord pRecord)
    {
        pRecord = null;
        if (pMessage == null) return false;

        long kingdomId = pMessage.kingdom_id;
        if (kingdomId < 0L) return false;

        if (pMessage.unit_id >= 0L)
            return LineageLedger.TryGetRecordForActor(kingdomId, pMessage.unit_id, out pRecord);

        return LineageLedger.TryGetUniqueDeathRecord(kingdomId, YearOf(pMessage), out pRecord);
    }

    /// <summary>
    /// 即位：主语在前、国位在后（「嬴政继位秦国国王」），不只写裸「继位」。
    /// 复辟（同一人再次在位）与旁支入继都不是正常父子相传，史书要交代清楚；
    /// 没有账本可查时退回最朴素的「继位 + 国位」，不猜来路。
    /// </summary>
    private static string AccessionSnapshotSentence(AccessionSnapshot pSnap)
    {
        string name = Name(pSnap.kingName, "其君");
        string realm = Name(pSnap.realm, string.Empty);
        string oldRealm = Name(pSnap.oldRealm, realm);
        string rank = pSnap.imperial ? L("cn_wl_rank_emperor", "帝") : L("cn_wl_rank_king", "王");
        string era = !string.IsNullOrEmpty(pSnap.era)
            ? string.Format(L("cn_wl_era_clause", "，改元{0}"), pSnap.era)
            : string.Empty;

        if (!string.IsNullOrEmpty(pSnap.restorationRole))
        {
            string phrase = pSnap.restorationRole == "首领" ? "起兵领众"
                : pSnap.restorationRole == "继领" ? "继领义军"
                : pSnap.restorationRole == "摄政" ? "摄理义军" : "即位";
            return ChronicleEvents.LawText(name + phrase);
        }

        if (pSnap.accessionKind == AccessionKinds.Provisional)
        {
            return string.Format(L("cn_wl_acc_provisional", "{0}久无嗣君，重臣{1}暂摄国政。"),
                realm.Length > 0 ? realm : "其国", name);
        }

        if (pSnap.accessionKind == AccessionKinds.CoupWithinDynasty)
        {
            string who = Name(pSnap.coupIdentity, "宗室") + name;
            string verb = pSnap.coupKill ? L("cn_wl_coup_kill", "弑") : L("cn_wl_coup_depose", "废");
            string victim = Name(pSnap.coupVictim, pSnap.imperial ? "帝" : "王");
            return string.Format(L("cn_wl_acc_palace_coup", "{0}{1}举兵入宫，{2}{3}自立{4}。"),
                realm, who, verb, victim, era);
        }

        if (pSnap.accessionKind == AccessionKinds.CoupFoundedDynasty || AccessionKinds.IsUsurpation(pSnap.accessionKind))
        {
            string verb = pSnap.coupKill ? L("cn_wl_coup_kill", "弑") : L("cn_wl_coup_depose", "废");
            string victim = Name(pSnap.coupVictim, "旧君");
            if (realm.Length > 0 && realm != oldRealm)
                return string.Format(L("cn_wl_acc_usurp_rename", "强臣{0}称兵作难，{1}{2}自立，改国号曰「{3}」{4}。"),
                    name, verb, victim, realm, era);
            return string.Format(L("cn_wl_acc_usurp", "强臣{0}称兵作难，{1}{2}自立{3}。"),
                name, verb, victim, era);
        }

        if (pSnap.accessionKind == AccessionKinds.DynastyFounded)
        {
            string prev = oldRealm.Length > 0 ? oldRealm : "旧国";
            if (pSnap.foundingCause == DynastyFoundingCause.LordSuccession)
                return string.Format(L("cn_wl_acc_lord", "{0}君崩而绝嗣，诸城共推领主{1}代立，改国号曰「{2}」{3}。"),
                    prev, name, realm.Length > 0 ? realm : prev, era);
            if (pSnap.foundingCause == DynastyFoundingCause.SageSuccession)
                return string.Format(L("cn_wl_acc_sage", "{0}久无嗣君，国人共推贤者{1}而立，改国号曰「{2}」{3}。"),
                    prev, name, realm.Length > 0 ? realm : prev, era);
            if (pSnap.foundingCause == DynastyFoundingCause.PartitionSuccession)
                return string.Format(L("cn_wl_acc_partition", "{0}久无君而国裂，{1}据土承统，改国号曰「{2}」{3}，余城各自为国。"),
                    prev, name, realm.Length > 0 ? realm : prev, era);
        }

        if (realm.Length == 0) return ChronicleEvents.LawText(name + "即位" + era);
        if (pSnap.restored)
            return string.Format(L("cn_wl_acc_restored", "故君{0}复辟复位，重登「{1}」{2}位{3}。"),
                name, realm, rank, era);
        if (pSnap.collateral)
            return string.Format(L("cn_wl_acc_collateral", "{0}无嫡嗣，旁支{1}入继大统，即「{2}」{3}位{4}。"),
                oldRealm.Length > 0 ? oldRealm : realm, name, realm, rank, era);
        return string.Format(L("cn_wl_acc_normal", "{0}即「{1}」{2}位{3}。"),
            name, realm, rank, era);
    }

    private static string AccessionSentence(string pKingdom, string pKing, ReignRecord pRecord)
    {
        string name = Name(pKing, "其君");
        string realm = pRecord != null && !string.IsNullOrEmpty(pRecord.realm)
            ? pRecord.realm
            : RealmOf(pKingdom);
        if (realm.Length == 0) return ChronicleEvents.LawText(name + "即位");

        if (!string.IsNullOrEmpty(pRecord?.restorationRole))
            return ChronicleEvents.LawText(name + ChronicleExport.AccessionPhrase(pRecord));

        string rank = pRecord != null && pRecord.imperial ? L("cn_wl_rank_emperor", "帝") : L("cn_wl_rank_king", "王");
        string era = pRecord != null && !string.IsNullOrEmpty(pRecord.EffectiveEra)
            ? string.Format(L("cn_wl_era_clause", "，改元{0}"), pRecord.EffectiveEra)
            : string.Empty;

        if (pRecord != null && pRecord.restored)
            return string.Format(L("cn_wl_acc_restored", "故君{0}复辟复位，重登「{1}」{2}位{3}。"),
                name, realm, rank, era);
        if (pRecord != null && IsCollateral(pRecord.relation))
            return string.Format(L("cn_wl_acc_collateral", "{0}无嫡嗣，旁支{1}入继大统，即「{2}」{3}位{4}。"),
                realm, name, realm, rank, era);
        return string.Format(L("cn_wl_acc_normal", "{0}即「{1}」{2}位{3}。"),
            name, realm, rank, era);
    }

    /// <summary>
    /// 灾异：按 id 取文言灾名；带城名的接「于某城」。
    /// 不认识的 disaster_* 给「灾异」兜底——宁可含糊，也不把英文标识符漏到玩家眼前。
    /// </summary>
    private static string DisasterSentence(string pAssetId, WorldLogMessage pMessage)
    {
        string city = Name(pMessage.special2, string.Empty);
        return ChronicleEvents.DisasterText(DisasterLine(pAssetId, city), string.Empty);
    }

    /// <summary>
    /// 国号：从国名剥掉政权通名（「秦国」→「秦」、「商帝国」→「商」）。
    /// 剥字表只在 RealmName 一处（§一 1.0），这里调它而不另写一份，
    /// 否则 Nation 补「国」、Throne 追「王」就会出现两套口径（「秦国王」即由此而来）。
    /// 国名为空返回空串，由调用方决定兜底。
    /// </summary>
    private static string RealmOf(string pName)
    {
        string name = Name(pName, string.Empty);
        return name.Length == 0 ? string.Empty : RealmName.FromName(name);
    }

    /// <summary>
    /// 「秦王某某」：帝号用**国号**，不用国名——国名自带通名「国」，再接「王」就成了
    /// 「秦国王」这种国名当国号的写法（§一 1.1、§七.4）。国名缺失时只写「王某某」，
    /// 不硬凑一个国号；正文指他国仍走 Nation（国名），两者分工不同。
    /// </summary>
    private static string Throne(string pKingdom, string pKing, bool pImperial = false)
    {
        string realm = RealmOf(pKingdom);
        string king = Name(pKing, "其君");
        string suffix = pImperial ? "帝" : "王";
        return realm.Length == 0 ? suffix + king : realm + suffix + king;
    }

    /// <summary>国号 + 王，不含姓名；用于「姓名 + 动词 + 国位」的主语前置句。</summary>
    private static string ThroneTitle(string pKingdom, bool pImperial = false)
    {
        string realm = RealmOf(pKingdom);
        return realm.Length == 0 ? string.Empty : realm + (pImperial ? "帝" : "王");
    }

    /// <summary>这条播报所属之国此刻是否已称帝（帝号随国，5.8.8）；旧档取不到国就按王处理。</summary>
    private static bool IsImperial(WorldLogMessage pMessage)
    {
        if (pMessage == null || pMessage.kingdom == null) return false;
        CountryRecord country;
        return LineageLedger.TryGetCountry(pMessage.kingdom.getID(), out country)
            && country != null && country.regime == ImperialClaimCore.RegimeEmpire;
    }

    /// <summary>地图播报里的国家名：优先运行时 kingdom，旧消息退回 special2（城叛把国名放在这里）。</summary>
    private static string NationOf(WorldLogMessage pMessage)
    {
        if (pMessage == null) return string.Empty;
        if (pMessage.kingdom != null) return Nation(pMessage.kingdom.name);

        string name = Name(pMessage.special2, string.Empty);
        return name.Length == 0 ? string.Empty : Nation(name);
    }

    /// <summary>
    /// 国名后接「国」；名字本身已带「国」就不重复（命名模组可能生成「大秦」「秦国」两路）。
    /// </summary>
    private static string Nation(string pName)
    {
        string name = Name(pName, string.Empty);
        if (name.Length == 0) return "其国";
        // 正文只称国号（§四 A4）：国名带「王朝」「帝国」时，硬拼通名会造出
        // 「魏王朝国国除」「初号魏王朝」这种一句三个通名的句子。剥通名统一走 RealmName，
        // 不在这里另写一张后缀表。
        string realm = RealmName.FromName(name);
        return string.IsNullOrEmpty(realm) ? name : realm;
    }

    /// <summary>取播报里的名字：空则用兜底词，避免句子里留出空洞。</summary>
    private static string Name(string pValue, string pFallback)
    {
        if (string.IsNullOrEmpty(pValue)) return pFallback;
        string trimmed = pValue.Trim();
        return trimmed.Length == 0 ? pFallback : trimmed;
    }

    /// <summary>
    /// 旁支入继：侄、甥、族、从、堂、表这几路都不是父子直传，与 ReignTitling 取庙号的判据一致。
    /// </summary>
    private static bool IsCollateral(string pRelation)
    {
        if (string.IsNullOrEmpty(pRelation)) return false;
        return pRelation.IndexOf('侄') >= 0
            || pRelation.IndexOf('甥') >= 0
            || pRelation.IndexOf('族') >= 0
            || pRelation.IndexOf('从') >= 0
            || pRelation.IndexOf('堂') >= 0
            || pRelation.IndexOf('表') >= 0;
    }

    private static bool IsDisaster(string pAssetId)
    {
        return !string.IsNullOrEmpty(pAssetId)
            && pAssetId.StartsWith(DisasterPrefix, StringComparison.Ordinal);
    }
}
