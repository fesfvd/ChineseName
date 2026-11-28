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

**Adaptive Effort.** Assess difficulty, consequences, and delivery intent separately. Choose Light for clear, local, reversible, low-impact work; Standard for maintained behavior or known interactions; Intensive for substantial uncertainty, coupling, or high consequences. Direct low-risk work needs no squad. Escalate or downgrade as evidence changes. Each added test, guard, retry, fallback, or abstraction needs a concrete requirement or failure to address. Stop when acceptance, applicable checks, and obligations are satisfied. Speed never waives authorization, recovery, security/privacy, or mandatory project checks. The team Skill and playbook provide details.

Use the project root as `--project` when working elsewhere. Read `IDC.md` and its references for details needed by the current task; these entry rules apply before those details are loaded.
<!-- IDC:END -->

# 工程手册（WorldBox 模组「宗法制」）

> **对话约定**：每次回复开头以「一号」称呼用户。
> **接手顺序**：可执行请求先按顶部 IDC 段捕获（`idc start`）→ `docs/HANDOVER.md`（现在是什么/哪里没验/下一步）→ 本文（工程规矩）→ 宪法（游戏规则）→ `docs/CODE_MAP.md`（定位代码）→ 要推翻旧取舍才查 `docs/DECISIONS.md`。`IDC.md`/`AI_ENGINEERING_PLAYBOOK.md` 为框架细则，按需查阅。
> **一条事实只写一处**：规则→宪法，现状→HANDOVER，理由→DECISIONS，工程规矩→本文，文风→`docs/CHRONICLE_STYLE.md`。文档体例见 `docs/DOC_BUDGET.md`（只有三条反模式硬门，无字数上限）。

## 开工流程

1. **用户的话是线索，不是需求**。先翻成「目标 / 范围 / 验收标准」列给用户确认，同时判难度档写进意图卡。未确认前只做只读侦察（读文件、只读工具），不改代码、不建工具、不写文档。
2. **会改代码/文档/配置的任务先建卡**：`.workbuddy/tasks/T-YYYYMMDD-NNN.md`（`python Tools/scripts/task.py new --type <类型> --title <标题>`），卡里先写意图与验收再写实现。纯问答、一次性查询不建卡。**记录主从**：IDC `events.jsonl` 唯一权威，`.workbuddy` 卡是人读视图（引用 record_id）。
3. **不擅自扩大范围**：用户没点名的选项列出来让他选，不代替他决定。
4. **汇报先给结论与证据**（工具原始输出），再给解释。
5. **授权边界**：提交、推送、打包、发版、对外发布、动用户其他项目，都需要针对该动作的明确授权；任务卡与 IDC 记录都不构成授权。

### 难度档位（2026-11-12 用户订正）

档位是**上限不是目标**；判错档要回报后调整，不静默升级。防浪费与防偷工同等优先：「团队」两个字、文件数量都不是升档理由。

| 档 | 判据（命中多者取高） | 投入上限 | 默认做法 |
|---|---|---|---|
| T0 轻 | 单文件单层、位置已知、不动契约、无并发 | 0 小队；定向 build/sim 一次；文档 ≤1 处 | 最小卡或不建卡 |
| T1 定点 | 1–3 文件同层、根因已定位、不动旧档契约 | 1 执行者；全量 `run-checks` ≤1 | 单 skill，不拉证明员 |
| T2 跨层 | 跨 2 层、同一事实源多处收口、根因未定 | 2 人（主判 + 证明）；全量 ≤2 | 2 人小队 |
| T3 重 | 动规则内核/账本 DTO/存档迁移/Harmony 时序、不可逆、发布门 | 3 人；按需多次验证 | 3 人小队 + 交付门 |

升档四问（任一命中 ≥T2；命中后三问 ≥T3）：① 改数据契约/旧档？② 动继承/账本内核？③ 根因未定位？④ 错了不可逆或玩家可见错数据？
全量核验必须有具体理由（跨模块逻辑变化、失败未定位、发布门、用户明确要求）；仅交接、换会话、改文档、想要新鲜输出不构成理由。同一事实源多处复制且位置已明：T2 可先降 T1 收口再验证。

## 代码原则（改任何代码前先读）

违反其中一条，代码不算完成。

1. **先读懂再改**：读完目标文件与整条调用链。顺序固定：宪法 → 纯逻辑 → 内核 → 挂接 → UI。禁止边猜边试。
2. **单一事实源**：数据键只在 `DataS`，规则只在规则层，色号字号只在 `UiPalette`，条文只在宪法。其余只引用不复制。
3. **纯逻辑不碰游戏**：不引用 `Actor`/`Clan`/`Kingdom`/Unity；能被 `Tools/sim` 直链才算纯逻辑。
4. **改在根因层**：禁止症状处特判、空值兜底、`if (特殊ID)`。修不动就登记未决项并用显式开关隔离，不伪装成已修。
5. **改完整，不多改**：只碰必要文件；调用方、旧档迁移、UI 文案、推演用例、文档一次对齐，不留半截兼容层。
6. **证据先于结论**：先写用例再改代码；`run-checks` 0 error 0 warning；没进游戏只写「待实机」。
7. **幂等可重入**：`Initialize()`、补丁、快照、落账重复执行结果不变；状态变化走显式事务或版本号。
8. **旧档是契约**：数据键只增不改语义；升级配显式迁移；缺字段按哨兵处理。
9. **写得干净**：热路径先算复杂度，能查表不遍历；一个函数只做一件事；重复三次才抽公共层；修完删死代码与过期文档。
10. **先查原版再判行为**：涉及原版类型、private 成员、事件时序、Harmony 目标时先 `python Tools/scripts/vanilla.py show <Type|Type.Member>` 读反编译实现（源码 `E:/Game/源码/Assembly-CSharp/`），再用 `find/callers/callees/impact` 确认真实调用面。禁止凭日志、存档或记忆反推原版行为。

## 一、工程概况

- 游戏 WorldBox 0.51.2 + NeoModLoader 1.2.1.1（BepInEx + Harmony）；须兼容旧装载器 1.2.0.1。**没有预编译 DLL**：NML 在运行时编译模组目录下全部 `.cs`，语法错误只在启动日志里炸。
- 每个功能是一个 `IPatch` 实现，`ModClass.OnModLoad` 反射扫描并逐个 `Initialize()`，不需要注册。
- 两套系统叠在一起：**命名系统**（`name_generators/*.json` + `word_libraries/**/*.txt` + `CN_Name*` 引擎）与**宗法系统**（姓氏、氏族、继承、规模，全部 Harmony patch 游戏本体）。
- 中文显示名由 `mod.json` 承载（GUID `一米_中文名`，不可改）；目录名用英文不影响游戏内显示。

## 二、目录

```
Code/Constants/DataS.cs        所有自定义数据键（禁止在别处硬编码字符串键）
Code/Constants/LineageRules.cs 规则开关（规模、成人优先、绝嗣立后、裂国）
Code/Lineage/*.cs              继承内核/状态机/改朝（SuccessionKernel 等）
Code/Utils/LineageRuleCore.cs  继承排序纯逻辑（不引用游戏类型）
Code/Utils/{LineageRanker,ExtinctionFinder,KinUtils}.cs  Actor 适配、绝嗣寻人、亲属姓氏读写
Code/Utils/{KinshipCore,ClanLineageGraph,ClanLineageLayout}.cs 亲等、始祖 DAG、分层布局
Code/Patches/*.cs              Harmony 补丁
Code/Debug/LineageLedger.cs    人员档案、王位流水、国家档案（DTO v16）
Code/Debug/{DynastyEpochs,CountryHistoryReport}.cs 朝界派生、国家史只读模型
Code/UI/*.cs                   氏族/世系/国史窗口与面板
Code/UI/Kit/*.cs               UI 基建（UiPalette/UiKit/UiWindow/UiFont 等）
Locales/ch.json, cz.json       繁体 / 简体（ch=繁，cz=简）
name_generators/               命名模板（default 必加载，W_西幻 / 中式西幻 为覆盖层）
word_libraries/default/        词库，文件名即词库 ID（<id>@<风格>.txt 是风格变体）
naming/style_catalog.json      四族风格目录
Tools/{build,sim,ledger-sim,naming-sim,naming-runtime-sim}/  编译校验与规则/图/账本/命名推演（LEDGER_SIM 隔离）
Tools/scripts/ 与根 scripts/  校验脚本（run-checks、verify-ledger 等）与 vanilla.py；反馈收集与分诊
docs/                          宪法、交接、代码地图、决策、文风、验收单；reference/ 资料；archive/ 历史
```

## 三、构建与校验

在模组根目录执行：

```powershell
Tools/scripts/run-checks.ps1          # 全量：编译 + nml 兼容 + 规则/图推演 + 账本回归 + 资源 + 命名质量 + 原版契约 + 架构 + 文档反模式
Tools/scripts/run-checks.ps1 -Verbose # 推演时逐条打印
Tools/scripts/verify-build.ps1        # 只编译
scripts/verify-ledger.ps1             # 只跑账本回归（位于仓库根 scripts/）
```

前置条件（只在本处维护）：需要 **.NET 6 SDK**（全部工具工程编译到 `net6.0`）；模组必须位于 `<游戏根>/Mods/` 下（`ModBuildCheck.csproj` 向上四级推游戏根，11 个游戏 DLL 走相对路径）；非默认布局用 `verify-build.ps1 -GameRoot <游戏根>`。

四条硬性要求：① `verify-build` 0 error 0 warning（警告也是问题）；② 继承推演全绿（直链 `LineageRuleCore.cs` 本体，不是副本）；③ `ledger-sim` 全绿（链接真实账本源码，游戏对象只用替身）；④ `validate-assets` OK。

`run-checks` 末步 `vanilla-contract` 用 `python Tools/scripts/vanilla.py check --soft` 校验每处 `AccessTools.Method/Property/Field` 的目标在反编译源码里仍存在；源码树不存在时自动跳过；改过原版挂接必须手跑一次看到「全部一致」。**原版实现以反编译源码为唯一事实源。** 工具细节见 `docs/TOOLS.md`。

`Tools/Test-NameQuality.ps1` 是命名质量权威入口（按 `Tools/name_quality_rules.json` 判定，有 error 退出码 1）。

分发：`Tools/scripts/pack-release.ps1` 按白名单收文件与目录（清单以脚本头 `$copyFiles`/`$copyDirs` 为准，`反馈收集器/` 随包），输出目录与命名以脚本头为准（现为 `E:\Game\输出mod\` 下按短名＋版本＋时间戳开目录，不在本文件复写）。三条铁律：**输出绝不能放进 `Mods\`**（D46）；只打 run-checks 全绿后的代码；版本号以 `mod.json` 的 `version` 为单一源。打包前删各工具工程的 `bin/`、`obj/`。

git 提交范围（用户 2026-11-17 定）：**提交范围 = 打包白名单**，与上面的分发清单同源，以 `Tools/scripts/pack-release.ps1` 脚本头 `$copyFiles`/`$copyDirs` 为唯一权威清单（改白名单只改脚本）。提交前对照该清单过滤，不按「代码/非代码」即兴划分；别 `git add -A` 全收，已跟踪但命中排除项的改动保持未提交是正常状态。（2026-11-18 学习整理上收，原 MEMORY.md 清单复制因漂移废弃）

## 四、架构地图

命名链路：`Actor.getName()` → `ActorNamePatch`（定姓 + 调生成器）→ `CN_NameGeneratorLibrary.get("{asset.id}_name")` → `CN_NameTemplate`（`{}` 词库 / `<>` 必填词库 / `$$` 参数 / `##` 原文）→ `WordLibraryManager`（先试 `id@当前风格`，缺失回退基础 id）。

宗法链路（挂接点细节见 `docs/CODE_MAP.md`）：

| 时机 | 入口 | 做什么 |
|---|---|---|
| 出生 | `PatriarchyPatch` | 记 father/mother、入族、父系（或母系）家族 |
| 一岁 | `ActorAgeNamePatch` | 入父族、对齐族姓（旧档修复用） |
| 入族 | `ClanLineagePatch` | 族姓归一（含建族瞬间已入族者）；立族时收直系三代 |
| 立族 | `ClanFoundingPatch` | 成年无族：归宗 → 入别支 → 别子立族 |
| 继承 | `Kingdom/ClanSuccessionPatch` | → `LineageRanker` → `LineageRuleCore`（纯规则） |
| 绝嗣 | `SuccessionKernel` → `RebellionPlanner` → `SuccessionEffects` | 规则见宪法 §5.7；不允许国除销毁（11.9） |
| 规模 | `ClanSizePatch` | 软水位 48/96/192，硬保险丝 ×1.5；D147 起只触发分家，不再是入族闸门 |

## 五、不变量（改代码不能破）

1. **姓终身不变**：`chinese_family_name` 只在命名时写入，之后只有族姓可以覆盖。
2. **同族同姓**：任何 `setClan` 到有族姓的氏族，姓氏必须被族姓覆盖。
3. **族姓由始祖定**：只从 `founder_actor_id`/宗子/成员顺序推导一次，之后写死在 `chinese_clan_surname`。禁止再按「列表第一个成员」实时取。
4. **继承共用核心、区分用途**：两边都走 `LineageRuleCore`，按 D22 分君统（`Kingship`）与宗祧（`ClanHeadship`），不得改成相同档位；皇家氏族同步例外按 D21。
5. **继承由内核决定**：picker 返回空不得放行原版任选；王位与宗祧后续按宪法 11.9/§5.7 显式决定。
6. **数据键只能来自 `DataS`**。
7. **补丁必须幂等**：`Initialize()` 可能重复调用（Reload），不要在里面叠加状态。
8. **族属按种族**：父系随父、母系随母；平权种族（精灵）按法理层级选边。出生与一岁结算必须共用 `ResolveLineParent`。
9. **绝嗣不交原版、不国除**：执行顺序与门以宪法 §5.7 为准；`ExtinctionFinder` 只作证据来源，生产决定归内核。

## 六、Harmony 约定

- 不在模组里直接调用游戏 **private** 方法：编译引用的是 Publicized 程序集，运行期是真实程序集（private），直接调用会 `MethodAccessException`。要碰私有方法就 `AccessTools.Method` + prefix/postfix。
- prefix 返回 `false` 跳过原方法时必须自己填好 `__result`。
- 只在必要处用 transpiler（本模组只有僵尸/骷髅改名一处）。补丁失败会被 `ModClass` 捕获写日志、不崩游戏——**改完必须看日志**，静默失败比崩溃难查。

## 七、已知陷阱

| 陷阱 | 说明 |
|---|---|
| `created_time` 不是年龄 | 原版用它排序；成年后才刷出的角色会被当最年轻。我们改用 `getAge()`。 |
| `List.Sort` 不稳定 | 原版连续整表排序，同键次序被打乱。 |
| `royal_clan_id` 会被清零 | 旧皇家氏族灭绝时 `execute` 末尾清 -1，会抹掉刚设的新王朝；用 `trySetRoyalClan` 补回。 |
| 氏族成员列表是脏缓存 | `setClan` 只置脏标记，`units.Count` 不立刻变；批量收族要自己计数。 |
| 国王可能没有氏族 | `setKing` 时 `trySetRoyalClan` 跳过无氏族国王，下一 tick 才立族。 |
| 族属方向 | 父系随父、母系随母，不看爵位；只有精灵（平权）按法理层级。 |
| 无王朝阶段 | `royal_clan_id` 为 -1 时原版绕过 `getKingFromRoyalClan` 直接掷骰，两个入口都要接。 |
| 建族时的族姓时机 | `newClan` 内部先 `convertFamilyToClan` 再返回，族姓是 postfix 才写，这批子女必须在 `CollectFounderLine` + `NormalizeOne` 里补改姓。 |
| 继承性别方向 | 由种族决定：精灵平权、带 `matriarchy` 的女系、其余父系；平权种族即使文化随机到 `patriarchy` 也不翻转。 |
| 氏族规模 | D147 起出生一律入族（直系永不拒），超软水位只标脏待分家，到硬线才拒收非直系；不要再写「满员旁支不入族」或 `clan.isFull()` 闸门。 |
| 窗口页签注入 | 入口用 `ClanWindow.showStatsRows`，不要 patch 基类 `startShowingWindow`（会波及其他元窗口）。 |
| 页签容器 | `WindowMetaTabButtonsContainer` 没有 LayoutGroup，克隆页签要手动摆位；`_tabs` 是私有字段，要反射塞。 |
| 布局组件冲突 | 一个物体只能有一个 LayoutGroup；切换行用 `HorizontalLayoutGroup`，不要复用竖排容器再加横向组件。 |
| 原版统计行 | 表格行用 `Resources.Load<KeyValueField>("ui/KeyValueFieldStats")`，不要自绘。 |
| 文本框比一行矮就整块不画 | UGUI `Truncate` 下「连一行都放不下」时生成 0 顶点：Text 在、bounds 在、alpha=1，画面上一个字都没有。矩形高至少字号 ×1.3（现有能显示的最低 1.375 倍）。 |
| 两套坐标方向 | `UiKit.TopLeft` 的 pY **向下为正**；`UiKit.TextAt` 内部 `AnchoredText(pX, -pY)`，pY **向上为正**。混用会把整行推到上一行。 |
| 模组目录下任何 `.cs` 都会进游戏编译 | NML 编译整棵树（含 `Tools/`、`_tmp/`），缓存/镜像目录**不能**放模组里（`vanilla.py` 镜像已改到 `%LOCALAPPDATA%\ChineseName\vanilla-src`）。本地工具若声明同名游戏类型（`Actor`、`Clan`、`World`、`ModClass`…）会压过引用程序集，必须整体包在 `#if <宏>` 里并在自己 csproj 里 `<DefineConstants>` 定义（`ledger-sim` 用 `LEDGER_SIM`）。 |
| 旧装载器缺新 API | NML 1.2.0.1 的 `ModConfig.AddConfigItem` 无 `pSkipCallback`，写命名参数旧版整包编译失败、模组不加载；新增 NML 调用只许用旧版已有参数，并跑 `check-nml-compat.ps1`。 |

## 八、文档归属

权威文档四份，各做一件事（无字数上限，反模式见 `docs/DOC_BUDGET.md`）：

| 文档 | 唯一职责 |
|---|---|
| `AGENTS.md` | 工程规矩、代码纪律、构建校验、架构与陷阱 |
| `docs/PATRIARCHAL_CONSTITUTION.md` | 规则唯一源（索引；`docs/constitution/` 分章，理由在 `docs/archive/CONSTITUTION_REVISIONS.md`） |
| `docs/CHRONICLE_STYLE.md` | 史书文风与句式唯一源（称谓、纪年、句式、去重、禁用） |
| `docs/HANDOVER.md` | 当前状态、未决项、下一步 |

不是规则源：`docs/DECISIONS.md` 只做索引，原文在 `docs/decisions/`（理由）；`docs/CODE_MAP.md` 只记结构（以代码为准）；`docs/TOOLS.md` 只记入口（以脚本头为准）；`docs/CHECKLIST_INGAME.md` 是当前验收单，历史轮次在 `docs/audit/ingame/`；`docs/archive/` 是历史，**不要据此实现**。

**文档反模式门**：`Tools/scripts/check-doc-budget.ps1` 在 `run-checks` 里只判三条反模式（长单行、内联状态附录、宪法正文混入修订段），不设字数上限。新增内容先判类型：回答「为什么当初这么定」的进 `docs/decisions/`（用 `_TEMPLATE.md`，只写为什么）；回答「现在必须怎么做」的才进规范。HANDOVER 只写现状（现在是什么/哪里没验/下一步），**不留逐轮流水**；过程记录在 `docs/archive/HANDOVER_LOG_2026-11.md`，逐轮理由在 `docs/decisions/`，现状数字以代码与最近一次 `run-checks` 为准。

## 九、工具与环境

- 每次命令是独立新进程（不保留 `cd` 与变量），能合并就合并；长命令转后台，被强杀报 `exit 1` 不代表失败，先读输出。
- 跨 shell 调 PowerShell 用 `powershell -NoProfile -ExecutionPolicy Bypass`（脚本须兼容 5.1；含中文的 `.ps1` 必须存 UTF-8 带 BOM）。PS7、rg/jq 路径、编码坑等系统级环境约定见用户级 `~/.dsh/AGENTS.md`，本文不复述。
- 首次读写目标前确认路径；修改前读完整目标文件与调用链，按「数据模型 → 纯逻辑测试 → 挂接 → UI → 文档」成批编辑。
- 并发会话：开工前 `git status` 认领归属，别人 WIP 不整文件覆盖、不 `git add` 整文件（用 `concurrent-edit`）；worktree 绝不能放进 `Mods/`（D46）。
- 最终报告区分已验证、未运行、待实机验收。编译、纯逻辑与对象替身测试不能证明真实 Harmony、prefab 或鼠标/触控正确。

## 十、谱系与 UI 长期约定

- 氏族规模以 `LineageRules.CLAN_SIZE_*` 为准（软 48/96/192，无特质 96，硬线 ×1.5）；软水位不是入族门槛（D147）。
- 按 D23 以本族始祖为根收集全部可考后代；跨族后代保留，通婚后代连双亲，同一人物只有一个节点。历代宗子表独立，任职次序不是父母关系；旧档未知祖先不猜，不用现任宗子冒充始祖。
- 世系图与族人统计有三套口径，不可混用，任何新入口、状态行或档案数字必须先声明用哪一套：**全血缘闭包**（沿父+母+parent 槽取血缘可达者，含姻亲外姓后代，可达数千节点）、**父系单线**（只沿父边，默认视图）、**在册活人**（氏族实际在册，可能只有个位数；峰值另算）。三套数字都是对的，混写就会变成「117 人 vs 6583 人」之类的假矛盾（2026-11-17 存档6 核对：6583 / 117 / 3 / 峰值 16）。
- 世系图默认只画焦点上下两代（`ClanLineageScope`，上限 6 代），不要一次铺开整棵树（D24）；同代过载用 `ClanLineageCollapse` 折成「…+N」（D28）。
- 世系大窗是自绘浮层 + 借用 `ScrollWindow._bg_rect` 九宫格 sprite，**不要克隆 `TabbedWindow`**（`Awake` 会注册进 `_all_windows`）。单击换焦点延迟 0.28 秒，双击才开人物面板，改这块三者一起动。
- 原版风格优先复用 `ScrollWindow`、`UiUnitAvatarElement`、tooltip、字体与按钮；长列表页用 `ClanScrollList` 自带 `ScrollRect`（原版外层 content 高度恒 0，拖不动——D25）。列表行用 `ClanPanelUi.AnchoredText` 定宽两列自绘，行高固定，长名截断不换行。
- 独立 viewport 处理二维平移/缩放，与外层滚动隔离；保留搜索与成员定位，不靠固定深度或人数截断优化性能。UI 与补丁先查真实程序集访问级别，不能因 Publicized 编译通过就直接调 private/internal API。

## 十一、Skill 与小队

- 项目级 skill 在 `.claude/skills/`。**职责收口**：小队 formation 注册只在 `SQUADS.md`；路由与意图卡只在 `team-dispatch`；难度档位判据只在本文 §开工流程（skill 只做映射）。换会话先 `session-handoff`，按任务类型调对应 skill（`rule-change`、`ledger-change`、`impl-plan`、`project-verify`、`ingame-audit`、`release-pack`、`ui-design`、`code-elegance-review` 等）。
- 用户消息含「团队」时先走 `team-dispatch`（全局 `team` skill 属另一个项目，不要用）。小队上限 3 人：主判 + 守卫（可选）+ 证明；`ingame-audit`/`release-pack` 是交付门，不计入小队。一个队能做完就不拉第二个，拉队要写理由。
- 纪律：调度只编排不写代码，专家流程在各自 skill 里；没有 `project-verify` 不写「完成」；UI/Harmony 没进游戏写「待实机」；所有小队结果合成**一份**报告。
- Skill 有生命周期：至少 3 次观察到同类摩擦才新建；每 2–3 个真实任务审计一次，合并或退役没被调用、没有独立判断、只是重复文档的 skill。确定性约束优先做成脚本/测试。
