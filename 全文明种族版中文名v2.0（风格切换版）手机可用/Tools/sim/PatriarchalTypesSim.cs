using System;
using Chinese_Name.lineage;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void RunPatriarchalTypes()
        {
            Expect("GenderLaw.MaleOnly", (int)GenderLaw.MaleOnly, 0);
            Expect("GenderLaw.FemaleOnly", (int)GenderLaw.FemaleOnly, 1);
            Expect("GenderLaw.Equal", (int)GenderLaw.Equal, 2);
            Expect("DescentLaw.Patrilineal", (int)DescentLaw.Patrilineal, 0);
            Expect("DescentLaw.Matrilineal", (int)DescentLaw.Matrilineal, 1);
            Expect("DescentLaw.Bilateral", (int)DescentLaw.Bilateral, 2);
            Expect("ClanLineLaw.Ranked", (int)ClanLineLaw.Ranked, 2);
            Expect("RelationKind.Unknown", (int)RelationKind.Unknown, 0);
            Expect("RelationKind.Direct", (int)RelationKind.Direct, 1);
            Expect("RelationKind.Collateral", (int)RelationKind.Collateral, 2);
            Expect("RelationKind.Unrelated", (int)RelationKind.Unrelated, 3);
            Expect("PolityAuthority.Provisional", (int)PolityAuthority.Provisional, 1);
            Expect("PolityAuthority.Dynastic", (int)PolityAuthority.Dynastic, 2);

            GenealogyProof unknown = GenealogyProof.Unknown(7L);
            Check("Unknown 证明不是直系", unknown.Kind == RelationKind.Unknown);
            Check("Unknown 不带共同祖先", unknown.CommonAncestorId == -1L);

            var provisional = new FoundingDecision
            {
                Kind = FoundingDecisionKind.Provisional,
                ProvisionalHolderId = 7L
            };
            Check("Provisional 不是王朝", provisional.Kind != FoundingDecisionKind.Dynastic);

            PatriarchalConfig config = PatriarchalConfig.Default;
            Check("配置默认值来自规则", config.MaleOnlyFounding == Chinese_Name.constants.LineageRules.MALE_ONLY_FOUNDING);
            Check("配置带证据版本", config.EvidenceVersion >= 1);
        }
    }
}
