> **已归档（2026-11-08）**：历史资料，不据此实现。现行规则见 `docs/PATRIARCHAL_CONSTITUTION.md`，当前状态见 `docs/HANDOVER.md`，工程规矩见 `AGENTS.md`。

# 继承与宗法规格（现行）

> **规范源**：[`docs/PATRIARCHAL_CONSTITUTION.md`](PATRIARCHAL_CONSTITUTION.md) v1.0。本文描述运行代码如何落实宪法；与宪法冲突时以宪法为准。
> **实现**：`Code/Lineage/PatriarchalConstitution.cs`（纯规则，排序唯一入口）、`Code/Lineage/PatriarchalSystem.cs`（门面，把游戏对象翻译成请求）、`Code/Lineage/GenealogyRepository.cs`（谱系证明）。
> **旧实现**：`Code/Utils/LineageRuleCore.cs` 的排序已退场（DECISIONS D36），只在 `Tools/sim` 的历史用例里保留，生产路径不可达；`Tools/scripts/check-lineage-architecture.ps1` 会拦下任何回退。

## 一、输入

门面组装 `SuccessionRequest`，宪法只认这份纯数据：

| 字段 | 来源 | 说明 |
|---|---|---|
| `RootId` | 王位：法统始祖或前任；宗祧：`Clan.data.founder_actor_id` | 证明的根，必须与证明里的 `RootId` 一致 |
| `PreviousId` | 前任国王/宗子 | 前任本人永不入选 |
| `PreviousFatherId` / `PreviousMotherId` | 出生固化 + 谱系图 | 判「同父弟」「兄弟之子」用 |
| `PreviousPartnerId` | 发妻/发夫 | 判嫡庶；缺失时不区分嫡庶 |
| `Descent` | 出生固化 `line_descent_law` | 父系 / 母系 / 双系 |
| `Gender` | 出生固化 `line_mode` | 男系 / 女系 / 平权 |
| `Scope` | 君统 `Kingship` / 宗祧 `ClanHeadship` | 两套档位不同 |
| `Candidates` | KinIndex 中按合法单线（父系沿父／母系沿母／平权双亲）与法度性别筛出的活人 | `Clan.units` 只是引擎缓存，不作候选池；只含存活、非 rekt、属于本族/本国者（宪法 11.9） |

候选池不再预先按年龄或性别裁剪：能不能进、进第几档全部由宪法判（C5）。

## 二、继承顺序（C4 直系先于旁支，C6 诸子论长幼）

| 档 | 名称 | 判定 |
|---|---|---|
| 1 | 嫡子 | 是前任在本法度下的子女，且另一位父母是前任发妻/发夫 |
| 2 | 其余子 | 是前任在本法度下的子女 |
| 3 | 直系孙 | 证明为 `Direct`（`DownDepth >= 1`、路径完整、根=RootId） |
| 4 | 同父弟 | 证明为 `Collateral`，`UpDepth = 1`、`DownDepth = 1`，共同祖先=前任之父/母 |
| 5 | 兄弟之子 | `Collateral`，`UpDepth = 1`、`DownDepth = 2`，共同祖先同上 |
| 6 | 同代堂亲 | `Collateral`，`UpDepth = 2`、`DownDepth = 2` |
| 7 | 同线宗亲 | 其余有证明的旁支 |
| 8 | 异性承接 | 性别不合但 `AllowOppositeSex`（只在绝嗣兜底时打开） |

同档内比较顺序：**出生序 → 成人优先 → 证明距离 → id**。出生序未知的排在同档最后；成人优先只是同档内的次级比较，不存在「先把整池裁成成人」（旧规则已废止）。

因此：国王留下 6 岁嫡子、又有 30 岁堂兄时，嫡子在第 1 档、堂兄在第 6 档，嫡子继位；若只有未成年庶子与成年同父弟，庶子仍在第 2 档、弟弟在第 4 档，庶子继位。

## 三、宗祧（ClanHeadship）

宗祧只认下一代，不认兄终弟及、同代堂亲或长辈（`ResolveClanTier`）：

| 证明 | 档 |
|---|---|
| `UpDepth = 1`、`DownDepth = 1`（兄弟） | 0，不入池 |
| `UpDepth = 1`、`DownDepth = 2`（侄） | 5 |
| `DownDepth > UpDepth`（侄孙及更晚） | 5 + min(`DownDepth - UpDepth - 1`, 9) |
| 其余（长辈、同辈、无证明） | 0，不入池 |

无合格宗子时门面返回 false，交回原版 `Clan.getNextChief` 摄理；不得拿「全局 generation 最近」或「族内最年长」冒充宗子。

摄理与宗子分开记（D58）：

- 摄理者照旧执掌族务（原版 `Clan.setChief` 已生效），但**不写宗子流水**：不覆盖 `last_chief_*`、不写 `chief_generations`／`chief_relations`。
- 女性由原版回退选出时，只在 `acting_chiefs` 里记一条（`id;id`，上限 30，与 `past_chiefs` 对齐），「历代宗子」表按这份流水把她们排除，序号按剩下的合法宗子重排；整族只有摄理者时表给空态。
- 摄理者就任不触发五服别族（`ClanBranchSplitPatch` 遇女性直接返回）：世数与直系证明只对合法宗子成立。
- 宗祧锚点因此停在最近一位合法宗子上；下一任仍按那一任的血缘推演，摄理者不参与 `SelectSuccessor` 的排序。

皇家氏族：`RoyalChiefIsKing` 为真时宗主即国王。门面只在「国王属于本族且 `fitToRule`」时返回国王，否则返回 false（不另立宗主）。

## 四、证据裁判（C7 证据不足不得猜直系）

- 证明来自 `GenealogyRepository.Prove(root, candidate, descent)`：沿父系只走父、母系只走母、双系走两侧。
- `NormalizeProof` 会校验：`RootId` 与 `CommonAncestorId` 必须等于请求的根；`Direct` 要求 `DownDepth >= 1`；`Collateral` 要求两侧深度都 `>= 1`；路径首元素必须是根。任一条不满足即降为 `Unknown`。
- `Unknown` 不入池。旧档缺 `line_evidence_version` 时按 0 处理，只做保守回退，不凭 `Actor.generation` 或 `created_time` 补亲疏。
- 已故祖先可以进谱系图（供证明链），但永远不进候选池。

## 五、性别与法度（C11 出生固化）

三条法度在出生时固化进 `DataS`：`line_mode`（GenderLaw）、`line_descent_law`（DescentLaw）、`line_clan_law`（ClanLineLaw）。运行时只读固化值；无固化值的旧档由 `PatriarchalContextResolver.TryResolveExisting` 按「文化母权 + 种族」重算一次并回写。

- 君统不立女（C21）：父系王国只传男、母系王国镜像只传女、`elf` 平权不设性别门。没有本性别继承人时依次「过继同宗昭穆相当者 → 旁支 → 城主摄政（临时执政）→ 国除」；C8 的异性承接自 v1.1 起只在宗祧保留（C18），不再适用于君统。
- 女性不得开国（C3），不得为新氏族或小宗始祖（C18）。
- 原版 `SuccessionTool.getKingFromRoyalClan` 只按年龄与特质排序、不看性别，所以补丁在 **postfix** 里补一道最后否决（`KingdomSuccessionPatch.veto_female_king`）：与法度不符即置 `__result = null`，原版随即走城主摄政或裂国；城主层（`getKingFromLeaders`）是临时执政，C21 允许，不设性别门。
- 性别方向：种族 `elf` 平权优先，其次文化 `matriarchy` 母系，其余父系（`LineageRules.ResolveGenderMode`，只在出生解析时调用）。

## 六、绝嗣与立后（C12 遍历不截断）

`PatriarchalSystem.FindExtinctionHeir` → `LineageExtinctionSearch.Build`：

- 种子是故王/故宗子的**全部合法子女**（含已出嫁的女儿这一支），按出生序入队。
- BFS 只沿合法单线下探（父系走父、母系走母、平权双线），`visited` 去重、不设深度上限；中间人不合格、已死、已婚外地、已是他国国王，都继续展开其子女。
- 血亲排序：**距故王代数 → 出生序 → 成人 → id**。配偶跳过本人，但其子女仍可承血统。
- 血亲为空才用城主档，且城主要排除故王本人与配偶（替代原版 `getKingFromLeaders` 的属性骰）。
- 谱系成环或数据异常时置 `Truncated` 并停止，不静默接受半截结果。
- 只在本人所在王国找；三档全空才返回 false。

## 七、建国、立族、分宗

建国：五条路径统一收口 `KingdomManager.makeNewCivKingdom`，由 `PatriarchalConstitution.DecideFounding` 判：女性 → `Rejected`；`MaleOnlyFounding=false` → `Provisional`（非王朝，不追认太祖，可长期保持）；其余 → `Dynastic`。

立族（`DecideClanFounding`）：

1. 女性：本宗未满 → 归宗；别支未满 → 入别支；否则 Reject（不得新立）。
2. 男性：本宗未满 → 归宗；别支未满 → 入别支；够立统资格 → 别子立族（FoundSubline / FoundNew）；否则 Reject。
3. 不得悄悄找同城男性代立，也不得退回「最年长成员」。

分宗（`DecideClanSplit`）：世数用 `GenealogyProof.DownDepth`（证明深度），不用 `Actor.generation`、不用创建时间；同时满足「世数 ≥ `BranchSplitGeneration`」「名额未满」「非宗子直系」「非女性」才 Split。迁移候选及其全部合法后代，受 `MAX_CLAN_SIZE` 限制：满则停止，未迁者留原族并打日志；新族创建失败则一个成员都不动。

## 八、失败与回退

- 补丁 prefix 拿不到结论时返回 true，让原版继续；填不出 `__result` 绝不返回 false。
- 门面内部异常一律 catch、写日志、返回 false（等于交回原版），不把继承卡死。
- 排序是确定性的：同一输入必须同一结果（同档内以 id 收尾）。

## 九、用例对照

| 用例文件 | 覆盖 |
|---|---|
| `Tools/sim/ClanLineageSim.cs` | 立族门禁（女性归宗/不得立族）、收族合法单线、宗祧证明深度、五服分宗与人数上限，共 17 条 |
| `Tools/sim/GenealogyRepositorySim.cs` | 谱系证明（Direct/Collateral/Unknown、路径完整性、旧档保守） |
| `Tools/sim/LineageTermsSim.cs` | 称谓与「第 N 世」文案（尔雅九族） |
| `Tools/ledger-sim/ActingChiefCases.cs` | 摄理者流水：追加／去重／30 条上限／按 id 精确命中，共 4 条 |
| `Tools/sim/ReignStatsSim.cs` | 在位纪略的疆域/战争/战损摘要 |
| `Tools/sim/Program.cs`（历史部分） | 旧 `LineageRuleCore` 排序用例。**只作为回归基线，不代表现行规则**；对应规则已被 D36 废止 |

## 附：被废止的旧规则（历史）

以下内容曾写在本文正文里，现全部废止，保留以便对照旧存档与旧日志：

- 「嫡出 → 庶出 → 同辈 → 侄 → 同代 → 族内其余」的共享顺序，以及用 `Actor.generation` 判断同代/代距；
- 「存在可继承子女时子女档优先，但无子女时整池成人优先」的成人优先策略；
- 宗祧按全局 generation 比较、允许同辈兄弟承继；
- 绝嗣时「女系后代 → 女系孙辈 → 本国城主」三档里成人最外层优先、且只从女儿起算。

现行规则见本文二至六节与《宗法宪法》C1–C13。
