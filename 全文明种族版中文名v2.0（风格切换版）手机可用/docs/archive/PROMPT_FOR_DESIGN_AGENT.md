# 发给设计 Agent 的提示词（可原样复制）

> **[已归档 2026-11-06]** 本文件不再维护，仅作历史记录。现行规则见 `docs/PATRIARCHAL_CONSTITUTION.md`，当前状态见 `docs/HANDOVER.md`，实现主线见 `docs/WorldBox「一米_中文名」宗法  继承内核重写方案.md`。

```
你是资深游戏系统架构师，擅长「在不可改的第三方引擎上做制度层接管」，有 Unity/C#、Harmony 补丁、
存档兼容与性能优化经验。现在请你为 WorldBox 模组「一米_中文名」重写宗法/继承内核，
产出一份可执行的设计方案。**只做设计，不写实现代码，不改仓库文件。**

## 一、项目与档案

模组根目录（下称 MOD）：
`E:/Game/WorldBox.God.Simulator/Mods/全文明种族版中文名v2.0（风格切换版）手机可用/全文明种族版中文名v2.0（风格切换版）手机可用`

技术栈：WorldBox 0.51.2 + NeoModLoader 1.2.1.1；C# / net6.0；Harmony；NML 在运行时编译 MOD 下所有 .cs（包括 Tools/）。
反编译工具：`C:/Users/lz/.dotnet/tools/ilspycmd.exe`；游戏程序集：
`E:/Game/WorldBox.God.Simulator/worldbox_Data/StreamingAssets/mods/NML/Assembly-CSharp-Publicized.dll`。

必读（按顺序）：
1. `MOD/docs/PATRIARCHAL_CONSTITUTION.md`（宗法宪法 v1.2，约 1400 行，规则的唯一权威）
2. `MOD/docs/SUCCESSION_SPEC.md`（实现规格，注意它与宪法可能有冲突，需你裁决）
3. `MOD/docs/HANDOFF_LINEAGE_REWRITE.md`（交接说明：现状、证据、难点 D1–D10、任务书）
4. `MOD/docs/ISSUES_2026-11-06.md`（41 条问题台账 Q1–Q41，含实机截图结论）
5. `MOD/docs/DESIGN_LINEAGE_KERNEL.md`（执行方的候选方案草稿，**允许推翻**）
6. `MOD/AGENTS.md`（工程约定与 9 条不变量）
7. 代码：`MOD/Code/Lineage/*`、`MOD/Code/Patches/KingdomSuccessionPatch.cs`、
   `MOD/Code/Patches/ClanSuccessionPatch.cs`、`MOD/Code/Utils/ExtinctionFinder.cs`、
   `MOD/Code/Utils/KinshipCore.cs`、`MOD/Code/Utils/LineageRanker.cs`、`MOD/Code/Utils/LineageRuleCore.cs`、
   `MOD/Code/UI/KinWindow.cs`、`MOD/Code/UI/ClanLineageCanvas.cs`、`MOD/Code/Debug/LineageReport.cs`

## 二、要解决的问题（症状 + 已定位根因）

1. 人类王国与氏族宗子连续由女性继承。三条路径叠加：候选池含女性；`ExtinctionFinder` 城主层性别软门
   收窄为空就回退；宗祧锚点被女性登基污染（`on_set_king` 无条件写 `last_king_*`），下一任父系链自断。
2. 否决在空转：`veto_female_king` 只把 `__result` 置 null、不给人选，实机日志同一人同一国被否决 301 次。
3. 分宗零产出：89 条日志全为「成员=1」，候选池读 `clan.units`（脏缓存），世次换算已修但池子是空的。
4. 无嗣终局错误：宪法要求「不销毁王国，改国名 + 领主继统（改朝）」，现有代码走销毁/裂国。
5. 同一人可二次即位（退位→复辟、逃亡→夺回、子短命→父再继）。
6. 性能：全图遍历 + 每个候选两遍祖先 BFS + 每次访问 new 仓库，单次继位 10^6–10^7 次操作，主线程掉帧。
7. UI：五个窗各自取数、字号硬编码 11/9/8/7（原版 6–7），设计单位缩放下出现右缘切字。

## 三、不可协商的硬约束（用户已裁决）

1. 男系继承：非平等种族，王位与宗子只传男性；女性入谱、可作母/配，无继承权。
2. 精灵平等：`SuccessionLaw.Equal` 种族男女皆可，且都是正常王朝。
3. 幼主优先：前任有亲生儿子（嫡或庶）时，幼主永远优先于旁支成年人；只记录宗正/太后辅政，不做真实摄政机制。
4. 嫡庶：嫡＝父为前任且母为首位正式伴侣（`primary_partner_id`，首次确立后不再改）；嫡次子压庶长子。
5. 无嗣：不销毁王国；改国名 + 领主继统（改朝）。全国无任何男性时才允许女性 `Provisional` 临时执政，
   且不改朝、不改族、不写 Founder。
6. 不做自动复辟：旧朝灭亡即法统结束，不得用同姓/同族/同城/旧 ledger 推断复辟。
7. 一生一次即位（读档恢复除外）。
8. 国王与宗子可分离：王位可落旁支，宗子仍归大宗。
9. 禁止每帧全图扫描：事件驱动 + 低频兜底（用户已否决「每 5 年全扫」）。
10. 旧档必须可用，不得要求新开档。
11. 视觉：字号不得大于原版；继承类 UI 复用原版 `KeyValueField` 直列风格。

## 四、你必须先验证的事实（不要凭印象）

- 单城国无王时，`KingdomBehCheckKing` 直接 `setKing(capital.leader)`，绕过所有选人 patch。
  → 只改 `getKingFromRoyalClan` / `getKingFromLeaders` 一定漏。请自行反编译确认并给出接管点建议。
- `Actor.isUnitFitToRule()` 不含成年判定；`Kingdom.setKing` 不校验性别/成年，且内含 `trySetRoyalClan()`。
- `Code/Lineage/GenealogyArchive.cs` 的 `Repository` 属性每次访问都 new；`KinshipCore.TryGetChildIds` 是 O(N) 线性扫。
- 宪法 4.1.2「候选池不得只含当前氏族成员」与 `SUCCESSION_SPEC.md`「候选池＝`Clan.units`」冲突，请裁决并说明依据。

## 五、交付物（一份 Markdown，中文，≤ 6000 字，表格优先）

1. 根因结论：逐条对应症状，带 `文件:行号` 或日志片段。
2. 目标模型：数据结构（索引、锚点、法统、曾即位集合）、规则表（王位阶梯 + 嫡庶 + 绝嗣 + 改朝 + 复辟）、
   法统三态（None/Provisional/Dynastic）迁移图。
3. 接口契约：类名、方法签名、纯函数边界、patch 点与 Harmony 方式、失败降级语义。
4. 复杂度：每个查询给 Big-O 与 N=2000 的估算；说明缓存键与失效条件。
5. 旧档迁移：冷启动反推算法（从 king/past_chiefs/LineageLedger 重建）、缺数据降级、幂等性。
6. 测试策略：属性测试不变量清单、与旧实现差分对拍、实机日志断言（例如「否决」计数必须为 0）。
7. 分期计划：每期可独立验收、可回滚，并注明与已完成改动 D62–D70 的冲突点。
8. 风险清单：覆盖交接文档 D1–D10，每条给缓解措施。
9. 待裁决项：不超过 5 条，每条附你的建议与理由。

## 六、纪律

- 不得修改仓库任何文件；只输出设计文档正文。
- 不得引入与宪法并存的第二套规则；先裁决冲突，再设计。
- 不得用「打补丁」代替接管；不得写「视情况而定」而不给判定条件。
- 所有论断必须有代码或日志证据；无法验证的，明确标注「未验证」并给出验证方法。
- 若你认为候选方案（`DESIGN_LINEAGE_KERNEL.md`）方向错误，请直接推翻并说明理由，不要兼容它。
```
