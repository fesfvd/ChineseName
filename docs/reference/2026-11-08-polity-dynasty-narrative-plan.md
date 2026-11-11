# 国号、改朝与叙事重构方案

> 状态：**计划待批，未开工**。调研日期 2026-11-08，证据来自 `saves/save21`（第 551 年）与 `autosaves/1794142920`（第 518 年）两份真实账本 + 当前代码树。
> 本文只谈模型与实现，不谈「给玩家看什么」。这是自测工具，输出物首先是**可信的记录**，其次才是可读。

---

## 一、结论

问题不在文案，也不在导出。**当前有四套互相独立的东西在描述同一件事（一朝、一次改朝），各自的含义、粒度、来源都不同**，所以无论怎么排文字，都排不出「国号与改朝的区别」。

| # | 实现 | 位置 | 它认为「朝」是什么 |
|---|---|---|---|
| 1 | `PolityState` + `PolityStateStore` | `Code/Lineage/`，存 `Kingdom.data` | 运行时法统：权威来源、太祖 id、临时持有人 |
| 2 | `ReignRecord.realm` + `accessionKind` | 账本继位流水 | 一任王的国号字符串 + 一个「这次是不是改朝」的判定位 |
| 3 | `PolityRecord` / `pastPolities` | 账本国家档案（v11） | 已终政体，只有终局国名、国号、起讫、末王名 |
| 4 | `DynastyEpoch` | `DynastyEpochs.cs` 纯派生 | 继位流水里的一段连续区间 |

四者之间靠三条**未写成代码的隐含约定**对齐：

- 「每次改朝恰好伴随一次改名」——它成立，但没有任何断言守着；
- 「`pastPolities` 条数 = `DynastyFounded` 条数」——靠 `epochs.Count == polityCount` 事后校验，对不上就退化；
- 「`pastPolities[i].name` 是第 i 朝的国名」——**这条已被证伪**，13 个前朝 13 个全错（见 §二）。

结论：先把「朝」收敛成**一份落盘事实**，其余全部改成它的读视图，再谈叙事。

---

## 二、已确证的事实错误（本轮新增）

### 2.1 每个前朝都被贴上了下一朝的国名

`SuccessionEffects.cs:130`：

```csharp
RealmNamer.RenameKingdom(pKingdom);                                    // name 当场变新名
LineageLedger.RecordCountryDynastyChanged(pKingdom.getID(), pKingdom.name, ...);
```

`RenameKingdom` 内部走 `RecordCountryRenamed`，把 `CountryRecord.lastName` 写成新名。等 `RecordCountryDynastyChanged` 取 `existing.lastName` 当归档名，拿到的是新名。

对照 save21 的 `nameHistory`（每次改朝恰好一次改名，两表一一对应）：

| 国家 | `pastPolities[].name` 存的 | 真实国名（`nameHistory`） |
|---|---|---|
| 乌秅国（6 朝） | 漏卧国 / 隋朝 / 梁国 / 元帝国 / 乌秅国 | **周朝 / 漏卧国 / 隋朝 / 梁国 / 元帝国** |
| 东瓯国（4 朝） | 顿逊国 / 吴哥国 / 东瓯国 | **乌贪訾离国 / 顿逊国 / 吴哥国** |
| 吐火罗国（3 朝） | 曾国 / 吐火罗国 | **西魏 / 曾国** |
| 舒国 / 元朝 / 女真国 | 舒国 / 元朝 / 女真国 | **楼兰国 / 陈帝国 / 波斯国** |

13 个前朝全错。错法有规律：`dynasties[i].name` 应等于 `nameHistory[i]`。迁移可 100% 修回。

### 2.2 在位王的疆域被写成 0

`ReignRecord.endCities/endPopulation` 只在**下一任接位**或**死亡冻结**时写回。末任活着就是 int 默认 0，而 `statsKnown=true`（即位快照取到了值）。

save21 东瓯国末任（黎千嶂，第 551 年即位）：`reignCities=6, reignPopulation=595, endCities=0, endPopulation=0`。导出会写「城由 6 至 0，民由 595 至 0」。518 年档的黎坚里同样。

### 2.3 战争与大事是两套记录，互不引用

- `RecordWarStart` → `WarRecord`（结构化：战名、起止、攻守、胜负、伤亡）→ 国史「战事」段；
- `ChronicleEvents.Register(WAR, "王伐X")` → `ReignEvent`（一句文本）→ 本纪「编年」。

同一场战争两条记录、两套文本、两处渲染。国史的战事段与本纪的编年谁也指不到谁。

### 2.4 本纪内部把同一批事件铺两遍

`Build()` 走 `AppendReigns`（卷一，每任王下 `AppendEvents`，年号纪年）再走 `AppendChronicle`（卷二，`CollectEvents` 跨任绝对纪年平铺）。同一事件出现两次，只是纪年格式不同。

### 2.5 帝号把国号换成了国名

`ChronicleText.WorldTitle`：`Regnal` 前缀是国号（「陈武成王」），函数把它替换成**国名**，得到「陈帝国武成王」。史书里汉武帝、唐太宗用的都是**国号**，不是国名。当前实现一句话里出现两个名字，读者无法判断「陈」和「陈帝国」是什么关系。

### 2.6 内部常量进正文

`countryEvents` 的改朝附记 = `改朝：SAGE_REFORM` / `LORD_REFORM`（`SuccessionKernel` 的 `Reason` 原样拼入）；`DynastyChanged.oldName` 19 条全空，改朝看不出改的是哪个国号。

---

## 三、概念模型：四层术语，各有其名

先定名，代码与文本一律按此执行。**「号」这个字只用于国号，「名」只用于国名，「朝」只用于朝，「国」只用于国家实体。**

| 层 | 术语 | 定义 | 例子 | 唯一存储 |
|---|---|---|---|---|
| 实体 | **国家** | `kingdomId` 标识，永不变，跨朝存续 | 乌秅国（id=1） | `CountryRecord.kingdomId` |
| 时期 | **朝** | 由一位太祖开国的一段统治；一次改朝 = 结束旧朝、开新朝 | 第 1 朝 … 第 6 朝 | `DynastyRecord`（新，落盘） |
| 标识 | **国号** | 一朝的自称，1–2 字，取族姓或都城名 | 周 / 月 / 董 / 敖 / 赵 | `DynastyRecord.realm` |
| 称谓 | **国名** | 该朝的正式国名，多字，词库生成 | 周朝 / 漏卧国 / 元帝国 | `DynastyRecord.name` |

**朝是容器，国号是朝的标识，国名是朝的称谓，改朝是换容器。** 这句话进宪法，成为唯一表述口径。

写死的规则（进宪法 11.13 修订）：

1. **国号一朝一号**，同朝换人不换号。
2. **国名跟朝走**：改朝必换国名；同朝内改名记入 `nameHistory`，不改朝。
3. **帝号称国号，不称国名**：`国号 + 庙号/谥号`（陈武成王、赵太祖）。国名只在卷首、国名沿革、跨政权指代时出现。
4. **消亡分两种**：国除（Kingdom 被移除）亡的是国家；改朝亡的是朝。两者都写 `Ended` 之外的字段，不混用 `CountryEventKind.Ended`。
5. **朝表是唯一事实**：`DynastyEpoch`、`pastPolities` 一律废除，派生视图只读 `dynasties`。

### 3.1 国号与国名为什么是两个词

史书的国号就是「朝代名」，而国名是这个词加通名（汉 → 汉朝）。本模组的国名由词库独立生成（`乌秅国`、`元帝国`），与国号无语义关系。两条路都可以，选一条并写死：

- **方案 A（推荐）**：保留两套，卷首用一句话把关系钉死——「国号赵，国名乌秅国，赵氏代敖」。帝号一律用国号。读者不会再把「赵」和「乌秅国」当成两回事。
- **方案 B**：国名从国号派生（赵 → 赵朝），国名国号合一。最干净，但废弃多字国名词库（451 个词库文件里相当一部分服务于它），且世界地图上的国家名全变成两字。
- **方案 C**：改朝只换国号不换国名。违背史书习惯，且 `nameHistory` 整条链失去意义。

按 A 执行，B 留作后续可选项。

---

## 四、数据契约 v12：朝实体化

### 4.1 新结构

```csharp
internal sealed class DynastyRecord
{
    public int index;                 // 朝次，1 起，落盘（现在靠列表序，隐患）
    public string realm;              // 国号：周 / 赵 / 玉门
    public string firstName;          // 该朝起始国名（第 1 朝 = 周朝，不是漏卧国）
    public string lastName;           // 该朝终局国名（中途改过名时与 firstName 不同）
    public long founderId;            // 太祖 actor id
    public string founderName;        // 太祖名
    public int foundedYear;           // 该朝元年
    public int endedYear = -1;        // -1 = 本朝
    public string endKind;            // "" | Removed | DynastyFall
    public bool inferred;             // 旧档迁移推导
}

internal sealed class CountryRecord
{
    public long kingdomId;
    public int firstSeenYear = -1;    // 始见年（旧档用）
    public List<string> nameHistory;  // 全局改名链，与 dynasties 交叉校验
    public List<DynastyRecord> dynasties;  // 末项恒为本朝
    public long lastKingId = -1L;
    public string lastKingName;
    public int endCities = -1;
    public int endPopulation = -1;
    public bool endStatsKnown;
    // 删：firstName / lastName / foundedYear / foundedKnown / endedYear / endedKnown /
    //     endKind / pastPolities  —— 全部可由 dynasties 末项与首项表达
}
```

**删掉 `PolityRecord` / `pastPolities`**，不是加字段并存。理由：两者都表达「一朝」，并存就是第五套实现。

### 4.2 写入点

- **建国**：`ObserveCountry` / `RecordCountryFounded` → 建 `dynasties[0]`（index=1，realm=开国国号，firstName=初始国名）。
- **改朝**：`SuccessionEffects` 在 `RenameKingdom` **之前**取 `oldName`，改签名：
  ```csharp
  string oldName = pKingdom.name;
  string oldRealm = CurrentRealm(pKingdom.getID());
  RealmNamer.RenameKingdom(pKingdom);
  LineageLedger.RecordDynastyChange(id, oldRealm, oldName, newRealm, pKingdom.name, year, reason);
  ```
  `RecordDynastyChange` 一次做四件事：封旧朝（`endedYear` / `lastName`）、开新朝（index+1）、写 `DynastyChanged` 事件（带 `oldName`）、重置本朝起年。
- **改名**：同朝内 → `nameHistory` + `Renamed` 事件，同时更新本朝 `lastName`。
- **国除**：`KingdomEndPatch` → 本朝 `endedYear` / `endKind = Removed`。
- **国号**：`RealmName.Derive` 保持现有规则（改朝取族姓、开国取都城名），但结果写进 `DynastyRecord.realm`，不再回读继位流水。

### 4.3 读路径

只留三条：

```csharp
LineageLedger.Dynasties(kingdomId)        // 全表，末项本朝
LineageLedger.CurrentDynasty(kingdomId)   // 末项
LineageLedger.DynastyAt(kingdomId, year)  // 某年属哪朝
```

`DynastyEpochs` 删除；`CountryHistoryReport`、`CountryIndexTab`、`ChronicleExport`、`LineageReport` 全部改读这三条。`PolityState` 保留，但只作运行时决策状态，**不再进史**，并在注释里写明。

### 4.4 迁移（v11 → v12）

1. 对每国：`dynasties[i].firstName := nameHistory[i]`，`lastName := nameHistory[i+1]`（末朝取 `lastName` 或 `nameHistory` 末项）。这一步同时修 §2.1 的错名。
2. `realm` 由 `pastPolities[i].realm` 逐项搬；本朝由 `CurrentRealm` 取。
3. `founderId/founderName` 由 `accessionKind == DynastyFounded` 的继位记录补。
4. `index` 按序写入。
5. `inferred = true` 标记迁移条目，UI 与导出可标注「部分可考」。
6. 迁移只跑一次（`_dynastiesMigrated` 闸门），失败不改旧字段（先算后写）。

**这是一次破坏性结构替换**，旧版模组读 v12 档会丢 `pastPolities`。版本号写入 `version: 12`，旧代码读到 v12 应拒绝加载并保留原文件，不静默降级。

---

## 五、叙事模型：一国一书，卷 = 朝，节 = 帝，行 = 年

### 5.1 现状为什么读不下去

三份文件各写一半：

| 文件 | 有 | 缺 |
|---|---|---|
| 国史（按政体） | 沿革、朝代、世系、战事、大事、国势 | 每任王任内的完整时间线；战争与建城不在同一处 |
| 本纪（整国） | 卷首统计、诸王、每任事件、跨任编年、世系 | 与国史重复；战争只有一句「王伐X」；战事只有胜负计数 |
| 传承核查 | 继任关系、法统事件 | 无叙事 |

读者要拼三份文件才能还原一件事。

### 5.2 目标结构

**一国一书，不按政体切分。**

```
《乌秅国史》

卷首
  国家：乌秅国（kernel id 1）
  始见：第 1 年
  国祚：第 1 年 — 第 373 年（373 年，历 6 朝）
  末王：熊踏虚
  体例：卷以朝分，节以帝分，行以年系；国号称帝，国名纪国。

  国号沿革
    一、周　国名 周朝　　第 1 — 368 年　太祖 李孤
    二、月　国名 漏卧国　第 368 年　　　太祖 月兰泽
    三、董　国名 隋朝　　第 368 — 369 年　太祖 董思雨
    四、敖　国名 梁国　　第 369 — 370 年　太祖 敖自贵
    五、赵　国名 元帝国　第 370 年　　　太祖 赵惠允
    六、熊　国名 乌秅国　第 370 — 373 年　太祖 熊踏虚

卷一　周（第 1 朝，第 1 — 368 年）
  一、太祖 周武成王 李孤（第 1 — 51 年）
    名讳 李孤　庙号 太祖　谥号 武成　在位 51 年
    疆域 城 0 → 1　民 0 → 129
    第 1 年　开国，都龟兹，国号周。
    第 3 年　筑城姑苏。
    第 50 年　伐楼兰，役曰周朝伐楼兰。越七年，克之。我折 7，彼折 34。
    第 51 年　殁于阵，享年六十八，在位 51 年。

  二、太宗 周昭襄王 李沛骏（第 51 — 97 年）
    ...
  朝末　传 4 主，凡 368 年；战 2 役，胜 1 败 1；城 0 → 6，民 0 → 647。

卷二　月（第 2 朝，第 368 年）
  一、太祖 月…（第 368 年）
    第 368 年　赵氏衰，月兰泽代立，改国号月，国名漏卧国。
    第 368 年　崩，享年六十九。
  朝末　传 1 主，凡 1 年。
...
```

要点：

1. **战争进时间线**，按开战年挂在当时在位的帝名下，一条含对手、战名、结年、胜负、伤亡。不再单列「战事」段。
2. **大事 = 时间线上的一切**：建城、灾害、外交、内乱、改名、改朝、得失城，同一批条目按年排。不再分「大事」「编年」两段。
3. **不再有跨任时间轴**。跨任阅读靠卷与节的递进；每节结尾一句帝崩，下节开头一句即位，天然连续。
4. **朝末小结**是本级的聚合：传几主、凡几年、战几役、城民变化。可作为卷末，不进时间线。
5. **卷首的国号沿革表**是唯一集中解释「国号 vs 国名」的地方，六列：朝次、国号、国名、起讫、太祖。

### 5.3 事件流：一条线

```csharp
internal sealed class ChronicleLine
{
    public int year;
    public int seq;        // 全局稳定序，同年内定先后
    public string kind;    // war / territory / disaster / build / diplomacy / revolt / law / people / accession / dynasty
    public string text;    // 已成型的一句话
    public long warId = -1L;   // 战争条目回指 WarRecord，供 UI 展开
}
```

合并来源与去重：

| 来源 | 进线的形态 | 与谁去重 |
|---|---|---|
| `WarRecord` | 开战年「兴兵伐X，役曰Y」；结年「Y 罢，克之/败绩。我折…彼折…」，**胜负必须在结年条目内** | 同国同年 `ReignEvent.WAR` **丢弃** |
| `CountryEvent`（Founded / Renamed / DynastyChanged / CityTaken / CityLost / SplitFrom / SplitOff / Ended） | 一条，**得失城必须带对手国名**（主动句：`波斯国取济北城`） | 同年同城 `ReignEvent.TERRITORY` **丢弃** |
| `ReignEvent`（DISASTER / BUILD / DIPLOMACY / REVOLT / LAW / PEOPLE） | 一条 | — |
| `ReignRecord`（即位、改元、崩、迁都） | 由节头表达，不重复进线 | 同上 |

去重键：`(kind 归类, year, 归一化文本)`。不做跨年模糊匹配，宁可留两条也不吞事实。

**为什么得失城与战争必须走 `CountryEvent` / `WarRecord` 而不用 `ReignEvent` 文本**：后者只有一句「王取济北城」，不带对手 id，时间线上就永远缺「从谁手里」。这是当前本纪最刺眼的空洞。

### 5.5 文风

全部句式规则另立 `docs/CHRONICLE_STYLE.md`（规则层，与宪法同级），本计划只引用不复述。三条与本计划强耦合的：

1. 帝号用国号，不用国名（否则卷标题的国号与正文的帝号对不上）。
2. 他国一律用**事件发生时的国名**（否则同一份书里「波斯国」与「女真国」指同一个国家）。
3. 年号年 = 事件年 − 即位年 + 1，不做任何减一（现在 `AppendEraDatedLine` 无条件减一，导致「在位 43 年」却写「大兴四十二年」）。

### 5.4 与现有出口的关系

- **国史**：变成上面这一本书。一国有几朝都在同一份文件里，不再按政体切文件。
- **本纪**：并入国史，取消独立文件。`03-本纪` 目录改为 `03-帝王表`，只出纯表格（序号、庙号、谥号、姓名、在位、去位原因），供核对用。
- **传承核查**：保留，它是核对工具不是史书，不进合流。
- **游戏内**：同一本书按结构渲染，不是把文本倒进滚动框。卷、节、行三层都取自 §6.2 的对象，展开与跳转都落在结构上。

---

## 六、渲染：模型先行，UI 与导出都是消费者

### 6.1 现状

两条独立实现同一件事：`LineageReport`（页面文本）与 `ChronicleExport`（导出文本），各自维护段落顺序与措辞，已出现差异（国史有「国势」段、本纪有「终域」行，同一指标两种写法）。

UI 三处入口，三种形态：

| 入口 | 形态 | 与目标结构的距离 |
|---|---|---|
| `ChronicleWindow`（973 行） | **结构化**：一任一行，可展开看该任编年；全史视图有朝标题 | 最接近。缺战争条目、朝标题只有国号、无朝末小结 |
| `CountryHistoryWindow`（309 行） | 纯文本：`BuildCountryHistory` 整段倒进滚动框 | 无法定位、无法展开、无法跳年 |
| `KingdomLineageTab`（973 行） | 世系表 + 打开国史 | 是核对表，不是史书，保留 |

**关键判断：不能只做「页面显示同一份字符串」。** 用户要的是游戏内也按卷—帝—年的时间线排，那 UI 必须消费**结构**，而不是排好的文本。文本是导出的产物，不是 UI 的输入。

### 6.2 模型：`HistoryBook` 输出对象，不输出字符串

```csharp
internal sealed class HistoryBook
{
    public long kingdomId;
    public string country;            // 国名（末名）
    public int firstSeenYear;
    public int endedYear = -1;        // -1 = 存续
    public int spanYears;
    public string lastKing;
    public List<HistoryDynasty> volumes;   // 卷 = 朝
}

internal sealed class HistoryDynasty
{
    public int index;                 // 朝次
    public string realm;              // 国号
    public string name;               // 国名
    public int startYear;
    public int endYear = -1;          // -1 = 本朝
    public string founder;            // 太祖
    public int rulers;
    public int wars, won, lost, deadOurs, deadTheirs;
    public int citiesFrom, citiesTo, popFrom, popTo;
    public bool inferred;             // 迁移推导
    public List<HistoryReign> reigns; // 节 = 帝
}

internal sealed class HistoryReign
{
    public int ordinal;               // 整国序号（第 N 任，不按朝重数）
    public string temple;             // 庙号
    public string regnal;             // 谥号（国号+谥，见 §7）
    public string name;               // 姓名
    public int startYear, endYear;
    public bool alive;                // 今在位
    public string deathLine;          // 崩于某城 / 遇弑 / 殁于阵 / 去位
    public int citiesFrom, citiesTo, popFrom, popTo;
    public bool statsKnown;
    public List<HistoryLine> lines;   // 行 = 年
}

internal sealed class HistoryLine
{
    public int year;
    public int seq;                   // 同年内的稳定序
    public string kind;               // war / territory / disaster / build / diplomacy / revolt / law / people / accession / dynasty
    public string text;               // 已成型的一句话
    public long warId = -1L;          // 战争条目回指 WarRecord
    public bool warOpen;              // 战争开战年条目（可点开详情）
}
```

三处消费：

| 消费者 | 用法 |
|---|---|
| `ChronicleWindow` | 卷 → 朝标题行；节 → 可展开的王行；行 → 展开后的逐年条目。战争条目点击可展开该役详情（对手、起止、胜负、伤亡） |
| `HistoryBookWriter` | 把同一对象拼成纯文本与 Markdown |
| `ExportRun` | 调 `HistoryBookWriter` 落盘 |

`HistoryBook` 与 `HistoryBookWriter` 都不引用 Unity 类型，进 `Tools/sim` 直链，结构与句式用例在纯逻辑层跑。

### 6.3 UI 收敛

1. `ChronicleWindow` 成为**唯一史书界面**。补三处：
   - 展开任内时，战争作为一条时间线条目出现（现在只有 `ReignEvent.WAR` 的一句文本，没有战名与胜负）；
   - 朝标题行补国名、太祖、起讫（现在只有「前朝/本朝 · 国号 · 起年」）；
   - 卷末加朝末小结行（传几主、凡几年、战几役、城民变化）。
2. `CountryHistoryWindow` 改为 `ChronicleWindow` 的薄封装（保留调用签名，内部转调），不再自己拼文本。
3. `KingdomLineageTab` 保留世系表，入口指向 `ChronicleWindow`。
4. `LineageReport` 只留核查表与法统事件，删史传渲染。

入口从三处收敛到两处：**史书（ChronicleWindow）/ 核对表（KingdomLineageTab）**。

---

## 七、文案与命名（本轮一并修）

**完整文风与句式规则见 `docs/CHRONICLE_STYLE.md`**（规则层文件，与宪法同级）。本节只列本次必须落地的实现点。

| 项 | 现状 | 改为 |
|---|---|---|
| 帝号 | 「陈帝国武成王」「乌贪訾离国襄王郭必路」——国名+谥号 | 「陈武成王」「乌贪襄王」——国号+谥号 |
| 他国称谓 | 战事段按开战时名（波斯国），大事段按现名（女真国），同一国两个名字 | 一律按事件发生年份取名 |
| 改朝附记 | `改朝：SAGE_REFORM` | 「赵氏代敖」/「权臣代立」/「绝嗣择贤」——由 `KingdomOutcome` 映到文言，常量不进文本 |
| 改朝事件旧名 | 空 | 旧国号、旧国名 |
| 战名 | 「周朝伐楼」「东瓯国伐波」「波斯国讨伐」 | 全名：「东瓯伐波斯国」；删单字缩写参数；无宾语模板补宾语 |
| 战争条目 | 开战一条无胜负，结年一条换了对手名字 | 两条共享战名；结年必写胜负与伤亡 |
| 得失城 | 本纪「王取济北城」无对手 | 「王取济北城于波斯国」；被夺写「波斯国取济北城」 |
| 年号纪年 | 「在位 43 年」却写「大兴四十二年」 | 年号年不减一 |
| 死亡措辞 | 崩 / 崩逝 / 奄弃群臣 / 春秋 / 享年 五种混用 | 自然死只用「崩」，年龄只用「享年」 |
| 卷次节次 | 本纪每朝从「第一任」重起，国史用整国序号 | 两者都用整国序号 |
| 疆域 | 「城由 6 至 0」 | 在位王用即位快照（城由 6 至 6）；只有真亡国才归 0 |
| 君主表死因 | `deathYear<=0` 写「在位」 | 空；另设「去位原因」列（崩/弑/战殁/禅/失载） |
| 索引标题 | 存档目录名《1794142920》 | 世界名，取不到退「中文名」 |

战名模板要改 `name_generators/default/wars.json` 与 `W_西幻/wars.json`，并把 `attacker_short` / `defender_short` 两个参数从 `ParameterGetters` 删掉（只此两处引用），不留死参数。

---

## 八、导出结构（并入本次）

1. `02-国史` 一国一件，不再按朝切；文件名 `国史_国名.txt`，不含年份（同一年重导覆盖，跨年不再留旧件）。
2. `03-帝王表` CSV：国id、国名、朝次、国号、任次、庙号、谥号、姓名、即位、去位、去位原因、在位年。
3. 导出前清理：删除本分类目录下**不属于本次生成清单**的文件（白名单，只删分类目录内的 `*.txt` / `*.csv`），根目录不动。
4. 索引按国家分组，每组头行写「乌秅国（历 6 朝）」，组内按朝次排。
5. 文件名跨国同名冲突：`国史_乌秅国.txt` 加 id 后缀（`国史_乌秅国_1.txt`），或索引已分组则只在撞名时加后缀。选后者。

---

## 九、分期

| 期 | 内容 | 出口 | 依赖 |
|---|---|---|---|
| P1 | `DynastyRecord` + v12 + 迁移 + 修错名 + 在位王城 0 | 账本数据正确，UI 仍按旧渲染但显示正确名 | 无 |
| P2 | `HistoryBook` 单一路径 + 事件流合并去重 | 生成一国一书，卷朝节帝行年 | P1 |
| P3 | `ChronicleWindow` 改消费 `HistoryBook` 结构；`CountryHistoryWindow` 降为薄封装；`LineageReport` 剪枝 | **游戏内也按卷—帝—年排**，与导出同源 | P2 |
| P4 | 文风规范落地（§七 + `docs/CHRONICLE_STYLE.md`） | 帝号、称谓时点、附记、战名、战争条目胜负、得失城对手、年号换算、死因列 | P1 |
| P5 | 导出结构与清理（§八） | 一国一件、索引分组、白名单清理 | P2 |

每期独立可验，P1 单独上线也有收益（名字不再错）。

---

## 十、性能

| 路径 | 频率 | 复杂度 |
|---|---|---|
| 朝表读取 | 每国一次 | O(朝数)，落盘直读，无派生 |
| 事件流合并 | 每次渲染 | O(事件数 log 事件数)，500 年 7 国 ≈ 300 条，可忽略 |
| 存档增量 | 每次落盘 | 13 朝 × ≈200 字节 ≈ 3 KB |
| 迁移 | 每次读档一遍，闸门 | O(国 × 朝 × 继位)，500 年档 < 1 ms |

不进逐帧，不引 LINQ，不做二次缓存。

---

## 十一、风险

1. **v12 不可回退**：旧版模组读 v12 会丢朝表。分发前要明确「本版不向下兼容」，或写降级读（读不懂就按 §4.4 反推）。倾向：写降级读，成本低。
2. **`nameHistory` 与 `dynasties` 可能对不上**（旧档裁剪、迁移失败）。对策：迁移时长度不等就按 `accessionKind` 分段兜底，并置 `inferred`；渲染层遇到不等只在卷首写「沿革失载」，不猜。
3. **战名在落盘时已冻结**：旧档里的「东瓯国伐波」改不回来。对策：导出层按 `WarRecord` 的双方 id 重取当前国名拼一句「某某伐某某」，落盘名只作附注。是否覆盖要用户定。
4. **UI 改动面比预估小**：`ChronicleWindow` 已是「一任一行 + 可展开编年」的结构，P3 主要是换数据源（`LedgerRow` → `HistoryReign`）、补战争条目与朝标题，不是重写。`KingdomLineageTab` 只改入口。真正要重写的是 `CountryHistoryWindow`（降为薄封装，反而删代码）。
5. **UI 与导出的分歧风险**：两者消费同一对象后，若 UI 按 `kind` 过滤某些条目（例如隐藏营建），导出却全铺，就会出现第二个口径。对策：过滤只在 `HistoryBook` 内部做一次，消费者不做二次取舍。

---

## 十二、待用户拍板

1. 卷首是否要那张「国号—国名」六列表（我建议要，它是唯一说清两者关系的地方）。
2. 一国一史后，`02-国史` 是否保留「按朝单独导出」的次要入口（我建议不保留，删除即简化）。
3. 旧档战名（「东瓯国伐波」）是重拼还是保留原样加注（我倾向重拼，因为战名是可见错误）。
4. 本纪是否彻底并入国史、只留帝王表（我建议是）。
5. UI 入口是否收敛到「史书 + 核对表」两处，`CountryHistoryWindow` 降为薄封装（我建议是；三处入口三种形态是当前最大的体验裂缝）。
6. 任内时间线默认展开还是全部折叠（我建议默认只展开本朝，前朝折叠；500 年档全展开一屏几百行，滚不到头）。
7. `docs/CHRONICLE_STYLE.md` 是否照批（它现在是规则层，落地后所有句式以它为准；有异议趁现在改，改代码时再争就是返工）。
