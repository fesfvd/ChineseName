# 事件播报与国史/本纪文风重写：实施计划

| 项 | 值 |
|---|---|
| 状态 | **已实施（Phase 2–4，2026-11-08）**；静态全绿，**待实机** |
| 日期 | 2026-11-08 |
| 任务卡 | `.workbuddy/tasks/T-20261108-003.md` |
| 基准 | 当前工作树（D105 后，账本 DTO v9） |
| 关联 | `docs/HANDOVER.md`（状态）、`docs/DECISIONS.md`（取舍）、`docs/CHECKLIST_INGAME.md`（实机）、`docs/reference/CHRONICLE_DATA.md`（编年数据口径） |

> 本计划只写做法与验收，不改代码。所有涉及旧档的结论都以「不重写已冻结文本」为前提；若后续决定迁移，另立账本任务。

---

## 一、目标与非目标

### 目标

1. **事件提示去庙号**：世界播报的第三人称称谓改为「国号 + 谥号 + 王 + 姓名」，不再出现「太祖/太宗」这类庙号。
2. **事件句语序**：主语（人物）在前，动作在中，国位/对象在后；即位句写全「谁继何国何位」，不写裸「继位」。
3. **国史叙事化**：从「键值行 + 数据罗列」改为「卷首叙事 + 世系 + 战事 + 邦国关系 + 大事 + 国势」，去掉「（原版移除）」这类内部术语和机械括号。
4. **国史记简单继承**：逐王列出继位，包括正常的父子/兄弟相传，不只记改朝、旁支、复国。
5. **国史记战争攻守**：每场战事写明年份、对手、我方是攻是守、胜负与可考的伤亡，不只写「战事 N 次」。
6. **本纪以君王为施事**：事件句写「王立某为宗子」「王命别子某出为小宗」这类君王视角，不再用「某某立为宗子」的被动句。
7. **同一事实同一口径**：播报、国史、本纪共用称谓规则、术语映射与失载写法；不编事实。

### 非目标

- **不改账本事实字段与语义**：优先用现有 `CountryRecord` / `CountryEvent` / `ReignRecord` / `ReignEvent`。若 Phase 0 发现确实缺持久字段，停止并另走 `ledger-change`，不在本任务里硬塞。
- **不重写旧档已冻结文本**：`ReignRecord.deathNarrative` 与已写入的 `ReignEvent.text` 保持原样；本次只改新写记录。国史是即时生成的，旧档会用新排版，但事实仍来自旧账本。
- **不改 UI 布局/窗口结构**：不动 `CountryIndexTab` 的行布局、`CountryHistoryWindow` 的窗口尺寸与工具条；只改国史章节、文案与必要的行高/截断处理。
- **不做历史地图、逐场战争详情、跨存档历史**。
- **不新增 DataS 键，不升账本 DTO 版本**。

---

## 二、现状与证据

| # | 问题 | 现有实现 | 根因 |
|---|---|---|---|
| 1 | 事件提示写庙号 | `LineageLedger.FreezeDeath` 用 `temple + Regnal` 组正式称谓（`Code/Debug/LineageLedger.cs:1020-1027`）；`ChronicleText.DeathSentence` 把称谓与姓名拼成一句（`Code/Utils/ChronicleText.cs:340-365`） | 把「子孙对祖先的庙号」当成了第三人称事件称谓 |
| 2 | 即位句语序反了 | `ChronicleFeed.AccessionSentence` 返回 `Throne(国, 王) + act`（`Code/Debug/ChronicleFeed.cs:335-343`），得到「秦国国王嬴政即位」 | 主语/国位顺序反了；`Throne` 已经包含「国 + 王」，姓名又在其后 |
| 3 | 国史是数据罗列、带内部术语 | `BuildCountryHistory` 只有「卷首/国号沿革/朝代/邦国关系/大事/编年摘要」六节（`Code/Debug/ChronicleExport.cs:92-110`）；卷首逐行打印字段（`AppendCountryPreamble` :166-188）；终结原因直接输出「（原版移除）」（`EndKindText` :195-199） | 导出层按字段逐行打印，没有叙事层；内部枚举值直接进玩家文本 |
| 4 | 国史不记简单继承 | `AppendCountryDynasties` 只按朝统计「主 N 人」（`Code/Debug/ChronicleExport.cs:215-231`）；`CountryHistoryReport.reigns` 已载全量继位记录，但国史正文没用 | 只做了「朝代」聚合，没有「世系」章节 |
| 5 | 国史不记战争攻守双方 | `AppendCountrySummary` 只汇总「战事 N / 胜败和 / 战损」（`ChronicleExport.cs:315-333`）；`ReignTitling.AddWarEvent` 只按胜负写「伐 X / 与 X 战 / 与 X 和」（`Code/Debug/ReignTitling.cs:356-371`） | `LineageLedger.RecordWarOutcome` 明明算出了 `attacker/defender`（`LineageLedger.cs:1665-1690`），但没传给 `AddWarEvent`（:1699）；现有文本还会把守方获胜写成「伐 X，克之」 |
| 6 | 本纪被动/语序 | `ChronicleEvents.ClanChiefText` 返回「某某立为宗子。」（`Code/Debug/ChronicleEvents.cs:414-418`，调用点 `Code/Patches/ClanSuccessionPatch.cs:85`）；`BranchSplitText` 返回「别子某某出为小宗（新族）。」（:420-424，调用点 `Code/Lineage/PatriarchalSystem.cs:1817`） | 模板以被立者/事件为主语，没有把在位君王写成施事 |

补充事实：

- `LineageReport.StyleTitle` 仍会用庙号（`Code/Debug/LineageReport.cs:157-180`），本纪卷首/卷题不受本次「事件句去庙号」影响；这正好把庙号留在信息位，而不是事件句里。
- `CountryHistoryReport.SpanText` 目前被 `CountryIndexTab` 目录行与国史导出共用（`Code/Debug/CountryHistoryReport.cs:89-112`）。目录行需要短格式，国史需要叙事格式；本次给国史新增叙事格式，保留 `SpanText` 给目录，避免把目录行一起改长。
- `ReignEvent` 只有 `year/kind/text`（`Code/Debug/ReignEvent.cs:13-40`），没有攻守字段；战事攻守只能在写入时决定文案，不能靠日后解析文本反推。

---

## 三、文风体例（Phase 1 定稿，代码后跟）

这一节是主判 `patriarchal-style` 的交付物；先定体例，再改模板。最终体例单独落到 `docs/reference/CHRONICLE_STYLE.md`，作为播报/国史/本纪共用的单一文案源。

### 3.1 称谓

| 场景 | 写法 | 例子 | 禁止 |
|---|---|---|---|
| 世界播报（第三人称） | 国号 + 谥号 + 王 + 姓名 | 「周文王 某某于洛邑崩」 | 庙号、年号、内部枚举名 |
| 本纪卷首/卷题 | 庙号 + 谥号 + 王 + 年号（现有 `LineageReport.Style`） | 「太祖武王（承光） 某某」 | 无谥号时硬凑庙号 |
| 本纪正文事件 | 「王 / 上」作主语，或承前省略 | 「王立某为宗子」 | 重复庙号；被动「某某立为宗子」 |
| 国史世系首见 | 庙号 + 谥号 + 王 + 姓名 | 「太祖武王 某某」 | 只写姓名 |
| 国史世系后文 | 「王」或「某某王」 | 「王崩于某城」 | 每句都堆全称 |

缺项回退（按顺序，不猜）：

1. 有 `Regnal`（国号 + 谥号 + 王）→ 用 `Regnal`。
2. 无谥号但有国号 → 「国号 + 王」。
3. 无国号但有谥号 → 「谥号 + 王」。
4. 只有姓名 → 只写姓名。
5. 连姓名也没有 → 「其君」。

### 3.2 句式骨架

**即位（世界播报）**

- 正常继位：`{姓名}继位{国号+王}。`，如用户给定的「嬴政继位秦国国王」。
- 复国：`{姓名}复国，即{国号+王}位。`
- 旁支入继：`{姓名}入继大统，即{国号+王}位。`
- 幼主：`{姓名}幼年嗣位，设辅政。`
- 改朝：`{姓名}改朝建国，号{国号}。`
- 不写裸「继位」：句子里必须能看出「继的是什么位」。若只能拿到名字、拿不到国号，宁可写「某某即位」，不编国号。

**死亡（世界播报 / 本纪事件）**

- 自然死：`{国号+谥号+王+姓名}于{城}崩，享年{年龄}。`
- 被弑：`{国号+谥号+王+姓名}于{城}遇弑，享年{年龄}。`
- 无城：省略「于某城」；无年龄：省略「享年」；无谥号：退回「国号+王+姓名」或姓名。
- 不用庙号；不用「（原版移除）」这类实现词。

**战事**

| 立场 | 胜 | 败 |
|---|---|---|
| 我攻 | 王伐 X，克之。 | 王伐 X，败绩。 |
| 我守 | X 来伐，王御之，克。 | X 来伐，王师败绩。 |
| 盟友/第三方 | 王与 X 战，克之。 | 王与 X 战，败绩。 |
| 和 | 王与 X 罢兵。 | — |

- 伤亡只在账本有快照时写：「我折 N，彼折 M。」；无快照不写。
- 旧事件没有攻守字段，保持原文；不得为了「看起来对」而解析旧文本改立场。

**宗法/内政（本纪）**

- 立宗子：`王立{某人}为宗子。`
- 分宗：`王命别子{某人}出为小宗，别族曰{新族}。`（去掉「（新族）」括号）
- 入继：`王命{某人}入继大统。`
- 城陷：攻方 `王取{城}。`；守方 `{城}陷。`（不把失城写成王的主动行为）
- 灾异/营建/外交：本纪承前省略主语；世界播报用国名或王号，保持第三人称。

**国史叙事**

- 用「初 / 是岁 / 其后 / 至 / 遂」这类史书连接词，但只在事实顺序确实如此时用。
- 不用「→」；改「增至 / 减至 / 由 A 至 B」。
- 不用「（）」承载正文信息；必须说明的限定写成句子（「建国年失载」而不是「（建国年不可考）」）。
- 内部枚举一律映射为史书语汇：

| 内部值 | 可见写法 |
|---|---|
| `Removed` | 国除 |
| `DynastyFounded` | 改朝 |
| `LawfulAccession` | 继位 |
| `Collateral` | 旁支入继 |
| `statsKnown = false` | 失载 |
| `firstSeenYear`（无建国年） | 始见于第 N 年 |
| `CityLost` / `CityTaken` | 失 X / 取 X |

### 3.3 「史诗感」的边界

允许：

- 用已入账的事实做详略取舍：城名、年份、伤亡、母国/子国、末王、终局城民。
- 用史书连接词与句式变化，避免每行同一模板。
- 写事实性的兴衰轨迹（「城由 N 减至 M，遂亡」），但数字必须来自账本。

不允许：

- 编造死因、动机、对话、天气、兵力、胜负原因。
- 用「史臣曰」式评价替代事实；若写总结，只能是账本事实的复述。
- 用未入账的合理推测填空；缺就写「失载」或省略。

---

## 四、Phase 0：数据可用性审计（只读，不改代码）

### 4.1 审计清单

| 数据 | 位置 | 用途 | 现状 |
|---|---|---|---|
| `ReignRecord.realm` | `LineageLedger.cs` | 国号 + 谥号称谓 | 有；改朝时更新 |
| `ReignRecord.posthumous` / `temple` / `era` | 同上 | 称谓/卷首 | 有；旧档可能为空 |
| `ReignRecord.toName` / `relation` / `degree` | 同上 | 世系句 | 有；旧档可能未记录 |
| `ReignRecord.year` / `deathYear` / `deathCity` / `deathCause` / `deathAge` | 同上 | 死亡句/世系 | 有；缺字段用哨兵 |
| `ReignRecord.events` | 同上 | 本纪/国史战事 | 有；战事文本已冻结 |
| `ReignRecord.statsKnown` / `endCities` / `endPopulation` | 同上 | 国势 | 有 |
| `CountryRecord.foundedYear/foundedKnown` / `firstSeenYear` | 同上 | 国史卷首 | 有；旧档始见年不等于建国年 |
| `CountryRecord.endedYear/endedKnown/endKind` | 同上 | 终局叙述 | 有；`endKind` 只有 `Removed` |
| `CountryEvent` 各类 | `LineageLedger.cs` | 国号/关系/城属/大事 | 有；**无 war kind** |
| `ReignEvent` 字段 | `ReignEvent.cs` | 战事攻守 | **只有 year/kind/text，无 stance** |

### 4.2 结论与门槛

- 世系、死亡、国势所需字段齐备；战事攻守**不需要新增落盘字段**：在 `RecordWarOutcome` 把已经算出的 `attacker/defender` 传给 `AddWarEvent`，写入时就生成正确句子即可。
- 国史战事章节的数据源是 `report.reigns[].events`（`kind == ReignEvent.WAR`），不是 `CountryEvent`；后者没有 war kind。
- 旧事件文本可能已经把守方胜利写成「伐 X」，无法事后修正；本次只保证新事件正确，旧事件按原文展示，必要时在国史里标「旧档失载攻守」。
- 若 Phase 0 发现 `report.reigns` 被 `MAX_RECORDS = 400` 截断导致早期世系缺失，这是既有账本上限，不在本次扩；国史卷首批注「仅存账本所载」。
- **退出条件**：字段矩阵完成；确认无新增持久字段；若必须新增，停止本任务并改走 `ledger-change`。

### 4.3 审计结果（2026-11-08，只读）

- 已核对 `ReignRecord` / `CountryRecord` / `CountryEvent` / `ReignEvent` 字段：世系、死亡、国势所需信息齐备，不需要新增持久字段。
- `RecordWarOutcome` 已在运行时算出 `attacker` / `defender`（`Code/Debug/LineageLedger.cs:1665-1690`），只差传给 `ReignTitling.AddWarEvent`（当前签名见 `Code/Debug/ReignTitling.cs:357`）。这是文案缺口，不是数据缺口。
- `CountryEventKind` 没有 war kind；国史战事从 `report.reigns[].events` 的 `kind == ReignEvent.WAR` 取，避免给国家事件表补一套重复的战争流水。
- 旧事件文本可能已把守方胜利写成「伐 X」；无法从 `text` 反推真实立场，按原文保留，国史可标「攻守失载」。
- 结论：**无需 ledger-change**；Phase 2 可直接改文案层与写入参数。

---

## 五、实施阶段

### Phase 1：体例定稿（主判）

- 产出 `docs/reference/CHRONICLE_STYLE.md`：§三的称谓表、句式骨架、术语映射、失载写法。
- 给每个用户问题各配 1 组「现状 → 目标」例句，作为后续测试的期望值。
- 退出条件：用户/主判确认体例；没有未定的称谓规则。

### Phase 2：世界播报（称谓与语序）

- `LineageLedger.FreezeDeath`：正式称谓从 `temple + Regnal` 改为 `Regnal`；无 `Regnal` 时按 §3.1 回退；`deathNarrative` 仍只写一次。
- `ChronicleFeed.AccessionSentence`：改为「姓名 + 动词 + 国号王」；新增 `ThroneTitle(国)`（只返回国号 + 王，不含姓名），避免与姓名重复。
- `ChronicleFeed` 死亡兜底句：改为姓名/国号在前，不再用「国+王+姓名 + 崩」的旧序。
- `ChronicleText.DeathSentence`：保留通用 API，补注释说明「title 由调用方按场景给，世界事件不得传庙号」；不在此函数里猜场景。
- 测试：`Tools/sim/ChronicleTextSim.cs` 增加「世界事件死亡句无庙号」「即位句主语在前」；`Tools/ledger-sim` 增加 `FreezeDeath` 的称谓断言。
- 旧档：不迁移；测试固定一条旧 `deathNarrative`，断言读取后不变。

### Phase 3：本纪视角与战事攻守

- `ChronicleEvents.ClanChiefText` → 「王立某为宗子。」
- `ChronicleEvents.BranchSplitText` → 「王命别子某出为小宗，别族曰某。」（去括号）
- `ChronicleEvents.EntryText` → 「王命某入继大统。」（先确认调用方；无调用则删除或留待后续）
- `ChronicleEvents.AttackText` → 「王兴兵伐 X。」；`DefendText` → 「X 来伐，王御之。」
- `ReignTitling.AddWarEvent`：增加 `stance` 参数（攻/守/盟/未知），按 §3.2 生成；`LineageLedger.RecordWarOutcome` 传 `attacker/defender`。
- `ReignTitling.AccessionText`：本纪即位句写「即位，改元 X」或「嗣位，改元 X」，与体例一致；不再只写「即位」两个字。
- 测试：`Tools/ledger-sim/TitlingCases.cs` 覆盖攻胜/攻败/守胜/守败/盟/和；`Tools/sim/ChronicleTextSim.cs` 覆盖宗法句。
- 旧档：已写入的 `ReignEvent.text` 不改；新事件用新模板。

### Phase 4：国史叙事化

- `CountryHistoryReport`：保持数据层；新增轻量只读视图（如 `SuccessionRows()`、`WarRows()`）或在 `ChronicleExport` 内直接遍历 `report.reigns`，二选一，以「不复制事实」为准。
- `CountryHistoryReport`：保持数据层，不新增视图层；`ChronicleExport` 直接遍历 `report.reigns` 生成世系与战事。只有一处消费，不为一次调用造抽象。
- `ChronicleExport.BuildCountryHistory` 章节改为：
  1. `卷首`：2–3 句叙事（始见/建国/传世/终局/末王），不再键值行。
  2. `国号沿革`：句子化（「初号 X；第 N 年改号 Y」）。
  3. `朝代`：保留章节，但改为叙事（「第一朝，国号 X，自第 N 年起，传 M 主」）。
  4. `世系`（新增）：逐王，含正常继承；每条含任次、称谓、姓名、即位年、来路、去位/死亡年、在位年数。
  5. `战事`（新增）：年份、攻守双方、胜负、伤亡（有则写）；旧事件无攻守则按原文并标失载。
  6. `邦国关系`：句子化（「第 N 年，自 X 分出」）。
  7. `大事`：只放非继位、非战事的结构事件，避免与世系/战事重复。
  8. `国势`（原 `编年摘要`）：事实性总结（战事数、胜负、城民起讫），不写评价。
- `CountryHistoryWindow.IsSection` 同步新增/改名章节（新增 `世系`、`战事`，`编年摘要` 改 `国势`）；长句按句号/分号拆行，保证 `UiTextFit` 不把整段截成省略号。
- `SpanText` 保留给目录行；国史卷首用新的叙事格式，不改目录。
- 测试：`Tools/ledger-sim/CountryHistoryCases.cs` 增加世系逐王、战事对手、无「原版移除」、章节存在性断言；更新旧的精确字符串断言。
- 导出：`.txt` 与 `.md` 共用 `BuildCountryHistory`，Markdown 标题层级同步；检查 BOM/换行不变。

### Phase 5：全量文风巡检与收口

- 巡检所有 `ReignEvent` 文本生成点：`ReignTitling`、`ChronicleEvents`、`ChronicleFeed`、`ChronicleSourcePatch`；统一被动句、箭头、括号、内部枚举。
- 文档：`docs/reference/CHRONICLE_STYLE.md`（新增）、`docs/DECISIONS.md`（新 D 项，记录称谓/叙事口径）、`docs/HANDOVER.md`（状态）、`docs/CHECKLIST_INGAME.md`（新实机节）、`docs/reference/CHRONICLE_DATA.md`（若战事立场影响数据口径）。
- 跑 `Tools/scripts/run-checks.ps1`；修完再跑；记录数字。
- 交付门 `ingame-audit`。

---

## 六、影响契约

```text
影响契约
- 层：文案 / 导出 / UI（国史、本纪）/ 播报接管
- 文件：
  Code/Debug/LineageLedger.cs        FreezeDeath 称谓；RecordWarOutcome 传 stance
  Code/Utils/ChronicleText.cs        DeathSentence 注释/辅助；国史叙事格式
  Code/Debug/ChronicleFeed.cs        AccessionSentence、死亡兜底、ThroneTitle
  Code/Debug/ReignTitling.cs         AddWarEvent stance；AccessionText
  Code/Debug/ChronicleEvents.cs      宗法/战事/城陷模板
  Code/Debug/ChronicleExport.cs      国史章节与叙事
  Code/Debug/CountryHistoryReport.cs 世系/战事只读视图（如需要）
  Code/UI/CountryHistoryWindow.cs    IsSection、行拆分/截断
  Tools/sim/ChronicleTextSim.cs      文本体例断言
  Tools/ledger-sim/TitlingCases.cs   战事 stance 断言
  Tools/ledger-sim/CountryHistoryCases.cs 国史导出断言
  docs/reference/CHRONICLE_STYLE.md  新增体例源
- 不变量：
  姓终身、同族同姓、内核决定、DataS 键、账本 DTO v9 语义不变；
  Regnal / Honorific 语义不变；
  旧档 deathNarrative / ReignEvent.text 不重写；
  失载仍写失载，不编事实。
- 数据契约：无新增落盘字段、不升版本；战事攻守只在写入时决定文案。
- 调用方：世界播报（WorldLogPatch/ChronicleFeed.Render）、本纪（ChronicleWindow）、国史（CountryHistoryWindow/ChronicleExport）。
- 测试：ChronicleTextSim、TitlingCases、CountryHistoryCases、ChronicleExportCases；run-checks 全量。
- 文档：CHRONICLE_STYLE、DECISIONS、HANDOVER、CHECKLIST_INGAME、CHRONICLE_DATA。
- 回滚：按文件回退；不涉及数据迁移。
- 权限：未 commit/push/pack；提交/发布需用户明确授权。
```

---

## 七、测试计划

### 7.1 新增/修改用例

| 用例 | 断言 |
|---|---|
| 死亡称谓去庙号 | 有庙号「太祖」、谥号「武」、国号「周」、姓名「甲」的记录 → 世界事件句含「周武王甲」，不含「太祖」 |
| 死亡回退 | 无谥号 → 「周王甲」或「甲」；无姓名 → 「周武王」；全缺 → 「其君」；不得出现空井号/双空格 |
| 即位语序 | 姓名下标 < 国号下标；不得是「秦国国王甲即位」；复国/旁支/幼主各有变体 |
| 战事攻守 | 攻方胜/败含「伐」；守方胜/败含「来伐」；守方胜不得写「伐」；盟友写「与 X 战」；和写「罢兵」 |
| 本纪宗法 | `ClanChiefText` 以「王立」开头；`BranchSplitText` 以「王命」开头且不含「（」 |
| 国史世系 | 导出含「世系」；每个 `report.reigns` 的姓名都出现；正常父子继位也在列 |
| 国史战事 | 导出含「战事」；对手名出现；攻守描述与事件文本一致 |
| 国史去内部词 | 导出不含「原版移除」、不含 `Removed`、不含「→」 |
| 国史章节 | `IsSection` 能识别新章节；`CountryHistoryWindow` 渲染不把整段截断 |
| 旧档 | 固定旧 `deathNarrative` / 旧 `ReignEvent.text`，读入后原样输出 |
| 边界 | 无 `reigns`、单任、改朝、复国、末任在世、部分可考 |

### 7.2 回归门

- `Tools/scripts/verify-build.ps1`：0 error / 0 warning。
- `Tools/scripts/run-checks.ps1`：succession-sim、ledger-sim、assets、name-quality、architecture、mod-copies 全绿。
- 更新精确字符串断言时保留覆盖，不因改文案把断言放宽成 `Contains("王")` 这类弱断言。

---

## 八、验收与实机

### 静态验收

- 上述用例全绿；`run-checks` 汇总 all checks passed。
- 文案巡检清单：死亡、即位、战事、宗法、城陷、灾异、营建、外交各至少一句。

### 实机（ingame-audit）

1. 世界播报：老王死亡（有庙号/谥号）→ 句中没有庙号；新王即位 → 主语在前，能看出继的是哪国位。
2. 本纪：立宗子、分宗、战事、死亡各看一条；确认以王为施事，无被动句。
3. 国史：卷首/国号沿革/朝代/世系/战事/邦国关系/大事/国势八节都在；逐王继承完整；战事有对手与攻守；无「原版移除」。
4. 旧档：读旧存档，确认旧 `deathNarrative` 与旧事件文本没有被改写；国史新排版能正常显示旧事实。
5. 导出：`.txt` 与 `.md` 各导一次，章节与换行正常。
6. 窄屏 720×1280：国史长句不裁成只剩省略号；必要时 tooltip 能看全文。
7. 简繁：新增 UI 标签（若有）在 `ch.json`/`cz.json` 键数一致；导出正文当前是硬编码中文，不在本轮本地化。
8. 冷启动字体：国史/本纪首开字体正常（`UiKit.ApplyFont` 已有）。

---

## 九、风险与回滚

| 风险 | 影响 | 缓解 |
|---|---|---|
| 旧档已冻结文本与新文风不一致 | 同一国史里新旧句子并存 | 明确「只改新写」；国史卷首批注「旧档文本保留原样」；不迁移 |
| 旧战事文本攻守可能写反 | 国史战事节出现「守方获胜写成伐」 | 新事件修 stance；旧事件按原文，必要时标「攻守失载」；不解析旧文本硬改 |
| 叙事化导致编造 | 违反「不编事实」铁律 | §3.3 边界 + 固定套语表 + 主判逐句审 |
| 国史长句在 UI 被截断 | 玩家看不到全文 | 按句拆行；`UiTextFit` + `UiRowTip`；实机 720×1280 检查 |
| 精确字符串测试大量改动 | 回归覆盖被削弱 | 更新期望值时保留边界用例；不把断言放宽 |
| `report.reigns` 受 400 条上限 | 早期世系缺失 | 卷首批注「仅存账本所载」；不在本轮扩上限 |
| `IsSection` 章节名不同步 | 章节标题按正文字号渲染 | 新增/改名时同步 `CountryHistoryWindow.IsSection`，加断言 |
| 世界播报拿不到账本记录 | 即位句只能写通用句 | `Render` 用消息自带名字；`Observe`/本纪用记录补来路；拿不到就不编 |

回滚：按文件回退；不涉及账本迁移、不新增 DataS 键，回滚不影响旧档读取。

---

## 十、已确认（2026-11-08）

1. **本纪正文也去庙号**：庙号只保留在卷首/卷题的信息位；正文事件句用「王 / 上」或承前省略，不再重复庙号。
2. **允许事实触发的固定史书套语**（「国除」「克之」「遂亡」等）；不写「史臣曰」式评价，不编事实。
3. **即位句接受润色**：语序必须主语在前、国位在后；主判可在「嬴政继位秦国国王」的基础上润色动词，但不得回退到「秦王嬴政即位」。
4. **旧档冻结文本不迁移**：`deathNarrative` 与已写入的 `ReignEvent.text` 保持原样，只改新写记录。
5. **国史章节名**：「卷首 / 国号沿革 / 朝代 / 世系 / 战事 / 邦国关系 / 大事 / 国势」；新增「世系 / 战事」，保留「朝代」，「编年摘要」改「国势」。

---

## 十一、执行顺序（摘要）

```text
Phase 0 数据审计（只读）
  → Phase 1 体例定稿（patriarchal-style）
  → Phase 2 播报称谓/语序（code）
  → Phase 3 本纪视角/战事攻守（code）
  → Phase 4 国史叙事化（code + UI section）
  → Phase 5 全量巡检 + run-checks
  → ingame-audit（交付门）
```

小队：`patriarchal-style`（主判）/ `code-elegance-review`（守卫，改模板与数据接线）/ `project-verify`（证明）；不拉 `ledger-change`，除非 Phase 0 证明必须新增持久字段。

---

## 十二、实施结果（2026-11-08）

- **Phase 2 播报**：`LineageLedger.FreezeDeath` 改用 `ChronicleText.WorldTitle`（国家名 + 谥号 + 王，不含庙号；`Regnal` 的国号取都城名时按国家名替换）；`ChronicleFeed.AccessionSentence` 改主语前置（「嬴政继位秦国国王」），新增 `ThroneTitle` 拆出国号 + 王。
- **Phase 3 本纪**：`ChronicleEvents` 的宗法/战事/城陷模板改王为施事（「王立某为宗子」「王命别子某出为小宗」「王取某城」「某城陷」）；`ReignTitling.AddWarEvent` 增加立场参数，`RecordWarOutcome` 传 attacker/defender/ally；守方获胜不再写「伐 X」。
- **Phase 4 国史**：`ChronicleExport` 八节（卷首 / 国号沿革 / 朝代 / 世系 / 战事 / 邦国关系 / 大事 / 国势）；卷首叙事化、世系逐王（含正常父子继承）、战事写攻守双方、终结原因改「国除」；`CountryHistoryWindow.IsSection` 同步。
- **营建/审查**：新城写「筑新城 X」，既有地点营建写「于 X 起 Y」；城新建/城毁/城叛播报带国家名；不用箭头。新增 `Tools/scripts/dump-chronicle-text.ps1`，读真实存档账本输出全部国史/本纪与可疑模式。
- **测试**：succession-sim **1047 通过 / 0 失败**；ledger-sim **106 用例 / 2019 断言 / 0 失败**（新增 D106 国史世系/战事用例；Q47 死亡句改断言无庙号；工作包 B 即位语序更新）。
- **全量**：`run-checks.ps1` all checks passed（build 0 error / 0 warning、assets 451 词库 / 42 文件 / 604 生成器、双语各 196 键、name-quality 15300 名 0 error / 239 warning、architecture 0）。
- **未实机**：世界播报、本纪、国史文案、旧档混合文风、720×1280、简繁，见 `docs/CHECKLIST_INGAME.md` §24。
