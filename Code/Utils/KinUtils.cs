using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.lineage;

namespace Chinese_Name.utils;

/// <summary>
/// 宗法所需的亲属谱工具。
/// 游戏的亲属信息只有 parent_id_1 / parent_id_2 两个槽位，且神力、分裂生殖等路径可能只有一方，
/// 所以这里统一按「性别」判定父亲，并把结果缓存到自己的数据键里，避免反复推断。
/// </summary>
internal static class KinUtils
{
    public static long GetFatherId(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return -1L;
        pActor.data.get(DataS.father_id, out long id, -1L);
        if (id >= 0L) return id;

        foreach (Actor parent in pActor.getParents())
        {
            if (!IsAvailable(parent)) continue;
            if (parent.data.sex != ActorSex.Male) continue;
            pActor.data.set(DataS.father_id, parent.data.id);
            return parent.data.id;
        }

        return -1L;
    }

    public static Actor GetFather(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return null;
        long id = GetFatherId(pActor);
        if (id < 0L) return null;
        Actor father = World.world.units.get(id);
        return IsAvailable(father) ? father : null;
    }

    public static Actor GetMother(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return null;

        long id = GetMotherId(pActor);
        if (id >= 0L)
        {
            Actor mother = World.world.units.get(id);
            if (IsAvailable(mother)) return mother;
        }

        foreach (Actor parent in pActor.getParents())
        {
            if (!IsAvailable(parent)) continue;
            if (parent.data.sex == ActorSex.Female) return parent;
        }

        // 单亲路径（神力、分裂、孤雌）下另一方可能不存在，回退到唯一父母
        foreach (Actor parent in pActor.getParents())
        {
            if (IsAvailable(parent)) return parent;
        }

        return null;
    }

    public static long GetMotherId(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return -1L;
        pActor.data.get(DataS.mother_id, out long id, -1L);
        if (id >= 0L) return id;

        foreach (Actor parent in pActor.getParents())
        {
            if (!IsAvailable(parent)) continue;
            if (parent.data.sex != ActorSex.Female) continue;
            pActor.data.set(DataS.mother_id, parent.data.id);
            return parent.data.id;
        }

        return -1L;
    }

    public static long GetPrimaryPartnerId(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return -1L;
        pActor.data.get(DataS.primary_partner_id, out long id, -1L);
        return id;
    }

    /// <summary>嫡妻/嫡夫；未确立过为 -1。</summary>
    public static long GetConsortId(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return -1L;
        pActor.data.get(DataS.consort_id, out long id, -1L);
        return id;
    }

    /// <summary>
    /// 嫡妻/嫡夫只落一次（宪法 4.3.1）：首次生育时定，此后换偶不覆盖。
    /// 未生育的伴侣从不占位，所以「首位伴侣无子」不会让后来所生全成庶出。
    /// </summary>
    public static long EnsureConsortId(Actor pParent, Actor pOther)
    {
        if (pParent == null || pParent.data == null) return -1L;
        long existing = GetConsortId(pParent);
        long other = pOther != null && pOther.data != null ? pOther.data.id : -1L;
        long resolved = KinshipRules.ResolveConsort(existing, other);
        if (resolved > 0L && resolved != existing) pParent.data.set(DataS.consort_id, resolved);
        return resolved;
    }

    /// <summary>makeBaby 返回时 countMakeChild 已记数；原版 births 含已死子女并统一两性。</summary>
    public static int GetUnifiedBirthOrder(Actor pBaby, Actor pParent)
    {
        if (pBaby == null || pBaby.data == null || pParent == null || pParent.data == null) return 0;
        return pParent.data.births > 0 ? pParent.data.births : 0;
    }

    public static int GetGeneration(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return 1;
        return pActor.data.generation;
    }

    /// <summary>
    /// 指定族是不是这个王国的皇家氏族（只看本国，不全局扫描）。
    /// 用于「国王即位时同步宗子」这类必须限定本国的场合。
    /// </summary>
    internal static bool IsRoyalClanOf(Kingdom pKingdom, Clan pClan)
    {
        if (pKingdom == null || pKingdom.data == null) return false;
        if (pClan == null || pClan.data == null) return false;
        if (!pKingdom.data.royal_clan_id.hasValue()) return false;
        return pKingdom.data.royal_clan_id == pClan.getID();
    }

    /// <summary>
    /// 本族是不是某个王国的皇家氏族。是则返回那个王国，用于「大宗即君统」。
    /// 一个族理论上可能同时是两个王国的皇族（分封后再分裂），取第一个即可。
    /// </summary>
    public static Kingdom FindRoyalKingdom(Clan pClan)
    {
        if (pClan == null || pClan.data == null) return null;

        long id = pClan.getID();
        foreach (Kingdom kingdom in World.world.kingdoms)
        {
            if (kingdom == null || kingdom.data == null) continue;
            if (kingdom.data.royal_clan_id != id) continue;
            return kingdom;
        }

        return null;
    }

    /// <summary>
    /// 决定孩子入谁的族。父系随父、母系随母；只有平权种族（精灵）按法理层级判定。
    /// </summary>
    public static Actor ResolveLineParent(Actor pFather, Actor pMother, HeirGenderMode pMode)
    {
        bool father_alive = IsAvailable(pFather);
        bool mother_alive = IsAvailable(pMother);

        if (!father_alive) return mother_alive ? pMother : null;
        if (!mother_alive) return pFather;
        if (pMode == HeirGenderMode.Female) return pMother;
        if (pMode == HeirGenderMode.Male) return pFather;

        bool to_mother = LineageRuleCore.PickLineParent(
            pFather.hasClan(),
            pMother.hasClan(),
            TitleRank(pFather),
            TitleRank(pMother),
            pMode);

        return to_mother ? pMother : pFather;
    }

    /// <summary>
    /// 法理层级：国王 &gt; 城主 &gt; 宗子 &gt; 平民。
    /// 只在平权种族（精灵）判定族属时使用；父系/母系是硬单系，不看爵位。
    /// </summary>
    public static int TitleRank(Actor pActor)
    {
        if (!IsAvailable(pActor)) return -1;
        if (pActor.isKing()) return 3;
        if (pActor.isCityLeader()) return 2;
        if (pActor.hasClan() && pActor.clan != null && pActor.clan.getChief() == pActor) return 1;
        return 0;
    }

    public static void RecordParent(Actor pChild, Actor pParent)
    {
        if (pChild == null || pChild.data == null || pParent == null || pParent.data == null) return;

        if (pParent.data.sex == ActorSex.Male)
        {
            pChild.data.set(DataS.father_id, pParent.data.id);
        }
        else if (pParent.data.sex == ActorSex.Female)
        {
            pChild.data.set(DataS.mother_id, pParent.data.id);
        }
    }

    public static string GetSurname(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return string.Empty;
        pActor.data.get(DataS.family_name, out string surname, string.Empty);
        return surname ?? string.Empty;
    }

    public static bool IsAvailable(Actor pActor)
    {
        return pActor != null && pActor.data != null && !pActor.isRekt();
    }

    /// <summary>
    /// 族姓只认始祖定下的那一个。旧存档没有族姓时按「始祖 → 现任宗子 → 任一成员」补写一次。
    /// 这里绝不能再用「列表第一个成员」，否则宗子一换，全族改姓。
    /// </summary>
    public static string GetClanSurname(Clan pClan)
    {
        if (pClan == null || pClan.data == null) return string.Empty;

        pClan.data.get(DataS.clan_surname, out string surname, string.Empty);
        if (!string.IsNullOrEmpty(surname)) return surname;

        if (pClan.data.founder_actor_id >= 0L)
        {
            Actor founder = World.world.units.get(pClan.data.founder_actor_id);
            if (IsAvailable(founder)) surname = GetSurname(founder);
        }

        if (string.IsNullOrEmpty(surname))
        {
            Actor chief = pClan.getChief();
            if (IsAvailable(chief)) surname = GetSurname(chief);
        }

        if (string.IsNullOrEmpty(surname))
        {
            foreach (Actor unit in pClan.units)
            {
                surname = GetSurname(unit);
                if (!string.IsNullOrEmpty(surname)) break;
            }
        }

        if (!string.IsNullOrEmpty(surname)) pClan.data.set(DataS.clan_surname, surname);
        return surname ?? string.Empty;
    }

    /// <summary>
    /// 改姓并重建名字。姓氏一旦落到数据上就是终身的，后续只允许被族姓校正覆盖。
    /// </summary>
    public static void SetSurnameAndRename(Actor pActor, string pSurname)
    {
        if (pActor == null || pActor.data == null) return;
        if (string.IsNullOrEmpty(pSurname)) return;
        if (GetSurname(pActor) == pSurname && !string.IsNullOrEmpty(pActor.data.name)) return;

        pActor.data.set(DataS.family_name, pSurname);
        pActor.data.name = string.Empty;
        pActor.getName();
    }

    /// <summary>
    /// 登记宗支关系：新族记为原族的小宗，始祖从别子这一代重新起算；
    /// 同时抄下父宗名，父宗以后灭绝了卡片上仍能写「上宗：某某（已灭）」。
    /// 立族（ClanFoundingPatch）与分宗（PatriarchalSystem.Split）原本各写一份这 5 个键，
    /// 收到这里一处，改键名/改写值时只需改一处。键名与值口径保持原样。
    /// </summary>
    internal static void BindBranchClan(Clan pOrigin, Clan pBranch, int pFounderGeneration)
    {
        if (pOrigin == null || pOrigin.data == null) return;
        if (pBranch == null || pBranch.data == null) return;

        // 自环是分宗被闸门驳回的症状：新族其实还是原族。写下去就是本宗认自己作父宗、
        // tier 变 2、名字随后被改成支名（存档 7 天水镇范氏案）。拒绝，不写任何键。
        if (pBranch == pOrigin || pBranch.getID() == pOrigin.getID())
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 拒绝写入自指宗支：" +
                (pOrigin.data.name == null ? "?" : pOrigin.data.name));
            return;
        }

        pBranch.data.set(DataS.parent_clan_id, pOrigin.getID());
        pBranch.data.set(DataS.parent_clan_name,
            pOrigin.data.name == null ? string.Empty : pOrigin.data.name);
        pBranch.data.set(DataS.clan_tier, 2);
        pBranch.data.set(DataS.founder_generation, pFounderGeneration);
        pOrigin.data.set(DataS.branch_clan, pBranch.getID());
    }

    /// <summary>
    /// 小宗命名：以本宗（沿 parent_clan_id 上溯到根宗）的族名为基，
    /// 根干 + 别子名 + 支后缀。例：玄月台武氏 → 玄月台武翰野氏；
    /// 绿谷家族 → 绿谷·阿斯塔妮娅家族。
    /// 西幻、精灵、兽人、矮人的名字不再跳过，统一用「·」分隔。
    /// </summary>
    public static void RenameAsBranch(Clan pClan, Actor pFounder, Clan pOrigin = null)
    {
        if (pClan == null || pClan.data == null || pFounder == null) return;

        string surname = GetSurname(pFounder);
        string full = pFounder.getName();
        if (string.IsNullOrEmpty(full)) return;

        Clan origin = pOrigin;
        if (origin == null || origin.data == null)
        {
            long parent_id = -1L;
            pClan.data.get(DataS.parent_clan_id, out parent_id, -1L);
            origin = parent_id >= 0L ? LoadClan(parent_id) : null;
        }

        Clan root = FindRootClan(origin);
        // 自环/自我分宗时没有「本宗」可言，改名只会把原族名冲掉（存档 7 案）。
        if (origin == pClan || root == pClan)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 拒绝把氏族的本宗改名为支名：" +
                (pClan.data.name == null ? "?" : pClan.data.name));
            return;
        }

        string root_name = root != null && root.data != null ? root.data.name : null;
        string parent_name = origin != null && origin.data != null ? origin.data.name : root_name;

        string branch_name = BranchNaming.Build(root_name, parent_name, full, surname,
            candidate => IsClanNameTaken(pClan, candidate));
        if (string.IsNullOrEmpty(branch_name)) return;

        pClan.data.name = branch_name;
    }

    /// <summary>沿 parent_clan_id 上溯到根宗（clan_tier=1）；带环检测，64 层封顶。入继（6.6）与命名共用。</summary>
    public static Clan FindRootClan(Clan pClan)
    {
        if (pClan == null || pClan.data == null) return null;

        Clan root = pClan;
        HashSet<long> seen = new HashSet<long>();
        for (int i = 0; i < 64; i++)
        {
            if (root == null || root.data == null) break;
            if (!seen.Add(root.getID())) break;

            long parent_id = -1L;
            root.data.get(DataS.parent_clan_id, out parent_id, -1L);
            if (parent_id < 0L) break;

            Clan parent = LoadClan(parent_id);
            if (parent == null) break;
            root = parent;
        }

        return root;
    }

    private static Clan LoadClan(long pId)
    {
        if (pId < 0L) return null;
        Clan clan = World.world.clans.get(pId);
        return clan != null && !clan.isRekt() ? clan : null;
    }

    private static bool IsClanNameTaken(Clan pSelf, string pName)
    {
        if (string.IsNullOrEmpty(pName)) return true;
        if (World.world.clans == null || World.world.clans.list == null) return false;

        foreach (Clan clan in World.world.clans.list)
        {
            if (clan == null || clan == pSelf || clan.data == null) continue;
            if (string.Equals(clan.data.name, pName, System.StringComparison.Ordinal)) return true;
        }

        return false;
    }

    /// <summary>
    /// 距始祖世数。始祖本人 = 1，其子 = 2。
    /// 族上没有记录（旧档）时返回 0，调用方应视为「不满足分宗条件」。
    /// </summary>
    public static int GetGenerationFromFounder(Actor pActor, Clan pClan)
    {
        if (pActor == null || pActor.data == null || pClan == null || pClan.data == null) return 0;

        pClan.data.get(DataS.founder_generation, out int founder_generation, 0);
        if (founder_generation <= 0) return 0;

        return pActor.data.generation - founder_generation + 1;
    }

    /// <summary>
    /// pActor 是否为 pAncestor 的后代（父系或母系任一条链）。
    /// 母系文化下只能沿母系追溯，所以两条链都要走；用 BFS 而不是双递归，避免指数爆炸。
    /// </summary>
    public static bool IsDescendantOf(Actor pActor, Actor pAncestor)
    {
        if (pActor == null || pAncestor == null || pActor.data == null || pAncestor.data == null) return false;

        long ancestor_id = pAncestor.data.id;
        Queue<long> queue = new Queue<long>();
        HashSet<long> seen = new HashSet<long>();

        queue.Enqueue(pActor.data.id);

        while (queue.Count > 0)
        {
            long id = queue.Dequeue();
            if (id == ancestor_id) return true;
            if (!seen.Add(id)) continue;

            Actor unit = World.world.units.get(id);
            if (unit == null || unit.isRekt() || unit.data == null) continue;

            long father = GetFatherId(unit);
            if (father >= 0L && !seen.Contains(father)) queue.Enqueue(father);

            long mother = GetMotherId(unit);
            if (mother >= 0L && !seen.Contains(mother)) queue.Enqueue(mother);
        }

        return false;
    }

    /// <summary>
    /// 出生排行：pCountSons=true 算「父之第几子」，否则算「母之第几女」。
    /// 只数出生当时在世且已登记父系的兄姊，夭兄不计，序数可能偏小；
    /// 返回 1 表示长（子/女）或无从考证。
    /// </summary>
    public static int GetBirthOrder(Actor pBaby, Actor pParent, bool pCountSons)
    {
        if (pBaby == null || pBaby.data == null || !KinUtils.IsAvailable(pParent)) return 1;
        if (!pBaby.hasSubspecies()) return 1;

        long parent_id = pParent.data.id;
        int order = 1;

        foreach (Actor unit in pBaby.subspecies.units)
        {
            if (unit == null || unit == pBaby) continue;
            if (unit.isRekt() || !unit.isAlive()) continue;

            long id = pCountSons ? GetFatherId(unit) : GetMotherId(unit);
            if (id != parent_id) continue;

            if (pCountSons && unit.data.sex != ActorSex.Male) continue;
            if (!pCountSons && unit.data.sex != ActorSex.Female) continue;

            order++;
        }

        return order;
    }

    /// <summary>出生时记下的排行键。男系取 son_index，女系取 daughter_index；旧档没有时返回 0。</summary>
    public static int GetStoredBirthOrder(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return 0;

        bool female = pActor.data.sex == ActorSex.Female;
        string key = female ? DataS.daughter_index : DataS.son_index;
        pActor.data.get(key, out int index, 0);
        return index;
    }

    /// <summary>
    /// 取某人的男性子嗣（父系亲子）。用于宗子继承。
    /// </summary>
    public static List<Actor> GetSons(Actor pFather, Actor pExclude = null)
    {
        List<Actor> result = new List<Actor>();
        if (pFather == null || pFather.data == null || !pFather.hasSubspecies()) return result;

        long fatherId = pFather.data.id;
        foreach (Actor unit in pFather.subspecies.units)
        {
            if (unit == null || unit == pFather || unit == pExclude) continue;
            if (unit.isRekt() || !unit.isAlive()) continue;
            if (GetFatherId(unit) != fatherId) continue;
            result.Add(unit);
        }

        return result;
    }
}
