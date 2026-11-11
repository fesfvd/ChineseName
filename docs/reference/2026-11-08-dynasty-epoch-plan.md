# 改朝断代与纪年：实施计划

> **状态：已实施（待实机）。** Task 0–7 的规则、代码、测试与文档已落地，见 `docs/DECISIONS.md` D104 与 `docs/CHECKLIST_INGAME.md` §22；提交步骤未执行（用户未要求提交），实机项未验收。交接说明见 `docs/reference/2026-11-08-dynasty-epoch-handoff.md`；本文保留为详细实施方案。
>
> **给执行者**：按任务顺序逐项执行；每一步先写/跑测试，再改代码。完成后把 `- [ ]` 勾成 `- [x]`。
> 本文是实施计划，不是规则源。规则以 `docs/PATRIARCHAL_CONSTITUTION.md` 为准；状态以 `docs/HANDOVER.md` 为准。

**目标**：改朝后，本纪与传承页默认只显示本朝；前朝档案另卷保留、可查可导出；新朝的纪年、年号、庙号、谥号从新朝重新起算。WorldBox 的 Kingdom 实体（id、城池、人口、氏族）不灭——亡的是前朝，不是国家。

**架构**：不新增落盘字段。`DynastyEpochs` 从 `ReignRecord.accessionKind` 派生「朝」的连续区间，是朝界的单一事实源；`ReignTitling` 的年号/庙号/谥号池按朝区间取用；`LineageReport.Build` 增加 `DynastyScope`（本朝/全史）；UI 默认本朝，全史用分组标题保留前朝。

**技术栈**：C# 10 / Unity / Harmony（NML 运行时编译整棵模组目录）；校验用 `Tools/build`（整树编译）、`Tools/ledger-sim`（链接真实账本源码）、`Tools/sim`（纯逻辑与文本）。

---

## 一、问题与结论

### 1.1 用户观察

2026-11-08 用户指出：

> 改朝换代是直接继承了原先国家的君主本纪和国家历史，直接有了 300 年历史。改朝换代应该是这个国家就直接换从头开始纪年了。断代了，就是亡国了。

现状确实如此，且不只是显示问题：

| 层 | 现状 | 后果 |
|---|---|---|
| 本纪行 | `LineageReport.Build` 把 `KingdomLedger.records` 整表铺开，不区分朝代 | 新朝本纪列出前朝全部君主 |
| 卷首统计 | `ChronicleWindow.Render` 用 `rows[0].year` 到当前年算「年」 | 新朝一开局就显示「年 300」 |
| 世次 | `LedgerSummary.spans` 取全表最大 `dynastyGeneration` | 新朝卷首仍写前朝的最高世次 |
| 姓氏 | `ChronicleWindow.RoyalSurname(rows)` 取第一行的族姓 | 新朝卷首仍写前朝国姓 |
| 名号池 | `ReignTitling.UsedEras/UsedTemples/UsedPosthumous` 扫全表 | 新朝太祖拿不到「太祖」，年号/谥号被前朝占位 |
| 传承页 | `KingdomLineageTab` 同样整表铺开 | 新朝的「传承纪略」仍从开国算起 |

### 1.2 结论

**是，应该断代。** 但必须区分两个概念：

- **国家（Kingdom）**：WorldBox 的实体，id 不变；改朝不销毁、不裂国、不换 id（宪法 11.9、D103 口径 D-b）。城池、人口、氏族、文化都保留。
- **朝代（Dynasty）**：以 `DynastyFounded` 即位的改朝为界。旧朝在改朝那一刻终结，新朝从太祖、元年、卷之一重新起算。

所以用户说的「亡国」，在史书上亡的是**前朝**，不是地图上的国家。前朝的本纪不能被新朝继承，但也不能被删掉——它另立「前朝」卷，保留可查。这与 D103「改朝不终结国家」不矛盾：国家档案继续，朝代断代。

### 1.3 推荐口径（待用户确认后写进宪法与 D104）

| # | 议题 | 建议值 | 理由 |
|---|---|---|---|
| D104-a | 朝界 | `accessionKind == "DynastyFounded"`；P5 前旧档按 `degree == Unrelated && !sameClan && dynastyGeneration <= 1 && !restored` 推 | 单一事实源；旧档不猜，推不出就当一朝 |
| D104-b | 本纪默认范围 | 只列本朝 | 用户要求；新朝不再继承前朝 300 年 |
| D104-c | 前朝 | 全史视图保留，分组标题标「前朝（已亡）」「本朝」，卷次每朝重置 | 不丢档案；断代可见 |
| D104-d | 纪年 | 新朝太祖即位年为元年；卷首写「本朝 N 年」「第 N 朝」；卷次从卷之一重起 | 用户要求；元年算一年 |
| D104-e | 名号池 | 年号、庙号、谥号按朝区间取用；前朝已用不占新朝位子 | 新朝应有自己的太祖/太宗；一朝一清 |
| D104-f | 国家身份 | 不换 kingdomId、不销毁、不记 `CountryEventKind.Ended`；改朝只记 `DynastyChanged` | 宪法 11.9；D103 `CountryLifecycleRoundTrip` 已钉死「改朝不终结国家」 |
| D104-g | 旧档 | 不重写 JSON；朝界读取时派生 | 派生幂等、无迁移、无版本冲突 |

### 1.4 非目标

- 不把改朝变成新 Kingdom / 新 id / 新城池复制。
- 不把改朝记成 `CountryEventKind.Ended`（这是真正亡国，只由 `KingdomManager.removeObject` 写）。
- 不改继承规则、不改 `dynastyGeneration` 的语义（它仍是「本朝第几世」）。
- 不重写旧档 JSON，不新增 DTO 字段，不升账本版本。
- 不实现 D103 的国家史 UI；本文只定义它应使用的朝界数据源。

---

## 二、现状证据（代码定位）

| # | 事实 | 依据 |
|---|---|---|
| M1 | `KingdomLedger.records` 是一条扁平流水；改朝只把 `accessionKind` 写成 `DynastyFounded`、`dynastyGeneration` 重置为 1，没有朝代实体 | `Code/Debug/LineageLedger.cs` `RecordAccession` |
| M2 | `LineageReport.Build(Kingdom)` 整表转 `LedgerRow`，`index = rows.Count + 1` 连续编号 | `Code/Debug/LineageReport.cs` `Build` |
| M3 | `LineageSummary.spans` 取所有已记录行 `generation` 的最大值 | 同上 |
| M4 | `ChronicleWindow.Render` 的 `years = last - rows[0].year` | `Code/UI/ChronicleWindow.cs` |
| M5 | `ChronicleWindow.RoyalSurname` 取第一行非空 `clanName` | 同上 |
| M6 | `ReignTitling.UsedEras/UsedTemples/UsedPosthumous` 遍历整表 | `Code/Debug/ReignTitling.cs` |
| M7 | `ReignTitling.Grant` 用整表池给新君定年号/庙号，给上一任定谥 | 同上 |
| M8 | `LineageLedger.FreezeDeath` 也用整表池给死者定谥/庙号 | `Code/Debug/LineageLedger.cs` `FreezeDeath` |
| M9 | `KingdomLineageTab.Refresh` 整表铺开，头部计数写 `summary.total` | `Code/UI/KingdomLineageTab.cs` |
| M10 | `ChronicleExport.AppendReigns/AppendLineage` 按整表排「历代」 | `Code/Debug/ChronicleExport.cs` |
| M11 | D103 已写入 `CountryRecord/CountryEvent` 与 `DynastyChanged`，并断言「改朝不终结国家」 | `Tools/ledger-sim/CountryHistoryCases.cs` `CountryLifecycleRoundTrip` |
| M12 | `LedgerSim.csproj` 已链接 `LineageLedger.cs`、`ReignTitling.cs`、`ChronicleExport.cs`、`ChronicleText.cs`；尚未链接 `LineageReport.cs` | `Tools/ledger-sim/LedgerSim.csproj` |

---

## 三、数据模型：派生朝纪

### 3.1 为什么派生而不落盘

- `accessionKind == "DynastyFounded"` 已经是改朝发生时写死的不可逆事实；再存一个 `dynastyIndex` 就是第二份真相。
- 旧档不需要迁移：v8/v9 的 `accessionKind`、`degree`、`sameClan`、`dynastyGeneration` 足以推导。
- 400 条记录上限内的线性扫描可忽略；UI 每次刷新只建一次朝表。
- 不碰 D103 正在改的 `LedgerFileDto`，避免 v9 冲突。

### 3.2 朝界判据

```text
第一朝：records[0]
以后每一朝：records[i] 满足以下任一
  1. accessionKind == "DynastyFounded"（P5 起，权威）
  2. accessionKind 为空（P5 前旧档）且
     degree == Unrelated && !sameClan && dynastyGeneration <= 1 && !restored
```

说明：

- `restored`（同一人二次在位）优先于 `DynastyFounded`：复辟不切朝。若内核在复辟时给出 `DynastyFounded`，以复辟为准，记一条待查日志（见 3.4）。
- `accessionKind == "LawfulAccession"` 时不再用 `degree/generation` 推翻它——内核已经判过，账本以 `accessionKind` 为准。
- P5 前旧档 `sameClan == true` 的「族内入继」不切朝；这对应 UI 的 `Marker`：`Unrelated` 且 `sameClan` 显示「入继」，不显示「改朝」。
- 推不出（字段缺失、`degree == Unknown`）时按一朝处理，不猜。

### 3.3 数据形状

```csharp
internal enum DynastyScope { Current = 0, All = 1 }

internal sealed class DynastyEpoch
{
    public int index;                 // 第几朝，1 起
    public int start;                 // records 起始下标（含）
    public int end;                   // records 结束下标（不含）
    public int startYear;             // 太祖即位年
    public int endYearExclusive;      // 下一朝太祖即位年；-1 = 本朝未终
    public bool current;
    public bool inferred;             // 旧档推导出的朝界
    public string realm;
    public long founderId;
    public string founderName;
    public int Rulers { get; }        // end - start
    public int Duration(int currentYear);
}
```

`Duration`：`endYearExclusive > 0 ? endYearExclusive : currentYear + 1` 减 `startYear`；元年算一年，同年再改朝按一年计（最小 1）。

### 3.4 API 面

```csharp
DynastyEpochs.Build(KingdomLedger)              // 全朝表
DynastyEpochs.Find(List<DynastyEpoch>, int)     // 按 records 下标找朝
DynastyEpochs.EpochOf(KingdomLedger, ReignRecord)
DynastyEpochs.StartsEpoch(ReignRecord, ReignRecord, out bool inferred)
```

所有消费方（本纪、传承页、导出、国家史）都走这一层，不允许各自再写一套「是不是改朝」的判断。

---

## 四、分阶段任务

依赖链：0 → 1 → 2 → 3 → 4/5/6（4、5 可并行；6 依赖 1）→ 7。

### Task 0：规则与决策（需用户确认后执行）

**Files**
- Modify: `docs/PATRIARCHAL_CONSTITUTION.md`（新增 11.12，版本表加 1.6）
- Modify: `docs/DECISIONS.md`（新增 D104）

- [ ] **Step 1：把 1.3 推荐口径给用户确认**。用户确认前不改宪法、不改代码。

- [ ] **Step 2：宪法新增 11.12**

```markdown
## 11.12 版本 1.6 修订：改朝断代与本朝纪年

11.12.1 **改朝即断代**。`DynastyFounded` 即位（11.9.1、11.10）是旧朝终结、新朝开始的唯一事实。
`DynastyEnded` 与 `DynastyFounded` 成对出现；Kingdom 实体、城池、人口、氏族与 kingdomId 均不变（11.9.1），
不得把改朝记成国家终结（`CountryEventKind.Ended`）。

11.12.2 **本纪只记本朝**。本纪、传承纪略、国史视图的默认范围是本朝；前朝档案另立「前朝」卷，
可查、可导出，但不得并入本朝的卷次、世次、任数与卷首统计。全史视图可以并列历朝，
但每朝必须重置卷次并标明「本朝 / 前朝（已亡）」。

11.12.3 **纪年从新朝起算**。新朝太祖即位年为元年；本朝享国年数、卷首「年」、卷次均从新朝起算，
不继承前朝年数。元年算一年。

11.12.4 **名号池一朝一清**。年号、庙号、谥号在同一朝内不重号；改朝后新朝重新计，
前朝已用名号不占用新朝的「太祖 / 太宗」等位子。名号一旦落盘不得改写。

11.12.5 **旧档按证据推导**。朝界从 `ReignRecord.accessionKind` 派生；P5 前旧档没有该字段时，
按「无共同祖先、异姓、非复辟、世次归 1」推导为改朝；推不出时视作一朝，不猜、不改写旧档。
旧档不因本次修订重写 JSON。

11.12.6 **单一事实源**。朝界只由 `DynastyEpochs` 派生；`CountryEventKind.DynastyChanged` 是国家史的事件记录，
不得反向充当朝界来源。两者在 `DynastyFounded` 交接处必须一致。
```

版本表追加：

```markdown
| 1.6 | 2026-11-08 | 改朝断代：本纪默认只记本朝，新朝纪年与名号池从头起算；前朝另卷保留。理由见 11.12 |
```

- [ ] **Step 3：DECISIONS 新增 D104**

```markdown
## D104 改朝断代：本纪按朝切分，名号池按朝重置

**决定**：不新增落盘字段。`DynastyEpochs` 从 `ReignRecord.accessionKind` 派生朝界；
`LineageReport.Build` 增加 `DynastyScope`（本朝/全史）；`ReignTitling` 的年号、庙号、谥号池
按朝区间取用；UI 默认本朝，全史保留前朝分组。

**理由**：
- 用户 2026-11-08 指示：「改朝换代应该是这个国家就直接换从头开始纪年了。断代了，就是亡国了。」
- 现状把整国 records 铺开，新朝继承前朝的 300 年统计、世次与名号池；新太祖拿不到「太祖」。
- 改朝不终结 Kingdom（宪法 11.9、D103 D-b），但朝代必须断；国家史与君主本纪是两种粒度。
- 派生而不落盘：`accessionKind` 已是不可逆事实，派生幂等、无迁移、无版本冲突；400 条记录扫描可忽略。
- 不选「改朝新建 Kingdom」：违反 11.9，丢失城池/人口/氏族连续性，游戏也不支持同 id 复活。
- 不选「只在 UI 过滤」：名号池仍是全表，新朝太祖会变成高祖，数据层与显示层两份真相。

**未决**：P5 前旧档的朝界只能推；`sameClan` 缺失的旧档可能把同族入继误判为改朝，
按「推不出不猜」原则，只在 `degree == Unrelated && !sameClan && dynastyGeneration <= 1` 时切。
```

- [ ] **Step 4：提交**

```bash
git add docs/PATRIARCHAL_CONSTITUTION.md docs/DECISIONS.md
git commit -m "D104 规则：改朝断代与本朝纪年"
```

---

### Task 1：`DynastyEpochs` + ledger-sim 用例

**Files**
- Create: `Code/Debug/DynastyEpochs.cs`
- Create: `Tools/ledger-sim/DynastyEpochCases.cs`
- Modify: `Tools/ledger-sim/Program.cs`（`WithChronicleCases` 注册）
- Modify: `Tools/ledger-sim/LedgerSim.csproj`（链接新文件）

- [ ] **Step 1：写失败用例**

`Tools/ledger-sim/DynastyEpochCases.cs`：

```csharp
#if LEDGER_SIM // build-only: NML compiles every .cs in the mod folder, so keep these off the game build.
using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace LedgerSim;

internal static partial class Program
{
    private static IEnumerable<(string Name, Action<string> Run)> DynastyEpochCases()
    {
        yield return ("D104：改朝切出新朝，朝界年与国号正确", EpochSplitsOnDynastyFounded);
        yield return ("D104：旧档按无共同祖先与世次推朝界，同族入继不切", EpochInfersLegacyBoundary);
        yield return ("D104：复辟与兄终弟及不切朝", EpochIgnoresRestoredAndSibling);
        yield return ("D104：朝界随账本存读往返保持", EpochsSurviveReload);
    }

    private static void EpochSplitsOnDynastyFounded(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 1201, name = "天池国" };
        ledger.records.Add(EpochRecord(1, 100, -1L, "太祖", "天池", "LawfulAccession", 1));
        ledger.records.Add(EpochRecord(2, 130, 1001L, "太宗", "天池", "LawfulAccession", 2));
        ledger.records.Add(EpochRecord(3, 160, 1002L, "玄晶", "玄晶", "DynastyFounded", 1));
        ledger.records.Add(EpochRecord(4, 180, 1003L, "玄晶二世", "玄晶", "LawfulAccession", 2));

        List<DynastyEpoch> epochs = DynastyEpochs.Build(ledger);
        Equal(2, epochs.Count, "two dynasties");
        Equal(0, epochs[0].start, "first dynasty starts at record 0");
        Equal(2, epochs[0].end, "first dynasty ends before the usurper");
        Equal(100, epochs[0].startYear, "first dynasty start year");
        Equal(160, epochs[0].endYearExclusive, "first dynasty ends at the usurpation year");
        Equal("天池", epochs[0].realm, "first dynasty realm");
        Equal(2, epochs[1].start, "second dynasty starts at the usurper");
        Equal(4, epochs[1].end, "second dynasty runs to the end");
        Equal(-1, epochs[1].endYearExclusive, "current dynasty has no end year");
        Equal("玄晶", epochs[1].realm, "second dynasty realm");
        Check(epochs[1].current, "last epoch is current");
        Equal(41, epochs[1].Duration(200), "current dynasty counts the founding year: 160..200 = 41");
    }

    private static void EpochInfersLegacyBoundary(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 1202, name = "旧国" };
        ReignRecord first = EpochRecord(1, 100, -1L, "甲", "甲", string.Empty, 1);
        ReignRecord same_clan = EpochRecord(2, 120, 1001L, "乙", "甲", string.Empty, 1);
        same_clan.degree = (int)KinDegree.Unrelated;
        same_clan.sameClan = true;
        ReignRecord other_clan = EpochRecord(3, 140, 1002L, "丙", "丙", string.Empty, 1);
        other_clan.degree = (int)KinDegree.Unrelated;
        other_clan.sameClan = false;
        ledger.records.Add(first);
        ledger.records.Add(same_clan);
        ledger.records.Add(other_clan);

        List<DynastyEpoch> epochs = DynastyEpochs.Build(ledger);
        Equal(2, epochs.Count, "same-clan entry stays; different-clan entry starts a new dynasty");
        Equal(0, epochs[0].start, "first dynasty starts at record 0");
        Equal(2, epochs[0].end, "same-clan entry stays in the first dynasty");
        Equal(2, epochs[1].start, "different-clan entry starts the second dynasty");
        Check(epochs[1].inferred, "legacy boundary is marked inferred");
    }

    private static void EpochIgnoresRestoredAndSibling(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 1203, name = "复国" };
        ReignRecord first = EpochRecord(1, 100, -1L, "太祖", "复", "LawfulAccession", 1);
        ReignRecord brother = EpochRecord(2, 120, 1001L, "弟", "复", "LawfulAccession", 1);
        brother.degree = (int)KinDegree.Sibling;
        ReignRecord restored = EpochRecord(3, 140, 1002L, "复辟", "复", "LawfulAccession", 2);
        restored.restored = true;
        ledger.records.Add(first);
        ledger.records.Add(brother);
        ledger.records.Add(restored);

        Equal(1, DynastyEpochs.Build(ledger).Count, "sibling and restored kings keep one dynasty");
    }

    private static void EpochsSurviveReload(string folder)
    {
        KingdomLedger ledger = new KingdomLedger { kingdomId = 1204, name = "天池国" };
        ledger.records.Add(EpochRecord(1, 100, -1L, "太祖", "天池", "LawfulAccession", 1));
        ledger.records.Add(EpochRecord(2, 160, 1001L, "玄晶", "玄晶", "DynastyFounded", 1));
        LineageLedger.Get(1204, "天池国").records.AddRange(ledger.records);
        LineageLedger.Save(folder);
        Reload(folder);

        Check(LineageLedger.TryGet(1204, out KingdomLedger reloaded), "ledger reloads");
        List<DynastyEpoch> epochs = DynastyEpochs.Build(reloaded);
        Equal(2, epochs.Count, "dynasties survive save/load");
        Equal(160, epochs[1].startYear, "second dynasty start year survives");
    }

    private static ReignRecord EpochRecord(int pSeq, int pYear, long pFrom, string pName,
        string pRealm, string pKind, int pGeneration)
    {
        return new ReignRecord
        {
            seq = pSeq,
            year = pYear,
            fromId = pFrom,
            toId = 1000L + pSeq,
            toName = pName,
            realm = pRealm,
            accessionKind = pKind,
            dynastyGeneration = pGeneration,
            degree = (int)KinDegree.Direct,
            sameClan = true
        };
    }
}
#endif
```

- [ ] **Step 2：注册并跑失败**

`Tools/ledger-sim/Program.cs` 的 `WithChronicleCases` 加：

```csharp
all.AddRange(DynastyEpochCases());
```

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-ledger.ps1
```

预期：编译失败或 `DynastyEpochs` 未定义。**已知基线**：D103 v9 WIP 的 `CountryEventDeduplication` 仍可能失败（`event id continues from the loaded maximum`），与本任务无关；先把 D103 修绿或确认由并行会话修复。

- [ ] **Step 3：实现 `Code/Debug/DynastyEpochs.cs`**

```csharp
using System.Collections.Generic;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>本纪/国史的显示范围：本朝或全史。</summary>
internal enum DynastyScope
{
    Current = 0,
    All = 1
}

/// <summary>
/// 一朝在本国账本 records 里的连续区间。纯派生视图，不落盘。
/// 朝界只由 DynastyEpochs.StartsEpoch 判：P5 起看 accessionKind，
/// P5 前旧档才退回「无共同祖先、异姓、非复辟、世次归 1」。
/// </summary>
internal sealed class DynastyEpoch
{
    public int index;
    public int start;
    public int end;
    public int startYear;
    public int endYearExclusive;      // -1 = 本朝未终
    public bool current;
    public bool inferred;
    public string realm = string.Empty;
    public long founderId = -1L;
    public string founderName = string.Empty;

    public int Rulers { get { return end - start; } }

    /// <summary>享国年数：元年算一年；同年再改朝按一年计。</summary>
    public int Duration(int pCurrentYear)
    {
        int end_year = endYearExclusive > 0 ? endYearExclusive : pCurrentYear + 1;
        int years = end_year - startYear;
        return years > 0 ? years : 1;
    }
}

internal static class DynastyEpochs
{
    /// <summary>按账本顺序切朝。空账本返回空表。</summary>
    internal static List<DynastyEpoch> Build(KingdomLedger pLedger)
    {
        List<DynastyEpoch> epochs = new List<DynastyEpoch>();
        if (pLedger == null || pLedger.records == null || pLedger.records.Count == 0) return epochs;

        List<int> starts = new List<int>();
        List<bool> inferred = new List<bool>();
        starts.Add(0);
        inferred.Add(false);

        for (int i = 1; i < pLedger.records.Count; i++)
        {
            bool boundary_inferred;
            if (!StartsEpoch(pLedger.records[i], pLedger.records[i - 1], out boundary_inferred)) continue;
            starts.Add(i);
            inferred.Add(boundary_inferred);
        }

        for (int k = 0; k < starts.Count; k++)
        {
            int start = starts[k];
            int end = k + 1 < starts.Count ? starts[k + 1] : pLedger.records.Count;
            ReignRecord founder = pLedger.records[start];

            epochs.Add(new DynastyEpoch
            {
                index = k + 1,
                start = start,
                end = end,
                startYear = YearOf(founder),
                endYearExclusive = k + 1 < starts.Count ? YearOf(pLedger.records[end]) : -1,
                current = k + 1 == starts.Count,
                inferred = inferred[k],
                realm = RealmOf(founder, pLedger.name),
                founderId = founder == null ? -1L : founder.toId,
                founderName = founder == null ? string.Empty : (founder.toName ?? string.Empty)
            });
        }

        return epochs;
    }

    /// <summary>取某条记录所在的朝；找不到返回 null。</summary>
    internal static DynastyEpoch EpochOf(KingdomLedger pLedger, ReignRecord pRecord)
    {
        if (pLedger == null || pLedger.records == null || pRecord == null) return null;
        int index = pLedger.records.IndexOf(pRecord);
        if (index < 0) return null;
        return Find(Build(pLedger), index);
    }

    /// <summary>在已建好的朝表里按记录下标找朝。</summary>
    internal static DynastyEpoch Find(List<DynastyEpoch> pEpochs, int pRecordIndex)
    {
        if (pEpochs == null || pRecordIndex < 0) return null;
        for (int i = 0; i < pEpochs.Count; i++)
        {
            DynastyEpoch epoch = pEpochs[i];
            if (pRecordIndex >= epoch.start && pRecordIndex < epoch.end) return epoch;
        }
        return null;
    }

    /// <summary>
    /// 朝界：P5 起只认 accessionKind == DynastyFounded。
    /// P5 前旧档没有这个字段，退回旧代码实际重算世次的条件：
    /// 无共同祖先、异姓、非复辟、世次归 1。同族入继不切朝。
    /// </summary>
    internal static bool StartsEpoch(ReignRecord pRecord, ReignRecord pPrevious, out bool pInferred)
    {
        pInferred = false;
        if (pRecord == null || pPrevious == null) return false;
        if (pRecord.restored) return false;

        if (!string.IsNullOrEmpty(pRecord.accessionKind))
            return pRecord.accessionKind == "DynastyFounded";

        if (pRecord.degree == (int)KinDegree.Unrelated
            && !pRecord.sameClan
            && pRecord.dynastyGeneration <= 1)
        {
            pInferred = true;
            return true;
        }

        return false;
    }

    private static int YearOf(ReignRecord pRecord)
    {
        return pRecord == null || pRecord.year <= 0 ? 1 : pRecord.year;
    }

    private static string RealmOf(ReignRecord pRecord, string pFallback)
    {
        string realm = pRecord == null ? null : pRecord.realm;
        if (!string.IsNullOrEmpty(realm)) return realm.Trim();
        return string.IsNullOrEmpty(pFallback) ? string.Empty : pFallback.Trim();
    }
}
```

- [ ] **Step 3b：链接新文件到 ledger-sim**

`Tools/ledger-sim/LedgerSim.csproj` 在 `LineageLedger.cs` 那一组加：

```xml
<Compile Include="..\..\Code\Debug\DynastyEpochs.cs" Link="Linked\DynastyEpochs.cs" />
```

- [ ] **Step 4：跑绿**

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-ledger.ps1
```

预期：`D104：...` 四条 PASS；已知 D103 基线若仍红，记录错误但不改它。

- [ ] **Step 5：提交**

```bash
git add Code/Debug/DynastyEpochs.cs Tools/ledger-sim/DynastyEpochCases.cs Tools/ledger-sim/Program.cs Tools/ledger-sim/LedgerSim.csproj
git commit -m "D104 朝纪：派生 DynastyEpoch/DynastyScope"
```

---

### Task 2：名号池按朝重置

**Files**
- Modify: `Code/Debug/ReignTitling.cs`（`UsedEras/UsedTemples/UsedPosthumous` 加区间重载；`Grant` 按朝取池）
- Modify: `Code/Debug/LineageLedger.cs`（`FreezeDeath` 两处调用改为按记录取池；只改这两三行）
- Modify: `Tools/ledger-sim/TitlingCases.cs:231`

> **并发注意**：`LineageLedger.cs` 正被 D103 v9 WIP 修改。只改 `FreezeDeath` 内的两处调用，不要碰 DTO/集合；提交时用 `git add -p` 只收自己的 hunk。

- [ ] **Step 1：写失败用例**

在 `DynastyEpochCases.cs` 加：

```csharp
yield return ("D104：名号池按朝重置，两朝各有太祖", TitlingResetsAcrossDynasties);
```

```csharp
private static void TitlingResetsAcrossDynasties(string folder)
{
    KingdomLedger ledger = new KingdomLedger { kingdomId = 1210, name = "天池国" };
    ReignRecord first = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
        won: 0, lost: 0, peace: 0, startYear: 100);
    first.seq = 1;
    first.toId = 2001L;
    first.realm = "天池";
    first.accessionKind = "LawfulAccession";
    first.dynastyGeneration = 1;
    ledger.records.Add(first);
    ReignTitling.Grant(ledger, first, null, first.year);

    ReignRecord second = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
        won: 0, lost: 0, peace: 0, startYear: 130);
    second.seq = 2;
    second.toId = 2002L;
    second.realm = "天池";
    second.accessionKind = "LawfulAccession";
    second.dynastyGeneration = 2;
    ledger.records.Add(second);
    ReignTitling.Grant(ledger, second, first, second.year);

    ReignRecord usurper = Known(cities: 10, endCities: 10, pop: 100, endPop: 100,
        won: 0, lost: 0, peace: 0, startYear: 160);
    usurper.seq = 3;
    usurper.toId = 2003L;
    usurper.realm = "玄晶";
    usurper.accessionKind = "DynastyFounded";
    usurper.dynastyGeneration = 1;
    ledger.records.Add(usurper);
    ReignTitling.Grant(ledger, usurper, second, usurper.year);

    Equal("太祖", first.temple, "first dynasty founder gets 太祖");
    Equal("太宗", second.temple, "second generation gets 太宗");
    Equal("太祖", usurper.temple, "new dynasty founder gets 太祖 again");
    Check(!string.IsNullOrEmpty(second.posthumous), "old dynasty's last king is judged from its own pool");
    Equal(1, ReignTitling.UsedEras(ledger, 2, 3).Count, "new dynasty era pool holds exactly its own era");
    Check(ReignTitling.UsedEras(ledger, 2, 3).Contains(usurper.era), "new era is in the new pool");
}
```

> `Known(...)` 是 `TitlingCases.cs` 的 `private static` 辅助函数，同一 partial class 可直接调用。

- [ ] **Step 2：跑失败**

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-ledger.ps1
```

预期：`new dynasty founder gets 太祖 again` 失败（当前返回 `高祖` 之类）。

- [ ] **Step 3：改 `ReignTitling.cs`**

把 `UsedEras/UsedTemples/UsedPosthumous` 三个方法替换为区间版本，并各加一个「按记录定位本朝」的重载：

```csharp
internal static HashSet<string> UsedEras(KingdomLedger pLedger, int pStart, int pEnd)
{
    HashSet<string> used = new HashSet<string>();
    if (pLedger == null || pLedger.records == null) return used;

    int start = pStart < 0 ? 0 : pStart;
    int end = pEnd > pLedger.records.Count ? pLedger.records.Count : pEnd;
    for (int i = start; i < end; i++)
    {
        string era = pLedger.records[i] == null ? null : pLedger.records[i].era;
        if (!string.IsNullOrEmpty(era)) used.Add(era);
    }
    return used;
}

internal static HashSet<string> UsedTemples(KingdomLedger pLedger, int pStart, int pEnd)
{
    HashSet<string> used = new HashSet<string>();
    if (pLedger == null || pLedger.records == null) return used;

    int start = pStart < 0 ? 0 : pStart;
    int end = pEnd > pLedger.records.Count ? pLedger.records.Count : pEnd;
    for (int i = start; i < end; i++)
    {
        string temple = pLedger.records[i] == null ? null : pLedger.records[i].temple;
        if (!string.IsNullOrEmpty(temple)) used.Add(temple);
    }
    return used;
}

internal static HashSet<string> UsedPosthumous(KingdomLedger pLedger, int pStart, int pEnd)
{
    HashSet<string> used = new HashSet<string>();
    if (pLedger == null || pLedger.records == null) return used;

    int start = pStart < 0 ? 0 : pStart;
    int end = pEnd > pLedger.records.Count ? pLedger.records.Count : pEnd;
    for (int i = start; i < end; i++)
    {
        string word = pLedger.records[i] == null ? null : pLedger.records[i].posthumous;
        if (!string.IsNullOrEmpty(word)) used.Add(word);
    }
    return used;
}

internal static HashSet<string> UsedTemples(KingdomLedger pLedger, ReignRecord pRecord)
{
    DynastyEpoch epoch = DynastyEpochs.EpochOf(pLedger, pRecord);
    if (epoch == null)
        return UsedTemples(pLedger, 0, pLedger == null || pLedger.records == null ? 0 : pLedger.records.Count);
    return UsedTemples(pLedger, epoch.start, epoch.end);
}

internal static HashSet<string> UsedPosthumous(KingdomLedger pLedger, ReignRecord pRecord)
{
    DynastyEpoch epoch = DynastyEpochs.EpochOf(pLedger, pRecord);
    if (epoch == null)
        return UsedPosthumous(pLedger, 0, pLedger == null || pLedger.records == null ? 0 : pLedger.records.Count);
    return UsedPosthumous(pLedger, epoch.start, epoch.end);
}
```

把 `Grant` 整体替换为：

```csharp
internal static void Grant(KingdomLedger pLedger, ReignRecord pRecord, ReignRecord pPrevious,
                           int pPreviousEndYear)
{
    if (pLedger == null || pRecord == null) return;

    List<DynastyEpoch> epochs = DynastyEpochs.Build(pLedger);
    int new_index = pLedger.records.IndexOf(pRecord);
    DynastyEpoch new_epoch = DynastyEpochs.Find(epochs, new_index);
    int new_start = new_epoch != null ? new_epoch.start : 0;
    int new_end = new_epoch != null ? new_epoch.end : pLedger.records.Count;

    int previous_start = new_start;
    int previous_end = new_end;
    if (pPrevious != null)
    {
        int previous_index = pLedger.records.IndexOf(pPrevious);
        DynastyEpoch previous_epoch = DynastyEpochs.Find(epochs, previous_index);
        if (previous_epoch != null)
        {
            previous_start = previous_epoch.start;
            previous_end = previous_epoch.end;
        }
    }
    bool same_epoch = previous_start == new_start && previous_end == new_end;

    HashSet<string> used_eras = UsedEras(pLedger, new_start, new_end);
    int seed = (int)(pRecord.toId & 0xFFFF) * 31 + pRecord.seq * 17 + pRecord.dynastyGeneration * 7;
    pRecord.era = NextEra(seed, used_eras);

    // 先给上一任补庙号（旧存档只有年号），再给新君定——新君取位子时才知道哪些号已经用过。
    // 跨朝时上一任用前朝池，新君用本朝池：新朝太祖可以是自己的太祖。
    HashSet<string> used_temples = UsedTemples(pLedger, new_start, new_end);
    if (pPrevious != null && string.IsNullOrEmpty(pPrevious.temple))
    {
        pPrevious.temple = Temple(pPrevious, UsedTemples(pLedger, previous_start, previous_end));
        if (same_epoch && !string.IsNullOrEmpty(pPrevious.temple)) used_temples.Add(pPrevious.temple);
    }
    pRecord.temple = Temple(pRecord, used_temples);

    pRecord.events.Add(new ReignEvent(pRecord.year, ReignEvent.ACCESSION, AccessionText(pRecord)));

    if (pPrevious != null && !pPrevious.posthumousFinalized)
    {
        HashSet<string> used_posthumous = UsedPosthumous(pLedger, previous_start, previous_end);
        string reason;
        pPrevious.posthumous = Posthumous(pPrevious, pPreviousEndYear, used_posthumous, out reason);
        pPrevious.posthumousReason = reason;

        if (pPrevious.endCities != pPrevious.reignCities || pPrevious.endPopulation != pPrevious.reignPopulation)
        {
            pPrevious.events.Add(new ReignEvent(pPreviousEndYear, ReignEvent.TERRITORY,
                "城" + pPrevious.reignCities + "→" + pPrevious.endCities
                + "，民" + pPrevious.reignPopulation + "→" + pPrevious.endPopulation + "。"));
        }
    }
}
```

改 `LineageLedger.FreezeDeath`（只改这几行）：

```csharp
record.posthumous = ReignTitling.Posthumous(record, year,
    ReignTitling.UsedPosthumous(ledger, record), out reason);
```

```csharp
record.temple = ReignTitling.Temple(record, ReignTitling.UsedTemples(ledger, record));
```

- [ ] **Step 4：更新旧测试调用**

`Tools/ledger-sim/TitlingCases.cs:231`：

```csharp
Equal(second.era, ReignTitling.UsedEras(ledger, 0, ledger.records.Count).Contains(second.era) ? second.era : string.Empty,
    "era is registered in the ledger");
```

- [ ] **Step 5：跑绿**

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-ledger.ps1
```

预期：新增用例 PASS；`TitlingEraIsUnique`、`TitlingNeverRepeatsInsideDynasty`、`Temple pool...` 全部不回退。

- [ ] **Step 6：提交**

```bash
git add Code/Debug/ReignTitling.cs Code/Debug/LineageLedger.cs Tools/ledger-sim/DynastyEpochCases.cs Tools/ledger-sim/TitlingCases.cs
git commit -m "D104 名号池：年号/庙号/谥号按朝重置"
```

---

### Task 3：`LineageReport` 按朝取数（本朝/全史）

**Files**
- Modify: `Code/Debug/LineageReport.cs`（`LedgerRow`/`LedgerSummary` 字段、`Build` 重载与取数、`Export`）
- Modify: `Tools/ledger-sim/GameStubs.cs`（`LeaderEntry`、`past_rulers`、`royal_clan_id`、`World.clans`、`Date.getYearsSince`）
- Modify: `Tools/ledger-sim/LedgerSim.csproj`（链接 `LineageReport.cs`）
- Modify: `Tools/ledger-sim/DynastyEpochCases.cs`（报告范围用例）

- [ ] **Step 1：写失败用例**

在 `DynastyEpochCases.cs` 加：

```csharp
yield return ("D104：本纪默认只出本朝，全史保留前朝", ReportScopesToCurrentDynasty);
```

```csharp
private static void ReportScopesToCurrentDynasty(string folder)
{
    Date.CurrentYear = 200;
    Kingdom kingdom = MakeKingdom(1220);
    kingdom.Cities = 4;
    kingdom.Population = 400;
    kingdom.data.past_rulers.Add(new LeaderEntry { id = 9999L, name = "史前王", timestamp_ago = 100.0 });

    kingdom.capital = new City { name = "天池" };
    Actor founder = Make(2101L, "太祖", age: 50);
    founder.clan = new Clan { name = "天池氏", surname = "天池" };
    World.world.units.Add(founder);
    Date.CurrentYear = 100;
    LineageLedger.RecordAccession(kingdom, -1L, string.Empty, founder, false);

    Actor son = Make(2102L, "太宗", father: 2101L, parent1: 2101L, age: 30);
    son.clan = new Clan { name = "天池氏", surname = "天池" };
    World.world.units.Add(son);
    Date.CurrentYear = 130;
    LineageLedger.CaptureBeforeDestroy(founder);
    LineageLedger.RecordAccession(kingdom, 2101L, "太祖", son, false);

    kingdom.capital = new City { name = "玄晶城" };
    Actor usurper = Make(2103L, "玄晶", age: 40);
    usurper.clan = new Clan { name = "玄晶氏", surname = "玄晶" };
    World.world.units.Add(usurper);
    Date.CurrentYear = 160;
    LineageLedger.CaptureBeforeDestroy(son);
    LineageLedger.RecordAccession(kingdom, 2102L, "太宗", usurper, false);

    Actor current = Make(2104L, "玄晶二世", father: 2103L, parent1: 2103L, age: 20);
    current.clan = new Clan { name = "玄晶氏", surname = "玄晶" };
    World.world.units.Add(current);
    Date.CurrentYear = 180;
    LineageLedger.CaptureBeforeDestroy(usurper);
    LineageLedger.RecordAccession(kingdom, 2103L, "玄晶", current, false);
    kingdom.king = current;
    Date.CurrentYear = 200;

    List<LedgerRow> current_rows = LineageReport.Build(kingdom, out LedgerSummary current_summary,
        DynastyScope.Current);
    Equal(2, current_rows.Count, "current scope keeps only the current dynasty");
    Equal("玄晶", current_rows[0].toName, "current scope starts at the usurper");
    Equal(1, current_rows[0].volume, "volume restarts at one");
    Equal(2, current_rows[1].volume, "second volume");
    Check(current_rows[0].dynastyFirst, "first row of the dynasty");
    Equal(2, current_summary.totalDynasties, "two dynasties in the ledger");
    Equal(1, current_summary.dynasties, "current view covers one dynasty");
    Equal(2, current_summary.dynastyIndex, "current dynasty index");
    Equal(2, current_summary.spans, "current dynasty spans two generations");
    Equal(41, current_summary.dynastyYears, "current dynasty 160..200 = 41 years");
    Check(!current_rows.Exists(delegate(LedgerRow row) { return row.toName == "史前王"; }),
        "past rulers from the old dynasty are not shown in current scope");

    List<LedgerRow> all_rows = LineageReport.Build(kingdom, out LedgerSummary all_summary,
        DynastyScope.All);
    Equal(5, all_rows.Count, "all scope keeps past backfill plus both dynasties");
    Check(!all_rows[0].recorded, "past backfill stays first");
    Equal(1, all_rows[1].volume, "first dynasty first volume");
    Equal(1, all_rows[3].volume, "second dynasty first volume");
    Equal(2, all_rows[3].dynastyIndex, "second dynasty index");
    Check(all_rows[3].dynastyFirst, "second dynasty starts here");
    Check(all_rows[4].reigning, "last row is the living king");
    Equal(2, all_summary.dynasties, "all scope covers two dynasties");
    Equal(101, all_summary.years, "state span 100..200 = 101 years");
}
```

- [ ] **Step 2：补测试替身**

`Tools/ledger-sim/GameStubs.cs`：

```csharp
internal sealed class LeaderEntry
{
    public long id;
    public int color_id;
    public string name = string.Empty;
    public double timestamp_ago;
    public double timestamp_end;
}
```

`KingdomData` 加：

```csharp
public long royal_clan_id { get; set; } = -1L;
public List<LeaderEntry> past_rulers { get; set; } = new List<LeaderEntry>();
```

`World` 加：

```csharp
public ClanCollection clans { get; set; } = new ClanCollection();
```

新增：

```csharp
internal sealed class ClanCollection
{
    private readonly Dictionary<long, Clan> _clans = new Dictionary<long, Clan>();
    public Clan get(long id) { return _clans.TryGetValue(id, out Clan clan) ? clan : null; }
    public void Add(Clan clan) { if (clan != null) _clans[clan.data.id] = clan; }
}
```

`Date` 加：

```csharp
public static int getYearsSince(double pFrom)
{
    int years = CurrentYear - (int)pFrom;
    return years > 0 ? years : 0;
}
```

`namespace UnityEngine` 加（`LineageReport.Export` 的 catch 用到）：

```csharp
internal static class Debug
{
    public static void LogWarning(object message) { }
}
```

`LedgerSim.csproj` 加（`DynastyEpochs.cs` 已在 Task 1 加过，不要重复）：

```xml
<Compile Include="..\..\Code\Debug\LineageReport.cs" Link="Linked\LineageReport.cs" />
```

- [ ] **Step 3：跑失败**

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-ledger.ps1
```

预期：`LineageReport.Build(..., DynastyScope)` 不存在。

- [ ] **Step 4：改 `LineageReport.cs`**

`LedgerRow` 加字段：

```csharp
public int volume;              // 本朝卷次；0 = 附卷/补录
public int dynastyIndex;        // 第几朝；0 = 补录
public bool dynastyFirst;       // 本朝首任
public bool dynastyCurrent;     // 是否本朝
public string dynastyRealm = string.Empty;
public int dynastyStartYear = -1;
```

`LedgerSummary` 加字段：

```csharp
public int dynasties = 1;          // 本视图包含的朝数
public int totalDynasties;         // 账本总朝数
public int dynastyIndex;           // 本朝序号
public int dynastyStartYear = -1;
public int dynastyEndYear = -1;    // 下一朝即位年；-1 = 本朝
public int dynastyYears = -1;      // 本朝享国年数
public int years = -1;             // 本视图覆盖年数（全史=国祚）
```

`Build` 改成两个重载，旧的默认本朝：

```csharp
public static List<LedgerRow> Build(Kingdom pKingdom, out LedgerSummary pSummary)
{
    return Build(pKingdom, out pSummary, DynastyScope.Current);
}

public static List<LedgerRow> Build(Kingdom pKingdom, out LedgerSummary pSummary, DynastyScope pScope)
{
    pSummary = new LedgerSummary();
    List<LedgerRow> rows = new List<LedgerRow>();
    if (pKingdom == null || pKingdom.data == null) return rows;

    KingdomLedger ledger;
    bool has_ledger = LineageLedger.TryGet(pKingdom.getID(), out ledger);
    List<DynastyEpoch> epochs = has_ledger
        ? DynastyEpochs.Build(ledger)
        : new List<DynastyEpoch>();
    DynastyEpoch current = epochs.Count > 0 ? epochs[epochs.Count - 1] : null;

    int from = 0;
    int to = has_ledger ? ledger.records.Count : 0;
    if (pScope == DynastyScope.Current && current != null)
    {
        from = current.start;
        to = current.end;
    }

    HashSet<long> known = new HashSet<long>();
    if (has_ledger)
    {
        for (int i = 0; i < ledger.records.Count; i++)
        {
            ReignRecord record = ledger.records[i];
            if (record != null) known.Add(record.toId);
        }
    }

    bool first_is_reform = has_ledger && ledger.records.Count > 0
        && ledger.records[0] != null
        && ledger.records[0].fromId >= 0L
        && ledger.records[0].accessionKind == "DynastyFounded";
    bool show_past = pScope == DynastyScope.All || (epochs.Count <= 1 && !first_is_reform);

    List<LeaderEntry> past = pKingdom.data.past_rulers;
    if (show_past && past != null)
    {
        for (int i = 0; i < past.Count; i++)
        {
            LeaderEntry entry = past[i];
            if (entry == null || known.Contains(entry.id)) continue;

            rows.Add(new LedgerRow
            {
                index = rows.Count + 1,
                volume = 0,
                year = Math.Max(0, Date.getCurrentYear() - Date.getYearsSince(entry.timestamp_ago)),
                fromName = "（未记录）",
                toName = string.IsNullOrEmpty(entry.name) ? "（无名）" : entry.name,
                relation = "未记录",
                tier = "原版补录",
                recorded = false,
                generation = 0,
                generationKnown = false,
                toId = -1L,
                detail = "来自原版历任统治者列表，早于本模组的族谱快照"
            });
        }
    }

    if (has_ledger)
    {
        int epoch_cursor = 0;
        for (int i = from; i < to; i++)
        {
            ReignRecord record = ledger.records[i];
            if (record == null) continue;

            while (epoch_cursor < epochs.Count && i >= epochs[epoch_cursor].end) epoch_cursor++;
            DynastyEpoch epoch = epoch_cursor < epochs.Count ? epochs[epoch_cursor] : null;
            int reign_until = i + 1 < ledger.records.Count ? ledger.records[i + 1].year : Date.getCurrentYear();

            rows.Add(new LedgerRow
            {
                index = rows.Count + 1,
                volume = epoch == null ? 0 : i - epoch.start + 1,
                year = record.year,
                fromName = record.fromName,
                toName = record.toName,
                relation = KinTermText.Normalize(record.relation),
                tier = record.tier,
                recorded = true,
                isFirst = record.fromId < 0L,
                degree = (KinDegree)record.degree,
                sameClan = record.sameClan,
                clanName = record.clanName,
                detail = BuildDetail(record),
                narrative = BuildNarrative(record),
                brief = record.degree == (int)KinDegree.Direct
                    ? string.Empty
                    : (record.note ?? string.Empty),
                generation = record.dynastyGeneration,
                generationKnown = record.generationKnown,
                restored = record.restored,
                accessionKind = record.accessionKind ?? string.Empty,
                regentId = record.regentId,
                regentKind = record.regentKind ?? string.Empty,
                title = record.Title,
                regnal = record.Regnal,
                realm = record.realm,
                era = record.era,
                posthumous = record.posthumous,
                temple = record.temple,
                posthumousReason = record.posthumousReason,
                events = ReignEvent.SortedCopy(record.events),
                toId = record.toId,
                hasReignStats = record.statsKnown,
                startCities = record.reignCities,
                startPopulation = record.reignPopulation,
                endCities = record.endCities,
                endPopulation = record.endPopulation,
                warsWon = record.warWon,
                warsLost = record.warLost,
                warsPeace = record.warPeace,
                deadOurs = record.deadOurs,
                deadTheirs = record.deadTheirs,
                reignUntil = reign_until,
                dynastyIndex = epoch == null ? 0 : epoch.index,
                dynastyFirst = epoch != null && i == epoch.start,
                dynastyCurrent = epoch != null && epoch.current,
                dynastyRealm = epoch == null ? string.Empty : epoch.realm,
                dynastyStartYear = epoch == null ? -1 : epoch.startYear
            });
        }
    }

    long king_id = pKingdom.hasKing() && pKingdom.king != null && pKingdom.king.data != null
        ? pKingdom.king.data.id
        : -1L;

    for (int i = 0; i < rows.Count; i++)
    {
        LedgerRow row = rows[i];
        if (!row.recorded)
        {
            row.reignUntil = i + 1 < rows.Count ? rows[i + 1].year : Date.getCurrentYear();
            row.reigning = false;
            continue;
        }

        bool last = i + 1 >= rows.Count;
        row.reigning = last && king_id >= 0L && row.toId == king_id;
    }

    for (int i = 0; i < rows.Count; i++)
    {
        LedgerRow row = rows[i];
        if (!row.reigning || !row.hasReignStats) continue;

        try
        {
            row.endCities = pKingdom.countCities();
            row.endPopulation = pKingdom.getPopulationPeople();
        }
        catch
        {
        }

        row.warsOngoing = CountOngoingWars(pKingdom);
    }

    pSummary.total = rows.Count;
    pSummary.currentKing = pKingdom.hasKing() ? pKingdom.king.getName() : "（无）";
    pSummary.totalDynasties = epochs.Count;
    pSummary.dynasties = epochs.Count == 0 ? 0 : (pScope == DynastyScope.All ? epochs.Count : 1);
    pSummary.dynastyIndex = current == null ? 0 : current.index;
    pSummary.dynastyStartYear = current == null ? -1 : current.startYear;
    pSummary.dynastyEndYear = current == null ? -1 : current.endYearExclusive;
    pSummary.dynastyYears = current == null ? -1 : current.Duration(Date.getCurrentYear());
    pSummary.years = pScope == DynastyScope.All && epochs.Count > 0
        ? Date.getCurrentYear() + 1 - epochs[0].startYear
        : pSummary.dynastyYears;

    int event_from = pScope == DynastyScope.Current && current != null ? current.startYear : int.MinValue;
    int event_to = pScope == DynastyScope.Current && current != null && current.endYearExclusive > 0
        ? current.endYearExclusive
        : int.MaxValue;

    IReadOnlyList<LedgerEvent> ledger_events = LineageLedger.LedgerEvents(pKingdom.getID());
    for (int i = 0; i < ledger_events.Count; i++)
    {
        LedgerEvent item = ledger_events[i];
        if (item == null) continue;
        if (item.year < event_from || item.year >= event_to) continue;
        if (item.kind == "DynasticSchism") pSummary.schisms++;
        else if (item.kind == "SuccessionPending") pSummary.pendings++;
    }

    foreach (LedgerRow row in rows)
    {
        if (!row.recorded) continue;

        pSummary.recorded++;
        if (row.generationKnown && row.generation > pSummary.spans) pSummary.spans = row.generation;
        if (!string.IsNullOrEmpty(row.title)) pSummary.hasTitles = true;
        if (!string.IsNullOrEmpty(row.realm)) pSummary.realm = row.realm;
        if (row.isFirst) continue;

        switch (row.degree)
        {
            case KinDegree.Direct: pSummary.direct++; break;
            case KinDegree.Sibling: pSummary.sibling++; break;
            case KinDegree.Unrelated: pSummary.unrelated++; break;
            case KinDegree.Collateral:
                pSummary.collateral++;
                if (pSummary.firstGapYear < 0) pSummary.firstGapYear = row.year;
                break;
        }
    }

    return rows;
}
```

`LedgerSummary.ShortText/Text` 加历朝前缀：

```csharp
public string ShortText()
{
    if (total == 0) return "尚无记录";

    string text = total + " 任 · " + spans + " 世";
    if (dynasties > 1) text = "历 " + dynasties + " 朝 · " + text;
    if (collateral > 0) text += " · 旁支 " + collateral;
    if (unrelated > 0) text += " · 改朝 " + unrelated;
    if (schisms > 0) text += " · 裂国 " + schisms;
    if (pendings > 0) text += " · 空位 " + pendings;
    return text;
}
```

`Export` 加范围重载：

```csharp
public static string Export(Kingdom pKingdom)
{
    return Export(pKingdom, DynastyScope.Current);
}

public static string Export(Kingdom pKingdom, DynastyScope pScope)
{
    if (pKingdom == null || pKingdom.data == null) return null;

    LedgerSummary summary;
    List<LedgerRow> rows = Build(pKingdom, out summary, pScope);

    string folder = LineageLedger.ExportFolder();
    int year = Date.getCurrentYear();
    string name = SafeName(pKingdom.name);
    string scope = pScope == DynastyScope.All ? "_全史" : "_本朝";
    string path = Path.Combine(folder, "传承核查_" + name + "_第" + year + "年" + scope + ".txt");

    try
    {
        StringBuilder text = new StringBuilder();
        text.AppendLine(pScope == DynastyScope.All ? "历代传承核查" : "本朝传承核查");
        text.AppendLine("====================");
        text.AppendLine("王国：\t" + pKingdom.name);
        text.AppendLine("生成于：\t第 " + year + " 年");
        text.AppendLine("现任国王：\t" + summary.currentKing);
        text.AppendLine("皇家氏族：\t" + RoyalClanName(pKingdom));
        text.AppendLine("国号：\t" + (string.IsNullOrEmpty(summary.realm) ? "—" : summary.realm));
        text.AppendLine("朝代：\t" + (summary.totalDynasties > 1
            ? "第 " + summary.dynastyIndex + " 朝 / 共 " + summary.totalDynasties + " 朝"
            : "—"));
        text.AppendLine("享国：\t" + (summary.dynastyYears > 0 ? summary.dynastyYears + " 年" : "—"));
        text.AppendLine("统计：\t" + summary.Text());
        text.AppendLine("体例：\t「关系」是继任者相对前任的称谓。");
        text.AppendLine("\t直系＝子/女/孙；同辈＝兄终弟及；旁支＝侄/堂/族；入继＝同族但无血缘；改朝＝换族。");
        text.AppendLine();

        text.AppendLine("序号\t在位\t前任\t继任\t关系\t世\t状态\t名号\t判定（谱系证据）");
        text.AppendLine("----\t----\t----\t----\t----\t--\t----\t----\t----");

        foreach (LedgerRow row in rows)
        {
            if (pScope == DynastyScope.All && row.recorded && row.dynastyFirst)
            {
                text.AppendLine();
                text.AppendLine("【" + (row.dynastyCurrent ? "本朝" : "前朝") + " · " + row.dynastyRealm
                    + (row.dynastyStartYear > 0 ? "（第 " + row.dynastyStartYear + " 年起）" : string.Empty) + "】");
            }

            string detail = row.detail.Replace("\n", " ");
            string state = row.recorded ? row.Marker : "—";
            text.Append(row.volume > 0 ? row.volume.ToString() : "—").Append('\t')
                .Append(row.ReignText).Append('\t')
                .Append(row.fromName).Append('\t')
                .Append(row.KingText).Append('\t')
                .Append(row.relation).Append('\t')
                .Append(row.GenerationText).Append('\t')
                .Append(state).Append('\t')
                .Append(string.IsNullOrEmpty(row.title) ? "—" : row.title).Append('\t')
                .Append(detail).AppendLine();
        }

        // 原 Export 的其余部分从「P5：法统事件流水」那一段开始，到方法末尾原样保留：
        // 法统事件表、在位纪略、本纪（编年）、旁支与改朝逐条、File.WriteAllText。
        // 本次只替换开头、表头与行循环，不重写这些段落。
    }
    catch (Exception e)
    {
        UnityEngine.Debug.LogWarning("[CN_Lineage] 导出失败：" + e);
        return null;
    }
}
```

- [ ] **Step 4b：把「本纪（编年）」段的分朝判断从国号变化改为 `dynastyFirst`**

原 `Export` 的「本纪（编年）」段用 `row.realm != last_realm` 判断换朝；国号相同
（例如新君族姓恰好与前朝国号相同）时不会断开。改为：

```csharp
if (row.dynastyFirst)
{
    text.AppendLine("── 第 " + row.dynastyIndex + " 朝 · " + row.dynastyRealm + " ──");
    text.AppendLine();
}
```

删除原来的 `string last_realm = string.Empty;` 与
`if (!string.IsNullOrEmpty(row.realm) && row.realm != last_realm)` 块。

- [ ] **Step 5：跑绿**

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-ledger.ps1
```

预期：新增报告用例 PASS；原有 `LineageReport` 相关用例（若有）不回退。

- [ ] **Step 6：提交**

```bash
git add Code/Debug/LineageReport.cs Tools/ledger-sim/GameStubs.cs Tools/ledger-sim/LedgerSim.csproj Tools/ledger-sim/DynastyEpochCases.cs
git commit -m "D104 报告：本朝/全史范围与朝卷次"
```

---

### Task 4：本纪窗口（默认本朝 + 全史切换 + 朝代分组）

**Files**
- Modify: `Code/UI/ChronicleWindow.cs`
- Modify: `Code/Utils/ChronicleText.cs`（`DynastyStats` / `AllStats`）
- Modify: `Tools/sim/ChronicleTextSim.cs`
- Modify: `Locales/ch.json`、`Locales/cz.json`

- [ ] **Step 1：先写文本用例**

`Tools/sim/ChronicleTextSim.cs` 加：

```csharp
Check("本纪·单朝统计保持旧格式",
    ChronicleText.DynastyStats(1, 1, "延祐", "长孙", 8, 8, 191, 17, 520)
    == ChronicleText.Stats("延祐", "长孙", 8, 8, 191, 17, 520));
Check("本纪·多朝统计标第几朝与本朝年",
    ChronicleText.DynastyStats(2, 3, "玄晶", "玄晶", 2, 3, 12, 4, 400)
    == "第 二 朝　国 玄晶　氏 玄晶　世 二　主 三　本朝 十二 年　城 四　民 四百");
Check("本纪·全史统计",
    ChronicleText.AllStats(3, 20, 300) == "历 三 朝　主 二十　年 三百");
```

- [ ] **Step 2：跑失败**

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/run-checks.ps1
```

或单独跑 `Tools/sim`（若脚本支持）。预期：`DynastyStats` 未定义。

- [ ] **Step 3：加 `ChronicleText` 方法**

```csharp
/// <summary>
/// 本朝卷首统计：单朝时与旧 Stats 完全一致；多朝时加「第 N 朝」，
/// 并把「年」改成「本朝 N 年」，让改朝后的纪年重置一眼可见。
/// </summary>
public static string DynastyStats(int pDynastyIndex, int pDynastyCount, string pRealm, string pSurname,
                                  int pGenerations, int pRulers, int pYears, int pCities, int pPeople)
{
    if (pDynastyCount <= 1)
        return Stats(pRealm, pSurname, pGenerations, pRulers, pYears, pCities, pPeople);

    StringBuilder text = new StringBuilder();
    text.Append("第 ").Append(Number(pDynastyIndex)).Append(" 朝　");
    text.Append("国 ").Append(string.IsNullOrEmpty(pRealm) ? FallbackRealm : pRealm);
    text.Append("　氏 ").Append(string.IsNullOrEmpty(pSurname) ? "—" : pSurname);
    text.Append("　世 ").Append(pGenerations > 0 ? Number(pGenerations) : "—");
    text.Append("　主 ").Append(pRulers > 0 ? Number(pRulers) : "—");
    text.Append("　本朝 ").Append(pYears > 0 ? Number(pYears) : "元").Append(" 年");
    text.Append("　城 ").Append(pCities >= 0 ? Number(pCities) : "—");
    text.Append("　民 ").Append(pPeople >= 0 ? Number(pPeople) : "—");
    return text.ToString();
}

/// <summary>全史统计：历几朝、共几主、国祚几年。城/民只属于本朝，不放进全史行。</summary>
public static string AllStats(int pDynasties, int pRulers, int pYears)
{
    StringBuilder text = new StringBuilder();
    text.Append("历 ").Append(pDynasties > 0 ? Number(pDynasties) : "—").Append(" 朝");
    text.Append("　主 ").Append(pRulers > 0 ? Number(pRulers) : "—");
    text.Append("　年 ").Append(pYears > 0 ? Number(pYears) : "—");
    return text.ToString();
}
```

- [ ] **Step 4：改 `ChronicleWindow.cs`**

加字段：

```csharp
private DynastyScope _scope = DynastyScope.Current;
```

`Open` 加重载并保存范围：

```csharp
internal static void Open(Kingdom pKingdom, Transform pAnchor)
{
    Open(pKingdom, pAnchor, DynastyScope.Current);
}

internal static void Open(Kingdom pKingdom, Transform pAnchor, DynastyScope pScope)
{
    if (pKingdom == null || pAnchor == null) return;

    if (_instance != null)
    {
        if (_instance._kingdom == pKingdom)
        {
            _instance._scope = pScope;
            _instance.gameObject.SetActive(true);
            _instance.transform.SetAsLastSibling();
            _instance.Render();
            return;
        }
        Close();
    }

    UiWindow window = UiWindow.OpenCardDesign(pAnchor, Title(pKingdom), DesignWidth, DesignHeight,
        delegate { _instance = null; });
    if (window == null) return;

    ChronicleWindow shell = window.gameObject.AddComponent<ChronicleWindow>();
    shell._window = window;
    shell._kingdom = pKingdom;
    shell._scope = pScope;
    _instance = shell;

    shell.Build();
    shell.Render();
}
```

工具条加一颗「全史/本朝」：

```csharp
float scopeWidth = 46f;
x -= scopeWidth + 4f;
UiKit.Plate(_window.Content, "cn_chronicle_scope", ScopeLabel(),
    x, 44f, scopeWidth, ToolsHeight, ToggleScope, UiPalette.Text, UiPalette.DetailSize);
```

方法：

```csharp
private string ScopeLabel()
{
    return _scope == DynastyScope.All
        ? L("cn_chronicle_scope_current", "本朝")
        : L("cn_chronicle_scope_all", "全史");
}

private void ToggleScope()
{
    _scope = _scope == DynastyScope.All ? DynastyScope.Current : DynastyScope.All;
    Render();
    Transform plate = _window.Content.Find("cn_chronicle_scope");
    if (plate == null) return;
    Text label = plate.GetComponentInChildren<Text>(true);
    if (label != null) label.text = ScopeLabel();
}
```

`Render` 取数、标题、卷首、分组：

```csharp
List<LedgerRow> rows = LineageReport.Build(_kingdom, out summary, _scope);

string realm = string.IsNullOrEmpty(summary.realm) ? _kingdom.name : summary.realm;
bool all = _scope == DynastyScope.All;
if (head != null)
    head.text = all
        ? _kingdom.name + L("cn_chronicle_history_title", "国史")
        : realm + L("cn_chronicle_title", "本纪");

if (extent != null)
    extent.text = all
        ? string.Format(L("cn_chronicle_extent_all", "历 {0} 朝 · 共 {1} 卷"),
            ChronicleText.Number(summary.totalDynasties), ChronicleText.Number(summary.recorded))
        : string.Format(L("cn_chronicle_extent", "卷之一至卷之{0}"),
            ChronicleText.ChapterNumber(Mathf.Max(1, summary.recorded)));

if (stats != null)
    stats.text = all
        ? ChronicleText.AllStats(summary.totalDynasties, summary.recorded, summary.years)
        : ChronicleText.DynastyStats(summary.dynastyIndex, summary.totalDynasties, realm,
            RoyalSurname(rows), summary.spans, summary.recorded, summary.dynastyYears,
            LastCities(rows), LastPopulation(rows));
```

删掉原来的 `int years = ...` 计算块（改用 `summary.years` / `summary.dynastyYears`）。

`Render` 的行循环加朝代分组：

```csharp
bool in_annex = false;
int last_generation = int.MinValue;
bool last_generation_known = false;
int last_dynasty = 0;
for (int i = 0; i < rows.Count; i++)
{
    LedgerRow row = rows[i];

    if (all && row.recorded && row.dynastyFirst && row.dynastyIndex != last_dynasty)
    {
        AddDynastySection(_column, _window.ContentWidth - 6f, row);
        last_dynasty = row.dynastyIndex;
        in_annex = false;
        last_generation = int.MinValue;
        last_generation_known = false;
    }

    bool annex = ChronicleText.Annex(row.restored, row.recorded) || (row.generationKnown && row.generation <= 0);
    bool section_change = annex != in_annex || i == 0;
    if (section_change)
    {
        in_annex = annex;
        AddSection(_column, _window.ContentWidth - 6f, annex);
    }

    bool generation_head = row.generationKnown && row.generation > 0
                           && (section_change || !last_generation_known
                               || row.generation != last_generation);

    AddVolume(_column, _window.ContentWidth - 6f, row, annex, generation_head);

    last_generation = row.generation;
    last_generation_known = row.generationKnown;
}
```

`AddDynastySection`：

```csharp
private void AddDynastySection(Transform pParent, float pWidth, LedgerRow pRow)
{
    RectTransform row = Row(pParent, pWidth, SectionHeight, UiPalette.RowFaint, null);
    string label = (pRow.dynastyCurrent
        ? L("cn_chronicle_dynasty_current", "本朝")
        : L("cn_chronicle_dynasty_past", "前朝"))
        + " · " + pRow.dynastyRealm;
    if (pRow.dynastyStartYear > 0) label += "（第 " + pRow.dynastyStartYear + " 年起）";

    UiKit.AnchoredText(row, label, UiPalette.NoteSize, TextAnchor.MiddleLeft,
        UiPalette.Gold, 2f, 0f, pWidth - 4f, SectionHeight);
    UiKit.Hairline(row, 2f, SectionHeight - 1f, pWidth - 4f, UiPalette.Rule);
}
```

`AddVolume` 的卷次改用 `pRow.volume`：

```csharp
Text chapter = UiKit.AnchoredText(row, ChronicleText.Chapter(pRow.volume),
    UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.Muted,
    2f, 0f, VolumeWidth, 12f);
```

`Export` 传范围：

```csharp
string path = LineageReport.Export(_kingdom, _scope);
```

- [ ] **Step 5：加本地化键**

`Locales/ch.json`（繁）：

```json
"cn_chronicle_scope_all": "全史",
"cn_chronicle_scope_current": "本朝",
"cn_chronicle_history_title": "國史",
"cn_chronicle_extent_all": "歷 {0} 朝 · 共 {1} 卷",
"cn_chronicle_dynasty_current": "本朝",
"cn_chronicle_dynasty_past": "前朝"
```

`Locales/cz.json`（简）：

```json
"cn_chronicle_scope_all": "全史",
"cn_chronicle_scope_current": "本朝",
"cn_chronicle_history_title": "国史",
"cn_chronicle_extent_all": "历 {0} 朝 · 共 {1} 卷",
"cn_chronicle_dynasty_current": "本朝",
"cn_chronicle_dynasty_past": "前朝"
```

- [ ] **Step 6：编译 + 资源校验**

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/verify-build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/validate-assets.ps1
```

预期：0 error / 0 warning；资源 OK。

- [ ] **Step 7：提交**

```bash
git add Code/UI/ChronicleWindow.cs Code/Utils/ChronicleText.cs Tools/sim/ChronicleTextSim.cs Locales/ch.json Locales/cz.json
git commit -m "D104 本纪：默认本朝，全史分朝卷"
```

---

### Task 5：传承页（范围切换 + 分朝标题）

**Files**
- Modify: `Code/UI/KingdomLineageTab.cs`
- Modify: `Locales/ch.json`、`Locales/cz.json`

- [ ] **Step 1：改 `KingdomLineageTab.cs`**

加静态范围：

```csharp
private static DynastyScope _scope = DynastyScope.Current;
```

`Refresh` 开头，切国时回到本朝：

```csharp
Kingdom kingdom = SelectedMetas.selected_kingdom;
if (kingdom == null || kingdom.data == null) return;
if (_last_kingdom_id != kingdom.getID()) _scope = DynastyScope.Current;
_last_kingdom_id = kingdom.getID();
```

取数与头部计数：

```csharp
LedgerSummary summary;
List<LedgerRow> rows = LineageReport.Build(kingdom, out summary, _scope);

if (_section_header_count != null)
    _section_header_count.text = string.Format(
        _scope == DynastyScope.All
            ? ClanLineageCanvas.L("cn_kingdom_chronicle_count_all", "历代 {0} 任")
            : ClanLineageCanvas.L("cn_kingdom_chronicle_count_current", "本朝 {0} 任"),
        summary.total);
```

行循环加朝代标题：

```csharp
int last_dynasty = 0;
foreach (LedgerRow row in rows)
{
    if (_scope == DynastyScope.All && row.recorded && row.dynastyFirst && row.dynastyIndex != last_dynasty)
    {
        AddDynastyRow(width, row);
        last_dynasty = row.dynastyIndex;
    }
    AddRow(width, row, RowIcon(row));
}
```

`AddDynastyRow`：

```csharp
private static void AddDynastyRow(float pWidth, LedgerRow pRow)
{
    RectTransform rect = NewRow(pWidth, RowHeight, HeaderBandColor, null);
    string label = (pRow.dynastyCurrent
        ? ClanLineageCanvas.L("cn_chronicle_dynasty_current", "本朝")
        : ClanLineageCanvas.L("cn_chronicle_dynasty_past", "前朝"))
        + " · " + pRow.dynastyRealm;
    if (pRow.dynastyStartYear > 0) label += "（第 " + pRow.dynastyStartYear + " 年起）";

    ClanPanelUi.AnchoredText(rect, label, PageFontSize, TextAnchor.MiddleLeft,
        ClanPanelUi.GoldColor, IconSlot, 0f, pWidth - IconSlot - RightTextPad, RowHeight);
}
```

`AddRow` 的序号改用本朝卷次：

```csharp
ClanPanelUi.AnchoredText(rect, pRow.recorded ? pRow.volume.ToString() : string.Empty,
    PageFontSize, TextAnchor.MiddleCenter, ClanPanelUi.MutedColor,
    IconSlot, 0f, IndexWidth, RowHeight);
```

页脚加范围切换（放在「本纪」之前）：

```csharp
AddFooter(width, ClanLineageCanvas.L("cn_ledger_scope", "范围"),
    _scope == DynastyScope.All
        ? ClanLineageCanvas.L("cn_ledger_scope_all", "历代全史")
        : ClanLineageCanvas.L("cn_ledger_scope_current", "本朝"),
    ClanPanelUi.GoldColor, ToggleScope);
```

方法：

```csharp
private static void ToggleScope()
{
    _scope = _scope == DynastyScope.All ? DynastyScope.Current : DynastyScope.All;
    Refresh();
}
```

导出与打开本纪都带范围：

```csharp
string path = LineageReport.Export(SelectedMetas.selected_kingdom, _scope);
```

```csharp
ChronicleWindow.Open(SelectedMetas.selected_kingdom, _content.transform, _scope);
```

- [ ] **Step 2：加本地化键**

`Locales/ch.json`：

```json
"cn_kingdom_chronicle_count_current": "本朝 {0} 任",
"cn_kingdom_chronicle_count_all": "歷代 {0} 任",
"cn_ledger_scope": "範圍",
"cn_ledger_scope_current": "本朝",
"cn_ledger_scope_all": "歷代全史"
```

`Locales/cz.json`：

```json
"cn_kingdom_chronicle_count_current": "本朝 {0} 任",
"cn_kingdom_chronicle_count_all": "历代 {0} 任",
"cn_ledger_scope": "范围",
"cn_ledger_scope_current": "本朝",
"cn_ledger_scope_all": "历代全史"
```

- [ ] **Step 3：编译 + 资源校验**

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/verify-build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/validate-assets.ps1
```

- [ ] **Step 4：提交**

```bash
git add Code/UI/KingdomLineageTab.cs Locales/ch.json Locales/cz.json
git commit -m "D104 传承页：本朝/全史切换与分朝标题"
```

---

### Task 6：`ChronicleExport` 分朝（ledger-only 导出）

**Files**
- Modify: `Code/Debug/ChronicleExport.cs`
- Modify: `Tools/ledger-sim/ChronicleExportCases.cs`

- [ ] **Step 1：写失败用例**

`ChronicleExportCases.cs` 加：

```csharp
yield return ("D104：本纪导出按朝分段，卷首点明本朝", ExportSplitsDynasties);
```

```csharp
private static void ExportSplitsDynasties(string folder)
{
    KingdomLedger ledger = new KingdomLedger { kingdomId = 621, name = "测试王国" };
    ledger.records.Add(new ReignRecord
    {
        seq = 1, year = 100, fromId = -1L, toId = 1L, toName = "太祖", realm = "天池",
        accessionKind = "LawfulAccession", dynastyGeneration = 1, statsKnown = false
    });
    ledger.records.Add(new ReignRecord
    {
        seq = 2, year = 130, fromId = 1L, toId = 2L, toName = "太宗", realm = "天池",
        accessionKind = "LawfulAccession", dynastyGeneration = 2, statsKnown = false
    });
    ledger.records.Add(new ReignRecord
    {
        seq = 3, year = 160, fromId = 2L, toId = 3L, toName = "玄晶", realm = "玄晶",
        accessionKind = "DynastyFounded", dynastyGeneration = 1, statsKnown = false
    });

    string plain = ChronicleExport.BuildPlainText(ledger);
    Check(plain.Contains("历朝：2 朝"), "preamble counts dynasties: " + plain);
    Check(plain.Contains("本朝：玄晶"), "preamble names the current dynasty");
    Check(plain.Contains("前朝　天池"), "export marks the old dynasty");
    Check(plain.Contains("本朝　玄晶"), "export marks the current dynasty");
    Check(plain.Contains("第 一 任") && plain.Contains("第 一 任", StringComparison.Ordinal),
        "each dynasty restarts its reign ordinal");
}
```

> 最后一条只证明「有第一任」；若要精确证明两朝都从第一任起，加一个计数辅助 `CountOccurrences(plain, "第 一 任") == 2`（放在测试文件内，不引生产代码）。

- [ ] **Step 2：跑失败**

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-ledger.ps1
```

预期：`preamble counts dynasties` 失败。

- [ ] **Step 3：改 `ChronicleExport.cs`**

`AppendPreamble` 加两行：

```csharp
List<DynastyEpoch> epochs = DynastyEpochs.Build(pLedger);
DynastyEpoch current = epochs.Count > 0 ? epochs[epochs.Count - 1] : null;
AppendItem(pText, pMarkdown, "历朝：" + (epochs.Count == 0 ? "失载" : epochs.Count + " 朝"));
AppendItem(pText, pMarkdown, "本朝：" + (current == null
    ? "失载"
    : current.realm + "（第 " + current.startYear + " 年起，主 " + current.Rulers + " 人）"));
```

`AppendReigns` 加朝段与每朝重置任序：

```csharp
List<DynastyEpoch> epochs = DynastyEpochs.Build(pLedger);
int epoch_index = 0;
int ordinal = 0;
for (int i = 0; i < records.Count; i++)
{
    ReignRecord record = records[i];
    if (record == null) continue;

    while (epoch_index < epochs.Count && i >= epochs[epoch_index].end) epoch_index++;
    DynastyEpoch epoch = epoch_index < epochs.Count ? epochs[epoch_index] : null;

    if (epoch != null && i == epoch.start)
    {
        ordinal = 0;
        AppendItem(pText, pMarkdown, "—— " + (epoch.current ? "本朝" : "前朝")
            + "　" + epoch.realm + "（第 " + epoch.startYear + " 年起）——");
    }

    ordinal++;
    AppendHeading(pText, pMarkdown, 3, "第" + ChronicleEvents.CountText(ordinal) + "任　" + NameOf(record.toName));
    // 以下行保持原样
}
```

删除原来的 `int ordinal = 0;` 与 `ordinal++;`（已在上面的循环里）。

`MarkerText` 区分改朝与篡位：

```csharp
if (pRecord.accessionKind == "DynastyFounded") marks.Add("改朝");
else if (pRecord.degree == (int)KinDegree.Unrelated) marks.Add("篡位");
```

- [ ] **Step 4：跑绿**

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-ledger.ps1
```

预期：新用例 PASS；原导出用例的 `Contains` 断言不回退。

- [ ] **Step 5：提交**

```bash
git add Code/Debug/ChronicleExport.cs Tools/ledger-sim/ChronicleExportCases.cs
git commit -m "D104 导出：本纪按朝分段"
```

---

### Task 7：全量校验与实机验收

**Files**
- Modify: `docs/HANDOVER.md`（状态/下一步）
- Modify: `docs/CHECKLIST_INGAME.md`（验收项）
- Modify: `docs/reference/CHRONICLE_DATA.md`（朝纪与名号池口径）
- Modify: `docs/reference/2026-11-08-country-history-plan.md`（只加一段依赖说明；该文件由 D103 会话持有，先协调）
- Modify: `docs/DECISIONS.md`（若 Task 0 已写 D104，这里只补「实施结果」）

- [ ] **Step 1：全量校验**

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/run-checks.ps1
```

预期：build 0 error / 0 warning；succession-sim 全绿；ledger-sim 全绿；assets OK；name-quality PASS；architecture 0 违例。

- [ ] **Step 2：实机矩阵（save16 已有多朝，可回溯验证）**

1. 读 save16 → 打开国家页「传承纪略」：默认只列本朝；头部「本朝 N 任」；卷首 `第 N 朝`、`本朝 N 年`，不是 500 年。
2. 点「全史」：出现「前朝 · 旧国号」「本朝 · 新国号」分组；每朝卷次从一重起；前朝末王的「在位」止于新朝太祖即位年，不是当前年。
3. 打开本纪：标题为本朝国号 + 本纪；工具条「全史」可切换；全史标题为国名 + 国史。
4. 在活局触发一次改朝（或读一个改朝后的档）：新太祖的庙号必须是「太祖」，不是「高祖」；新年号不占前朝已用号；前朝末王的谥号从前朝池定。
5. 保存 → 读档：朝界不变；没有新增 JSON 字段；旧档不被重写。
6. 旧档（P5 前）读入：朝界能推就推、推不出显示一朝；不崩、不警告刷屏。
7. 打开 D103 国家史（若已落地）：`DynastyChanged` 数与 `DynastyEpochs` 朝数一致；没有任何 `Ended`。

- [ ] **Step 3：文档更新**

`docs/reference/CHRONICLE_DATA.md` 加「朝纪」一节：

```markdown
## 朝纪（D104）

朝界不落盘，由 `DynastyEpochs` 从 `ReignRecord.accessionKind` 派生：
P5 起 `DynastyFounded` 即新朝；P5 前旧档按 `degree == Unrelated && !sameClan && dynastyGeneration <= 1 && !restored` 推。
`DynastyScope` 只决定显示范围（本朝/全史），不改变账本。
名号池（年号/庙号/谥号）按朝区间取用；跨朝不继承已用名号。
`CountryEventKind.DynastyChanged` 是国家史事件，不是朝界来源。
```

`docs/HANDOVER.md` 的「当前状态」加一行：

```markdown
- 2026-11-08：D104 改朝断代已实现（待实机）。本纪/传承页默认本朝；全史保留前朝；名号池按朝重置。见 `docs/reference/2026-11-08-dynasty-epoch-plan.md`。
```

`docs/CHECKLIST_INGAME.md` 追加上述 7 条实机项。

- [ ] **Step 4：提交**

```bash
git add docs/HANDOVER.md docs/CHECKLIST_INGAME.md docs/reference/CHRONICLE_DATA.md docs/reference/2026-11-08-country-history-plan.md
git commit -m "D104 文档与实机验收单"
```

---

## 五、与 D103 国家史的关系（单一事实源）

| 事项 | 归属 | 规则 |
|---|---|---|
| 朝界 | `DynastyEpochs` | 唯一结构来源；本纪、传承页、国家史、导出都读它 |
| 改朝事件 | `CountryEventKind.DynastyChanged` | 国家史的事件记录；在 `SuccessionEffects.Install` 改朝事务内写一次；不得反向当朝界 |
| 国家终结 | `CountryEventKind.Ended` | 只由 `KingdomManager.removeObject` 写；改朝绝不写 |
| 国家档案 | `CountryRecord` | 继续记 `foundedYear`（国祚起点）、`lastName`、`nameHistory`；不新增 `dynastyIndex` |
| 国家史 UI | D103 阶段 F | 默认落在本朝；朝代时间轴用 `DynastyEpochs`；前朝通过时间轴切换；「本朝 N 年」与「国祚 N 年」并列 |

D103 的 `CountryLifecycleRoundTrip` 已经断言「a dynasty change does not end the country」。本计划不改变这条，只补上「朝代断代」这一层。

---

## 六、测试与验收清单

### 6.1 ledger-sim（真实账本）

- [ ] 改朝切朝：2 朝，边界下标、startYear、endYearExclusive、realm、current 全对。
- [ ] 旧档推导：同族入继不切，异姓无共同祖先切，`inferred=true`。
- [ ] 复辟/兄终弟及不切。
- [ ] 存读往返后朝界不变。
- [ ] 名号池：两朝各有太祖；新朝年号池只含本朝；前朝末王在自己池里定谥。
- [ ] 报告：本朝范围 2 行、卷次 1..2、`spans`/`dynastyYears`/`dynastyIndex` 正确；全史 5 行（含补录）、分组边界正确；`past_rulers` 在多朝本朝视图不出现。
- [ ] `ChronicleExport`：卷首「历朝/本朝」、每朝第一任重起、改朝标记。

### 6.2 Tools/sim（纯文本）

- [ ] `DynastyStats` 单朝等于旧 `Stats`。
- [ ] `DynastyStats` 多朝输出「第 二 朝 … 本朝 十二 年」。
- [ ] `AllStats` 输出「历 三 朝　主 二十　年 三百」。

### 6.3 实机（见 Task 7）

- [ ] save16 回溯：本朝默认、全史可查、前朝末王止于改朝年。
- [ ] 活局改朝：新太祖、新年号、前朝谥号、卷次重置。
- [ ] 存读档：朝界不变、旧档不重写。
- [ ] D103 国家史：`DynastyChanged` 与朝数一致、无 `Ended`。

---

## 七、触及文件

| 层 | 文件 |
|---|---|
| 朝纪 | `Code/Debug/DynastyEpochs.cs`（新） |
| 名号 | `Code/Debug/ReignTitling.cs`、`Code/Debug/LineageLedger.cs`（仅 `FreezeDeath` 两行） |
| 报告/UI | `Code/Debug/LineageReport.cs`、`Code/UI/ChronicleWindow.cs`、`Code/UI/KingdomLineageTab.cs` |
| 导出/文本 | `Code/Debug/ChronicleExport.cs`、`Code/Utils/ChronicleText.cs` |
| 测试 | `Tools/ledger-sim/DynastyEpochCases.cs`（新）、`Program.cs`、`LedgerSim.csproj`、`GameStubs.cs`、`TitlingCases.cs`、`ChronicleExportCases.cs`、`Tools/sim/ChronicleTextSim.cs` |
| 本地化 | `Locales/ch.json`、`Locales/cz.json` |
| 文档 | `docs/PATRIARCHAL_CONSTITUTION.md`、`docs/DECISIONS.md`、`docs/HANDOVER.md`、`docs/CHECKLIST_INGAME.md`、`docs/reference/CHRONICLE_DATA.md`、`docs/reference/2026-11-08-country-history-plan.md` |

---

## 八、风险与未决项

| 风险 | 处置 |
|---|---|
| D103 v9 WIP 与 `LineageLedger.cs` 并发 | 本计划不碰 DTO/集合；只改 `FreezeDeath` 两行。提交时 `git add -p` / `hash-object` 只收自己的 hunk；ledger-sim 基线先等 D103 修绿 |
| P5 前旧档朝界误判 | 只用 `degree == Unrelated && !sameClan && dynastyGeneration <= 1 && !restored`；推不出视作一朝；加 `inferred` 标记，不在 UI 伪装成确定事实 |
| 复辟 + `DynastyFounded` 冲突 | `restored` 优先，不切朝；若内核坚持改朝，记 `[CN_Lineage]` 日志，后续单独立案 |
| 400 条裁剪 | 当前朝太祖不会被裁（裁的是最早记录）；若未来单朝超 400 任，再考虑落盘 `dynastyStartYear`，本计划不做 |
| `past_rulers` 补录串朝 | 多朝本朝的默认视图不显示补录；全史把它放在最前，标「原版补录」；单朝旧档保持现行为 |
| UI 工具条多一颗按钮 | 960 设计宽度足够；实机确认不挤「导出本纪」；窄屏按 `UiTextFit` 截断 |
| 本地化键漏配 | `validate-assets.ps1` 拦截；繁简两套同键同上 |
| 导出文件名变化 | 新文件名带 `_本朝` / `_全史` 后缀，不覆盖旧文件；旧文件仍可读 |
| 国家史 `DynastyChanged` 重复 | 只允许 `SuccessionEffects.Install` 的改朝事务写一次；`DynastyEpochs` 不写事件；国家史只读 |
| 旧档 JSON 被改写 | 本计划不新增字段、不改 `version`；`Load/Save` 行为不变；验收时对比读写前后 JSON |

---

## 九、执行顺序与回滚

- 顺序：0 → 1 → 2 → 3 → 4、5 可并行 → 6 → 7。
- 每个 Task 独立提交，失败只回滚该 Task。
- Task 1 是纯新增文件，回滚零风险；Task 2 改 `ReignTitling`/`FreezeDeath`，回滚后名号池恢复旧行为；Task 3 改报告，回滚后 UI 回到整表；Task 4/5 是 UI，回滚不影响账本；Task 6 是导出，回滚不影响游戏内。
- 实机验收前不要把「待实机」写成「完成」；`docs/HANDOVER.md` 的状态按 AGENTS.md 开头「代码原则」第 6 条写。

---

## 十、待用户确认

1. **改朝=前朝亡、国家不灭**：本计划按宪法 11.9 / D103 的口径，前朝标「已亡」，Kingdom 实体保留。是否同意？
2. **本纪默认本朝 + 全史切换**：默认只显示本朝；前朝在全史里可查。是否同意？
3. **名号池按朝重置**：新朝太祖重新用「太祖」，年号/谥号池一朝一清。是否同意？
4. **旧档只推不写**：不重写 JSON，推不出就当一朝。是否同意？

确认后从 Task 0 开始；未确认前只保留本计划，不改代码。
