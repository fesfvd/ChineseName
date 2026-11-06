# 宗法 / 继承内核重写：交接说明与设计任务书

> **[已归档 2026-11-06]** 本文件不再维护，仅作历史记录。现行规则见 `docs/PATRIARCHAL_CONSTITUTION.md`，当前状态见 `docs/HANDOVER.md`，实现主线见 `docs/WorldBox「一米_中文名」宗法  继承内核重写方案.md`。

> 状态：**待设计**。本文只做三件事——把现状讲清、把难点摊开、把约束钉死。
> 其中「候选方案」一节是我方草稿，**不是结论**，允许被完全推翻，但推翻必须给出理由。
> 读者：接手设计的架构 Agent；执行仍由原执行 Agent 负责。

## 0 一页纸摘要

| 项 | 内容 |
|---|---|
| 项目 | WorldBox 模组「一米_中文名」（全文明种族版中文名 v2.0，风格切换版） |
| 平台 | WorldBox 0.51.2 + NeoModLoader 1.2.1.1；C# / net6.0；Harmony patch；NML 运行时编译 `Code/**/*.cs` |
| 仓库根 | `E:/Game/WorldBox.God.Simulator/Mods/全文明种族版中文名v2.0（风格切换版）手机可用`（外层），模组根是同名子目录 |
| 核心症状 | 人类王国与氏族宗子**连续由女性继承**；世系图/家谱/本纪/核查页版式与字号不符；分宗零产出 |
| 已定位根因 | 选人层从未真正接管（否决空转）、宗祧锚点被女性登基污染、候选池读脏缓存、绝嗣层有性别软门 |
| 规模 | 41 条问题（Q1–Q41），11 处选人/记录/UI 文件，约 6000 行相关代码 |
| 本文目的 | 让接手方在不读完全部历史的前提下，能给出**一套**可落地的内核设计与迁移计划 |

## 1 现在到底坏在哪（每条都有证据）

### 1.1 继承：四个入口，没有一个是决定者

| 位置 | 现在做什么 | 问题 |
|---|---|---|
| `Code/Patches/KingdomSuccessionPatch.cs:53` `pick_king` | prefix 拦 `SuccessionTool.getKingFromRoyalClan`，我方选不出就放行原版 | 选不出＝原版说了算 |
| `...:75` `pick_from_leaders` | prefix 拦 `getKingFromLeaders`，走 `TrySelectFromLeaders → TryExtinction` | 同上 |
| `...:98` `veto_female_king` | postfix：女性就 `__result = null` | **只否决、不给人选**，上游拿 null 继续选 |
| `...:113` `on_set_king` | 记录锚点；女性不写宗祧锚点 | 王位照旧给她，本纪照记正统 |
| `Code/Utils/ExtinctionFinder.cs:34` | `cityIds = PreferLawfulSex(cityIds, pKingdom, pGender);` 收窄为空则原样回退 | 这是「女性临时执政」的合法通道，也是女帝来源 |

反编译确认的游戏侧行为（`Assembly-CSharp-Publicized.dll`，`ilspycmd` 可复查）：

- `ai.behaviours.KingdomBehCheckKing.execute`：无王 → `clearKingData()` → `findKingFromRoyalClan`；返回 null 时：
  - **单城国**：`capital.removeLeader(); pKingdom.setKing(capital.leader);` —— **绕过全部 patch 点**，女城主照样当王；
  - **多城国**：`checkKingdomChaos` → 每城 `makeOwnKingdom(..., pFellApart:true)`，即裂国。
- `Kingdom.setKing` 是唯一写入口，不校验性别/成年；`trySetRoyalClan()` 会把皇族改成新王族。
- `SuccessionTool.getKingFromRoyalClan` 只看 `Clan.units` + `fitToRule`（同国、`isUnitFitToRule`、非现任王），按年龄与特质排序，**不看性别**。
- `Actor.isUnitFitToRule()` = `isAlive() && isKingdomCiv()`，**不含成年判定**。

### 1.2 实机日志证据（2026-11-06，`Player.log` 1624 行，`[CN_Lineage]` 399 行）

```
[CN_Lineage] 君统不立女：否决原版人选 席玉京（夏王朝），改由旁支、摄政或裂国承接。   ← 同一人同一国，301 次
[CN_Lineage] 五服别族未分宗：没有满五服的合法男性旁支（族=婺州谢家，始祖=16，成员=1）  ← 89 条，成员全是 1
摄理                                                                                  ← 0 命中
```

结论：否决在空转；「摄理」从未落过；分宗池里永远只有宗子本人。

### 1.3 宗祧侧同构

- `PatriarchalSystem.TrySelectClanChief` 选不出 → 返回 false → 原版 `Clan.getNextChief` 挑女性 → `ClanSuccessionPatch` 只把她记进 `DataS.acting_chiefs`，面板上的宗子仍是她（D63 已改成「摄理」分段展示，未解决选人）。
- 分宗候选池：`Code/Lineage/PatriarchalSystem.cs:815` `List<Actor> members = pClan.units;`，同文件 920 行自注「**clan.units 是脏缓存**，刚建族时不可信」。

### 1.4 性能（结构性，不是调参能救）

| 环节 | 现状 | 复杂度 |
|---|---|---|
| 子女查询 | `Code/Utils/KinshipCore.cs:116 TryGetChildIds` 线性扫全部节点 | O(N) / 次 |
| 谱系证明 | `Code/Lineage/GenealogyRepository.cs:40 Prove` 每个候选两遍祖先 BFS | O(N·D) / 次继位 |
| 仓库实例 | `Code/Lineage/GenealogyArchive.cs:22` **每次访问都 `new GenealogyRepository(...)`** | 每次分配 |
| 候选池 | `PatriarchalSystem.CollectCandidates` 遍历 `World.world.units.units_only_alive` 全图活人，每人一次 Prove | O(N·D) |

N≈2000 的王国，一次继位约 10^6–10^7 次字典操作量级；NML 在主线程调用，会直接掉帧。

## 2 待办任务全景

### 2.1 问题台账（41 条，全文见 `docs/ISSUES_2026-11-06.md`）

| 组 | 条目 | 状态 |
|---|---|---|
| 继承选人（最高优先） | Q3 连续传女、Q36 女性照旧即位、Q41 推倒重来 | Q3/Q36 只做了局部（D62），**根因未除** |
| 分宗 | Q1 零分宗（1012 人的族也不分） | D64 只修了世次换算，池子仍空 |
| 宗子记录 | Q2 只剩始祖、Q34 摄理提示语、Q35 同一人两次 | D63/D70 改了展示，未改选人 |
| 家谱窗 | Q10/Q13/Q16/Q37 溢出与不能拖、Q11/Q38 焦点不切换、Q14/Q23 兄弟跳转、Q15/Q18 称谓、Q19/Q30 层栏 | D65/D69 已改，**实机仍复现** |
| 本纪 | Q6 尺寸、Q7 姓名、Q8 压字、Q24 字号、Q39 右缘切字 | D67 已改，Q39 待定位 |
| 核查/宗子表 | Q4/Q5/Q17/Q29/Q33 列序与压字 | D66/D68/D70 已改 |
| 全局视觉 | Q40 字号整体大于原版 | **待改**（`UiPalette` 11/9/8/7，原版约 6–7） |

### 2.2 已完成但未实机的改动（D62–D70）

- D62 君统锚点与城主性别门；D63 摄理分段；D64 五服世次 + 零分宗可观测；D65 家谱焦点/拖动；D66 称谓三件套 + 核查单行；D67 本纪 960×880；D68 斑马纹/悬停/图例；D69 家谱缩卡 + 相对称谓 + 层栏归位。均已提交（`7dc3e0d` 之前）。
- **D70（单行文本按列宽降级）代码与文档已在工作区但未提交**，涉及 `Code/UI/Kit/UiTextFit.cs`（新增）、`KingdomLineageTab.cs`、`ClanHistoryTab.cs`、双语 `Locales/ch.json|cz.json`、`Tools/ledger-sim/{TextFitCases.cs,csproj,Program.cs}`、`docs/{DECISIONS,HANDOVER,BACKLOG,ISSUES}.md`。
- 基线校验：整树编译 0 error / 0 warning CS；推演 800 通过；账本 64 用例 / 1468 断言；资源 451 词库；架构 0 违例；双语各 149 键。

## 3 难点清单（按「难在哪」排序）

### D1 接管点不全，原版仍有旁路
单城国无王时 `KingdomBehCheckKing` 直接 `setKing(capital.leader)`，不经过 `getKingFromRoyalClan`，也不经过 `getKingFromLeaders`。**任何只改这两个入口的方案都会漏。** 需要决定：是 patch 行为体本身，还是在 `setKing` 前后做最终裁决（后者更彻底，但要处理递归与读档）。

### D2 「无嗣」的终局与「国家不能消失」冲突
用户裁决：国除不允许直接销毁，应表现为**国家改名、领主继统（改朝）**。这要求同时处理：法统状态机（None/Provisional/Dynastic）、`royal_clan_id` 迁移、国号生成（已有 `Code/Debug/RealmName.cs` 的 `Derive(usurped:true,…)`）、旧朝在 ledger 的收尾、以及「改朝太频繁会让玩家失去连续感」的节流。

### D3 女帝是三条路径叠加，单点修不住
① 候选池含女性（`SexMatchesLaw` 只在部分路径生效）；② 城主层 `PreferLawfulSex` 收窄为空就回退；③ 宗祧锚点被女性登基污染（`on_set_king` 写 `last_king_*`），导致下一任父系链自断。只删 veto 或只加性别门，都会被另外两条绕过。

### D4 旧档兼容：索引与历史都不存在
新内核需要 `reigned_ids`（一生一次）、`dynastic_anchor`、谱系索引；旧档里这些都没有。必须设计**冷启动反推**：从 `kingdom.king`、`past_chiefs`、`LineageLedger` 现有记录重建，且反推失败时降级而不是崩溃。另外 `GenealogyArchive` 对旧档常缺节点（日志「始祖不在谱系快照里（旧档常见）」）。

### D5 性能与主线程
继承/分宗/绝嗣都在游戏主线程；现在的实现是全图遍历 + 每人两遍 BFS + 每次 new 仓库。目标是把单次继位压到 10^3–10^4 次操作，并保证**每帧零工作**（事件驱动）。

### D6 幼主与辅政：游戏没有这个机制
幼主可即位（宪法 4.2.3 + `isUnitFitToRule` 不含成年），但游戏 AI 会把幼主当普通王；「宗正/太后辅政」只能作为**记录与本纪文案**，不能真的代行王权。设计必须明确这条边界，否则会做出一个假的摄政系统。

### D7 复辟与「一生一次」的边界
退位→复辟、逃亡→夺回、子短命→父再继，这三种在现行代码里**真的会发生**（宪法 5.3.4 只挡上一任）。需要持久化「曾即位」集合，并定义读档、旧档、跨朝时的语义。

### D8 文档与实现漂移
宪法 4.1.2 明确「候选池不得只含当前氏族成员（族籍≠血统）」，而 `docs/SUCCESSION_SPEC.md` 写的候选池是「`Clan.units` 里的活人」；两者冲突，且实现跟了后者。设计前必须先裁决文档，否则新内核会继承同一个错。

### D9 UI 与内核耦合
五个窗（历代宗子 / 世系图 / 传承核查 / 本纪 / 家谱）各自取数、各自排版，字号硬编码在 `UiPalette`（11/9/8/7），原版约 6–7。要求内核输出统一 ViewModel，UI 只做排版；且设计单位缩放（`UiWindow.OpenCardDesign`）下不能出现右缘切字（Q39）。

### D10 分宗频率与脏数据
用户已否决「每 5 年全扫」。需要事件驱动 + 低频兜底，并且候选池必须脱离 `clan.units`。注意：分宗判定依赖世次（宪法 8.5.1 为 1 基），`GenealogyProof.DownDepth` 是 0 基，D64 已用 `LineageRuleCore.GenerationRank` 换算，新设计不得回退。

## 4 用户已裁决的硬约束（不可协商）

1. **男系继承**：人类等非平等种族，王位与宗子只传男性；女性入谱、可作母/配，**无继承权**。
2. **精灵平等**：`SuccessionLaw.Equal` 的种族男女皆可，且都是正常王朝（不是临时执政）。
3. **幼主优先**：前任有亲生儿子（嫡或庶）时，幼主优先级永远高于旁支成年人；只需记录宗正/太后辅政。
4. **嫡庶定义**：嫡＝父为前任且母为首位正式伴侣（`primary_partner_id`，首次确立后不再改）。嫡次子压庶长子。
5. **无嗣终局**：不销毁王国；改国名 + 领主继统（改朝）。只有全国无任何男性时才允许女性 `Provisional` 临时执政，且不改朝、不改族、不写 Founder。
6. **不做自动复辟**：旧朝灭亡即法统结束；不得用同姓/同族/同城/旧 ledger 推断复辟。
7. **一生一次即位**：同一人不得二次即位（读档恢复除外）。
8. **国王与宗子可分离**：王位可落旁支，宗子仍归大宗。
9. **性能**：禁止每帧全图扫描；事件驱动 + 低频兜底。
10. **旧档可用**：不得要求玩家新开档。
11. **视觉**：字号不得大于原版；继承类 UI 复用原版 `KeyValueField` 风格直列。

## 5 候选方案（草稿，可推翻）

```
KinIndex（唯一事实，增量，带 epoch）
  → SuccessionKernel（纯函数：档位/嫡庶/绝嗣/分宗）
  → Effects（唯一写世界：setKing/setChief/DataS/国号/ledger）
  → Ledger → ViewModel → 五窗
```

- 四入口降级为适配器；`setKing` 作为最终裁决点补齐单城旁路。
- 王位八级阶梯：嫡子 → 庶子 → 嫡孙/承重孙 → 其他直系后代 → 兄弟 → 兄弟之子 → 同代堂亲 → 同线宗亲；`Adult` 只作第三键。
- 分宗：脏族标记（换宗子/成年/死亡/建族）+ 每 20 年兜底。
- 详见 `docs/DESIGN_LINEAGE_KERNEL.md`（v2）。**这份文档同样是草稿，允许被重写。**

## 6 设计任务书（交给接手 Agent 的验收口径）

必须产出**一份**中文设计文档，至少包含：

1. **根因结论**：逐条对应第 1、3 节，带 `文件:行号` 或日志片段；不接受「疑似」「可能」。
2. **目标模型**：数据（索引/锚点/法统/曾即位集合）、规则（档位表 + 嫡庶 + 绝嗣 + 改朝 + 复辟）、状态机（法统三态迁移图）。
3. **接口契约**：类名、方法签名、纯函数边界、patch 点与 Harmony 方式、错误/降级语义。
4. **复杂度**：每个查询给 Big-O 与 N=2000 的量级估算；说明缓存失效键。
5. **旧档迁移**：冷启动反推算法、缺数据降级、幂等性。
6. **测试策略**：属性测试不变量清单、与旧实现的差分对拍、实机日志断言。
7. **分期计划**：每期可独立验收、可回滚；注明与 D62–D70 已有改动的冲突点。
8. **风险清单**：至少覆盖 D1–D10，每条给缓解措施。
9. **待裁决项**：不超过 5 条，每条附你的建议与理由。

硬性要求：所有结论必须有代码/日志证据；不得引入与现有宪法并存的第二套规则；不得以「打补丁」代替接管；不写实现代码。
