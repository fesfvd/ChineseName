# 交接文档

接手入口。先看完本文，再按第三节决定读哪份细节文档。
`AGENTS.md` 管「改代码要守什么规矩」，本文管「现在是什么状态、东西在哪、哪里还没做完」。

---

## 一、当前状态（2026-11-06）

| 项 | 值 |
|---|---|
| 游戏 / 加载器 | WorldBox 0.51.2；NeoModLoader 1.2.1.1（BepInEx + Harmony） |
| 模组形态 | 无预编译 DLL；NML 运行时编译模组目录全部 `.cs`（含 `Tools/`，本地工具须条件编译隔离） |
| **规则版本** | `docs/PATRIARCHAL_CONSTITUTION.md` **v1.5**（11.9 改朝 / 11.10 择贤 / 11.11 群雄逐鹿） |
| 已实现（代码） | 姓氏、氏族、规模、宗祧、王位继承、绝嗣立后、五服别族、三窗 UI（世系图 / 家谱 / 本纪）、传承核查与历代宗子（原版栏内）、KinIndex 索引与证据层（P1）、纯规则内核（P2，未接管） |
| 规则已封版、内核已写但**未接管** | 宪法 11.9–11.11：单一 Elector、改朝、择贤（四维）、群雄逐鹿、`SuccessionPending` 已在 `SuccessionKernel`（D76）实现并有推演；**生产仍走旧 `LineageRuleCore` + 四入口 patch**，P3 才接管 |
| 静态校验 | 2026-11-07 全绿：整树编译 0 error / 0 warning CS、推演 880、账本 64 用例 / 1468 断言、资源 451 词库 / 42 文件 / 604 生成器、架构 0 违例、双语各 149 键 |
| 实机验证 | **大面积未验收**。仍复现：女性继承（Q41）、家谱不能拖 / 不跟随焦点（Q37/Q38）、本纪右列被裁（Q39）、分宗 0 次（Q1）、宗子表只剩始祖（Q2）。台账见 `docs/ISSUES_2026-11-06.md` |

当前主线：**继承内核重写**（P0 规则封版已完成 → P1 KinIndex / 证据层 **已完成（D75）** → P2 纯规则内核 **已完成（D76）** → P3 王位接管 → P4 宗祧与分宗 → P5 账本与视图 → P6 UI 与性能）。
验收口径见 `docs/WorldBox「一米_中文名」宗法  继承内核重写方案.md` 第 9 节。D62–D72 是旧内核上的止血，**不是**新内核。

历史环境排障（NML「所有模组消失」＝目录里的 Windows 保留名 `nul`；启动崩溃＝`Tools/` 桩类型压过游戏类型）已修，细节见 `docs/archive/HANDOVER_LOG_2026-11.md`。

---

## 二、路径

| 用途 | 路径 |
|---|---|
| 模组根目录 | `E:/Game/WorldBox.God.Simulator/Mods/全文明种族版中文名v2.0（风格切换版）手机可用/全文明种族版中文名v2.0（风格切换版）手机可用/` |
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
| 5 | `docs/DECISIONS.md` | D1–D76 取舍与理由 |
| 6 | `docs/BACKLOG.md` | 进度板、技术债 |
| 7 | `docs/ISSUES_2026-11-06.md` | 实机问题台账（Q1–Q41，含仍复现项） |
| 8 | `docs/CHECKLIST_INGAME.md` | 进游戏逐项验收清单 |
| 9 | `docs/archive/` | 已废止文档与历史日志（**不要据此实现**） |

继承与宗法的条文以 `docs/PATRIARCHAL_CONSTITUTION.md` 为准；`SUCCESSION_SPEC.md`、`CLAN_SPEC.md` 与宪法冲突时，宪法优先。

---



## 四、近期变更索引（D50–D76）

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
| `UI/ClanScrollList.cs` | 页内 ScrollRect + RectMask2D + 细指示条，高度跟随窗口视口 | — |
| `UI/ClanHistoryTab.cs` | 页签、独立历代表（自绘两列 + 图标定位）与画布入口 | — |
| `UI/KingdomLineageTab.cs` | 传承核查表：页内滚动、自绘两列、导出 | — |
| `UI/ClanLineageCanvas.cs` | 独立画布、手势、搜索、聚焦导航、可视头像池与连线 | — |
| `UI/ClanLineageWindow.cs` | 世系图独立大窗：遮罩、九宫格原版边框、内嵌画布 | — |
| `UI/ClanTreeModel.cs` | 大宗小宗树纯逻辑：父宗建树、排序、失宗根、成环保护、本宗连通分量 | — |
| `UI/ClanTreeRadialLayout.cs` | 放射思维导图布局：中心/祖先链/后代扇面/兄弟支、环半径、包围盒（纯逻辑） | — |
| `UI/ClanTreeWindow.cs` | 大宗小宗整屏思维导图：中心卡、贝塞尔连线、拖动/缩放/换中心、图钉打开氏族页 | — |
| `Utils/ClanLineageGraph.cs` / `ClanLineageLayout.cs` | 始祖完整后代 DAG 与稳定分层布局 | — |
| `Utils/ClanLineageScope.cs` | 焦点 ±N 代诱导子图与折叠边界计数（纯逻辑） | — |
| `Utils/KinshipCore.cs` | 亲等判定纯逻辑：谱系图、共同祖先、称谓表 | — |
| `Lineage/KinIndex.cs` | 索引与证据层：children 邻接、出生序、证据分级、epoch、上溯闭包 | 被 `GenealogyRepository` 与 `GenealogyArchive` 复用 |
| `Debug/LineageLedger.cs` | 谱系节点表 + 每国继位流水 + JSON 落盘 | — |
| `Debug/LineageReport.cs` | 账本转表格行 + 导出 txt | — |
| `Patches/LineageLedgerPatch.cs` | 交接、最终快照、存档与世界隔离 | `setKing`、`destroyObject`、`loadData`、`saveWorldToDirectory`、`generateNewMap`、`finishMakingWorld` |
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
| `Tools/scripts/audit-save.py` | 只读审计存档继承：死因匹配、谱系重算、违宪/待核/疑点分类 |
| `Tools/scripts/verify-build.ps1` | 只编译 |
| `Tools/scripts/validate-assets.ps1` | 只校验资源与本地化 |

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

当前 43 个键，全部在 `Code/Constants/DataS.cs`，禁止别处硬编码。

| 组 | 键 |
|---|---|
| 血缘 | `father_id`、`mother_id`、`primary_partner_id`、`son_index`、`daughter_index` |
| 族与宗支 | `family_name`、`clan_surname`、`origin_clan`、`ever_clan`、`branch_clan`、`parent_clan_id`、`founder_generation`、`clan_tier`、`spouse_clan_id` |
| 宗子快照 | `last_chief_{id,father,mother,partner,generation}`、`chief_generations`、`chief_relations`、`acting_chiefs`、`acting_chief_id` |
| 法理证据 | `line_mode`、`line_descent_law`、`line_clan_law`、`line_parent_id`、`line_evidence_version` |
| 法统 | `polity_authority`、`provisional_holder_id`、`dynasty_founder_id` |
| 国王快照 | `last_king_{id,father,mother,partner,generation}`、`last_dynastic_{king,father,mother,partner,generation}` |

快照存在的原因：国王或宗子死亡后 `Actor` 会被销毁，届时无法再从 `getParents()` 反推亲子关系。`last_dynastic_*` 是 D62 的朝代锚点，专门防女性摄政污染父系链。
新内核会再加 KinIndex 侧字段（`birth_order`、`primary_partner_at_birth`、`evidence_quality`、`parent_epoch`、`alive_epoch`）与账本 DTO v6 迁移，落盘版本与兼容见方案第 5 节，**不要**在旧键上叠语义。

---

## 八、校验

```powershell
Tools/scripts/run-checks.ps1            # 整树编译 + 规则/图谱 + 账本回归 + 资源
Tools/scripts/run-checks.ps1 -Verbose   # 打印每条用例
```

通过标准：编译 0 error 0 warning CS；推演 0 失败；账本 0 失败；资源 OK；架构 0 违例；双语键对齐。

最近一次（2026-11-07，D76 之后）：

| 步骤 | 结果 |
|---|---|
| build | 0 error / 0 warning CS（仅剩既有 MSB3277 版本冲突） |
| succession-sim | 推演 **880 通过 / 0 失败** |
| ledger-sim | **64 用例 / 1468 断言 / 0 失败** |
| assets | 451 词库、42 命名文件、604 生成器、双语各 **149** 键 |
| architecture | 0 违例 |

这些只能证明「编译过、规则自洽、资源完整」，不证明游戏里行为正确。
存档审计脚本（只读，不进 `run-checks`）：`python Tools/scripts/audit-save.py save10 --out docs/audit/save10_audit.md`，口径见 `docs/archive/SAVE_AUDIT.md`。

---

## 九、实机验证清单

完整逐项清单在 `docs/CHECKLIST_INGAME.md`（按窗分组，可直接勾）。**实机仍复现、优先复验的五条**：

1. 父系王国连续传女（Q41）——看是否仍出现「女 / 孙女 / 妹」继位。
2. 家谱窗拖不动（Q37）、换人后不跟随焦点（Q38）。
3. 本纪右列「第 N–M 年 · 在位 K 年」被画面右缘裁掉（Q39）。
4. 五服别族 0 次（Q1）——`Player.log` 搜 `[CN_Lineage] 五服别族未分宗` 看原因行。
5. 历代宗子表只剩始祖一人（Q2）——看是否仍与「过去的首领 12」不符。

---

## 十、已知缺陷

### 继承（P0，重写内核解决）

| 级别 | 问题 | 证据 |
|---|---|---|
| P0 | 父系王国仍连续传女 | `Player.log` 301 次 `[CN_Lineage] 君统不立女：否决原版人选 席玉京（夏王朝）`；否决后 `__result = null`，单城分支 `setKing(capital.leader)` 绕过全部 patch |
| P0 | 四个入口各自为政、`setKing` 无闸门 | `getKingFromRoyalClan` / `getKingFromLeaders` / `vote` / `execute` 都可能在无血亲时直接落人；`trySetRoyalClan` 还会清 `royal_clan_id` |
| P0 | 分宗 0 次 | `PatriarchalSystem.FindBranchCandidate` 用 `clan.units`（脏缓存），日志 89 条「成员=1」 |
| P1 | `SuccessionPending` 无重试限频 | 内核未实现，当前没有该状态 |

### UI（已在旧内核上改过，但实机仍复现）

| 级别 | 问题 |
|---|---|
| P0 | 家谱窗拖不动（`UiDrag` 只挂了标题牌，实机点击被其他层吃掉） |
| P0 | 换人后家谱不跟随焦点（`KinWindow.Update` 与面板池化时序） |
| P1 | 本纪右列被裁（960 设计宽 × 缩放后右缘超出） |
| P1 | 传承核查列宽在 268 栏内仍偶发压列 |

### 结构债

- `KinIndex` 已建（D75）：children 邻接与出生序改查表，`Prove` 走上溯闭包（每候选一次，仍不是距离表）。剩下：`living_by_kingdom` / `male_living_by_kingdom` / `leaders_by_kingdom` / `clan_members_by_provenance` / `descendants_by_root` 未建（前者要游戏类型、后者要距离表，留 P3/P4）；`PatriarchalSystem.AddCandidate` 仍逐人调 `Prove`，P2 的 Elector 已写（D76），待 P3 接管后改成「一次取候选集、一次排序」。
- `GenealogyArchive.Repository` 每次访问都 new；`Clan.units` 被当候选池。
- 文档曾分叉（HANDOVER 与 DECISIONS 各记一份、D59 整屏窗残留描述），D74 起分层：宪法=规则、DECISIONS=取舍、HANDOVER=现状、archive=历史。

---

## 十一、交接与建议接手顺序

1. **P1 KinIndex / 证据层**（已完成，D75）：children 邻接、出生序、证据分级、`parent_epoch` / `alive_epoch`、上溯闭包（FIFO 64）、`Normalize` 路径校验；推演 841 条守住。剩余索引见第十节结构债。
2. **P2 纯规则 Kernel**（已完成，D76）：`SelectKing` / `SelectChief` / `TransitionPolity` 已写并覆盖 11.9–11.11（择贤四维、群雄逐鹿 roll 边界、宗祧纵向、嫡庶与房秩）；`DecideBranchSplit` / `DecideFounding` 收口留 P4。24 组用例守住，推演 880。
3. **P3 王位接管**：`KingdomBehCheckKing.execute` 无王分支 + 两工具适配器 + `setKing` 闸门 + `trySetRoyalClan` 受控；带总开关，可一键回退。
4. **P4 宗祧与分宗**：候选池改 KinIndex；事件驱动脏集 + 每年处理 + 每 20 年维护。
5. **P5 Ledger + ViewModel**：事件化账本、DTO v6 迁移、五窗只读 view model。
6. **P6 UI 与性能**：字号 6/7 档、`SuccessionPending` 提示、性能基准。

每阶段一提交，`run-checks` 全绿才进下一阶段；实机验收按 `docs/CHECKLIST_INGAME.md`。

---

## 十二、交接检查表

1. 规则变了 → 先改 `docs/PATRIARCHAL_CONSTITUTION.md`（写条文 + 11.x 修订段），再改代码，再在 `Tools/sim/Program.cs` 加用例。
2. 新取舍 → `docs/DECISIONS.md`，附理由与被放弃的方案。
3. 新数据键 / 新挂接点 → `Code/Constants/DataS.cs` + 本文第七节 + 方案第 5 节。
4. 修了本文第十节的缺陷 → 从表里删掉，并在 `docs/BACKLOG.md` 记一笔。
5. 跑 `Tools/scripts/run-checks.ps1`，结果写进 `.workbuddy/memory/YYYY-MM-DD.md`。
6. 更新 `docs/BACKLOG.md` 状态位与统计行。
7. 打包分发前删 `Tools/{build,sim,ledger-sim}/{bin,obj}`。
