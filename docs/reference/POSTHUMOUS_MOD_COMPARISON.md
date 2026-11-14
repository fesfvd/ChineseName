# 与《庙号谥号》（TemplePosthumous）逐项对比调研

日期：2026-11-12　类型：一次性调研（reference）　证据：T-20261112-003

本文只记录事实与差距。任何一条被采纳为规则，须另行走宪法 / DECISIONS，本文不作规则源。

被比较对象：`D:\IDMsz\常规\谥号庙号模组\TemplePosthumous`，作者祖歌，v1.0.0，8 个 `.cs` 共 3142 行 + mod.json + icon.png，无测试、无文档、无本地化。
本法本条线：`Code/Debug/ReignTitling.cs`(495) + `ReignScore.cs`(1418) + `LineageLedger.cs`(3220) + 40 条名号用例。

---

## 0. 本次验证证据（实跑）

```
Tools/scripts/run-checks.ps1   EXITCODE=0   45.1s（热缓存）
  build             0 error / 0 warning
  succession-sim    通过 1229，失败 0（含 300 例模糊）
  ledger-sim        201 cases / 4043 assertions / 0 failures
  naming-sim        7858 assertions / 0 failures
  assets            OK（563 词库 / 605 生成器 / locales ch+cz）
  vanilla-contract  89 处 AccessTools 引用，全部与反编译源码一致
  architecture      0 violations
```

名号用例（5 个文件，40 例 / 518 个断言调用点）：

| 文件 | 例数 | 断言点 |
|---|---|---|
| TitlingCases.cs | 6 | 65 |
| TitlingEvidenceCases.cs | 4 | 20 |
| TitlingPoolCases.cs | 3 | 30 |
| DynastyEpochCases.cs | 7 | 53 |
| CountryHistoryCases.cs | 20 | 350 |

数据容量（逐条解析，非估算）：庙号池 Founder 6 / Restored 5 / Second 3 / End 6 / Direct 62 / Collateral 62 / Later=Capacity 52；年号 24×24=576；谥字 97（上 63 / 中 16 / 下 18）；有典双谥 38；派生双谥 1046；可选名号 `CombinationCount` = 1181；Family 7 类。

对方侧（`grep`/`wc` 实测）：catch 62，空 `catch { }` 44（71.0%）；`Debug.Log` 18 + `LogError` 5；反射调用 76（GetMethod 35 / GetField 19 / GetProperty 7 / Invoke 15），`Type.GetType` 8；庙号池 50 条去重 50；谥字 53 条去重 52（`惠` 重复录入）；历史年号 746 条去重 709。

---

## 1. 对方的真实能力边界

能用的部分：

- 四级政体对应四套称号：帝国「庙号+谥号+皇帝」、王国「谥+王」、公国「谥+公」、共和「国父/守法者」。礼法方向上自洽（见 §3.1）。
- 年号只给帝国，取自 746 条真实历史年号（贞观、洪武…）。
- 追封：新帝即位时把前两任同宗先王改写成帝号，UI 标「由「某帝」追封」。
- 地图年号浮标：首都坐标锚点，`〔贞观三年〕`，15 帧重建缓存。
- 谥号写进 `Actor.data.name`：任何原版界面都能看到帝号。
- 软桥：《国家经济》国库/物价/欠饷、《外交大修》政体/附庸，全反射、失败返回 false 后走默认算法。

不能用的部分（实测有效目标只有 3 个）：

| 挂接目标 | 原版是否存在 | 结果 |
|---|---|---|
| `Actor.die` | 存在，private 4 参数（Actor.cs:6917） | 生效 |
| `MapBox.clearWorld` | 存在（MapBox.cs:648） | 生效 |
| `KingdomWindow.showStatsRows` | 存在，internal override（KingdomWindow.cs:169） | 生效 |
| `Kingdom.destroy` | **不存在** | 静默跳过 |
| `MapBox.loadMap` | **不存在**（只有 `TestMaps.loadMap(int)`） | 静默跳过；换图清理实际靠 clearWorld 误打误撞 |
| `Kingdom.addTrait` | **不在 Kingdom 声明**，在 `MetaObjectWithTraits.cs:305` | `GetDeclaredMethods(Kingdom)` 得 0 个，`_lastGovTraitByKingdom` 永空 |

副作用：`RemoveDeadKingdom`、`_lastGovTraitByKingdom` 两条路径从未运行；`dynasty_broken` 只被读、只被写 false；`DebugLogs` 只声明和清空、从不写入。

---

## 2. 本条线确实强于对方的地方

| # | 维度 | 我方证据 | 对方反例 |
|---|---|---|---|
| 1 | 持久化 | 独立 JSON、`FILE_VERSION=14`、显式迁移、先写 `.tmp` 再改名（LineageLedger.cs:557/658-772） | 分隔符字符串塞 `Kingdom.data`，升级靠改 key 名（HistoryData.cs:38/581/588）。改 key 即弃档，无迁移 |
| 2 | 亡国留史 | 国家档案独立于裁剪，终局快照冻结末王/城数/人口（LineageLedger.cs:576/2360-2401），`CountryIndexWindow` 可开已亡之国 | 历史只存在活 `Kingdom.data`；国灭史灭 |
| 3 | 判定输入 | 死亡现场取证 + 冻结快照，幂等（KingDeathPatch.cs:27-34；LineageLedger.cs:1454-1492） | 死亡当下现读城数/人口/国库，事后补算即读到 0 |
| 4 | 确定性 | 全链无随机源，年号 seed 由 `toId/seq/generation` 定序（ReignTitling.cs:204-219/368） | 6 处 `UnityEngine.Random`（758/1212/1381/1397/1412/1426），读档重算不可复现 |
| 5 | 可解释 | 每条谥号带 `posthumousReason`：谥法解 + 双谥出处 + 八项指标 + 功德分（ReignScore.cs:1348-1378） | 只有字，无理由字段 |
| 6 | 规则密度 | 1181 组合 / 7 族 / 38 有典双谥 / 恶谥须过证据门（ReignScore.cs:833-881） | score 区间直接发号，无证据链；谥字 52 |
| 7 | 一朝不重号 | 按朝切池，跨朝各自起（ReignTitling.cs:122-182/344-380），池尽置空（:288-297，用例断言） | 按整国累计，改朝后太祖永生不得；池尽 `return baseTemple` 重号（1382/1396/1411） |
| 8 | 验证 | 11 步门禁全绿 + 40 名号用例 / 518 断言点 | 0 测试、0 工程、0 文档 |
| 9 | 失败可见性 | `Code/` 128 个 catch，0 个全空 | 62 catch 里 44 个全空；HistoryData.cs:198 一个王国抛异常则本轮其余全部不记名号，1478 定名失败连日志都没有 |
| 10 | 挂接纪律 | 精确签名 + `vanilla-contract` 门禁把 89 处 `AccessTools` 目标做成构建期检查 | 3 个目标不存在且不告警 |

---

## 3. 缺口清单

严重度：高＝会产生错误结果或违宪；中＝能力缺失或口径不一致；低＝卫生问题。

### 3.0 已否决的需求（不要再提）

**N1 不要求帝号出现在原版单位 / 城市面板。** 两条理由，都是硬事实：

- 名号身后才有。庙号是祔庙之名、谥号是易名之典，活着的时候不存在，原版活人面板本就没有该显示的内容。对方把帝号拼进 `Actor.data.name` 是为了绕开 UI 工作量，属实现手段，不是产品需求。
- 原版可见性已经满足，且走的是接管而不是污染：
  - 世界日志（游戏内播报）已由 `WorldLogPatch` 接管，第三人称称谓统一走 `ChronicleText.WorldTitle`（国号+谥号+王，D106 明确不用庙号），驾崩、即位、战事、改元句里出现的就是帝号（ChronicleText.cs:438-446）。
  - 原版历史窗 `world_history` 已挂「世界全史」入口，点开是自建宽窗（WorldChronicleEntryPatch.cs:12-30，D142，`clickShow` + `WorldLogWindow.OnEnable` 双注入）。
  - 自建侧另有本纪窗、传承页、国史窗、往昔之国。

因此 `data.name` 不写名号是**唯一正确做法**，不是取舍（反面论证见 §4 D3）。

**N2 不做第三方模组的接洽。** 已定为不做项：不桥接《外交大修》《国家经济》等外部模组。名号判定只认本账本自有事实，代价是放弃「政体分级 + 国库/物价信号」，此代价已知并接受。对方 `EconBridge` 的反射契约因此不构成缺口，只作为「若将来改主意」的实现参考。

### 3.1 能力缺口（对方有、我们没有）

**G3【高，但先要改宪法】无追封/追尊。** 全仓只有 `LineageIdentity.cs:104` 一句注释。对方的追封实现在血缘与功绩上都错（只追两代、要求 score≥20），但「新帝追尊父祖」这个制度动作我们完全没有。
前置冲突：宪法 11.12.4 明文「名号一旦落盘不得改写」。追封的本质就是改写已落盘的记录。要做必须先动宪法的这一句，不能直接写代码。

**G4【中】政体不分层，公国君主称王。** `Regnal()` 收尾恒用「王」（ReignTitling.cs:486-495），而 `RealmName` 承认「公国/王国/帝国/共和国」并存，存档里确有「夏尔哈比公国」。礼法上齐桓公、宋公不称王；我们把公爵抬成王。对方按政体给「公/王/皇帝/国父」，方向正确（细节错见 §4）。

**G5【中】旁支入继在名号上不可辨识。**
`Temple()` 只有 5 个分池分支，没有一处看 `degree`（ReignTitling.cs:267-272）；`CollateralTemples` 只被 `BuildLaterTemples` 合并（:92-93），从不单独取用。合并时 Direct 在前，`LaterTemples` 前四位是显宗/肃宗/敬宗/宪宗。
连带事实：`世宗` 属 `SecondTemples`，被排除在 `LaterTemples` 之外，因此**一生只能发给第二任**；汉世宗、周世宗、明世宗那一路在别的位置永不可达。
代码注释（:71「旁支入继偏好世宗、仁宗、孝宗」）与实现相反，同时也与 `docs/reference/CHRONICLE_DATA.md`「直系/旁支共用字集」相反。

**G6【低】亡国号是死数据。** `EndTemples` 6 条（哀宗/怀宗/思宗/熹宗/僖宗/懿宗）只在 `BuildLaterTemples` 里被排除（:103-104），从未被任何分支取用；`DirectTemples`/`CollateralTemples` 里同名 6 条也被同一过滤剔除。净效果：这 6 个号永不出现。
这不是「误发给守成之君」（见 §5 更正），但意味着金哀宗、明思宗这类史实无法表达；且 `:263` 已对 `CountryEnded/DynastyFall` 直接置空，两条规则叠在一起等于「亡国号不存在」。要么接进「出奔/失国而未终朝」场景，要么从两张池里删净。

**G7【中低】庙号没有「已死」门。** `Temple()` 与 `Grant()` 都不检查死亡；`Grant` 的补号循环（:384-392）会把 `endKind = Abdicated` 的**在世**退位者补上庙号。宪法 11.16.4 只禁「退位活人定谥」，没禁立庙，留了口子。

**G8【中】短祚门过严。** `adult && served`（deathAge≥20 且在位≥5）才给宗号（:265-272）。明仁宗在位十个月得仁宗、明光宗一个月得光宗、唐顺宗不足一年得顺宗，我们的规则把这三位全部判成无庙号。是简化，但与史例相反，需在文档声明。

**G9【中低】殇/伤阈值与《仪礼》不符。** 代码死<18 判殇、18–19 判伤（ReignTitling.cs:315-317；ReignScore.cs:1003-1011）。《仪礼·丧服》长殇十六至十九，殇本覆盖到 19 岁；且「伤」的判据是「未家短折」（婚姻状态），不是年龄档。18–19 岁被划成「伤」是两条都不对。

**G10【低】「冲」的判据出处待核。** `W("冲", Middle, "幼少在位曰冲", …)`（ReignScore.cs:205）未标出处；「幼少在位曰冲」不见于《逸周书·谥法解》通行本，属后世增益。同批 12 岁即位也判冲，偏宽。

**G11【中】字库里有「有典无例」的单谥，待逐字核。** 需复核名单：使、商、誉、比、长、克、度、圉、悫、匡、坚、节、直、正、戴、神。D41 已删掉敏/哲/素/惑/昏，同类问题未清完。注意「戴」有实授（宋戴公），不能一刀切。

**G12【中】年号发给所有君主，无口径声明。** 年号是天子建元之制，诸侯不建元（汉诸侯王奉汉年号）。我们给每个王发年号、一任一号不改元。对方把年号锁在帝国，这一点比我们合礼。要么声明「本作诸侯建元属拟制」，要么随 G4 一起分层。

### 3.2 工程隐患（我们自己的）

**E1【中高】账本挂接链无失败隔离。** `LineageLedgerPatch.Initialize` 连续 8 次 `harmony.Patch(AccessTools.Method(...))`，没有一处 null 判断（LineageLedgerPatch.cs:28-46）。任一目标在游戏小版本改签名，`null` 进 `Patch` 抛异常，其后的 `saveWorldToDirectory` / `finishMakingWorld` 全部不挂——而这条链正是落盘命门。`KingdomEndPatch.cs:23-32`、`KingdomWindowLedgerPatch.cs:34-42` 都有校验，说明是局部疏漏。
缓解现状：`run-checks` 的 `vanilla-contract` 在开发期拦（89 处全部一致），但运行时没有隔离，也没有告警。

**E2【中】读档损坏后仍会用空账本覆盖原文件。** `Load` 捕获异常只 `LogWarning` 后继续（LineageLedger.cs:769-772），内存里是空账本；随后 `after_save_world` 无条件 `Save`，把那份可能可修复的 JSON 覆盖掉。对比：对方没有独立落盘，反而没有这个风险面。

**E3【中】`MAX_RECORDS=400` 与宪法 11.12.4 有潜在冲突。** 裁剪从头部丢最老记录（LineageLedger.cs:557/3103-3106），而 `UsedTemples/UsedPosthumous` 只从现存记录统计（ReignTitling.cs:143-182）。朝祚超过 400 任后，被裁掉的太祖/太宗不再算已用，可能重发。宪法要求「一朝不重号」，这条链路在极长局下会破。

**E4【低】决策与文档三处口径不一。** D42/D47 写「池尽跨池借一个全朝未用的实有庙号」；`CHRONICLE_DATA.md` 写「池尽返回空，旧 D42 跨池借废止」；代码是返回空（`FirstFree`，ReignTitling.cs:288-297）。同时 D42 的「按继统类别选池」也没实现。三者需收口到一个事实源。
宪法 11.12.4 只要求「不重号」，代码置空是合规的，所以这不是违宪，是决策记录漂移。

**E5【低】`DynastyEpochs.Build` 在即位补号循环里被反复调用**，即位一次约 O(任数²)（ReignTitling.cs:384-392 → `EpochOf` → `Build`）。受 400 上限约束尚可，但属纯逻辑层，可缓存。

**E6【低】19 处无异常对象的 catch 只返回哨兵、不留日志**（如 LineageLedger.cs:3181/3196/3213、ExportRun.cs:154/171）。比对方 44 个空 catch 好一个量级，但同类问题只解决了一半。

**E7【低】`TitlingPoolCases.cs:211` 注释写「到一千一百八十三」，实现复算 1181**（用例阈值 ≥1180 仍通过）。注释数字过期。

---

## 4. 对方做错、不能学的做法

| # | 做法 | 后果 |
|---|---|---|
| D1 | 用改 key 名当版本迁移（HistoryData.cs:38） | 每次升级清零老玩家全部名号史，无提示 |
| D2 | 历史只挂 `Kingdom.data` | 亡国即灭史，与「国史」承诺冲突 |
| D3 | 改写 `Actor.data.name`（166-169/1473-1476） | 污染存档；卸载后名字仍带「(太祖高皇帝)」；破坏别模组的名字解析；自己得靠 `name.Contains("(")` 当状态位来防重，名字本身含括号的君主永远无名号。**我们不走这条路不是取舍**：名号身后才立，活人面板无需显示；原版世界播报与原版历史窗入口已由本模组接管（§3.0 N1） |
| D4 | 挂不存在的目标且静默跳过（Main.cs:62-74）、用 `GetDeclaredMethods` 找基类方法（:77） | 三个功能从未工作，日志一片安静 |
| D5 | 44 个空 catch | 一处异常吞掉整轮记账；定名失败无任何痕迹 |
| D6 | `UnityEngine.Random` 定名 | 读档重算不可复现，无法写用例，无法解释「凭什么是武」 |
| D7 | 池尽重号 + 硬编码分支绕（1135/1145） | 长朝必现两个太祖 |
| D8 | 每 tick `Type.GetType("…,DiplomacyOverhaul")`（265/282/302/358/380）；`GovCacheTicks=30` 恰等于 tick 间隔 | 缓存形同虚设，长局吃帧 |
| D9 | Patch 别的模组的 `Government.DisplayName` 追加年号（1526-1561） | 所有拿该字符串做展示/比较/搜索的地方被污染，且没有「只限 UI」判据 |
| D10 | 死代码充数（`dynasty_broken`、`DebugLogs`） | 分支看似实现、永不成立，比没写更误导 |
| D11 | 年号不去重（202-226 只查本任有无） | 同国可出现两个「贞观」，与「随君更元」自述不符 |
| D12 | ≥6 城判帝国（457）、5/6 城摆动即翻转 `former_empire` | 王国被称皇帝，名号随疆域抖动 |

礼法层面另有实质错误（供参考，不作为我们的依据）：太宗按 score 给前三位（太宗是世次不是功分）；中宗给在位 3–10 年者（中宗是中兴义）；「惠」当低分惩罚号（惠是美谥，汉惠帝、晋惠帝）；王国/公国一律给中谥「平」（齐桓公、晋灵公皆诸侯而有美恶）；自称「考明清礼法」实为 score 排位 + 随机抽取。

---

## 5. 本次被证伪或更正的结论

1. 「对方把亡国号（哀宗/思宗）按位次发给守成之君」——**不成立**。`EndTemples` 成员在 `BuildLaterTemples` 被显式过滤（ReignTitling.cs:103-104），`DirectTemples` 只用于构造 `LaterTemples`，从不作为发放池。真实问题是这 6 个号**不可达**（G6），不是误发。
2. 「对方 3152 行」——含 `mod.json` 的计数，代码实为 **3142 行**。
3. 「我方 169 个用例」——`run-checks` 实测 **201 cases / 4043 assertions**。
4. 「我们池尽会借祖号（D47 口径）」——代码当前**不借**，直接置空；D47 已被 `CHRONICLE_DATA.md` 声明废止，但 DECISIONS 未标注。
5. 「帝号在原版界面不可见，应补只读装饰」「应对第三方模组做软桥」——**两条都撤销**（见 §3.0 N1/N2）。前者把对方的实现手段误当成需求，且漏查了我方已接管的两条链路（世界播报 `ChronicleText.WorldTitle`、原版历史窗入口 D142）；后者属明确不做的范围决策。

---

## 6. 行动优先级

P0（低风险、不动规则，可直接排期）

1. 清死数据与错注释（G5 后半 / G6）：`EndTemples` 与 `CollateralTemples` 要么接入、要么删净；改掉 `ReignTitling.cs:71` 与实现相反的注释；`TitlingPoolCases.cs:211` 注释数字对齐 1181。
2. 账本挂接逐个 null 校验 + 分别 try（E1）。

P1（先决策、后代码）

3. 政体分层（G4 + G12）：王国称王、公国称公、帝国称帝、年号只给帝制；触及宪法 11.13.4、`Regnal`、全部呈现。对方方向对、细节错，可借方向不借实现。
4. 追封（G3）：必须先改宪法 11.12.4「名号一旦落盘不得改写」，否则不写代码。
5. `MAX_RECORDS` 与「一朝不重号」的冲突（E3）：要么给名号 used 集合单独留历史，要么在宪法写明朝祚上限。

P2（加固与补齐）

6. 读档损坏保护：异常时保留旧文件、禁用本次覆盖写、界面明示（E2）。
7. 字库逐字复核（G11）、殇/伤/冲阈值与出处（G9/G10）、短祚门声明（G8）、庙号死亡门（G7）。
8. 决策与文档收口（E4）：D42/D47 标注被替代，或改回实现。
