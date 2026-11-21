# 质量小队审查报告：2026-11-17/18 未提交批次

> 记事文档：记录本轮审查的完整 findings，不进默认读取路径。修复后请在本文对应条目下追加处置结果（只追加，不改原文）。
> 记录：IDC `work-20261118t160735z-7611d3b4`（IDC-CHINESENAME-20261118-011，outcome=completed）；任务卡 `T-20261119-001`（verified）。
> 小队：质量小队——主判 `code-elegance-review`（agent_082cb718），证明 `project-verify`（agent_53ebc224 / 独立验证记录 work-20261118t161030z-2b831e61）。

## 一、范围与方法

- **范围**：工作区未提交 diff（94 文件 +2304/−4274）+ 同批 4 个未跟踪生产新文件（`Code/Constants/CountryOrigins.cs`、`Code/Debug/DynastyName.cs`、`Code/Lineage/VacancyPartitionPlanner.cs`、`Code/Patches/TooltipLocalizePatch.cs`）与 7 个未跟踪工具文件。
- **批次对应**：DTO v17–v19、庙号身后定号（D187 / v1.36 订正）、改朝即换代＋断统分地（D191 / v1.34）、空悬出路与立国来源（D192 / v1.35）、创业判据（D193 / v1.36）、国史记年精简（D194 / v1.37）。
- **方法**：逐文件读 hunk + 完整函数与调用链；逐条核对 D187/D190–D194 与宪法 v1.34–v1.37 条文；对原版 `City.joinAnotherKingdom` / `Kingdom.capturedFrom` 查了反编译源码。
- **性质**：review-only，未改任何代码。

## 二、结论

- blocker：0；should-fix：6；nit：6；另列待实机 7 组。
- 未发现会崩、损数据或确定性违宪的问题。DTO v17→v19 只增不改、缺字段哨兵、旧档不回填均守住；`StartsDynasty` 收口朝界判定、`DynastyName` 唯一拼装入口、删除绝嗣裂国旧路径与 `MayCheckExtinction`/`GetEvidencedPrimaryPartnerId` 删得干净，无半截兼容层。
- S1/S2/S3 标 PLAUSIBLE，需先补用例定级；S6/N6 需用户裁决口径。

## 三、Findings

严重度：blocker（会崩/会错/违宪/数据损坏）、should-fix（维护债/性能/重复真相）、nit（命名/可读性）。

### should-fix

**[S1][PLAUSIBLE] `Code/Debug/ReignTitling.cs:508–512` — 创业判据只验「首朝首任在账本第 0 条」，没验 D193 的第二条「该朝确由此人开」**
- 失败场景：模组中途装入的旧档，账本从国家中段开始记录：首朝首任（record 0，epoch.index==1 && epoch.start==0）实为继承者，`accessionKind` 为空 → `countryFirst=true` → 他死后同朝有人交班时，Grant 的补号循环（`ReignTitling.cs:678–687`）按新判据给这位继承者发「太祖」。
- 修法：`countryFirst` 加一条「首朝 `founderId` 与该人一致，或首任即位年＝首朝 `foundedYear`」，皆不可考时维持现口径并写注释；补 ledger-sim 用例（mid-history ledger，record 0 是继承者 → 不得太祖）。
- 定级所需证据：旧档迁移路径里 record 0 是否真的可能带 `previousId>0`（用合成旧档夹具在 ledger-sim 复现一次；确认可达则升 blocker——违宪发号）。

**[S2][PLAUSIBLE] `Code/Debug/LineageLedger.cs:4097` — RecordAccession 的 founder 回填分支未排除 Provisional**
- 失败场景：5.5.9 无前任空悬（ledger 无任何 reign 记录且前任快照缺失）到期走摄政：`CurrentAccessionKind=Provisional`、`previous==null`、首朝 `founderId<0` → `dynasty.founderId/founderName` 被写成摄政者，朝表「太祖」变成临时执政，违反宪法 5.4.2「写 Provisional，不写 Founder／不换太祖」。
- 修法：该分支加 `CurrentAccessionKind != AccessionKinds.Provisional`（回填只认 `StartsDynasty` 或首个 `LawfulAccession`）；`DynastyEpochCases` 补「摄政即位不改 founderId」断言。

**[S3][PLAUSIBLE] `Code/Lineage/VacancyPartitionPlanner.cs:289–293` vs `:307` — 「最强者」席与宣称概率 p 用了两把尺**
- 失败场景：块 A 5 城 10 兵、块 B 1 城 100 兵 → 最强席按城数给 A；B 兵力 10 倍于 A 却无席位，且 p(A)=10/110 的「兵力占比」口径与席位选择脱节。分地轮转与 `PickRegent` 都按兵数排序，唯独最强席按城数。
- 修法：先在宪法 5.7.6 定死「实力」口径（建议与 p 同尺：兵数降序、城数破平），再改 `Claim`；`VacancyPartitionSim` 补「城多兵少 vs 城少兵多」用例。宪法与设计稿现均未定义「实力」，需先定口径。

**[S4] `Code/Lineage/PatriarchalSystem.cs:625、654、675` — Extinction 一次门只写不读（死写＋误导注释）**
- 失败场景：`rebellion_extinction_v1` 写进每份存档，但全代码已无读者（`RebellionConsumed` 只被 MinorRegency/ForeignReform 路径调用，`MayCheckExtinction` 已随本批删除）；三处注释宣称「一次门……保存重载不重做」，实际防重做靠的是 `king_vacant_since` 重置。后来者按假门排查空悬重做问题会扑空。
- 修法：删三处 `ConsumeRebellion(..., Extinction)`（或在 `DataS` 注明该键 v1.35 起只读兼容）；注释改述真实防重机制。

**[S5] `Code/Lineage/SuccessionEffects.cs:445–452` vs `Code/Debug/LineageLedger.cs:923–936` — 朝姓取值两份同口径实现**
- 失败场景：`SurnameOf` 与 `ResolveHouseSurname`（族姓→本人姓）各自为政；后续调整回退序只改一处 → 建国钩子（KingdomFoundingPatch 用 ResolveHouseSurname）与即位路径（Install 用 SurnameOf）写出的朝姓分叉，同一朝两处姓氏不同源。
- 修法：抽到双方都直链的纯文件（如 `Code/Debug/DynastyName.cs` 旁，ledger-sim/sim 都可链），两处变转发；至少互相写指针注释，并各补一条口径一致性断言。

**[S6] `AGENTS.md:109`、`docs/TOOLS.md:188` — 分发输出命名与 pack-release.ps1 新口径漂移**
- 失败场景：脚本现产 `宗法制<版本>-workshop-<时间戳>\` 与 `0.51+宗法制<版本>.zip`（D186 后缀取消），两处文档仍写 `中文名<版本>（宗法制）-workshop-<时间戳>\`；下次按文档找产物或改命名的人会走错。
- 修法：两处删具体命名，只留「以脚本头为准」＋D46 铁律与白名单指针（AGENTS 自身已定「清单以脚本头为唯一权威」，命名同理）。

### nit

- **[N1] `Code/Lineage/SuccessionKernelTypes.cs:145`**：哨兵表述不一致——注释写「0 表示并入决策还没有目标」，字段初始化 `-1L`，Effects/Planner 均按 `>0` 判。统一成一个值并改注释。
- **[N2] 过期「群雄逐鹿」注释四处**：`SuccessionKernel.cs:39` 类头顺序表仍写「→ 群雄逐鹿 →」；`SuccessionKernelTypes.cs` Schism 注释称「旧路径仅作无分地快照时的退路」而 `PerformSchism` 在 partition 空时只告警、无退路；`PatriarchalSystem.cs:572` 注释、`:817` 日志文案仍写「强制群雄逐鹿／无法强制群雄逐鹿」。v1.35 后该路径已删，按注释找代码会扑空。
- **[N3] 残留误导注释**：`SuccessionEffects.cs:443`「回退本人的名（chinese_family_name）」——该键是姓（不变量 1），「名」字会误导；`LineageLedger.cs:4718–4723` ReadRealmStats 新旧两层 summary 叠置；`PatriarchalSystem.cs:801–802` 同样（第一段旧 summary 挂在了 `SumWarriors` 头上，`NoteVacancyExpired` 的注释被顶掉）。
- **[N4] `VacancyPartitionPlanner.cs:77`**：注释叠词「清君侧（清君侧）」。
- **[N5] `docs/DOC_BUDGET.md`**：「脚本名与 doc-budget 步骤名沿用」与 `run-checks.ps1` 已把步骤改名为 `doc-hygiene` 不一致（脚本名确实沿用，步骤名没沿用）。
- **[N6][PLAUSIBLE] 孤岛残档过期记录频率与条文不符，需用户裁决**：宪法 5.5.5(3) 写「每年只记一条空悬过期」，实现是每会话一条（`KingdomVacancyExpired` 仅有人即位时清除）且 `king_vacant_since` 重启十年时钟（重判十年一次）。若条文意指「每年至多一条」则实现更严、可改条文措辞；若确要「每年一条」需改实现。只影响日志，不影响玩法。

## 四、做对的关键点（抽样核对）

- 改朝不改国号收口彻底：`RealmNamer` 不再被 SuccessionEffects 调用，注释同步改写；`StartsDynasty` 单点判定贯穿 DynastyEpochs/LineageLedger/LineageReport/ChronicleExport。
- DTO v19 只增：`origin`/`originKingdomId` 空串/−1 哨兵、`houseSurname` 旧档不回填、`birthEvidenceVersion` 升 2 保留 v1 原值不回改（D189）。
- 旧入口删净：`MayCheckExtinction`、`GetEvidencedPrimaryPartnerId`、`CollectCountryEvents`/`CountryEventText`、`rebellion_extinction` 即位 tick 触发，均无残留调用方；旧断言按新规则改写而非删测留绿。
- `PerformAnnex` 的 `joinAnotherKingdom(target, false, false)` 与 `capturedFrom` 已对反编译核实（只建外交关系，无战争/统计副作用），和平易主成立。
- 新工具源 NML 隔离合规：ledger-sim 四个新 case 均 `#if LEDGER_SIM` 包住；Tools/sim 新文件只声明 `SuccessionSim` 命名空间、不声明同名游戏类型，符合既有约定。

## 五、待实机项（静态证据无法证明，全部只过编译与推演）

1. **断统分地整条**（`PerformPartition`：首都转回旧国 → 承接者即位 → 各块 `makeOwnKingdom(pRebellion:false)` 和平自立 → 城随块易主 → 旧国无地次年 5.6 注销）：时序只在 `VacancyPartitionSim`（纯规划器）与编译层验过，真实世界对象与 Harmony 时序未验。
2. **摄政与并入**：`PolityState.Provisional` 持久化与重载、皇家氏族不随摄政更换、任次/本纪显示「摄政」、并入后 Annexed 事件与 5.6 注销链路。另注意 `regency.ConsumesReign=true` 会把摄政者写进「一生一次即位」名单（ReignedIds）——在世被罢黜后不得再即位，是否符合 5.4.2「不算承统」需实机或规则澄清。
3. **篡位不改国号**：prefix 跳过原版 `execute` 后 `kingdom.name` 真不变；国史标题/目录「刘氏汉国→李氏汉国」、筛选「只篡位」、导出统计「被篡 K」的实机渲染。
4. **庙号 v1.36 创业判据**：新死之君按三事发号、篡立自高祖起、旧档只补空号不改写既有号；阈值（70/60/倍疆/半疆）需按多个 v17 实机档复核。
5. **UI 数据行**：本纪窗口「数据」开关（`ChronicleWindow`）与国史数据行折叠（`CountryHistoryWindow`）的渲染、折行、滚动位置保持；导出文件名改用朝代名后的重名/长度表现。
6. **嫡妻确立（D189）**：`ConsortOf` 在真实出生事件流的占位时序与 `ReclassifyConsort` 重判已取证子女的实际效果。
7. **TooltipLocalizePatch**（未跟踪新文件，save15 登记）：`showNormal` prefix 注入 `LocalizedTextManager` 在实机悬停时无 missing error、显示逐字不变、语言切换后注入条目是否丢失。

## 六、验证报告（证明员 · project-verify）

- 命令：`powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/run-checks.ps1`，2026-11-19 00:11 完成，退出码 0。日志：`_tmp/run-checks-verify-20261119.log`（UTF-16 原始输出）、`_tmp/run-checks-verify-20261119-utf8.log`（转码副本）。
- 结果（抄自本次日志原文）：
  - mod-copies：OK（single copy，guid 一米_中文名）
  - build：**0 error / 0 warning**
  - nml-compat：SKIP（未提供旧 NeoModLoader.dll，与上次相同；非本次改动引入）
  - succession-sim：**通过 5067，失败 0**（模糊测试 300 例完成，ADULT_FIRST=True）
  - ledger-sim：**277 cases / 5519 assertions / 0 failures**（含大账本序列化 745 KB / 17 ms 在预算内）
  - naming-sim：**7858 assertions passed; 81 combinations; 8 migrations; 0 failures**
  - naming-runtime-sim：**6 cases; 52290 assertions; 15259 production Generate calls; 0 failures**
  - assets：563 词库 / 42 生成器文件 / 605 生成器 / locales ch, cz，OK
  - trait-icons：19 referenced, 19 png on disk，OK
  - clan-size-text：OK（48 / 96 / 192）
  - realm-suffixes：explicit_unknown=0，literal_unknown=0（fullname_unmatched=208 为报告数据，非失败）
  - name-quality：**errors=0 warnings=27**（已知既存，非回归），generators=339，names=16950，empty=0，static=0/0
  - vanilla-contract：AccessTools 引用 104 处，全部与反编译源码一致
  - doc-hygiene：OK；architecture：OK（0 violations）
  - summary：**all checks passed**
- 与上次（T-20261118-011，2026-11-18 21:22）对比：逐项完全一致，零升降。
- 失败逐条：无。未跑项：仅 nml-compat SKIP（环境无旧 DLL）。
- 结论：**全绿**。UI/Harmony/prefab 静态通过不代表实机正确，见 §五。

## 七、处置跟踪

2026-11-19 处置完毕（宪法升 v1.38，记录 `work-20261119t043443z-3ce7b9a6`）。用户裁定：S3 按兵数降序、城数破平；N6 改条文。

| 条目 | 状态 | 处置 |
|---|---|---|
| S1 | 已修（v1.38） | `Code/Debug/DynastyEpochs.cs` 的 `DynastyEpoch` 加 `foundedYear`（Polities 分支取 `polity.foundedYear`，legacy 分支取 `YearOf(founder)`）；`Code/Debug/ReignTitling.cs:512` 改为「首朝首任在账本第 0 条」且「本任即位年＝首朝元年」两条并判（D193 两条判据），元年不可考时维持旧口径；用例 `Tools/ledger-sim/TempleFounderCases.cs`「v1.38：正文裁掉开国记录后，中段之君不得祖号」 |
| S2 | 已修（v1.38） | `Code/Debug/LineageLedger.cs`（原 :4102）补 `provisional` 排除，Provisional 不得写 `founderId`（宪法 5.4.2）；用例 `Tools/ledger-sim/TempleFounderCases.cs`「v1.38：摄政即位不算开朝，不改首任」 |
| S3 | 已修（v1.38） | `Code/Lineage/VacancyPartitionPlanner.cs` Claim() 最强席比较顺序改为 Warriors 降序 → Cities.Count 降序 → LeaderId 升序；宪法 5.7.6 补「实力」定义（快照 `countWarriors()`，一人多城取最高一城，p 的分母同为各参与者此数之和）；用例 `Tools/sim/VacancyPartitionSim.cs`「断统最强席按兵力不按城数」（20 号 4 城 32 兵 vs 30 号 1 城 40 兵） |
| S4 | 已修（v1.38） | 删 `Code/Lineage/PatriarchalSystem.cs` 三处 `ConsumeRebellion(..., RebellionCause.Extinction)`，`ApplyVacancyLimit` 去掉 `pPreviousId`；`SuccessionEffects.GateKey` 对 Extinction 显式抛 `ArgumentException`（不再静默借用别门键）；`Code/Constants/DataS.cs:121` 删 `rebellion_extinction_v1` |
| S5 | 已修 | `SuccessionEffects.SurnameOf` 改为转发 `LineageLedger.ResolveHouseSurname`，口径只留一份 |
| S6 | 已修 | `AGENTS.md:109`、`docs/TOOLS.md:188` 删死目录名，改为指向 `pack-release.ps1` 脚本头 |
| N1 | 已修 | `Code/Lineage/SuccessionKernelTypes.cs:144-145` 注释改为「-1 表示并入尚无目标，读方按 > 0 判」 |
| N2 | 已修 | Schism 注释改「留在 Pending 等空悬计时」；`SuccessionKernel.cs:39`、`PatriarchalSystem.cs:572`／:817 的「群雄逐鹿／无法强制」改为「断统分地／无法断统分地」 |
| N3 | 已修 | `SuccessionEffects.cs:442`「本人的名」→「本人的姓」；`LineageLedger.cs:4721` 两条叠置 summary 合成一条；`PatriarchalSystem.cs` 空悬过期的 summary 移到 `NoteVacancyExpired` 上方 |
| N4 | 已修 | `VacancyPartitionPlanner.cs:77`「清君侧（清君侧）」→「清君侧」 |
| N5 | 已修 | `docs/DOC_BUDGET.md:22` 写明脚本名 `check-doc-budget.ps1`、步骤名 `doc-hygiene` |
| N6 | 已修（v1.38） | 宪法 5.5.5(3) 改为「每次到期至多记一条空悬过期，无法执行时重置计时、下一个十年再判」；实现不改 |
| 漂移 | 已修 | `docs/decisions/D193.md:18` 5514→5519 并补 v1.38 说明；`docs/HANDOVER.md` 规则版本升 v1.38、§九 检查表第 1 条同步 |

验证（2026-11-19，`Tools/scripts/run-checks.ps1`，日志 `_tmp/run-checks-dynastyname.log`）：build warnings 0；继承推演 **5074 通过 / 0 失败**；ledger-sim **279 cases 5537 assertions 0 failures**（较修前 277/5519 增 2 case / 18 assertion，即本批新增用例）；naming-sim 7858、naming-runtime-sim 52290；name-quality 0 error / 27 warning（既存）；vanilla-contract 104 处一致；doc-hygiene OK；architecture 0 violations；**all checks passed**。未进游戏：§五 1–7 仍待实机。另同步 `docs/CHECKLIST_INGAME.md` 两处日志串（「强制群雄逐鹿」→「断统分地」）与 5.7.4 全境参与的口径，避免实机验收按旧串找日志。本批改动**未提交**（未获授权）。

### 补记：朝标题未用朝代名（2026-11-19 实机截图发现，非本报告原 12 条）

截图里「君主纪略」展开历代后，朝标题是「前朝 · 太原（第 221 年起）」，本朝也是「本朝 · 太原」——只写国号，没按宪法 10.8.7 写朝代名。原因是这条链路自建朝表起就只透传国号：`Code/Debug/DynastyEpochs.cs` 的 `DynastyEpoch` 只有 `realm`，国史/目录走的是另一条 `PolityView.dynastyName`（`DynastyName.Build`，唯一拼装入 `Code/Debug/LineageLedger.cs:2967`），君主纪略这条没接上。

处置：

- `DynastyEpoch` 加 `dynastyName`（Polities 分支取 `polity.dynastyName`；旧账本无王姓时在 `Build` 末尾退回国号）与只读 `DynastyLabel`。
- `LineageReport.LedgerRow` 加 `dynastyName`／`DynastyLabel`，从 `epoch` 透传。
- 标题行三处改读 `DynastyLabel`：`Code/UI/KingdomLineageTable.cs`（纪略页签与宽窗）、`Code/UI/ChronicleWindow.cs`（本纪全史）；文本导出两处（传承表 `【前朝 · …】`、本纪 `── 第 N 朝 · … ──`）；`Code/Debug/ChronicleExport.cs` 国史「朝代」章补「朝代名」。
- 用例：`Tools/ledger-sim/DynastyEpochCases.cs` 的「D104：本纪默认只出本朝，全史保留前朝」加 5 条断言（行带朝代名、标题不用裸国号、改朝跟新姓、导出文本含朝代名），并给夹具补 `CurrentHouseSurname`（真机由 `SuccessionEffects` 在即位时写入）。
- 退化路径按 10.8.7 保留：旧档无王姓→只写国号；新朝国号未由改名回调写入时→写「某氏」。
- 复跑 `Tools/scripts/run-checks.ps1`：build 0/0、继承推演 5074/0、ledger 279 cases 5537 assertions 0 failures、naming 7858、runtime 52290、vanilla 104、doc-hygiene OK、architecture 0、**all checks passed**（日志 `_tmp/run-checks-dynastyname.log`）。UI 部分待实机。
