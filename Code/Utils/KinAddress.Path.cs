using System.Collections.Generic;

namespace Chinese_Name.utils;

public static partial class KinAddress
{
    /// <summary>沿已取证的两条共祖路径取称谓。路径按共祖到本人排列。</summary>
    internal static (string Term, string Plain) Along(KinGraph pGraph, IReadOnlyList<long> pFrom, IReadOnlyList<long> pTo)
    {
        if (pFrom.Count == 0 || pTo.Count == 0 || pFrom[0] != pTo[0]) return (string.Empty, string.Empty);
        int up = pFrom.Count - 1;
        int down = pTo.Count - 1;
        if (!pGraph.TryGet(pTo[down], out KinNode target)) return (string.Empty, string.Empty);
        if (up == 0 && down == 0) return ("本人", "本人");
        if (up > 3 || down > 3)
            return (string.Empty, up == 0 ? "第 " + down + " 代后代" :
                down == 0 ? "往上数第 " + up + " 代的祖先" : string.Empty);

        if (down == 0) return Ancestor(up);
        if (up == 0) return Descendant(down);

        if (!pGraph.TryGet(pFrom[1], out KinNode first) || !pGraph.TryGet(pTo[1], out KinNode second))
            return (string.Empty, string.Empty);
        string sibling = second.female ? "姐妹" : "兄弟";
        string term = SiblingName(first, second);
        if (up == 1 && down == 1) return (term, sibling);

        var parts = new List<string>(5);
        if (up > 1) parts.Add(up == 2 ? Parent(pFrom[2], pFrom[1]).Plain : Ancestor(2).Plain);
        parts.Add(sibling);
        if (down > 1)
        {
            string child = Child(target).Plain;
            if (down == 2) parts.Add(child);
            else if (pGraph.TryGet(pTo[2], out KinNode middle))
                parts.Add(middle.female ? (target.female ? "外孙女" : "外孙") : (target.female ? "孙女" : "孙子"));
        }

        term = (up, down) switch
        {
            (2, 1) => ParentSibling(first, second, Parent(pFrom[2], pFrom[1]).Term),
            (3, 1) => GrandparentSibling(first, second),
            (1, 2) => second.female ? (target.female ? "外甥女" : "外甥") : (target.female ? "侄女" : "侄子"),
            (1, 3) when pGraph.TryGet(pTo[2], out KinNode middle) => NiblingChild(second, middle, target),
            (2, 2) when pGraph.TryGet(pFrom[2], out KinNode self) => Cousin(self, target),
            _ => string.Empty
        };
        return (term, string.Join("的", parts));

        (string Term, string Plain) Ancestor(int pDistance)
        {
            int from = up;
            var near = Parent(pFrom[from], pFrom[from - 1]);
            if (pDistance == 1) return near;
            var far = Parent(pFrom[from - 1], pFrom[from - 2]);
            var grand = (near.Term, far.Term) switch
            {
                ("父亲", "父亲") => ("祖父", "爷爷"),
                ("父亲", "母亲") => ("祖母", "奶奶"),
                ("母亲", "父亲") => ("外祖父", "外公"),
                ("母亲", "母亲") => ("外祖母", "外婆"),
                _ => (string.Empty, near.Plain + "的" + far.Plain)
            };
            if (pDistance == 2) return grand;
            var other = Parent(pFrom[from - 2], pFrom[from - 3]);
            string standard = near.Term == "父亲" && far.Term == "父亲" ? other.Term switch
            {
                "父亲" => "曾祖父",
                "母亲" => "曾祖母",
                _ => string.Empty
            } : string.Empty;
            return (standard, grand.Item2 + "的" + other.Plain);
        }

        (string Term, string Plain) Descendant(int pDistance)
        {
            if (pDistance == 1) return Child(target);
            if (!pGraph.TryGet(pTo[1], out KinNode child)) return (string.Empty, string.Empty);
            string plain = Child(child).Plain;
            if (pDistance == 2) return (KinshipRules.DescendantName(2, target.female, child.female),
                plain + "的" + Child(target).Plain);
            if (!pGraph.TryGet(pTo[2], out KinNode grandchild)) return (string.Empty, string.Empty);
            plain += "的" + Child(grandchild).Plain + "的" + Child(target).Plain;
            return (grandchild.female ? string.Empty : KinshipRules.DescendantName(3, target.female, child.female), plain);
        }

        (string Term, string Plain) Parent(long pChild, long pParent)
        {
            if (pGraph.TryGet(pChild, out KinNode node))
            {
                if (node.father == pParent) return (ParentName(false), "爸爸");
                if (node.mother == pParent) return (ParentName(true), "妈妈");
            }
            return (string.Empty, "一位家长");
        }

        string GrandparentSibling(KinNode pGrandparent, KinNode pSibling)
        {
            var grand = Ancestor(2);
            if (grand.Term != "祖父" && grand.Term != "外祖父") return string.Empty;
            string outer = grand.Term == "外祖父" ? "外" : string.Empty;
            if (pSibling.female) return outer.Length == 0 ? "姑祖母" : string.Empty;
            return BirthOrder(pGrandparent, pSibling) switch
            {
                -1 => outer + "伯祖父",
                1 => outer + "叔祖父",
                _ => grand.Term + "的兄弟"
            };
        }

        string Cousin(KinNode pSelf, KinNode pOther)
        {
            string lhs = Parent(pSelf.id, pFrom[1]).Term;
            string rhs = Parent(pOther.id, pTo[1]).Term;
            if (lhs.Length == 0 || rhs.Length == 0) return string.Empty;
            return (lhs == "父亲" && rhs == "父亲" ? "堂" : "表") + SiblingName(pSelf, pOther);
        }
    }

    internal static string ParentName(bool pMother) => pMother ? "母亲" : "父亲";
    internal static string ChildName(bool pFemale) => pFemale ? "女儿" : "儿子";

    private static (string Term, string Plain) Child(KinNode pChild) =>
        (ChildName(pChild.female), ChildName(pChild.female));

    // Only recorded years can distinguish elder and younger here.
    private static int BirthOrder(KinNode pFrom, KinNode pTo) =>
        pFrom.birth == KinNode.UNKNOWN_BIRTH || pTo.birth == KinNode.UNKNOWN_BIRTH ? 0 : pTo.birth.CompareTo(pFrom.birth);

    private static string SiblingName(KinNode pFrom, KinNode pTo) => BirthOrder(pFrom, pTo) switch
    {
        -1 => pTo.female ? "姐姐" : "哥哥",
        1 => pTo.female ? "妹妹" : "弟弟",
        _ => pTo.female ? "姐妹" : "兄弟"
    };

    private static string ParentSibling(KinNode pParent, KinNode pSibling, string pParentTerm) => pParentTerm switch
    {
        "父亲" when pSibling.female => "姑母",
        "母亲" => pSibling.female ? "姨母" : "舅父",
        "父亲" => BirthOrder(pParent, pSibling) switch { -1 => "伯父", 1 => "叔父", _ => "父亲的兄弟" },
        _ => string.Empty
    };

    private static string NiblingChild(KinNode pSibling, KinNode pNibling, KinNode pTarget)
    {
        string nibling = pSibling.female ? (pNibling.female ? "外甥女" : "外甥") : (pNibling.female ? "侄女" : "侄子");
        return nibling + (pTarget.female ? "之女" : "之子");
    }
}
