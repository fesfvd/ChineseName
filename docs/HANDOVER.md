# 交接文档

> 接手入口。本文只写「现在是什么状态、东西在哪、哪里还没验」。
> 规矩看 `AGENTS.md`，游戏规则看 `docs/PATRIARCHAL_CONSTITUTION.md`，取舍理由看 `docs/DECISIONS.md`，成文文风看 `docs/CHRONICLE_STYLE.md`。
> 体量由 `docs/DOC_BUDGET.md` 约束，超预算 `run-checks` 直接失败；实施过程与逐轮细节在 `docs/archive/HANDOVER_LOG_2026-11.md`。

## 一、当前状态（2026-11-14）

| 项 | 值 |
|---|---|
| 游戏 / 加载器 | WorldBox 0.51.2；NeoModLoader 1.2.1.1（BepInEx + Harmony） |
| 模组形态 | 无预编译 DLL：NML 运行时编译模组目录下全部 `.cs`（含 `Tools/`，本地工具用条件编译隔离），语法错误只在启动日志里炸 |
| 模组名 / GUID | 「中文名宗法制」/ `一米_中文名`（不可改） |
| 规则版本 | 宪法 **v1.31**（2026-11-14）。版本表见宪法 §11.6；每版为什么改见 `docs/archive/CONSTITUTION_REVISIONS.md` |
| 代码现状 | 命名系统、宗法（姓氏/氏族/规模/宗祧/王位/绝嗣/五服别族）、王位继承内核 P3–P6、账本 DTO v16、谥法两轴 P0–P3 均已落地。T-20261114-015：往昔双目录改页签直开独立宽窗，氏族统计加出过国王/领主两栏。T-20261114-017：大宗小宗图并入账本已灭宗并标注分出层级。T-20261114-018：出生性别比 105:100（宪法 2.8、D174）。T-20261114-020：兵役性别随法度（宪法 2.9、D176）。T-20261114-022：历史事实层落地（宪法 11.35、D177）——`lordships`/`reignFacts` 只增不裁、任次 `nextSeq` 绝对值、`clanTies` 去上限、旧档按尚存数据补种，世系页七行统计修好；P1 正文搬卷、P2 谱系瘦身另立卡。T-20261115-001：模组介绍对齐 2.2（TXT 重写至宪法 v1.31 口径、网页补性别比/兵役/世系统计），`模组简介.txt` 加入随包白名单。T-20261115-002：配置项创建改用两版装载器都认的六参 `AddConfigItem`（1.2.0.1 没有 `pSkipCallback`，此前旧版整包编译失败），新增 `check-nml-compat.ps1` 双 DLL 编译门。T-20261115-004：指引层收口——双账本定主从（IDC `events.jsonl` 权威、`.workbuddy` 卡人读视图）、SQUADS.md 为唯一 formation 注册表、AGENTS 订正 NML 1.2.1.1/目录表/版本 2.2/分发白名单、旧计划文档与 SMI 审计报告归档 `docs/audit/`、team-dispatch 升档四问③订正。挂接点见 `docs/CODE_MAP.md` |
| 静态门禁 | 2026-11-15 T-20261115-002 轮 `run-checks` 全量通过（all checks passed）：build 0 error/0 warning、nml-compat（旧 1.2.0.1 DLL）0 CS 诊断、继承推演 1539 通过 0 失败、账本回归 258 cases 5353 assertions 0 failures、naming-sim 7858 assertions、naming-runtime-sim 6 cases 52290 assertions、assets 563 库 42 文件 605 生成器、name-quality 0 error 27 warning、vanilla-contract 98 处一致、architecture 0、doc-budget OK（日志 `_tmp/run-checks-20261115-nmlcompat.log`） |
| 实机 | **大面积未验收**，见 §1.1。所有「已实现」都只是静态证据：编译、推演、对象替身不证明 Harmony 时序、prefab 与真实鼠标/触控 |
| 内测 | 反馈收集器随包分发（D91），零提问双击出包；首轮尚未开始 |

### 1.1 未验收清单

判断口径：下列条目**没有**人进游戏看过，或看过之后又改了代码。

- **实机反馈项待复验**：D84–D87（本纪注文/年号、核查表收口与宽度、世系图拖动/卡片/父母入口、失宗记录、宗子摄理、配偶开关与排行称谓）、D94–D95（播报归因与事件扩充、文言开关）。
- **只过静态校验**：D97–D100（列表输入与滚动条、家谱平移与亡者焦点、本纪宗谱入口/语义配色/承继叙述、死亡事实冻结与 DTO v8）。
- **内核与账本批次**：D110–D130；其中 D146（旧档同名双族回归）做过**真实存档端到端核对**，其余只有 ledger-sim。D137：旧档里 clan 1 与 clan 146 都叫「寿春苗氏」，属历史双族，**不追溯改名**。
- **本轮与近两日**：D144–D171；T-20261112-005、T-20261113-012…020、T-20261114-001/002/004/005/006/007/008/009/011/012、T-20261114-015（往昔双目录宽窗与筛选排序、世系统计两栏，UI/Harmony 待实机）、T-20261114-017（大宗小宗图纳入已灭宗灰白卡与分出层级，UI 待实机）、T-20261114-018（出生性别比 105:100，Harmony prefix 待实机抽样）、T-20261114-020（兵役性别随法度，文化特质写入待实机）、T-20261114-022（历史事实层与七行统计，待实机）、T-20261115-002（旧装载器兼容，配置 API 与编译门，待实机）。
- **验收单 §69–§74**（2026-11-14 新轮）是为上面这批写的实机清单，逐条打勾前不得写「完成」；§0–§68 已归档在 `docs/audit/ingame/CHECKLIST_2026-11.md`，编号不变。
- **不能靠静态证据回答的问题**：女性继承（Q41，需按清单逐项核对）、分宗次数（Q1）、宗子表（Q2）、谥法两轴实际观感、播报在真实战争节奏下是否打断。

### 1.2 逐轮说明

按日期与编号的逐轮实施记录（做过什么、验证输出是多少、当时的口径与限制）在 `docs/archive/HANDOVER_LOG_2026-11.md`，2026-11-14 精简前的全文快照也在那里。**不要按日志判断当前状态**，它只是记录。

## 二、路径

| 用途 | 绝对路径 |
|---|---|
| 仓库 = 模组根（工作区） | `E:/Game/WorldBox.God.Simulator/Mods/ChineseName/` |
| 游戏根 | `E:/Game/WorldBox.God.Simulator/` |
| 反编译原版源码 | `E:/Game/源码/Assembly-CSharp/`（工程 `E:/Game/源码/Assembly-CSharp.sln`） |
| 原版查询工具 | `python Tools/scripts/vanilla.py`（无参数看帮助；镜像在 `%LOCALAPPDATA%\ChineseName\vanilla-src`） |
| 发版输出 | `E:\Game\输出mod\`（**绝不能放进 `Mods/`**，D46） |

## 三、读什么

| 顺序 | 文档 | 什么时候读 |
|---|---|---|
| 1 | 本文 | 每次接手 |
| 2 | `AGENTS.md` | 工程规矩、代码纪律、构建校验、已知陷阱 |
| 3 | 宪法 | 改任何玩家可见规则之前 |
| 4 | `docs/CODE_MAP.md` | 要定位代码、找挂接点 |
| 5 | `docs/DECISIONS.md`（索引）→ `docs/decisions/` | 要推翻旧取舍，或问「为什么当初这么定」 |
| 6 | `docs/TOOLS.md`、`docs/CHRONICLE_STYLE.md` | 跑工具 / 写成文句子 |

不是规则源：`DECISIONS` 只记理由；`CODE_MAP` 只记结构（以代码为准）；`TOOLS` 只记入口（以脚本头为准）；`docs/reference/` 是参考资料；`docs/archive/` 是历史，**不要据此实现**。

## 四、数据契约

- **数据键**：全部常量在 `Code/Constants/DataS.cs`（61 个 const），字符串只在那里拼；禁止在别处硬编码 `chinese_clan_surname`、`founder_actor_id`、`clan_tier`、`founder_generation`、`parent_clan_id` 一类键名。
- **账本 DTO**：版本 **16**，字段只增不改语义；升级必须配显式迁移（`LineageLedger` 内迁移函数），缺失字段按哨兵处理，不得让旧档读出空值当 0。
- **不变量**（改代码不能破，全文见 `AGENTS.md` §五）：姓终身不变；同族同姓；族姓由始祖定；两套继承共用 `LineageRuleCore` 但区分君统/宗祧；继承由内核决定不回退原版；补丁幂等。
- **规模常数**：软水位 48 / 96 / 192，硬保险丝 ×1.5，无特质 96，以 `LineageRules.CLAN_SIZE_*` 为唯一源（D147，宪法 8.1.5）。软水位不是入族闸门。

## 五、校验

```powershell
cd E:/Game/WorldBox.God.Simulator/Mods/ChineseName
Tools/scripts/run-checks.ps1            # 全量门禁
Tools/scripts/run-checks.ps1 -Verbose   # 推演逐条打印
Tools/scripts/verify-build.ps1          # 只编译（0 error 0 warning）
Tools/scripts/verify-ledger.ps1         # 只跑账本回归
```

通过标准：`run-checks` 退出码 0 且 summary `all checks passed`；每一步的具体门禁见 `AGENTS.md` §三，工具细节见 `docs/TOOLS.md`；文档预算（`docs/DOC_BUDGET.md`）由 `check-doc-budget.ps1` 在同一次运行里强制，超限同样退出码 1。前置条件：.NET 6 SDK、模组必须在 `<游戏根>/Mods/` 下（csproj 向上四级推游戏根）。

存档审计（回答「规则在真实世界里真的成立吗」）：跑长局后导 save16，用 `docs/audit/` 下的审计脚本核对死亡、继承、氏族上限、硬性违宪条数；步骤见 `.claude/skills/ingame-audit/`。

## 六、实机验收优先序

1. **先验本轮**：`docs/CHECKLIST_INGAME.md` §69–§74（2026-11-14 批次，动过账本、继承内核、出生性别、文化兵役与历史事实层）。
2. **再验实机反馈项**：D84–D87、D94–D95 —— 这些是玩家报过的症状，回访成本最低。
3. **然后验 D110–D130 内核批次**：重点看旧档进入后是否出现同名双族、世系断边、王位空悬不续。
4. **最后跑长局**：500 年以上，看女性继承、分宗次数、宗子表、群雄逐鹿，并留 save16 供审计。

不允许的顺序：先跑长局再补小验 —— 长局把能定位的现象都搅在一起，成本最高。

## 七、已知缺陷（未修或有边界）

| 位置 | 现象 | 状态 / 边界 |
|---|---|---|
| 继承 | 同名双族、族姓不一致的旧档 | 不追溯修正（D137）；新档不受影响 |
| 继承 | 世系断边（父母已亡、Actor 已回收） | 死亡前已冻结身份；回收后不重建（D97–D100 口径） |
| 播报 | 真实战争节奏下事件密度过高 | 未实机调，属观感项 |
| Harmony | 补丁失败只写日志、不崩游戏 | 改动后**必须看日志**，静默失败比崩溃难查 |
| UI | 世系图大窗自绘浮层与拖动层级 | 自动探针通过 ≠ 真实鼠标/触屏通过 |
| UI | 文本框高不足会整块不画（UGUI Truncate 生成 0 顶点） | 矩形高至少字号 ×1.3；截图才能发现 |
| 命名 | name-quality 仍有 27 条 warning | 已知既存，errors-only 跑；不是回归 |
| 结构债 | `Tools/` 下的本地工具靠条件编译隔离 | 新增工具源码必须带宏，否则进游戏编译（陷阱表） |
| 结构债 | `Tools/scripts/` 下脚本需兼容 PS 5.1 | 含中文的 .ps1 必须 UTF-8 **带 BOM** |

## 八、下一步

1. 进游戏按 `docs/CHECKLIST_INGAME.md` §69–§74 验收 2026-11-14 批次，逐条记结果；失败项按 `rule-change` / `ledger-change` 回到对应层。
2. 复验 D84–D87、D94–D95 的实机症状是否消失。
3. 跑 500 年长局 + save16 审计，核对女性继承、分宗次数、宗子表、群雄逐鹿。
4. 修 §1.1 里尚未收口的任务卡（含 N21 相关遗留）。
5. 内测首轮：打包（`release-pack`）→ 收集器回收 → 按 `triage-feedback` 分诊。
6. 命名线残留：兽人名字中缀、三族文化与现实词库的进一步对齐（未排期）。
7. 文档：新增决策写进 `docs/decisions/`（`_TEMPLATE.md`），只在 `docs/DECISIONS.md` 索引里加一行；现状变化改本文，工程规矩改 `AGENTS.md`。

## 九、交接检查表

接手时逐条确认，任一为否就先补齐再动手：

1. 读过本文与 `AGENTS.md`，知道规则版本是 v1.31。
2. 跑过 `git status`，知道哪些文件是**别人**的未提交 WIP（不整文件覆盖、不 `git add` 整文件）。
3. 跑过一次 `Tools/scripts/run-checks.ps1`，或确认最近一次结果的日期与范围仍然覆盖当前改动。
4. 明确本次任务的档位（T0–T3）与预算，写进意图卡。
5. 知道「静态通过 ≠ 实机通过」，不会把推演结果当实机结论。
6. 知道文档预算硬门（`docs/DOC_BUDGET.md`），新增内容前先确认放哪一类（规范/状态/记事）。
7. 提交、打包、发版都需要用户明确授权，本文件不构成授权。
