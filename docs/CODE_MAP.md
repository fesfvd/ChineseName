# 代码地图

结构地图。回答三个问题：**这段逻辑在哪一层、这条链路怎么走、这个行为挂在哪**。
规则条文在宪法，当前状态在 `HANDOVER.md`，工程纪律在 `AGENTS.md`；本文只讲结构，不复制规则。

规模基线：`Code/` 164 个 `.cs`、约 37.9k 行；索引 188 个文件 / 5209 节点 / 18371 边（索引数字随 `Code/` 变动，以生成结果为准）。

---

## 一、怎么用

| 目的 | 手段 |
|---|---|
| 不知道某个符号在哪、谁在调 | `codegraph query <符号>` / `codegraph callers <符号>` / `codegraph callees <符号>` |
| 想知道「这块功能涉及哪些文件」 | `codegraph explore "王位继承"` |
| 想知道改一个函数会炸到哪 | `codegraph impact <符号>` |
| 只想看目录结构 | `codegraph files` |
| 代码改了、索引没跟上 | `codegraph sync`（后台守护进程常态自动同步；失效时手动跑） |

改代码的顺序：第二节定层 → 第三节找链路 → 第四节查挂接点 → 第五节定位文件。
标记为 **纯逻辑** 的文件可被 `Tools/sim` 或 `Tools/ledger-sim` 直接链接推演，改这类文件必须先写用例。

---

## 二、分层与依赖方向

依赖只允许向下，不允许横向回指，也不允许下层反向引用上层。

```
L5 界面 → L4 挂接 → L3 领域服务 → L2 适配 → L1 纯逻辑 → L0 常量
```
箭头表示调用方向，反向引用一律禁止。

| 层 | 内容 | 硬性约束 | 违反的典型症状 |
|---|---|---|---|
| L0 | `Constants/{DataS, LineageRules, AccessionKinds, CountryOrigins}` | 键只在 `DataS`，开关只在 `LineageRules`，即位性质只在 `AccessionKinds`，立国来源只在 `CountryOrigins` | 拼字符串键，全局搜不到，旧档迁移漏项 |
| L1 | `Utils/*`、`Lineage/{纯类}`、`UI/{纯布局}` | 不 `using UnityEngine`，不出现 `Actor`/`Clan`/`Kingdom` | 规则无法推演，只能靠进游戏试 |
| L2 | `LineageRanker`、`ExtinctionFinder`、`KinUtils` | 只做类型翻译，不新增排序档位 | 出现「第二套继承顺序」，与内核打架 |
| L3 | `Debug/*`、`PatriarchalSystem`、`SuccessionEffects`、`GenealogyArchive` | 只管已发生的事实，不参与决策 | 账本反推继承，死循环 |
| L4 | `Patches/*` | 只翻译事件与设闸；决策一律回调 L3 | 在补丁里写 `if (特殊ID)`，症状级修复 |
| L5 | `UI/*`、`UI/Kit/*` | 只读 L3 的模型，不重算排名 | 界面与导出数字不一致 |

判定线：一个文件如果被 `Tools/sim/SuccessionSim.csproj` 链接，它就是 L1；没被链接却自称纯逻辑，多半已经在偷偷用游戏类型。

**纯逻辑清单（sim 直链，37 个）**
`Lineage/{PatriarchalTypes, PatriarchalConfig, PatriarchalConstitution, SuccessionKernelTypes, SuccessionKernel, SuccessionBoundary, GenealogyRepository, LineageCulturePolicy, PolityStateMachine, DynasticAnchor, LineageExtinctionSearch, BranchNaming, ClanBranchPlanner, KinIndex, RebellionPlanner, VacancyPartitionPlanner}`
`Utils/{LineageRuleCore, KinshipCore, ClanLineageGraph, ClanLineageLayout, ClanLineageScope, ClanLineageCollapse, BranchFilter, LaneAllocator, SiblingSet, KinRelations, KinFocus, LineageTerms, ChronicleText, KinTermText, KingTitles, ReignStatsText, ClanSweepCore}`
`UI/{ClanTreeModel, ClanTreeRadialLayout}`、`UI/Kit/ScrollThumbMath`、`Constants/LineageRules`

**账本回归清单（ledger-sim 直链，28 个 Code 文件 + 本工程 `*.cs`；以 `Tools/ledger-sim/LedgerSim.csproj` 为准）**
`Debug/{LineageLedger, ReignEvent, DynastyEpochs, DynastyName, CountryHistoryReport, ReignTitling, ReignScore, LineageReport, RealmName, ChronicleEvents, ChronicleFeed, ChronicleDeath, ChronicleExport, ExportCenter, ExportTables, ExportRun, ChronicleSections}`
`Constants/{DataS, AccessionKinds}`、`Lineage/{PatriarchalTypes, LineageCulturePolicy}`、`Utils/{KinshipCore, KinTermText, ChronicleText, DeathFact, KingTitles, ClanLineageGraph, ReignStatsText}`、`UI/Kit/UiTextFit`
本工程自有 `*.cs`：`Program`、`GameStubs`、`OwnedSandbox`、`TextDump`、`AuditSave`（`--audit-save` 审计核心 + CLI）与各 `*Cases` 用例文件。

---

## 三、四条主链路

### 1. 命名

```
Actor.getName()
  → ActorNamePatch.set_actor_name：定姓次序（族姓 > 已定姓 > 父姓 > 母姓 > 词库）
     → CN_NameGeneratorLibrary.get("<asset.id>_name")
        → CN_NameTemplate：{} 词库 / <> 必填 / $$ 参数 / ## 原文
           → WordLibraryManager：先试 <id>@<当前风格>，缺失回退基础 id
另外三个入口：BabyMaker.makeBaby（出生即定名）、
ActionLibrary.turnIntoZombie / turnIntoSkeleton（transpiler 改亡灵名）
```

其他对象名的统一入口：`City/Culture/Religion/Language/Subspecies/War/Plot/Book/Item/Army/Family/Clan/Kingdom` 各自 `generateName` / `newX` / `getMotto`，都在 `Patches/*NamePatch.cs`。
国号例外：**只走** `Utils/RealmNamer.cs`，建国与改朝共用，其他任何地方不许再拼国号。

### 2. 出生 → 入族 → 立族

```
BabyMaker.makeBaby → PatriarchyPatch：记 father_id / mother_id（游戏只有两个不分性别的槽）
  → PatriarchalContextResolver.ResolveForBirth：固化 line_mode / line_descent_law / line_clan_law / line_parent_id
  → 入族：父系随父；平权种族（精灵）按法理层级选边；旧档的母系上下文只读（v1.28 母系废止，不再产生）

Actor.updateAge（一岁）→ ActorAgeNamePatch.SettleFirstYear：无族 → 入父族；族姓对齐；补 clan.isFull() 上限
Actor.updateAge（成年）/ setClan → ClanFoundingPatch：仍无族 → 归宗 → 入别支 → 别子立族
ClanManager.newClan → ClanLineagePatch：立族写族姓（postfix，晚于 convertFamilyToClan）、收直系三代
Actor.setClan → ClanLineagePatch：入任何有族姓的氏族 → 姓被族姓覆盖
```

族姓只推导一次，之后写死在 `chinese_clan_surname`。禁止再按「成员列表第一个」实时取。

### 3. 继承

王位（P3 内核接管）：

```
KingdomBehCheckKing.execute → KingdomSuccessionPatch.takeover_execute：无王或王已死时整体接管
  → PatriarchalSystem.CheckKinglessKingdom
     → SuccessionKernel：候选与档位（纯逻辑）
        → GenealogyRepository.Prove：只认显式 father / mother 槽
     → LineageExtinctionSearch：绝嗣（女系后代 → 孙辈 → 城主）
     → SuccessionEffects.Commit：立君 / 改朝 / 裂国 / Pending / 幼主辅政
        → Kingdom.setKing（经 AllowSetKing 闸门）
两个旧入口退化为只读适配器：SuccessionTool.getKingFromRoyalClan / getKingFromLeaders
```

宗祧：

```
Clan.getNextChief → ClanSuccessionPatch.pick_next_chief → PatriarchalSystem.TrySelectClanChief
                                                            → SuccessionKernel.SelectChief（开关打开时）
Clan.setChief → ClanSuccessionPatch.on_chief_set：记历代代际与关系
Clan.setChief → ClanBranchSplitPatch：五服别族（满五世且宗子更替时）
```

年度调度与解除节流：

```
MapBox.updateObjectAge（每年一次）→ LineageYearlyPatch → PatriarchalSystem.OnGameYear
City.setLeader / removeLeader     → 城主变化，提前解除 Pending 节流
```

绝嗣分支的决策次序（宪法 11.9 / §5.7）只在内核里写一次，补丁不得各判一套。

**双轨**：王位与宗祧各有一个开关——`LineageRules.SUCCESSION_KERNEL_TAKEOVER`、`CHIEF_KERNEL_TAKEOVER`（均为 `true`）。开走 `SuccessionKernel`（新内核，P3/P4）；关走 `PatriarchalSystem` 的 Legacy 分支与 `LineageRuleCore`（D62–D72 的旧实现）。旧路是回退开关，不是死代码，删之前先确认开关的意义已经消失。

### 4. 账本 → 叙事 → 界面

```
源头钩子：
  Kingdom.setKing → LineageLedgerPatch：交接流水、reigned_ids
  Actor.die → KingDeathPatch：清理前采证、确认死亡后补历史任职死亡
  Kingdom.logKingDead → KingDeathPatch → ChronicleDeath：现任死亡播报的窄身份作用域
  Kingdom.removeKing → LineageLedgerPatch：离任冻结（独立于死亡）
  War.removeFromWar / WarManager.endWar → KingdomWarPatch：逐国离战 / 整战闭合
  KingdomManager.removeObject → KingdomEndPatch：终局快照（唯一亡国判据）
  WorldLog.add / getFormatedText → WorldLogPatch → ChronicleFeed：播报入库 + 文言渲染
  灾异 / 宣战 / 同盟 / 城陷 / 营建 → ChronicleSourcePatch
  MapBox.updateObjectAge → LineageYearlyPatch → ChronicleYearly：人口增减、饥疫阈值

账本 LineageLedger（DTO v19，历史三层的第一层已落）：
  事实层 lordships / reignFacts 只增不裁，任次用 nextSeq 绝对值；正文 records 仍留 800 任窗口，clanTies 自 v16 不设上限
  ReignTitling / ReignScore 年号、庙号、谥号、事功向量
  朝表固定实体身份与王任所属朝/稳定王任 id；任期结束、死亡和逐国战争结局独立记录
  LineageReport 传承核查行、本纪数据
  ChronicleExport / ExportTables 本纪、国史、CSV只读消费
  CountryHistoryReport 国史六节（卷首/国号沿革/朝代/纪年/邦国关系/国势；D116 起战事与大事并入「纪年」一条时间轴）
  D191 起政体标题用 DynastyName（姓＋氏＋国号＋国），国号不随朝代改；篡位是独立即位性质（10.8.5）

界面：
  KingdomLineageTab 传承核查 · ChronicleWindow 本纪
  ClanHistoryTab 世系页签（含出过国王/领主统计） · 往昔双目录宽窗（CountryIndexWindow / ClanIndexWindow）
  CountryIndexTab / ClanIndexTab 纯启动页签（点击直开宽窗，小窗不再建内容）
  ClanLineageWindow 世系图 · CountryHistoryWindow 国史详情
  KinWindow 人物家谱 · ClanTreeWindow 大宗小宗 · SuccessionLogWindow 传承核查浮层
```

---

## 四、挂接点总表

游戏侧方法 → 我们的补丁。参数名对不上时 Harmony 静默失败，只表现为「行为没变」，改完必须看日志。

| 游戏方法 | 补丁 | 用途 |
|---|---|---|
| `Actor.getName` | `ActorNamePatch` | 定姓与取名（prefix） |
| `BabyMaker.makeBaby` | `ActorNamePatch` / `PatriarchyPatch` / `BirthSexPatch` | 出生即定名；完整父母与终身出生计数的现场证据；出生性别比 105:100（prefix 写 `ref pForcedSexType`，只对 `isSapient()`，显式指定不覆盖，D174） |
| `ActionLibrary.turnIntoZombie/turnIntoSkeleton` | `ActorNamePatch` | 亡灵改名（唯一 transpiler） |
| `Actor.setParent1/setParent2` | `PatriarchyPatch` | 补 `father_id` / `mother_id` |
| `BabyHelper.applyParentsMeta` | `PatriarchyPatch` | 出生元数据落定后入族 |
| `Actor.updateAge` | `ActorAgeNamePatch` | 一岁定族、族姓对齐 |
| `Actor.updateAge` | `ClanFoundingPatch` | 成年无族：归宗 → 别支 → 立族 |
| `Actor.setClan` | `ClanLineagePatch` / `ClanFoundingPatch` | 入族即同姓；立族候选判定 |
| `ClanManager.newClan` | `ClanLineagePatch` / `ClanFoundingPatch` | 立族写族姓、收三代 |
| `Culture.recalcBaseStats` / `CultureManager.newCulture` | `CultureTakeoverPatch` | 文化法度接管（后置，幂等）：剥 `matriarchy` + 按种族对齐兵役特质（D164 / D176） |
| `Actor.becomeLoversWith` | `MarriagePatch` | 真实结伴固定首位伴侣及证据版本；setLover读档恢复不认证 |
| `Clan.getNextChief` | `ClanSuccessionPatch` | 宗祧内核 |
| `Clan.setChief` | `ClanSuccessionPatch` / `ClanBranchSplitPatch` | 记录历代代际；五服别族 |
| `Clan.getMaxMembers` / `ClanTraitLibrary.init` | `ClanSizePatch` | 软水位 48/96/192（硬保险丝 ×1.5），无特质 96；只决定「何时该分家」，不再是入族闸门（D147） |
| `Kingdom.setKing` | `KingdomSuccessionPatch` / `LineageLedgerPatch` | 闸门、快照、账本交接 |
| `Kingdom.trySetRoyalClan` | `KingdomSuccessionPatch` | 事务期抑制原版改皇家氏族 |
| `SuccessionTool.getKingFromRoyalClan/getKingFromLeaders` | `KingdomSuccessionPatch` | 退化为只读适配器 |
| `KingdomBehCheckKing.execute` | `KingdomSuccessionPatch` | 无王分支整体接管 |
| `KingdomBehCheckKing.checkShatteredCrownEvent` | `KingdomSuccessionPatch` | 开关关闭时跳过裂国事件 |
| `Actor.die` / `Kingdom.logKingDead` | `KingDeathPatch` | 死亡前现场采证/确认后冻结；现任播报窄作用域 |
| `Kingdom.removeKing` | `LineageLedgerPatch` | 任期结束与末值冻结 |
| `KingdomManager.removeObject` | `KingdomEndPatch` | 亡国终局快照 |
| `KingdomManager.makeNewCivKingdom` + 六处建国入口 | `KingdomFoundingPatch` | 女性不得开国；建国即立族 |
| `Kingdom.newCivKingdom/getMotto` | `KingdomNamePatch` | 国号（经 `RealmNamer`） |
| `War.removeFromWar` / `WarManager.endWar` / `War.joinAttacker/joinDefender` | `KingdomWarPatch` | 逐国退出、整战闭合与参与现场归因 |
| `WildKingdomsManager.newWildKingdom` | `WildKingdomNamePatch` | 蛮族国名 |
| `WorldLogMessageExtensions.add/getFormatedText` | `WorldLogPatch` | 播报入库 + 文言渲染 |
| `WorldLog.logDisaster`、`DiplomacyManager.startWar`、`AllianceManager.newAlliance`、`Alliance.leave`、`AllianceManager.dissolveAlliance`、`City.joinAnotherKingdom`、`BuildingManager.addBuilding` | `ChronicleSourcePatch` | 灾异、宣战、同盟、城陷、营建 |
| `MapBox.updateObjectAge` | `LineageYearlyPatch` | 年度调度：脏族巡检（每 10 游戏年）、60 年/读档全量复算、Pending 兜底、`ChronicleYearly.ObserveYear`（人口与饥疫） |
| `City.setLeader/removeLeader` | `LineageYearlyPatch` | 解除 Pending 节流 |
| `City.addRuler` | `LordshipPatch` | 城主事实层只增不裁（后置，`LineageLedger.RecordLordship`，D177 / §11.35） |
| `CityBehCheckLeader.execute` | `CityLeaderPatch` | 太守由宗法任命（前置换掉原版任选；在位合资格时放行原版以保留 `checkLeaderClan` 立族，D170） |
| `ActorManager.destroyObject` | `LineageLedgerPatch` | 死亡快照 |
| `SaveManager.loadData` / `saveWorldToDirectory` | `LineageLedgerPatch` | 读档迁移、落盘 |
| `MapBox.generateNewMap` / `finishMakingWorld` | `LineageLedgerPatch` | 换图、世界就绪、世界隔离 |
| `ClanWindow.showStatsRows` | `ClanWindowTabPatch` | 氏族窗「世系」页签 |
| `KingdomWindow.showStatsRows` / `StatsWindow.OnEnable` | `KingdomWindowLedgerPatch` | 王国窗「传承」入口 |
| `ScrollWindow.clickShow` | `CountryIndexTabPatch` | `list_kingdoms` / `list_clans` 的往昔入口页签（直开宽窗） |
| `UnitGenealogyElement.showContent` | `KinWindowPatch` | 人物面板家谱页接管 |
| 各对象 `generateName` / `newX` | `*NamePatch` | 城市、文化、宗教、语言、种族、战争、地块、书、物品、军队、联盟、家族、氏族 |

补丁注册没有配置文件：`ModClass.OnModLoad` 反射扫描全部 `IPatch` 实现并逐个 `Initialize()`。新增补丁只需实现接口，但 `Initialize()` 必须幂等（Reload 会重复调用）。

`ChronicleSourcePatch` 与 `KingdomFoundingPatch` 的钩子写成「类型 + 方法名 + 参数类型表」的表驱动形式，找不到方法只打警告不炸游戏；游戏升级改了签名，先改那张参数表，别去改 prefix/postfix 的参数编号。

---

## 五、目录职责

### `Code/` 根 — 命名系统与入口

| 文件 | 职责 |
|---|---|
| `ModClass.cs` | 加载入口：词库、生成器、本地化、`IPatch` 反射扫描 |
| `CN_NameGeneratorLibrary.cs` | 生成器库，`get(id)` 返回模板资产 |
| `CN_NameGeneratorAsset.cs` | 单个生成器：模板串与权重 |
| `CN_NameTemplate.cs` | 模板引擎：`{}` 词库、`<>` 必填、`$$` 参数、`##` 原文 |
| `WordLibraryManager.cs` | 词库加载与按风格解析 |
| `WordLibraryAsset.cs` | 词库资产 |
| `NameModeSettings.cs` | 风格开关（西幻/同化），读 `default_config.json` |
| `ParameterGetters.cs` | 名字模板用的全局参数 |

### `Constants/`

| 文件 | 职责 |
|---|---|
| `DataS.cs` | 全部自定义数据键（当前 47 个 `public const string`），禁止别处硬编码 |
| `LineageRules.cs` | 规则开关、规模、五服阈值（纯数据，被 sim 直链） |
| `AccessionKinds.cs` | 即位性质常量（`LawfulAccession`／`DynastyFounded`／`Usurped`／`Provisional`）与 `StartsDynasty` 判据 |
| `CountryOrigins.cs` | 立国来源常量（`Founded`／`RebellionFounded`／`Seceded`／`DivinePlaced`／`Restored`）与中文名 |

### `Lineage/` — 宗法内核

| 文件 | 层 | 职责 |
|---|---|---|
| `PatriarchalTypes.cs` | 纯 | 性别法、血统法、族属法、证据等级等枚举与结构 |
| `PatriarchalConfig.cs` | 纯 | 规则不可变快照，启动取一次，测试可注入 |
| `PatriarchalConstitution.cs` | 纯 | 新内核的继承档位排序：嫡子→庶子→承重孙→兄弟→侄→堂亲（旧路仍走 `LineageRuleCore`） |
| `SuccessionKernelTypes.cs` | 纯 | 请求/决定结构（`KingdomSuccessionRequest` 等） |
| `SuccessionKernel.cs` | 纯 | 王位候选与决策：血亲（`Heir`）→ 男性领主继统即篡位（`LordReform`）→ 择贤改朝（`SageReform`，仅无城主时，男性）→ Pending（有城主但均不合格 = `LORDS_NOT_ELIGIBLE`）；断统分地不在这里，由空悬到期在 `PatriarchalSystem` 调 `VacancyPartitionPlanner` |
| `SuccessionBoundary.cs` | 纯 | `reigned_ids` 流水（一生一次即位）；群雄逐鹿一次门已移至 `RebellionPlanner` 的版本化键 |
| `GenealogyRepository.cs` | 纯 | 谱系证明：路径、亲等、合法单线（只认 father/mother 槽） |
| `GenealogyPathFacts.cs` | 纯 | 从证明路径和版本化出生事实提取父母侧房秩，处理上行/下行边方向 |
| `KinIndex.cs` | 纯 | children 邻接、出生序、证据分级、上溯闭包 |
| `LineageCulturePolicy.cs` | 纯 | 法理预设：种族 → 性别法/血统法/族属法 |
| `PolityStateMachine.cs` | 纯 | 法统状态迁移：None / Provisional / Dynastic |
| `DynasticAnchor.cs` | 纯 | 宗祧锚点：从上一个合法在位者起算 |
| `LineageExtinctionSearch.cs` | 纯 | 绝嗣遍历：血亲优先，城主兜底 |
| `BranchNaming.cs` | 纯 | 分宗命名：根干 + 别子名 + 支后缀 |
| `ClanBranchPlanner.cs` | 纯 | 分宗迁移计划：按新族上限切走哪一段 |
| `PatriarchalSystem.cs` | 适配 | **宗法门面**：游戏代码只准通过这里问礼制问题 |
| `PatriarchalContextResolver.cs` | 适配 | 出生固化法理上下文；旧档无证据走保守分支 |
| `PolityStateStore.cs` | 适配 | 法统状态读写到 DataS |
| `GenealogyArchive.cs` | 适配 | 运行时谱系档案唯一入口：生命周期、采集、证明、上下文 |
| `SuccessionEffects.cs` | 事务 | 立君/改朝（篡位与择贤都只换代、不改国号）/裂国/Pending/皇家氏族策略/幼主辅政/空悬摄政（`InstallRegency`，Provisional）/和平并入（`PerformAnnex`）/账本事件/断统分地执行（`PerformPartition`） |
| `RebellionPlanner.cs` | 纯 | 清君侧规划：只取负忠诚非首都城，2/3/4 名强藩，一次门键 `1\|kingdom\|term\|cause` |
| `VacancyPartitionPlanner.cs` | 纯 | 断统分地（宪法 5.7.4–5.7.7）：全境含首都、参与者仅境内 `CanFound` 城主、按兵力轮转取相邻城、两席宣称（据首都者→最强者）各掷一次、首都随法统走 |

### `Utils/`

| 文件 | 层 | 职责 |
|---|---|---|
| `LineageRuleCore.cs` | 纯 | 旧内核规则（开关关闭时生效）：继承排序、性别方向、族属、立族、绝嗣排序、五服 |
| `KinshipCore.cs` | 纯 | 亲等判定：谱系图、共同祖先、称谓表 |
| `ClanLineageGraph.cs` / `ClanLineageLayout.cs` | 纯 | 始祖完整后代 DAG 与稳定分层布局 |
| `ClanSweepCore.cs` | 纯 | 族规模与分宗节拍：硬线换算、入族三态（Join/JoinAndQueue/Refuse）、巡检周期与每期配额、全量复算判据、立族路由（D147） |
| `ClanLineageScope.cs` / `ClanLineageCollapse.cs` / `BranchFilter.cs` | 纯 | 焦点诱导子图、过载折叠、单支视野 |
| `LaneAllocator.cs` | 纯 | 连线泳道分配 |
| `ClanLineageTracks.cs` | 纯 | 兄弟组横线的轨道计划：按 x 量宽定轨道数、按层撑代沟，y 定下后落槽 |
| `ClanLineageChain.cs` | 纯 | 焦点链：锚点 + 全部祖先 + 全部后代（D201/D202），供悬停追溯加粗 |
| `SiblingSet.cs` / `KinRelations.cs` | 纯 | 同胞集合、家谱人物结构 |
| `KinFocus.cs` | 纯 | 家谱焦点跟随规则 |
| `LineageTerms.cs` / `KinTermText.cs` | 纯 | 九族称谓与排行文案 |
| `ChronicleText.cs` | 纯 | 本纪文本体例；死因常量与死亡句式模板（D108）；`Pick(seed, options)` 变体挑句（候选[0]=旧句，D119） |
| `DeathFact.cs` | 纯 | 一次死亡的现场事实结构，含类型、施害者、战名、地点、年份与年龄 |
| `DeathClassification.cs` | 纯 | 按攻击类型、施害者类别、国家关系与交战证据分类；未知不推断 |
| `DeathFacts.cs` | 适配 | 死亡现场取证：把 `Actor`/`War` 翻译成 `DeathFact`，全模组唯一判死因处 |
| `KingTitles.cs` / `ReignStatsText.cs` | 纯 | 名号拼法、在位纪略文案（含本纪疆域行 `ReignTerritory`，导出与窗口共用） |
| `LineageRanker.cs` | 适配 | `Actor` ↔ `HeirCandidate`，无第二套顺序 |
| `ExtinctionFinder.cs` | 适配 | 绝嗣适配：把 Actor 世界翻译成 id 判定 |
| `KinUtils.cs` | 适配 | 亲属、姓氏、族姓、法理层级、宗支命名 |
| `BirthSexCore.cs` | 纯 | 出生性别判定：`MaleChance` = 105/205、`IsMale(roll)` 边界（宪法 2.8，D174） |
| `CultureLawCore.cs` | 纯 | 文化判据：剥 `matriarchy`、平权种族清单、兵役特质映射（宪法 2.6 / 2.9，D164 / D176） |
| `RealmNamer.cs` | 服务 | **国号唯一入口** |
| `GeneralUtils.cs` | 工具 | 通用小函数 |

### `Debug/` — 账本与叙事

| 文件 | 职责 |
|---|---|
| `LineageLedger.cs` | 谱系节点与出生证据 + 稳定王任及朝外键 + 独立任期/死亡/逐国战争事实 + 国家朝表与事件 + 城主/任期事实层（只增不裁），DTO v19（v18 增 `DynastyRecord.houseSurname`、`CountryEndKind.Usurped`、`CountryEventKind.Usurped`、`PolityView.dynastyName`；v19 增 `CountryRecord.origin`／`originKingdomId`、`CountryEventKind.Annexed`）；PolitiesOf 为只读视图 |
| `DynastyName.cs` | 朝代名唯一生成入口：姓＋氏＋国号＋国（如「刘氏汉国」），旧档无姓只回国号，纯 System |
| `ReignEvent.cs` | 编年一条（DTO），稳定排序 |
| `ReignTitling.cs` | 年号、庙号、谥号与判据 |
| `ReignScore.cs` | 事功向量：八个数落在 [-1,1] |
| `LineageReport.cs` | 账本 → 传承核查行、本纪数据、导出入口 |
| `ChronicleExport.cs` | 本纪/国史导出（txt + md），绝对纪年与年号附注，消费冻结任期 |
| `ChronicleEvents.cs` | 事件准入、去重、年度上限、即位挂起 |
| `ChronicleFeed.cs` | 原版播报观察 + 文言接管 |
| `ChronicleDeath.cs` | 君王死亡作用域：带着 `DeathFact` 冻结事实、把 `unit_id` 钉到那一条播报 |
| `ChronicleYearly.cs` | 年度人口增减、饥荒/瘟疫阈值 |
| `CountryHistoryReport.cs` | 国史只读模型：存续、沿革、关系、终局；按政体切片（`polityIndex` / `reignOffset`） |
| `RealmName.cs` | 从朝起始国名剥通名生成国号，不取族姓或都城 |
| `DynastyEpochs.cs` | 把朝表转成继位流水区间的索引视图（本朝/全史）；不再自己派生朝界 |
| `ExportCenter.cs` | 导出中心：根目录/分类/命名/写入/索引与清单（D110） |
| `ExportTables.cs` | 世界总览与四张数据表（政体/君主/战事/国家事件） |
| `ExportRun.cs` | 整档导出驱动：逐国出史、失败隔离、收尾写索引 |

### `Patches/`

见第四节挂接点总表。另有 `IPatch.cs`（接口）。

### `UI/`

| 文件 | 职责 |
|---|---|
| `ClanHistoryTab.cs` | 氏族面板「世系」页：四块页签——历代宗子 / 世系图入口 / 大宗小宗 / 姻亲（族际关系，与往昔档案窗同源） |
| `ClanLineageCanvas.cs` | 始祖完整后代图独立视口：手势、搜索、头像池、连线 |
| `ClanLineageWindow.cs` | 世系图大窗：遮罩、九宫格边框、内嵌画布 |
| `LineageIdentity.cs` | 曾任身份索引：王 / 宗子 / 领主 → 金 / 紫 / 银描边与悬停提示（D135） |
| `KinWindow.cs` / `KinPanInput.cs` | 人物家谱：裁剪 viewport + 可平移谱面三层；手柄手势 |
| `ClanTreeModel.cs` / `ClanTreeRadialLayout.cs` / `ClanTreeWindow.cs` | 大宗小宗：纯数据 → 松弛放射布局（弹簧拉向目标环 + 矩形碰撞分离，同一环长短错落）→ 整屏思维导图；卡片图钉活族开原版氏族页、已灭族落往昔氏族档案窗 |
| `KingdomLineageTab.cs` | 王国窗「传承」核查表 |
| `ChronicleWindow.cs` | 本纪整屏：固定表头、卷次、年号纪年；每任带「疆域」「战事」两行（文案与导出同源） |
| `CountryIndexTab.cs` / `ClanIndexTab.cs` | 往昔双目录入口页签：只注入槽位，点击直开对应宽窗（无内容页） |
| `CountryIndexWindow.cs` / `ClanIndexWindow.cs` | 往昔之国 / 往昔氏族独立宽窗（Reader* 基准，排序/过滤 UiTabs 两行，数据走各自 IndexData） |
| `CountryIndexData.cs` / `ClanIndexData.cs` | 双目录唯一数据源与文本口径：Sort/Filter 枚举、确定性比较链、峰值聚合 |
| `CountryHistoryWindow.cs` | 国史详情（按政体打开，含「全部导出」；返回目录回宽窗） |
| `ClanScrollList.cs` | 页内竖向滚动列表（自动 4px 手柄 + 整轨命中） |
| `ClanPanelUi.cs` | 旧门面，转发到 `UI/Kit` 与新页面 |
| `SuccessionLogWindow.cs` | 传承核查浮层 |

### `UI/Kit/`

| 文件 | 职责 |
|---|---|
| `UiPalette.cs` | **视觉令牌唯一来源**：色板、字号、行高、间距 |
| `UiKit.cs` | 原始控件：发丝线、漆底键、文本、竖排容器 |
| `UiWindow.cs` | 整屏浮层壳：遮罩 + 九宫格框 + 标题牌 + 关闭键 |
| `UiChrome.cs` | 程序化九宫格框面（边 + 金线 + 四角刻线） |
| `UiDesign.cs` | 设计基准 1180×880 与整体缩放 |
| `UiTabs.cs` / `UiNativeListHeader.cs` | 页签行、从原版克隆列表标题 |
| `UiDrag.cs` / `UiHover.cs` / `UiDoubleClick.cs` | 窗口拖动、行悬停、双击判定 |
| `UiTextFit.cs` | 单行文本宽度估算与降级 |
| `UiRowTip.cs` | 行工具提示，不挂 `EventTrigger`（否则阻断滚轮/拖动） |
| `ScrollThumbMath.cs` | 滚动条纯几何（可推演） |
| `ClanTierColor.cs` | 宗法身份四档语义色 |

---

## 六、常改路径速查

| 要改什么 | 顺序 |
|---|---|
| 一条继承/宗祧规则 | 宪法 → `LineageRuleCore` / `PatriarchalConstitution` / `SuccessionKernel` → `Tools/sim` 用例 → L4 适配 → 文档 |
| 播报或文风 | `ChronicleSourcePatch`（源头）→ `ChronicleEvents`（准入）→ `ChronicleText` / `ReignTitling`（文本）→ `Tools/sim` 断言 |
| 新增数据键 | `DataS` → `HANDOVER.md` §七 → 旧档按哨兵迁移 → `ledger-sim` 用例 |
| 新增补丁 | 实现 `IPatch` → 幂等 `Initialize()` → 挂接点写进本文第四节 → 看启动日志确认接入 |
| 新增界面 | `UiPalette` 取令牌 → `UiKit` / `UiWindow` 搭壳 → 数据只读 `LineageReport` / `CountryHistoryReport` |
| 国家史字段 | `CountryHistoryReport`（模型）→ `ChronicleExport` / UI 取用 → 不在 UI 里二次计算 |

三处不许出现第二份实现：继承排序（新内核 `PatriarchalConstitution`、旧路 `LineageRuleCore`，各一条路只许一份）、国号（`RealmNamer`）、数据键（`DataS`）。

---

## 七、`.codegraph`

本地代码图谱索引，SQLite，给 AI 助手省掉反复 grep。

| 项 | 值 |
|---|---|
| 位置 | 模组根 `.codegraph/`（约 13 MB，已在 `.gitignore`） |
| 内容 | 188 文件 / 5209 节点 / 18371 边（C# 183、Python 5） |
| 重建 | `codegraph index`（全量，约 3 秒）/ `codegraph sync`（增量） |
| 状态 | `codegraph status` |
| 移除 | `codegraph uninit` |

索引是派生物，不进版本库：换机器、换分支后跑一次 `codegraph index` 即可重建，不要提交 `codegraph.db`。

### MCP 接线

| 客户端 | 配置文件 | 状态 |
|---|---|---|
| Claude Code | `C:\Users\lz\.claude.json` 顶层 `mcpServers.codegraph` | 已配置（官方 `serve --mcp`） |
| WorkBuddy | `C:\Users\lz\.workbuddy\mcp.json` | 已配置，待在连接器管理页点「信任」后生效 |

WorkBuddy 的配置带 `--path`，锁定本模组目录：

```json
{
  "mcpServers": {
    "codegraph": {
      "type": "stdio",
      "command": "codegraph",
      "args": ["serve", "--mcp", "--path", "E:/Game/WorldBox.God.Simulator/Mods/ChineseName"]
    }
  }
}
```

不带 `--path` 时服务端依赖客户端上报 workspace root；在项目外启动会报 `No CodeGraph project is loaded for this session`。换项目时改这一行，或删掉 `--path` 让客户端自己传根路径；工具调用也可用 `projectPath` 参数临时指定另一个已索引的仓库。

MCP 只暴露一个工具 `codegraph_explore`（参数 `query` 必填，可选 `maxFiles` / `projectPath`），返回逐行源码 + 调用链 + 影响面。已验证 `initialize` 与 `tools/list` 正常握手；CLI 侧 `codegraph explore "SuccessionKernel"` 约 1 秒返回 63 个符号 / 4 个文件。

新增 MCP 不会自动激活：在连接器管理页右上角的自定义连接器入口里对 `codegraph` 点「信任」，重启会话后工具才可见。
