# 交接文档

> 接手入口，只写现状：现在是什么、哪里没验、下一步。
> 规矩 `AGENTS.md`；规则 `docs/PATRIARCHAL_CONSTITUTION.md`；取舍 `docs/DECISIONS.md`；代码结构 `docs/CODE_MAP.md`；文风 `docs/CHRONICLE_STYLE.md`。
> 过程与逐轮记录在 `docs/archive/HANDOVER_LOG_2026-11.md`，本文不收流水。

## 一、现状（2026-11-20）

- **环境**：WorldBox 0.51.2 + NeoModLoader 1.2.1.1（BepInEx + Harmony）；模组「宗法制」mod.json 2.2.1（GUID `一米_中文名`，不可改）；无预编译 DLL，NML 运行时编译模组目录全部 `.cs`。
- **规则版本**：宪法 **v1.44**（版本表 `docs/constitution/11-tests-revisions.md` §11.6）；账本 DTO **v20**（`LineageLedger.FILE_VERSION = 20`）。
- **已落地（以代码为准，细节见 `docs/CODE_MAP.md`）**：
  - 命名系统：`name_generators/` + `word_libraries/` + `CN_Name*` 引擎，四族风格目录 `naming/style_catalog.json`。
  - 宗法与继承：`Code/Patches/` 55 个 Harmony 补丁（出生/一岁/入族/立族/继承/绝嗣/规模/改朝/谥法/特质/生育寿命等挂接），排序纯逻辑 `LineageRuleCore`（君统/宗祧两用途），绝嗣走 `SuccessionKernel → RebellionPlanner → SuccessionEffects`。
  - 账本与史书：`LineageLedger`（人员/王位/国家档案）、朝界 `DynastyEpochs`、国史 `CountryHistoryReport`、谥法两轴 `TitlingAxes`。
  - 特质系统：`TraitCatalog` 22 个资产（人物 17 + 氏族 5）幂等注册，`TraitLifecycle` 身份对账，门第分档 `PedigreeTierCore`；图标 21 张（构建门 21/21）。
  - 数据键与开关：`DataS` 66 个 const；`LineageRules` 7 个 `ENABLE_*` 开关（分宗/承嗣保护/入继/同姓婚禁/文化接管/兵役法度/城主接管，现全开）。
  - UI：`Code/UI/` 世系图（`ClanLineageWindow`/`ClanLineageCanvas`）、家谱、大宗小宗、氏族史、氏族索引、国史、本纪、王国世系、命名风格等窗口与 `Kit/` 基建。
  - 诊断：反馈收集器随包分发，导出 `ExportRun`/`ExportTables`，`SlowWatch` 计时，`YearlyPerfDump` 年度采样。
- **静态门禁（2026-11-20，日志 `_tmp/run-checks-chain-revert.log`）**：`run-checks` **all checks passed**——build 0/0、继承推演 5213 通过 0 失败、ledger 286 cases / 5587 assertions、naming-sim 7858、runtime-sim 52290、trait-icons 21/21、name-quality 0 error 27 warning、vanilla-contract 113 处全部一致、doc-hygiene OK、architecture 0。
- **运行中状态**：`Code/Diagnostics/YearlyPerfDump.cs` 的 `ENABLED = true`（性能采样中，验完要关）。

## 二、哪里没验

静态通过 ≠ 实机通过：编译、推演、对象替身不证明 Harmony 时序、prefab 与真实鼠标/触控。

- **2026-11-18 起的批次全部待实机**：氏族统计补齐（T-20261120-010：档案窗加传世/国君/太守/存续时间/门第最高，族史页签加存续时间/门第最高）、焦点链悬停与范围口径（D201/D202：纯悬停驱动、移开全暗、亮整支后代）、称谓口径（T-20261120-003）、窗口补间自愈（D199）、定谥两轴（D196/D200）、分宗换轴（D198）、承嗣入继（D195）、生育与寿命（T-20261119-011）、改朝换代/空悬出路/国史记年（D191/D192/D194）——各项「实机要看」清单见对应 D 文件的验收节与任务卡，此处不重复。
- **2026-11-17 及更早的未验项不再逐条罗列**：当前验收单 `docs/CHECKLIST_INGAME.md`，历史轮次在 `docs/audit/ingame/`。
- **静态回答不了的问题**：女性继承（Q41）、分宗次数、宗子表——只能长局实测。

## 三、已知边界（开放中）

- 2000 年以上长局卡死：根因未闭环（症状止于原版页签空 `LocalizedText` 激活抛异常拖死主循环，需目标档副本可控复现）。
- 无血亲异姓承统时旧战争不解除、播报仍用开战国名：D190 方向已定、四项口径未定，**暂不实施**。
- name-quality 27 条 warning 为既存基线，非回归。
- 旧档同名双族、族姓不一致**不追溯修正**（D137），新档不受影响。

## 四、下一步

1. 实机验收当前批次：按 `docs/CHECKLIST_INGAME.md` 逐条打勾（先小验、后长局），失败项回对应层修。
2. 采样收尾：验完把 `Code/Diagnostics/YearlyPerfDump.cs` 的 `ENABLED` 改 false。
3. 复验实机反馈项（D84–D95，玩家报过的症状）。
4. 跑 500 年长局留档审计：女性继承、分宗次数、宗子表（存档交 `docs/audit/` 脚本核对）。
5. 内测首轮：打包（`release-pack`）→ 反馈收集 → 分诊。
6. 学习检查 due：跑一轮 `learning-curator`。
