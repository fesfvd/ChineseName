# 改朝断代（D104）交接说明

| 项 | 值 |
|---|---|
| 状态 | **待接手 / 未实施**。交出方只写了方案，未改任何代码、未提交 |
| 接手方 | 正在实施 `docs/reference/2026-11-08-country-history-plan.md`（D103 国家史）的会话 |
| 详细实施方案 | `docs/reference/2026-11-08-dynasty-epoch-plan.md`（含逐任务代码与测试） |
| 交出日期 | 2026-11-08 |
| 用户原话 | 「改朝换代是直接继承了原先国家的君主本纪和国家历史，直接有了 300 年历史。改朝换代应该是这个国家就直接换从头开始纪年了。断代了，就是亡国了。」 |

---

## 一、为什么交给 D103 会话

D104 和 D103 是同一件事的两层，分开做会重复判断「是不是改朝」：

- **D103 国家史**：管 `CountryRecord` / `CountryEvent` / 往昔之国 / 国家史 UI；已经有 `CountryEventKind.DynastyChanged`。
- **D104 改朝断代**：管「本纪、传承纪略、国史视图按朝切分；新朝纪年与名号池从头起算」。
- 两者都读 `ReignRecord.accessionKind`、都关心 `DynastyFounded`。D104 的 `DynastyEpochs` 正好可以当 D103 国家史时间轴的结构源；由同一个会话做，只需一次判断、一份事实。

**建议顺序：先把 D103 的 v9 收尾并跑绿，再接 D104。** D104 不新增 DTO 字段、不升版本，但要在 `LineageLedger.FreezeDeath` 改两行；等 D103 的 `LineageLedger.cs` 改动落定后再动，冲突最小。

---

## 二、用户要的结果

1. 改朝后，新朝的**本纪**从卷之一重新起，不再显示前朝 300 年。
2. 新朝的**传承纪略 / 国史**默认只显示本朝；前朝另卷可查，但不得并入本朝卷次、世次、任数、卷首统计。
3. 新朝的**纪年**从太祖即位年重新起算（本朝 N 年），不是世界年的 300 年。
4. 新朝的**名号池**重新计：新太祖必须能拿到「太祖」，年号/谥号不被前朝占位。
5. **国家不灭**：WorldBox 的 Kingdom id、城池、人口、氏族保留；亡的是前朝。不得把改朝记成 `CountryEventKind.Ended`。

---

## 三、建议口径（先与用户确认）

| # | 议题 | 建议值 |
|---|---|---|
| D104-a | 朝界 | `accessionKind == "DynastyFounded"`；P5 前旧档按 `degree == Unrelated && !sameClan && dynastyGeneration <= 1 && !restored` 推；推不出视作一朝 |
| D104-b | 本纪默认 | 只列本朝 |
| D104-c | 前朝 | 全史视图保留，分组标题「前朝（已亡）」「本朝」，卷次每朝重置 |
| D104-d | 纪年 | 太祖即位年为元年；卷首「本朝 N 年」「第 N 朝」；元年算一年 |
| D104-e | 名号池 | 年号、庙号、谥号按朝区间取用；前朝已用不占新朝位子 |
| D104-f | 国家 | 不换 id、不销毁、不记 `Ended`；改朝只记 `DynastyChanged` |
| D104-g | 旧档 | 不重写 JSON；读取时派生朝界 |

> 用户已经明确「要断代」；第 1–4 条只是把「断代」落成可实现的规则，建议开工前用一句话向用户确认，然后先改宪法 §11.12（v1.6）与 `docs/DECISIONS.md` D104，再动代码。

---

## 四、和 D103 的边界（重要，别做重）

| 事项 | 归属 | 规则 |
|---|---|---|
| 朝界结构 | **D104 `DynastyEpochs`** | 唯一事实源；从 `ReignRecord` 派生，不落盘 |
| 改朝事件 | **D103 `CountryEventKind.DynastyChanged`** | 国家史事件；在改朝事务内写一次；不得反向充当朝界来源 |
| 国家终结 | **D103 `CountryEventKind.Ended`** | 只由 `KingdomManager.removeObject` 写；改朝绝不写 |
| 国家档案 | **D103 `CountryRecord`** | 继续记 `foundedYear`、`lastName`、`nameHistory`；**不要**加 `dynastyIndex` / `dynastyList` |
| 国家史 UI | **D103 阶段 F** | 默认落本朝；朝代时间轴用 `DynastyEpochs`；「国祚 N 年（历 K 朝）· 本朝 N 年」并列显示 |
| 本纪/传承页 | **D104** | 默认本朝；全史切换；卷次每朝重置 |

**不要做的事**：

- 不要为了 D104 给 `LedgerFileDto` 加字段或升 v10。`accessionKind` 已经是改朝事实，派生足够。
- 不要把 `CountryRecord` 扩成「朝代列表」。国家史时间轴读 `DynastyEpochs.Build(ledger)` 即可。
- 不要让 `DynastyChanged` 和 `DynastyEpochs` 各算一套朝界。两者在 `DynastyFounded` 交接处必须一致；事件只做显示/叙述。
- 不要在 D103 的 `CountryLifecycleRoundTrip` 里把改朝改成 `Ended`。那条用例已经钉死「a dynasty change does not end the country」。

---

## 五、实施顺序（详细代码见 D104 计划）

| 任务 | 内容 | 主要文件 | 验收 |
|---|---|---|---|
| 0 | 规则与决策：宪法 §11.12（v1.6）、DECISIONS D104 | `docs/PATRIARCHAL_CONSTITUTION.md`、`docs/DECISIONS.md` | 用户确认口径 |
| 1 | 派生朝纪 `DynastyEpochs` / `DynastyScope` + ledger-sim 用例 | `Code/Debug/DynastyEpochs.cs`（新）、`Tools/ledger-sim/DynastyEpochCases.cs`（新）、`Program.cs`、`LedgerSim.csproj` | 切朝、旧档推导、复辟不切、存读往返 |
| 2 | 名号池按朝重置 | `Code/Debug/ReignTitling.cs`、`LineageLedger.cs`（仅 `FreezeDeath` 两行） | 两朝各有太祖；新朝年号池只含本朝 |
| 3 | `LineageReport` 本朝/全史取数 | `LineageReport.cs`、`GameStubs.cs`、`LedgerSim.csproj` | 本朝只 2 行、全史含补录、卷次重置、`spans/dynastyYears` 正确 |
| 4 | 本纪窗口：默认本朝 + 全史切换 + 朝代分组 | `ChronicleWindow.cs`、`ChronicleText.cs`、`ChronicleTextSim.cs`、`Locales/*` | 本纪/国史标题、卷首统计、分朝标题 |
| 5 | 传承页：范围切换 + 分朝标题 | `KingdomLineageTab.cs`、`Locales/*` | 头部「本朝 N 任 / 历代 N 任」、全史分组 |
| 6 | ledger-only 导出分朝 | `ChronicleExport.cs`、`ChronicleExportCases.cs` | 卷首「历朝/本朝」、每朝第一任重起 |
| 7 | 全量校验 + 实机 + 文档 | `docs/HANDOVER.md`、`docs/CHECKLIST_INGAME.md`、`docs/reference/CHRONICLE_DATA.md` | `run-checks` 全绿、save16 回溯、活局改朝 |

详细代码、测试断言、逐文件改动见 `docs/reference/2026-11-08-dynasty-epoch-plan.md`。本交接文档不重复代码。

---

## 六、关键设计（一页纸）

### 6.1 朝界

```csharp
// P5 起：只认账本写下的改朝事实
if (!string.IsNullOrEmpty(pRecord.accessionKind))
    return pRecord.accessionKind == "DynastyFounded";

// P5 前旧档：退回旧代码实际重算世次的条件
return !pRecord.restored
    && pRecord.degree == (int)KinDegree.Unrelated
    && !pRecord.sameClan
    && pRecord.dynastyGeneration <= 1;
```

### 6.2 朝纪视图

```csharp
internal sealed class DynastyEpoch
{
    public int index;              // 第几朝
    public int start;              // records 起始下标
    public int end;                // records 结束下标（不含）
    public int startYear;          // 太祖即位年
    public int endYearExclusive;   // 下一朝即位年；-1 = 本朝
    public bool current;
    public bool inferred;          // 旧档推导
    public string realm;
}
```

`Duration(currentYear) = endYearExclusive > 0 ? endYearExclusive : currentYear + 1 - startYear`，最小 1。

### 6.3 取数与显示

- `LineageReport.Build(kingdom, out summary, DynastyScope.Current)`：只铺当前朝；`volume` 从 1 起；`past_rulers` 在多朝本朝视图不显示。
- `LineageReport.Build(..., DynastyScope.All)`：全史 + 分朝标题；每朝 `volume` 重置。
- `ReignTitling.UsedEras/UsedTemples/UsedPosthumous(ledger, start, end)`：按朝区间取池；`Grant` 跨朝时上一任用前朝池、新君用本朝池。
- `ChronicleWindow`：默认 `Current`；工具条「全史/本朝」切换；全史在每朝首任前插「前朝 · 国号」「本朝 · 国号」标题。
- `KingdomLineageTab`：页脚「范围：本朝 / 历代全史」；头部计数「本朝 N 任 / 历代 N 任」。
- `ChronicleExport`：卷首「历朝/本朝」；`AppendReigns` 每朝首任前插朝名、任序重置。

---

## 七、测试与验收

### 7.1 ledger-sim（真实账本）

- [ ] 改朝切朝：边界下标、`startYear`、`endYearExclusive`、`realm`、`current` 全对。
- [ ] 旧档推导：同族入继不切，异姓无共同祖先切，`inferred=true`。
- [ ] 复辟 / 兄终弟及不切。
- [ ] 存读往返后朝界不变。
- [ ] 两朝各有太祖；新朝年号池只含本朝；前朝末王在自己池里定谥。
- [ ] 本朝报告只出本朝；全史含补录；`spans` / `dynastyYears` / `dynastyIndex` 正确。
- [ ] `ChronicleExport` 卷首与分朝标题正确、每朝第一任重起。

### 7.2 Tools/sim（纯文本）

- [ ] `DynastyStats` 单朝等于旧 `Stats`。
- [ ] `DynastyStats` 多朝输出「第 二 朝 … 本朝 十二 年」。
- [ ] `AllStats` 输出「历 三 朝　主 二十　年 三百」。

### 7.3 实机

- [ ] 读 save16（已有多朝）→ 本纪默认只列本朝；卷首「第 N 朝」「本朝 N 年」，不是 500 年。
- [ ] 点「全史」→ 前朝/本朝分组；前朝末王「在位」止于改朝年，不是当前年。
- [ ] 活局改朝 → 新太祖是「太祖」，不是「高祖」；新年号不占前朝号；前朝末王谥号从前朝池定。
- [ ] 保存/读档 → 朝界不变；旧档 JSON 不被重写。
- [ ] P5 前旧档 → 能推就推，推不出显示一朝；不崩、不刷警告。
- [ ] D103 国家史 → `DynastyChanged` 数与 `DynastyEpochs` 朝数一致；没有 `Ended`。

---

## 八、已知坑与并发注意

| 坑 | 处置 |
|---|---|
| `LineageLedger.cs` 正被 D103 v9 WIP 修改 | D104 只改 `FreezeDeath` 两行；等 D103 收尾后再动；提交时 `git add -p` / `hash-object` 只收自己的 hunk |
| ledger-sim 基线可能仍有 1 条失败（D103 `event id continues from the loaded maximum`） | 先由 D103 修绿，再跑 D104 用例；不要把 D103 的失败算进 D104 |
| `LineageReport.cs` 尚未链接进 ledger-sim | Task 3 加链接与替身：`LeaderEntry`、`KingdomData.past_rulers/royal_clan_id`、`World.clans/ClanCollection`、`Date.getYearsSince`、`UnityEngine.Debug` |
| `MAX_RECORDS = 400` 裁剪 | 当前朝太祖不会被裁（裁最早记录）；单朝超 400 任再考虑落盘，本计划不做 |
| `past_rulers` 补录串朝 | 多朝本朝视图不显示；全史放最前标「原版补录」；单朝旧档保持现行为 |
| 复辟 + `DynastyFounded` 冲突 | `restored` 优先，不切朝；若内核坚持改朝，记 `[CN_Lineage]` 日志，后续单独立案 |
| UI 工具条多一颗按钮 | 960 设计宽度足够；实机确认不挤「导出本纪」；窄屏按 `UiTextFit` 截断 |
| 本地化键漏配 | `validate-assets.ps1` 拦截；繁简两套同键同上 |
| 导出文件名变化 | 新文件带 `_本朝` / `_全史` 后缀，不覆盖旧文件 |

---

## 九、交出方当前状态（避免重复劳动）

- **已写**：`docs/reference/2026-11-08-dynasty-epoch-plan.md`（详细方案，含逐任务代码与测试）。
- **未做**：没有改任何代码；没有改 `docs/reference/2026-11-08-country-history-plan.md`；没有提交。
- **未跟踪文件**：`docs/reference/2026-11-08-dynasty-epoch-handoff.md`（本文）与
  `docs/reference/2026-11-08-dynasty-epoch-plan.md`（详细方案），`git status` 里都是 `??`。接手方可以：
  1. 保留并提交，作为 D104 的实施依据；
  2. 或把要点并入 D103 计划后删掉，保持 `docs/reference/` 只有一份计划。
- **已确认的 D103 事实**（来自工作树，接手方应自行复核）：`CountryRecord/CountryEvent` 已在 `LineageLedger.cs`；`CountryHistoryCases.cs` 已覆盖建国/改名/改朝/终结/裂国/城转属/裁剪/换世界；`CountryLifecycleRoundTrip` 断言改朝不终结国家。

---

## 十、接手第一步

1. 读 `docs/reference/2026-11-08-country-history-plan.md`，确认 D103 当前阶段与剩余任务。
2. 读本文第三、四节，向用户确认 D104 口径（本朝默认 / 全史保留 / 名号池按朝 / 旧档只推不写）。
3. 等 D103 v9 跑绿、`LineageLedger.cs` 稳定后，按 `2026-11-08-dynasty-epoch-plan.md` 从 Task 1 开始。
4. 每完成一个 Task 跑 `scripts/verify-ledger.ps1`；UI Task 跑 `verify-build.ps1` + `validate-assets.ps1`；最后跑 `run-checks.ps1`。
5. 实机验收前不要写「完成」，按 `AGENTS.md` 开头「代码原则」第 6 条写「待实机」。
