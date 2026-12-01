namespace Chinese_Name.utils;

/// <summary>只按死亡调用与现场证据分类；未知事实不补成自然死亡或弑君。</summary>
public static class DeathClassification
{
    // ── 兽害的凶手细分（D213）────────────────────────────────────
    // 「兽害」是一个档，不是一种凶手。原版 civ=false 的 Actor 里既有狼熊虎豹，
    // 也有鼠蟹虫豸、枯骨僵尸、寒冰恶魔与强盗术士；一律写「为猛兽所害」会把
    // 老鼠咬死婴儿、骷髅砍死国王写成虎豹所为。按凶手资产 id 分五类选词，
    // 档位仍是「兽害」，不改 D108 的九档口径，旧档没有 foe 就退回原句。
    public const string FoeBeast = "beast";   // 走兽：狼、熊、虎、豹、蛇、鳄
    public const string FoeVermin = "vermin"; // 鼠虫：鼠、蟹、蜗牛、蜂蚁、蜘蛛、食人鱼
    public const string FoeUndead = "undead"; // 枯骨：骷髅、僵尸、幽灵、死灵法师
    public const string FoeDemon = "demon";   // 魔物：恶魔、寒冰魔、火元素、肿瘤怪、蘑菇人
    public const string FoeOther = "other";   // 异类：强盗、德鲁伊、白法师、雪人、船

    /// <summary>
    /// 按凶手资产 id 判兽害类别。认不出的资产一律算走兽——旧行为就是「猛兽」，
    /// 宁可笼统，不可把未知凶手编成别的名目。船（is_boat）不是活物，归异类。
    /// </summary>
    public static string FoeOf(string pAssetId)
    {
        string id = (pAssetId ?? string.Empty).Trim().ToLowerInvariant();
        if (id.Length == 0) return FoeBeast;
        if (id.StartsWith("boat_") || id == "boat") return FoeOther;

        // 枯骨先判：skeleton / zombie 都带「人形」外观，按野兽写才荒唐。
        if (Has(id, "skeleton", "skull", "ghost", "zombie", "necromancer", "lich", "wraith")) return FoeUndead;
        // 魔物：原版 $mob$ 系里的恶魔、元素、异形、肿瘤体、菌人。
        if (Has(id, "demon", "cold_one", "elemental", "evil_mage", "alien", "angle",
                "tumor", "mush", "assimilator", "bioblob", "living_", "greg", "lil_pumpkin"))
            return FoeDemon;
        // 人形非文明：强盗、德鲁伊、白法师、瘟疫医生、雪人。不编具体身份，统一「异类」。
        if (Has(id, "bandit", "druid", "white_mage", "plague_doctor", "snowman", "smore",
                "printer", "crystal_sword"))
            return FoeOther;
        // 虫豸：鼠、蟹、蜗牛、蜂蚁蝶蝇、蜘蛛、蝎、蠕虫、食人鱼。
        if (Has(id, "rat", "crab", "snail", "beetle", "bee", "butterfly", "fly",
                "grasshopper", "ant", "spider", "worm", "scorpion", "piranha", "acid_blob"))
            return FoeVermin;
        return FoeBeast;
    }

    /// <summary>兽害类别 → 史书短词（世系行、导出表格的死因列）。</summary>
    public static string FoeWord(string pFoe)
    {
        switch (pFoe)
        {
            case FoeVermin: return "虫毒";
            case FoeUndead: return "尸祟";
            case FoeDemon: return "妖异";
            case FoeOther: return "物怪";
            case FoeBeast: return "兽害";
            default: return string.Empty;
        }
    }

    /// <summary>强盗是活人，史书按「为盗所杀」写，不与物怪同列。</summary>
    public static bool IsOutlaw(string pFoeId)
    {
        string id = (pFoeId ?? string.Empty).ToLowerInvariant();
        return id.IndexOf("bandit", System.StringComparison.Ordinal) >= 0;
    }

    private static bool Has(string pId, params string[] pKeys)
    {
        for (int i = 0; i < pKeys.Length; i++)
            if (pId.IndexOf(pKeys[i], System.StringComparison.Ordinal) >= 0) return true;
        return false;
    }

    public static bool IgnoresAttacker(string pAttackType)
    {
        switch (pAttackType)
        {
            case "Plague": case "Infection": case "Tumor": case "Divine":
            case "AshFever": case "Metamorphosis": case "Starvation": case "Age":
            case "None": case "Poison": case "Gravity": case "Drowning":
                return true;
            default: return false;
        }
    }

    public static string Classify(string pAttackType, bool pHasAttacker, bool pActorAttacker,
        bool pCivilizedAttacker, bool pVictimKingdomKnown, bool pKillerKingdomKnown,
        bool pSameKingdom, bool pAtWar, bool pPlagued)
    {
        if (pAttackType == "Age") return ChronicleText.DeathCauseNatural;
        if (pAttackType == "Plague" || pAttackType == "Infection" || pAttackType == "AshFever")
            return ChronicleText.DeathCausePlague;

        // 死亡叙述分六体：疫、病、弑、战、横死、暴崩。这里只把「可证的死法」
        // 归到叙述体，不替旧档猜；具体用词由 DeathFact.detail 决定。
        switch (pAttackType)
        {
            case "Tumor": return ChronicleText.DeathCauseIllness;
            case "Starvation": case "Poison": case "Drowning": case "Water":
            case "Fire": case "Acid": case "Gravity": case "Explosion":
            case "Divine": case "Metamorphosis": case "Smile":
                return ChronicleText.DeathCauseViolent;
            case "Eaten": return ChronicleText.DeathCauseBeast;
            case "None": return ChronicleText.DeathCauseUnknown;
        }

        // Other / Weapon 没有死法信息，才退回「谁动手、是否同国、是否交战」的旧证据链。
        if (IgnoresAttacker(pAttackType)) return ChronicleText.DeathCauseUnknown;
        // 疫病特质仅是背景状态，不能替代本次 Plague/Infection 致死证据。
        if (!pHasAttacker) return ChronicleText.DeathCauseUnknown;
        if (!pActorAttacker) return ChronicleText.DeathCauseUnknown;
        if (!pCivilizedAttacker) return ChronicleText.DeathCauseBeast;
        if (!pVictimKingdomKnown || !pKillerKingdomKnown) return ChronicleText.DeathCauseUnknown;
        if (pSameKingdom) return ChronicleText.DeathCauseSlain;
        return pAtWar ? ChronicleText.DeathCauseBattle : ChronicleText.DeathCauseRaid;
    }
}
