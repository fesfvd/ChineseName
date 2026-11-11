<!-- IDC:BEGIN -->
## IDC: Mandatory Agent Workflow

This project uses Intent-Driven Coding (IDC). You MUST apply these rules to every actionable request within the user's authorized scope.

1. **Capture before work.** Before investigating or editing, read the project-root `IDC.md` and run `idc start --project . --summary "<request>"` from the project root. Inside DeepSeek Harness, the `idc_start` tool performs the same capture as `idc start` using the session's project. Retain the returned `record_id`; include its state, scenario labels, and outstanding obligations in your first work report. If neither plugin capture nor CLI capture succeeds, report the setup gap; you MUST NOT claim the request was recorded.
2. **Promote and shape.** Before substantive investigation, a material decision, or implementation, run `idc promote --project . --record <record-id>` or use `idc_promote`. Before implementation, record the goal, scope, acceptance criteria, and impact through `idc shape` or `idc_shape`; separate explicit intent, repository facts, defaults, and open decisions. Use the same record for follow-ups to the same task.
3. **Ground and route.** Inspect current source, configuration, and tests before deciding changes. Use `AGENTS.md` for architecture, `AI_ENGINEERING_PLAYBOOK.md` for detailed workflow, and the smallest sufficient route in `SQUADS.md`. Load relevant Skills on demand; the user need not name them. Preserve unrelated workspace changes.
4. **Maintain the record.** Use IDC commands/tools to record material changes and evidence. `.idc/work-items/<record-id>/events.jsonl` is authoritative; cards and indexes are generated views. You MUST satisfy current dynamic obligations before gated actions or closure; never bypass a hard block or hand-edit generated state to imply success.
5. **Prove completion.** Run fresh verification appropriate to the change, record evidence against acceptance criteria, and close the record with an explicit outcome. You MUST NOT claim completion, correctness, or readiness without evidence; report failed or skipped checks and remaining limitations.
6. **Respect authorization.** Ask only for material unresolved decisions. Commit, push, PR creation, deployment, production writes, paid calls, external submissions, and destructive actions require explicit authorization for that effect. An IDC record or permission entry does not grant authorization.
7. **Learn at checkpoints.** Run `idc learn-check --project . --json`. Keep `quiet` quiet; route `learning-curator` only when `due`. Apply learned changes to durable guidance only after explicit human disposition.

Use the project root as `--project` when working elsewhere. Read `IDC.md` and its references for details needed by the current task; these entry rules apply before those details are loaded.
<!-- IDC:END -->

# 工程手册

WorldBox 模组「中文名宗法制」的工程约定。

接手先看 `docs/HANDOVER.md`：路径、当前状态、进度、未验证项都在那里。
本文件统一维护长期工程约定、路径、开发流程与已知陷阱，已合并外层 `.workbuddy/memory/MEMORY.md` 的有效内容。功能进度与验证结果放在 `docs/HANDOVER.md`，不再维护第二份长期规则。

**对话约定**：每次回复开头以「一号」称呼用户。

**开工约定（2026-11-09 订正，之后必须遵守）**：

1. 用户的话是线索，不是需求。动手前先把他的话翻译成**目标 / 范围 / 验收标准**，列给用户确认。
2. 未确认前只做只读侦察（读文件、跑只读工具），不改代码、不建工具、不写文档。
3. 会改代码/文档/配置的任务先建卡（`.workbuddy/tasks/`），卡里先写意图与验收，再写实现。
4. 不擅自扩大范围：用户没点名的选项，列出来让他选，不代替他决定。
5. 汇报先给结论与证据（工具原始输出），再给解释。

## 代码原则（改任何代码前先读）

违反其中一条，代码不算完成。

1. **先读懂再改**。读完目标文件与整条调用链。顺序固定：宪法 → 纯逻辑 → 内核 → 挂接 → UI。禁止边猜边试。
2. **单一事实源**。数据键只在 `DataS`，规则只在规则层，色号字号只在 `UiPalette`，条文只在宪法；文档同理：规则→宪法、现状→HANDOVER、理由→DECISIONS、工程规矩→本文件。其余只引用，不复制。
3. **纯逻辑不碰游戏**。不引用 `Actor` / `Clan` / `Kingdom` / Unity；能被 `Tools/sim` 直链才算纯逻辑。
4. **改在根因层**。禁止在症状处加特判、空值兜底、`if (特殊ID)`。修不动就登记未决项并用显式开关隔离，不伪装成已修。
5. **改完整，不多改**。只碰必要文件；调用方、旧档迁移、UI 文案、推演用例、文档一次对齐，不留半截兼容层。
6. **证据先于结论**。先写用例再改代码；改完 `run-checks` 必须 0 error 0 warning；没进游戏只写「待实机」。
7. **幂等可重入**。`Initialize()`、补丁、快照、落账重复执行结果不变；状态变化走显式事务或版本号。
8. **旧档是契约**。数据键只增不改语义；升级配显式迁移；缺字段按哨兵处理。
9. **写得干净**。热路径先算复杂度，能查表不遍历，不做多余分配；一个函数只做一件事；重复三次才抽公共层；修完删掉死代码与过期文档。
10. **先查原版再判行为**。涉及原版类型、private 成员、事件时序、Harmony 目标时，先 `python Tools/scripts/vanilla.py show <Type|Type.Member>` 读反编译实现（源码 `E:/Game/源码/Assembly-CSharp/`），再用 `find/callers/callees/impact` 确认真实调用面。禁止只凭日志、存档或记忆反推原版行为；`vanilla.py check` 保证 `AccessTools` 目标仍存在（见 `docs/reference/VANILLA_SOURCE.md`）。

---

## 一、这是什么

- 游戏：WorldBox 0.51.2，加载器 NeoModLoader 1.2.0.1（BepInEx + Harmony）。
- 模组形态：**没有预编译 DLL**。NML 在运行时编译模组目录下全部 `.cs`（含 `Tools/`；本地工具需条件编译隔离），所以任何语法错误都只会在启动日志里炸。
- 代码组织：每个功能是一个 `IPatch` 实现，`ModClass.OnModLoad` 反射扫描并逐个 `Initialize()`，不需要注册。
- 两套东西叠在一起，别混：
  - **命名系统**（原有）：`name_generators/*.json` + `word_libraries/**/*.txt` + `CN_Name*` 引擎；
  - **宗法系统**（新增）：姓氏、氏族、继承、规模，全部靠 Harmony patch 游戏本体。

## 二、目录

```
Code/                     运行时编译的源码
  Constants/DataS.cs      所有自定义数据键（禁止在别处硬编码字符串键）
  Constants/LineageRules.cs 规则开关（规模、成人优先、绝嗣立后、裂国）
  Utils/LineageRuleCore.cs 继承排序纯逻辑（不引用游戏类型）
  Utils/LineageRanker.cs   把 Actor 适配成 HeirCandidate
  Utils/ExtinctionFinder.cs 绝嗣立后：女系后代 → 孙辈 → 本国城主
  Utils/KinUtils.cs        亲属与姓氏读写
  Patches/*.cs             Harmony 补丁
  UI/ClanPanelUi.cs        原版字体/配色/统计行 prefab 封装
  Utils/KinshipCore.cs      人员谱系与亲等纯逻辑
  Utils/ClanLineageGraph.cs 始祖完整后代 DAG
  Utils/ClanLineageLayout.cs 可靠父母边分层与稳定布局
  Debug/LineageLedger.cs    世界共用人员档案、王位流水与国家档案（DTO v14）
  Debug/DynastyEpochs.cs    从 accessionKind 派生朝界（本朝/全史）
  Debug/CountryHistoryReport.cs 国家史只读模型（存续、沿革、关系、终局）
  Patches/KingdomEndPatch.cs 国家终结唯一源头钩子（removeObject 快照）
  UI/ClanHistoryTab.cs      页签、独立历代表与定位入口
  UI/ClanLineageCanvas.cs   独立画布、手势、搜索与可视头像池
  UI/CountryHistoryWindow.cs 国家史详情与往昔之国目录
Locales/ch.json, cz.json  繁体 / 简体文本（ch=繁，cz=简）
name_generators/          命名模板（default 必加载，W_西幻 / 中式西幻 为覆盖层）
word_libraries/default/   词库，文件名即词库 ID（<id>@<风格>.txt 是风格变体，运行期按当前风格解析）
Tools/build/              编译校验工程
Tools/sim/                规则、亲等、图模型与布局推演
Tools/ledger-sim/         真实账本持久化/生命周期回归（LEDGER_SIM 隔离）
scripts/verify-ledger.ps1 独立账本回归入口
Tools/scripts/            校验脚本；collect-feedback.ps1 / triage-feedback.ps1 为内测反馈收集与分诊
docs/                     宪法、交接、代码地图、决策、临时验收单；reference/ 参考资料；archive/ 历史；文档归属见本文件第十节
```

## 三、构建与校验

在模组根目录执行：

```powershell
Tools/scripts/run-checks.ps1          # 全量：整树编译 + 规则/图推演 + 账本回归 + 资源 + 原版契约
Tools/scripts/run-checks.ps1 -Verbose # 推演时打印每条用例
Tools/scripts/verify-build.ps1        # 只编译
Tools/scripts/validate-assets.ps1     # 只校验资源
```

前置条件（缺一不可，只在本处维护）：

- 需要 **.NET 6 SDK**：`verify-build` 与 `Tools/sim`、`Tools/ledger-sim` 都编译到 `net6.0`。
- 模组目录必须位于 `<游戏根>/Mods/` 下：`ModBuildCheck.csproj` 从工程位置向上四级推算游戏根，11 个游戏 DLL 全走这条相对路径解析。
- 游戏根不在默认位置（或模组不在 `Mods/` 下）时，用 `Tools/scripts/verify-build.ps1 -GameRoot <游戏根>` 覆盖；`run-checks.ps1` 目前不透传该参数，非默认布局要单独跑 verify-build。

四条硬性要求：

1. `verify-build` 必须 0 error、0 warning。警告也是问题，别习惯性忽略。
2. `succession-sim` 必须全绿。它链接的是 `Code/Utils/LineageRuleCore.cs` 本体，不是副本。
3. `ledger-sim` 必须全绿；链接真实账本源码，游戏对象替身不能复制被测逻辑。独立运行 `scripts/verify-ledger.ps1`。
4. `validate-assets` 必须 OK。新增词库/模板/文本后及时检查命名资源、双语键及 UI 实际引用键。

工具总目录（谁在什么时候跑、完整参数、输出位置、已知盲区）见 **`docs/TOOLS.md`**；本节只列硬性门禁，不重复工具细节。

`run-checks` 末尾还有一步 `vanilla-contract`：用 `python Tools/scripts/vanilla.py check --soft` 校验 `Code/` 里每一处 `AccessTools.Method/Property/Field` 的目标在反编译源码里仍存在、参数个数对得上。源码树不存在时该步自动跳过（不是硬门），但改过原版挂接后必须手动跑一次并看到「全部一致」。**原版实现以反编译源码为唯一事实源**，不凭日志/存档猜。

`ModBuildCheck` 按 NML 的口径编译**整个模组目录**（`**\*.cs`，排除 `bin/obj`），不只是 `Code/`：游戏里 NML 编译的就是整棵树，放在 `Tools/` 下的 `*.cs` 也会被一起编进去。所以纯本地工具工程的源码必须用条件编译宏隔离，见第八节。

`Tools/Test-NameQuality.ps1` 是命名质量的权威入口：复刻 `CN_NameTemplate`/`CN_NameGeneratorAsset` 的取词与洗牌逻辑，按 `Tools/name_quality_rules.json` 判定，输出 `Tools/audit/name_quality_*.md/.json` 与样本 CSV，有 error 时退出码 1（`-Strict` 连 warning 一起判失败）。`run-checks.ps1` 的 `name-quality` 步以 50 样本跑它（输出 `_tmp/name_quality`，只看 error）；全量与 `-Strict` 仍手动跑。`Tools/ValidateNameResources.ps1`、`Tools/SimulateNames.ps1` 是早期脚本，保留作参考，**不再是权威**。

打包分发给玩家前，删掉 `Tools/build/bin`、`Tools/build/obj`、`Tools/sim/bin`、`Tools/sim/obj`、`Tools/ledger-sim/bin`、`Tools/ledger-sim/obj`（`Tools/.gitignore` 已列出）。

分发版用 `Tools/scripts/pack-release.ps1` 打：按白名单收 `mod.json`、`icon.png`、`default_config.json`、`LICENSE`、`Code/`、`Locales/`、`name_generators/`、`word_libraries/`，输出到 `E:\Game\输出mod\中文名<版本>（宗法制）-workshop-<时间戳>\`（干净模组目录 + zip + `files.sha256.json` 清单，`-NotesFile` 可附发布说明，`-WithChecks` 先跑 run-checks）。规矩：

1. **输出绝不能放进 `Mods\`**：NML 递归扫描每个 `mod.json`，同 GUID 只留一份，会把分发版与开发版混载（同 D46）。
2. **只打 run-checks 全绿后的代码**；分发版内容以白名单为准，`Tools/`、`docs/`、`scripts/`、`_probe/`、`_tmp/`、`.git/` 一律不进包。
   唯一例外是 `反馈收集器/`：`Feedback.cmd` 与 `collect-feedback.ps1` 随包分发，供测试者一键生成反馈包（不是 `.cs`，不参与 NML 编译）。
3. PS1 脚本含中文必须存成 **UTF-8 带 BOM**，否则 PS5.1 按 ANSI 码页解析、中文串直接切碎语法；读无 BOM 的 JSON（如 `mod.json`）要显式 `-Encoding UTF8`。
4. 版本号以模组根 `mod.json` 的 `version` 为单一来源（当前 2.1），脚本只改暂存副本。

## 四、架构地图

命名链路：

```
Actor.getName()  →  ActorNamePatch（定姓 + 调生成器）
                 →  CN_NameGeneratorLibrary.get($"{asset.id}_name")
                 →  CN_NameTemplate（{} 词库 / <> 必填词库 / $$ 参数 / ## 原文）
                 →  WordLibraryManager（按文件名取词；先试 id@当前风格，缺失回退基础 id）
```

宗法链路：

```
出生     PatriarchyPatch  记 father/mother、入族、父系（或母系）家族
一岁     ActorAgeNamePatch 入父族、对齐族姓（旧档修复用）
入族     ClanLineagePatch  族姓归一（含建族瞬间已入族者）；立族时收直系三代
立族     ClanFoundingPatch 成年无族：归宗 → 入别支 → 别子立族（原版只处理统治者）
继承     KingdomSuccessionPatch / ClanSuccessionPatch
         → LineageRanker → LineageRuleCore（纯规则）
绝嗣     SuccessionKernel → RebellionPlanner → SuccessionEffects；规则仅见宪法 11.18（含新任清君侧）
         判「是否让诸城自立」是内核的显式决策（11.11），不是回退原版；也不允许国除销毁（宪法 11.9）
规模     ClanSizePatch     24 / 48 / 96，无特质兜底 48
```

## 五、不变量（改代码不能破）

1. **姓终身不变**：`chinese_family_name` 只在命名时写入，之后只有族姓可以覆盖。
2. **同族同姓**：任何 `setClan` 到有族姓的氏族，姓氏必须被族姓覆盖。
3. **族姓由始祖定**：只能从 `founder_actor_id` / 宗子 / 成员顺序推导一次，之后写死在 `chinese_clan_surname`。**禁止**再按「列表第一个成员」实时取。
4. **继承共用核心、区分用途**：两边都走 `LineageRuleCore`，按 D22 区分君统（`Kingship`）与宗祧（`ClanHeadship`），不得误改为完全相同档位；皇家氏族同步例外按 D21。合格子女不得被成年远亲越过，详细档位以规则代码与规格为准。
5. **继承由内核决定，不回退原版**：picker 返回空不得放行原版任选；王位与宗祧后续按宪法 11.9 / 11.18 显式决定。
6. **数据键只能来自 `DataS`**：拼字符串迟早拼错，而且没法全局搜。
7. **补丁必须幂等**：`Initialize()` 可能被重复调用（Reload），不要在里面叠加状态。
8. **族属按种族**：父系随父、母系随母；只有平权种族（精灵）按法理层级选边。出生与一岁结算必须共用 `ResolveLineParent`。
9. **绝嗣不交原版、不国除**：执行顺序、一次门及城市归属以宪法 11.18 为准；ExtinctionFinder 只作证据来源，生产决定归内核。

## 六、代码总纪律

已并入文件开头「代码原则」（9 条），此处不重复。后文各节的流程条目是这些原则的落地细则。

## 七、Harmony 约定

- 不在模组里直接调用游戏的 **private** 方法。编译引用的是 `Assembly-CSharp-Publicized.dll`（成员全 public），运行期是真实程序集（private），直接调用会在运行时报 `MethodAccessException`。要碰私有方法就 `AccessTools.Method(typeof(X), "name")` + prefix/postfix。
- prefix 返回 `false` 表示跳过原方法；此时必须自己把 `__result` 填好。
- 只在必要处用 transpiler；本模组只有僵尸/骷髅改名一处。
- 补丁失败会被 `ModClass` 捕获并写日志，不会崩游戏——所以**改完要看日志**，静默失败比崩溃更难查。

## 八、已知陷阱

| 陷阱 | 说明 |
|---|---|
| `created_time` 不是年龄 | 原版排序用创建时间；成年后才刷出的角色会被当成最年轻。我们的排序改用 `getAge()`。 |
| `List.Sort` 不稳定 | 原版连续多次整表排序，同键元素次序会被打乱。 |
| `royal_clan_id` 会被清零 | 旧皇家氏族灭绝时 `execute` 末尾清 -1，会把刚设的新王朝抹掉。已用 `trySetRoyalClan` 补回。 |
| 氏族成员列表是脏缓存 | `setClan` 只置脏标记，`units.Count` 不会立刻变。批量收族必须自己计数。 |
| 国王可能没有氏族 | `setKing` 时 `trySetRoyalClan` 会跳过无氏族的国王，下一 tick 才立族。 |
| 族属方向 | 父系随父、母系随母，不看爵位；只有精灵（平权）按法理层级，女王子女才入母族。 |
| 无王朝阶段 | `royal_clan_id` 为 -1 时，原版绕过 `getKingFromRoyalClan` 直接调 `getKingFromLeaders` 掷骰，两个入口都要接。 |
| 建族时的族姓时机 | `ClanManager.newClan` 内部先 `convertFamilyToClan` 再返回，我们的族姓是 postfix 才写，所以这批子女必须在 `CollectFounderLine` + `NormalizeOne` 里补改姓。 |
| 继承性别方向 | 由种族决定：`elf` 平权、带 `matriarchy` 的种族女系、其余父系。平权种族即使文化随机到 `patriarchy` 也不翻转。 |
| 氏族上限 | 满员后旁支不入族，由 `ClanFoundingPatch` 在成年时归宗或另立别支；族长的子女不占名额。 |
| 窗口页签注入 | 入口用 `ClanWindow.showStatsRows`（ClanWindow 自己的 override），不要 patch 基类 `startShowingWindow`，会波及其他元窗口。 |
| 页签容器 | `WindowMetaTabButtonsContainer` 没有 LayoutGroup，克隆页签必须手动摆位；`_tabs` 是私有字段，要反射塞。 |
| 布局组件冲突 | 一个物体只能有一个 LayoutGroup。切换行用 `HorizontalLayoutGroup`，不要复用竖排容器再加横向组件。 |
| 原版统计行 | 表格行用 `Resources.Load<KeyValueField>("ui/KeyValueFieldStats")`，与统计页同一套 prefab，不要自绘。 |
| 文本框比一行矮就整块不画 | `UiKit.Label` 用 `verticalOverflow=Truncate`。UGUI 的 `TextGenerator` 在 Truncate 下「连一行都放不下」时生成 **0 个顶点**：`Text` 对象在、`bounds` 在、`alpha=1`、`cull=false`，画面上一个字都没有，只能靠截图发现。矩形高至少给到字号 ×1.3（本项目现有能显示的最低是 1.375 倍）。2026-11-10 往昔之国宽窗三列值整片空白即此因（标签 16 高 / 14 号、值 20 高 / 16 号）。 |
| 两套坐标方向 | `UiKit.TopLeft` 的 pY **向下为正**；`UiKit.TextAt` 内部是 `AnchoredText(pX, -pY)`，即 pY **向上为正**。混用会把整行文本推到上一行。表格类布局统一走「先 TextAt(…,0,0) 再 TopLeft」的落位封装。 |
| 模组目录下任何 .cs 都会进游戏编译 | NML 编译模组目录下所有 `.cs`，含 `Tools/` 与 `_tmp/`——缓存/镜像目录**不能**放模组里（`vanilla.py` 镜像已改到 `%LOCALAPPDATA%\ChineseName\vanilla-src`；2026-11-09 实测：2443 个反编译 .cs 放进 `_tmp/vanilla-src` 后整树编译失败）。本行后半段仍适用：本地工具若声明了同名游戏类型（`Actor`、`Clan`、`World`、`ModClass`…），会压过引用程序集里的类型，`Code/` 随即全线报「不存在该成员」。这类源码必须整体包在 `#if <宏> … #endif` 里，并在自己 csproj 里 `<DefineConstants>$(DefineConstants);<宏></DefineConstants>`；`Tools/ledger-sim/` 用 `LEDGER_SIM`。 |

## 九、交接与验证

交接清单、进游戏验证项、路径与当前进度统一在 `docs/HANDOVER.md`，本文件不重复维护。
改完代码按交接文档的实机清单与交接检查表执行。

## 十、接手顺序与文档归属

权威文档只有三份：

| 文档 | 唯一职责 |
|---|---|
| `AGENTS.md` | 工程规矩、代码纪律、构建校验、架构与陷阱 |
| `docs/PATRIARCHAL_CONSTITUTION.md` | 游戏规则唯一源（条文与修订段） |
| `docs/CHRONICLE_STYLE.md` | 史书文风与句式唯一源（称谓、纪年、条目形态、去重、禁用）；成文句子以它为准 |
| `docs/HANDOVER.md` | 当前状态、未决项、下一步 |

不是规则源：`docs/DECISIONS.md` 只记取舍与理由；`docs/CODE_MAP.md` 只记结构与挂接点，以代码为准；`docs/TOOLS.md` 只记工具入口与用法，以脚本头为准；`docs/CHECKLIST_INGAME.md` 是本轮临时验收单，验收完归档；`docs/reference/` 是参考资料，代码为准；`docs/archive/` 是历史，**不要据此实现**。

接手顺序：`docs/HANDOVER.md` → 本文件 → 宪法 → `docs/CODE_MAP.md`（定位代码）→ 需要推翻旧取舍时查 `docs/DECISIONS.md`。
改规则先改宪法，再改代码与推演；改现状只改 HANDOVER；新取舍进 DECISIONS；工程规矩只进本文件；**改任何成文句子先改 `CHRONICLE_STYLE.md`**。同一件事只写一处，其余用链接。

- 仓库/命令工作区（=模组根，已单层化）：`E:/Game/WorldBox.God.Simulator/Mods/ChineseName/`。`Code/`、`Tools/`、`docs/` 均相对本根。
- 模组的中文显示名由 `mod.json` 承载（当前「中文名宗法制」；GUID `一米_中文名`），目录名用英文不影响游戏内显示。
- 游戏根：`E:/Game/WorldBox.God.Simulator/`。
- 反编译源码：`E:/Game/源码/Assembly-CSharp/`；工程 `E:/Game/源码/Assembly-CSharp.sln`，说明 `E:/Game/源码/CLAUDE.md`。查询/索引/契约校验用 `python Tools/scripts/vanilla.py`，见 `docs/reference/VANILLA_SOURCE.md`。

## 十一、工具调用与开发效率

### 任务自适应强度（用户明确纠正，2026-11-09）

- 先按影响范围、风险与不确定性决定工作强度。小事立即整理或定点修改；重任务、跨层变更与高风险行为才增加调查、评审和验证。不能把每个请求都升级为完整工程流程。
- 纯交接、状态整理、记住偏好、小幅文档修正：复用已知上下文与仍适用的验证，只读必要文件、更新必要内容；不因流程自身另起任务卡、重复审批、拉小队或制造多份报告。用户明确要求记住纠正时，直接更新现有规则，不另走一轮工程收口。
- 全量核验必须有充分且具体的理由，执行前说明“什么变化使哪些已有证据失效，为什么定向检查不够”。跨模块运行逻辑/公共契约变化、相关失败尚未定位、发布门禁或用户明确要求可以构成理由；仅仅交接、换会话、修改日期/文档、想获得新鲜输出不构成理由。
- 校验从最小充分范围开始；通过且没有新变化、失败或未解风险时停止。引用已有结果要注明时间与覆盖边界，不将旧结果冒充刚运行。
- 本条落实用户直接指令，优先于本仓库及 Skill 中无条件建卡、全量复跑、重复落盘的通用步骤。不能以“遵守流程”为理由扩大简单任务。

- 首次读写目标前用 `pwd`、`realpath` 或 `rg --files` 确认路径；2026-11-07 起仓库根与模组根合一（双层同名目录已拆除），不反复猜路径。
- 修改前读完整目标文件和相关接口，按“数据模型 → 纯逻辑测试 → 游戏挂接 → UI → 文档”分阶段成批编辑，避免边读边反复改同一小段。
- 同阶段完成连贯修改后运行一次针对性校验；结构变更及时跑 build/sim。通过后仅在新改动、失败或未解问题需要时重跑。
- 跨 shell 调 PowerShell 默认用 `powershell -NoProfile -ExecutionPolicy Bypass`（5.1 必然存在，脚本须兼容 5.1）；PowerShell 7.6.9 便携版自 2026-11-10 起位于 `C:\Users\lz\Tools\PowerShell\7\pwsh.exe` 并已加入用户 PATH，**新进程**可直接用 `pwsh`，DSH 等常驻进程重启前仍继承旧 PATH、实际引擎以 `$PSVersionTable` 为准。已验证绝对路径可用 `-File`；中文路径跨 shell 乱码时在 PowerShell 内定位入口再调用，不重复失败参数。
- 工具失败先读错误、检查是否部分写入，再修正路径、签名或编码。并发编辑先协调文件归属，确认停止写入后重读，不用旧快照覆盖。
- 独立读取/搜索可并行，依赖操作、编辑和验证串行；代理分配明确文件范围，同一文件只由一方写。代理报告须对照实际文件与校验结果。
- 最终报告区分已验证、未运行和待实机验收；编译、纯逻辑与对象替身测试不能证明真实 Harmony、prefab 或鼠标/触控正确。
- 进度与验证记录进入交接文档或日期日志；长期规则只在本文件维护，旧 MEMORY.md 仅作入口。

## 十二、谱系与 UI 长期约定

- 氏族上限保持 24 / 48 / 96，无特质兜底 48，以 `LineageRules.CLAN_SIZE_*` 为准。
- 按 D23 以本族始祖为根向下收集全部可考后代；跨族后代保留，通婚后代连接图内双亲，同一人物只有一个节点。
- 历代宗子表独立，任职次序不是父母关系；旧档未知祖先不可猜测，不用现任宗子冒充始祖。
- 原版风格优先复用 `ScrollWindow`、`UiUnitAvatarElement`、tooltip、字体和按钮；`UnitGenealogyElement` 可供参考，原版并无可直接复用的完整二维族谱。
- 独立 viewport 处理二维平移/缩放，与外层滚动隔离；保留搜索和成员定位，不能靠固定深度/人数截断优化性能。
- 死亡前保留身份与真实父母 ID；切世界清理期间禁止旧 Actor 写入目标账本；未知性别原生父母槽仍保留血缘边。
- UI 与补丁先查真实程序集访问级别，不能因 Publicized 编译通过就直接调用 private/internal API。
- 世系图默认只画焦点上下两代（`ClanLineageScope`，上限 6 代），不要改回一次铺开整棵树：两千人的图缩到 0.004 倍等于一条色带（D24）。全图仅供导航。
- 世系图大窗是自绘浮层 + 借用 `ScrollWindow._bg_rect` 的九宫格 sprite，**不要克隆 `TabbedWindow`**（`Awake` 会注册进 `_all_windows`、带上 clan 状态）。单击换焦点延迟 0.28 秒执行，双击才打开人物面板，改这块时三者要一起动。
- 长列表页（传承核查、历代宗子）用 `ClanScrollList` 自带 `ScrollRect`，高度跟窗口视口走。不要指望原版外层滚动：内容根 `ignoreLayout` 或只有 CSF 时外层 content 高度恒为 0，拖不动（D25）。
- 列表行用 `ClanPanelUi.AnchoredText` 定宽两列自绘，不用原版 `ui/KeyValueFieldStats`（右值列窄，长文本会压到左列）。行高固定，长姓名只截断不换行；图标只放在行尾的独立小按钮里，不要逐行混排行首图标（会让左缘参差）。
- 同代人数过载用 `ClanLineageCollapse` 折叠成「…+N」，不要改布局去「代际换列」：换列会把「一层就是一代」这个最直观的参照弄糊（D28）。折叠额度随 `_layerExtra` 走，换族/回始祖时清空。
- 并行 worktree 绝不能放在游戏 `Mods/` 下：NML 递归扫描每个 `mod.json`，同 GUID 只留一份，会静默加载另一份源码（D46）。`git worktree add ../xxx` 的上一级是外层 wrapper，仍在 `Mods/` 里；要么放到游戏目录之外，要么把 worktree 的 `mod.json` 改名 `mod.json.disabled`。

## 十三、项目级 Skill 与交接纪律

项目级 skill 在 `.claude/skills/`。换会话/换模型先按 `session-handoff` 接手，再按任务类型调用对应 skill。详细步骤写在 skill 里，本节只定纪律与入口。

| Skill | 用途 | 什么时候用 |
|---|---|---|
| `session-handoff` | 接手/交出会话，产出接手简报或交接单 | 新会话第一件事；收尾时 |
| `concurrent-edit` | 识别别的会话 WIP，只暂存自己的 hunk | 工作树在开工前就有改动；要改共享文件 |
| `project-verify` | 跑 build/sim/ledger/assets/name-quality/architecture 并定位失败 | 每次改完代码、提交前、打包前 |
| `ledger-change` | 账本/DTO/本纪数据层的 TDD 流程 | 改 `LineageLedger`/`ReignTitling`/`LineageReport`/ledger-sim |
| `rule-change` | 宪法 → DECISIONS → 纯逻辑 → 内核 → 挂接 → UI | 任何玩家可观察的规则改动 |
| `ingame-audit` | 实机日志、save16 审计、验收单 | 静态校验通过后、发布前 |
| `release-pack` | 白名单打包、sha256、输出不得进 Mods | 分发前 |

纪律：

1. **新会话先接手**：不读 HANDOVER/git 状态就直接改代码，视为违规。
2. **开工先分归属**：会前已修改的文件是别人的 WIP；不整文件覆盖、不 `git add` 整文件。
3. **规则先行**：规则改动先宪法，再代码；DECISIONS 只记理由。
4. **证据先行**：不跑 `project-verify` 不写「全绿」；没进游戏不写「完成」。
5. **单一归属**：规则→宪法；现状/下一步→HANDOVER；理由→DECISIONS；工程规矩→本文件；操作步骤→skill。
6. **Skill 有生命周期**：至少 3 次观察到同一类重复摩擦/校正，才新建 skill；每 2–3 个真实任务审计一次，合并或退役没有被调用、没有独立判断、只是重复文档的 skill。确定性约束优先做成脚本/测试，不写成 skill。
7. **任务有卡**：会改代码/文档/配置或形成持久决定的可执行任务，在 `.workbuddy/tasks/` 建 `T-YYYYMMDD-NNN.md` 卡；纯问答/一次性查询不建卡。卡记意图/路由/影响契约/验证/记录。`HANDOVER` 是当前状态，日期日志是当天摘要，`DECISIONS` 是理由；同一段话只写一处，卡里引用它们。任务类型→固定流程见 `team-dispatch`，用 `python Tools/scripts/task.py` 建/更新/关闭/索引。

## 十四、团队调度与小队

用户消息含「团队」时，先走 `team-dispatch`；由它选最小小队组合，不要绕过调度直接开工。路由表与顺序只在 `team-dispatch` 维护，本节只列小队与主 skill。

注意：全局 `team` skill 是另一个项目（LAS）的调度器，不要用于本项目；本项目用 `team-dispatch`。

小队最多 3 人：主判 + 守卫（可选）+ 证明；`ingame-audit` / `release-pack` 是交付门，不计入小队。

| 小队 | 主判 | 守卫（可选） | 证明 | 交付门（不计入） |
|---|---|---|---|---|
| 设计小队 | `ui-design` | `code-elegance-review` | `project-verify` | `ingame-audit`（UI/Harmony） |
| 质量小队 | `code-elegance-review` | — | `project-verify` | `ingame-audit`（动运行时） |
| 文风小队 | `patriarchal-style` | `code-elegance-review`（改模板时） | `project-verify` | `ingame-audit`（可见文案） |
| 工程小队 | `rule-change` / `ledger-change` | `code-elegance-review`（跨层时） | `project-verify` | `ingame-audit`（运行时规则） |
| 交接小队 | `session-handoff` | `concurrent-edit`（工作树脏时） | 接手简报/验证报告 | — |
| 交付小队 | `project-verify` | — | 验证报告 | `ingame-audit` / `release-pack` |

纪律：

1. **最小队**：一个任务能一个队做完就不拉第二个；拉队要写理由。
2. **调度只编排**：调度不替小队写代码，专家流程在各自 skill 里。
3. **先证据后结论**：没有 `project-verify` 不写「完成」；UI/Harmony 没进游戏写「待实机」。
4. **并发隔离**：会前已有改动 → `concurrent-edit`；不 `git add` 整文件。
5. **单一报告**：所有小队的结果合成一份，不把内部过程全倒给用户。
