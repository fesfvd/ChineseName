# 近期改动质量审查（2026-11-11）

## 一、审查范围与基线

审查对象：工作区未提交改动。`git status` 记录 89 个已跟踪文件修改、约 40 个新增代码文件，`git diff --stat` 合计 10169 增 / 7312 删。基线为最后一次提交 `c5e9d2c`。

按风险排序，实际逐行看过：

| 模块 | 文件 | 规模 |
| --- | --- | --- |
| 继承内核 | `Code/Lineage/SuccessionEffects.cs`、`SuccessionKernel.cs`、`PatriarchalSystem.cs`、`RebellionPlanner.cs`（新增） | ±500 |
| 账本 | `Code/Debug/LineageLedger.cs`、`ReignTag.cs`（新增）、`TraitMask.cs`（新增） | ±600 |
| 谥法 | `Code/Debug/ReignScore.cs`、`ReignTitling.cs` | ±580 |
| 挂接 | `Code/Patches/PersonalChroniclePatch.cs`（新增）、`KingDeathPatch.cs`、`KingdomWarPatch.cs` | ±150 |
| UI | `CountryIndexWindow`、`ClanHistoryWindow`、`KingdomLineageWindow`、`CountryIndexData`、`ClanChiefTable`、`KingdomLineageTable`（均新增） | 约 2200 |
| 工具 | `Tools/sim`、`Tools/ledger-sim` 链接清单与替身边界 | — |

原版行为核对使用 `Tools/scripts/vanilla.py` 与反编译源码 `E:/Game/源码/Assembly-CSharp/`。

## 二、门禁结果

2026-11-11 00:04 全量 `run-checks.ps1`：

- `build`：0 error / 0 warning
- `succession-sim`：通过 1166 / 失败 0
- `ledger-sim`：173 用例 / 3742 断言 / 0 失败
- `assets`：词库 563、模板 42、生成器 604、双语 OK
- `architecture`：0 违例
- `vanilla-contract`：87 处一致
- 汇总：`all checks passed`

编译门禁、推演门禁、资源门禁都过。下面是不进门禁、需要人读才能发现的问题。

## 三、问题清单

### 1. 分国事件的「前任」被写成新君（中）

位置：`Code/Lineage/SuccessionEffects.cs:171`、`:174`、`:330`、`:376`。

现象：`Install()` 用 `term = actor_id`（新君 id）调用 `CheckAccessionRebellion`，该值一路作为 `previous` 传进 `ExecuteRebellion`，最后落到 `LineageLedger.RecordSchism(old, previous, ...)`。`RecordSchism` 的第二个参数名为 `pPreviousId`，写入 `LedgerEvent.fromId`。

另一条路径 `PerformSchism`（`:277`）传的是 `pRequest.PreviousId`，语义正确。两条路径因此不一致。

影响：幼主时期与异姓改朝引发的分国事件，账本里「前任」记成新君自己。`LineageReport.cs:784` 的导出格式是 `fromId → toId`，国史与审计会显示错误人物。游戏机制不受影响。

建议：`CheckAccessionRebellion` 增加 `long pPreviousId` 形参，`Install()` 传 `pRequest != null ? pRequest.PreviousId : -1L`；`term` 只留给 `RebellionPlanner.Gate`。

### 2. 摄理类型用裸字符串跨文件传递（中）

位置：写 `Code/Lineage/SuccessionEffects.cs:198`（`"Mother"`）、`:210`（`"ClanElder"`）、`:216`（`"RecordedCounsel"`）；读 `Code/Lineage/RebellionPlanner.cs:76`。

现象：写入方与判定方各写一份字面量，没有常量也没有枚举。`ShouldRise` 只认 `Mother` / `ClanElder`，改写任一处拼法，幼主时期叛乱立即静默失效，编译与推演都不会报错。

建议：`DataS` 旁新增 `RegentKinds` 常量类，或改成 `RegentKind` 枚举写入 `LineageLedger`；`ShouldRise` 收枚举而不是字符串。

### 3. 分国执行期直接索引快照城（中）

位置：`Code/Lineage/SuccessionEffects.cs:347`，`City city = cities[seed];`。

现象：`cities` 由执行时的 `old.getCities()` 现建，`plan.Seeds` 来自更早的 `CaptureCities` 快照。两者之间隔着 `ApplyRegentRecord`、`InstallKing`、`RenameKingdom`、`ApplyRoyalClanPolicy`、`RefreshRoyalClanAfterCommit`。任一环节灭城或移城，字典里就没有该 id，直接索引抛 `KeyNotFoundException`，异常从继承事务里冒出去。

建议：`cities.TryGetValue(seed, out city)`，取不到就 `continue`，与后面 `city.kingdom != old` 的跳过逻辑保持一致。

### 4. plot 的标签表与文本表要同步维护（低）

位置：`Code/Debug/ReignTag.cs:45` `FromPlot`，`Code/Patches/PersonalChroniclePatch.cs:117` `PlotText`。

现象：两张 switch 覆盖同一批 plot id。`FromPlot` 返回非 0 后，`after_finish_plot` 才继续取文本；`PlotText` 落到 `default` 返回空串，事件就静默丢弃，账本里连一条空记录都没有。原版新增 plot 或改名时，漏改一处不会报错。

建议：合并成一张 `id → (tag, textFactory)` 表；至少在 `TitlingEvidenceCases` 加一条断言：两表键集相等。

### 5. 五扇阅读窗的尺寸常量各写一份（低）

位置：`CountryHistoryWindow.cs:21`、`ClanHistoryWindow.cs:18`、`KingdomLineageWindow.cs:19`、`CountryIndexWindow.cs:24`、`KinWindow.cs:29`，均为 `DesignWidth = 1000`、`DesignHeight = 880`、`PageInset = 28`、`ToolHeight = 32`。

现象：同一组数值复制五遍。改一次版式要改五处，漏一处就出现「家谱比国史小」这类问题——本轮用户报的正是这个。

建议：抽 `ReaderWindowSpec`（或放进 `UiWindow` 常量区）。本轮只合并了 `ReaderWidth`，常量未动。

### 6. 取本国邻城前调用了原版重算（低）

位置：`Code/Lineage/SuccessionEffects.cs` `CaptureCities` 内 `city.recalculateNeighbourCities()`。

现象：反编译源码 `City.cs:1074` 显示该方法是清空 `neighbours_cities`、`neighbours_cities_kingdom`、`neighbours_kingdoms` 后按 `neighbour_zones` 重建。我们只用到「本国邻城」，原版已经维护了 `neighbours_cities_kingdom`。每次王位更替对所有城做一次清空重建，属多余写操作，也会扰动原版这三份缓存。

建议：直接用 `city.neighbours_cities_kingdom`；若确有刷新需求（城市刚易主），在注释里写明原因。

### 7. 无首都时裂国静默返回（低）

位置：`Code/Lineage/SuccessionEffects.cs:277` `PerformSchism`。

现象：旧实现有 `!hasCapital()` 时打 `LogWarning`；现在 `CaptureCities` 返回空表、`Build` 返回空计划、`ExecuteRebellion` 直接 return，日志里没有任何痕迹。

建议：`ExecuteRebellion` 在 `plan.Seeds.Count == 0` 且原因为 `Extinction` 时补一条 Log，说明「无首都/无可立城」。

### 8. 谥号重算的注释与调用路径不符（低）

位置：`Code/Debug/LineageLedger.cs:2076`。

现象：注释写「v13 → v14：旧档不做字段迁移，但旧谥号/庙号按新规则重算一遍」，实际 `RecomputeAllTitles` 只被 `Tools/ledger-sim/TextDump.cs:47` 与 `TitleAudit.cs:34` 调用，生产加载路径不调。旧档载入后仍是当时的定名结果。

建议：注释改为「只在 dump/audit 工具里按当前规则重算，生产加载不重算」，与 D125「旧档不迁移」的结论对齐。

## 四、已修（T-20261111-001，D127）

八条全部处理，代码改动见 `docs/DECISIONS.md` D127。

| # | 问题 | 处理 |
| --- | --- | --- |
| 1 | 分国事件前任写成新君 | `CheckAccessionRebellion` 增 `previousId`，由 `pRequest.PreviousId` 传入；`term` 只做「一次门」键 |
| 2 | 摄理类型裸字符串 | 新增 `Code/Constants/RegentKinds.cs`，写读两侧同源；`Tools/sim` 加「常量与存档字面量一致」断言 |
| 3 | 分国执行期直索引快照城 | `cities` / `facts` 改 `TryGetValue` + 跳过 |
| 4 | 标签表与文本表要同步 | 新增 `Code/Debug/PlotCatalog.cs` 合成单表；`ReignTag.FromPlot` 与 `PersonalChroniclePatch.PlotText` 删除 |
| 5 | 五窗尺寸常量各写一份 | 常量上提到 `UiWindow.ReaderDesignWidth/Height`、`ReaderInset`、`ReaderToolHeight`，五窗引用 |
| 6 | 取邻城前调用原版重算 | **核实后保留**，理由见下；补注释说明为何不能读缓存 |
| 7 | 无首都裂国静默返回 | 绝嗣且无种子时补日志 |
| 8 | 谥号重算注释不符 | 注释改为「只给 dump/audit 工具，生产加载不重算」 |

第 6 条复核：反编译显示 `neighbours_cities_kingdom` 只在 `City.updateCityStatus`（`City.cs:815`）与占领路径（`City.cs:2166`）刷新，`joinAnotherKingdom` 的归属变化不保证即时。读缓存会按旧国算邻城，因此保留重算调用，只补理由注释——审查初判「多余写操作」不成立。

另：`ReaderWidth` 曾是四份实现（`UiWindow` 公共 + 氏谱 / 传承核查 / 往昔之国各一份私有副本）。现已统一到 `UiWindow.ReaderWidth(anchor, maxDesignWidth)`，三处私有方法删除。

改动文件：`Code/Lineage/SuccessionEffects.cs`、`Code/Lineage/RebellionPlanner.cs`、`Code/Constants/RegentKinds.cs`（新）、`Code/Debug/PlotCatalog.cs`（新）、`Code/Debug/ReignTag.cs`、`Code/Patches/PersonalChroniclePatch.cs`、`Code/Debug/LineageLedger.cs`、`Code/UI/Kit/UiWindow.cs` 与五扇阅读窗、`Tools/sim/{SuccessionSim.csproj,RebellionPlannerSim.cs}`。

## 五、核对过、没有问题的点

- **`PersonalChroniclePatch` 的挂接频率**：`BehChangeKingdomLanguage/Culture/Religion.execute` 由决策 `king_change_kingdom_language` 等触发，原版 `DecisionsLibrary.cs:963` 的 `action_check_launch` 要求「国王语言 ≠ 国语言」，改完条件即不成立，另有 10 年冷却。不会每 tick 重复记「王改国音」。
- **纯逻辑边界**：`Tools/sim` 链接的是源码本体（`SuccessionKernel`、`RebellionPlanner`、`ChronicleText` 等），工程内无 `UnityEngine` 引用；`Tools/ledger-sim` 的 Unity 替身只提供 `Debug`，游戏对象替身（`City`/`Kingdom`/`War`）不含被测逻辑。
- **账本版本契约**：v9 至 v14 的迁移分支都在 `MigrateReigns` / legacy 承接字段里，`FILE_VERSION` 与注释一致；v14 新增字段为 `int`，缺字段按 0 读入，不会把旧档误判成「无内乱/无灾异」。
- **位标记设计**：`ReignTag` / `TraitMask` 用 int 位标记，死亡时一次遍历统计，`ReignScore.Evaluate` 只在 `ReignTitling.Posthumous` 里调用一次，没有每帧解析中文。
- **`RebellionPlanner` 确定性**：种子按兵力降序、同兵力按 id 升序；BFS 同距离不覆盖先到者，`Gate` 用 `"1|国|任|因"` 做版本化键。重开存档重算得到同一张归属表。

## 六、未覆盖范围

- 未逐行审：`Code/Debug/LineageReport.cs`（+983/−958）、`Code/Utils/ChronicleText.cs`（+602/−556）、`ExportTables.cs`、`ChronicleExport.cs`、`Tools/scripts/*.ps1`、`docs/` 与词库改动。
- 未实机验证：本报告只证明静态门禁与代码行为一致，UI 观感、长档性能、旧档载入表现均待 `docs/CHECKLIST_INGAME.md` 验收。
- 审查期间工作区有并发编辑（`PatriarchalSystem.cs` 在 23:38 被另一路修改，导致一次编译失败）。本报告基于 00:04 的树，此时门禁全绿。
