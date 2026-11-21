# 改朝即换代：国号、朝代名与国史口径的统一设计

> 状态：设计稿 v2（2026-11-18 修订），已并入用户本轮裁决；未定稿、未实施。本轮只写设计与实施依赖，不改运行时代码、宪法正文、账本格式或史书实现。
> 关联：D190（改朝与战争解耦，其“改朝即停战”一条已作废）、宪法第九章与第十章 10.8、`LineageLedger` 国家/朝档案、`CountryHistoryReport`、`ChronicleExport`、`docs/CHRONICLE_STYLE.md`。
> 前稿：本文件 v1（法统断绝、内叛与国家来源史录一体化设计）的断统与内叛部分仍然有效，§4.5 起保留；v1 的“改朝＝换国号”前提已被推翻，按 §0 重写。

## 0. 本轮裁决（用户原话，优先于本文其他一切表述）

| # | 裁决 | 原话/依据 |
|---|---|---|
| 1 | 改朝＝朝代更替，不是改国号，国家不断 | “如果一个国家的历史没有断，中间改朝了……他的国号是不会变的，就是游戏里直接显示了国家名，这个就是国号”（m00157） |
| 2 | 变的是王室与继承者血脉；朝代按血脉命名 | “变的是王室和继承者的血脉，就按他们的血脉来命名他们的朝代，刘汉，李汉，张汉。朱明之类的”（m00157） |
| 3 | 篡位不算亡国，但必须新增历史记录表达 | “篡位不算亡国但是我们要新增历史记录来表达这一事件，因为原版不足以表达”（m00157） |
| 4 | 本纪、国史、各类历史记录都要新增表达 | “而我们的本纪包括国史，各种历史记录也需要新增一些表达内容”（m00157） |
| 5 | 朝代名显示在模组 UI 与导出，格式＝姓＋氏＋国号＋国 | “朝代名就在于我们模组UI里面显示，模组导出功能里面显示，用他们的姓加上氏，比如刘氏汉国，李氏汉国”（m00166） |
| 6 | 世系进入本纪卷次 | “世系要进入本纪卷次”（m00166） |
| 7 | 幼主被废/摄政自立算篡位：默认不做 | “第 2 项 默认不做 对，就是这样”（m00157、m00166） |
| 8 | 战争结算移到国除；“逐战 endWar 并结算”仍批准，但不在改朝执行 | m00157 对“逐战 endWar(Peace) 并结算”答“是”，m00166 对“移到国除”答“对，就是这样” |
| 9 | 旧档不管 | “然后不管旧档”（m00157） |

推论（本文其余部分都建立在这三条上）：

1. **国家**由 `kingdomId` 标识，跨朝存续；**国号**＝国家显示名剥掉政权通名，改朝不改国号。
2. **朝代**＝一段王室血脉的统治期，一朝一名；**朝代名**＝姓＋氏＋国号＋国（刘氏汉国）。
3. **新国家**只由三类事件产生：自立建国（含分裂自立）、灭国后重建、创世放置。改朝永不产生新 `kingdomId`。

## 1. 目标与判据

要让同一份事实同时回答三个互不替代的问题，并且三个答案不互相污染：

1. 这个国家是什么？——`kingdomId`，国号固定。
2. 现在是哪一朝、谁的天下？——朝代（血脉段）＋朝代名。
3. 这一朝是怎么上来的？——即位性质（合法继位／篡位／改朝推戴／断统承接／自立建国）。

判据（可复算，不需要看代码猜）：给定一段国王序列与即位性质，任何人都能手算出国家数、朝代数与朝代名。

## 2. 三层模型

### 2.1 三层定义

| 层 | 载体 | 变化时机 | 今日是否已有 |
|---|---|---|---|
| 国家 | `CountryRecord`（`kingdomId`）＋`kingdom.name` | 建国、国除 | 有（`LineageLedger.cs:190`） |
| 朝代 | `CountryRecord.dynasties` 的一条 `DynastyRecord`（`LineageLedger.cs:461`） | 开朝、封朝 | 有 |
| 朝代名 | 派生字串：姓＋氏＋国号＋国 | 随朝代 | 无（需新增，见 §6） |

### 2.2 三个问题不能互相代替

- 用国号当朝代名 → 刘氏与李氏都叫“汉”，国史看不出换过血脉（今日状况）。
- 用朝代名当国号 → “刘氏汉国”被当成一个国家，同国被拆成两国。
- 用即位性质当朝代 → 同姓复辟被记成两次开朝，或反过来篡位被记成亡国。

### 2.3 反例走查（旧模型错在哪，新模型为什么不会）

设国号“汉”，刘氏两帝后无嗣，本国领主李氏继统：

- **旧模型**（`SuccessionEffects.cs:144` `reform = Outcome != Heir`）：`RenameKingdom` 生成新国名（如“李氏王朝”）→ `RecordCountryDynastyChanged` 用 `RealmName.Derive(pNewName)`（`LineageLedger.cs:2718`）把国号重算成“李” → 国史出现“汉”与“李”两个国家、旧国被记成终结、旧战争按 D190 停战。玩家看到国名变了，以为亡国重建。
- **新模型**：`kingdomId` 与 `kingdom.name` 都不动；封“刘氏汉国”、开“李氏汉国”；`accessionKind = Usurped`；战争不结算；本纪多一卷、国史仍一国两朝。

## 3. 仓库事实（现状与冲突点）

### 3.1 一把刀切三件事

`Code/Lineage/SuccessionEffects.cs:92-172 Install()` 里：

- :123-125 `CurrentAccessionKind = Outcome == Heir ? LawfulAccession : DynastyFounded`；
- :144 `bool reform = pDecision.Outcome != KingdomOutcome.Heir;`
- :147 `RealmNamer.RenameKingdom(pKingdom)`（改国名）；
- :149-151 `RecordCountryDynastyChanged(..., outgoing_realm, outgoing_name, pKingdom.name, ...)`（封旧朝、开新朝）；
- :154 `ApplyRoyalClanPolicy(kingdom, actor, reform)`。

同一个 `reform` 同时决定“改名”“封朝”“换太祖”“换王室政策”。新模型要求这四件事各自按事件类型取值，不能共用一个布尔。

### 3.2 改朝即改名（根因）

- `Code/Utils/RealmNamer.cs:18-46 RenameKingdom(Kingdom, bool pFounding = false)`：按种族模板重新生成 `pKingdom.data.name`；非建国时写 `RecordCountryRenamed(..., "改朝换号")`。
- `LineageLedger.cs:2718 string realm = RealmName.Derive(pNewName);` 注释标“宪法 11.13.2”，即账本按新国名重算国号。
- 结论：**国号事实的单一来源被绑在“改名动作”上**。只要改朝不调用 `RenameKingdom`，国号就天然不变；这是根因层，不是症状处特判。

### 3.3 即位性质只有两值

`Code/Constants/AccessionKinds.cs:10-16`：仅 `DynastyFounded`（异姓改朝/篡位开新朝）与 `LawfulAccession`（同朝继位）。篡位今天与改朝共用 `DynastyFounded`，因此史笔、筛选、统计无法分开。

### 3.4 朝界只认 DynastyFounded

`Code/Debug/DynastyEpochs.cs:116-139 StartsEpoch`：`accessionKind` 非空时只认 `== AccessionKinds.DynastyFounded`。**新增 `Usurped` 后若不改这里，篡位不会切朝，与本纪卷次＝朝代的裁决直接矛盾。**

### 3.5 朝代终结原因只有三种

`LineageLedger.cs:549 CountryEndKind`：`""` 存续 / `Removed` 国除 / `DynastyFall` 改朝。缺“被篡”。消费面：`WorldChronicle.cs:203`、`ReignTitling.cs:352`、`ReignScore.cs:705`、`ChronicleExport.cs:310`、`ExportTables.cs:325`、`CountryIndexData.cs:37/82-83/245`。

### 3.6 国名 ≠ 国号（证据）

词库生成的国名带政权通名：`word_libraries/default/通用/组合件/王国后缀.txt:1-3`＝王朝／帝国／王国；`word_libraries/default/动物特殊/企鹅人国名.txt:1`＝冰鳍王国、`:2`＝雪喙王朝、`:5`＝冰川帝国。剥掉通名才是国号（`RealmName.Derive` 已有此能力，见 `Code/Debug/RealmName.cs:87`）。

### 3.7 账本与派生现状

- `CountryRecord`（`LineageLedger.cs:190-245`）：`nameHistory`／`dynasties`（末项恒为本朝）／`lastKingId`／`endCities`。
- `DynastyRecord`（:461）：`index`／`realm`／`firstName`／`lastName`／`founderId`／`founderName`／`foundedYear`／`endedYear`／`endKind`／`inferred`。**没有稳定“王室姓”字段**，`founderName` 是姓名不是标识。
- `CountryEvent`（:514）＋`CountryEventKind`（:529）：Founded／Renamed／DynastyChanged／SplitFrom／SplitOff／CityLost／CityTaken／Ended／Note。无“被篡”。
- `PolitiesOf`（:2833-2868）已按“朝”产 `PolityView`，UI/导出已在列政体（`ExportTables.cs:54` 写“政体：N”）；`ExportRun.cs:81` 标题“（第 N 朝）”。术语当前是“政体”，新模型统一叫“朝/朝代”。
- 账本 DTO 现为 v17。

## 4. 目标模型

### 4.1 事件分类（七类，互不合并）

| 事件 | 内核出口 | kingdomId | 国号 | 朝代 | 战争 | accessionKind | CountryEventKind | 史笔 |
|---|---|---|---|---|---|---|---|---|
| 合法继位 | `Heir` | 不变 | 不变 | 不变 | 继续 | `LawfulAccession` | 无 | 继位 |
| 篡位（本国领主继统） | `LordReform` | 不变 | 不变 | 换朝 | 继续 | **`Usurped`** | **`Usurped`** | 篡位 |
| 择贤改朝（无血亲无合格领主） | `SageReform` | 不变 | 不变 | 换朝 | 继续 | `DynastyFounded` | `DynastyChanged` | 改朝 |
| 断统后宣称承统 | 断统分地（新增） | 不变 | 不变 | 换朝 | 继续 | `DynastyFounded` | `DynastyChanged`＋来源注 | 承统（仅首都持有者/最强者可宣） |
| 裂国自立（群雄逐鹿/强藩） | `Schism`＋`ExecuteRebellion` | **新** | 新国号 | 首朝 | 新国与旧国开战 | `DynastyFounded` | `SplitOff`／`SplitFrom` | 割据/清君侧 |
| 国除 | `removeObject` | 消失 | — | 封朝 `Removed` | **逐战结算** | — | `Ended` | 亡国 |
| 世界创世放置 | 原版 | 新 | 新国号 | 首朝 | 无 | `DynastyFounded` | `Founded`＋来源 | 受命立国 |

关键分界：**换朝不换国**（前三类＋承接）与**换国**（裂国、创世、重建）必须是不同的执行路径；今天它们共用 `ExecuteRebellion` 与 `RenameKingdom` 的痕迹，是必须拆开的接缝。

### 4.2 朝代边界规则（可复算）

`StartsEpoch(king, prev)` 为真，当且仅当：`accessionKind ∈ {DynastyFounded, Usurped}`。`LawfulAccession`、空值（旧档）不切朝。由此：

- 朝代条数＝切朝次数＋1；本纪卷数＝朝代条数（裁决 6）。
- 篡位切朝但不产新 `kingdomId`；裂国不切旧国的朝（旧国那一朝照旧，除非同时断统承接），新国从首朝起算。

### 4.3 朝代名规则（唯一入口 `DynastyName`）

`朝代名 = 姓 ＋ "氏" ＋ 国号 ＋ "国"`，例：刘＋氏＋汉＋国＝“刘氏汉国”。取值与退化：

| 输入 | 输出 | 说明 |
|---|---|---|
| 姓＝刘，国号＝汉 | 刘氏汉国 | 标准式（裁决 5） |
| 姓＝刘，国号空 | 刘氏 | 无国号可挂 |
| 姓空，国号＝汉 | 汉 | **旧档**：不回填、不推断（裁决 9） |
| 国号以“国”结尾 | 去掉重复后缀 | 只防“汉国国” |

- 姓＝该朝太祖的 `chinese_family_name`（姓终身不变，族姓已在入族时覆盖，故可直接用）；**开朝时写死进 `DynastyRecord.houseSurname`，此后不重算**（族姓后来可能变，朝代名不许跟着变）。
- 同一姓可反复开朝（两次“刘氏汉国”），朝代用 `index` 区分，不用名字做键。
- 生成逻辑只许在 `DynastyName` 一处，UI/导出/史书调用它，禁止各自拼字符串。

### 4.4 战争与结算

- **唯一结算点**：国家被移除（`KingdomManager.removeObject`，宪法 10.8.1 已规定 `Ended` 只由它写）。此处逐战 `WarManager.endWar(war, WarWinner.Nobody)` 并按实际战果写账本（`WarManager.cs:313`；`endWars(WarWinner)` 见 :77/81/89）。
- 改朝、篡位、断统承接、裂国：**一律不停战、不结算、不删战争对象**。裂国产生的新国与旧国、与其他新国之间不因分裂自动开战；现存 rebellion 战争由 `ExecuteRebellion` 显式发起，属正常外交事件。
- D190 的“改朝即停战”作废；“播报名随当时国号”因国号不再变化而自动消解（播报始终用国号）。

### 4.5 断统：法统宣称与按实力分地

断统不套用旧规划（宪法 5.7.3 现行规则是“首都与非负忠诚城留旧国、只让负忠诚城参与”），而是**全境重新分地**：

1. 正常合法王位继承。
2. 依宪法第九章执行境内绝嗣搜索与临时执政；血亲/摄理链未穷尽时不认定断统。
3. 本国认可的法统与临时执政候选均穷尽后认定断统；境外远支不召回、不阻止断统。
4. 冻结快照（首都、城市归属、忠诚、`countWarriors()`、在任领主、邻接），规划只读不重算（宪法 5.7.2）。
5. **分地**：全境每一城**含首都**都参与分配；参与者只有**原国境内的在任合格城主**；强者多得地——按实力降序切分成片相邻城市，强者拿多城、弱者拿单城（实力公式见 §9.2）。邻国城主不参与：跨国的土地转移是外交与战争的结果，不属于断统的内部重分。
6. **法统宣称（至多一位，仅两席）**：有资格宣称的只有两类人——**取得前朝首都者**与**分地后实力最强者**（同一人则只有一席）；其余城主一律割据，不得宣称法统。按“首都持有者→最强者”的顺序各掷一次，第一个成功者立即锁定，其后不再掷；两席皆失败即无人宣称。概率＝该城主 warriors ÷ 参与者 warriors 之和，骰值入档、可审计（宪法 5.7 的一次门）。成功者承接旧国身份：`kingdomId` 与国号不变，他名下城仍属汉国，开新朝（`DynastyFounded`），朝代名从他起算；**首都随法统走**，若他原本不据首都，首都这一城转归汉国。国号随人走，不随地图走。
7. **国除**：无人宣称、或宣称者一城未得时，汉国已无地——按宪法 5.6「无地之国」走 `KingdomManager.removeObject` 注销（这是“地被分完”，不是“因找不到继承人而销毁”，故不违 11.9），并在该点逐战 `endWar` 结算。
8. 随法统走出的城市留在汉国；其余城市随各自分到的领主立为**新国家**（新 `kingdomId`、`SplitOff`），或并入同一次分地中更大的新国；无主城归最近的有主核心。每城恰归一国，不造飞地。
9. 一次断统只提交一套分地计划，保证幂等（宪法 5.7 的一次门）。

断统全程**不改国号、不停战**；只有国家真正被移除时才结算战争。

### 4.6 内叛与断统的边界（v1 表格保留）

| 事件 | 中央状态 | 参与城规则 | 结果 |
|---|---|---|---|
| 清君侧 | 中央仍有君主/摄政 | 保留现行触发与负忠诚门槛（`RebellionPlanner.cs:43-46`） | 裂国（新 `kingdomId`）＋rebellion 战争 |
| 幼主摄政强藩内叛 | 摄政秩序仍在 | 同上 | 同上 |
| 异姓承统后强藩争立 | 新朝已立 | 同上 | 同上 |
| 断统和平自立 | 法统/摄理已穷尽 | 全境按地理规划，不看忠诚 | 中央承接（同国换朝）＋地方自立（新国） |

清君侧杀尽王室时，只有继承与摄理链也确实穷尽，后续才转入断统；不能凭“打赢了”直接改写事件性质。

## 5. 立国来源与朝来源

### 5.1 立国来源（国家层，一次性）

国家层的来源只记“这个实体最初怎样出现”。中文枚举（左列为档内取值，右列为人读名，显示名走 Locales）：

| 档内取值 | 中文名 | 触发事实 | 是否新增 |
|---|---|---|---|
| `Founded` | 自发建国 | 无主之城由合格城主自立，非叛乱路径 | 已有 |
| `RebellionFounded` | 叛乱建国 | 打清君侧旗号起兵夺地自立（`ExecuteRebellion`） | 新增 |
| `Seceded` | 断统割据自立 | 法统断绝后无宣称资格的城主据地立国，由旧国分出 | 新增（可与 `SplitOff` 合并） |
| `DivinePlaced` | 创世放置 | 世界生成时已存在，无前朝 | 新增 |
| `Restored` | 亡国重建 | 同一片地在前国国除后重新立国 | 新增，默认不做（C16 灭国不复辟） |

“承继前朝法统”**不在此表**：它承接的是同一个 `kingdomId`，属朝代层（§5.2），不是新国家。

### 5.2 朝来源（朝代层）＝首任即位性质

v1 曾拟 `DynastyOriginFact` 独立 DTO。按新模型可**取消**：一朝如何取得统治，已经由该朝首任的 `AccessionKinds` 表达（`Usurped`／`DynastyFounded`／`LawfulAccession`），`DynastyRecord.founderId` 与 `foundedYear` 已定位到人。不新增第四处存储，避免“来源事实”与“即位性质”两份数据互相打架。

## 6. 记录与显示清单（实施时逐条落）

| # | 位置 | 改动 | 为什么 |
|---|---|---|---|
| 1 | `Code/Constants/AccessionKinds.cs:10-16` | 增 `Usurped = "Usurped"` | 篡位与改朝必须在结构层分开 |
| 2 | `Code/Debug/LineageLedger.cs:549 CountryEndKind` | 增 `Usurped` | 朝代“被篡”终结原因 |
| 3 | `LineageLedger.cs:529 CountryEventKind` | 增 `Usurped` | 国史事件行（篡者、被废者） |
| 4 | `LineageLedger.cs:461 DynastyRecord` | 增 `houseSurname`（开朝写死） | 朝代名唯一原料 |
| 5 | 新 `Code/Debug/DynastyName.cs` | 姓＋氏＋国号＋国；退化规则 | 单一事实源，禁散落拼接 |
| 6 | `SuccessionEffects.cs:123-125/:144-151` | `Usurped` 映射；改朝不调 `RenameKingdom`；四件事拆开 | 根因：一把刀 |
| 7 | `LineageLedger.cs:2700-2750 RecordCountryDynastyChanged` | 国号改为“沿用 outgoing_realm”，不再 `RealmName.Derive(pNewName)`；记 `houseSurname` | 改朝不重算国号 |
| 8 | `DynastyEpochs.cs:116-139` | `StartsEpoch` 接受 `Usurped` | 否则篡位不切朝 |
| 9 | `SuccessionEffects.cs:575-577 OutcomeWord` | 增“篡” | 即位词与史笔 |
| 10 | `ReignTitling.CompleteAccessionName` | 即位名带朝代名指代 | v1 漏列 |
| 11 | `CountryHistoryReport`／`ChronicleExport.cs:318-325` | 朝代沿革段用朝代名 | 国史要能读“刘氏汉国→李氏汉国” |
| 12 | `CountryIndexData.cs:37/82-83/245` | 朝代行显示朝代名；筛选增“只看篡位” | UI |
| 13 | `ExportTables.cs:54`／`ExportRun.cs:75-81` | “政体”改“朝”；统计“国家：N（朝：M，篡位：K）” | 导出 |
| 14 | 播报与 `WorldChronicle.cs` | 篡位播报“李氏汉代刘氏汉国” | 玩家可见 |
| 15 | `docs/CHRONICLE_STYLE.md` | 跨朝指代规则：帝号仍“国号＋庙谥”，跨朝写全朝代名 | 文风唯一源 |
| 16 | 断统分地规划器（新纯逻辑）＋`KingdomLandless` 复用 | 按 §4.5 重写参与资格与切分；无地国除复用 5.6 现有实现 | 旧 5.7.3 规则与新模型冲突 |

本纪/世系（裁决 6）：本纪分卷＝朝代，卷名“＜朝代名＞（＜国号＞·第 N 朝）”；卷内以世系为骨架列该朝历君；同国多卷，跨朝不合卷。

## 7. 宪法修订清单（v1.34 已落盘，2026-11-18；本条只留改动点）

| 位置 | 现状 | 改为 |
|---|---|---|
| `10-data-layers.md:136` 10.8.8 | 国号一朝一号、同朝换人不换号 | 国号一国一号、可跨朝沿用；朝代名＝姓＋氏＋国号＋国，一朝一名 |
| `10-data-layers.md:134` 10.8.7 | 国号是朝的标识，改朝是换容器 | 国号不随朝代改，朝代名随血脉改 |
| `10-data-layers.md:130` 10.8.5 | 即位性质两值 | 三值：合法继位／篡位／改朝（含继承前朝法统） |
| `10-data-layers.md:140` 10.8.10 | 改朝亡的是朝，写 DynastyFall | 三种终结：随国亡 `Removed`／被篡 `Usurped`／被取代 `DynastyFall` |
| `10-data-layers.md:128` 10.8.4 | 帝号称国号 | 补“帝号跨朝可重名，指代须带朝代名” |
| `05-kingship.md:69` 5.4.3、`09-extinction-regency.md:65` 9.4.4 | 领主继统并改国号 | 领主继统即篡位：换太祖、换朝代、国号不变、不停战 |
| `05-kingship.md:109` 5.7.3–5.7.5 群雄逐鹿 | 首都与非负忠诚城留旧国，只让负忠诚城参与 | 断统改为全境按实力分地（含首都，仅限境内城主），旧国可至无地 |
| `09-extinction-regency.md:71` 9.5.1 | 灭亡仅指外部原因，继承失败不致灭亡 | 补注：断统分地致旧国无地 → 按 5.6 注销，仍不因“找不到继承人”直接销毁 |
| `05-kingship.md:77` 5.5.3 | 到期保留首都、只裂负忠诚城 | 到期按 5.7 断统分地全境；结局只有“有人承继”或“无地注销” |
| `05-kingship.md:79` 5.5.4／`:81` 5.5.5 | 裂国后计时重启、十年再乱 | 有参与者时一次性收口；无合格城主时保持空悬、每年只记一条过期，不注销 |
| `10-data-layers.md:122` 10.8.1 | 只有 `DynastyFounded` 切朝 | 切朝认 `DynastyFounded` 与 `Usurped` 两值 |

不动：10.8.1（`Ended` 只由 `removeObject` 写）、10.8.11（国祚按朝算）、9.5.2（新王国按新朝处理）、C16（灭国不复辟）。

## 8. 实施依赖图（每步一个可验证产物）

1. **纯逻辑（2026-11-18 已完成）**：`AccessionKinds.Usurped`＋`StartsDynasty` 判定、`Code/Debug/DynastyName.cs`、`DynastyEpochs.StartsEpoch` 认两值；产物＝`Tools/ledger-sim/DynastyNameCases.cs` 三例（刘氏汉国／退化表／篡位切朝而国号恒为汉）；证据＝`verify-ledger` 265 cases 0 failures、`verify-build` 0 warning。
2. **数据契约（2026-11-18 已完成）**：DTO v18，只增不改语义（`CountryEventKind.Usurped`、`CountryEndKind.Usurped`、`DynastyRecord.houseSurname`、`PolityView.dynastyName`）；旧档 `houseSurname` 空＝只显示国号；证据＝`UsurpationCases`（旧姓不回填、被篡不亡国、两朝两朝代名）。
3. **内核/效果层拆刀（2026-11-18 已完成）**：`Install` 三值映射（`Heir`／`Usurped`／`DynastyFounded`）；篡位不调 `RenameKingdom`、不停战、换太祖；证据＝`SuccessionEffects.cs:124` 三值、`UsurpationCases`（`kingdom.name` 不变、朝代条数＋1、被篡不亡国）。
4. **报告与 UI/导出（2026-11-18 已完成，待实机）**：`PolityView.dynastyName` 为唯一入口，目录行、国史标题、导出文件名与朝代节、本纪即位词（篡位）、目录「只看篡位」筛选同一模型；证据＝`ledger-sim` 文本用例＋`verify-build` 0 warning，观感待实机。
5. **国除结算（2026-11-18 已核，不新增结算点）**：无地之国仍由 `SweepLandlessKingdom` 走原版 `kingdoms.removeObject`；原版 `KingdomManager.cs:67-72` 对 `getWars(false)` 逐场 `removeFromWar(pKingdom, false)`，主攻/主守离场失败时内部 `endWar(..., WarWinner.Defenders/Attackers)`（`War.cs:218-225`）。我们的 `KingdomWarPatch.cs:26-32` 已挂 `War.removeFromWar`（finalizer 记 `RecordWarDeparture`，`pInPeace=false` 记战败）与 `WarManager.endWar`（postfix 记 `RecordWarClosed`），嵌套 `endWar` 延迟到离场确认后提交——逐战结算原本就在这条链上，账本 `WarRecord` 保留。证据＝`vanilla.py show KingdomManager.removeObject` / `show War.removeFromWar`＋`KingdomWarPatch.cs:41-86`。
6. **断统分地（2026-11-18 已完成，待实机）**：纯逻辑 `VacancyPartitionPlanner`（分地＋两席宣称＋骰值审计）、`ApplyVacancyLimit` 满 10 年改走分地、`PerformPartition` 执行（承接者即位、其余块建国、无地写 `kingdom_landless_since`）；证据＝`VacancyPartitionSim`（含 200 轮随机图不变量）＋`verify-build`。

## 9. 未决（逐条给默认值，用户未否决即按默认推进）

| # | 事项 | 默认值 |
|---|---|---|
| 1 | 断统后无人宣称法统 | 不空悬：汉国的城被境内城主分走，一城不剩即按 5.6 注销（国除）并逐战结算；有宣称者则换朝、国号不变 |
| 2 | 实力公式与地盘规模 | 实力＝`countWarriors()`（沿用 `PickLord` 口径）为主、城池数为辅；按实力降序轮转取城，相邻优先，强者所得城数 ≥ 弱者 |
| 3 | 宣称资格、顺序与概率 | 只有两席：取得首都者、实力最强者（同一人一席）；按此顺序掷，首个成功即锁定（**至多一位承统者**）；p＝warriors÷参与者 warriors 之和；骰值写进 `CountryEvent` 复查。首都随法统走（只转这一城） |
| 4 | 无主城归属 | 归最近的有主核心；一处都归不到时才随旧国残余留待下一轮 |
| 5 | 同姓复辟是否复用朝代标识 | 不复用：每次开朝生成新 `DynastyRecord`，名字可重复，键是 `index` |
| 6 | 战争结算细节 | 只在 `removeObject` 逐战 `endWar(Nobody)` 并按战果记账；不改 `WarWinner` 语义 |
| 7 | 立国来源枚举 | 按 §5.1 中文表：增 `RebellionFounded`／`Seceded`／`DivinePlaced`（`Restored` 默认不做）；`note` 仅人读 |
| 8 | 旧档 | 不迁移、不回填、不推断；篡位按 `DynastyFounded` 旧义显示为改朝 |
| 9 | DTO 版本 | v18，只增不改语义；缺字段走哨兵 |
| 10 | 帝号跨朝重名 | 允许重名；指代带朝代名 |
| 11 | 国号本身要改时 | 作为独立“国家更名”事件（`Renamed`），与改朝解耦 |
| 12 | 断统分地何时生效 | 法统阶梯（血亲／临时执政／领主／择贤）穷尽即认定断统、起算空悬，**满 10 游戏年（`KING_VACANCY_MAX_YEARS`）仍无人即位才分地**；用户 2026-11-18 裁决（m00267），不立即分地 |
| 13 | 断统时国内无一名合格城主 | 无参与者即无宣称者，王国保持空悬、每年只记一条过期，不注销（5.6 只处理无地之国） |

## 10. 验收草案

- `King=A(刘)→B(李, LordReform)→C(刘, SageReform)`：一个国家、三朝、三个朝代名（刘氏汉国／李氏汉国／刘氏汉国），`kingdom.name` 全程不变。
- 篡位用例断言：不调用 `RealmNamer.RenameKingdom`；旧战争对象仍在；`CountryEndKind.Usurped` 落在上一朝；本纪卷数＋1。
- 国除用例断言：逐战 `endWar` 被调用，战果进账本，`CountryEventKind.Ended` 只有一条。
- 旧档用例：`houseSurname` 空 → 朝代名退化为国号，不猜姓。
- `DynastyEpochs` 切朝数＝朝代表条数−1（含 `Usurped`）。
- `run-checks` 0 error 0 warning；纯逻辑与 `ledger-sim` 全绿；UI/史书实机待验。
- 断统（后置卡）：自然绝嗣与战争灭族进同一断统态；每城恰归一国；清君侧仍开战、断统不自开战。
- 空悬用例：无血亲且无合格城主 → 起算空悬、年满 10 年仍无人 → 保持空悬并只记一条过期（不注销、不每年重算）；有参与者满 10 年 → 分地一次收口。

## 11. 本文后续归属

达成规则共识后：规则进宪法第十章与第五/九章；取舍理由进 `docs/decisions/`（建议 D191：改朝即换代）；实现状态与未验项进 `docs/HANDOVER.md`；本文标已实施/废弃并归档，不与权威规则并存。
