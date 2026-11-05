# 宗籍归正与君王本纪 实施计划

> REQUIRED SUB-SKILL: 本计划按仓库既有工程手册执行；编码前先读 `AGENTS.md` 与 `docs/PATRIARCHAL_CONSTITUTION.md`。
> 规则基线：`docs/PATRIARCHAL_CONSTITUTION.md` v1.0（C1–C16）+ `docs/DECISIONS.md` D36「宗法宪法整合」。
> 日期：2026-11-05　适用：模组根 `全文明种族版中文名v2.0（风格切换版）手机可用/`

**Goal:** 让「族」重新成为父系法理的载体，让「君统」重新成为可读的史书：孩子随父不随母；族统不传女、宁虚位不逾制；王位更迭写成有谥号、庙号、年号与编年事件的「本纪」。

**Architecture:** 纯逻辑（Rules / Elector / Titling / Chronicle）→ 门面（PatriarchalSystem、PolityStateMachine）→ 补丁（BabyHelper、ClanSuccession、KingdomSuccession）→ UI（KingdomLineageTab）。补丁只做转发、填 `__result`、写回，判定一律在门面与纯逻辑层。

**Tech Stack:** C# net6.0（NML 运行时编译 Code/**/*.cs）、Harmony、Unity uGUI、PowerShell 5.1 校验脚本、既有 Tools/sim 推演工程。

---

## 0. 一句话

三件事：**孩子随父不随母**（族籍按出生法度固化）；**族统不传女**（宁虚位，不逾制；无男则让给同宗别支的成年男性，按声望）；**君统写成史书**（本纪、谥号、庙号、年号、编年，含每一次继位该怎么落笔）。

### 已定与待定

1. **君统是否也禁女？——已定（2026-11-05）：禁。** 用户原话「君统也不许女」。宗法制两套预设各自只在本性别内选：父系预设王位只传男，母系预设镜像为只传女；无本性别继承人时依次走「过继同宗昭穆相当者 → 旁支本性别 → 城主摄政（临时执政，非太祖）→ 国除」，不再「绝嗣先给女性」。精灵平权是否也禁，暂不动（按 2.3.4 男女平等），若也要禁另开一条。条文编号 **C21**，与 C8 冲突处以 C21 为准（C8 只在宗祧上保留）。

2. **女族长怎么处置？** 默认：先在同宗别支里过继一名昭穆相当的成年男性（记 adopted_from_clan），实在没有才虚位；若你更想「一律虚位、不许过继」，改一个开关。
3. **迁籍力度？** 默认：只迁能证明错籍的人（父在且父有族）；clan 2、40 这种「全族都不是始祖后代」的会被清空、族号自然消亡；若你想保留族号只换人，需要另立「族产/族号继承」规则。

---

## 1. 契约基线（不可协商）

1. 判定只在 `PatriarchalSystem` 与 `Code/Lineage/*` 纯逻辑层；`Code/Patches/*` 只转发、填 `__result`、写回。
2. 女性可以入族、可以被记录、可以摄政；**不得**成为宗子、族长、新立宗族始祖，**也不得继承王位**（C21，2026-11-05 定）。王位无本性别继承人时走「过继 → 旁支 → 城主摄政 → 国除」。
3. 族籍按**出生时固化的法度**决定：父系随父族，父无族则子无族；母系镜像；双系保留原版。**不得**因母亲是城主/国王而归母族。
4. 无合格男性继承人时，宗祧**虚位**（`chief_id = 0`）：绝不立女，绝不拉无血缘的同族充数。
5. 君统的一切证明以**王朝太祖**为根；临时法统（Provisional）转正必须验血亲；验不过就另起临时，不追认旧太祖。
6. 史书只记事实：文案由纯逻辑按数据生成，模板里不写死具体人名、国名、年份。
7. 旧档不猜：缺证据保守 Unknown；归正只做**可证明**的迁移，幂等、有日志、可审计。
8. 双语键同步（`Locales/ch.json` 繁体、`Locales/cz.json` 简体）；DataS 键只在 `Code/Constants/DataS.cs` 定义。
9. 大文件禁止 read 全文 + write 全文回写（D34 截断事故的教训）。
10. 每轮 `Tools/scripts/run-checks.ps1` 全绿 + 架构守门 0 违例；未实机项写进 `docs/HANDOVER.md`。

---

## 2. 新增宪法条文

| 条文 | 内容 | 违反后果 |
| --- | --- | --- |
| **C17 族籍随法度** | 出生即按父系/母系法度归族；父系下父无族则子无族；不因母系势力改籍 | 族籍漂移、全族无始祖后代 |
| **C18 宗祧不立女** | 宗子/族长只能由男性担任；无男则先过继同宗昭穆相当者，再无可虚位 | 女性族长、族统断链 |
| **C19 君统以太祖为根** | 王朝法统只认太祖及其合法后代；临时法统转正须验血亲 | 延祐式「太祖姓长孙、国王姓林」 |
| **C20 史书只记事实** | 本纪、谥号、年号由数据与规则生成；不手写具体史实 | 文案与存档不符、无法回溯 |
| **C21 君统不立女** | 宗法制父系预设王位只传男（母系镜像只传女）；无本性别继承人依次过继同宗、旁支、城主摄政、国除；女性不得继承王位 | 女王、女主卷、法统漂移 |

C17–C21 与 C1–C16 冲突时，以本计划为准并回写 `PATRIARCHAL_CONSTITUTION.md`（已升 v1.1，见该文件 C21 与 11.6）。

---

## 3. 当前事实（save11 审计，2026-11-05）

| 项目 | 实测 | 结论 |
| --- | --- | --- |
| 活人 / 有族 / 族 / 王国 | 942 / 785 / 122 / 8（2 存活） | 样本足够 |
| 继位记录 | 38 条，30 次更替（正常 21、被弑 9） | 可回放 |
| 硬违宪 | 2 条（叶尔羌 164、驹国 196）：同族但全谱系无共同祖先 | 原版兜底塞人 |
| 延祐法统 | 太祖 50，150 年后 7 任均非 50 后代 | 法统未锚太祖 |
| 驹国 | 6 代 Provisional，太祖姓长孙、皇家氏族姓兰 | 临时法统被追认 |
| 女族长 | 21 位，全部落在族内男性为 0 的族 | 属绝嗣承接，非制度性立女 |
| 非始祖后代族长 | 3 位（clan 2 / 40 / 196），clan 2、40 全族无始祖后代 | 族籍漂移 |
| 分宗 | 41 个 tier2 族，0 超限、0 卡满，世数全部 ≥5 | 规模控制有效 |
| 悬空父族 | clan 277 → parent 69（已不存在） | 需清理 |
| 族法 | 785 人全部 MaleOnly / Patrilineal | 法度单源可用 |

**结论：** 制度框架（D36）是对的，坏在三处「兜底」——原版 `getNextChief` 不看性别与血缘、临时法统只判性别、族籍可随母。本计划就是补这三个口子，再把结果写成史书。

---

## 4. 设计一：族籍归正（C17）

### 4.1 规则表

| 出生法度 | 父有族 | 父无族 | 结果 |
| --- | --- | --- | --- |
| Patrilineal（默认） | 是 | — | 入父族；父族满员则**无族**，不回母族 |
| Patrilineal | — | 是 | 无族（等成年后走立族/归宗流程） |
| Matrilineal | — | — | 入母族；母族满员则无族 |
| Bilateral | — | — | 保留原版 `BabyHelper.checkGreatClan` 行为 |

### 4.2 出生路径

- 游戏事实：`BabyHelper.applyParentsMeta(Actor pParent1, Actor pParent2, Actor pBaby)`，`pParent1 = 父`、`pParent2 = 母`；内部调 `checkGreatClan` 后 `if (clan != null && !clan.isFull()) pBaby.setClan(clan)`。
- 补丁：**prefix** `BabyHelper.checkGreatClan(Actor pParent1, Actor pParent2)`
  - 解析出生法度（`PatriarchalContextResolver.ResolveForBirth` 或 `PatriarchalSystem.ResolveLineLaws`，取父/母所属王国的法度，回退 MaleOnly/Patrilineal）。
  - Patrilineal → `__result = (pParent1 != null ? pParent1.clan : null)`，`return false`。
  - Matrilineal → `__result = (pParent2 != null ? pParent2.clan : null)`，`return false`。
  - Bilateral / 解析失败 → `return true`（原版）。
- 满员判定仍由原版 `isFull()` 做；父族满 → 孩子无族，**不**回退母族。
- 此处不写姓：改姓仍由 `ClanFoundingPatch.on_set_clan` 统一处理，避免两处写。

### 4.3 存量归正器

新增 `Code/Lineage/ClanRegistryRules.cs`（纯逻辑）与 `Code/Lineage/ClanRegistryAuditor.cs`（适配）。

纯逻辑签名：

    public struct RegistryMove { public long ActorId; public long FromClanId; public long ToClanId; }
    public static List<RegistryMove> Plan(IReadOnlyList<RegistryActor> pActors, IReadOnlyList<RegistryClan> pClans, DescentLaw pDescent, int pMaxMoves)

- 输入是纯数据快照（id、父 id、母 id、clan id、是否国王、是否族长、是否始祖），便于 `Tools/sim` 直测。
- 规则：
  1. 只处理活人、有族、父存在且父有族者；父系下 `actor.clan != father.clan` 且本人不是该族始祖/族长/国王 → 迁往父族。
  2. 父无族 → 清族（`setClan(null)`），不迁母族。
  3. 母系镜像（走母槽）。
  4. 双系、父不详、族已满 → 跳过并计数。
- 例外与顺序：国王 > 族长 > 始祖 > 普通人。国王、族长若需迁移，**先卸任**（`setChief(null)` / 清 `data.chief_id`，需实测 API）再迁；始祖不迁（改由「族已无合法后代」标记处理）。
- 皇家氏族成员暂不迁，由 Task 6 统一绑太祖后再归正。
- 上限 500 人/次，超出留待下次；全程日志 `[CN_Registry] moved=N kept=M skipped=K`。
- 悬空父族：`parent_clan_id` 指向不存在的族 → 置 0 + 日志。
- 触发：世界加载完成后一次（`World.loadWorld` postfix 或 ModClass 延迟一帧），不每帧跑；幂等。

### 4.4 风险

- clan 2、40 这类「全族无始祖后代」的族，归正后会被清空 → 允许自然消亡，UI 不显示空族，不强行合并。
- 迁移会触发 `on_set_clan` 的改姓（既有开关 `NormalizeSurnameOnClanJoin`）→ 迁移后姓随新族，属预期；关闭该开关时保留原姓，文档写明。
- 大存档迁移有卡顿 → 分批 500 + 仅加载时跑 + 日志可审计。

---

## 5. 设计二：宗祧不立女（C18）

### 5.1 选举顺序（`Code/Lineage/ClanChiefElector.cs`，纯逻辑）

1. **首任**：始祖在世且为男 → 始祖本人；否则进入第 2 档。
2. **合法男系**：`GenealogyProof` 为 Direct、`DownDepth >= 1`、成年、男性、在族 → 按「世数近 → 声望高 → 年龄长 → 出生序小 → id 小」。
3. **同宗别支过继**：本族无合格男性时，从**同根宗族**（沿 `parent_clan_id` 上溯到 root，含 root 的其它分支族）选「昭穆相当（与空缺世代同代或低一代）、成年、男性、未婚配限制不论」，按「代差近 → 声望高 → 年龄长 → id 小」；选中者**过继入本族**（`setClan`），记 `adopted_from_clan`，再立为宗子。
4. **虚位**：以上皆无 → `chief_id = 0`，族谱 UI 标「宗祧虚位」，日志 `[CN_Clan] 宗祧虚位：<族名>`。

> 用户口径：「没办法就要让给其他分支的成年男性和声望」——第 3 档即此意；**不是**从同族随便拉一个无血缘的人。

### 5.2 皇族

- 皇族宗子不得是女性国王：女王在位 → 宗子另选合法男性；无则虚位。
- `after_king_set` 仅在国王为男时 `clan.setChief(king)`；女王在位期间不动宗子。
- 皇家氏族绑定见 Task 6：绑太祖之族，不绑当朝国王之族。

### 5.3 脏缓存

- 现状 `TrySelectClanChief` 遇 `isDirtyUnits()` 直接 `return false`，把决定权交回原版（原版不看性别）。
- 改为：不依赖 `clan.units` 缓存，直接扫 `World.world.units.units_only_alive` 建候选（与 `CountMembers` 同源）。宗祧是低频事件，扫全量可接受。

### 5.4 veto 语义（关键）

新增枚举与签名：

    public enum ClanChiefOutcome { Selected, Vacant, NotHandled }

    public static bool TrySelectClanChief(Clan pClan, Actor pExcludeActor, out Actor pResult, out ClanChiefOutcome pOutcome)

- `Selected` → 补丁 `__result = pick; return false`。
- `Vacant` → 补丁 `__result = null; return false`：**明确阻止原版立女/立无血缘者**，宁可不设族长。
- `NotHandled`（脏数据、异常、族不可用）→ `return true`，交原版兜底。
- 所有门面异常 catch → `NotHandled` + 日志，不让异常穿透 Harmony。

### 5.5 测试（`Tools/sim/ClanChiefSim.cs`，≥10 条）

- 合法长子优先于旁支；女不立（即使唯一在世成员）；虚位（全族仅女/幼男）；
- 同宗别支过继：世数近者优先、声望高者优先；
- 皇族：女王在位 → 宗子另选男；无男 → 虚位；
- 首任 = 始祖；
- 脏缓存下仍能选出人；
- 无血缘同族成员**不**被选中（对照 clan 2 场景）。

---

## 6. 设计三：法统锚定（C19，本纪的地基）

没有这一层，本纪写出来的「太祖」就是假的。

### 6.1 修改点

1. `PatriarchalSystem.TryExtinction`：选人根从 `pPreviousId` 改为「王朝态取 `authority.DynastyFounderId`，否则取 `pPreviousId`」。
2. `PolityStateMachine.ApplyProvisionalHeir`：同性别 **且** `GenealogyArchive.Prove(DynastyFounderId, heirId)` 为 Direct → 才恢复 Dynastic；否则 → `Provisional(newFounder = heir)`，**不追认旧太祖**。
3. `EnsureDynasticInstitutions`：`royal_clan` 绑定太祖所在族（`founder.clan`），不绑当朝国王之族；女王在位不改绑。
4. `KingdomSuccessionPatch`：王朝态且门面判「无合法继承人」→ 允许城主路径，但结果写 Provisional；**不得**让原版直接立同族无血缘者。补丁需带 veto（`__result = null` 只在游戏允许空位时用；否则走城主并写 Provisional）。
5. 悬空 `parent_clan_id` 清理（Task 3 一并做）。

### 6.2 测试（`Tools/sim/PolityAnchorSim.cs`，≥8 条）

- 延祐回放：150 观澜不得以 50 为太祖继统（应判 Provisional）；
- 321 林狂歌不得恢复太祖 50；
- 驹国 195 起连续 Provisional 后，太祖不得被追认；
- 同性别但无血缘 → 仍 Provisional；
- 同性别且有血缘 → Dynastic；
- 女王在位不影响 royal_clan 绑定；
- 太祖无族 → royal_clan 置空并日志；
- 绝嗣 BFS 从太祖出发（不从前任）。

---

## 7. 设计四：君王本纪（C20）

### 7.1 数据（账本 v4 → v5）

`ReignRecord` 新增：

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| templeName | string | 庙号（太祖/太宗/世宗/高宗…），可空 |
| posthumousName | string | 谥号单字（武/文/景/殇…），可空 |
| eraName | string | 年号两字，可空 |
| eraStartYear | int | 改元之年（世界年） |
| accessionKind | enum | 继统/立孙/兄终弟及/旁支入继/过继/摄政/权领/弑立/出奔/复国 |
| events | List<ReignEvent> | 编年事件 |

`ReignEvent`：`year`（在位第 N 年）、`kind`（WarWon/WarLost/Peace/CityGain/CityLoss/Famine/Plague/ClanSplit/Founding/Usurp/Extinction）、`a/b/c`（数值参数，如城数、死亡数、对方国 id）。

- 序列化：DTO v5；读 v4 时缺字段走惰性生成（`derived = true`），不写回旧档除非用户导出。
- 兼容：`line_evidence_version` 不改（仍是证据版本，与本结构无关）。

### 7.2 谥法（`Code/Lineage/ReignTitling.cs`，纯逻辑）

| 条件（按优先级） | 谥 | 字义 |
| --- | --- | --- |
| 开国始祖 | 高 / 武 | 创业垂统 |
| 拓土 ≥ +20% 或 胜战 ≥ 3 | 武 / 桓 / 襄 | 克定祸乱、辟土服远 |
| 守成：无失土、败战 ≤ 1 | 文 / 景 / 成 | 经天纬地、布义行刚 |
| 失土 或 败战 ≥ 2 | 殇 / 哀 / 悼 | 未家短折、早孤短折 |
| 在位 < 5 年 | 悼 / 殇 | 短祚 |
| 绝嗣 / 被弑 | 哀 / 愍 | 恭仁短折、在国逢难 |
| 复国 / 中兴 | 光 / 昭 | 光复旧物 |

- 同朝不重复：同字已被占用则顺次取下一个候选。
- 女性不称帝：若出现女王/摄政，记「王后某氏摄政」而不给谥号；本计划目标是不再出现女主继统，此条只作兜底。

### 7.3 庙号

| 条件 | 庙号 |
| --- | --- |
| 王朝第一任 | 太祖 |
| 第二任且拓土 | 太宗 |
| 在位 ≥ 25 年且守成 | 世宗 |
| 复国/中兴 | 高宗 / 中宗 |
| 民庶（人口 +30%） | 仁宗 |
| 文治（无败战、城不减） | 宣宗 |

- 每位至多一个，同朝不重复；太祖固定给开国者。

### 7.4 年号

- 两字，取自新增「年号字库」（首字 16、次字 16，共 256 组合）；种子 = `hash(founderId, seq, worldSeed)`，确定性、可重放。
- 同朝不重复；即位当年即元年；改元只在新君即位时发生。
- 例：承光、永熙、景元、绍武、天祐。

### 7.5 继承事件怎么写（核心交付）

十二类模板（`Code/Debug/ReignChronicleText.cs`，纯逻辑拼装，变量由数据填）：

| # | 场景 | 模板 | 例 |
| --- | --- | --- | --- |
| 1 | 嫡长继统 | 「{年}，王崩，太子{名}即位，改元{年号}。」 | 「元年，王崩，太子承业即位，改元承光。」 |
| 2 | 立孙 | 「{年}，王崩，太子早卒，立嫡孙{名}。」 | 「二十四年，王崩，太子早卒，立嫡孙昭。」 |
| 3 | 兄终弟及 | 「{年}，王崩，无嗣，弟{名}以次立。」 | 「九年，王崩，无嗣，弟桓以次立。」 |
| 4 | 旁支入继 | 「{年}，王崩，国统中绝，宗室议立{名}（{支}{世}），入继大统。」 | 「七年，王崩，国统中绝，宗室议立靖（次支五世），入继大统。」 |
| 5 | 过继立嗣 | 「{年}，王无男，立同宗{名}为嗣，{名}入族，遂继。」 | 「十一年，王无男，立同宗朗为嗣，朗入族，遂继。」 |
| 6 | 摄政 | 「{年}，王崩，嗣子幼，王后{氏}摄政，改元{年号}；{n}年归政。」 | 「三年，王崩，嗣子幼，王后姜氏摄政，改元永熙；七年归政。」 |
| 7 | 权领（虚位） | 「{年}，王崩，宗室无人，城主{名}权领国事，史称『临时』。」 | 「五年，王崩，宗室无人，城主岩权领国事，史称『临时』。」 |
| 8 | 弑君 | 「{年}，{名}弑其君而自立，改元{年号}。」 | 「十二年，猛弑其君而自立，改元绍武。」 |
| 9 | 出奔 | 「{年}，王出奔，国不可一日无君，宗室立{名}。」 | 「八年，王出奔，国不可一日无君，宗室立平。」 |
| 10 | 复国 | 「{年}，{名}自外归，复先王之业，改元{年号}。」 | 「十六年，光自外归，复先王之业，改元光复。」 |
| 11 | 分宗 | 「{年}，别子{名}受封，别为{氏}。」 | 「七年，别子季受封，别为河东季氏。」 |
| 12 | 绝嗣 | 「{年}，王崩，无嗣，国除。」 | 「三年，王崩，无嗣，国除。」 |

> 变量占位统一用 `{年}{名}{年号}{氏}{n}{支}{世}`；姓名取存档真名，年号取 7.4，支/世取 `GenealogyProof` 的 UpDepth/DownDepth，禁止用 `Actor.generation`。

### 7.6 编年条目（在位纪略的史书化）

- 元年：改元{年号}，都{都城}，城{n}，民{m}。
- 战事：{N}年，伐{国}，克城{k}。/ {国}来伐，失城{k}。/ 与{国}和。
- 内政：{N}年，大饥，死者{d}。/ 大疫，死者{d}。
- 宗族：{N}年，别子{名}别为{氏}。
- 末行：王在位{n}年，崩/被弑/出奔，葬{都城}{陵名}。

### 7.7 UI（`Code/UI/KingdomLineageTab.cs`）

- 卷首：「◤ {国号} ◢ 本纪」+ 小字「第 {n} 卷 · 太祖以下」；国色作分隔线。
- 每位君主：
  - 第一行：**{谥号}{庙号}**（{年号}） · 在位 {n} 年 · 与前任 {长子/次子/…}
  - 第二行（默认折叠）：即位叙事一句（7.5 的模板结果）
  - 展开：编年条目（8pt，年份金色、正文米白，逐条缩进）
- 折叠态整行可点（沿用 D33 的 ▲/▼）；「展开全部」可选。
- 顶部按钮：「导出本纪」（写 `{国号}本纪.txt` 到存档目录）。
- 视觉：漆底、金线（`ClanPanelUi.Plate` / `Hairline`），不再用原版红底白字。

### 7.8 示例：延祐皇朝（按新规则重写）

    卷一 · 太祖 武皇帝（承光）
      元年，改元承光，都玉门，城十二，民三百四十。
      三年，伐月氏，克城二。
      二十四年，王崩，葬玉门原。

    卷二 · 世宗 文皇帝（永熙）
      元年，王崩，太子早卒，立嫡孙昭。
      ……

    附 · 临时
      一百五十年，王崩，宗室无人，城主观澜权领国事，史称「临时」。
      （按新规：观澜非太祖后，不得入本纪；另起「临时」卷，不追认太祖。）

> 这一段就是用户要的「中间的继承事件怎么写」：不是一句「某某继位」，而是按**继位方式**选模板、按**在位数据**补编年、按**谥法**定标题。

---

## 8. 任务分解

### Task 0　开关与常量（0.5 轮）

- [ ] `PatriarchalConfig` 新增：`EnforceClanRegistry`、`FemaleChiefPolicy`（Vacant/AdoptOnly）、`ChronicleEnabled`、`MaxRegistryMovesPerLoad`（500）。
- [ ] `PatriarchalSystem` 暴露只读属性，补丁层不读 `LineageRules`。
- [ ] 验收：`verify-build.ps1` 0/0。

### Task 1　族籍纯逻辑（1 轮）

- [ ] 新增 `Code/Lineage/ClanRegistryRules.cs`：`Plan(...)` 返回迁移清单（见 4.3）。
- [ ] 新增 `Tools/sim/ClanRegistrySim.cs` ≥12 条：父系随父、父无族则无族、母系镜像、双系跳过、满员不迁、国王/族长先卸任、始祖不迁、悬空父族、上限截断、幂等重跑为空。
- [ ] 挂 `SuccessionSim.csproj` + `Program.RunClanRegistryScenarios()`。
- [ ] 验收：推演新增全过。

### Task 2　出生归籍（0.5 轮）

- [ ] 新增 `Code/Patches/ClanRegistryPatch.cs`：prefix `BabyHelper.checkGreatClan`（4.2）。
- [ ] 确认 `pParent1 = 父`（`BabyMaker.cs:214/217` 已证）。
- [ ] 实机前用 `Tools/sim` 的假数据测不了 Harmony，改为 `Tools/ledger-sim` 里做一次「法度→父/母槽」纯逻辑测试。
- [ ] 验收：build 0/0；手工核对 3 个新生儿的 `clan_id == father.clan_id`。

### Task 3　存量归正（1.5 轮）

- [ ] 新增 `Code/Lineage/ClanRegistryAuditor.cs`（适配层）：读世界 → 快照 → `Plan` → 执行 `setClan` / 卸任 / 清悬空父族。
- [ ] 挂世界加载后一次（`World.loadWorld` postfix 或 ModClass 延迟一帧），带 `done` 标记防重入。
- [ ] 日志 `[CN_Registry]` 汇总；上限 500。
- [ ] 验收：save11 副本上跑一遍，clan 2/40/196 的非法成员迁出或清族；clan 277 父族指针归 0；无异常。

### Task 4　宗祧纯逻辑（1 轮）

- [ ] 新增 `Code/Lineage/ClanChiefElector.cs`：`Elect(ClanSnapshot, ...)` → `{ Outcome, ActorId, AdoptedFromClanId }`。
- [ ] 新增 `Tools/sim/ClanChiefSim.cs` ≥10 条（5.5）。
- [ ] 验收：女不立、虚位、过继、声望排序、皇族另选全部覆盖。

### Task 5　门面与补丁接线（1.5 轮）

- [ ] 重写 `PatriarchalSystem.TrySelectClanChief`：扫世界建候选、去 `isDirtyUnits` 短路、`out ClanChiefOutcome`、女性硬校验、异常 → `NotHandled`。
- [ ] `ClanSuccessionPatch.pick_next_chief`：三分支（Selected/Vacant/NotHandled），Vacant 时 `__result = null; return false`。
- [ ] `after_king_set`：仅男王 `setChief`。
- [ ] 验收：save11 回放中 21 位女族长全部转虚位或过继男；3 位非始祖族长被替换。

### Task 6　法统锚定（1.5 轮）

- [ ] `TryExtinction` 根改太祖；`ApplyProvisionalHeir` 验血亲；`royal_clan` 绑太祖之族。
- [ ] `KingdomSuccessionPatch` 王朝态 veto 无血缘同族。
- [ ] 新增 `Tools/sim/PolityAnchorSim.cs` ≥8 条（6.2）。
- [ ] 验收：延祐 150/321、驹国 195 三个场景不再出现「太祖与国王不同姓」。

### Task 7　账本 v5（1 轮）

- [ ] `ReignRecord` 扩字段 + `ReignEvent`；DTO v5；v4 读入惰性生成。
- [ ] `LineageLedger.RecordReignEvent(...)`；战争/分宗/建国/绝嗣补丁接入。
- [ ] 验收：`ledger-sim` 增 4 条（v4 读、v5 往返、事件保序、缺字段不抛）。

### Task 8　谥号/庙号/年号（1 轮）

- [ ] `Code/Lineage/ReignTitling.cs`：`Posthumous(stats)`、`Temple(seq, stats)`、`Era(seed, seq)`。
- [ ] 年号字库进 `word_libraries/`（或 `data/` 下的只读 json），不进代码硬编码。
- [ ] `Tools/sim/ReignTitlingSim.cs` ≥20 条：拓土→武、守成→文、败战→殇、短祚→悼、同朝不重复、确定性、年号不重复。
- [ ] 验收：全过。

### Task 9　本纪文本（1 轮）

- [ ] `Code/Debug/ReignChronicleText.cs`：`Accession(kind, vars)`、`Annals(record)`、`VolumeHeader(dynasty)`。
- [ ] 12 类模板（7.5）+ 编年（7.6）；变量缺省有回退（「某」），不抛异常。
- [ ] `Tools/sim/ReignChronicleSim.cs` ≥15 条：每类模板一条、变量替换、空数据、超长名截断、双语键缺失回退。
- [ ] 验收：全过。

### Task 10　UI 本纪（2 轮）

- [ ] `KingdomLineageTab` 重排：卷首、君主标题行、折叠叙事、展开编年、导出按钮。
- [ ] 新增双语键约 12 个：`cn_reign_volume`、`cn_reign_temple`、`cn_reign_era`、`cn_reign_accession`、`cn_reign_annals`、`cn_reign_export`、`cn_reign_vacant`、`cn_reign_provisional` 等。
- [ ] 窄窗（<220）降级：隐藏庙号列、叙事折行。
- [ ] 验收：mock 图 + 实机（重启后）各一次；导出文件可读。

### Task 11　文档与守门（1 轮）

- [ ] `docs/PATRIARCHAL_CONSTITUTION.md` 升 v1.1，加 C17–C20。
- [ ] `docs/SUCCESSION_SPEC.md`：法统锚定、临时转正、无血缘 veto。
- [ ] `docs/CLAN_SPEC.md`：族籍表、宗祧虚位/过继、女不立。
- [ ] `docs/DECISIONS.md` 追加 D37（族籍归正）与 D38（本纪），并给 D20–D22 补「已被 D37 部分取代」。
- [ ] `docs/HANDOVER.md` 4.19/4.20 + 未实机清单。
- [ ] `docs/BACKLOG.md` 关闭 N12/N13，新增 U29/U30。
- [ ] `Tools/scripts/check-lineage-architecture.ps1` 增 3 条：补丁不得直接 `setClan`（除注册补丁）、不得出现「女主」分支、UI 不得拼历史文案（须调 `ReignChronicleText`）。
- [ ] `run-checks.ps1` 全绿；`git status` 只含预期文件。

---

## 9. 验收矩阵

| # | 场景 | 期望 | 证据 |
| --- | --- | --- | --- |
| 1 | save11：150 观澜继位 | 判 Provisional，不写入延祐太祖世系 | `PolityAnchorSim` + 存档回放 |
| 2 | save11：321 林狂歌 | 不恢复太祖 50 | 同上 |
| 3 | save11：驹国 195–321 | 连续 Provisional，太祖不追认 | 同上 |
| 4 | save11：叶尔羌 164、驹国 196 | 不再出现同族无血缘继位 | `audit-save.py` violations=0 |
| 5 | save11：21 位女族长 | 全部虚位或过继男 | `ClanChiefSim` + 回放 |
| 6 | save11：clan 2/40/196 | 非法成员迁出，族长重选 | 回放日志 |
| 7 | save11：clan 277 悬空父族 | 指针归 0 | 回放日志 |
| 8 | 新档：母为城主、父有族 | 孩子入父族 | 实机抽查 3 例 |
| 9 | 新档：父无族、母有族 | 孩子无族，成年后归宗 | 实机抽查 |
| 10 | 本纪：任一王朝 | 谥号/庙号/年号齐全，编年可读 | UI 截图 + 导出 txt |
| 11 | 本纪：被弑/绝嗣/复国 | 用对应模板，不写错 | `ReignChronicleSim` |
| 12 | 性能 | 942 人加载 < 1s；3000 节点绝嗣预算 | `Tools/sim` 计时 |

---

## 10. 风险与回滚

| 风险 | 影响 | 对策 |
| --- | --- | --- |
| 归正把族长迁走 | 族短时无主 | 先卸任再迁，迁后立即重选；虚位可接受 |
| 归正清空小族 | 族消失 | 允许自然消亡；不合并、不复活 |
| 虚位导致 UI 空宗子 | 观感 | UI 明写「宗祧虚位」，不显示空白 |
| 本纪文案与存档不符 | 信任 | 文案只由 `ReignChronicleText` 生成，禁 UI 手拼 |
| 旧档 v4 缺字段 | 崩溃 | 惰性生成 + `derived` 标记，不写回 |
| 迁移卡顿 | 体验 | 500/次、仅加载时、日志 |
| Harmony 签名变动 | 补丁失效 | 只改适配器；门面异常 → `NotHandled` 回原版 |

回滚：按 Task 11 → 1 逆序 revert；不重置未跟踪目录；每轮提交一次。

---

## 11. 文档更新清单

- `docs/PATRIARCHAL_CONSTITUTION.md`：v1.1 + C17–C20。
- `docs/SUCCESSION_SPEC.md`：法统锚定、临时转正、无血缘 veto。
- `docs/CLAN_SPEC.md`：族籍、宗祧、过继、虚位。
- `docs/DECISIONS.md`：D37、D38。
- `docs/HANDOVER.md`：4.19、4.20 + 未实机 8 条。
- `docs/BACKLOG.md`：N12/N13 关闭，U29/U30。
- `docs/LINEAGE_CHANGES.md`：族籍与继统的行为变化、旧档迁移。
- `.workbuddy/memory/`：每日记录。

---

## 12. 完成定义

1. Task 0–11 全部勾选，且每项有可执行证据（sim 用例、存档断言、截图、日志）。
2. 运行代码里不存在第二套继承顺序（守门 0 违例）。
3. 女性不任宗子/族长；无男则虚位；同宗过继有日志。
4. 族籍按父系固化；save11 回放后 clan 2/40/196 无非法成员。
5. 延祐、驹国、叶尔羌三类病案在回放中不再复现。
6. 任一王朝可导出「本纪」文本，含谥号、庙号、年号、编年与继位叙事。
7. `run-checks.ps1` 退出 0（build 0/0、推演全过、账本全过、assets、architecture）。
8. 未实机项全部写进 `HANDOVER` 第九节。
