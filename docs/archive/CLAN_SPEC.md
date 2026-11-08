> **已归档（2026-11-08）**：历史资料，不据此实现。现行规则见 `docs/PATRIARCHAL_CONSTITUTION.md`，当前状态见 `docs/HANDOVER.md`，工程规矩见 `AGENTS.md`。

# 氏族规则规格（现行）

> **规范源**：[`docs/PATRIARCHAL_CONSTITUTION.md`](PATRIARCHAL_CONSTITUTION.md) v1.0（第八章讲氏族）。本文描述运行代码如何落实，冲突时以宪法为准。
> **实现**：`Code/Lineage/PatriarchalSystem.cs`（`EvaluateClanFounding` / `TrySelectClanChief` / `TrySplitBranches`）、`Code/Lineage/PatriarchalConstitution.cs`（`DecideClanFounding` / `DecideClanSplit`）、`Code/Lineage/GenealogyRepository.cs`（收族与分宗的合法单线）、`Code/Lineage/ClanBranchPlanner.cs`（分宗迁移名额）。

继承部分见 `SUCCESSION_SPEC.md`；这份只管「族本身」：谁进族、谁立族、族有多大、族姓怎么定。

## 一、族的定义

- 族的标识是**族姓**（`chinese_clan_surname`），由始祖定，之后不再变动。
- 族人 = 始祖的合法单线后代（建族与收族时向下取三代），加上通过出生、归宗、入别支进入的人。
- 族名（`clan.data.name`）在立族时按族姓生成，别支另取。
- 谱系根固定为 `Clan.data.founder_actor_id`（`Clan.newClan` 写入）。宗祧与分宗都从这里取证明，不猜、不改写。

## 二、入族

| 时机 | 规则 |
|---|---|
| 出生 | 读出生时固化的 `line_descent_law`，父系随父、母系随母、双系按法理层级选边；选中方有族则入 |
| 满员 | 不入，但记下 `chinese_origin_clan`，等成年再处理 |
| 一岁结算 | 出生时未入族的，按同一套选边再试一次（不重读父母文化） |
| 入族后 | 姓氏被族姓覆盖（`ClanLineagePatch.on_set_clan`） |
| 建族瞬间 | 原版 `convertFamilyToClan` 先于族姓写入拉人，这批子女由 `CollectFounderLine` + `NormalizeOne` 补改姓；时序不变 |

收族只收**合法单线三代**：`GenealogyArchive.LegalDescendants(founder, descent, 3)`。父系下女儿本人可以入族，但不沿女儿继续下收（母系镜像：儿子入族、不沿儿子下收）。旧档或断谱导致查不到的节点计入 unknown 并打日志，不强行入族、也不阻塞建族。

## 三、立族（C3 立统与继承分离）

判定函数：`PatriarchalSystem.EvaluateClanFounding` → `PatriarchalConstitution.DecideClanFounding`，纯数据、可被推演覆盖（`Tools/sim/ClanLineageSim.cs`）。

| 情形 | 动作 |
|---|---|
| 女性、本宗未满 | **归宗**（`JoinOrigin`） |
| 女性、本宗满、别支未满 | **入别支**（`JoinBranch`） |
| 女性、无宗可归 | **Reject**：女性不得成为新氏族或小宗始祖 |
| 男性、本宗未满 | **归宗** |
| 男性、本宗满、别支未满 | **入别支** |
| 男性、够立统资格（成年、有文明王国、按法度合性别） | **别子立族**：本宗已满 → `FoundSubline`；无本宗 → `FoundNew` |
| 男性、无宗可归又不够资格 | **Reject**，不找同城男性代立、不退回「最年长成员」 |
| 曾入过族后被逐出 | 不自动归宗、不自动立族 |
| 父母皆无族 | 永不为族（平民无宗） |

成年无族者的尝试顺序固定为「归宗 → 入别支 → 别子立族」，每一步都经过门面，不再由补丁自己判。

**为什么要「入别支」**：本宗满员时同一代可能有十几个旁支同时成年，人人都立族会让氏族数量指数膨胀。本宗记住最近开出的别支（`chinese_branch_clan`），后来者先填这一支，满了再开下一支。

## 四、规模

- 24 / 48 / 96 三档，无规模特质兜底 48；数值来自 `PatriarchalConfig`（`ClanSizeSmall/Medium/Large/Default`），补丁不直接读 `LineageRules`。
- 族长的子女入族不占上限名额，否则宗子可能绝嗣。
- 收族与出生都受上限约束。

## 五、命名

- 本族：`$founder_home$$founder_family_name$#氏#` / `#家#`（见 `name_generators/default/clans.json`）。**地望不可省**：模板不带 `$founder_home$` 的裸「姓+氏」已删除，否则别支只能拼出「晏翰野氏」，同姓不同地无法区分。
- 家族（原版 Family）：`$family_home$$family_name$#家#` / `#氏#`（`name_generators/default/families.json`，西幻档为 `$family_home$#-#$family_name$#…`）；`family_home` 由 `Code/Patches/FamilyNamePatch.cs` 取「城名 → 国名 → 随机真实城名」兜底，保证不出现裸名。
- 别支：以根宗族名为基，保留根干和种族后缀，拼别子名。例如「玄月台武氏」→「玄月台武翰野氏」，
  「灵霄阁路家」→「灵霄阁路子龙氏」，「绿谷家族」→「绿谷·阿斯塔妮娅家族」，「狂战部落」→「狂战·卡扎克部落」。完整规则见《宗法宪法》8.5.9。
- 西幻、精灵、兽人、矮人的名字不再跳过；姓名含「·」/ 空格时用「·」分隔。
- 重名时先插入直接父宗的别子名，仍重名再用「二房」「三房」等房号。实现为 `Code/Lineage/BranchNaming.cs` + `Code/Utils/KinUtils.cs` 的 `RenameAsBranch`。

## 六、五服别族（用证明深度，不用全局 generation）

满员别支是「没位置了」的被动分家；五服是礼制分家。

| 项 | 规则 |
|---|---|
| 计数 | 距始祖世数 = `GenealogyProof.DownDepth`（founder → 候选人的 Direct 证明），始祖本人为 1；**不用** `Actor.generation`、**不用**创建时间 |
| 触发 | 宗子更替时检查一次（`ClanSuccessionPatch` 只转发 `PatriarchalSystem.TrySplitBranches`），不做每帧扫描 |
| 条件 | 成年、在族内、男性、合法后代、世数 ≥ `BranchSplitGeneration`（默认 5）、名额未满、不在宗子直系 |
| 「不在宗子直系」 | 用证明判：候选不是宗子祖先、宗子不是候选后代、候选 ≠ 宗子 |
| 数量 | 每次宗子更替最多 1 支（`PatriarchalConfig.MaxBranchSplitPerChief`） |
| 谁走 | 满足条件者里世数更远 → 年龄更长 → 出生序 → id 最小的一人 |
| 迁谁 | 候选人及其**全部**合法后代（不设 depth < 4 截断），只迁当前同族成员 |
| 人数 | 新族受 `MAX_CLAN_SIZE` 约束：按距候选人近 → 远迁移，满则停止，未迁者留原族并打日志 |
| 新族 | `parent_clan_id` 指向原族、`clan_tier = 2`、`founder_generation` 重新起算；创建失败则一个成员都不动 |
| 命名 | 根宗根干 + 别子名 + 支后缀：本宗「徐氏」→ 小宗「徐子安氏」，详见宪法 8.5.9 |
| 旧档 | 缺少 `founder_generation` 或证明不足时跳过五服判定（保守 Keep），不猜、不写回 |

大宗（宗子一系）永远不迁，`clan_tier = 1`。

## 七、宗祧（C2 君统与宗祧可不同人）

- 普通氏族：`PatriarchalSystem.TrySelectClanChief(clan, exclude, out chief)`，用宗子法度从始祖证明出人选；无合格者返回 false，交原版 `Clan.getNextChief` 摄理。
- 皇家氏族：`RoyalChiefIsKing` 为真时宗主即国王；国王不属于本族时返回 false，不另立宗主。
- 新宗子上任后调用 `TrySplitBranch`；分宗失败不影响宗子更替。

## 八、已知缺口

- 五服只按「距始祖满五世」触发，不按高祖分组；严格的五服亲尽需要完整亲属图。
- 宗子没有「立嗣/过继」：族灭即族灭。王位有绝嗣立后（`SUCCESSION_SPEC.md` 第六节），宗子侧没有对应机制。
- 氏族数量没有全局上限，极端情况下仍可能偏多（当前靠「入别支」抑制）。
- 族产、祠堂、族学、族诛等一概没有。

## 九、血缘世系图（D23）

- 范围为本族始祖的全部可考后代，含进入别族的后代；当前族属仅为标签。
- 一人一个节点，通婚后代连接图内双亲；未知性别原生槽保留父母边，不引入外部配偶家系。
- 历代宗子表为独立任职记录，不用任职顺序推导亲子关系。
- 旧档缺关系明确提示；世系图不改变入族规模、五服分宗或继承规则。
- 画布层级按可靠父母边计算；列表世数按可确认的始祖代数计算，不用存活成员最小代数猜测。
