# 工程手册

WorldBox 模组「中文名宗法制」的工程约定。

接手先看 `docs/HANDOVER.md`：路径、当前状态、进度、未验证项都在那里。
本文件统一维护长期工程约定、路径、开发流程与已知陷阱，已合并外层 `.workbuddy/memory/MEMORY.md` 的有效内容。功能进度与验证结果放在 `docs/HANDOVER.md`，不再维护第二份长期规则。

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
  Debug/LineageLedger.cs    世界共用人员档案与王位流水
  UI/ClanHistoryTab.cs      页签、独立历代表与定位入口
  UI/ClanLineageCanvas.cs   独立画布、手势、搜索与可视头像池
Locales/ch.json, cz.json  繁体 / 简体文本（ch=繁，cz=简）
name_generators/          命名模板（default 必加载，W_西幻 / 中式西幻 为覆盖层）
word_libraries/default/   词库，文件名即词库 ID（<id>@<风格>.txt 是风格变体，运行期按当前风格解析）
Tools/build/              编译校验工程
Tools/sim/                规则、亲等、图模型与布局推演
Tools/ledger-sim/         真实账本持久化/生命周期回归（LEDGER_SIM 隔离）
scripts/verify-ledger.ps1 独立账本回归入口
Tools/scripts/            校验脚本；collect-feedback.ps1 / triage-feedback.ps1 为内测反馈收集与分诊
docs/                     宪法、交接、决策、临时验收单；reference/ 参考资料；archive/ 历史；文档归属见本文件第十节
```

## 三、构建与校验

在模组根目录执行：

```powershell
Tools/scripts/run-checks.ps1          # 全量：整树编译 + 规则/图推演 + 账本回归 + 资源
Tools/scripts/run-checks.ps1 -Verbose # 推演时打印每条用例
Tools/scripts/verify-build.ps1        # 只编译
Tools/scripts/validate-assets.ps1     # 只校验资源
```

四条硬性要求：

1. `verify-build` 必须 0 error、0 warning。警告也是问题，别习惯性忽略。
2. `succession-sim` 必须全绿。它链接的是 `Code/Utils/LineageRuleCore.cs` 本体，不是副本。
3. `ledger-sim` 必须全绿；链接真实账本源码，游戏对象替身不能复制被测逻辑。独立运行 `scripts/verify-ledger.ps1`。
4. `validate-assets` 必须 OK。新增词库/模板/文本后及时检查命名资源、双语键及 UI 实际引用键。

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
绝嗣     若无血亲 → 先掷群雄逐鹿（11.11，命中则诸城自立）→ 本国男性领主改朝（改国号）→ 无合格男性领主则举国择贤（四维）改朝 → SuccessionPending
         判「是否让诸城自立」是内核的显式决策（11.11），不是回退原版；也不允许国除销毁（宪法 11.9）
规模     ClanSizePatch     24 / 48 / 96，无特质兜底 48
```

## 五、不变量（改代码不能破）

1. **姓终身不变**：`chinese_family_name` 只在命名时写入，之后只有族姓可以覆盖。
2. **同族同姓**：任何 `setClan` 到有族姓的氏族，姓氏必须被族姓覆盖。
3. **族姓由始祖定**：只能从 `founder_actor_id` / 宗子 / 成员顺序推导一次，之后写死在 `chinese_clan_surname`。**禁止**再按「列表第一个成员」实时取。
4. **继承共用核心、区分用途**：两边都走 `LineageRuleCore`，按 D22 区分君统（`Kingship`）与宗祧（`ClanHeadship`），不得误改为完全相同档位；皇家氏族同步例外按 D21。合格子女不得被成年远亲越过，详细档位以规则代码与规格为准。
5. **继承由内核决定，不回退原版**：`getKingFromRoyalClan` / `getNextChief` 的 prefix 在候选为 null 时**不得**返回 `true` 让原版兜底（原版会跳过全部 patch 直接 `setKing`）。必须交给内核按宪法 11.9/11.11 出决定：无血亲 → 先掷群雄逐鹿（命中则非首都诸城按原版起义各自立国，旧国只余首都）→ 男性领主改朝 → 举国择贤（四维：战争/管理/外交/智略）改朝 → `SuccessionPending`（保王国、不裂国、不国除）。
6. **数据键只能来自 `DataS`**：拼字符串迟早拼错，而且没法全局搜。
7. **补丁必须幂等**：`Initialize()` 可能被重复调用（Reload），不要在里面叠加状态。
8. **族属按种族**：父系随父、母系随母；只有平权种族（精灵）按法理层级选边。出生与一岁结算必须共用 `ResolveLineParent`。
9. **绝嗣不交原版、不国除**：族内无人时不得返回 null 让原版自行处置，也不得销毁王国。由内核按宪法 11.9/11.11 出决定（血亲 → 掷群雄逐鹿 → 男性领主改朝 → 举国择贤改朝 → `SuccessionPending`）。诸城自立只能来自内核的显式 `Schism` 决策（11.11），不是把 null 交回原版。`ExtinctionFinder` 只作证据来源（女系后代、城主池），不再作生产决定者。

## 六、代码总纪律（每条都必须遵守）

1. **先理解，再动手**：读完目标文件与整条调用链再改。规则先改宪法，再改纯逻辑与内核，再改挂接，最后改 UI；禁止边猜边试。
2. **单一事实源**：数据键只在 `DataS`；规则只在 `LineageRuleCore` / `SuccessionKernel`；颜色与字号只在 `UiPalette`；规则条文只在宪法。任何值只允许有一个定义处，其余引用它。
3. **高效精简**：不必要的对象、闭包、字符串拼接、LINQ 分配一律不做；热路径（每帧、每岁、每候选、每节点）先算复杂度再写代码；能查表不遍历，能一次遍历不两次。不许用「人数少时看不出来」糊过去。
4. **优雅**：一个函数只做一件事；纯逻辑不依赖游戏对象；命名说人话；不写「临时」「特殊」「先这样」的分支；重复出现三次再抽公共层，不为一次调用造抽象。宁可多写一行清晰代码，不写一行聪明代码。
5. **杜绝打补丁式修复**：禁止在症状处叠加特判、空值兜底、`if (特殊ID)` 来「先过」。必须定位根因所在层（数据模型、调用顺序、缓存语义、挂接点、时序）并修在那一层；修完删掉旧兜底与死代码。根因暂时修不了，就写进 `docs/HANDOVER.md` 的未决项并用显式开关隔离，不得伪装成已修。
6. **最小改动半径，但必须改完整**：只碰必要文件；但调用方、旧档迁移、UI 文案、推演用例、文档要一次对齐，不留半截兼容层与「下次再说」。
7. **证据先于结论**：纯逻辑先加推演用例，账本改先加 `ledger-sim` 用例；改完跑 `run-checks`，0 error 0 warning；没进游戏验过的只能写「待实机」，不许写「完成」。
8. **幂等与可重入**：`Initialize()`、Harmony 补丁、冻结/落账/写快照都必须可重复执行且结果不变；状态变化走显式事务或版本号，不靠「应该只会调一次」。
9. **旧档是契约**：数据键只增不改语义；版本升级配显式迁移；旧档缺字段按哨兵处理；禁止在旧键上叠新语义。
10. **删代码也是工作**：被取代的入口、不可达分支、过期文档与注释，修完就删；死代码和过期文档一样会误导下一个人。
11. **文档单一归属**：规则→宪法；现状/待办/缺陷→`docs/HANDOVER.md`；理由→`docs/DECISIONS.md`；工程规矩→本文件。同一件事只写一处，其余用链接，不复制。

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
| Tools 下的 .cs 会进游戏编译 | NML 编译模组目录下所有 `.cs`（含 `Tools/`）。本地工具若声明了同名游戏类型（`Actor`、`Clan`、`World`、`ModClass`…），会压过引用程序集里的类型，`Code/` 随即全线报「不存在该成员」。这类源码必须整体包在 `#if <宏> … #endif` 里，并在自己 csproj 里 `<DefineConstants>$(DefineConstants);<宏></DefineConstants>`；`Tools/ledger-sim/` 用 `LEDGER_SIM`。 |

## 九、交接与验证

交接清单、进游戏验证项、路径与当前进度统一在 `docs/HANDOVER.md`，本文件不重复维护。
改完代码按交接文档的实机清单与交接检查表执行。

## 十、接手顺序与文档归属

权威文档只有三份：

| 文档 | 唯一职责 |
|---|---|
| `AGENTS.md` | 工程规矩、代码纪律、构建校验、架构与陷阱 |
| `docs/PATRIARCHAL_CONSTITUTION.md` | 游戏规则唯一源（条文与修订段） |
| `docs/HANDOVER.md` | 当前状态、未决项、下一步 |

不是规则源：`docs/DECISIONS.md` 只记取舍与理由；`docs/CHECKLIST_INGAME.md` 是本轮临时验收单，验收完归档；`docs/reference/` 是参考资料，代码为准；`docs/archive/` 是历史，**不要据此实现**。

接手顺序：`docs/HANDOVER.md` → 本文件 → 宪法 → 需要推翻旧取舍时查 `docs/DECISIONS.md`。
改规则先改宪法，再改代码与推演；改现状只改 HANDOVER；新取舍进 DECISIONS；工程规矩只进本文件。同一件事只写一处，其余用链接。

- 仓库/命令工作区（=模组根，已单层化）：`E:/Game/WorldBox.God.Simulator/Mods/ChineseName/`。`Code/`、`Tools/`、`docs/` 均相对本根。
- 模组的中文显示名由 `mod.json` 承载（当前「中文名宗法制」；GUID `一米_中文名`），目录名用英文不影响游戏内显示。
- 游戏根：`E:/Game/WorldBox.God.Simulator/`。
- 反编译源码：`E:/Game/源码/Assembly-CSharp/`；工程 `E:/Game/源码/Assembly-CSharp.sln`，说明 `E:/Game/源码/CLAUDE.md`。

## 十一、工具调用与开发效率

- 首次读写目标前用 `pwd`、`realpath` 或 `rg --files` 确认路径；2026-11-07 起仓库根与模组根合一（双层同名目录已拆除），不反复猜路径。
- 修改前读完整目标文件和相关接口，按“数据模型 → 纯逻辑测试 → 游戏挂接 → UI → 文档”分阶段成批编辑，避免边读边反复改同一小段。
- 同阶段完成连贯修改后运行一次针对性校验；结构变更及时跑 build/sim。通过后仅在新改动、失败或未解问题需要时重跑。
- Bash 调 Windows PowerShell 使用已确认存在的 `powershell -NoProfile -ExecutionPolicy Bypass`，不使用本环境不存在的 `pwsh`。已验证绝对路径可用 `-File`；中文路径跨 shell 乱码时在 PowerShell 内定位入口再调用，不重复失败参数。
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
