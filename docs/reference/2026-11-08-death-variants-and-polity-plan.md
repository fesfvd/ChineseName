# 君主死亡句式变体 + 政体断代（国祚重启）实施计划 v2

> 状态：**已实施（2026-11-08），待实机**；静态校验见 `docs/HANDOVER.md`，验收单见 `CHECKLIST_INGAME.md` §27/§28。v2：按用户 2026-11-08 19:57 反馈改写——死因句以「某国之兵」为主语前缀；本轮明确性能预算与代码原则对照，删掉 v1 里多余的落盘字段。
> 本文件是唯一计划源；开工后状态同步 `docs/HANDOVER.md`，规则落宪法，取舍落 `docs/DECISIONS.md`。

## 一、目标（用户原话）

1. 「君主死亡提示太单调，全都是被弑，感觉像被刺杀，其实大部分是被帝国军队砍死。来几个变体，遵循文言文和史书写法。」——**史书不关心凶手是谁，关心被哪个政权杀；名字可以列，但要前缀「某国之兵」。**
2. 「无后代继承而改朝换代的国家没被记为灭亡。它们不能算连续政体，已经是两个政体。新朝太祖的国家年龄应从元年开始重算。」

## 二、勘察结论

### 2.1 死亡播报只有二值死因

| 位置 | 事实 |
|---|---|
| `Code/Patches/KingDeathPatch.cs:40-50` | 只判 `attackedBy` 是否为人，有无凶手 = 死因 |
| `Code/Debug/ChronicleDeath.cs:53` | `cause` 只有 `被弑` / `自然死亡` |
| `Code/Utils/ChronicleText.cs:366-391` | 只有两组动词（遇弑/见弑、崩/崩逝），句式固定「主语+于城+动词+享年」 |
| `Code/Debug/LineageLedger.cs:1025-1085` | `FreezeDeath` 冻结一次后不再改写，死因只作字符串落盘 |
| `Code/Debug/ChronicleExport.cs:368-383` | 国史世系行也只映射 崩/遇弑/卒 |

证据：`_tmp/text_audit/文本审查_第332年.txt` 同一国连续五任「于江州遇弑」，其中多为战死。

### 2.2 改朝不动国家档案

| 位置 | 事实 |
|---|---|
| `Code/Lineage/SuccessionEffects.cs:131-137` | 改朝立君、改名、只写一条 `DynastyChanged` |
| `Code/Debug/LineageLedger.cs:1299-1305` | `RecordCountryDynastyChanged` 只落事件 |
| `Code/Debug/LineageLedger.cs:138-158` | `CountryRecord` 只有一套 `foundedYear/endedYear/endKind` |
| `Code/Debug/CountryHistoryReport.cs:63,127` | 国祚 = `foundedYear → 今`，新朝继承前朝全部年数 |
| `Code/UI/CountryIndexTab.cs:581` | 目录只收 `endedKnown` 或活国消失的国家，前朝永不入列 |
| `Code/Debug/DynastyEpochs.cs` | 已有朝界（只看 `accessionKind == DynastyFounded`），纯派生、不落盘 |

`MAX_RECORDS = 400`（`LineageLedger.cs:294`）会裁剪继位流水，派生朝界在长档里会丢前朝——这是政体事实必须落盘、不能全靠派生的硬理由。

### 2.3 现有规则要守的线

宪法 11.12.1：改朝**不得**记成国家终结（`CountryEventKind.Ended` 只归国除）。本轮不推翻，改为新增**政体**粒度：旧政体亡，国家不亡。

## 三、三条设计取舍（先说为什么，避免往史山走）

### 取舍一：不给 `ReignRecord` 加落盘字段

v1 打算加 `deathWar/deathKiller/deathEnemy/deathAway` 四个字段。**删掉**。理由：

- 死亡句在 `FreezeDeath` 一次成型并落盘（`deathNarrative`），战名、凶手、敌国只在**造句那一刻**用得到，之后没人再读。
- 世系行只要一个短死因词 → 现有 `deathCause` 字符串字段足够。
- 结论：**包 A 零 DTO 变更**，只扩充 `deathCause` 的取值集合（旧值 `自然死亡` / `被弑` 语义不变）。v11 只由包 B 引起。

### 取舍二：政体事实「顶层 = 本朝，列表 = 已终政体」，不做单列表

单列表（`polities`，末项为本朝）+ 计算属性看着更纯，但代价是：Newtonsoft 会把计算属性一起序列化（除非到处挂 `[JsonIgnore]`）、10 余处读点全改、旧档还要拆顶层字段进列表。收益仅是「形状更齐」，风险却是落盘双写。

因此：

- `CountryRecord` 顶层字段继续表示**本朝**（语义不变，现有读点零改动）。
- `CountryRecord.pastPolities` 只存**已终政体**，与本朝**互不重叠**，不是镜像。
- 对外只暴露一条读路径：`LineageLedger.PolitiesOf(kingdomId)` → 已终政体 + 本朝的只读序列，一个 `Polities[i].index` 标识朝次，UI/报告只认它。存储两段，读取一条，靠不变量用例钉死「列表里不得出现本朝」。

### 取舍三：死因判在冻结层，不判在渲染层

`ChronicleFeed` 只读冻结文本，任何「按凶手名字猜死因」的补丁都是第二事实源。死因只在 `before_log_king_dead` 现场判一次，之后不再问游戏。

## 四、包 A：死因分类与史书句式

### 4.1 分类（只认可证事实）

常量集中在 `ChronicleText`（与现有两个同处）：

| 常量 | 落盘值 | 判据 |
|---|---|---|
| `DeathCauseNatural` | `自然死亡` | 无凶手、无疫病状态（**值不变**） |
| `DeathCauseSlain` | `被弑` | 凶手属本国（`attacker.kingdom == 受害国`）（**值不变**） |
| `DeathCauseBattle` | `战殁` | 凶手属他国，且两国在册交战（`war.isAttacker(k) != war.isAttacker(ak)`） |
| `DeathCauseRaid` | `兵害` | 凶手属他国，无在册交战 |
| `DeathCauseBeast` | `兽害` | 凶手不是人物 |
| `DeathCausePlague` | `疫` | 无凶手且带疫病状态 |
| `DeathCauseUnknown` | `未知` | 其余 |

### 4.2 句式：政权在名前，姓名在国兵之后

史书写法的主语是**政权**，人名只是限定语。统一成「为 + 某国之兵 +（姓名）+ 所杀」：

自然（都城可证且在都城）
- `{S}崩于王城，{age}。` / `{S}崩，{age}。` / `{S}寝疾，崩，{age}。`

自然（外城，且都城史有据）
- `{S}崩于行在{city}，{age}。` / `{S}崩于{city}，{age}。`

疫
- `{S}遇疫，崩于{city}，{age}。` / `{S}寝疾，以疫崩，{age}。`

战殁（有在册交战）
- `{S}殁于{war}之役，{age}。`
- `{S}殁于阵，为{enemy}兵所斫，{age}。`
- `{S}为{enemy}兵所斫，殁于阵，{age}。`

兵害（他国之兵，无在册交战）
- `{S}为{enemy}兵{killer}所害，{age}。`
- `{S}为{enemy}兵所杀，{age}。`

被弑（本国之兵、部曲、宗室）
- `{S}为{own}兵{killer}所弑，{age}。`
- `{S}遇弑于{city}，{age}。`
- `{S}为帐下{killer}所弑，{age}。`

兽害
- `{S}为猛兽所害，{age}。` / `{S}殁于野兽，{age}。`

未知
- `{S}卒。` / `{S}薨，{age}。`

规则：
- `{enemy}` / `{own}` 取**当时的国名快照**（`kingdom.name`），不取今天的国名。
- `{killer}` 为姓名；取不到就整段省略，退成「为{enemy}兵所杀」。
- `{age}` 仍是「，享年X / ，春秋X」，缺则不写。
- `行在` 只在「有都城且死亡城不是都城」时可用。
- **不写**「败绩」「王师溃」「大破」这类需要战果证据的话；兽害不按物种编名；死亡地缺就整段省。

### 4.3 取证层：一个新文件，唯一碰游戏类型

`Code/Utils/DeathFacts.cs`（与 `LineageRanker` 同构的适配层）：

```
internal struct DeathFact {
    internal string cause;      // 上面的常量
    internal string enemy;      // 凶手国名快照
    internal string killer;     // 凶手姓名
    internal string war;        // 在册战名
    internal bool awayFromCapital;
}
internal static class DeathFacts { internal static DeathFact Collect(Kingdom k, Actor victim); }
```

一次 `Collect` 取齐全部：`attackedBy` 解引用一次 → 判人物/非人物 → 取凶手国一次 → 扫 `k.getWars()` 命中即 `break` → 无凶手时探疫病状态。全程 `try/catch` 包死，任一步失败只降级。

### 4.4 接线

```
KingDeathPatch.before_log_king_dead → DeathFacts.Collect → ChronicleDeath.Begin(k, actor, fact)
  → LineageLedger.FreezeDeath(k, actor, fact.cause) + ChronicleText.DeathSentence(...)
```

`FreezeDeath` 签名只把 `string pCause` 换成 `in DeathFact`，不新增字段。

### 4.5 其他显示面

- `ChronicleExport.DeathPhrase`：短词表——崩 / 殁于阵 / 遇弑 / 遇疫 / 为兽所害 / 为乱兵所害 / 卒。
- `ChronicleFeed` 退路句不动（无账本时只有凶手姓名，不能分类）。

### 4.6 用例（`DeathCases.cs`）

1. 他国之兵 + 在册交战 → `战殁`，句含战名；2. 他国之兵 + 无交战 → `兵害`，句含「{敌国}兵」前缀；3. 本国之兵 → `被弑`，句含国名前缀与姓名；4. 非人物凶手 → `兽害`；5. 无凶手在都城 → `自然死亡`；6. 外城死亡 → 不把首都当死亡地；7. 缺城缺年 → 不出现「于」「享年」；8. 重复冻结 → 文本不变；9. 跨序列化 → 文本不变。

## 五、包 B：政体断代与国祚重启

### 5.1 数据模型（最小集）

`CountryRecord` 新增 `public List<PolityRecord> pastPolities = new List<PolityRecord>();`

`PolityRecord` 只存**裁剪后无法派生**的事实（6 项）：

`seq`（朝次）、`name`（终局时国名）、`realm`（当时国号）、`foundedYear`、`endedYear`、`founderName`、`lastKingName`、`derived`。

不存城/民/主数：这些由继位流水按年窗口派生，存了就是第二份事实。

`CountryEndKind` 新增 `DynastyFall = "DynastyFall"`（前朝之亡，非国除）。`CountryEventKind.Ended` 语义不动。

读路径：`LineageLedger.PolitiesOf(kingdomId)` 返回 `List<PolityView>{ index, isCurrent, foundedYear, endedYear, name, realm, founderName, lastKingName, endKind }`，已终在前、本朝在末。

### 5.2 写入点

`RecordCountryDynastyChanged`：

```
1. 快照：outgoingName = record.lastName；outgoingRealm = 上一条 ReignRecord.realm
   （必须在写事件前取——写事件会 EnsureCountry 用新名覆盖 lastName）
2. 写 DynastyChanged（现有幂等键即闸门）→ 返回 null 就直接返回，不碰档案
3. 档案已有实质内容（foundedKnown 或 records 非空）才入表：
   pastPolities.Add(PolityRecord{ 本朝事实, endedYear = 改朝年, endKind = DynastyFall })
4. 重置本朝：foundedYear = 改朝年、foundedKnown = true、endedYear = -1、endedKnown = false、
   endKind = ""、lastKing 清空；城/民/统计标记随本朝归零
5. firstSeenYear / firstName / nameHistory 不动（国家层面沿革）
```

同一年二次改朝 → 前朝跨 1 年，允许。重复投递 → 第 2 步挡住，不重复入表。

### 5.3 旧档迁移（v10 → v11）

`Load` 末尾一次 `MigratePolities()`：只对 `pastPolities.Count == 0` 且 `DynastyEpochs.Build(ledger).Count > 1` 的国家，按每个非末朝补一条 `PolityRecord`（`derived = true`），本朝 `foundedYear` 改成末朝起年。依据是 `accessionKind`（11.12.5「旧档按证据推导」），只补结构、不改既有字段。整体加 `_politiesMigrated` 闸门，一次进程只跑一遍。

### 5.4 报告与 UI

- `CountryHistoryReport.Build(kingdomId, year, polityIndex)`：`-1` 本朝，`0..n-1` 前朝。与 `DynastyEpochs` 对齐（`pastPolities[i] ↔ epoch[i]`），数量对不上就退化为整国，不抛。
- 过滤：`reigns` 按 epoch 索引切片；`events`/`warRecords` 按年窗口；卷首的「传 N 主」「凡 N 年」「末王」改用该政体事实；「朝代」段保留全朝并标出当前浏览朝次。
- `CountryIndexTab`：数据源换 `PolitiesOf` 摊平成的行（`kingdomId + polityIndex` 为身份，不拿国名当键）；已亡国的本朝 + 全部前朝；按终结年倒序；终局格新增「改朝」。
- `CountryHistoryWindow.Open(kingdomId, polityIndex)` 新重载，旧签名转发 `-1`；标题用该政体国名，卷首加「（第 k 朝）」。
- 导出文件名加朝次，避免两次导出互相覆盖。
- 新本地化键：`cn_country_end_dynastyfall`、`cn_country_polity_ordinal`（`Locales/ch.json` + `cz.json`）。

### 5.5 用例（`CountryHistoryCases.cs`）

1. **反转**「改朝不终结国家」：国家仍存，但 `pastPolities.Count == 1`、`endedYear == 270`、`endKind == DynastyFall`、本朝 `foundedYear == 270`。
2. 两次改朝 → 三段政体，国祚分段正确。
3. 改朝后灭国 → 本朝 `Removed`，前朝仍在表里。
4. v10 旧档 → 迁移补前朝、`derived` 为真、本朝国祚从末朝起算。
5. `PolitiesOf` 行数与政体数一致；不变用例「`pastPolities` 不含本朝」。
6. 导出按政体切片：前朝国史不含新朝君主。
7. 重复记账不重复入表（幂等）。

## 六、性能预算（逐条对账，不靠感觉）

| 路径 | 频率 | 复杂度 | 分配 | 结论 |
|---|---|---|---|---|
| `DeathFacts.Collect` | 每任君主死亡一次（300 年档 ≈ 14 次） | O(1) + O(W)，W = 在册战事（0–3），命中即 break | 1 个 `getWars` 枚举器 + 1 个栈上 `DeathFact` | 非热路径；不进 `Update` |
| `DeathSentence` | 同上 | O(1)，模板表 `static readonly string[][]`，`seed % n` 选行 | 1 次拼接（< 60 字） | 无 LINQ、无字典、无闭包 |
| `RecordCountryDynastyChanged` | 每次改朝 | O(1) + 现有事件去重 | 1 个 `PolityRecord` | 改朝本身是罕见事件 |
| `MigratePolities` | 每次读档一次 | O(国 × 继位流水) = O(C × 400) | 一次性 | `_politiesMigrated` 闸门，绝不在 tick 里跑 |
| `CountryHistoryReport.Build` | 打开详情/导出一次 | O(R + E + W)，R ≤ 400 | 与现状同阶 | 不新增二次 Build；禁止在 `EpochOf` 里反复建朝表 |
| 目录 `Refresh` | 开页/切页一次 | O(行数 log 行数)，行数 = 已亡国 + 前朝 | 每行一次 `UiTextFit` 估算 | 不逐帧重建 |
| 存档体积 | 每次 Flush | 每前朝 ≈ 7 个短字段 | 20 次改朝 ≈ 数百字节 | 可忽略 |

硬约束：
- 任何取证只做一次，结果走 `DeathFact` 结构体，不在渲染层重算。
- 政体行从 `PolitiesOf` 摊平一次，不嵌套查询，不在 `AddRow` 里再查账本。
- 不为「以后可能要用」预留字段——`PolityRecord` 只存派生不出来的。

## 七、九条代码原则对照

| 原则 | 本轮落地 |
|---|---|
| 1 先读懂再改 | 已读完整链路（本文件引用的行号即证据），未凭猜 |
| 2 单一事实源 | 死因码只在 `ChronicleText`；政体事实只在 `pastPolities`；朝界仍只看 `accessionKind`；国名快照只在 `PolityRecord.name` |
| 3 纯逻辑不碰游戏 | 模板表在 `ChronicleText`（可被 `Tools/sim` 直链），游戏类型只在 `DeathFacts` |
| 4 改在根因层 | 死因判在冻结层，不在播报渲染处加 if；政体断代判在记账层，不在 UI 减年份 |
| 5 改完整不多改 | 包 A 零 DTO 变更、零新字段；包 B 只加一张列表 + 一个 `endKind`；删掉旧二值判断与 `DeathCauseKilled` 误用 |
| 6 证据先于结论 | 先写 9 + 7 条用例，跑绿再实机 |
| 7 幂等可重入 | 事件去重即闸门；迁移一次进程一遍；`FreezeDeath` 已有幂等保持 |
| 8 旧档是契约 | `deathCause` 旧值不变；`pastPolities` 缺省空表；迁移只补结构不改旧字段 |
| 9 写得干净 | 表驱动替代 if 链；不引 LINQ；无逐帧逻辑；不留兼容壳 |

## 八、文档与规则

| 文档 | 改动 |
|---|---|
| 宪法 | 新增 **11.13 政体断代与国祚起算**（改朝 = 旧政体终、新政权元年起；Kingdom 与 kingdomId 不变；`CountryEventKind.Ended` 只归国除）；11.12.1 补指向；修订表 v1.7 |
| `DECISIONS.md` | **D108** 死因分类与史书句式（细化 D100，替换二值死因）；**D109** 政体粒度与国祚重启（细化 D103-b / D104-f，不破国除定义）；DTO v11 |
| `HANDOVER.md` | 主线追加 D108/D109；未决项：疫病状态 id、`war.isAttacker` 待实机 |
| `CHECKLIST_INGAME.md` | §26 死亡句式六类各验一句；§27 政体断代（目录出现前朝、本朝国祚归 1、导出切片） |
| `CODE_MAP.md` | 新增 `DeathFacts.cs`、`PolityRecord`、`PolitiesOf`、目录行模型 |

## 九、边界（本轮不做）

- 不改继承规则（11.9/11.10/11.11）。
- 不把改朝写成 `CountryEventKind.Ended`。
- 不按物种编猛兽名、不猜战果、不猜死亡地。
- 不重写旧档既有字段。
- 不动本纪/君主纪略的朝纪逻辑（已按朝断代）。
- 不做跨政体合并视图（全史由本纪「全史」档承载）。

## 十、顺序与风险

1. 规则先行：宪法 11.13 + D108/D109。
2. 包 A：`ChronicleText` 常量与模板 → `DeathFacts` → `KingDeathPatch`/`ChronicleDeath` → `FreezeDeath` → `DeathPhrase` → 用例。
3. 包 B：`CountryRecord/PolityRecord` + v11 → 记账 → 迁移 → `PolitiesOf` → 报告 → 目录/详情 → 导出 → 用例。
4. `Tools/scripts/run-checks.ps1` 全绿（编译 0/0、succession-sim、ledger-sim、assets）。
5. 实机 §26/§27，结果回写 `HANDOVER.md`。

| 风险 | 处置 |
|---|---|
| 改朝时国名已被覆盖 | 快照在写事件前取，用例钉死 |
| `pastPolities` 与本朝重复 | 不变量用例：列表里不得出现本朝 |
| 政体行身份不稳 | 用 `(kingdomId, polityIndex)`，国名只作显示 |
| 疫病状态 id 未证 | 只探 `plague`/`infected` 两个，命中才用；不命中退五类 |
| 战殁误判 | 只认在册交战；无交战一律「兵害」，不得称殁于阵 |
| 旧档迁移判错 | 只补内存结构 + `derived` 标记，改判定即可，不动存档 |
