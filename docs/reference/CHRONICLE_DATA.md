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

## 庙号池（2026-11-10 v3）

庙号按「第几任」而不是「第几世」发；一朝气号不重，庙号亦不重。池内按偏好序取第一个未用者。

| 池 | 用途 | 容量 | 条目 |
| --- | --- | ---: | --- |
| FounderTemples | 开国第一任（且朝祚≥10年） | 6 | 太祖、高祖、烈祖、显祖、圣祖、成祖 |
| RestoredTemples | 复国 | 5 | 中宗、世祖、中祖、烈祖、显祖 |
| SecondTemples | 第二任成年且在位≥5年 | 3 | 太宗、高宗、世宗 |
| LaterTemples | 其余稳定朝 | 52 | 历代实有宗号；不含祖号、太宗/高宗/世宗、亡国语义号 |
| EndTemples | 亡国/出奔语义 | 6 | 哀宗、怀宗、思宗、熹宗、僖宗、懿宗；不通用 |

规则：

1. **草头王无庙号**：朝祚 <10 年，不立庙号；谥号只给单字。
2. **幼主/恶谥/亡国无庙号**：殇/伤/冲、灵/荒/糠、厉/幽/炀/丑等恶谥，以及亡国之君，一律不立庙号。
3. **祖号只给开国/复国**：非开国第一任不得出现高祖、烈祖、显祖、圣祖、成祖；兄终弟及走第二任池。
4. **池尽返回空**：不再跨池借祖号；第六十三位直系没有庙号，也不会变成「高祖」。旧 D42 的「池尽借祖号」废止。
5. `TempleCapacity` 现在是 `LaterTemples` 的 52 个宗号；六十位以上的长朝，后段允许无庙号。

**直系/旁支共用字集**：旧 62 + 62 去重后为 52 个可用宗号；真宗、章宗、圣宗、道宗、桓宗、惠宗、安宗、绍宗、献宗、烈宗、元宗等仍在池内，只按偏好序轮转。

## 谥法证据门（2026-11-10 v3）

- **年龄门**：殇/伤只给死<20；冲只给幼少在位且未长成；成人不得殇/伤/冲。
- **恶谥门**：厉/幽/炀/丑/抗/缪/刺/躁/戾/夸/易/丁/携只在个人证据命中时选；短祚、天灾、战败、得位不正本身不产恶谥。
- **证据来源**：原版个人层——`evil/psychopath/lustful/greedy/paranoid/deceitful/ambitious/content/honest/peaceful/wise/genius/stupid/hotheaded/thief/madness` 特质，`kills/loot`，著书，创制/改俗，战盟，宗族升格，宗教仪轨，`REVOLT/DIVISION/DISASTER`。
- **下谥保留**：殇/伤（年龄）、灵/荒（内乱）、糠（饥荒）；其余恶谥由个人证据门决定。
- **公式 v3**：

```text
功德 = 50
 + 18·疆域 + 16·户口 + 14·战功 + 5·战损 + 4·和戎
 + 4·久任 + 3·营建 + 3·外交 + 6·法统
 + 4·文教 + 3·仁政
 − 14·内乱 − 10·灾异
 − 6·暴行 − 4·奢靡 − 3·诈伪 − 3·昏乱
```

- **一次统计**：`ReignRecord.events` 的 `ReignEvent.tag` 用 `ReignTag` 位标；死亡时遍历一次，不解析中文，不每帧扫描。
- **个人层落盘**：`ReignRecord.personalKills/personalLoot/personalLevel/traitMask` 四个 int；`ReignEvent.tag` 一个 int；账本 v14。
- **旧档**：不迁移；调试工具 `--audit-titles` 载入后重算，生产新档在死亡时按 v3 定名。

---

## 编年事件 kind 表

一条编年 = 年 + kind + 已拼好的文言文本（见 Code/Debug/ReignEvent.cs）。kind 只增不改，UI 按 kind 分组。

| kind | 中文释义 | 现状 |
| --- | --- | --- |
| accession | 即位：开国 / 即位 / 复国 / 入继 / 改朝 / 幼主 / 改元 | `ReignTitling.Grant` 写入 |
| war | 战事：宣战、征伐、折损、和议 | `AddWarEvent` 写战果；`RecordWarOutcome` 传 attacker/defender/ally 立场；`DiplomacyManager.startWar` 钩子写宣战/总体战；逐战结构化事实另见 `LedgerFileDto.wars`（D107） |
| territory | 疆域与户口损益 | 前任定谥时写总账；`City.joinAnotherKingdom` 钩子写城陷/易主 |
| division | 宗室分封 / 分裂 | `PatriarchalSystem.Split` 的皇家分宗写入 |
| disaster | 灾异：原版 17 灾 + 大饥 / 疫 | `WorldLog.logDisaster` 钩子 + 年度饥疫计数 |
| build | 营建：新城 / 迁都 / 神庙 / 大殿 / 码头等 | `city_new` 播报 + `Kingdom.setCapital` 钩子 + `BuildingManager.addBuilding` 白名单；普通营建在本纪按十年聚合 |
| diplomacy | 外交：结盟 / 散盟 | `AllianceManager.newAlliance` / `Alliance.leave` / `dissolveAlliance` 钩子 |
| revolt | 内乱：叛乱 / 裂国 / 王冠碎 | 播报 `kingdom_fractured/shattered` + 叛乱的城易主 |
| law | 法理：王崩/被弑、公族兴替/绝嗣、空位、宗子更替/摄理 | 播报 + `SuccessionEffects.ReportPending` + `ClanSuccessionPatch` |
| people | 人口：城毁民散 / 暴增 / 流亡 | `city_destroyed` 播报 + 年度人口对比 |

---

## 本纪呈现（2026-11-11）

本纪导出 `ChronicleExport.Build` 固定三卷：**卷首 / 卷一　诸王 / 卷二　补编 / 附卷　世系**。

- **卷一** 只取任内事件：`record.year <= event.year <= EndYear(record)`；每任一节，年号纪年。
- **卷二** 只取任外事件：跨任战事收场（D114 按开战任归属，收场年晚于该任结束）、空位年（`RegisterToLastRecord`）、去位后的死亡。按绝对年排，不复制卷一。
- 任外判定只在 `ChronicleLayout.IsOutside` 一处；缺即位年/结束年时不妄判。
- **普通营建**（`kind=build` 且非新城、非迁都、非神庙）按 `year / 10` 分桶，同桶 ≥2 条合成一句：`二十三年至二十九年，起货栈三所、码头二座。`；单条保留原文。新城（`ReignTag.NewCity`）、迁都（`MoveCapital`）、神庙（`BuildTypeTemple`）不聚合。
- **营建细类**存 `ReignEvent.tag` 第 24–27 位（`ReignTag.WithBuildType/BuildTypeOf`），不新增 DTO 字段、不升账本版本。旧档 tag=0：新城/神庙按我们自己的模板前缀（「筑新城…」「…起神庙」）单列，其余普通营建只报「营建凡 N 所」，不硬猜建筑名。
- 迁都是本版新增事件源，见下方源头钩子表。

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

`Render` 刻意不查「今天的账本状态」：读档时 `HistoryHud` 会重排旧播报，按今天的账本给旧行补「复国」「入继大统」等于用后事改写前事；年份也优先按 `WorldLogMessage.timestamp` 换算。**唯一的例外是死亡句**：死亡作用域激活时直接取 `ChronicleDeath.Record` 冻结的那一任；作用域已关（读档回放）才按消息身份键找死者那一任，读该任冻结的 `deathNarrative`（不重算、不看现任王/当前国号）；零命中或多命中一律保留旧文本。

- 收场源头为 `War.removeFromWar` 单国退出确认与 `WarManager.endWar` 整战闭合确认；`RecordWarOutcome` 仅为逐国结果的兼容入口。播报只是事后公告，不重复落战果。

### 映射表（21 条具名 asset_id + disaster_* 前缀族）

| asset_id | kind | 文言模板 | 入账 | 备注 |
| --- | --- | --- | --- | --- |
| king_new | accession | 「{国}王{王}即位。」（复国 / 旁支入继另有「复国」「入继大统」） | 仅补缺 | `ReignTitling.Grant` 已写过即位，`HasEvent` 命中则不重记 |
| kingdom_royal_clan_new | law | 「{国}立{族}为公族。」 | 是 | 发生在 setKing 内部时先挂起，建记录后落到新王 |
| kingdom_royal_clan_changed | law | 「{国}{新族}代{旧族}为公族。」 | 是 | 旧族名取 `special2`，新族取 `special3`；同上先挂起 |
| kingdom_royal_clan_dead | law | 「{国}{族}绝嗣。」 | 是 | 无活王时退账本最后一任 |
| king_dead | law | 有账本：`DeathSentence` 冻结句（国家名+谥号王号+姓名 + 崩于某城 + 享年；不含庙号）；无账本：「{国}王{王}崩。」 | 是 | 死亡作用域把死者 `unit_id` 写到这条消息；按确定的那一任落账（D100） |
| king_killed | law | 有账本：同上，句中用「遇弑/见弑」；无账本：「{国}王{王}为{凶手}所弑。」 | 是 | 同上；`special3` 为凶手，`unit_id` 被改写为死者 |
| king_left | law | 「{国}王{王}去位。」 | 是 | 播报发生在 removeKing 之前，走当前王 |
| king_fled_city | law | 「{国}王{王}出奔{城}。」 | 是 | |
| king_fled_capital | law | 「{国}王{王}出奔都城。」 | 是 | |
| diplomacy_war_started | war | 「王兴兵伐{国2}。」/「{国1}来伐，王御之。」 | 是（源头钩子） | `logNewWar` 不设 `kingdom`；`DiplomacyManager.startWar` postfix 对攻守双方各记一条 |
| diplomacy_war_ended | diplomacy | 「{战争名}之役罢。」 | 否 | 战果已由 `KingdomWarPatch` 记成 war，避免双记 |
| total_war_started | war | 「尽起国中兵。」 | 是（源头钩子） | `startWar` 的 total-war 分支记攻方「尽起国中兵」，并为每个防守方记「X来伐」 |
| alliance_new | diplomacy | 「与{国}结盟，约为兄弟之国。」 | 是（源头钩子） | `AllianceManager.newAlliance` postfix，双方各一条 |
| alliance_dissolved | diplomacy | 「{盟名}之盟散。」 | 是（源头钩子） | `Alliance.leave` prefix / `dissolveAlliance` prefix |
| log_city_revolted | revolt | 「{城}叛。」 | 否 | 反编译确认 0.51.2 无调用者；保留映射，不硬造 |
| kingdom_fractured | revolt | 「{国}裂，诸城自立。」 | 是 | 无活王时退账本最后一任 |
| kingdom_shattered | revolt | 「王冠碎于{国}，诸城分王。」 | 是 | 同上 |
| city_new | build | 「{国}筑新城{城}。」 | 是 | |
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
| 营建 | `BuildingManager.addBuilding` postfix | build | 跳过 `BuildPlacingType.Load`；`asset.city_building` + `BuildingAsset.type` 白名单；建筑细类写入 `tag` 第 24–27 位 |
| 迁都 | `Kingdom.setCapital(City)` prefix/postfix | build | prefix 取旧都；旧都为空（初设）或新都为空（清空）不记；旧都≠新都时记「自旧都迁都新都」，带 `ReignTag.MoveCapital` |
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

## 朝纪（D120，v13）

`CountryRecord.dynasties` 是朝实体唯一事实源。`ReignRecord.dynastyIndex` 为所属朝外键，未知为 -1；`reignId` 为稳定王任身份，不用会因裁剪重排的 `seq` 替代。
`DynastyEpochs` 按实体身份生成只读视图，空朝表示王任失载，不表示历史上传零主。`DynastyScope` 只决定本朝/全史显示范围。
定号前先确定所属朝；名称完成回调幂等。名号池按所属朝取用。同朝改名只改末名与沿革，不改变起始名和国号。
旧档归属迁移集中在 Load：明确朝界及唯一证据可承接，歧义保留未知；查询不建朝、不清legacy、不改帝号。亡国本纪走 `LineageReport.BuildHistory(long)`。

## 逐战事实（D120，v13）

- `LedgerFileDto.wars` 按 `War.data.id` 幂等，不随王任流水裁剪。开战保存战名、现场国名、起年、参战国与归因王任身份；旧档不凭当前王猜历史归因。
- `WarRecord.participants` 保存逐国参与和结局；单国离战不关闭整战，最终整战结果不覆盖已确定的离战结果。一国一战只累计一次。
- 伤亡是可取得的阵营累计；不能宣称为逐国实际伤亡。结局归属开战王任，但发生年是实际离战/收场年，不倒写开战年。
- 旧任末城民不随补战功刷新；亡国后按历史国家身份仍可补结算。旧档缺wars按空表读入，旧WAR事件作为无结构化事实时的展示回退。

## 任期、死亡与现场名称（D120，v13）

- 王任新增 `reignEndYear=-1`、`endKind`、`endSnapshotFinalized` 及推导来源；离任冻结任期和末城民，死亡独立记录人物终局。退休后死亡不延长原任期，不刷新退位时快照。
- 活人退位不定谥；死亡确认后定谥并冻结依据。已冻结的旧死亡叙述保留，日后补战果不改既定理由。
- `CountryEvent.relatedKingdomName` 保存现场对手国名，默认空；转属双侧分别保存对方名称，不以当前国名代过去。唯一证据可在加载迁移回填，歧义保留未知。
- 新字段只增不改旧键语义，下一次正常保存写当前版本。旧档可能已失载或被旧逻辑改写的末值，不能宣称由迁移恢复。

## 出生事实（D120，v13）

人员节点新增 `birthEvidenceVersion=0`、`fatherPrimaryPartnerAtBirth=-1`、`motherPrimaryPartnerAtBirth=-1`、`fatherBirthOrder=0`、`motherBirthOrder=0`。版本1代表真实出生入口采集，伴侣和排行分别允许未知；存读、销毁快照和普通Touch不得覆盖已确认出生事实。
`DataS.primary_partner_evidence_version` 区分真实结伴证据和旧档恢复；当前配偶与展示partner不追认为过去出生时的首位伴侣。
