namespace Chinese_Name.utils;

/// <summary>只按死亡调用与现场证据分类；未知事实不补成自然死亡或弑君。</summary>
public static class DeathClassification
{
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
