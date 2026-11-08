# 交接文档

接手入口。先看完本文，再按第三节决定读哪份细节文档。
`AGENTS.md` 管「改代码要守什么规矩」，本文管「现在是什么状态、东西在哪、哪里还没做完」。

---

## 一、当前状态（2026-11-08）

| 项 | 值 |
|---|---|
| 游戏 / 加载器 | WorldBox 0.51.2；NeoModLoader 1.2.1.1（BepInEx + Harmony） |
| 模组形态 | 无预编译 DLL；NML 运行时编译模组目录全部 `.cs`（含 `Tools/`，本地工具须条件编译隔离） |
| 模组名 / 署名 | **中文名宗法制**（原「全文明种族版中文名(风格切换版)」）；Inmny（一米，原作）；凸( →_→ )凸（宗法扩展），太一，康康（维护）。GUID 仍为 `一米_中文名`，配置/存档/下游依赖不变 |
| **规则版本** | `docs/PATRIARCHAL_CONSTITUTION.md` **v1.5**（11.9 改朝 / 11.10 择贤 / 11.11 群雄逐鹿） |
| 已实现（代码） | 姓氏、氏族、规模、宗祧、王位继承、绝嗣立后、五服别族、三窗 UI（世系图 / 家谱 / 本纪）、传承核查与历代宗子（原版栏内）、KinIndex 索引与证据层（P1）、纯规则内核（P2）、**王位内核接管（P3，D79）**、宗祧/分宗候选池去脏缓存（D80）、**宗祧内核与分宗调度（P4，D81）**、**账本事件与幼主辅政（P5，D82）**、**UI/性能（P6，D83）**、**播报归因修复与事件扩充（D94）**、**文言播报模组设置（D95）**。全部**未实机** |
| 内核接管范围 | P3：`KingdomBehCheckKing.execute` 无王分支整体接管；两个 `SuccessionTool` 只读适配器；`setKing` 闸门；`trySetRoyalClan` 受控；`reigned_ids`。P4：`Clan.getNextChief` 走 `SelectChief`；NoChief 摄理；分宗事件脏集 + 每游戏年处理 + 每 20 年维护。P5：DTO v7 事件流 / 事务 id / 幼主辅政 / `reigned_ids` 账本重建。P6：字号 10/9/8/7、家谱裁剪与焦点钉、本纪右列夹取、空位提示、Pending 年度节流、N=2000 基准 0.043 ms。D87：账本节点补 `partner`（旧档兼容），世系图配偶卫星卡与全图排行 |
| 静态校验 | 2026-11-08 提交前复跑全绿（D79–D101 检查点）：整树编译 0 error / 0 warning CS、推演 **1038 通过 / 0 失败**、账本 **84 用例 / 1666 断言 / 0 失败**、资源 451 词库 / 42 文件 / 604 生成器、架构 0 违例、双语各 **168** 键；内核基准 2000 候选 **0.043 ms/次** |
| 文档 | 2026-11-08 收口：权威仅 `AGENTS.md` / 宪法 / 本文三份；DECISIONS 记理由，CHECKLIST 为临时验收单，reference/ 为参考，archive/ 为历史 |
| 内测反馈 | 收集器随包分发（D91），默认**零提问双击**；triage 接 `audit-save` / `audit-anomalies` / `audit-world`；可选深测 4 条；**首轮内测未开始** |
| 实机验证 | **大面积未验收**。D84–D87 修的是实机反馈项：本纪注文/年号、核查表收口与宽度、世系图拖动/卡片/父母入口、失宗记录、宗子摄理、配偶开关与排行称谓；D94 的播报归因/事件扩充、D95 的文言开关也全部**待实机**。**D97–D100（Q42–Q49：列表输入与滚动条、家谱平移与亡者焦点、本纪宗谱入口/语义配色/承继叙述、死亡事实冻结与 DTO v8）同样只过了静态校验，待实机**。女性继承（Q41）、分宗次数（Q1）、宗子表（Q2）仍需按清单逐项核对。台账见 `docs/archive/ISSUES_2026-11-06.md` |
| **实机（save16）** | 2026-11-08 实跑 **518 年**：女性继位 **0**、分宗 **14/148**、硬性违宪 **0**；9 条「越过在世直系」逐条复核为审计误报（7 条改朝 + 2 条只余女性），修正口径后疑点 **0**；群雄逐鹿 3 次、空位待续 3 次。发现并修复：`Kingdom.logKingDead` / `Alliance.leave` 两处 Harmony 参数编号越界、`FreezeDeath` 把已死 Actor 判成不可用、N22 一岁入族绕过上限。**需重启游戏复验修复**；报告见 `docs/audit/save16_*.md` |

当前主线：**D79–D101 统一实机验收**（P3 王位接管 → P4 宗祧与分宗 → P5 账本与视图 → P6 UI 与性能；D84–D87 实机反馈修正；D94 播报归因/事件扩充；D95 文言播报设置；D97–D100 Q42–Q49 四阶段修复；D101 本纪卷面收束）。代码全部落地，**统一待实机验收**。
验收口径见 `docs/CHECKLIST_INGAME.md` §9–§10、§20（D94/D95）、§21（D97–D100）。D62–D72 是旧内核上的止血，**不是**新内核。

**2026-11-07 最新反馈（Q42–Q49）已按四阶段计划改完（D97–D100）**：行内 `TipButton` 的 `EventTrigger` 阻断滚动/拖动 → 改用 `UiRowTip`；滚动条 3px/alpha .22 → 4px 三档 token + 20px 整轨命中；家谱只有 `RectMask2D` 没有输入链 → viewport/content 三层 + `KinPanInput`，焦点改账本 ID（死者可导航）；本纪无宗谱入口/无语义色/直接展示证据 → 快照宗谱 + 分档配色 + `SuccessionNarrative`（D99），D101 再把每卷「谱」按钮收成工具条「宗谱」总入口、君主格双击进谱，并分离卷次/世次、收束常规承继叙述；死亡播报无正式称谓 → `Kingdom.logKingDead` 源头冻结事实并定谥、`DeathSentence` 稳定变体、DTO v8。根因与四阶段计划见 `docs/archive/superpowers/plans/2026-11-07-chronicle-kin-window-feedback.md`，问题记录见 `docs/archive/ISSUES_2026-11-06.md` Q42–Q49。**代码已改、静态校验全绿，涉及 Unity/EventSystem/Harmony 的行为仍须按 `CHECKLIST_INGAME.md` §21 实机验收。**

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
| 1 | 本文 | 当前状态、未决项、下一步 |
| 2 | `AGENTS.md` | 工程规矩、代码纪律、构建校验、架构与陷阱 |
| 3 | `docs/PATRIARCHAL_CONSTITUTION.md` | **游戏规则唯一源**（v1.5）：继承、改朝、择贤、群雄逐鹿、宗祧、开国、立族、分宗 |
| 4 | `docs/DECISIONS.md` | 取舍与理由（只查，不改规则） |
| 5 | `docs/CHECKLIST_INGAME.md` | 当前实机验收单（临时，验收完归档） |
| 6 | `docs/reference/` | 编年数据、UI 设计、原版 UI 逆向、内测流程；以代码为准 |
| 7 | `docs/archive/` | 历史资料（**不要据此实现**） |

继承与宗法条文以宪法为准；任何规格稿、计划稿与宪法冲突时，宪法优先。

---



## 四、变更索引

D50–D101 的取舍与理由全部记在 `docs/DECISIONS.md`；本文只记当前状态，不再维护第二份变更索引。历史日志在 `docs/archive/HANDOVER_LOG_2026-11.md`。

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
| `Tools/scripts/watch-log.ps1` | 实时盯 `Player.log`：过滤 `[CN_Lineage]` / `[CN_Chronicle]` / 异常；`-Once` 看快照，`-Path` 可指 `logs` 目录 |
| `Tools/Test-NameQuality.ps1` | 命名质量权威入口；`run-checks` 以 50 样本挂接（errors-only，输出 `_tmp/name_quality`），全量与 `-Strict` 手动跑 |
| `Tools/scripts/validate-assets.ps1` | 只校验资源与本地化 |
| `Tools/scripts/cache-hit-rate.ps1` | 统计当前 Claude Code 会话的 prompt cache 命中率；`-SessionFile` / `-Last` / `-Json` |

---

## 六、规则

规则唯一源是 `docs/PATRIARCHAL_CONSTITUTION.md`（当前 v1.5：王位阶梯、嫡庶、幼主、王祧分离、宗祧、族属、分宗、群雄逐鹿）。本文不重抄条文；代码与推演用例必须服从宪法，冲突时以宪法为准。

## 七、数据契约

键名以 `Code/Constants/DataS.cs` 为准（当前 47 个 `public const string`），禁止别处硬编码；本表只记分组与落盘兼容。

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
新内核会再加 KinIndex 侧字段（`birth_order`、`primary_partner_at_birth`、`evidence_quality`、`parent_epoch`、`alive_epoch`）与账本 DTO 迁移，落盘版本与兼容以 `Code/Debug/LineageLedger.cs` 与本文件下文为准，**不要**在旧键上叠语义。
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
| name-quality | 50 样本 × 306 生成器 = 15300 名，0 error / 239 warning（errors-only 通过） |
| architecture | 0 违例 |
| 更名复核 | 2026-11-07 改名后单独复跑通过；本次提交前 assets 全量复跑亦 OK |

这些只能证明「编译过、规则自洽、资源完整」，不证明游戏里行为正确。
存档审计脚本（只读，不进 `run-checks`）：`python Tools/scripts/audit-save.py save10 --out docs/audit/save10_audit.md`，口径见 `docs/archive/SAVE_AUDIT.md`。

---

## 九、实机验证

完整逐项清单在 `docs/CHECKLIST_INGAME.md`（临时验收单，本轮验收完成后归档）。当前优先：

1. §9 P3 王位接管：无王继位、改朝、群雄逐鹿、一生一次、读档。
2. §10 P4 宗祧与分宗：零分宗（Q1）、宗子摄理、幼主。
3. §20 D94/D95：播报归因与事件扩充、文言开关。
4. §21 D97–D101：Q42–Q49 列表输入/滚动条、家谱平移/亡者焦点、本纪入口与配色、死亡播报。

验收发现回归按 Q 编号回查 `docs/archive/ISSUES_2026-11-06.md`；静态校验不能代替 Harmony / EventSystem / UI 行为。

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

### 族与命名

| 级别 | 问题 | 状态 |
|---|---|---|
| 已改（待实机） | 一岁入族绕过氏族上限（N22） | `ActorAgeNamePatch.SettleFirstYear` 已按出生路径补 `clan.isFull()`（宗子子女放行），与 `PatriarchyPatch` 同口径；旧档已超限成员不回溯，新档复验。 |
| 待修 | 精灵名中间段空串（N21） | 父名段可能拼成空串，出现「奥斯瑞安··月雾」；父名段需回退到首段或两段式。 |

### 播报与 Harmony

| 级别 | 问题 | 状态 |
|---|---|---|
| 待实机 | `Kingdom.logKingDead` / `Alliance.leave` 参数编号越界 | 2026-11-08 save16 日志实锤：补丁方法把 `__0` 当实例、`__1/__2` 当首参，Harmony 报 `No parameter found at index 1/2`。已改为 `__instance` + `__0/__1`；`ChronicleSourcePatch` 汇总日志现在会报失败数。**需重启复验**。 |
| 已修（待实机） | 死亡播报仍退回朴素句 | 根因：`FreezeDeath` 用 `KinUtils.IsAvailable`（内部 `isRekt()`）判活，而 `Kingdom.logKingDead` 调用时 Actor 已 `setAlive(false)`，冻结永远返回 null。已改为只校验 `data`；并加「冻结未命中」「退回朴素句」两条日志。**需重启复验**。 |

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
- 文档已于 2026-11-08 收口：规则=宪法、现状=HANDOVER、理由=DECISIONS、工程规矩=AGENTS；其余在 `docs/reference/` 与 `docs/archive/`，不再维护第二份规则摘要或变更索引。

---

历史问题明细与 2026-11-06 台账见 `docs/archive/ISSUES_2026-11-06.md`。

## 十一、下一步

1. **实机验收**（当前唯一主线）：重启游戏重编 DLL，按 `docs/CHECKLIST_INGAME.md` §1–§21 走；D79–D101 全部只过了静态校验。
2. **修 N22**：一岁入族绕过氏族上限（`Code/Patches/ActorAgeNamePatch.cs` 的 `SettleFirstYear` 直接 `setClan`，未查 `isFull()`；save12 审计 18/398 族超限，最重 329/24）。修法：`setClan` 前补上限判断，宗子子女按规约放行；补推演用例。
3. **修 N21**：精灵名中间段空串（`奥斯瑞安··月雾`），父名段要有回退，不得让空段进入最终名字。
4. **首轮内测**（D91）：只发一句「遇到问题双击反馈收集器，把 zip 拖群里」，流程见 `docs/reference/BETA.md`。
5. **命名线残留**（非宗法主线）：见 `docs/archive/PLAN_WORD_STYLE.md` 的 M1–M3；当前不排期。

未排期想法（只登记，不排期）：字辈、同姓不婚、家族名跟随家长、规则偏差告警、先同母弟、人物面板入口、死者头像快照/支路折叠。

## 十二、交接检查表

1. 规则变了 → 先改 `docs/PATRIARCHAL_CONSTITUTION.md`（写条文 + 11.x 修订段），再改代码，再在 `Tools/sim/Program.cs` 加用例。
2. 新取舍 → `docs/DECISIONS.md`，附理由与被放弃的方案。
3. 新数据键 / 新挂接点 → `Code/Constants/DataS.cs` + 本文第七节。
4. 修了本文第十节的缺陷 → 从表里删掉，并在本文 §十一 或日期日志记一笔。
5. 跑 `Tools/scripts/run-checks.ps1`，结果写进 `.workbuddy/memory/YYYY-MM-DD.md`。
6. 更新本文 §一 状态表与 §八 校验数字。
7. 打包分发前删 `Tools/{build,sim,ledger-sim}/{bin,obj}`。
8. 改模组名/署名 → 同步 `mod.json`、工坊页与 README/CREDITS；GUID 不变时配置、存档、下游依赖都不动；取舍记 `docs/DECISIONS.md`（D96）。
9. 新增文档前先问「是否必须」：规则、现状、理由、工程规矩各只允许一份；能并入现有文档的不新建，同一件事不复制第二份。
