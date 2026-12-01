using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace Chinese_Name.naming;

/// <summary>
/// 字辈（昭穆）的游戏侧适配：氏族始祖定一首字辈诗，父系按本族始祖的可证父系世次取字，
/// 再拼成「姓 + 字辈 + 单名」三字（复姓四字）。单名那个字取自生成器给的名字里的实字
/// （`{虚字}{实字}` 搭配里留实字），生成器没给可用字时才从「实字 / 虚字」词库抽。
/// 算法在 <see cref="GenerationCore"/>，这里只做数据读写与抽字。
///
/// 名字只在起名时拼一次，保存字辈诗不遍历改名；既有入族改姓等清名路径
/// 重新起名时仍使用当前诗。旧档氏族没有诗，第一次有新生命降生时才补抽。
/// </summary>
internal static class GenerationName
{
    /// <summary>词库 id ＝ 文件名去后缀（word_libraries/default/通用/宗法/字辈.txt）。</summary>
    internal const string LibraryId = "字辈";

    /// <summary>单名取实字（word_libraries/default/通用/组合件/实字.txt）。</summary>
    private const string SubstantiveLibrary = "实字";

    /// <summary>偶尔取虚字（同上 虚字.txt）：「温之」「温若」这类以虚字收尾的名字。</summary>
    private const string FunctionLibrary = "虚字";

    /// <summary>抽虚字的概率分母：八次里一次（只在生成器没给可用字时的兜底抽字用）。</summary>
    private const int FunctionChance = 8;

    private static WordLibraryAsset _function_source;
    private static HashSet<char> _function_chars;

    /// <summary>建族时给氏族落一首字辈诗；已有诗或词库缺失则不动。</summary>
    internal static void AssignPoem(Clan pClan)
    {
        if (pClan == null || pClan.data == null) return;
        if (GetPoem(pClan).Length > 0) return;
        string poem = WordLibraryManager.GetRandomWord(LibraryId);
        poem = poem == null ? string.Empty : poem.Trim();
        if (poem.Length == 0) return;
        pClan.data.set(DataS.clan_generation_poem, poem);
    }

    /// <summary>依词库顺序换下一首不同的预设，只返回草稿，不落族数据或消耗游戏随机流。</summary>
    internal static bool TryNextPreset(string pCurrent, out string pPoem)
    {
        pPoem = string.Empty;
        if (!WordLibraryManager.Instance.dict.TryGetValue(LibraryId, out WordLibraryAsset asset) || asset == null)
            return false;
        var seen = new HashSet<string>();
        var poems = new List<string>();
        foreach (string word in asset.words)
            if (GenerationCore.TryNormalizePoem(word, out string poem, out _) && seen.Add(poem)) poems.Add(poem);
        GenerationCore.TryNormalizePoem(pCurrent, out string current, out _);
        int index = poems.IndexOf(current);
        if (poems.Count == 0 || (poems.Count == 1 && index == 0)) return false;
        pPoem = poems[(index + 1) % poems.Count];
        return true;
    }

    /// <summary>本族姓氏的完整姓名示例，不是替人物改名；取字与生产命名同源，不抽随机数。</summary>
    internal static bool PreviewName(Clan pClan, string pPoem, int pRank, out string pName)
    {
        pName = string.Empty;
        if (pClan == null || pClan.data == null || pRank <= 1 || string.IsNullOrEmpty(pPoem)) return false;
        // GetClanSurname 会补写旧档族姓；预览只读已经确定的姓，缺证时由窗口说明。
        pClan.data.get(DataS.clan_surname, out string surname, string.Empty);
        if (string.IsNullOrEmpty(surname)) return false;
        if (!WordLibraryManager.Instance.dict.TryGetValue(SubstantiveLibrary, out WordLibraryAsset asset)
            || asset == null || asset.words.Count == 0) return false;
        char glyph = GenerationCore.CharFor(pPoem, pRank, 1);
        for (int i = 0; i < asset.words.Count; i++)
        {
            string word = asset.words[(i + (pRank - 2) % asset.words.Count) % asset.words.Count];
            pName = GenerationCore.Compose(surname, glyph, GenerationCore.PickPersonal(word, IsFunctionChar));
            if (pName.Length > 0) return true;
        }
        return false;
    }

    /// <summary>验证成功后才落本族净诗与定制标记；不触碰任何人物姓名。</summary>
    internal static bool TrySetCustomPoem(Clan pClan, string pInput, out string pError)
    {
        if (!GenerationCore.TryNormalizePoem(pInput, out string poem, out pError)) return false;
        if (pClan == null || pClan.data == null)
        {
            pError = "cn_generation_error_clan";
            return false;
        }
        pClan.data.set(DataS.clan_generation_poem, poem);
        pClan.data.set(DataS.clan_generation_poem_custom, true);
        return true;
    }

    /// <summary>
    /// 本族的字辈诗。旧档自动诗可按词库前缀补全；玩家定诗原样保留。
    /// 在词库里找回整首并写回，写一次即长期生效——否则那批氏族永远只有前八代有字可用。
    /// 词库找不到对应的（玩家改过、换过词库）就按原样返回，取名不受影响。
    /// 只有读诗的地方会触发这一次写回，起名、窗口、补抽共用同一个入口。
    /// </summary>
    internal static string GetPoem(Clan pClan)
    {
        if (pClan == null || pClan.data == null) return string.Empty;
        pClan.data.get(DataS.clan_generation_poem, out string poem, string.Empty);
        poem = poem == null ? string.Empty : poem.Trim();
        if (poem.Length == 0) return string.Empty;
        pClan.data.get(DataS.clan_generation_poem_custom, out bool custom, false);
        if (custom) return poem;
        string full = FindFullerPoem(poem);
        if (full.Length == 0) return poem;
        pClan.data.set(DataS.clan_generation_poem, full);
        return full;
    }

    /// <summary>词库里以该诗开头、且比它长的那一首（半首 → 整首）；没有返回空串。</summary>
    private static string FindFullerPoem(string pHalf)
    {
        if (!WordLibraryManager.Instance.dict.TryGetValue(LibraryId, out WordLibraryAsset pAsset) || pAsset == null)
            return string.Empty;
        foreach (string word in pAsset.words)
        {
            if (string.IsNullOrWhiteSpace(word)) continue;
            if (word.Length > pHalf.Length && word.StartsWith(pHalf, System.StringComparison.Ordinal))
                return word.Trim();
        }
        return string.Empty;
    }

    /// <summary>
    /// 起名时按哪个氏族排字：本人所属氏族优先（出生结算已经入族），
    /// 其次是 makeBaby 期间记下的父母族（GodTools 在父母关系建立前就调 getName 的场景）。
    /// </summary>
    internal static Clan ResolveClan(Actor pActor, Actor pParent1, Actor pParent2)
    {
        if (pActor != null && pActor.hasClan() && pActor.clan != null) return pActor.clan;
        if (pParent1 != null && !pParent1.isRekt() && pParent1.hasClan() && pParent1.clan != null) return pParent1.clan;
        if (pParent2 != null && !pParent2.isRekt() && pParent2.hasClan() && pParent2.clan != null) return pParent2.clan;
        return null;
    }

    /// <summary>
    /// 本族世次（始祖为一世）。父系只认始祖直系证明；早起名未入图时以已证父亲再加一世，
    /// 绝不以原版 max(父母 generation) 补缺证。非父系保留原来的代数差口径。
    /// 起名与字辈表共用，不能先取模再比较谁是最晚一代。
    /// </summary>
    internal static bool TryResolveRank(Actor pActor, Clan pClan, out int pRank,
        Actor pParent1 = null, Actor pParent2 = null)
    {
        pRank = 0;
        if (pActor == null || pActor.data == null || pClan == null || pClan.data == null) return false;
        DescentLaw descent;
        if (PatriarchalContextResolver.TryResolveExisting(pActor, out LineageContext context))
            descent = context.Descent;
        else if (KinUtils.IsAvailable(pParent1) || KinUtils.IsAvailable(pParent2))
        {
            // 早命名尚未固化上下文：调用出生政策，任一平权亲长仍保持平权行为。
            descent = LineageCulturePolicy.Resolve(PatriarchalContextResolver.IsEgalitarian(pParent1),
                PatriarchalContextResolver.IsEgalitarian(pParent2)).Descent;
        }
        else descent = PatriarchalSystem.ResolveClanDescent(pClan, pActor);
        if (descent != DescentLaw.Patrilineal)
        {
            pClan.data.get(DataS.founder_generation, out int founder_generation, 0);
            pRank = System.Math.Max(1, pActor.data.generation - founder_generation + 1);
            return true;
        }

        long founder = pClan.data.founder_actor_id;
        if (founder < 0L) return false;
        if (pActor.data.id == founder) { pRank = 1; return true; }
        GenealogyProof proof = GenealogyArchive.Prove(founder, pActor.data.id, DescentLaw.Patrilineal);
        if (proof.Kind == RelationKind.Direct)
        {
            pRank = proof.DownDepth + 1;
            return true;
        }

        long father_id = KinUtils.GetFatherId(pActor);
        Actor father = null;
        if (father_id < 0L)
        {
            // 与定姓同样按真实性别识别 pending 父亲，不把母亲或 parent1 顺序当父系证据。
            if (KinUtils.IsAvailable(pParent2) && pParent2.data.sex == ActorSex.Male) father = pParent2;
            else if (KinUtils.IsAvailable(pParent1) && pParent1.data.sex == ActorSex.Male) father = pParent1;
            if (father != null) father_id = father.data.id;
        }
        if (father_id < 0L || father_id == pActor.data.id) return false;
        bool recorded = GenealogyArchive.ContainsNode(pActor.data.id);
        if (father_id == founder && !recorded) { pRank = 2; return true; }
        if (!GenealogyArchive.ContainsNode(father_id))
        {
            if (father == null && World.world != null && World.world.units != null)
                father = World.world.units.get(father_id);
            if (KinUtils.IsAvailable(father)) GenealogyArchive.CaptureActor(father);
        }
        if (recorded)
        {
            // 本人已有图节点时仍须完整证明本人，不能用父亲的好路径掩盖本人断链或环。
            proof = GenealogyArchive.Prove(founder, pActor.data.id, DescentLaw.Patrilineal);
            if (proof.Kind != RelationKind.Direct) return false;
            pRank = proof.DownDepth + 1;
            return true;
        }
        proof = GenealogyArchive.Prove(founder, father_id, DescentLaw.Patrilineal);
        if (proof.Kind != RelationKind.Direct) return false;
        pRank = proof.DownDepth + 2;
        return true;
    }

    /// <summary>给刚起好的名字补字辈；不满足条件时一个字符都不改。</summary>
    internal static void Apply(Actor pActor, Clan pClan, Actor pParent1 = null, Actor pParent2 = null)
    {
        if (!LineageRules.GENERATION_CHAR) return;
        if (pActor == null || pActor.data == null) return;
        if (pClan == null || pClan.data == null) return;

        string name = pActor.data.name;
        string surname = KinUtils.GetClanSurname(pClan);
        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(surname)) return;
        // 西式「名·姓」、玩家手改名不以族姓开头：不动。
        if (!name.StartsWith(surname, System.StringComparison.Ordinal)) return;

        if (!TryResolveRank(pActor, pClan, out int rank, pParent1, pParent2)) return;
        AssignPoem(pClan);
        string poem = GetPoem(pClan);
        if (poem.Length == 0) return;

        char glyph = GenerationCore.CharFor(poem, rank, 1);
        if (glyph == '\0') return;
        if (GenerationCore.IsComposed(name, surname, glyph)) return;

        string given = name.Substring(surname.Length);
        char personal = GenerationCore.PickPersonal(given, IsFunctionChar);
        string renamed = GenerationCore.Compose(surname, glyph, personal);
        for (int attempt = 0; attempt < 8 && renamed.Length == 0; attempt++)
        {
            renamed = GenerationCore.Compose(surname, glyph, DrawPersonal(glyph));
        }
        if (renamed.Length > 0) pActor.data.name = renamed;
    }

    /// <summary>
    /// 该字是否虚字（「应」「而」「之」这类只作陪衬的字）。字集按词库对象缓存，
    /// 换风格触发 reload 时词库对象会换掉，缓存随之重建。
    /// </summary>
    private static bool IsFunctionChar(char pChar)
    {
        WordLibraryAsset asset = null;
        WordLibraryManager.Instance.dict.TryGetValue(FunctionLibrary, out asset);
        if (!ReferenceEquals(asset, _function_source))
        {
            _function_source = asset;
            HashSet<char> chars = new HashSet<char>();
            if (asset != null)
            {
                foreach (string word in asset.words)
                {
                    for (int i = 0; i < word.Length; i++) chars.Add(word[i]);
                }
            }
            _function_chars = chars;
        }
        return _function_chars != null && _function_chars.Contains(pChar);
    }

    /// <summary>
    /// 兜底抽字（生成器没给可用字时）：八成实字、两成虚字。
    /// 撞上本代辈字就作废（返回 '\0'），由调用方重抽；词库缺失同样返回 '\0'。
    /// </summary>
    private static char DrawPersonal(char pGlyph)
    {
        string library = NamingRandom.Range(0, FunctionChance) == 0 ? FunctionLibrary : SubstantiveLibrary;
        string word = WordLibraryManager.GetRandomWord(library);
        if (string.IsNullOrEmpty(word)) return '\0';
        char personal = word[0];
        return personal == pGlyph ? '\0' : personal;
    }
}
