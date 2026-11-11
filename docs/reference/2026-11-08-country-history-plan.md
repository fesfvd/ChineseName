# 国家史与往昔之国：实施规划（调研方案）

| 项 | 值 |
|---|---|
| 状态 | **已实施（待实机）**；D105 把往昔之国目录并入原版 `list_kingdoms` 页签。本文保留为调研与实施依据，不是规则源 |
| 调研日期 | 2026-11-08，基于 D101 / 账本 DTO v8 工作树与 0.51.2 反编译源码（`E:/Game/源码/Assembly-CSharp/`） |
| 交付物 | ① 当前国家页右侧「国家史」入口；② 世界级「往昔之国」亡国目录；③ 国家史视图与君王本纪的亡国可达 |
| 关联文档 | 工程规矩见 `AGENTS.md`；当前状态以 `docs/HANDOVER.md` 为准；取舍进 `docs/DECISIONS.md`；编年数据口径见 `docs/reference/CHRONICLE_DATA.md`；原版 UI 逆向见 `docs/reference/ORIGINAL_UI_MODDING_GUIDE.md` |

> 实施状态：阶段 A+B 已落地并通过静态校验（见 `docs/DECISIONS.md` D103）；阶段 C–G 已与 D104 改朝断代同批实施；D105 再把「往昔之国」目录并入原版 `windows/list_kingdoms` 左侧页签。代码/测试/文档全绿，**实机未跑**（见 `docs/DECISIONS.md` D103/D104/D105、`docs/CHECKLIST_INGAME.md` §22/§23）。本节以下仍是调研方案原文；当前状态以 `docs/HANDOVER.md` 为准。

---

## 一、目标与非目标

### 目标

1. **国家史入口（当前国家页）**：在国家窗口右侧新增独立入口，展示当前国家的沿革档案——国名变化、建国、改朝、裂国、城市归属变化、战事/外交摘要、存续状态——并能跳转君王本纪。
2. **往昔之国目录（世界级）**：列出本存档中已终结的国家，按终结年份倒序，支持检索；点选任一条目可直接打开该国国家史与历任君王本纪，不要求该 Kingdom 对象仍存活或被选中。
3. **亡国本纪可达**：现有君王本纪（`ChronicleWindow`）必须能脱离「活王国 + 当前选中」这一前提打开；这是目录可用的前置改造。

### 非目标（首版不做）

- **不改原版全局战争列表**：截图中的战争入口是原版 `list_wars` 全局列表（All/Dead 筛选），不是按国家过滤的战争史。不修改其数据源，也不把它冒充「某国战争史」。
- **逐场战争详情**：首版只展示账本已冻结的国家级战事摘要（胜/败/和、战损）与战事编年文本；逐场 War 对象在亡国后的可查性未验证，作为后续项。
- **历史地图/疆域回放**：当前只有离散的城池转移事件与任期快照，不足以重建任意年份疆域。需要新增周期性城市归属快照，独立评估，不纳入本计划。
- **跨存档历史**：往昔之国只读当前存档的模组账本；不读原版 `DeadKingdom` 的 SQLite 库（受 `Config.disable_db` 开关控制，且不可靠承载模组事实）。
- **不动仍待实机验收的改动**：D79–D101（继承内核、账本事件流、UI 修复）统一待实机验收，本功能不与它们混轮交付，不改动继承决策路径。

---

## 二、调研事实

以下按「已确证（源码可查）/ 待实机验证」分列。反编译证据标注源码相对路径与类型方法。

### 2.1 模组现状

| # | 事实 | 依据 |
|---|---|---|
| M1 | 账本 DTO 为 **v8**，落盘 `cn_lineage_ledger.json`（存档同目录），临时文件原子替换；`Flush` 合并写盘（≥1.5s 间隔）；世界切换由 `Reset / BeginWorldChange / FinishWorldChange` 隔离 | `Code/Debug/LineageLedger.cs`（`LedgerFileDto.version=8`、`Reset`、`BeginWorldChange`） |
| M2 | `KingdomLedger` 按运行时 `kingdomId` 保存 `name`、继位 `records`（上限 400）、法统 `ledgerEvents`（上限 400）；世界级 `clanEvents` 上限 800。超限删最早记录并重编号 | `LineageLedger.cs`：`MAX_RECORDS/MAX_LEDGER_EVENTS/MAX_CLAN_EVENTS`、`Trim` |
| M3 | `KingdomLedger.name` 由 `Get(id, name)` 用**当前名**持续刷新，不保留名称沿革；各任 `realm` 是朝代国号快照，不等同国家名历史 | `LineageLedger.cs` `Get` |
| M4 | `DynastyEnded` 是**改朝**事件；`DynasticSchism` 记「旧国保留首都」+ 自立城清单与新国 ID（分号串 `newKingdoms`）。两者都不是国家终结 | `LineageLedger.RecordSchism`、`LedgerEvent` |
| M5 | v8 已有死亡事实冻结先例：`ReignRecord.deathActorId/deathYear/deathAge/deathCity/deathCause/deathNarrative/posthumousFinalized`，在 Actor 销毁前冻结，缺失给哨兵不猜 | `LineageLedger.cs` ReignRecord 注释；D100 |
| M6 | 改朝事务链：`SuccessionEffects.Install` → `setKing`（事务 id + `CurrentAccessionKind`）→ `PolityStateStore.Write` → 改朝时 `RealmNamer.RenameKingdom` → 皇家氏族策略。改朝写在立君之后 | `Code/Lineage/SuccessionEffects.cs` `Install` |
| M7 | 群雄逐鹿：`PerformSchism` 对非首都城经反射调 `City.makeOwnKingdom`，收集 city_ids 与 new_kingdom_ids，旧国 `RecordSchism`。**新国侧无任何创建/关系记录** | `SuccessionEffects.cs` `PerformSchism` |
| M8 | 国号改名唯一入口是 `RealmNamer.RenameKingdom`（建国与改朝共用）；调用方为 `KingdomNamePatch`（建国）与 `SuccessionEffects.Install`（改朝）。均未记旧名/新名事件 | `Code/Utils/RealmNamer.cs` |
| M9 | 建国：`KingdomFoundingPatch` 挂 `KingdomManager.makeNewCivKingdom` 前置门 + 成功后回调（`after_new_civ_kingdom` 等）；失败/被门禁拦截不产生事实。但**没有结构化的国家创建事件** | `Code/Patches/KingdomFoundingPatch.cs` |
| M10 | 城池转属已有源头钩子：`ChronicleSourcePatch` prefix/postfix `City.joinAnotherKingdom`，取旧/新 Kingdom 后记双方编年；类似源头钩子还有宣战、结盟/散盟、灾异、营建 | `Code/Patches/ChronicleSourcePatch.cs` |
| M11 | 本纪报告 `LineageReport.Build(Kingdom)` 依赖活对象：读 `past_rulers` 补录、按 `hasKing()/king` 判现任、对现任行读 `countCities()/getPopulationPeople()/getWars()` | `Code/Debug/LineageReport.cs` `Build` |
| M12 | 本纪窗口 `ChronicleWindow.Open(Kingdom, anchor)` 对 null 直接返回；`Update()` 在 `SelectedMetas.selected_kingdom != _kingdom` 时**自动关窗**。亡国（对象销毁或取消选中）后无法打开或保持 | `Code/UI/ChronicleWindow.cs` `Open/Update` |
| M13 | 导出器已是 ledger-only：`ChronicleExport.BuildPlainText(long)/BuildMarkdown(long)/TryWrite(long)` 按 kingdomId 取账本排版，不碰 Kingdom 对象——亡国导出的现成底座 | `Code/Debug/ChronicleExport.cs` |
| M14 | 国家页页签注入：`KingdomWindowLedgerPatch` 挂 `KingdomWindow.showStatsRows` 与 `StatsWindow.OnEnable` 两处 postfix；`KingdomLineageTab.Ensure/PlaceTab` 负责页签克隆/复用/摆位，内容刷新依赖 `SelectedMetas.selected_kingdom` | `Code/Patches/KingdomWindowLedgerPatch.cs`、`Code/UI/KingdomLineageTab.cs` |
| M15 | 编年事件挂在各任 `ReignRecord.events`；`kingdom_destroyed` 等国体播报由 `ChronicleFeed.Observe` 归挂当前/最后一任——是**播报观察**，不是国家生命周期源头钩子 | `Code/Debug/ChronicleFeed.cs`、`CHRONICLE_DATA.md` |
| M16 | 架构守门：`LineageLedger.Reset/Load/Save/Flush/BeginWorldChange/FinishWorldChange` 生产调用只允许账本自身与 `GenealogyArchive`；新增国家读写入口须同步 `Tools/scripts/check-lineage-architecture.ps1` 清单 | `Tools/scripts/check-lineage-architecture.ps1` |

### 2.2 原版（0.51.2 反编译）

| # | 事实 | 依据 |
|---|---|---|
| G1 | **国家正式移除点唯一**：`KingdomManager.removeObject(Kingdom)`——先 `logKingdomDestroyed`，再清外交、逐场 `War.removeFromWar`、退盟、`makeSurvivorsToNomads`，最后 `base.removeObject` + `DBInserter.insertData(pKingdom.data, "kingdom")`。移除全程仍持有完整 `Kingdom` 与 `KingdomData`，是冻结国家终局快照的最佳点 | `KingdomManager.cs` `removeObject` |
| G2 | 原版有亡国档案机制：`KingdomManager._dead_kingdoms` 字典与 `db_get(long)` 从 SQLite `KingdomData` 表构造 `DeadKingdom`（`Kingdom` 子类，`getAge()` 按 `created_time→died_time`）；`KingdomData` 有 `died_time` 字段。说明**原版本身承认「亡国仍是可查询实体」** | `KingdomManager.cs` `db_get`、`DeadKingdom.cs`、`KingdomData.cs` |
| G3 | Kingdom ID 来自 `map_stats.getNextId(type_id)` 世界级计数器；`newObject` 复用**对象实例**但 ID 恒为新发。即同一世界存档内 kingdomId 不重号——存档账本字典本身就是稳定命名空间，无需再造全局国家 ID | `SystemManager.cs` `newObject/newObjectFromID` |
| G4 | 移除由 `MetaSystemManager.checkDeadObjects` 统一驱动（`isReadyForRemoval` → `triggerOnRemoveObject` → `removeObject`），非灭国散路径各自调 | `MetaSystemManager.cs` `checkDeadObjects` |
| G5 | 列表窗口体系：`ListWindowLibrary` 定义 `list_wars`（`no_dead_items_locale="empty_past_wars_list"`，即战争列表有「已结束」页签）；`ComponentListBase` 有 All/Favorites/Dead/OnlyAlive 四态过滤；`WarListComponent` 排序含 `sortByEndedTime`。**`KingdomListComponent` 无 Dead 过滤页签**——原版王国列表不展示亡国 | `ListWindowLibrary.cs`、`ComponentListBase.cs`、`WarListComponent.cs`、`KingdomListComponent.cs` |
| G6 | War 元类型：`MetaTypeLibrary` 注册 `get_list=World.world.wars`、`stat_click` 打开 `war` 详情窗；战争窗口展示双方、城市、伤亡。War 对象生命周期（结束后留存多久）未查证 | `MetaTypeLibrary.cs` |
| G7 | 列表窗口按钮经 `PowerButton.open_window_id` → `ScrollWindow.showWindow(id)` 打开（工具栏机制）；`list_wars` 的实际按钮 prefab、位置、尺寸未从 C# 确证，需实机/prefab 解包采样 | `WindowToolbar.cs`、`ORIGINAL_UI_MODDING_GUIDE.md` |

### 2.3 待实机/待查证清单（实施前关闭）

| # | 问题 | 影响 |
|---|---|---|
| V1 | 世界清理/读档时 `KingdomManager.clear()` 是否逐个走 `removeObject` | 终结钩子必须区分「真亡国」与「换图清理」；账本已有 `WorldReady` 门可复用，但需确认时序 |
| V2 | `removeObject` 内 `logKingdomDestroyed` 与 `base.removeObject` 的顺序窗口内，`Kingdom.data` 何时失效 | 决定终局快照 patch 用 prefix 还是 postfix |
| V3 | `list_wars` 按钮的实际入口形态（截图红框位置）、工具栏可否插自己的按钮 | 往昔之国入口的落点与视觉参照 |
| V4 | 群雄逐鹿新建 Kingdom 时 `KingdomFoundingPatch` 的建国回调是否被 `makeOwnKingdom` 路径触发（决定分裂新国是否自动拿到 Founded 事件，还是需要分裂事务显式补） | 阶段 C 的幂等键设计 |
| V5 | 亡国后 `past_rulers`（原版 ≤30 任）能否从 `DeadKingdom`/`db_get` 取回（受 `disable_db` 影响） | 只影响「原版补录」展示，不影响模组账本 |

---

## 三、建议口径（待用户确认）

| # | 议题 | 建议值 | 理由 |
|---|---|---|---|
| D-a | 国家身份 | **同一存档内的 kingdomId 即国家身份**，不另造全局国家 ID | G3：ID 世界级唯一、不重号；账本字典即命名空间。再造一层 ID 只是转抄，多一次映射就多一类错 |
| D-b | 改朝 | **不终结国家**。改朝只产生 `DynastyChanged`（含新国号快照） | 宪法 11.9 本就是「改朝保国」；`DynastyEnded` 是朝代事件，不能当国亡 |
| D-c | 裂国 | **每个新 kingdomId 是独立新国家**，与母国建立 `SplitFrom/SplitOff` 关系边（两侧都记） | 群雄逐鹿/叛乱自立都产生新 ID；关系必须双侧可查，`newKingdoms` 分号串只留兼容不作 UI 唯一源 |
| D-d | 国家终结 | **以 `KingdomManager.removeObject` 正式移除为唯一终结事实**；无王、无城主、播报缺失、名称相同一律不得推定亡国 | G1 唯一移除点；其余信号都可能只是暂时空位 |
| D-e | 复国 | 首版**不合并**：旧国终结后同 ID 不可能复活（ID 不重号）；若同名新国出现，是两个国家，关系记「同名」不记「复国」。`ReignRecord.restored`（同一人二次在位）保持现有语义不动 | 避免「同名=复国」的猜测；复国若要有意义需先证明原版存在同 ID 复活路径（未观察到） |
| D-f | 旧档/未覆盖期 | 账本启用前或事件未采集的时段统一标「**始见 / 部分可考**」：国家档案在首次观测时建立 `firstSeen`，但不把首次观测伪称建国；v8 旧档不补猜创建/终结 | M5 的死亡冻结同一立场：哨兵 + 不猜 |
| D-g | 事实来源 | 国家级结构事实只从**源头钩子**写（建国、改名、改朝事务、分裂事务、城池转属、正式移除）；播报文本只作显示与编年叙述，不解析播报反推结构 | 编年去重键是「年+kind+文本前 8 字」，撑不起身份关系 |
| D-h | 数据保留 | 国家实体、名称沿革、分裂关系、终结事实**不随 400 条流水裁剪**，独立集合 | 关系端点被裁掉等于历史失真 |

---

## 四、数据契约草案（ledger v9）

原则：新增独立顶层集合；`LedgerFileDto.version = 8 → 9`；v8 旧档缺新集合按空表读入，语义不变；不逐版迁移框架，沿用「字段默认值 + 哨兵」兼容模式（与 v7→v8 同法）。

```
LedgerFileDto (v9)
├─ version = 9
├─ nodes / contexts / kingdoms / clanEvents        // 既有，语义不变
└─ countries: List<CountryRecord>                  // 新增：国家档案，不随流水裁剪
└─ countryEvents: List<CountryEvent>               // 新增：国家级事件流水
```

```csharp
// 国家档案：一个存档内 kingdomId 一条。终局后仍保留，可查询。
internal sealed class CountryRecord
{
    public long kingdomId;
    public string firstName;          // 首次记录到的国名（未必是建国名，见 D-f）
    public string lastName;           // 最后记录到的国名
    public List<string> nameHistory;  // 名称沿革（改名事件累积；只增不猜）
    public int firstSeenYear;         // 始见年（旧档=首次观测年，非建国年）
    public int foundedYear;           // 建国年；-1 = 不可考（旧档）
    public bool foundedKnown;
    public int endedYear;             // -1 = 存续中
    public bool endedKnown;
    public string endKind;            // Removed（原版移除）/ 空串=存续；首版只此一值
    // 终局快照（removeObject 时冻结）：末王、城数、人口
    public long lastKingId;
    public string lastKingName;
    public int endCities;
    public int endPopulation;
    public bool endStatsKnown;
}

// 国家级事件：稳定 id + 幂等键，重复投递去重。
internal sealed class CountryEvent
{
    public int id;                    // 全局自增（countries/countryEvents 共用计数器，重启不重置——落盘计数）
    public int year;
    public string kind;               // Founded / Renamed / DynastyChanged / SplitFrom / SplitOff /
                                      // CityLost / CityTaken / Ended / Note(可选：战争/外交摘要锚点)
    public long kingdomId;
    public long relatedKingdomId;     // 分裂/转属对方；无则 -1
    public long cityId;               // 城池事件；无则 -1
    public string cityName;           // 发生时城名快照
    public string oldName;            // 改名事件旧名
    public string newName;            // 改名事件新名 / 事件发生时国名
    public string note;               // 已拼好的短文本（同 ReignEvent 立场：发生时写死）
}
```

要点：

1. **分裂关系双侧落**：母国记 `SplitOff`（relatedKingdomId=子国），子国记 `SplitFrom`（relatedKingdomId=母国）。目录与国家史页由此渲染母子导航，不从播报或 `newKingdoms` 串解析。
2. **幂等键**：`(kingdomId, kind, year, relatedKingdomId, cityId, oldName, newName)` 组合去重；`PerformSchism` 与建国回调可能对同一新国双触发（V4），靠幂等键吸收，不靠调用方自觉。
3. **事件 id 计数器落盘**：`Load` 时取 `countryEvents` 最大 id+1 恢复计数器，避免重开档后 id 重号。
4. **api 面**：`LineageLedger` 新增 `TryGetCountry(long)` / `CountryEvents(long)` / `Countries()`（只读）；写入口仅限账本内部与 P3/P5 事务层同级的采集方法；架构守门脚本同步登记。

---

## 五、分阶段实施计划

依赖链：A → B → C → D → E → F → G。每阶段独立可交付、独立验收；阶段内按「纯逻辑 → 挂接 → UI」顺序。

### 阶段 A：口径冻结与探针确认

- **产物**：第三节口径经用户确认后写入 `docs/DECISIONS.md`（新 D 项）；宪法涉改朝/灭国条文如有出入先修宪法；V1–V5 逐项实机/解包确认并记录结论。
- **验证点**：`removeObject` 时序（V1/V2）可用一个临时日志补丁实机确认后移除，不留探测代码。

### 阶段 B：账本数据层（纯逻辑 + 持久化）

- **改**：`Code/Debug/LineageLedger.cs` 加 `CountryRecord/CountryEvent`、顶层集合、v9、写入口、只读 API、幂等去重、`Trim` 不触及新集合、`Reset/Load` 处理新集合与 id 计数器恢复。
- **测**：`Tools/ledger-sim` 新增 `CountryHistoryCases.cs`（注册进 `Program.cs` 的用例组合模式）：
  - 手写 v8 JSON fixture 缺新集合 → Load → 存为 v9 → 再读；
  - Founded/Renamed/DynastyChanged/SplitFrom+SplitOff/Ended round-trip；
  - 同年同键重复投递只落一条；事件 id 不重号；
  - Kingdom 对象移除后仍可按 id 读国家档案与终结快照；
  - 一次裂国一对多关系两侧完整；改朝不产生 Ended；
  - 400 条继位/法统裁剪后国家档案与关系完整；
  - `BeginWorldChange` 期间写入被拒、新图不带旧世界国家；
  - v7/v1 旧 fixture 继续通过（现有断言不回归）。
- **完成门槛**：`Tools/scripts/run-checks.ps1` 全绿（0 error / 0 warning / 推演与账本 0 失败）。

### 阶段 C：源头钩子采集

- **改**（每处独立小批提交，便于实机定位）：
  - 建国：`KingdomFoundedPatch` 成功回调后写 `Founded`（用实际初始名；V4 确认与分裂路径的触发关系）；
  - 改名：`RealmNamer.RenameKingdom` 写 `Renamed`（唯一入口，天然覆盖建国/改朝两路）；
  - 改朝：`SuccessionEffects.Install` 在既有事务内写 `DynastyChanged`（新国号 = 改朝后名）；
  - 裂国：`PerformSchism`/`RecordSchism` 对每个新国写 `SplitFrom`（子国）+ `SplitOff`（母国）+ 子国 `Founded`；
  - 城池：`ChronicleSourcePatch.after_join_another_kingdom` 补 `CityLost/CityTaken`（新旧国双侧）；
  - 终结：新增 `KingdomManager.removeObject` patch（落点 `Code/Patches/`，独立文件或入 `LineageLedgerPatch` 按职责定）：prefix 取 ID/末王/城数/人口，写 `Ended` + 终局快照；经 `WorldReady` 与 `isCiv()` 门过滤换图清理与野国。
- **约束**：不改变任何继承决策；每处补丁 try/catch 记 `[CN_Chronicle]`/`[CN_Lineage]` 日志（沿用现有惯例）。
- **测**：ledger-sim 对应采集函数的幂等/门禁用例并入阶段 B 用例文件；挂接正确性只能实机验（阶段 G）。

### 阶段 D：ledger-only 报告与导出

- **改**：
  - `LineageReport` 新增 `CountryHistoryReport.Build(long kingdomId)`（或等价只读模型）：国名沿革、存续区间、朝代时间轴（引用既有 `LawfulAccession/DynastyFounded` 任次）、战事/外交/灾异摘要（聚合既有 `ReignRecord.events` 的 kind 统计）、分裂关系、终局快照、可考性标记；
  - `ChronicleExport` 增国家史章节或独立 `BuildCountryHistory(long)`；
  - 现任实时统计（`countCities` 等）只出现在活国路径，亡国路径只用冻结字段。
- **测**：纯输出文本用例进 `Tools/sim`（不引游戏类型）；导出 round-trip 进 ledger-sim。

### 阶段 E：本纪脱离活王国

- **改**：`ChronicleWindow`：
  - 新增 `Open(long kingdomId, Transform anchor)`：持有账本 ID，`LineageReport` 走 ledger-only 路径，标题用档案名/国号；
  - `Update()` 关窗条件分流：活国模式保留「选中变更即关」；历史模式不依赖 `SelectedMetas.selected_kingdom`，仅在切世界（`BeginWorldChange` 可观测处或窗内检查 `LineageLedger.Folder` 变化）时关闭；
  - 现有 `Open(Kingdom, ...)` 调用方（国家页页签）行为不变。
- **测**：`Tools/sim` 补关窗条件纯逻辑用例（若条件被抽成可测函数）；其余实机。

### 阶段 F：两个 UI 入口

> **D105 调整（2026-11-08）**：「往昔之国」目录不再用独立 `UiWindow` 浮层，改为并入原版 `windows/list_kingdoms` 左侧页签（`CountryIndexTab`，复用未启用 `Dead` 槽位），并从传承页移除旧「往昔之国」页脚入口；国史详情仍由 `CountryHistoryWindow` 承载。质量小队修正后，行内是上排国名+状态、下排人口/城/年祚/末王四格；年祚/末王/可考性统一走 `CountryHistoryReport` 轻量口径（建国年不可考显示 N+、部分可考带「· 部分」、末王缺失「失载」）。以下为原调研方案，入口落点与筛选描述以 D105 为准。

- **国家史入口（当前国家页）**：
  - `KingdomWindowLedgerPatch` 现有 `StatsWindow.OnEnable + showStatsRows` 生命周期内注入第二个页签/按钮（与「传承纪略」并列；具体形态实机比对截图位置后定）；
  - 内容页复用 `ClanScrollList` + `ClanPanelUi` 定宽两列行排版（沿 D25/D97 结论：不用 `KeyValueFieldStats`、行内提示用 `UiRowTip` 不挂 EventTrigger）。
- **往昔之国目录**：
  - 新增 `CountryHistoryIndexWindow`（`UiWindow` 壳 + `ClanScrollList`）：行 = 国名、存续区间、末王、终结类型、母子关系图标、「部分可考」标记；按终结年倒序，支持存活/已亡过滤与名称检索；
  - 入口落点以 V3 探针结论定：优先模组国家史页内按钮，其次工具栏独立按钮（**不改原版 `list_wars`**）；
  - 点行 → `ChronicleWindow.Open(kingdomId)` 或国家史视图；母子国条目可跳转。
- **本地化**：`Locales/ch.json`（繁）/ `cz.json`（简）同步，键走静态 `L("cn_...")` 供 `validate-assets.ps1` 捕获；空态/失载/关系称谓文案成对补齐。
- **测**：架构守门 + 资源校验绿；交互（点击、滚动、tooltip、窄屏、Esc、切世界收起）全部实机。

### 阶段 G：全量验证与实机验收

- 静态：`run-checks.ps1` 全绿；报告实际数字，不沿用 HANDOVER 旧数字。
- 实机矩阵（新增独立验收项，追加进 `docs/CHECKLIST_INGAME.md`）：
  1. 新建国 → 国家档案出现 Founded；保存/读档后仍在；
  2. 改朝 → 国家不终结，出现 DynastyChanged 与新国号；
  3. 城市叛乱/被占 → 双侧 CityLost/CityTaken；
  4. 群雄逐鹿 → 母子关系成对、子国有 Founded；
  5. 末城陷落触发 `removeObject` → Ended + 终局快照；原版播报与本纪最后一任不双记；
  6. 无王空位国家 → 不被误判终结；
  7. 往昔之国目录 → 亡国条目打开国家史与逐王本纪；切换选择不关窗；
  8. 当前国家页入口 → 活国国家史正常、现任统计为实时值；
  9. v8 旧存档首次载入 → 首见建档、无伪建国年；二次保存升级 v9；
  10. 换图/新地图 → 旧世界档案不串入；`disable_db` 开关不影响模组目录。

---

## 六、预计触及文件

| 层 | 文件 |
|---|---|
| 账本 | `Code/Debug/LineageLedger.cs`（v9、Country DTO、API） |
| 采集 | `Code/Patches/KingdomFoundingPatch.cs`、`KingdomNamePatch.cs`、`ChronicleSourcePatch.cs`、`KingdomWarPatch.cs`（如需）、新增 removeObject patch；`Code/Lineage/SuccessionEffects.cs`、`Code/Utils/RealmNamer.cs` |
| 报告 | `Code/Debug/LineageReport.cs`、`Code/Debug/ChronicleExport.cs` |
| UI | `Code/UI/ChronicleWindow.cs`、`KingdomLineageTab.cs`、`Code/Patches/KingdomWindowLedgerPatch.cs`、新增国家史视图与目录窗（`Code/UI/`） |
| 测试 | `Tools/ledger-sim/`（新 Cases + Program 注册）、`Tools/sim/` |
| 守门/资源 | `Tools/scripts/check-lineage-architecture.ps1`、`Locales/ch.json`、`Locales/cz.json` |
| 文档 | `docs/DECISIONS.md`（口径）、`docs/HANDOVER.md`（状态）、`docs/CHECKLIST_INGAME.md`（验收项）、必要时 `docs/PATRIARCHAL_CONSTITUTION.md` |

---

## 七、风险与未决项

| 风险 | 处置 |
|---|---|
| `removeObject` 时序/换图清理误判（V1/V2） | 阶段 A 探针先行；终结事件过 `WorldReady` + `isCiv()` 双门 |
| 裂国与建国回调双触发 Founded（V4） | 幂等键吸收；不依赖调用方去重 |
| 旧档无法补史（建国年、亡国前无采集段） | 「始见/部分可考」显式标记，UI 与导出同口径，不伪装完整 |
| 长局档案体积 | CountryEvent 只记结构事实（不含编年长文本）；note 短句；`ReignRecord.events` 已有年度准入上限分担叙述量。上线前按 2000 人口基准实测 JSON 增量 |
| 本纪历史模式与现有关窗逻辑回归 | 阶段 E 分流而非替换；活国路径行为冻结，实机对照 CHECKLIST §21 |
| 与 D79–D101 未验收改动叠加 | 本功能独立分支/独立验收单；不在同批触碰继承规则与输入手势 |
| 工具栏入口形态未确证（V3） | 首版入口放模组自己的国家史页，规避原版按钮 prefab 依赖；工具栏方案留作增强 |

## 八、后续方向（登记，不排期）

- 逐场战争详情（需验证 War 对象亡国后留存与参战方关联）；
- 历史地图回放（需城市归属周期快照，独立立项评估存储与性能）;
- 国家档案完整度分级展示（可考/部分失载/原版补录三档）与国家间关系图导航。
