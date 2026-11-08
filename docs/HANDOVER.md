# 交接文档

接手入口。先看完本文，再按第三节决定读哪份细节文档。
`AGENTS.md` 管「改代码要守什么规矩」，本文管「现在是什么状态、东西在哪、哪里还没做完」。

---

## 一、当前状态（2026-11-07）

| 项 | 值 |
|---|---|
| 游戏 / 加载器 | WorldBox 0.51.2；NeoModLoader 1.2.1.1（BepInEx + Harmony） |
| 模组形态 | 无预编译 DLL；NML 运行时编译模组目录全部 `.cs`（含 `Tools/`，本地工具须条件编译隔离） |
| 模组名 / 署名 | **中文名宗法制**（原「全文明种族版中文名(风格切换版)」）；Inmny（一米，原作）；凸( →_→ )凸（宗法扩展），太一，康康（维护）。GUID 仍为 `一米_中文名`，配置/存档/下游依赖不变 |
| **规则版本** | `docs/PATRIARCHAL_CONSTITUTION.md` **v1.5**（11.9 改朝 / 11.10 择贤 / 11.11 群雄逐鹿） |
| 已实现（代码） | 姓氏、氏族、规模、宗祧、王位继承、绝嗣立后、五服别族、三窗 UI（世系图 / 家谱 / 本纪）、传承核查与历代宗子（原版栏内）、KinIndex 索引与证据层（P1）、纯规则内核（P2）、**王位内核接管（P3，D79）**、宗祧/分宗候选池去脏缓存（D80）、**宗祧内核与分宗调度（P4，D81）**、**账本事件与幼主辅政（P5，D82）**、**UI/性能（P6，D83）**、**播报归因修复与事件扩充（D94）**、**文言播报模组设置（D95）**。全部**未实机** |
| 内核接管范围 | P3：`KingdomBehCheckKing.execute` 无王分支整体接管；两个 `SuccessionTool` 只读适配器；`setKing` 闸门；`trySetRoyalClan` 受控；`reigned_ids`。P4：`Clan.getNextChief` 走 `SelectChief`；NoChief 摄理；分宗事件脏集 + 每游戏年处理 + 每 20 年维护。P5：DTO v7 事件流 / 事务 id / 幼主辅政 / `reigned_ids` 账本重建。P6：字号 10/9/8/7、家谱裁剪与焦点钉、本纪右列夹取、空位提示、Pending 年度节流、N=2000 基准 0.043 ms。D87：账本节点补 `partner`（旧档兼容），世系图配偶卫星卡与全图排行 |
| 静态校验 | 2026-11-08 提交前复跑全绿（D79–D101 检查点）：整树编译 0 error / 0 warning CS、推演 **1038 通过 / 0 失败**、账本 **84 用例 / 1666 断言 / 0 失败**、资源 451 词库 / 42 文件 / 604 生成器、架构 0 违例、双语各 **168** 键；内核基准 2000 候选 **0.043 ms/次** |
| 内测反馈 | 收集器随包分发（D91），默认**零提问双击**；triage 接 `audit-save` / `audit-anomalies` / `audit-world`；可选深测 4 条；**首轮内测未开始** |
| 实机验证 | **大面积未验收**。D84–D87 修的是实机反馈项：本纪注文/年号、核查表收口与宽度、世系图拖动/卡片/父母入口、失宗记录、宗子摄理、配偶开关与排行称谓；D94 的播报归因/事件扩充、D95 的文言开关也全部**待实机**。**D97–D100（Q42–Q49：列表输入与滚动条、家谱平移与亡者焦点、本纪宗谱入口/语义配色/承继叙述、死亡事实冻结与 DTO v8）同样只过了静态校验，待实机**。女性继承（Q41）、分宗次数（Q1）、宗子表（Q2）仍需按清单逐项核对。台账见 `docs/ISSUES_2026-11-06.md` |

当前主线：**D79–D101 统一实机验收**（P3 王位接管 → P4 宗祧与分宗 → P5 账本与视图 → P6 UI 与性能；D84–D87 实机反馈修正；D94 播报归因/事件扩充；D95 文言播报设置；D97–D100 Q42–Q49 四阶段修复；D101 本纪卷面收束）。代码全部落地，**统一待实机验收**。
验收口径见 `docs/WorldBox「一米_中文名」宗法  继承内核重写方案.md` 第 9 节与 `docs/CHECKLIST_INGAME.md` §9–§10、§20（D94/D95）、§21（D97–D100）。D62–D72 是旧内核上的止血，**不是**新内核。

**2026-11-07 最新反馈（Q42–Q49）已按四阶段计划改完（D97–D100）**：行内 `TipButton` 的 `EventTrigger` 阻断滚动/拖动 → 改用 `UiRowTip`；滚动条 3px/alpha .22 → 4px 三档 token + 20px 整轨命中；家谱只有 `RectMask2D` 没有输入链 → viewport/content 三层 + `KinPanInput`，焦点改账本 ID（死者可导航）；本纪无宗谱入口/无语义色/直接展示证据 → 快照宗谱 + 分档配色 + `SuccessionNarrative`（D99），D101 再把每卷「谱」按钮收成工具条「宗谱」总入口、君主格双击进谱，并分离卷次/世次、收束常规承继叙述；死亡播报无正式称谓 → `Kingdom.logKingDead` 源头冻结事实并定谥、`DeathSentence` 稳定变体、DTO v8。根因与四阶段计划见 `docs/superpowers/plans/2026-11-07-chronicle-kin-window-feedback.md`，问题记录见 `docs/ISSUES_2026-11-06.md` Q42–Q49。**代码已改、静态校验全绿，涉及 Unity/EventSystem/Harmony 的行为仍须按 `CHECKLIST_INGAME.md` §21 实机验收。**

历史环境排障（NML「所有模组消失」＝目录里的 Windows 保留名 `nul`；启动崩溃＝`Tools/` 桩类型压过游戏类型）已修，细节见 `docs/archive/HANDOVER_LOG_2026-11.md`。

---

## 二、路径

| 用途 | 路径 |
|---|---|
| 模组根目录 | `E:/Game/WorldBox.God.Simulator/Mods/ChineseName/` |
| 游戏根目录 | `E:/Game/WorldBox.God.Simulator/` |
| 游戏源码（反编译） | `E:/Game/源码/Assembly-CSharp/` |
| 源码工程 / 说明 | `E:/Game/源码/Assembly-CSharp.sln`、`E:/Game/源码/CLAUDE.md` |
| 编译引用程序集 | `E:/Game/WorldBox.God.Simulator/worldbox_Data/StreamingAssets/mods/NML/Assembly-CSharp-Publicized.dll` |
| 加载器程序集 | 同目录 `NeoModLoader.dll` |

源码是反编译产物，命名与真实签名一致，可按行号定位。
改补丁前先确认参数名：对不上时 Harmony 静默注入失败，表现只是「行为没变化」，不会报错到屏幕。

---

## 三、读什么

| 顺序 | 文件 | 用途 |
|---|---|---|
| 1 | 本文 | 状态、路径、校验、实机清单、缺陷 |
| 2 | `AGENTS.md` | 工程不变量、整树编译、效率流程与谱系约定 |
| 3 | `docs/PATRIARCHAL_CONSTITUTION.md` | **宗法唯一规范源**（v1.5）：继承、改朝、择贤、群雄逐鹿、宗祧、开国、立族、分宗 |
| 4 | `docs/WorldBox「一米_中文名」宗法  继承内核重写方案.md` | **实现主线**：内核分层、数据模型、接管点、旧档迁移、分期与验收 |
| 5 | `docs/DECISIONS.md` | D1–D96 取舍与理由 |
| 6 | `docs/BACKLOG.md` | 进度板、技术债 |
| 7 | `docs/ISSUES_2026-11-06.md` | 实机问题台账（Q1–Q41，含仍复现项） |
| 8 | `docs/CHECKLIST_INGAME.md` | 进游戏逐项验收清单 |
| 9 | `docs/archive/` | 已废止文档与历史日志（**不要据此实现**） |

继承与宗法的条文以 `docs/PATRIARCHAL_CONSTITUTION.md` 为准；`SUCCESSION_SPEC.md`、`CLAN_SPEC.md` 与宪法冲突时，宪法优先。

---



## 四、近期变更索引（D50–D96）

逐次实施细节已归档到 `docs/archive/HANDOVER_LOG_2026-11.md`；**取舍与理由以 `docs/DECISIONS.md` 为准**，本表只做导航。

| 决策 | 一句话 | 备注 |
|---|---|---|
| D50 | 框面程序化九宫格（`UiChrome`）+ 世系图竖排层栏 / 图例 / 人数 | — |
| D52 | 版式基准 1180×880，PC 优先 | 被 D53 修正收边方式 |
| D53 | 整屏浮层改铺满画布、按高度换算 | 未单独入 DECISIONS，细节在归档日志 |
| D54 / D55 | 本纪表头拆年号 / 谥号；字号行距上调 | 后由 D67 重排 |
| D56 | 谥号长度分层、王号带国号 | — |
| D57 | 家谱改族谱同款并接管原版入口 | — |
| D58 | 摄理与宗子分开记 | — |
| D59 | 历代宗子 / 传承核查改整屏窗 | 已由 D61 撤回，代码已删 |
| D60 | 词库风格解析层（`@写实` 变体生效） | 非宗法线 |
| D61 | 撤回 D59，两页退回原版 268 宽栏内 | 未单独入 DECISIONS，见 BACKLOG U55 |
| D62 | 君统不立女：宗祧锚点 + 城主性别门 | 旧内核止血，实机仍复现 Q41 |
| D63 | 摄理单列一段；宪法 1.2 承认城主软门 | — |
| D64 | 五服别族：世次换算 + 去静默守卫 + 零分宗可观测 | 实机仍 0 分宗（Q1），根因是候选池脏缓存 |
| D65 | 家谱窗：焦点跟随 / 关闭不吞入口 / 标题牌可拖 | 实机仍拖不动（Q37） |
| D66 | 称谓三件套（庙号·谥号·年号·姓名）与核查单行版式 | — |
| D67 | 本纪改定尺卷轴 960×880 | — |
| D68 | 斑马纹、悬停、图例分行 | — |
| D69 | 家谱缩卡、相对称谓、世系图层栏归位 | — |
| D70 | 单行文本按列宽降级（不再压列） | — |
| D71 | 宪法 v1.3：国除改为改朝、嫡庶与幼主定谳 | 规则，未实现 |
| D72 | 宪法 v1.4：无血亲时举国择贤（四维） | 规则，未实现 |
| D73 | 宪法 v1.5：改朝前可掷群雄逐鹿（诸城自立） | 规则，未实现 |
| D74 | 文档分层：宪法为准、DECISIONS 记决策、HANDOVER 只留现状 | 本次清理 |
| D75 | P1 KinIndex：索引与证据层，证明层改走索引 | 纯数据层，规则未动 |
| D76 | P2 纯规则内核：王位 1–7 档、嫡庶/房秩、改朝四步、宗祧纵向 | 纯函数，未接管 |
| D78 | 仓库单层化；`ModBuildCheck` / `LedgerSim` 的 GameRoot 少一级，已随 D79 修正 | 目录与工具链 |
| D79 | P3 王位接管：execute 整体接管、两工具适配器、`setKing` 闸门、`reigned_ids`、群雄逐鹿一次门 | 开关 `SUCCESSION_KERNEL_TAKEOVER`；**未实机** |
| D80 | P4 前置：宗祧/分宗候选池改「活人 + actor.clan」扫描，不再读 `Clan.units` | 修 Q1 输入；**未实机** |
| D81 | P4：宗祧内核接管、NoChief 摄理、平权女性宗子、分宗脏集 + 每年处理 + 每 20 年维护 | 开关 `CHIEF_KERNEL_TAKEOVER`；**未实机** |
| D82 | P5：账本 DTO v7 事件流、事务 id、幼主辅政、`reigned_ids` 账本重建、导出事件段 | **未实机** |
| D83 | P6：字号 10/8/7/6、家谱裁剪/拖动/焦点钉、本纪右列夹取、空位提示、Pending 节流、内核基准 | **未实机** |
| D84 | 实机反馈修正：本纪谱系注文正向化、年号纪年、核查表去展开、世系图左键平移/缩卡、失宗保留父宗名 | **待实机复验** |
| D85 | 宗祧回归修复：下一辈同线宗亲（堂侄等）恢复第 5 档；摄理按法度性别与证明选人，无摄理则无宗子 | **待实机** |
| D86 | UI P0：字号 10/9/8/7、列宽唯一入口、原版行色+hover、帝系 Tooltip；世系图父母/配偶与 0–6 代控制 | 父/母入口由 D87 移除 |
| D87 | 实机反馈：核查表按视口收宽、家谱→世系图独立开窗、配偶开关（发妻/现任/子女共亲）、长子/次孙女排行、开关 ●/○ 选中态 | **待实机** |
| D88 | 君主纪略页加固定分组标题栏：左王冠、中「君主纪略」、右「N 任」，仿原版「所有王国」条 | **待实机** |
| D89 | 外部代码审查处理：补丁异常隔离、家谱局部采集、账本紧凑落盘、始祖占位不复制全图、闭包淘汰去线性查找；R2/R3/U2 明确不改 | **待实机** |
| D90 | 传承核查整体重排：右列 10px 安全边、覆盖式滚动条、列宽配平、标题栏与表格同宽、在位「至今」 | **待实机** |
| D91 | 内测反馈闭环：收集器随包分发、零提问双击、triage 接现有审计、可选深测 4 条 | 工具流程，不改规则；待首轮内测 |
| D92 | 传承核查长列表滚不到底：同王国不重复刷新、布局后强制刷新画布、底部余量 24、右侧可拖动 | **待实机** |
| D93 | 历代宗子页统一 8 号、名称前图标、长列表滚到底；大宗小宗四面分布/长短错落；初始 1:1 视距 | **待实机** |
| D94 | 播报当前王改认运行时 `kingdom.king`；死亡/国体/空位例外；源头钩子补灾异/外交/城陷/营建/人口；本纪表头+先君关系+年号纪年 | **待实机** |
| D95 | 文言播报开关改为模组设置「编年与史官 → 历史播报：文言」，默认 true，可运行时切换 | **待实机** |
| D96 | 模组更名「中文名宗法制」与署名分层（Inmny/一米 原作；凸 宗法扩展；太一、康康 维护）；GUID 不变 | 2026-11-07；只改 `mod.json` |
| D101 | 本纪卷次/世次分离、常规承继叙述收束、双击君主名进宗谱；工具条改「宗谱」总入口 | **待实机** |



## 五、代码地图

| 文件 | 职责 | 挂接点 |
|---|---|---|
| `Constants/DataS.cs` | 全部自定义数据键 | — |
| `Constants/LineageRules.cs` | 开关、规模、五服阈值 | — |
| `Utils/LineageRuleCore.cs` | 继承排序、性别方向、族属、立族、绝嗣排序、五服判定（纯逻辑） | — |
| `Utils/LineageRanker.cs` | `Actor` ↔ `HeirCandidate` 适配 | — |
| `Utils/ExtinctionFinder.cs` | 绝嗣候选：女系后代 → 孙辈 → 城主 | — |
| `Utils/KinUtils.cs` | 亲属、姓氏、族姓、法理层级、宗支命名 | — |
| `Patches/PatriarchyPatch.cs` | 记父母、出生定族、记本宗、家族改父系 | `setParent1/2`、`applyParentsMeta` |
| `Patches/ActorNamePatch.cs` | 定姓次序 | `getName` |
| `Patches/ActorAgeNamePatch.cs` | 一岁定族与族姓对齐 | `updateAge` |
| `Patches/ClanLineagePatch.cs` | 建族写族姓、校正已入族者、收三代、入族即同姓 | `ClanManager.newClan`、`setClan` |
| `Patches/ClanFoundingPatch.cs` | 成年无族：归宗 → 入别支 → 别子立族 | `updateAge`、`setClan` |
| `Patches/ClanSuccessionPatch.cs` | 宗子按宗法顺序继承、记录历代代际、大宗即君统 | `getNextChief`、`setChief`、`Kingdom.setKing` |
| `Patches/KingdomSuccessionPatch.cs` | 王位继承、绝嗣立后、修 `royal_clan_id` | `getKingFromRoyalClan`、`getKingFromLeaders`、`setKing`、`KingdomBehCheckKing.execute` |
| `Patches/ClanSizePatch.cs` | 规模 24/48/96 与特质文案 | `ClanTraitLibrary.init`、`getMaxMembers` |
| `Patches/MarriagePatch.cs` | 发妻、女性夫族 | `setLover` |
| `Patches/ClanBranchSplitPatch.cs` | 五服别族 | `setChief` |
| `Patches/ClanWindowTabPatch.cs` | 注入世系页签 + 统计行「大宗小宗」入口 | `ClanWindow.showStatsRows` |
| `UI/ClanPanelUi.cs` | 字体、配色、左上角锚定文本、原版统计行 prefab 封装 | — |
| `UI/ClanScrollList.cs` | 页内 ScrollRect + RectMask2D + 指示条（淡轨道 + 4px 手柄 + 20px 整轨命中，点/拖任意位置定位） | — |
| `UI/Kit/ScrollThumbMath.cs` | 滚动条纯几何：手柄高度、可拖范围、指针↔归一化、边界夹取（不引用 UnityEngine，被 `Tools/sim` 链接） | — |
| `UI/Kit/UiRowTip.cs` | 行工具提示：与 TipButton 同一套 TooltipData，但**不挂 EventTrigger**，不阻断滚轮/拖动 | — |
| `UI/ClanHistoryTab.cs` | 页签、独立历代表（自绘两列 + 图标定位）与画布入口 | — |
| `UI/KingdomLineageTab.cs` | 传承核查表：页内滚动、自绘两列、导出 | — |
| `UI/KinWindow.cs` | 人物家谱：卷首/页脚固定层 + 裁剪 viewport + 可平移谱面三层；焦点按账本 ID（死者可导航）；谱内定位与地图定位分开 | — |
| `UI/KinPanInput.cs` | 家谱平移手势（中键/左键拖过阈值）+ 卡片上的 `KinPanRelay` 转发 | 手势挂在 viewport，卡片经 `ClanLineageNode.Hit` 转发 |
| `Utils/KinFocus.cs` | 家谱焦点跟随规则（纯逻辑）：面板没换人保持钉子，真换人才跟随 | 被 `KinWindow.Update` 与推演链接 |
| `UI/ClanLineageCanvas.cs` | 独立画布、手势、搜索、聚焦导航、可视头像池与连线 | — |
| `UI/ClanLineageWindow.cs` | 世系图独立大窗：遮罩、九宫格原版边框、内嵌画布 | — |
| `UI/ClanTreeModel.cs` | 大宗小宗树纯逻辑：父宗建树、排序、失宗根、成环保护、本宗连通分量 | — |
| `UI/ClanTreeRadialLayout.cs` | 放射思维导图布局：中心/祖先链/后代扇面/兄弟支、环半径、包围盒（纯逻辑） | — |
| `UI/ClanTreeWindow.cs` | 大宗小宗整屏思维导图：中心卡、贝塞尔连线、拖动/缩放/换中心、图钉打开氏族页 | — |
| `Utils/ClanLineageGraph.cs` / `ClanLineageLayout.cs` | 始祖完整后代 DAG 与稳定分层布局 | — |
| `Utils/ClanLineageScope.cs` | 焦点 ±N 代诱导子图与折叠边界计数（纯逻辑） | — |
| `Utils/KinshipCore.cs` | 亲等判定纯逻辑：谱系图、共同祖先、称谓表 | — |
| `Lineage/KinIndex.cs` | 索引与证据层：children 邻接、出生序、证据分级、epoch、上溯闭包 | 被 `GenealogyRepository` 与 `GenealogyArchive` 复用 |
| `Lineage/SuccessionBoundary.cs` | 纯逻辑：`reigned_ids` 流水与群雄逐鹿「一次门」 | 被推演链接 |
| `Lineage/SuccessionEffects.cs` | P3/P5 事务层：立君、改朝、裂国、Pending、皇家氏族策略、幼主辅政、账本事件 | `CheckKinglessKingdom` → `Commit` |
| `Utils/RealmNamer.cs` | 国号生成的唯一入口（建国与改朝共用） | `KingdomNamePatch`、`SuccessionEffects` |
| `Patches/LineageYearlyPatch.cs` | 每游戏年调度：分宗脏集、20 年维护、Pending 兜底；城主变化解除节流 | `MapBox.updateObjectAge`、`City.setLeader/removeLeader` |
| `Debug/LineageLedger.cs` | 谱系节点表 + 每国继位流水 + v7 事件流 + JSON 落盘 | — |
| `Debug/LineageReport.cs` | 账本转表格行 + 本纪/传承核查数据入口 + 导出 txt | — |
| `Debug/ChronicleFeed.cs` | 原版播报观察与文言接管；按 asset 分派死亡/国体/公族/个人事件 | `WorldLogMessageExtensions.add`、`getFormatedText` |
| `Debug/ChronicleEvents.cs` | 事件准入、去重、年度上限、即位挂起、死亡/空位例外 | 被 Feed 与源头钩子调用 |
| `Debug/ChronicleYearly.cs` | 年度人口增减与饥荒/瘟疫阈值事件 | `MapBox.updateObjectAge` |
| `Debug/ReignEvent.cs` | 账本事件 DTO 与稳定排序 | — |
| `Debug/ReignTitling.cs` | 庙号/谥号/年号与即位文本来路 | — |
| `Debug/ChronicleExport.cs` | 本纪文本导出，年号纪年与末年夹取 | — |
| `Patches/WorldLogPatch.cs` | 历史播报接管入口（add postfix / 格式化 prefix） | `WorldLogMessageExtensions.add`、`getFormatedText` |
| `Patches/ChronicleSourcePatch.cs` | 灾异/宣战/同盟/城陷/营建源头钩子 | `WorldLog.logDisaster`、`DiplomacyManager.startWar`、`AllianceManager.newAlliance`、`Alliance.leave`、`AllianceManager.dissolveAlliance`、`City.joinAnotherKingdom`、`BuildingManager.addBuilding` |
| `UI/ChronicleWindow.cs` | 本纪整屏：固定表头、先君关系、年号纪年、滚动 | — |
| `Utils/ChronicleText.cs` | 年号纪年、先君关系、文言模板纯函数 | — |
| `Patches/LineageLedgerPatch.cs` | 交接、最终快照、存档与世界隔离 | `setKing`、`destroyObject`、`loadData`、`saveWorldToDirectory`、`generateNewMap`、`finishMakingWorld` |
| `Debug/ChronicleDeath.cs` | 君王死亡作用域：源头冻结事实，并把死者 `unit_id` 写到恰好那一条播报上 | 被 `KingDeathPatch` 与 `WorldLogPatch` 调用 |
| `Patches/KingDeathPatch.cs` | 死亡源头钩子（自然死/被弑的唯一分发口）：前缀冻结并定谥，后置/终结器关作用域 | `Kingdom.logKingDead(Actor)` |
| `Patches/KingdomWindowLedgerPatch.cs` | 王国面板「传承核查」入口 | `KingdomWindow.showStatsRows` |
| `Patches/KingdomFoundingPatch.cs` | 开国前置门禁（女性不得开国）、建国即立族 | 六处建国入口 + `KingdomManager.makeNewCivKingdom` |
| `UI/SuccessionLogWindow.cs` | 传承核查浮层：列表、导出、关闭 | — |

工具：

| 路径 | 用途 |
|---|---|
| `Tools/build/ModBuildCheck.csproj` | 引用 Publicized 程序集编译模组整树 `.cs`，排除 `bin/obj`；不要恢复为只编 `Code/` |
| `Tools/sim/SuccessionSim.csproj` + `Program.cs` | 规则推演，链接 `LineageRuleCore.cs` 本体 |
| `Tools/ledger-sim/LedgerSim.csproj` | 链接真实账本代码；`LEDGER_SIM` 隔离游戏类型替身 |
| `scripts/verify-ledger.ps1` | 独立账本回归入口 |
| `Tools/scripts/run-checks.ps1` | 整树编译 + 规则/图谱 + 账本 + 资源，退出码可接 CI |
| `dotnet run --project Tools/sim -- --bench` | P6 内核性能基准（N=2000，当前 0.043 ms/次） |
| `Tools/scripts/audit-save.py` | 只读审计存档继承：死因匹配、谱系重算、违宪/待核/疑点分类 |
| `Tools/scripts/verify-build.ps1` | 只编译 |
| `Tools/scripts/validate-assets.ps1` | 只校验资源与本地化 |
| `Tools/scripts/cache-hit-rate.ps1` | 统计当前 Claude Code 会话的 prompt cache 命中率；`-SessionFile` / `-Last` / `-Json` |

---

## 六、规则摘要（以宪法 v1.5 为准）

**王位阶梯**

1. 血亲：嫡庶 → 房秩（长房优先）→ 出生序 → 成年 → 证明距离 → id。
2. 血亲为空时，先掷**群雄逐鹿**（`LineageRules.SCHISM_CHANCE`，默认 0.25）：命中则非首都诸城各自立国，旧国只余首都。
3. 未命中 → 本国**男性领主**改朝，改国号、新朝起算。
4. 无合格男性领主 → **举国择贤**（四维 `30×战争 + 30×管理 + 25×外交 + 15×智略`），同样改朝。
5. 仍无 → `SuccessionPending`：保王国、空王位、事件重试 + 每年兜底，不选路人、不立女性。

**嫡庶**：正妻＝国王首位正式伴侣 `primary_partner_id`，首次确立后不改；候选人的父（或母）是前任、另一亲长等于正妻、出生时证据有效，三条同时满足才算嫡，缺一不判、不猜。
**幼主**：前任有亲生儿子（含幼主）时，其顺位永远高于旁支成年；辅政（宗正 / 太后）只记录，不改法统、不写太祖。
**王位与宗祧分离**：王位可落旁支或新朝，宗子仍归大宗。
**宗祧**：男系大宗，嫡长承继；女性只在无合法男性时由原版选为「摄理」，单列一段、不进宗子序号（D58/D63）。
**性别方向**：`elf` 平权；文化带 `matriarchy` 为女系；其余父系。父系/母系下女性不作王位继承人（C21）；平权法度下女性领主改朝可为太祖。
**族属 / 立族 / 规模**：父系随父、母系随母，`elf` 按法理层级；统治者立族，成年无族「归宗 → 入别支 → 别子立族」；规模 24 / 48 / 96，无特质兜底 48。
**分宗**：事件驱动（宗子更替、成年、死亡、建族、族属变化、证据修复），每族每游戏年最多 1 支；另每 20 游戏年一致性维护。

---

## 七、数据契约

当前 48 个键，全部在 `Code/Constants/DataS.cs`，禁止别处硬编码。

| 组 | 键 |
|---|---|
| 血缘 | `father_id`、`mother_id`、`primary_partner_id`、`son_index`、`daughter_index` |
| 族与宗支 | `family_name`、`clan_surname`、`origin_clan`、`ever_clan`、`branch_clan`、`parent_clan_id`、`parent_clan_name`、`founder_generation`、`clan_tier`、`spouse_clan_id` |
| 宗子快照 | `last_chief_{id,father,mother,partner,generation}`、`chief_generations`、`chief_relations`、`acting_chiefs`、`acting_chief_id` |
| 法理证据 | `line_mode`、`line_descent_law`、`line_clan_law`、`line_parent_id`、`line_evidence_version` |
| 法统 | `polity_authority`、`provisional_holder_id`、`dynasty_founder_id` |
| 国王快照 | `last_king_{id,father,mother,partner,generation}`、`last_dynastic_{king,father,mother,partner,generation}` |
| 即位与裂国（P3） | `reigned_ids`（`"id;id;..."`，一生一次）、`schism_rolled_for`（群雄逐鹿一次门，记本轮已为哪个前任掷过） |
| 幼主辅政（P5） | `regent_id`、`regent_kind`（Mother / ClanElder / RecordedCounsel）、`regent_reason` |

快照存在的原因：国王或宗子死亡后 `Actor` 会被销毁，届时无法再从 `getParents()` 反推亲子关系。`last_dynastic_*` 是 D62 的朝代锚点，专门防女性摄政污染父系链。
新内核会再加 KinIndex 侧字段（`birth_order`、`primary_partner_at_birth`、`evidence_quality`、`parent_epoch`、`alive_epoch`）与账本 DTO 迁移，落盘版本与兼容见方案第 5 节，**不要**在旧键上叠语义。
账本 DTO 现为 **v8**。v7 在节点上补了 `partner` / `lastPartner`（发妻与最后一任伴侣），旧档缺字段按 `-1` 处理，只作世系图配偶线索，不参与继承与亲等。v8（D100）在 `ReignRecord` 上补死亡事实：`deathActorId(-1)`、`deathYear(-1)`、`deathAge(-1)`、`deathCity("")`、`deathCause`、`deathNarrative("")`、`posthumousFinalized(false)`——在 Actor 销毁前冻结，旧档缺字段按哨兵读入（即「没有死亡记录、没冻结过谥号」），不参与继承决策，只供本纪叙述与定谥幂等。

---

## 八、校验

```powershell
Tools/scripts/run-checks.ps1            # 整树编译 + 规则/图谱 + 账本回归 + 资源
Tools/scripts/run-checks.ps1 -Verbose   # 打印每条用例
```

通过标准：编译 0 error 0 warning CS；推演 0 失败；账本 0 失败；资源 OK；架构 0 违例；双语键对齐。

最近一次（2026-11-08，D79–D101 检查点提交前复跑）：

| 步骤 | 结果 |
|---|---|
| build | 0 error / 0 warning CS（仅剩既有 MSB3277 版本冲突） |
| succession-sim | 推演 **1038 通过 / 0 失败**（含 P3 边界层、滚动条几何、承继叙述、死亡句）；`--bench` 内核基准 2000 候选 **0.043 ms/次** |
| ledger-sim | **84 用例 / 1666 断言 / 0 失败**（含 Q47 死亡冻结/归因/v8 迁移 11 条） |
| assets | 451 词库、42 命名文件、604 生成器、双语各 **168** 键 |
| architecture | 0 违例 |
| 更名复核 | 2026-11-07 改名后单独复跑通过；本次提交前 assets 全量复跑亦 OK |

这些只能证明「编译过、规则自洽、资源完整」，不证明游戏里行为正确。
存档审计脚本（只读，不进 `run-checks`）：`python Tools/scripts/audit-save.py save10 --out docs/audit/save10_audit.md`，口径见 `docs/archive/SAVE_AUDIT.md`。

---

## 九、实机验证清单

完整逐项清单在 `docs/CHECKLIST_INGAME.md`（按窗分组，可直接勾）。**实机仍复现的旧问题五条，另加 D94/D95/更名三条**：

1. 父系王国连续传女（Q41）——看是否仍出现「女 / 孙女 / 妹」继位。
2. 家谱窗拖不动（Q37）、换人后不跟随焦点（Q38）。
3. 本纪右列「第 N–M 年 · 在位 K 年」被画面右缘裁掉（Q39）。
4. 五服别族 0 次（Q1）——`Player.log` 搜 `[CN_Lineage] 五服别族未分宗` 看原因行。
5. 历代宗子表只剩始祖一人（Q2）——看是否仍与「过去的首领 12」不符。
6. **D94 播报归因与事件扩充**：新档/旧档跑 50+ 年，核对王崩/被弑、公族、外交、灾异、城陷、营建、人口；`Player.log` 搜 `[CN_Chronicle] 播报接管已挂接` 与 `事件源头钩子已挂接：灾异/宣战/同盟/城陷/营建`。
7. **D95 文言开关**：设置「编年与史官 → 历史播报：文言」开/关各试一次；新播报立即按当前设置显示，重开历史窗按当前设置重排，旧行不回写。
8. **更名冒烟**：重启后 NML 模组列表显示「中文名宗法制」；作者行含 Inmny（一米，原作）/凸( →_→ )凸（宗法扩展）/太一、康康（维护）；GUID 仍是 `一米_中文名`，旧配置 `mods_config/一米_中文名.config` 仍被读取。

P3 接管与 P4–P6 另有一组专项验收（无王继位、单城、改朝、群雄逐鹿、一生一次、读档；宗子/分宗、幼主、字号与家谱），见 `CHECKLIST_INGAME.md` §9–§10；D94/D95 见 §20。

---

## 十、已知缺陷

### 继承

| 级别 | 问题 | 状态 |
|---|---|---|
| 待实机 | 父系王国连续传女（Q41） | P3 已改：内核在 `MaleOnly` 下不产生女性候选，`setKing` 闸门拦住未审查写入，单城旁路被 execute prefix 覆盖。**代码已接管，行为待实机复验** |
| 待实机 | 四入口各自为政、`setKing` 无闸门 | P3 已改：`execute` 整体接管、两个 picker 退化为适配器、`setKing` 加闸门、`trySetRoyalClan` 事务期受控。**待实机** |
| 待实机 | 分宗 0 次（Q1） | D80 候选池去脏缓存；P4（D81）再把分宗改成「事件脏集 + 每游戏年处理 + 每 20 年维护 + 每族每年最多 1 支」。**待实机按 §10 复验** |
| 待实机 | 宗子连续摄理（世族 83 年 10+ 摄理） | D85 已改：`ChiefTier` 恢复「Down>Up 即下一辈同线宗亲」（堂侄等），不再只认 Up1；摄理按法度性别与证明选人。旧档已产生的摄理记录不回溯，下一次更替按新规则。**待实机** |
| 已改 | `SuccessionPending` 无节流 | D81/D83：同游戏年只判一次；出生/死亡/城主变化事件提前解除；每游戏年兜底 |
| 已改 | 改朝 / 裂国缺账本事件 | D82：DTO v7 事件流（`LawfulAccession` / `DynastyEnded` / `DynastyFounded` / `DynasticSchism` / `SuccessionPending` / `RegencyRecorded` / `ChiefAccession` / `NoChief` / `BranchSplit`），带事务 id、roll、城/新国清单 |
| 已改 | 幼主无辅政记录 | D82：`regent_id / regent_kind / regent_reason`，只记录不改法统；核查详情与导出可见 |
| 待实机 | 旧档 `reigned_ids` 不完整 | D82：世界就绪时从账本 `AccessionIds` 合并重建（只增不减）；账本只存近 400 条，更早的仍需实机确认 |

### UI（P6 代码已改，待实机）

| 级别 | 问题 | 状态 |
|---|---|---|
| P0 | 家谱/世系图拖不动（Q37/Q48） | D83/D84：世系图左键拖动画布（不再拖窗口）；家谱内容裁剪、卡片缩到 0.78；框面拖动已撤，只留标题牌。**D98**：家谱补 viewport/content 两层与 `KinPanInput`（中键/左键拖过阈值），卡片上经 `KinPanRelay` 转发。**待实机** |
| P0 | 君主纪略列表停在行上滚不动、中部拖不动（Q42） | **D97**：行内 `TipButton` 的 `EventTrigger` 阻断冒泡，改用 `UiRowTip`。**待实机** |
| P1 | 滚动条太淡、只能最右缘命中（Q43） | **D97**：4px 暖金手柄 + 淡轨道 + 20px 整轨命中，点/拖任意位置定位。**待实机** |
| P1 | 本纪无直达宗谱、文字同色、详情给证据串（Q44/Q45/Q46） | **D99**：快照宗谱、称谓拆段分色 + 语义档位、`SuccessionNarrative` 与证据分层；**D101**：废止每卷「谱」按钮，改工具条「宗谱」总入口 + 双击君主名，卷次/世次分离，常规承继叙述不再占行。**待实机** |
| P1 | 死亡播报无正式称谓、缺死亡城/享年（Q47） | **D100**：`Kingdom.logKingDead` 源头冻结并定谥，`DeathSentence` 稳定变体，DTO v8。**待实机** |
| P0 | 家谱不能定位亡者（Q49） | **D98**：焦点改账本 ID，死者可切换、可看亲属；「地图定位」仍要求活 Actor。**待实机** |
| P0 | 换人后家谱不跟随焦点（Q38） | D83：`_pinnedId` 钉住卡片点击的焦点，面板真换人才解除 |
| P1 | 本纪右列被裁（Q39） | D83：`UiWindow` 框面最终夹进画布并按宽高比回算 `designScale`；D84：本纪直系注文删「共祖/继任一线」，旁支路径正向 |
| P1 | 字号大于原版（Q40） | D83/D84：`UiPalette` 降至 10/8/7/6；传承核查帝系 7 号；世系图默认缩放 0.8–0.85 |
| P1 | 传承核查列宽在 268 栏内仍偶发压列 | 仍待实机量 prefab 列宽 |

### 结构债

- `KinIndex` 已建（D75）：children 邻接与出生序改查表，`Prove` 走上溯闭包（每候选一次，仍不是距离表）。剩下：`living_by_kingdom` / `male_living_by_kingdom` / `leaders_by_kingdom` / `clan_members_by_provenance` / `descendants_by_root` 未建；当前王位候选仍是「全图活人 + Prove」，Pending 已按年节流，基准见 D83。
- `GenealogyArchive.Repository` 每次访问都 new；`Clan.units` 已不再作为宗祧/分宗候选池（D80/D81）。
- P5 的「五窗统一 ViewModel」以 `LineageReport` + 账本事件实现；没有另造一层 `LineageViewModel` 空壳。族谱/家谱仍读 `ClanHistoryTab` 的 DataS 快照，后续若出现数据不一致再收口。
- 文档曾分叉（HANDOVER 与 DECISIONS 各记一份、D59 整屏窗残留描述），D74 起分层：宪法=规则、DECISIONS=取舍、HANDOVER=现状、archive=历史。

---

## 十一、交接与建议接手顺序

1. **P1 KinIndex / 证据层**（已完成，D75）：children 邻接、出生序、证据分级、`parent_epoch` / `alive_epoch`、上溯闭包（FIFO 64）、`Normalize` 路径校验；推演 841 条守住。剩余索引见第十节结构债。
2. **P2 纯规则 Kernel**（已完成，D76）：`SelectKing` / `SelectChief` / `TransitionPolity` 已写并覆盖 11.9–11.11（择贤四维、群雄逐鹿 roll 边界、宗祧纵向、嫡庶与房秩）；`DecideBranchSplit` / `DecideFounding` 收口留 P4。24 组用例守住，推演 880。
3. **P3 王位接管**（已完成，D79，待实机）：`KingdomBehCheckKing.execute` 无王分支整体接管；两个 `SuccessionTool` 退化为只读适配器（受控 null，不再回退原版排序）；`setKing` 闸门（事务 / 读档 / 开国放行，法度与一生一次审查）；`trySetRoyalClan` 事务期抑制、由 `SuccessionEffects` 显式写；`reigned_ids` 与 `schism_rolled_for` 落盘；改朝走 `RealmNamer` 换国号。总开关 `LineageRules.SUCCESSION_KERNEL_TAKEOVER`（关掉即恢复旧 `pick_king` + veto + 城主兜底）。**实机验收按 `docs/CHECKLIST_INGAME.md` §9。**
4. **P4 宗祧与分宗**（已完成，D81，待实机）：`Clan.getNextChief` 接入 `SelectChief`；NoChief 摄理；分宗候选池去 `clan.units`；事件脏集 + 每游戏年处理 + 每 20 年维护 + 每族每年最多 1 支。总开关 `LineageRules.CHIEF_KERNEL_TAKEOVER`。**实机验收按 `CHECKLIST_INGAME.md` §10。**
5. **P5 Ledger + ViewModel**（已完成，D82，待实机）：账本 DTO v7 事件流、事务 id、幼主辅政、`reigned_ids` 账本重建、导出事件段；`LineageReport` 作为传承核查/本纪/导出共用的数据入口。
6. **P6 UI 与性能**（已完成，D83，待实机）：字号 10/9/8/7、家谱裁剪/拖动/焦点钉、本纪右列夹取、空位提示、Pending 节流、N=2000 基准 0.043 ms/次。
7. **实机反馈修正 D84–D87**（已完成，待复验）：本纪谱系注文/年号、核查表收口与按视口收宽、世系图拖动/缩卡/失宗、宗祧下一辈同线、家谱→世系图独立开窗、配偶开关与排行称谓、开关选中态。
8. **D94/D95 播报与文言**（已完成，待实机）：当前王改认 `kingdom.king`，死亡/国体/空位例外，源头钩子补灾异/外交/城陷/营建/人口；本纪固定表头/先君关系/年号纪年；`CHRONICLE_TAKEOVER` 默认 true 并暴露为「编年与史官」设置。**实机验收按 `CHECKLIST_INGAME.md` §20。**

9. **Q42–Q49 四阶段与 D101 本纪收束（D97–D101，已完成，待实机）**：`UiRowTip` 去掉行内 EventTrigger、滚动条整轨命中与三档 token；家谱 viewport/content 三层 + `KinPanInput`、焦点改账本 ID、快照宗谱入口；本纪宗谱入口（D99 每卷「谱」按钮 → D101 工具条「宗谱」总入口 + 双击君主名）、称谓拆段分色、`SuccessionNarrative` 与证据分层；`Kingdom.logKingDead` 源头冻结死亡事实并定谥、`DeathSentence` 稳定变体、账本 DTO v8。**实机验收按 `CHECKLIST_INGAME.md` §21。**

**下一步是实机验收**：按 `docs/CHECKLIST_INGAME.md` §1–§21 逐项走，发现回归按 Q 编号回查；D94/D95、D97–D100 与更名后的模组列表、旧配置读取一并复验。每阶段一提交，`run-checks` 全绿才进下一阶段。

---

## 十二、交接检查表

1. 规则变了 → 先改 `docs/PATRIARCHAL_CONSTITUTION.md`（写条文 + 11.x 修订段），再改代码，再在 `Tools/sim/Program.cs` 加用例。
2. 新取舍 → `docs/DECISIONS.md`，附理由与被放弃的方案。
3. 新数据键 / 新挂接点 → `Code/Constants/DataS.cs` + 本文第七节 + 方案第 5 节。
4. 修了本文第十节的缺陷 → 从表里删掉，并在 `docs/BACKLOG.md` 记一笔。
5. 跑 `Tools/scripts/run-checks.ps1`，结果写进 `.workbuddy/memory/YYYY-MM-DD.md`。
6. 更新 `docs/BACKLOG.md` 状态位与统计行。
7. 打包分发前删 `Tools/{build,sim,ledger-sim}/{bin,obj}`。
8. 改模组名/署名 → 同步 `mod.json`、工坊页与 README/CREDITS；GUID 不变时配置、存档、下游依赖都不动；取舍记 `docs/DECISIONS.md`（D96）。
