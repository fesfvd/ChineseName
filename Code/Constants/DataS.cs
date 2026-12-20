namespace Chinese_Name.constants;

public static class DataS
{
    public const string welcome_seen = "BoxZongFaZhi.welcome_seen";
    public const string contest_plot_kind = "chinese_contest_plot_kind";
    public const string normal_ai_war_policy = "chinese_normal_ai_war_policy";
    public const string normal_ai_war_peace_plot = "chinese_normal_ai_war_peace_plot";
    public const string normal_ai_war_alliance_plot = "chinese_normal_ai_war_alliance_plot";
    public const string normal_ai_war_first_defender = "chinese_normal_ai_war_first_defender";
    public const string normal_ai_war_target_conquered = "chinese_normal_ai_war_target_conquered";
    public const string normal_ai_war_last_capture_year = "chinese_normal_ai_war_last_capture_year";
    // 5.12.5：随原版盟约保存，缺续约年按 -1，缺待议标记按 false。
    public const string alliance_last_renewal_year = "chinese_alliance_last_renewal_year";
    public const string alliance_review_pending = "chinese_alliance_review_pending";
    public const string military_revolt_case = "chinese_military_revolt_case";
    public const string civil_uprising_distress = "chinese_civil_uprising_distress";
    public const string civil_uprising = "chinese_civil_uprising";
    // 宪法5.8.7：随原版 WarData 保存，定鼎与终战分开；旧账本 DTO 不变。
    public const string orthodox_war = "chinese_orthodox_war";
    public const string orthodox_war_settled = "chinese_orthodox_war_settled";
    public const string orthodox_war_winner_id = "chinese_orthodox_war_winner_id";
    public const string orthodox_war_settled_year = "chinese_orthodox_war_settled_year";
    public const string orthodox_peace_year = "chinese_orthodox_peace_year";
    public const string orthodox_peace_proposer_id = "chinese_orthodox_peace_proposer_id";
    public const string orthodox_war_emperor_id = "chinese_orthodox_war_emperor_id";
    public const string orthodox_war_challenger_id = "chinese_orthodox_war_challenger_id";
    public const string orthodox_war_kind = "chinese_orthodox_war_kind";
    public const string orthodox_war_attacker_id = "chinese_orthodox_war_attacker_id";
    public const string orthodox_war_defender_id = "chinese_orthodox_war_defender_id";
    public const string orthodox_war_attacker_capital = "chinese_orthodox_war_attacker_capital";
    public const string orthodox_war_defender_capital = "chinese_orthodox_war_defender_capital";

    // 都尉考课排期落在 ArmyData，独立于史料拆任；旧档缺键为 -1。
    public const string military_review_actor = "chinese_military_review_actor";
    public const string military_review_year = "chinese_military_review_year";
    public const string civil_review_actor = "chinese_civil_review_actor";
    public const string civil_review_year = "chinese_civil_review_year";
    public const string local_office_city = "chinese_local_office_city";
    public const string local_office_since = "chinese_local_office_since";
    public const string local_office_seen = "chinese_local_office_seen";
    public const string local_office_avoid_city = "chinese_local_office_avoid_city";
    public const string local_office_avoid_until = "chinese_local_office_avoid_until";
    // 旧档中地方普通兵外调的年度记录，首都本地补员沿用原户籍，不再读写这些键。
    public const string capital_guard_levy_year = "chinese_capital_guard_levy_year";
    public const string capital_guard_levy_start = "chinese_capital_guard_levy_start";
    public const string capital_guard_levy_used = "chinese_capital_guard_levy_used";
    public const string army_designation = "chinese_army_designation";
    // 军团行政军籍独立于原版 id_city/id_kingdom。旧档缺键时从有效原版关系读取。
    public const string army_affiliation_city = "chinese_army_affiliation_city";
    public const string army_affiliation_kingdom = "chinese_army_affiliation_kingdom";

    public const string family_name = "chinese_family_name";
    internal const string family_name_in_template = "family_name";

    // 命名配置：TEXT 空值是尚未迁移的哨兵，版本独立于运行时变更号。
    public const string name_style_group = "种族命名配置";
    public const string name_style_human = "name_style.human";
    public const string name_style_elf = "name_style.elf";
    public const string name_style_orc = "name_style.orc";
    public const string name_style_dwarf = "name_style.dwarf";
    public const string name_style_schema = "name_style.schema_version";
    public const string name_legacy_human = "name_mode.human_western";
    public const string name_legacy_assimilation = "name_mode.other_species_assimilation";
    public const string name_legacy_realistic = "name_mode.word_style_realistic";
    public const string chronicle_takeover_config = "chronicle.takeover";
    public const string genealogy_save_compression_config = "genealogy.save_compression";
    public const string realistic_lifespan_config = "realistic.lifespan";
    public const string generation_char_config = "naming.generation_char";
    public const string heavenly_pen_config = "heavenly_pen.enabled";
    public const string imperial_visuals_config = "imperial.visuals";
    public const string smooth_kingdom_borders_config = "map.smooth_kingdom_borders";
    public const string army_counts_config = "map.army_counts";
    public const string city_warrior_counts_config = "map.city_warrior_counts";
    public const string normal_war_policy_config = "military.normal_war_policy";
    public const string army_campaign_config = "military.army_campaign";
    public const string war_loyalty_config = "military.war_loyalty";
    public const string veteran_config = "military.veteran";

    // 宗法：父系亲属谱，用于继承与收族
    public const string father_id = "chinese_father_id";
    public const string mother_id = "chinese_mother_id";

    // 宗法：嫡庶判定。首次确立的伴侣即为发妻/发夫，其后所生为庶出
    public const string primary_partner_id = "chinese_primary_partner_id";
    public const string primary_partner_evidence_version = "chinese_primary_partner_evidence_version";

    // 宗法：嫡妻/嫡夫（宪法 4.3.1）。首个为本人育有子女的伴侣占位，此后换偶不覆盖；
    // 未生育的伴侣从不占位——「无子的妻子视同不存在」。与发妻键分开：发妻只用于配偶展示与绝嗣寻人。
    public const string consort_id = "chinese_consort_id";

    // 宗法：出生排行。男系记「父之第几子」，母系记「母之第几女」。
    // 按出生当时在世且已登记父系的兄姊数 +1，夭兄不计，序数可能偏小；旧档没有此键。
    public const string son_index = "chinese_son_index";
    public const string daughter_index = "chinese_daughter_index";

    // 宗法：女性终身不改姓，仅记录所嫁之夫族
    public const string spouse_clan_id = "chinese_spouse_clan_id";

    // 宗法：族姓由始祖定，氏族内同姓
    public const string clan_surname = "chinese_clan_surname";

    // 宗法：宗支。parent=上一级宗（大宗或小宗）；founder_generation=始祖代数；
    // tier=1 大宗 / 2 小宗，用于「五服别族」与世系图
    public const string parent_clan_id = "chinese_parent_clan_id";
    public const string founder_generation = "chinese_founder_generation";
    public const string clan_tier = "chinese_clan_tier";
    // 宗法：氏族字辈诗（昭穆）。建族时从词库「字辈」抽一首落盘，族人名首按代际取一字。
    // 旧档没有此键＝哨兵：第一次有新生命降生时才补抽，既有名字不追改。
    public const string clan_generation_poem = "chinese_clan_generation_poem";
    // 玩家定诗不参与旧诗前缀补全；旧档缺键按 false。
    public const string clan_generation_poem_custom = "chinese_clan_generation_poem_custom";

    // 宗法：入继（宪法 6.6，v1.41）。记「从哪一支入继而来」= 源氏族 id，只作史笔与展示；
    // 不改 father_id / parent 槽 / founder_actor_id。旧档没有此键 = 未曾入继。
    public const string adopted_from_clan = "chinese_adopted_from_clan";

    // 宗法：入继者的昭穆世次（1 基，距大宗始祖）。入继只改族籍不改 father_id，
    // 所以他在世系图里没有父母边，靠这条把他画回「前任宗子的下一世」。
    public const string adopted_generation = "chinese_adopted_generation";

    // 宗法：上一任宗子，用于继承
    public const string last_chief_id = "chinese_last_chief_id";
    public const string last_chief_father = "chinese_last_chief_father";
    public const string last_chief_mother = "chinese_last_chief_mother";
    public const string last_chief_partner = "chinese_last_chief_partner";
    public const string last_chief_generation = "chinese_last_chief_generation";

    // [deprecated] v2.2 起不读也不写。旧版存的是原版 Actor.generation，它不是
    // 「距始祖第 N 世」（原版值是 max(父,母)+1 的生物深度，会把外嫁/入赘配偶的世系算进来，
    // 正是宗子表代际错乱的根因）；宗子表已改为按谱系图证明重算，旧值一律不信任。
    // 键保留只为旧档不丢数据，删除会造成无谓的存档差异。
    public const string chief_generations = "chinese_chief_generations";

    // 宗法：历任宗子与前任的关系，格式 "id:term;id:term"（term 如「长子」「弟」「首任」）。
    // 关系在交接那一刻算好并存下：前任 Actor 销毁后补算不出来，只能靠这里的流水。
    public const string chief_relations = "chinese_chief_relations";

    // 宗法：摄理者流水，格式 "id;id"。宗祧无合法宗子时，原版回退选出的尊长照旧执掌族务，
    // 但不是合法宗子：不写 last_chief_* 与宗子流水，只在这里记一条，历代表据此排除。
    public const string acting_chiefs = "chinese_acting_chiefs";

    // 宗法：立族。origin=出生时本宗；ever=是否曾入过族（被逐出者不再自动立族）；
    // branch=本宗最近开出的别支，用于「归宗优先、避免一次开一堆族」
    public const string origin_clan = "chinese_origin_clan";
    public const string ever_clan = "chinese_ever_clan";
    public const string branch_clan = "chinese_branch_clan";

    // 宗法：出生时固化的法理线及证据版本。line_mode 存 GenderLaw，
    // line_parent_id 存族属/继承实际沿用的父或母，evidence_version 用于旧档降级。
    public const string line_mode = "chinese_line_mode";
    public const string line_descent_law = "chinese_line_descent_law";
    public const string line_clan_law = "chinese_line_clan_law";
    public const string line_parent_id = "chinese_line_parent_id";
    public const string line_evidence_version = "chinese_line_evidence_version";

    // 宗法：法统状态。Dynastic 才可立族、称太祖；Provisional 只是持有人，
    // acting_chief_id 只是尊长摄理，不得伪装为合法宗子。
    public const string polity_authority = "chinese_polity_authority";
    public const string provisional_holder_id = "chinese_provisional_holder_id";
    public const string acting_chief_id = "chinese_acting_chief_id";
    public const string dynasty_founder_id = "chinese_dynasty_founder_id";

    // 宗法：上一任国王，用于继承（国王对象被销毁后仍能算出血缘）
    public const string last_king_id = "chinese_last_king_id";
    public const string designated_heir_id = "chinese_designated_heir_id";
    public const string designated_heir_king_id = "chinese_designated_heir_king_id";
    public const string last_king_father = "chinese_last_king_father";
    public const string last_king_mother = "chinese_last_king_mother";
    public const string last_king_partner = "chinese_last_king_partner";
    public const string last_king_generation = "chinese_last_king_generation";

    // 宗法（D62）：宗祧锚点。只由「合于法度的在位者」更新，临时摄理者不写，
    // 所以临时法统下继承仍从上一个合法君主起算，不会顺着摄理者的血亲续出女王朝。
    public const string last_dynastic_king = "chinese_last_dynastic_king";
    public const string last_dynastic_father = "chinese_last_dynastic_father";
    public const string last_dynastic_mother = "chinese_last_dynastic_mother";
    public const string last_dynastic_partner = "chinese_last_dynastic_partner";
    public const string last_dynastic_generation = "chinese_last_dynastic_generation";

    // 宗法（P3）：曾即位者历史集合。格式 "id;id;..."，按国累积，事务提交时追加；
    // 历史兼容保留，不再用作候选排除或一次门；实际任期身份以账本 reignId 为准。
    public const string reigned_ids = "chinese_reigned_ids";

    // 宗法（P3）：旧版群雄逐鹿「一次门」（宪法 11.11.3c 的历史实现）。旧档里记「已为哪个前任掷过骰」，
    // 未掷为 -1；v1.16 起新规则不再写正数，只在读档时保留以尊重旧档已消费门。
    // 现行一次门由 RebellionPlanner 的版本化键持久化（宪法 11.18.7）。
    public const string schism_rolled_for = "chinese_schism_rolled_for";

    // 宗支（P4/P6）：分宗时抄下父宗名。父宗灭绝后 clan 对象没了，
    // 但「从哪一支分出来」必须还看得见（2026-11-07 用户反馈）。
    public const string parent_clan_name = "chinese_parent_clan_name";

    // 宗法（P3/P5）：群雄逐鹿一次门的版本化键，值为「1|国|任期|cause」（宪法 11.18.7）。
    // 每次裂国决策只消费一次；旧档 schism_rolled_for 只读兼容，不再写正数。
    // 绝嗣那条旧清君侧路径随 v1.38 删除，不再有 Extinction 门键；只剩下面两把。
    public const string rebellion_regency_v1 = "chinese_rebellion_regency_v1";
    public const string rebellion_reform_v1 = "chinese_rebellion_reform_v1";

    // 宪法9.6：真实reignId的一次门；旧v1人物门原值保留，不改旧键语义。
    public const string rebellion_regency_v2 = "chinese_rebellion_regency_v2";
    public const string rebellion_reform_v2 = "chinese_rebellion_reform_v2";

    // 宗法（P5）：幼主辅政记录（设立摄理时的 id/类型/理由）。只作记录，不改变法统与行政权（11.9.1(3)）。
    public const string regent_id = "chinese_regent_id";
    public const string regent_kind = "chinese_regent_kind";
    public const string regent_reason = "chinese_regent_reason";

    // 王位空悬年限（宪法 5.5，v1.24）：记「开始空悬的那一游戏年」，有人即位即清成 -1。
    // 旧档没有此键时按 -1 读，计时从下一次空悬判定重新起算，不猜历史。
    public const string king_vacant_since = "chinese_king_vacant_since";

    // 无地之国（宪法 5.6，v1.27）：记「首次发现本国已无城的那一游戏年」。
    // 下一游戏年仍无城才按原版 removeObject 注销；城市回来即写 -1。
    public const string kingdom_landless_since = "chinese_kingdom_landless_since";

    // 城市建城时的所属王国 id：供统计页「始建于」反查建城当年的在位年号与君主；
    // 旧档缺此键按 -1 读，若未易主则退读当前 kingdomID，易主旧城不猜史实。
    public const string city_founder_kingdom_id = "chinese_city_founder_kingdom_id";
    public const string city_local_identity = "chinese_city_local_identity";
    public const string city_conquest_kingdom_id = "chinese_city_conquest_kingdom_id";
}
