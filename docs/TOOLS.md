# 工具目录（唯一入口）

> **本文件负责什么**：开发期所有可执行工具「有哪些、什么时候跑、怎么跑、输出在哪、已知盲区」。
> 不负责规则（→ `docs/PATRIARCHAL_CONSTITUTION.md`）、当前状态（→ `docs/HANDOVER.md`）、工程纪律（→ `AGENTS.md`）。
> **维护规则**：新增工具、改参数、废弃工具，必须同步改本文件与脚本头 usage；两边冲突时以脚本 `-?`/头注释为准，并回来修本文。
> 新建于 2026-11-08（此前工具信息散在 HANDOVER 工具表、AGENTS §三/§十一、各脚本头与 `.claude/skills`）。

## 0. 一分钟选工具

| 你现在要做什么 | 跑这个 |
|---|---|
| 改完代码，想知道有没有编坏 | `Tools/scripts/verify-build.ps1` |
| 动了 NML 配置 API，怕旧装载器玩家加载失败 | `Tools/scripts/check-nml-compat.ps1 -NmlDll <旧 NeoModLoader.dll>` |
| 要改 Harmony 挂接 / 查原版某个方法怎么实现的 | `python Tools/scripts/vanilla.py show <Type|Type.Member>`（见 §2.3） |
| 提交前 / 打包前，一次跑完全部硬门 | `Tools/scripts/run-checks.ps1` |
| 改了继承规则或纯逻辑 | `dotnet run --project Tools/sim`（succession-sim） |
| 改了账本 / 本纪 / 导出 / DTO | `scripts/verify-ledger.ps1`（ledger-sim） |
| 游戏跑了一段时间、保存了存档 | `dotnet run --project Tools/ledger-sim -- --audit-save <存档目录>` |
| 想读本纪全文、查文风与数字 | `dotnet run --project Tools/ledger-sim -- --dump-text <存档目录> [年份]` |
| 世界跑完上千年，看地图实际状态 | `python Tools/scripts/audit-world.py [存档名]` |
| 实机时盯日志 | `Tools/scripts/watch-log.ps1` |
| 让测试者交反馈包 | 分发包 `反馈收集器/Feedback.cmd`；开发自测 `DevFeedback.cmd` |
| 要发版 | `Tools/scripts/pack-release.ps1 -WithChecks` |

## 1. 前置条件（只在本节维护）

- 需要 **.NET 6 SDK**：`verify-build`、`Tools/sim`、`Tools/ledger-sim` 都编到 `net6.0`。
- 模组目录必须位于 `<游戏根>/Mods/` 下：`ModBuildCheck.csproj` 从工程位置向上四级推算游戏根，11 个游戏 DLL 走相对路径。非默认布局用 `verify-build.ps1 -GameRoot <游戏根>`（`run-checks.ps1` 不透传该参数）。
- PS1 含中文必须存 **UTF-8 带 BOM**；读无 BOM JSON 显式 `-Encoding UTF8`（AGENTS §三）。
- Bash 调 Windows PowerShell 用 `powershell -NoProfile -ExecutionPolicy Bypass`，不用 `pwsh`（AGENTS §十一）。

## 2. 静态门（每次改完代码 / 提交前 / 打包前）

### 2.1 `Tools/scripts/run-checks.ps1` —— 唯一的全量入口

```powershell
Tools/scripts/run-checks.ps1            # 退出码 0 = 全绿
Tools/scripts/run-checks.ps1 -Verbose   # 推演时逐条打印用例
```

十二步，任一步非零退出即 `STEP FAILED` 并在末尾汇总：

| 步骤 | 实际命令 | 证明什么 |
|---|---|---|
| mod-copies | `check-mod-copies.ps1` | `Mods/` 下没有同 GUID 的第二份 `mod.json`（NML 只留一份，防 D46 静默加载旧源码） |
| build | `verify-build.ps1` | 整树 `.cs` 按 NML 口径可编译，**0 error 0 warning** |
| nml-compat | `check-nml-compat.ps1` | 同一棵树换旧装载器 DLL 也 0 error 0 warning（未给 DLL 时 SKIP） |
| succession-sim | `dotnet run --project Tools/sim` | 规则/亲等/图/布局推演全绿（直链 `LineageRuleCore.cs` 本体） |
| ledger-sim | `scripts/verify-ledger.ps1` | 账本/本纪/导出/审计用例全绿（直链真实源码） |
| naming-sim | `dotnet run --project Tools/naming-sim -- --root .` | 四族风格核心、81组合、旧配置迁移及资源回退契约 |
| naming-runtime-sim | `dotnet run --project Tools/naming-runtime-sim -- --root .` | 直链生产命名Runtime调用与资源重载路径 |
| assets | `validate-assets.ps1` | 命名资源、双语键、UI 引用键完整 |
| realm-suffixes | `python Tools/scripts/check-realm-suffixes.py` | 国家名生成器后缀位的每个通名都已归入 `RealmName` 的 strip/keep（python 缺失时软跳过） |
| name-quality | `Tools/Test-NameQuality.ps1`（50 样本，errors-only） | 命名质量（全量与 `-Strict` 手动跑） |
| architecture | `check-lineage-architecture.ps1` | 分层与守门规则（见 2.2） |
| vanilla-contract | `python Tools/scripts/vanilla.py check --soft` | `Code/` 里每个 `AccessTools` 目标的类型/成员/参数个数仍与反编译源码一致（源码缺失则跳过，见 2.3） |

### 2.2 单件工具

| 工具 | 用法 | 说明 |
|---|---|---|
| `Tools/scripts/verify-build.ps1` | `-Configuration Debug -GameRoot <游戏根>` | 只编译；游戏根非默认时才传 `-GameRoot` |
| `Tools/scripts/validate-assets.ps1` | 无参 | 只校验资源与本地化 |
| `Tools/scripts/check-nml-compat.ps1` | `-NmlDll <旧 NeoModLoader.dll>`（或环境变量 `CN_OLD_NML_DLL`） | 用指定装载器重编整树，证明没有依赖新版才有的 API；旧 DLL 自带的 System.Collections.Immutable 会带 MSB3277，脚本只认 CS 诊断 |
| `Tools/scripts/check-realm-suffixes.py` | `[--strict] [--include-wild] [--out path]` | 生成器感知的国号通名覆盖：只扫 `kingdoms.json` 的后缀位词库，外加模板引用的全名库结尾；显式后缀未分类即退出 1，全名库的非政权尾词默认只警告 |
| `Tools/Test-NameQuality.ps1` | `-Count N -Strict` | 命名质量权威入口；输出 `Tools/audit/name_quality_*.md/.json` |
| `Tools/scripts/check-mod-copies.ps1` | 无参 | 扫 `..\..`（Mods 根）与 `..\..\..\worldbox_Data\StreamingAssets\mods`，同 GUID 即失败 |
| `Tools/scripts/check-lineage-architecture.ps1` | 无参 | 补丁只做适配；退休引擎不得从 `Code/Patches` 可达；纯规则不碰 Unity；账本生命周期唯一 owner = GenealogyArchive；DataS 键必须已声明。违例直接 throw |
| `dotnet run --project Tools/sim -- --bench` | 例如 `-c Release -- --bench` | 内核性能基准（N=2000） |
| `scripts/verify-ledger.ps1` | `-GameManagedDir <游戏 Managed>` | 独立账本回归；传 `-GameManagedDir` 时校验其中 `Newtonsoft.Json.dll` |
| `dotnet build Tools/ledger-sim` | 无参 | 只编账本回归工程 |
| `Tools/scripts/vanilla.py` | `show/find/check/sync/status/callers/callees/impact` | 反编译源码查询与契约校验（见 2.3、`docs/reference/VANILLA_SOURCE.md`） |

判定口径：`verify-build` 必须 0 error 0 warning；`succession-sim`、`ledger-sim` 必须 0 failures；资源必须 OK。**断言数会随用例增长，以实际输出为准，不写死在文档里。**

### 2.2.1 四族命名契约与质量抽样

```powershell
dotnet run --project Tools/naming-sim -- --root .
dotnet run --project Tools/naming-sim -- --root . --effective
dotnet run --project Tools/naming-runtime-sim -- --root .
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Test-NameQuality.ps1 -HumanStyle realistic -ElfStyle sinicized -OrcStyle fantasy -DwarfStyle realistic -Count 50 -OutDir _tmp/name_quality
```

`naming-runtime-sim`直链生产Runtime、模板、生成器和词库加载实现，仅以替身隔离游戏/随机/文件边界，覆盖实际Generate调用、保姓、未知种族和Reload；它不能证明Harmony或真实UI。测试源码整体受`NAMING_RUNTIME_SIM`隔离，已接入run-checks。

`naming-sim`直链生产纯核心，检查十二方案、81组合、八种旧配置映射、显式资源归属、回退及短名契约。`--effective`输出UTF-8 JSON：profiles包含对象/书名的解析、普通templates和独立defaultTemplate；libraryBindings包含每方案所有逻辑词库的最终解析；shortProfiles为人物短名开关。`--catalog <路径>`用于验证指定清单。

质量脚本默认产品模式（四族默认写实），读取同一核心的生效导出；显式传入旧`-Profile`或`-Style`时转资源检查模式，仍按目录覆盖，不能当作四族配置验收。样本/规则判定仍为PowerShell模板推演，原版Harmony与真实NML窗口须实机验证。抽样输出resolutions计数是请求样本诊断，不是全词库静态覆盖率。

补库修改`naming/style_catalog.json`对应绑定及资源归属，保留固定族内回退说明；先跑naming-sim和validate-assets，再抽查目标风格。不要用单次未抽到某库判定可删除。新增naming运行资源已纳入打包白名单及必需清单检查。

### 2.3 反编译源码查询与契约校验

```bash
python Tools/scripts/vanilla.py show WarManager.endWar   # 原版方法完整体（读真实源码）
python Tools/scripts/vanilla.py show Kingdom             # 成员表 + 参数个数
python Tools/scripts/vanilla.py find "endForSides"       # 正则搜源码
python Tools/scripts/vanilla.py callers setKing          # 谁调用它（codegraph）
python Tools/scripts/vanilla.py impact logKingDead       # 影响面
python Tools/scripts/vanilla.py check                    # AccessTools 契约校验
python Tools/scripts/vanilla.py sync                     # 游戏更新后重建索引
```

- 源码：`E:/Game/源码/Assembly-CSharp/`（2443 个 `.cs`）；索引镜像默认 `%LOCALAPPDATA%\ChineseName\vanilla-src`（模组目录之外，约 70 MB；放回模组里会被 NML 一起编译）。
- 基线：87 处 `AccessTools` 引用全部一致；改过挂接后必须看到「全部与反编译源码一致」。
- 查不出来的（访问级别、重载歧义、真实时序、codegraph 误解析）见 **`docs/reference/VANILLA_SOURCE.md` 第五节**，不在本文件重复。

## 3. 存档审计（跑过一段时间、保存之后）

### 3.1 `ledger-sim --audit-save` —— 当前版本新档审计（2026-11-08 新增）

```powershell
dotnet run --project Tools/ledger-sim -- --audit-save "<存档目录>"
dotnet run --project Tools/ledger-sim -- --audit-save "<存档目录>" --json
```

- 输入：存档目录下的 `cn_lineage_ledger.json`。**只读**，不改存档。
- 输出：`_tmp/audit_save/<存档目录名>_audit.md` 与同名 `.json`（UTF-8 BOM；JSON 字段 `saveFolder/auditedAtUtc/ledgerVersion/pass/errorCount/warnCount/findings[]`）。
- 退出码：`0` 通过（可带警告）、`1` 有错误、`2` 目录/文件缺失或参数不对。
- 只认 **`LineageLedger.FILE_VERSION`**（以源码常量为准）：原始 JSON 的 `version` 不等于该常量即报 `SCHEMA_VERSION` 并返回，不做旧档迁移（旧档先由模组迁移）。版本号随源码常量走，不在文档里写死。
- 审计经**生产读档**（`LineageLedger.Load` → 旧档迁移/国号自愈）后再判定，看到的是游戏内实际内存态：读档时被纠正的陈旧国号以 `LEDGER_LOAD_WARNING` 出现（「国号与国名不一致，已按国名修正（下次存档落盘）」）。判断**落盘本身**是否陈旧看这条警告；游戏内再存一次即消失（D113）。
- 检查面：
  - 结构：八张表齐全（`version/nodes/contexts/kingdoms/clanEvents/countries/countryEvents/wars`）、国家/战争 id 无重复、国家 id 合法。
  - 朝表（`CountryRecord.dynasties`，宪法 §10.8.11 唯一事实源）：非空；`index` 连续；非末朝必须 `DynastyFall` 且 `endedYear>0`；末朝不得 `DynastyFall`；末朝 `endKind` 与 `endedYear` 同缺/同在；相邻朝 `前朝.endedYear == 后朝.foundedYear`；D112 国号 = `RealmName.Derive(firstName)`。
  - 国家：终结后不得再有事件、`Ended` 只能一条；事件年份不得回退；`DynastyChanged` 数 = 朝数 − 1（非迁移档）。
  - 继位流水：`toId>0`、`seq` 连续、`accessionKind` 非空、有流水必有国家档案（反向仅警告）。
  - 战争：`ended` 与 `endYear` 一致、`startUnknown == (startYear<0)`、起止不倒挂、`winner` 合法、双方主国异常告警。
- 审计边界：**不读地图、不读游戏内存、不验播报文本与导出产物**；「国家本体是否仍在世界」交给 `audit-world.py`。
- 用例：`Tools/ledger-sim/AuditSaveCases.cs`（13 条：正向、版本门、缺表、朝界断年、国号不符、末朝已终、战争矛盾、终结后事件、年份倒序、流水无后继、重复国家、schema 读取）。

### 3.2 `ledger-sim --dump-text` —— 本纪文本审查

```powershell
dotnet run --project Tools/ledger-sim -- --dump-text "<存档目录>" [年份]
Tools/scripts/dump-chronicle-text.ps1 -SaveFolder "<存档目录>" [-Year N]   # 同一入口的 PS 包装
```

复制真实账本进隔离沙箱、`Load` 后按 `ChronicleExport` 排全文，扫 7 个可疑模式（原版移除、筑城、立为宗子、tier、`/`、`｜`、「一十」），写 `_tmp/text_audit/文本审查_第N年.txt`（UTF-8 BOM）。恒返回 0；不覆盖世界播报与 UI。v14 起 dump 前会调用 `LineageLedger.RecomputeAllTitles()`，旧档只作展示/审计样本，不写回存档。

```powershell
dotnet run --project Tools/ledger-sim -- --audit-titles "<存档目录>"
```

按当前规则重算名号并输出 `_tmp/title_audit/title_audit.md`：幼主恶谥、成人殇伤冲、非开国祖号、多祖、一任朝双谥、同朝重号，另有庙号路径表（祖·创业／开拓／定乱、宗、有号与无号合计）与逐任「路径·功分·德分」清单；stdout 另打一行 `SUMMARY`，便于批量跑多档比对。只读，不写回。

### 3.3 Python 存档审计（v4 口径，仅作旧档/地图旁证）

| 工具 | 数据源 | 用途 |
|---|---|---|
| `audit-save.py` | `cn_lineage_ledger.json` + `map_stats.s3db` | 按 `records` 重算谱系/死因、判违宪/待核/疑点；`--strict` 有违宪项退出 1 |
| `audit-anomalies.py` | 账本 + `map.wbox` + `map_stats.s3db` | 五类异象：女性继位、氏族超限、未改名改氏、国家种族变更、前后代无关系。女性继位按内核 `ResolveLaws` 口径取**前任上下文**；`FemaleOnly` 判合规，`MaleOnly` 判疑点，无证据判待核；前任 Actor 不可用且文化为 matriarchy 时提示回退风险 |
| `audit-world.py` | `map.wbox`（deflate 压缩存档 JSON） | 整张地图实际状态：种族/王国/氏族/姓氏/法度/分宗/引用完整性；与账本交叉核对 |

```powershell
python Tools/scripts/audit-save.py [save10] [--kingdom 明国] [--out report.md] [--strict]
python Tools/scripts/audit-anomalies.py [save12] [--out report.md]
python Tools/scripts/audit-world.py [save12] [--out report.md]
```

**注意**：这三支脚本的 docstring 仍写「v4 账本」，不认 `countries[].dynasties` 与 `wars`（v12 新增两表）。新档审计以 3.1 为准；三支脚本保留用于地图侧（`audit-world.py`）与历史报告复核。

### 3.4 分工一句话

- `--audit-save`：账本**内部**自洽（朝表/事件/流水/战争）。
- `audit-world.py`：地图**外部**事实（谁还在、什么种族、氏族多大）。
- `audit-save.py` / `audit-anomalies.py`：旧口径违宪与异象扫描，当前版本档可能漏报，不作验收门。`audit-anomalies.py` 的结论段一律按本次存档数据生成，不写死国名、年份与人口数；女性继位判定已改按前任上下文，`FemaleOnly` 不再误报，法度证据不足单列「待核」。

## 4. 运行时 / 实机

| 工具 | 用法 | 说明 |
|---|---|---|
| `Tools/scripts/watch-log.ps1` | `-Once -Tail 300` / `-Path <logs 目录>` / `-All` / `-Filter '正则'` / `-OutFile _tmp\watch.log` | 跟 `%USERPROFILE%\AppData\LocalLow\mkarpenko\WorldBox\Player.log`；红=异常/编译失败，黄=宗法异常，青=`[CN_Lineage]`，绿=`[CN_Chronicle]`，紫=`[CN_PERF]` |
| `反馈收集器/Feedback.cmd`（分发包）→ `collect-feedback.ps1` | `-SaveName save16 -Tester 名 -Note "…" -Mode lite -Interactive/-NonInteractive -GameRoot …` | 测试者一键生成反馈 zip（自述+manifest+环境+日志+存档）；只读游戏，只往桌面写包 |
| `DevFeedback.cmd` / `DevFeedbackLite.cmd` → `dev-feedback.ps1` | `-Mode auto\|full\|lite -Note -SaveName -Interactive -NoTriage -NoOpen` | 开发自测一条龙：收包 + 自动分诊；输出 `_feedback\dev`（已 gitignore） |
| `Tools/scripts/triage-feedback.ps1` | `-Bundle <zip> [-NoAudit] [-OutDir _feedback]` | 解压、打印版本/指纹/日志尾部、自动跑三支 Python 审计、写 `triage.md` |
| `Tools/scripts/cache-hit-rate.ps1` | `-SessionFile <jsonl/目录> -Last N -Json -IncludeSidechain` | Claude Code 会话 prompt cache 命中率；本地日志口径，非服务端账单 |
| `[CN_PERF]` + `--bench` | 见 2.2 | 内核 / Harmony 热路径耗时 |
| `Tools/scripts/watch-live.ps1` | `pwsh -NoProfile -File Tools/scripts/watch-live.ps1`（可加 `-StatePath`、`-DiagPath`、`-ChiefPath`、`-StatusPath`、`-LogPath`、`-LogDir` 覆盖默认路径） | **实机巡检一次**：①性能增量——`Player.log` 自上次偏移起的 `SLOW`/`HANG`/真异常（Discord 等已知噪音单独计数）、error 日志新增 `missing text:` 条数、账本快照静默秒数；②机制体检——读 diag 账本与宗子任期快照，检查王位空悬（≥10 年未裂国）、宗祧空位（≥5 年未解）、本年新增近亲婚（`max(父系距,母系距) ≤ 2` 或直系）、氏族超硬线 288 人、宗族事件/单国君主记录触顶、婚姻边长期为零。退出码 0=无异常、1=有异常；偏移与轮次写回 `_tmp/live-poll/state.json`。只读，不改游戏文件 |

## 5. 打包分发

```powershell
Tools/scripts/pack-release.ps1 [-Version <版本>] [-NotesFile 说明.txt] [-WithChecks] [-NoZip]
```

- 白名单、必需清单、输出目录与随包例外一律以 `Tools/scripts/pack-release.ps1` 头部的 `$copyFiles`/`$copyDirs`/`$requiredFiles`/`$requiredDirs` 为准；本表不复制清单。
- 输出目录与命名以脚本头为准：默认在 `E:\Game\输出mod\` 下按短名＋版本＋时间戳建目录（含 zip、`files.sha256.json`、可选发布说明）；`-OutDir` 落在 `Mods\` 内会被拒（D46）。
- 打包前必须先 `run-checks` 全绿（`-WithChecks` 代跑）；验收段另跑 `check-trait-icons.ps1`。
- 版本号单一来源 = 模组根 `mod.json` 的 `version`；`-Version` 只改暂存副本。
- 交付 zip 名 `<游戏版本>+<短名><模组版本>.zip`，如 `0.51+宗法制2.2.1.zip`；`-GameVersion`（默认 `0.51`）、`-ShortName`（默认 `宗法制`）是外部约定，模组版本号取 `mod.json`。不带英文名、不加括号——本模组只面向中文用户，英文名仅用于开发目录 `Mods\ChineseName`。包内目录 `<短名><版本>`（如 `宗法制2.2.1`），与 `mod.json` 的 `name` 一致。
- 含中文的 `.ps1` 保持 UTF-8 带 BOM（PS 5.1 按 ANSI 解析，见 `docs/HANDOVER.md` §七）。

## 6. 任务卡

```powershell
python Tools/scripts/task.py new --type <类型> --title "标题"
python Tools/scripts/task.py list [--status open]
python Tools/scripts/task.py set --id T-YYYYMMDD-NNN --status routed --squad … --route "…" --delivery …
python Tools/scripts/task.py note --id … --text "…"
python Tools/scripts/task.py close --id … --result verified --commit <sha> --note "…"
python Tools/scripts/task.py index
```

卡在 `.workbuddy/tasks/`；是记录不是规则源；`INDEX.md` 由脚本生成，不手改。

## 7. 文档地图：工具信息在哪

| 想知道什么 | 看哪里 |
|---|---|
| 有哪些工具、什么时候跑、参数、输出、盲区 | **本文件** |
| 当前状态、下一步、未决项、实机验证项 | `docs/HANDOVER.md` |
| 工程纪律（0 warning、双份 GUID、PS BOM、Tools 下 .cs 会进游戏编译） | `AGENTS.md` §三/§十一 |
| 分层、挂接点、纯逻辑白名单、账本回归清单 | `docs/CODE_MAP.md`（清单以 `Tools/ledger-sim/LedgerSim.csproj` 为准） |
| 具体流程（怎么验证、怎么实机审计、怎么发版） | `.claude/skills/`：`project-verify`、`ingame-audit`、`release-pack`、`ledger-change`、`session-handoff`、`concurrent-edit` |
| 单支脚本的精确参数 | 脚本头 usage / `-?`（本文只做索引） |

**AI 的入口链**：`docs/HANDOVER.md` → `AGENTS.md` → **本文件** → 具体脚本头。改代码前还要按 AGENTS 顺序读宪法；工具不会替你决定规则。

## 8. 已知盲区 / 待补

- **地图 ↔ 账本没有自动对账器**：`--audit-save` 只验账本内部；`audit-world.py` 只验地图；「账本说有 30 城、地图只剩 4 城」这类不一致仍需人工比对。
- **播报 ↔ 账本没有对账器**：`--dump-text` 只扫 7 个文本模式，不校验播报条数与账本事件一一对应。
- **导出产物（`中文名导出/`）没有验收脚本**：目录结构、manifest、CSV 编码/BOM 目前靠人工看。
- **三支 Python 审计停在 v4 口径**，不认 `countries[].dynasties`、`countryEvents`、`wars`；新档请用 `--audit-save`。
- **`run-checks` 不跑 `--audit-save`**：它需要真实存档，CI/干净环境没有；属于「有档时手动跑」。
- **既有 3 个 CS0649 警告已于 2026-11-09 清零**（`GameStubs` 两字段显式 `= 0` 并注明镜像桩；`LegacyPolity.derived` 无读者，按死字段删除）。ledger-sim 与 verify-build 均回到 0 warning。
- **`vanilla.py` 的 `check` 只验存在性与参数个数**：证明不了 private/protected 能直调（Publicized 编译 vs 真实程序集），也证明不了真实时序；`callers/callees/impact` 依赖 codegraph，边有误解析，只当候选清单。
- **反编译索引是快照**：游戏更新后必须 `sync`，否则图查询仍是旧结论（`find/show/check` 读真实源码，不受影响）。
- **旧档不验**：按用户口径「只验新档」，低于 `LineageLedger.FILE_VERSION` 一律 fail-fast，不维护迁移/Diff 工具。

## 9. 变更记录

- 2026-11-14：新增 `Tools/scripts/watch-live.ps1`（性能增量 + 账本机制体检一次跑完，供会话定时任务调用）。
- 2026-11-10：`--audit-save` 的版本门改为跟随 `LineageLedger.FILE_VERSION`（当前 14），文档与报告模板不再写死 v12；`audit-anomalies.py` 删除硬编码的国名/年份/人口数与 N22 预设归因，结论改为按本次存档数据动态生成。新增 `--audit-titles` 与 v14 dump 重算。
- 2026-11-09：新增 `Tools/scripts/vanilla.py`（反编译源码索引/查询/契约校验）与 `docs/reference/VANILLA_SOURCE.md`；`run-checks` 增加 `vanilla-contract` 步（步数以脚本为准）；§0/§2.2 增条目；§8 修正「仍有 3 个 CS0649」的过时登记。
- 2026-11-08：新建本文件。新增 `ledger-sim --audit-save`（含 13 条 `AuditSaveCases`）；登记此前未入册的 `--dump-text`/`dump-chronicle-text.ps1`、`audit-anomalies.py`、`audit-world.py`、`dev-feedback.ps1`、`triage-feedback.ps1`、`check-mod-copies.ps1`、`check-lineage-architecture.ps1`、`task.py`、`cache-hit-rate.ps1`。
