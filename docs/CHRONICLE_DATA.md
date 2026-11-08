# 编年数据备要

本文件登记编年与本纪所倚仗的三样数据：**谥字**、**庙号池**、**编年事件 kind**。
凡补进代码的字号，此处必列出处；无出处者不入库——史官可以少写，不可编造。

---

## 谥字表（本轮新增）

单谥旧有九十三字，字字皆有《逸周书·谥法解》原文，本轮不重录，只记新增五字。
新增字一律照《谥法解》原句取义，不添一字私意；「适用档位」遵功德三档：上谥（功著）、中谥（无大功亦无大过）、下谥（败德短折）。

| 字 | 释义 | 出处 | 适用档位 |
| --- | --- | --- | --- |
| 考 | 考，成也。言其有所成就 | 《逸周书·谥法解》「考，成也」 | 上谥（守成） |
| 胡 | 保民耆艾曰胡；弥年寿考曰胡。取养老安民、享国长久之义 | 《逸周书·谥法解》「保民耆艾曰胡」 | 上谥（守成） |
| 神 | 民无能名曰神。无善可称，亦无可指之恶 | 《逸周书·谥法解》「民无能名曰神」 | 中谥 |
| 灵 | 乱而不损曰灵；好祭鬼怪曰灵。史书常用之恶谥（晋灵公、汉灵帝） | 《逸周书·谥法解》「乱而不损曰灵」 | 下谥 |
| 伤 | 未家短折曰伤。未及成家而早卒 | 《逸周书·谥法解》「未家短折曰伤」 | 下谥 |

有典双谥旧二十五条，本轮补十三条，皆有历代实有之谥号可证，两字亦皆在上表字库之内；谥法解仍逐字引自《逸周书》。

| 双谥 | 释义 | 出处（史例） | 适用档位 |
| --- | --- | --- | --- |
| 宣武 | 圣善周闻曰宣；克定祸乱曰武 | 北魏宣武帝 | 上谥（武功） |
| 武烈 | 有功安民曰烈；克定祸乱曰武 | 吴武烈帝（孙坚） | 上谥（武功） |
| 孝桓 | 辟土服远曰桓；慈惠爱亲曰孝 | 汉桓帝 | 上谥（武功） |
| 孝庄 | 兵甲亟作曰庄；慈惠爱亲曰孝 | 北魏孝庄帝 | 上谥（武功） |
| 孝惠 | 柔质慈民曰惠；慈惠爱亲曰孝 | 汉惠帝 | 上谥（文治） |
| 孝明 | 照临四方曰明；慈惠爱亲曰孝 | 汉明帝 | 上谥（文治） |
| 孝章 | 法度大明曰章；慈惠爱亲曰孝 | 汉章帝 | 上谥（文治） |
| 简文 | 平易不訾曰简；慈惠爱民曰文 | 晋简文帝 | 上谥（文治） |
| 孝安 | 好和不争曰安；慈惠爱亲曰孝 | 汉安帝 | 上谥（守成） |
| 孝顺 | 慈和遍服曰顺；慈惠爱亲曰孝 | 汉顺帝 | 上谥（守成） |
| 孝献 | 聪明睿智曰献；慈惠爱亲曰孝 | 汉献帝 | 中谥 |
| 孝和 | 柔远能迩曰和；慈惠爱亲曰孝 | 汉和帝 | 中谥 |
| 孝质 | 名实不爽曰质；慈惠爱亲曰孝 | 汉质帝 | 中谥 |

**补典前后**

- 单谥：93 → 98；
- 有典双谥：25 → 38（每条都带 Source 与史实门槛 Gate，只有事功对得上才配得）；
- 派生双谥仍由前缀表生成，字数未减；三档合计组合数 1165 → 1183。

旧字次序一律不前移、旧双谥一律不重排：判定取点积最高者，点积相同时旧条先取，
所以既有朝代的定谥不变（TitlingPosthumousRules 全绿即为此证）。

**考而未补者**

- 「太」「中」「世」：只见于庙号（太祖、中宗、世祖），非《谥法解》所载之谥字，不入谥库。
- 「贞」：《谥法解》有「清白守节曰贞」，字义可考；但旧库已以双谥「贞定」收其义，且与「正」「直」义近，
  单补会扰动既有排序，本轮不动，留待下轮连同回归用例一并补。
- 「熹」「桓」等字：多作庙号之「宗」号用字（熹宗、桓宗），单字谥的解诂不确，宁缺毋滥。

---

## 庙号池

一朝气号不重，庙号亦不重。池按继统方式分流，池内按偏好序取第一个未用者（FirstFree）。

| 池 | 用途 | 旧容量 | 现容量 | 条目 |
| --- | --- | --- | --- | --- |
| FounderTemples | 开国（第一代，非复国） | 6 | 6 | 太祖、高祖、烈祖、显祖、圣祖、成祖 |
| RestoredTemples | 复国（restored） | 5 | 5 | 中宗、世祖、中祖、烈祖、显祖 |
| SecondTemples | 第二代（dynastyGeneration == 2） | 3 | 3 | 太宗、高宗、世宗 |
| DirectTemples | 第三代起直系 | 48 | 62 | 见下 |
| CollateralTemples | 旁支入继（侄、甥、族、从、堂、表） | 48 | 62 | 与直系同一字集，只差偏好次序 |
| —— | 全朝兜底（各池去重并集） | —— | 70 | 62 宗号 + 8 祖号 |

**直系/旁支各补十四号**（一宗一朝，不作拟名；皆历代实有之庙号）

| 宗号 | 史例 | 宗号 | 史例 |
| --- | --- | --- | --- |
| 真宗 | 宋真宗 | 懿宗 | 唐懿宗 |
| 僖宗 | 唐僖宗 | 章宗 | 金章宗 |
| 圣宗 | 辽圣宗 | 道宗 | 辽道宗 |
| 熹宗 | 明熹宗 | 桓宗 | 西夏桓宗 |
| 惠宗 | 西夏惠宗、元惠宗 | 安宗 | 南明安宗 |
| 绍宗 | 南明绍宗 | 献宗 | 西夏献宗 |
| 烈宗 | 汉赵烈宗（刘聪） | 元宗 | 南唐元宗（李璟） |

注：「中祖」为旧拟名，DECISIONS D42 已将其记为复国池成员，本轮沿用不改；
历代并无「中祖」之号，故本轮新增一律取史有明载者，旧条目原样保留。

### 一朝六十位不重号的论证

- 直系与旁支**共用同一批六十二个宗号**，一个号一旦被某位君主用去，另一支也不会再用（共用同一个 used 集）；
- 开国、二世、复国各有专池（6 / 3 / 5），与宗号重名者由 FirstFree 自动跳过；
- 六十位混排的最坏配比（45 直系 + 10 旁支 + 3 复国 + 1 二世 + 1 开国）：
  旁支先占 10 号、二世与复国再占 4 号，直系池六十二号里至多被占去五六个，仍余五十余号 ≥ 45；
- 故六十位必得六十个互异庙号。用例 `Temple pool holds sixty kings without repeating` 以
  1 开国 + 1 二世 + 3 复国 + 10 旁支 + 45 直系混排实证；
- 若单池用尽（如六十五位直系，六十二号全满），则**跨池借位**：从全朝七十个实有庙号中取第一个未用者，
  先宗号后祖号——第六十三位得「太祖」、六十四「高祖」、六十五「烈祖」。用例
  `Temple pool borrows across pools when one pool is spent` 钉住此规则。

**口径变更（对 D42 的修订）**：D42 旧文为「偏好池用尽则从首位重来，宁可重号也不编不存在的庙号」。
本轮改为「池尽则跨池借一个全朝未用的实有庙号」——所借仍是历代实有之号，不算编造；
宁可让第六十三位直系借一个祖号，也不重号。此改动只影响六十二位以上的直系长朝，六十位以内行为不变。

---

## 编年事件 kind 表

一条编年 = 年 + kind + 已拼好的文言文本（见 Code/Debug/ReignEvent.cs）。kind 只增不改，UI 按 kind 分组。

| kind | 中文释义 | 现状 |
| --- | --- | --- |
| accession | 即位：开国 / 即位 / 复国 / 入继 / 改朝 / 幼主 / 改元 | `ReignTitling.Grant` 写入 |
| war | 战事：宣战、征伐、折损、和议 | `AddWarEvent` 写战果；`DiplomacyManager.startWar` 钩子写宣战/总体战 |
| territory | 疆域与户口损益 | 前任定谥时写总账；`City.joinAnotherKingdom` 钩子写城陷/易主 |
| division | 宗室分封 / 分裂 | `PatriarchalSystem.Split` 的皇家分宗写入 |
| disaster | 灾异：原版 17 灾 + 大饥 / 疫 | `WorldLog.logDisaster` 钩子 + 年度饥疫计数 |
| build | 营建：筑城 / 神庙 / 大殿 / 码头等 | `city_new` 播报 + `BuildingManager.addBuilding` 白名单 |
| diplomacy | 外交：结盟 / 散盟 | `AllianceManager.newAlliance` / `Alliance.leave` / `dissolveAlliance` 钩子 |
| revolt | 内乱：叛乱 / 裂国 / 王冠碎 | 播报 `kingdom_fractured/shattered` + 叛乱的城易主 |
| law | 法理：王崩/被弑、公族兴替/绝嗣、空位、宗子更替/摄理 | 播报 + `SuccessionEffects.ReportPending` + `ClanSuccessionPatch` |
| people | 人口：城毁民散 / 暴增 / 流亡 | `city_destroyed` 播报 + 年度人口对比 |

---

## 原版播报映射（asset_id → 编年）

### 总则

一条原版播报有两条去处，彼此独立：

- **入账**：`WorldLogPatch` postfix `WorldLogMessageExtensions.add` → `ChronicleFeed.Observe`，挂进该王国**当前在位者**的 `ReignRecord.events`。
  - 当前王只认运行时 `kingdom.king`（`LineageLedger.TryGetReigningRecord`）。**不再用 `kingdom.data.kingID`**：原版 `setKing` 不写 `data.kingID`，只有 `Kingdom.save()`（世界存档时）才写，用它会丢掉新王即位后的全部播报（D94）。
  - 去重键 `(year, kind, 文本前 8 字)`；每国每年每 kind 有准入上限（disaster 4 / build 3 / diplomacy 4 / revolt 4 / law 6 / people 2 / territory 6 / division 4；accession 与战果不设限）。
  - 取不到王国（外交、联盟、灾异）不在 `Observe` 入账；这些事实由源头钩子拿到 Kingdom 后再记（见下表）。
  - 例外只有两条：`king_dead/king_killed` 优先挂到死亡作用域冻结的那一任（`ChronicleDeath.Record`，身份确定），其次按消息身份键（`unit_id`，或读档回放时「王国 + 死亡年」唯一命中 `TryGetUniqueDeathRecord`），最后才退回 `RegisterForDeceased` 按 `special2` 倒序找同名最近一任；`kingdom_royal_clan_dead/kingdom_destroyed/kingdom_fractured/kingdom_shattered` 与 `SuccessionPending` 在无王时走 `RegisterToLastRecord`，挂账本最后一任。个人事件不得走例外。
- **接管显示**：开关 `LineageRules.CHRONICLE_TAKEOVER`（默认 **true**）打开时，`WorldLogPatch` prefix `getFormatedText` → `ChronicleFeed.Render`，命中文言模板就把原版白话换成文言并补回 `asset.color`。只换文本：不改 `HistoryHud` 条目、不建自己的播报、不碰存档日志。
  - 模组设置：**编年与史官 → 历史播报：文言**（`default_config.json` 的 `chronicle.takeover`，回调 `NameModeSettings.SetChronicleTakeover`）。运行时切换立即影响之后送入历史栏的播报；已经显示过的旧行不会回头改写。

`Render` 刻意不查「今天的账本状态」：读档时 `HistoryHud` 会重排旧播报，按今天的账本给旧行补「复国」「入继大统」等于用后事改写前事；年份也优先按 `WorldLogMessage.timestamp` 换算。**唯一的例外是死亡句**：它只按消息身份键找到死者那一任，读该任在死亡时冻结的 `deathNarrative`（不重算、不看现任王/当前国号）；零命中或多命中一律保留旧文本。

战胜 / 战败**不在本表**：胜负早已由 `KingdomWarPatch` → `RecordWarOutcome` → `ReignTitling.AddWarEvent` 记成 `kind=war`，播报只是事后公告，再记一遍就是同一件事两行账。

### 映射表（21 条具名 asset_id + disaster_* 前缀族）

| asset_id | kind | 文言模板 | 入账 | 备注 |
| --- | --- | --- | --- | --- |
| king_new | accession | 「{国}王{王}即位。」（复国 / 旁支入继另有「复国」「入继大统」） | 仅补缺 | `ReignTitling.Grant` 已写过即位，`HasEvent` 命中则不重记 |
| kingdom_royal_clan_new | law | 「{国}立{族}为公族。」 | 是 | 发生在 setKing 内部时先挂起，建记录后落到新王 |
| kingdom_royal_clan_changed | law | 「{国}{新族}代{旧族}为公族。」 | 是 | 旧族名取 `special2`，新族取 `special3`；同上先挂起 |
| kingdom_royal_clan_dead | law | 「{国}{族}绝嗣。」 | 是 | 无活王时退账本最后一任 |
| king_dead | law | 有账本：`DeathSentence` 冻结句（庙号+谥号王号+姓名 + 崩于某城 + 享年）；无账本：「{国}王{王}崩。」 | 是 | 死亡作用域把死者 `unit_id` 写到这条消息；按确定的那一任落账（D100） |
| king_killed | law | 有账本：同上，句中用「遇弑/见弑」；无账本：「{国}王{王}为{凶手}所弑。」 | 是 | 同上；`special3` 为凶手，`unit_id` 被改写为死者 |
| king_left | law | 「{国}王{王}去位。」 | 是 | 播报发生在 removeKing 之前，走当前王 |
| king_fled_city | law | 「{国}王{王}出奔{城}。」 | 是 | |
| king_fled_capital | law | 「{国}王{王}出奔都城。」 | 是 | |
| diplomacy_war_started | war | 「兴兵伐{国2}。」/「{国1}来伐。」 | 是（源头钩子） | `logNewWar` 不设 `kingdom`；`DiplomacyManager.startWar` postfix 对攻守双方各记一条 |
| diplomacy_war_ended | diplomacy | 「{战争名}之役罢。」 | 否 | 战果已由 `KingdomWarPatch` 记成 war，避免双记 |
| total_war_started | war | 「尽起国中兵。」 | 是（源头钩子） | `startWar` 的 total-war 分支记攻方「尽起国中兵」，并为每个防守方记「X来伐」 |
| alliance_new | diplomacy | 「与{国}结盟，约为兄弟之国。」 | 是（源头钩子） | `AllianceManager.newAlliance` postfix，双方各一条 |
| alliance_dissolved | diplomacy | 「{盟名}之盟散。」 | 是（源头钩子） | `Alliance.leave` prefix / `dissolveAlliance` prefix |
| log_city_revolted | revolt | 「{城}叛。」 | 否 | 反编译确认 0.51.2 无调用者；保留映射，不硬造 |
| kingdom_fractured | revolt | 「{国}裂，诸城自立。」 | 是 | 无活王时退账本最后一任 |
| kingdom_shattered | revolt | 「王冠碎于{国}，诸城分王。」 | 是 | 同上 |
| city_new | build | 「筑城于{城}。」 | 是 | |
| city_destroyed | people | 「{城}陷，民散。」 | 是 | 胜负另有 war 通道，城毁记人事 |
| kingdom_destroyed | war | 「{国}亡。」 | 是 | 无活王时退账本最后一任 |
| kingdom_new | law | 「{国}肇建社稷。」 | 是 | 新王国 data.kingID 仍为 -1，P0 后按运行时 king 入账 |
| disaster_*（前缀族） | disaster | 「{灾名}于{城}。」 | 是（源头钩子） | `WorldLog.logDisaster` postfix：`pCity` 或 `pTile.zone_city` → `city.kingdom`；17 条具名灾名，未知 `disaster_*` 兜底「灾异」 |

合计：**显示接管可译 21 条具名 + disaster_* 全族（17 条具名）**；其中 21 条具名里**除 `diplomacy_war_ended` 外都有入账路径**（`king_new` 只在账本缺笔时补；`diplomacy_war_ended` 不另记，战果走 `KingdomWarPatch`），灾异与外交/联盟改由源头钩子入账。

### 源头钩子（无 kingdom 的播报/事实）

| 事实 | 钩子 | kind | 说明 |
| --- | --- | --- | --- |
| 灾异 | `WorldLog.logDisaster` postfix | disaster | `pCity` 或 `pTile.zone_city`；过滤 `isCiv()` / `!wild` |
| 宣战 / 总体战 | `DiplomacyManager.startWar` postfix | war | 普通战攻守双方各一条；total war 记攻方与每个防守方；rebellion 的守方失城由城易主记 |
| 结盟 | `AllianceManager.newAlliance` postfix | diplomacy | 双方各一条 |
| 散盟 | `Alliance.leave` prefix / `AllianceManager.dissolveAlliance` prefix | diplomacy | postfix 时成员已从 hashset 移除，必须 prefix |
| 城陷 / 易主 | `City.joinAnotherKingdom` prefix/postfix | territory / revolt | prefix 取旧王国；`pCaptured`/`pRebellion` 区分；开国/荒野/中立/读档跳过 |
| 营建 | `BuildingManager.addBuilding` postfix | build | 跳过 `BuildPlacingType.Load`；`asset.city_building` + `BuildingAsset.type` 白名单 |
| 人口 / 饥疫 | `MapBox.updateObjectAge` postfix（每年一次） | people / disaster | 首年建基线；人口 ±20% 且 ±1000；饥/疫年死亡 ≥50 |
| 空位 | `SuccessionEffects.ReportPending` | law | `RegisterToLastRecord` |
| 宗子更替 / 摄理 / 分宗 | `ClanSuccessionPatch` / `PatriarchalSystem.Split` | law / division | `RegisterForRoyalClan`：只进该族所属王国的本纪 |

### 仍走原版（未映射）

| asset_id | 原因 |
| --- | --- |
| favorite_dead / favorite_killed | 玩家收藏人物，与本纪无涉 |
| auto_tester | 调试用，`special1` 直出任意文本 |
| basic_disaster | 灾异模板母本，运行时以克隆 id 出现，不会作为 asset_id 直接落盘 |
| 其余未列 asset | 宁可漏记，也不把没读懂语义的播报硬塞进某一类 |

### 触发点现状（实机验收须知）

- 原版 `DisasterLibrary` 的 17 条具名灾异由 `WorldLog.logDisaster` 钩子入账；**没有**饥荒、瘟疫、火山、雷击、旱涝的 asset。本轮补了 **饥荒/瘟疫**（年度 `getDeaths(Starvation/Plague)` 增量 ≥50）；**火山、雷击、旱、水** 仍无可靠触发点，模板保留但不硬造。
- 和亲、朝贡、立储、过继、改元在原版与模组均无可靠触发点（`MarriagePatch.setLover` 太底层、读档也会触发），本轮不做，列入「无触发点」。
- 0.51.2 **没有**城墙/道路/粮仓/奇观建筑类型：道路是 top tile，粮仓职能并入 `stockpile` / `hall` / `windmill`。营建白名单只列真实存在的 `type_temple/hall/library/market/docks/barracks/watch_tower/statue/mine/well/windmill/stockpile`。
- `CHRONICLE_TAKEOVER` 默认 **true**，可在模组设置「编年与史官 → 历史播报：文言」关闭；HistoryHud 文言显示、DBInserter 落库、颜色复用尚未实机验收。本表的数据层行为仅经 `Tools/ledger-sim` 与 `Tools/sim` 验证；Harmony 源头钩子需重启游戏后看 `[CN_Chronicle]` 日志。
