# 质量小队审查报告：2026-11-21 全库代码质量（优雅/效率/冗余/堆积）

> 记事文档：记录本轮全库审查的完整 findings，不进默认读取路径。修复后请在本文对应条目下追加处置结果（只追加，不改原文）。
> 记录：审查 IDC `work-20261121t074336z-2ef87c4f`（IDC-CHINESENAME-20261121-001，outcome=completed）；落盘 IDC `work-20261121t081632z-867f77a7`（IDC-CHINESENAME-20261121-002）；任务卡 `T-20261121-005`（done）。
> 小队：3 名并行审查员——A 内核与规则层、B UI 层、C 账本/史官/命名引擎 + 全库横切扫描；主判（编排者）汇总并抽查全部 blocker 与死代码抽样。

## 一、范围与方法

- **范围**：`Code/` 全树 218 个 `.cs`、59,838 行。本次是全库质量审查，不是单次 diff 审查；判据按 `code-elegance-review` skill 十条 + AGENTS 代码原则 9 条/不变量/陷阱表。
- **分工**：A=`Code/Lineage|Utils|Constants|Patches`；B=`Code/UI` 全部（含 Kit 19 个文件）；C=`Code/Debug|Traits|` 命名引擎 + 跨目录重复与死代码扫描。
- **方法**：大文件逐行深读（LineageLedger 4925 行、PatriarchalSystem 3353 行、ClanLineageCanvas 2745 行、ReignScore 1891 行、ChronicleExport 1608 行全读），小文件模式扫描；Harmony 补丁全部对照反编译源码（vanilla.py）核过参数绑定与 `__result`；死代码逐个 grep 全 `Code/`+`Tools/` 排除反射豁免（ModClass 反射 IPatch、`[HarmonyPatch]`、AccessTools 字符串、sim 直链、Unity 生命周期名）。
- **性质**：review-only，未改任何代码，未跑构建。

## 二、结论

- **blocker：3；should-fix：22；nit：18；PLAUSIBLE：3**。blocker 全部经主判抽查核实。
- 对「优不优雅 / 高不高效 / 符不符合好代码 / 有没有冗余重复丑陋堆积」的回答：
  - **内核优雅，UI 不优雅**。规则层纯函数、单源、幂等纪律被真实执行；问题集中在 UI 构建代码——三胞胎窗口骨架、90% 双胞胎目录窗、色值大面积逸出 UiPalette。
  - **整体过关，6 处真实效率债**。全库 LINQ 仅 11 处且不在热路径；但出生热路径有 O(全亚种人口) 遍历（S13）、世界全史打开是 O(国数×事件总数) 同步扫描（S16）、账本有条真实泄漏（S15）。
  - **数据与内核符合好代码定义，最大扣分是文档与实现漂移**（4 组，S19–S21 与 S1 的注释部分）。
  - **有堆积**：死代码 15 处、重复真相 9 组、编辑残留若干。
- **骨架是好的**：纯逻辑零游戏类型引用（`LineageRuleCore`/`KinshipCore`/`MarriageRuleCore`/`KinIndex`/`GenealogyRepository`/`VacancyPartitionPlanner`/`RebellionPlanner` 核实）；裸数据键 0 例（218 处引用全走 `DataS`）；账本落账幂等、DTO v20 迁移幂等，无契约违背；Harmony 纪律全部核过（唯一例外 `takeover_execute` 跳原方法不填 `__result` 安全——原方法恒返回 `BehResult.Continue`=0，default 相同）。

## 三、Blocker（3 条，均经主判抽查核实）

### B1 `Code/Patches/ClanFoundingPatch.cs:368` — `LoadClan` 不判 null 直接解引用

`World.world.clans.get(id)` 对已销毁氏族返回 null，这里直接 `clan.isRekt()`；对照 `KinUtils.cs:364` 同名私有方法有 `clan != null &&` 防护，本文件副本没有。
失败场景：成年无族者的 `origin_clan`（或 `branch_clan`，:315/:317）指向已被原版 `ClanManager.removeObject` 销毁并从字典移除的氏族 → NRE。两条后果：① `on_update_age`（:209-221）每年吞一次异常并打日志，该人每年重撞，永远无法归宗/立族；② `before_new_clan`（:103-108）catch 后 `__result = null; return false`，把一次合法建族（含合法太祖立根族）整笔取消。
修法：本文件副本补 null 判，或删副本转调 `KinUtils.LoadClan`；推演补「origin_clan 指向已销毁族 → 归宗/立族仍按保守分支执行、无异常」用例。

### B2 `Code/UI/ClanLineageCanvas.cs:2612` — 世系大图卡片吞拖动与滚轮（Q48 同构，只修了 KinWindow 一处）

卡片命中层挂 `TipButton`（未禁用，hoverAction 已设）→ 原版 `ButtonExtensions.OnHover` 在 Start 时给它无条件 AddComponent\<EventTrigger\>（反编译已核）→ EventTrigger 实现全部拖拽/滚轮接口，UGUI 命中它就不再向上冒泡 → 画布的 `OnDrag`(:1594)/`OnScroll`(:1613) 收不到事件。`KinPanRelay` 全仓只有 `KinWindow.cs:634` 一处调用；画布 ：2566 只禁用了头像上的 TipButton，hit 层这个开着。
失败场景：世系图放大到可读档（zoom ≥ 0.65 卡片实例化）后，从卡片正中起手拖不动、滚轮缩不动；空白间隙正常——呈「忽好忽坏」。缩略态不受影响。
修法：照 KinWindow 同法在节点创建处给 `node._hit` 挂转发组件（转发目标即画布），或改 UiRowTip 式纯指针接口去掉 EventTrigger。**待实机复现**：进游戏放大世系图，从卡片正中按住拖动、悬停卡片滚轮缩放，对照空白处。

### B3 `Code/UI/KingdomLineageTab.cs:587-613` — 页脚与 toast 硬编码简体中文，绕过 Locales

「本纪」「国史」「整屏卷轴 · 逐年编年」「导出失败，详见日志」「已导出：」全是裸简体串；同语义键 `cn_chronicle_export_failed`/`cn_chronicle_export_done` 在两个 Locales 都已存在且被 `ChronicleWindow.cs:358-362` 正确使用；页脚键 `cn_kingdom_lineage_chronicle`/`cn_kingdom_lineage_country`/`..._hint` 也现成（`KingdomLineageWindow.cs:157-163` 在用）。`KingdomLineageWindow.cs:279-283`、`ModGuideEntry.cs:122-140` 同类。
失败场景：繁体（ch.json）玩家看到简体 toast。
修法：改走既有键，不新增键。

## 四、Should-fix（22 条）

严重度定义：should-fix = 维护债 / 性能 / 重复真相。

### 4.1 死代码（15 处，全部零调用核实、反射豁免面已排除）

| # | 位置 | 内容 |
|---|---|---|
| S1 | `Code/Utils/KinUtils.cs:159,386,400,473` | 4 个死方法：`ResolveLineParent`/`GetGenerationFromFounder`/`IsDescendantOf`/`GetSons`。且 `ResolveLineParent` 的注释与 AGENTS §五.8 仍把它当现行规则入口，实际族属收口已迁 `PatriarchalContextResolver.ResolveForBirth/TryResolveExisting`；`GetGenerationFromFounder` 还在用已判不可靠的 `Actor.data.generation` |
| S2 | `Code/Debug/`（9 个成员） | `LineageLedger.ExportFolder`(:4909)（被 ExportCenter 落点规则取代）；`ReignsOf`(:3039)（被 `ReignRecordsOf` :3158 取代）；`CollectLordshipCities`(:3779)；`ReignTitling.EndWords`(:137)（注释声称「用例据此断言」但 ledger-sim 并没有用例调它）；`ReignTitling.Temple` 两参重载×2(:259,:264)；`ReignScore.Pick` 两份(:1213,:1218)；`ChronicleExport.SafeFilePart`(:195)（第三份文件名消毒器，这份已死）；`ChronicleEvents.IsDuplicate` public 版(:286) |
| S3 | `Code/UI/Kit/UiWindow.cs:366` | `IsTopmost()` 零调用（`Topmost()` 已是判定入口） |

### 4.2 重复真相 / 单源逸出（9 组）

| # | 内容 | 失败场景 |
|---|---|---|
| S4 | 色值逸出 UiPalette：非 Kit 文件 `new Color` 84 处。实锤——藕荷 `(0.87,0.62,0.70)` 三处各写各的（ClanLineageCanvas:174/2653/2711）；天青 `(0.55,0.73,0.86)` 四处（含 Kit/ClanTierColor.cs:25）；表头金线 `(1,0.84,0.42,0.45)` 三处；ColorBlock 手写 5 处，其中 `ClanTreeWindow.MakePin:591-595` 手写的值恰是 `UiPalette.IconTint()` 却不调它 | 改一次语义色翻多个文件，漏改即分叉 |
| S5 | 三扇阅读窗骨架逐字三胞胎（ClanHistoryWindow/KingdomLineageWindow/CountryHistoryWindow 的 `Tool()`/`PlaceTools()`/`Find<T>()`）+ 三份私有 `L()` 绕过 `UiKit.Localize` 的挡空 key 防御，与 `UiKit.cs:233-236` 注释宣称的收口状态不符 | 改工具条排布要改三处漏两处；空 key 防御被绕过 |
| S6 | 中文行首禁则算法 33 行逐字两份（`ChronicleWindow.cs:253-285` 与 `CountryHistoryWindow.cs:325-357`，连同 PlaceParagraph） | 禁则表改一处忘一处，两扇阅读窗断行行为分叉 |
| S7 | ClanIndexWindow 与 CountryIndexWindow 约 90% 双胞胎（Build/Layout/BuildSortRows/RowLabel/Metrics/AddHeader/AddRow/Metric/AddEmpty/AddFooter/NewRow/Place/L 全套） | 两扇目录窗的人肉同步靠文件头各自复制的同一段 0 顶点陷阱注释维持 |
| S8 | 双指捏合三份实现：`ClanLineageCanvas.cs:1672-1720` 与 `KinPanInput.cs:112-169` 近逐行；**`ClanTreeWindow.cs:842-880` 是行为不一致版**（不检查触点在视口内起手，`GetTouch(0)/GetTouch(1)` 任意两指都缩放）。PanZoomMath 只抽了缩放几何，捏合状态机仍是三份 | 大宗小宗窗两指落在窗外/工具条上也触发缩放与平移 |
| S9 | `ReignRecord.endKind` 词汇表散落 6 文件：写侧裸字符串 4 处（LineageLedger:2234/:4091/:3894、LineageLedgerPatch:77）、读侧谓词 `== "CountryEnded" || == "DynastyFall"` 复制 4 遍（ReignTitling:354、ReignScore:724、LineageLedger:3361/:3394）、`!= "Death"` 散 5 处；`CountryEndKind.Removed = "Removed"`(:569) 与 `"CountryEnded"` 是两套字符串表达「国除」 | 新增一种终局类别漏改任一处，该类君主的谥等、庙号门与国史终局词静默分叉 |
| S10 | `ReignTitling.UsedEras/UsedTemples/UsedPosthumous` 三方法体逐字三胞胎(:145-205) | 修朝界过滤漏一处即「年号按朝取、庙号按全表取」重号事故 |
| S11 | `ReignScore` 谱字四套平行手工表：`FamilyOfWord` switch(:602-633)、恶谥硬编码串(:1756-1761)、`LowNoEvidence`(:1530)、`CalamityWords`(:1520)/`FaultHeads`(:1764)。**已经实际分叉**：惑/荡/僭/墨/苛/专/轻/褊/亢/干/虚/野/闻 13 字是 FamilyDark 却都不在 `IsBadForTemple` | 再补一个恶字只进字库时，进恶字路线计分但不进功过合谥判定，判据静默不一致 |
| S12 | 「按 kingdomId 取参战记录」谓词 `participants.Find(item => item.kingdomId == X)` 复制 7 处（ChronicleExport:484/527/578/608/628、CountryHistoryReport:335、LineageLedger:4569/:4588），null 防护写法不一（Load 时 `NormalizeWar` 只保证列表非 null 不保证元素非 null）；文件名消毒器 3 份（ExportCenter.SafeName / LineageReport.SafeName / 已死的 SafeFilePart） | participants 带 null 元素时三处不带防护的会 NRE |

### 4.3 热路径效率（6 处真实债）

| # | 位置 | 代价 |
|---|---|---|
| S13 | `Code/Utils/KinUtils.cs:442` `GetBirthOrder` | 每次出生遍历整个亚种人口逐人查父母（人口 5000+ 一年上千次出生 = 数百万次字典读写，落在 `PatriarchyPatch` 出生热路径）；`KinIndex` 已有父→子邻接索引可 O(子女数) 取得 |
| S14 | `Code/Utils/MarriageRuleCore.cs:106,132-159` `IsAncestor` | 每对候选恋人两次无缓存全祖先 BFS；文件内 P0-5 注释自证 `canFallInLoveWith` 是高频人口级路径；`UpOf` 已按人缓存，直系判定反而裸奔 |
| S15 | `Code/Debug/ChronicleEvents.cs:40,68-71` | `_yearCounts` 以 `ReignRecord` 为强引用键，账本 `Trim`(:4677) 裁掉的任期永不清除，只有 `ResetWorldState`(:262) 才清 → 长局进程内泄漏，被裁记录不能 GC |
| S16 | `Code/Debug/WorldChronicle.cs:107-124` | 打开世界全史 = 逐国调 `CountryEvents`，而它每次线性扫全量 `_countryEvents`（LineageLedger:2652-2662）→ O(国数×事件总数) 同步路径，几千国几万事件明显卡顿 |
| S17 | `Code/UI/ChronicleWindow.cs:696-703,409,253-285` | 本纪展开/折叠一卷 → `Render(false)` 全销毁重建整窗数千 GameObject + 每段标点重排反复 `TextGenerator.Populate`；YearlyPerfDump 只包了 Render 总时长，掩盖单次点击构成 |
| S18 | `Code/UI/ClanTreeWindow.cs:291,336-348` | 点击换焦点全销毁重建全部卡片（每张约 10 个 GameObject）无对象池；世系画布 ：1988-2002 已有池先例 |

### 4.4 文档与实现漂移（4 组）

| # | 内容 |
|---|---|
| S19 | **AGENTS §五.4 不变量已与实现脱节**：写的还是「两边都走 `LineageRuleCore`」，实际生产两统走 `SuccessionKernel.CompareHouseCore`(:413)，`LineageRuleCore.PickId` 已 `[Obsolete("生产路径禁止调用")]` 只剩 Tools/sim 直链。新会话按 AGENTS 改继承档位会改在无人调用的文件里，规则改动静默失效。修法：AGENTS §五.4 改写为「两统共用 SuccessionKernel.CompareHouseCore，用途差异在档位与后补键」 |
| S20 | `ClanTreeWindow` 未迁 UiWindow 壳（:147-264 手写遮罩/框/标题/关闭 + 标题 15、卡片 12/10/9/8 裸字号自成一套尺度），但 `UiWindow.cs:12` 注释声称「世系图、大宗小宗、人物家谱、本纪四扇窗共用这一套」 |
| S21 | 孤儿 `/// <summary>` 5 处（doc 描述的是下一个方法）：LineageLedger:1911（挂在 CapturePersonal，实为 CaptureBeforeDestroy :1933 的文档）、:3057-3063（挂在 ReignFactCount，实为 CountClanFacts :3088）、:4741（挂在 SafeCityCount，实为 SafeCapital :4830 旧稿）；ReignScore:815-819（挂在 PeakNote，实为 ApplyUnderlying :830）、:1743（挂在 Prefixes，实为 HasWord :1750） |
| — | S1 的注释失真部分（AGENTS §五.8 指向死方法）并入 S1 |

### 4.5 行为边界（1 条）

**[S22] Esc 双边界同帧关两层**：`ClanHistoryWindow` 点「大宗小宗」打开全屏 `ClanTreeWindow`（OpenTree :241-245 不关自身，两层真实叠加），按 Esc 一次：UiWindow 系由 `UiInfrastructurePatch.cs:21` → TryCloseTopmost 关掉下层宽窗，同帧 `ClanTreeWindow.cs:833-837` 的独立轮询也命中 Esc 关掉全屏窗——一次按键掉两层，玩家预期只关最上层。修法：打开 ClanTreeWindow 的入口改「先开后关」（仓内先例 `ClanTreeWindow.OpenClanPage:809`、`KinWindow.OpenLineage:698`）。

## 五、Nit（18 条）

**内核**：
- N1 `PatriarchalSystem.cs:588,1732` 档位名 `TierName = "入继"` 中文与 "PrimaryChild"/"Lord"/"Sage"/"Nephew" 英文代号混排进日志与账本描述。
- N2 `PatriarchalSystem.cs:907-956` `HeirPreviews` 已灭王国（removeObject/征服）条目含死 Actor 引用滞留到换图，长局缓慢增长。
- N3 `ClanLineagePatch.cs:115-116 与 166-167` 同一次建族 `LegalDescendants(始祖, descent, 3)` 完整算两遍，两处结果一致性全靠同参调用。
- N4 `LineageYearlyPatch.cs:70-71` `using (YearlyPerfDump.Sub(...))` 缩进错行，易误读作用域。

**UI**：
- N5 `ClanLineageCanvas.cs:206` `ClanLineageCanvas.L` 被 ClanHistoryTab、ClanChiefTable、ClanIndexData、KingdomLineageTab 等 8+ 文件跨类调用，应改 `UiKit.Localize` 后删转发。
- N6 `KinPanInput.cs:174`、`ClanLineageCanvas.cs:1572` 每帧 `GetComponentInParent<Canvas>`，桌面端无触屏也跑。
- N7 `ClanLineageCanvas.cs:1215-1217` PrepareSpouses→PartnersOf 把 RebuildAllChildren(:1153) 已排序的子女表再 copy+sort 一遍。
- N8 `LineageIdentity.cs:156` 繁体 fallback `"{0} 領主"` 混进全简体兜底。
- N9 `ClanLineageCanvas.cs:1884` 悬停换人 `new HashSet<long>()` 不复用（应 `_chain.Clear()`）。
- N10 `CountryIndexTab.ApplyIcon:176-203` 与 `LineageTabKit.ApplyIcon:210-245` 两份重复实现，仅差一个 `SetActive(true)`。

**账本/命名**：
- N11 `LineageLedger.cs:2980` 死三元 `current ? item.endedYear : item.endedYear`（改了一半的编辑残留）。
- N12 `ReignScore.cs:1075` `m.books = books;` 与 :1043 重复赋值。
- N13 `CN_NameTemplate.cs:88-95` `$$` 参数原子把 `GetFilledTemplate` 调两次（先判空再取值）——**每个出生都走**的路径双份 string.Format。
- N14 去位句随机种子口径不一致：`LineageReport.cs:620-621` 用 `StableSeed(0L, toId, reignEndYear, endKind)`，`ChronicleExport.cs:709-710` 用 `StableSeed(kingdomId, toId, endYear, endKind)`——同一场去位本纪与国史随机到不同副笔。
- N15 `CountryHistoryReport.cs:210+225, 227+228` 同一次 Build 里 `PolitiesOf` 调两次（每次 O(朝×任) 新建列表）、`CurrentFoundedYear` 调两次。
- N16 `LineageReport.cs:687` `SeqText` 的 `pScope` 参数已废弃（注释写明一律朝内任次），调用方仍传。
- N17 自适应写盘公式两份逐字重复（`LineageLedger.cs:942-948,1520-1527` 与 `ClanChiefArchive.cs:63-65,321-328`，D161 同一套 cost×20、1.5–30 秒）。
- N18 `ReignTitling.cs:499,537-539` + `DynastyEpochs.cs:106-113` 庙号判定每次全量重建朝表+线性扫全 Wars；`Grant`(:680-690) 对朝内每条空庙号记录各走一遍整套链。

## 六、PLAUSIBLE（3 条，需取证后才定级）

- **P1** `PatriarchalSystem.cs:697-699` 断统分地「先重置 `king_vacant_since` 再返回 Schism 决策、Commit 落地」。若 `PerformPartition` 途中抛异常，计时已重置、分地作废，下一轮要再等满 10 年而不是来年重试。**待取证**：`PerformPartition` 内各调用（RecordCountrySplit/RecordSchism/logFracturedKingdom）是否有异常出口。
- **P2** `LineageLedger.cs:4207-4214` `RecordAccession`：国名为空且 `is_reform && previous != null` 时 `dynasty` 可能为 null 后 `dynasty.realm` 解引用。**待取证**：挂接时刻 `Kingdom.name` 是否可能为空。
- **P3** `CN_NameTemplate.GetParametersToFill()`(:53) 与 `WordLibraryManager.SubmitForPatch()`(:80) public 零调用，但文档写成外部约定入口。**待取证**：是否存在仓外消费方（模组说明/其他模组）；确认没有后与死代码一并删。

## 七、承接

全部 findings 的审查承接 = 任务卡 `T-20261121-005` + 记录 `work-20261121t074336z-2ef87c4f`（closed）。**修复未启动**（不在审查授权内），按性价比分五批，逐批待用户点名后另立卡：

1. **批次①（三个 blocker 定点修，各 T1 单文件）**：B1 最优先（真 bug，吞合法建族）；B2 待实机复现确认后修；B3 半小时级（改走既有键）。
2. **批次②（清理卡，一次收口）**：死代码 15 处（S1/S2/S3）+ 孤儿注释 5 处（S21）+ N4/N8/N11/N12/N16 编辑残留 + N7/N9 小分配。
3. **批次③（文档订正，需用户裁决）**：S19 改 AGENTS 权威文档需先点头；S20 注释随批次②顺带。
4. **批次④（效率专项）**：S13/S14/S15/S16 四条均有明确修法与用例要求（S13 改走 KinIndex 邻接、S14 缓存可达祖先集、S15 任期终结时移除条目、S16 单遍扫描或账本索引）。
5. **批次⑤（UI 重复收口，最大工程）**：S4-S7、S10-S12 抽层，建议分期——先 S5/S6 小件，再 S7 大合并，色板（S4）与捏合状态机（S8）单独走。

## 八、覆盖与限制

- **逐行深读**：Kit 全部 19 文件；ClanLineageCanvas（含内嵌类）、ClanTreeWindow、ClanHistoryTab、ChronicleWindow、KinWindow、ClanChiefTable、KingdomLineageTab/Table/Window、ClanHistoryWindow、CountryHistoryWindow、ClanIndexWindow、CountryIndexWindow、LineageLedger（分 7 段全读）、ReignScore、ChronicleExport、ReignTitling、TitlingAxes、WorldChronicle、ChronicleEvents/Feed/Yearly、LineageReport、CountryHistoryReport、ExportCenter、DurableJsonFile、ClanChiefArchive、PatriarchalSystem（全 3353 行）、SuccessionEffects/Kernel、KinIndex、VacancyPartitionPlanner、KinshipCore、KinUtils、MarriageRuleCore、DataS、LineageRules、CN_NameTemplate、ParameterGetters、WordLibraryManager、ModClass 及全部 Harmony 补丁。
- **模式扫描未逐行**：其余小文件（文本/称号/布局类、Name 系小补丁、ClanTreeModel/RadialLayout 等）；扫描项含 LINQ 分布（Lineage/Utils 仅 11 处不在热路径）、裸数据键（0 例）、`if(特殊ID)`（四族名单属规则本体非特判）。
- **反编译核对**：TipButton.Start/ButtonExtensions.OnHover、KingdomBehCheckKing.execute、Kingdom.setKing、Actor.die/canFallInLoveWith/updateAge/setClan、ClanManager.newClan/removeObject、Culture.recalcBaseStats 等。
- **明确不报（核实为有意决策）**：`LineageRuleCore` 4 个 `[Obsolete]` 方法仅 sim 调用；`PatriarchalConstitution` 与 `SuccessionKernel` 双引擎并存是 `SUCCESSION_KERNEL_TAKEOVER` 对照实现（LineageRules.cs:174-177 已声明发布配置不可达）；`ModClass.Reload` 不重跑 `Initialize()`。
- **限制**：纯静态审查，未跑构建（无代码改动，不构成 run-checks 理由）；UGUI 事件链（B2）与性能量化（S13/S16/S17/S18）最终以实机为准；PLAUSIBLE 3 项需先取证定级。
