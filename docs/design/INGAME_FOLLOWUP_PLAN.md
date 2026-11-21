# 实机验收后续：朝代名取姓、空悬摄政、立国来源与旧裂国路径（设计稿）

状态：设计稿，未定稿、未实施。2026-11-18。
来源：save9 实机巡检（第 442 年，v1.34 / DTO v18）与 Player.log 五轮采样。
关联：D191（改朝即换代）、宪法 v1.34、docs/design/STATE_AND_COUNTRY_ORIGINS_PLAN.md §5.1、docs/HANDOVER.md §1.1。
边界：本文只做设计与影响契约，不改代码、不改宪法、不动账本。

## 1 设计一句话

把朝代名的「姓」从「立君之后才存在的族姓」换成「立君前就写在本人身上的宗法姓」；
给「有城却无一名合格城主」的空悬国补一条「男城主摄政」的出路；
把建国来源从模板套话改成建国那一刻写下的事实，国史按来源叙事；
并把 v1.34 之后仍生效的 Extinction 裂国旧路径与空悬分地二选一收口。

四件事互相独立：取姓是数据时序，摄政是规则缺口，来源是缺失的事实字段，裂国是两套机制重叠。

## 2 判断桶（互不借分）

| 桶 | 判断 | 输入 | 不变量 | 数据 |
| --- | --- | --- | --- | --- |
| A 朝代名的姓 | 这个朝叫什么氏 | 即位者族姓、本人姓、国号 | 开朝即定格，不随后续改姓重算；旧档空姓不回填 | 有 |
| B 空悬出路 | 有城无合格城主时怎么办 | 空悬年数、城市数、城主性别与在场、参与者数 | 一段空悬只判一次；摄政不改法统、不算承统 | 有 |
| C 绝嗣是几步 | 即位 tick 先裂国、10 年后再分地，还是只走一条 | 即位性质、负忠诚城、空悬年数 | 同一 tick 不得既裂国又分地；清君侧只留 5.7.1 的两种因由 | 有 |
| D 观测与降噪 | 无参与者时到底缺什么、同一事由为何刷屏 | Blocks==0 的城构成、补立根族条件 | 日志只读不改状态；同一事由去重 | 有 |
| E 立国来源 | 这个国家是怎么来的 | 建国调用点、起兵/分地上下文、世界开局 | 建国那一刻写一次，之后不改；旧档不回填 | 没有（CountryEvent 无来源字段） |

五个桶的输入不重叠：A 只看人，B 只看地与人数，C 只看事件性质，D 只看诊断输出，E 只看建国调用点。

## 3 接缝（改在哪一层，为什么是根因层）

### 3.1 桶 A：朝名取姓

- 现症：save9 共 93 朝，40 朝 houseSurname 为空，其中 20 个是在任国家的当前朝。
  按 DynastyName.Build 的退化规则，这些朝在 UI 与导出里只显示国号（「汉朝」而不是「张氏汉朝」）。
- 时序根因：Code/Lineage/SuccessionEffects.cs:112 `newSurname = ClanSurname(actor.clan)` 在
  Code/Lineage/SuccessionEffects.cs:133 `InstallKing` 之前取；ClanSurname（:339-344）只读
  `DataS.clan_surname`，而立族与族姓归一发生在 InstallKing 之后。
  日志证据：「太祖未立族，由现任国王补立根族：张敦厚」与「建族收人时 4 名后代已不在世上，未强行入族：张敦厚」，
  说明即位那一刻族姓还不存在。
- 第二处缺口：开国首朝。Code/Debug/LineageLedger.cs:3728-3736 EnsureCountry 建 index=1 的朝时
  根本不写 houseSurname；只有之后某次非改朝即位才会在 :4012-4013 回填。
  因此「首朝无姓」不是漏读，是从来没写过。save9 的 index==1 空姓 10 例即此。
- 根因层：朝代名是「朝」的属性，姓必须在开朝那一刻可从人身上读到，而族姓是立君之后才写的派生值。
  人身上的宗法姓（DataS.family_name，经 Code/Utils/KinUtils.cs:206 GetSurname）从命名起就存在，
  是唯一在即位前就可用的姓事实。
- 接缝：新增一个取姓函数（族姓 → 本人姓 → 空），由三处开朝入口共用：
  即位（SuccessionEffects.cs:125-129 与 LineageLedger.cs:3997-4013）、开国首朝（EnsureCountry 增参数）、
  断统承接（PerformPartition 的 EnthronePartitionClaimant）。

### 3.2 桶 B：空悬死结

- 现症：Code/Lineage/PatriarchalSystem.cs:621-628 在 `partition.Blocks.Count == 0` 时只记一条过期、
  把 `king_vacant_since` 重置为今年再返回 Pending；满 10 年再来一次，永远重复。
- 实机样本：韩国空悬 381 年（城主 0、贤者 14 全为女性）、渤海国 405 年、车师后国 74 年，日志是
  「王位空悬已满 10 年，无法强制群雄逐鹿（NO_SEED_SINGLE）：车师后国」。
- 规则缺口：宪法 5.5.5 只写「保持空悬、每年一条过期、不注销」，没给「有城而无合格城主」的出路。
  这不是代码 bug，是规则没定（system-architect 三分法里的「规则没定」）。
- 根因层：出路必须在「分地规划」这一层决定，不能散到年度巡检里加特判。
  规划层已有全部输入（VacancyCity 快照含城、邻接、战士数、在任领主），缺的只有一个「无人可分时由谁维持国家」的决策。
- 已有基建可复用：临时执政不是新状态。Code/Utils/ExtinctionFinder.cs:18-55 的 `pProvisional` 在
  「只有无血缘城主能维持国家」时置 true；Code/Lineage/PatriarchalSystem.cs:150-156 `ApplyProvisionalFounding`
  已把持有人写进 PolityState；Code/Utils/ClanSweepCore.cs:107-121 明确 Provisional 不是太祖。
  宪法 9.1.2 第 5 阶段本来就写「本国城主临时执政，不是太祖」。

### 3.3 桶 C：Extinction 裂国旧路径

- 现症：日志半小时 11 次以上「rebellion kingdom=N cause=Extinction seeds=2/2」，
  与 v1.34「绝嗣 → 空悬 10 年 → 分地」并存。
- 代码：Code/Lineage/PatriarchalSystem.cs:576-577 在 `decision.Outcome != Heir` 时消费 Extinction 门；
  Code/Lineage/SuccessionEffects.cs:289-300 PerformSchism 在无分地计划时用 Extinction 走旧 11.18 裂国。
- 宪法：05-kingship.md 5.7.1 只说清君侧有「幼主辅政、异姓承统之不服」两种因由，没有绝嗣。
  也就是说 v1.34 之后 Extinction 裂国已无条文依据，但代码仍在跑。
- 根因层：同一个因由（Extinction）同时被旧裂国与新分地使用，必须只留一条主路径。

### 3.4 桶 D：观测与降噪

- 空悬 Blocks==0 时没有城级构成，无法判断是「无城主」还是「城主全不合格」。
  现有日志只给 NO_SEED_SINGLE / NO_SEED_INELIGIBLE 两个粗因由。
- 「太祖未立族，由现任国王补立根族」同一人重复 17 次（Code/Lineage/PatriarchalSystem.cs:2594-2598，
  在 IsLegitFounder 内每次评估都打）。属日志去重问题，不改状态。
- 账本 note 出现「篡位：篡位」（前缀与 OutcomeWord 重复），属文案拼接重复。

### 3.5 桶 E：立国来源

- 现症：国史序言 Code/Debug/ChronicleExport.cs:217-219 里，第一朝（polityIndex==1）一律写「受封建国」，
  之后各朝写「立朝」。这是固定模板，不看这个国家实际是怎么建立的。
  用户 2026-11-18 指出：「国家立国的来源还是没讲清楚，国史里面根本没有。全都是受封建国」。
- 事实层缺口：CountryRecord 没有来源字段，CountryEvent 也没有 origin。
  Code/Debug/CountryHistoryReport.cs:407 把 Founded 一律显示「建国」；
  Code/Debug/WorldChronicle.cs:188-191 的 FoundedText 同样不带来源。
- 写入点现状：Code/Patches/KingdomFoundingPatch.cs:217-238 `after_new_civ_kingdom` 是文明国家建立的唯一挂接点，
  它调 `LineageLedger.RecordCountryFounded(id, name, year, "开国")`（note 固定「开国」），
  再 ApplyFounding、需要时 newClan。裂国子国走 LineageLedger.cs:3611-3625 RecordCountrySplit。
- 根因：建立国家只有这一个原版入口，但「谁让他建的」这个上下文在入口处丢了：
  AI 自发建国、清君侧起兵、断统分地三条路都进同一个 after 钩子，事后无法区分。
- 根因层：来源必须由**调用方在调用原版建国的同一段代码里**声明，由钩子消费并落账，
  不能在国史渲染时按城市数、忠诚、有没有前朝反推（那是猜）。
- 与 STATE_AND_COUNTRY_ORIGINS_PLAN.md §5.1 的关系：那节已把五类来源定了名，
  本文只补「落到哪个字段、谁写、国史怎么说」。表本身以 §5.1 为唯一源，本文不复述第二份。

## 4 合成规则（可复算）

### 4.1 朝名取姓（默认）

取姓顺序：族姓（clan_surname 非空）→ 本人宗法姓（chinese_family_name）→ 空串。

判据：给定一个即位者与他的族，先看族姓；族姓为空取本人姓；都空则朝代名退化为国号（DynastyName.Build 既有行为）。
不回填旧档：v18 之前已开的朝保持空姓，UI 显示国号，不算失败。

### 4.2 空悬出路：男城主摄政（B3，用户 2026-11-18 已拍）

触发：空悬满 `KING_VACANCY_MAX_YEARS`（=10 游戏年）且分地规划 `Blocks.Count == 0`（境内无一名可建国的合格城主）。

处置顺序（一次判定，命中即止）：

| 档 | 条件 | 处置 | 结果 |
| --- | --- | --- | --- |
| T1 摄政 | 境内至少一名**男性**城主（不要求 CanFound） | 按 5.7 的实力序（warriors 降序 → 城 id → actor id）取第一人，立为临时执政 | 国家保留 kingdomId、无朝、不算承统、空悬计时停止 |
| T2 仅女城主 | 有城主但全为女性 | 不得摄政（用户裁决）；按 T3 兜底 | 同 T3 |
| T3 无城主 | 境内没有任何在任城主 | 城市按最近有主邻国和平并入，本国 0 城后按 5.6 注销 | 僵尸国消失 |

T1 细则：

1. 摄政是 9.1.2 第 5 阶段的延伸，复用 PolityState.Provisional（PatriarchalSystem.cs:150-156），
   不新增状态、不开朝、不写 dynasty_founder_id、不放行补立根族。
2. 摄政者不改国号、不改法统、不停战；国史记一条附记（摄政者、年份、事由「无嗣，某以城主摄政」）。
3. 摄政期间每年仍走正常继承评估：一旦出现合格血亲或贤者，按 5.4/5.7 正常即位，摄政结束；
   摄政本身不产生一次门，也不消耗宣称作废。
4. 摄政者死亡或失去城主身份：下一游戏年重判，仍按 T1→T2→T3。
5. 女性城主仅因性别不得摄政；她是本国唯一城主时不得改由她「守国」，直接进 T3。

T3 细则（用户 2026-11-18 已拍：并入）：

1. 并入目标＝与该城相邻且有主的国家中，快照战士数最多者；同分按 kingdomId 升序。
2. 无任何相邻有主国的城：留在本国，本国因此仍有城，不注销，下一年度再判一次（日志去重后不刷屏）。
3. 并入和平执行（joinAnotherKingdom），不建战争、不改法统；事件记 CountryEventKind.Annexed（见 4.5）。
4. 本国 0 城后不直接销毁，交给 5.6 跨年注销（现有 SweepLandlessKingdom）。

### 4.3 Extinction 收口（默认删旧路径）

默认：删 Code/Lineage/PatriarchalSystem.cs:576-577 的 Extinction 消费与 PerformSchism 的 Extinction 分支，
绝嗣只走 5.5 空悬计时 → 5.7 分地 / 4.2 摄政。理由：5.7.1 已把清君侧限定为幼主与异姓两种因由；
保留旧路径等于同一事件两条处理链，且旧链只裂负忠诚城、10 年后又被分地或摄政改写一次。

备选：保留两步（即位 tick 先让强藩裂出负忠诚城，10 年后再处置全境），但必须在 5.7.1 写明第三种因由并说明为何两步。

### 4.4 立国来源（E）

数据（DTO v19，只增不改语义）：

- `CountryRecord.origin`：来源常量字符串，空串＝失载（旧档）。
- `CountryRecord.originKingdomId`：从哪个国家分出／承继，0＝无。
- 常量类 `Code/Constants/CountryOrigins.cs`，取值与 §5.1 中文名一一对应：

| 常量 | 中文 | 写入点 |
| --- | --- | --- |
| DivinePlaced | 创世放置 | 世界开局时已存在、且没有建国事件的国家，首次 ObserveCountry 时补写 |
| Founded | 自发建国 | after_new_civ_kingdom 的默认值（AI 自行立国） |
| RebellionFounded | 叛乱建国 | ExecuteRebellion 调 makeOwnKingdom(pRebellion:true) 之前声明 |
| Seceded | 断统割据自立 | PerformPartition 的诸侯自立块、RecordCountrySplit 的调用方声明 |
| Restored | 亡国重建 | 默认不做（C16 灭国不复辟）；留值不写入 |
| （空串） | 来源失载 | 旧档与无法归类的入口；渲染时写「来源失载」，不猜 |

写入顺序（单一写点，幂等）：

1. 调用方在进入原版建国调用前设 `LineageLedger.PendingOrigin`（与 CurrentAccessionKind 同一套上下文写法），
   并给出来源国 id。
2. KingdomFoundingPatch.cs:217-238 after_new_civ_kingdom 调 RecordCountryFounded 时消费该上下文；
   上下文为空则记 Founded。
3. RecordCountryFounded 幂等（现有 :2647 已有 foundedYear 判据）：已写 origin 的不覆盖；
   origin 为空且本次有上下文时才补写（只对本次新国生效）。
4. 旧档：origin 为空串，一律按 Unknown 显示，不回填、不按城市数或邻接推断。

国史与 UI 的显示规则（唯一措辞表）：

| 来源 | 国史序言 | 国家事件 | 索引/导出 |
| --- | --- | --- | --- |
| DivinePlaced | 创世放置，立国于某年 | 建国（创世放置） | 创世放置 |
| Founded | 自立建国 | 建国（自立） | 自立 |
| RebellionFounded | 起兵清君侧，遂立国 | 建国（叛乱） | 叛乱 |
| Seceded | 前朝无嗣，割据自立 | 建国（割据） | 割据 |
| （空串） | 来源失载 | 建国 | 失载 |

- ChronicleExport.cs:217-219：第一朝序言改为按 origin 取词；index>1 的「立朝」不变。
  任何来源都不再写「受封建国」（宪制里没有分封这回事，这是模板遗留）。
- CountryHistoryReport：国家概况增「来源」一行；Founded 事件按上表加括注。
- WorldChronicle.FoundedText：带来源词，裂国子国仍走 SplitFrom 不重复。
- CountryIndexData/Window 与导出统计：来源作为一列（失载显示「—」），不参与筛选也可以。

### 4.5 事件类型

T3 需要一条新国家事件表达「土地并入他国」：CountryEventKind.Annexed（暂名），DTO 加值不改语义（v19）。
这与现有 SplitOff/SplitFrom 成对记账同构：并入方记 Annexed，被并入方记 CountryEventKind.Ended（注销时）。

### 4.6 去重键

- 补立根族日志：kingdomId + dynastyFounderId + kingId，一组只打一次（沿用 LandlessLogged 的做法）。
- 篡位 note：RecordCountryDynastyChanged 的 note 由调用方拼「篡位：」前缀，OutcomeWord(LordReform) 也返回「篡位」，
  拼接后成「篡位：篡位」；改为 note 只取 OutcomeWord，前缀由账本按 kind 生成，或调用方去掉前缀二选一。

## 5 反例走查

1. 旧模型：张敦厚即位 → 族姓此时为空 → 朝无名 → 史书与 UI 显示「汉朝」，二代之后刘汉与张汉无法区分。
   新模型：即位时取本人姓「张」→ 朝代名「张氏汉朝」，与用户裁决（刘氏汉国、李氏汉国）一致。
2. 旧模型：韩国空悬 381 年，每 10 年一条「无法强制群雄逐鹿」，玩家看到的是永远无主的国家。
   新模型：满 10 年 → 无合格城主 → 有男城主则摄政，无男城主则按 T3 并入 → 不再无限重复。
3. 旧模型：绝嗣即位 tick 先按 Extinction 裂出负忠诚城，10 年后分地又改写一遍国界，两次都记国史。
   新模型：只有一个入口（空悬 → 分地 / 摄政），国界只改一次。
4. 旧模型：一个由断统分地立起的国家，国史第一句仍写「受封建国」，读者以为它受过册封。
   新模型：建国时写 Seceded，国史写「前朝无嗣，割据自立」。

## 6 阶段与证据

| 阶段 | 内容 | 产物 | 证据 |
| --- | --- | --- | --- |
| 0 诊断（可选） | Blocks==0 时打一行城构成（城数 / 有主城 / 合格城主 / 女城主 / 无主城人口） | 日志 | 实机一行样本；不改状态 |
| 1 桶 A | 取姓函数 + 三处开朝入口 | 代码 + 用例 | ledger-sim 新用例（族姓空时取本人姓；旧档空姓保持空）；实机新朝 houseSurname 非空 |
| 2 桶 D | 日志去重 + note 去重 | 代码 | 实机同一事由只出现一次 |
| 3 桶 E | 来源常量 + 上下文 + 账本字段（v19）+ 国史/索引/导出措辞 | 宪法 10.8 + 代码 + 用例 | ledger-sim（五类来源各一例；幂等；旧档空＝Unknown）；国史不再出现「受封建国」 |
| 4 桶 B | 先补宪法 5.5.5 / 5.7 条文（含女性不得摄政、T3 兜底），再纯逻辑（摄政人选）→ 内核（无参与者分支）→ 事件 kind | 宪法 + 代码 + 用例 | sim 用例（T1 选男城主、T2 跳过女性、T3 并入最强者、幂等）；实机满 10 年不再刷同一条 |
| 5 桶 C | 删 Extinction 旧路径 | 代码 + 回归 | sim/ledger 回归；实机无 cause=Extinction 裂国 |
| 6 文档 | 宪法、D192、CODE_MAP、HANDOVER、任务卡 | 文档 | check-doc-budget + run-checks 全绿 |

阶段 1 与 2 可同一批交；阶段 3 不依赖桶 B，可先做；阶段 4 的条文须先于代码。

## 7 影响契约

| 层 | 文件 | 不变量 | 契约变化 | 调用方 | 测试 | 文档 | 回滚 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 内核 | Code/Lineage/SuccessionEffects.cs | 开朝即定格朝名；篡位仍不停战 | 取姓来源多一条回退；建国前声明来源 | SuccessionKernel SelectKing | ledger-sim | 10.8.7 | 还原取姓函数 |
| 内核 | Code/Lineage/PatriarchalSystem.cs | 一段空悬只判一次；摄政不改法统 | Blocks==0 分支新增摄政/兜底 | SweepVacancies / SelectKing | Tools/sim | 5.5.5、5.7 | 恢复只记过期 |
| 挂接 | Code/Patches/KingdomFoundingPatch.cs | 建国只写一次来源 | after 钩子消费来源上下文 | 原版 newCivKingdom | ledger-sim | 10.8 | 缺省 Founded |
| 账本 | Code/Debug/LineageLedger.cs | 数据键只增不改语义 | v19：origin/originKingdomId、CountryEventKind.Annexed | CountryHistoryReport / ChronicleExport | ledger-sim | 10.8 | 忽略未知字段与 kind |
| 纯逻辑 | Code/Lineage/VacancyPartitionPlanner.cs | 每城恰归一处 | 新增「无可建国者 → 摄政人选 / 并入」决策 | 内核 | Tools/sim | 5.7 | 保留旧签名 |
| 史笔 | Code/Debug/ChronicleExport.cs | 国史序言与来源一致 | 「受封建国」按来源取词 | 国史窗口 / 导出 | ledger-sim 文本用例 | 10.8、CHRONICLE_STYLE | 恢复模板 |
| 显示 | Code/Debug/CountryHistoryReport.cs、Code/Debug/WorldChronicle.cs、Code/UI/CountryIndex*.cs | 来源只读不推断 | 概况「来源」行、事件括注 | UI / 导出 | 手测 | — | 隐藏该行 |

## 8 未决（需用户拍，逐条给默认）

| 编号 | 问题 | 默认 |
| --- | --- | --- |
| U1 | 空悬出路档位 | B3 城主摄政（已拍） |
| U2 | 摄政是否要求 CanFound / 是否限男 | 不要求 CanFound；限男（已拍：女性不得摄政） |
| U3 | Extinction 旧裂国删掉还是保留两步 | 删 |
| U4 | T2/T3（仅女城主 / 无城主）的兜底 | 已拍：和平并入最近有主邻国，本国 0 城后按 5.6 注销 |
| U5 | 是否为并入新增 CountryEventKind.Annexed | 新增（v19） |
| U6 | 来源枚举是否按 STATE_AND_COUNTRY_ORIGINS_PLAN.md §5.1 的五类 | 照 §5.1：Founded / RebellionFounded / Seceded / DivinePlaced / Restored（留值不写），空串＝失载；承继前朝不属新国、不单列 |
| U7 | 国史是否彻底删掉「受封建国」四字 | 删；任何来源都不再用 |

## 9 验收（可复算）

1. 本档期内新开的朝，houseSurname 非空率 100%；旧朝仍空不算失败。
2. 空悬满 10 年的国家，一年内不再出现同一国的「无法强制群雄逐鹿」：T1 应见到摄政行，T3 应见到并入与注销。
3. 日志中没有 cause=Extinction 的裂国（阶段 5 之后）。
4. 新建国家的 origin 非空率 100%，国史序言不再出现「受封建国」；旧档国家显示「来源失载」。
5. run-checks 全绿（build 0 error 0 warning、succession-sim、ledger-sim、assets、naming、vanilla-contract、architecture、doc-hygiene）。
6. 待实机：以上 1–4 条必须在新一局或存档续玩中看到原始日志行与国史文本，编译与 sim 不能替代。

## 10 归属

本稿定稿后拆入：宪法 5.5.5 / 5.7（B3 摄政与 T3 兜底、C 的收口）、10.8（取姓来源、建国来源字段）、
docs/decisions/D192（为什么取本人姓、为什么无参与者走摄政、为什么来源要单列字段）、
docs/HANDOVER.md §1.1（验收项）、docs/CODE_MAP.md（新事件 kind、来源字段与摄政入口）。
