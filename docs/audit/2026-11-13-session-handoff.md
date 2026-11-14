# 2026-11-13 晚间会话交接：审查 + 两个 blocker + 23 项修复

> 用途：把本会话（2026-11-13 21:30–22:40，Asia/Hong_Kong）做的事情完整交给另一个会话接手。
> 读者是下一个 agent，不是玩家。所有结论都标了证据；没有实机验证的地方明确写了「待实机」。

## 0. 一页纸

| 项 | 内容 |
|---|---|
| 仓库 / 分支 | `E:/Game/WorldBox.God.Simulator/Mods/ChineseName`，`chore/batch-save-20261109` |
| 时间窗 | 2026-11-13 21:30–22:40（HKT） |
| 提交状态 | **未 commit / 未 push / 未打包**；改动全在工作树 |
| 门禁结果 | `run-checks` **EXIT=0，all checks passed**（日志 `_tmp/run-checks-20261113-auditfix2.log`） |
| 实机状态 | **完全没进游戏**，16 条待验收见 `docs/CHECKLIST_INGAME.md` §61 |
| 任务卡 | `.workbuddy/tasks/T-20261113-016.md`（B1/B2）、`T-20261113-017.md`（23 项） |
| 审查报告 | `docs/audit/2026-11-13-evening-review.md`（分级 findings 原始清单，末尾有「已裁决」「已修复」两段） |

一句话：本会话把 2026-11-13 18:00 之后的未提交更新审了一遍，修掉 2 个 blocker 和全部 23 条 should-fix / nit，
同步改了宪法（v1.21）、DECISIONS（D154–D159）、HANDOVER、实机清单，并在推演工程侧补了 3 处链接以绕开并行会话造成的编译失败。

## 1. 本会话做了哪三段工作

1. **审查**（只读）：派出 3 个只读 subagent（账本线、规则线、UI 线）+ 自己读码与原版反编译对证，
   产出 `docs/audit/2026-11-13-evening-review.md`：2 blocker / 9 should-fix / 14 nit。
2. **T-016：修两个 blocker**（用户裁决 m00423「孙恒在外孙前  B1+B2」）：
   - B1 状态行四态 tooltip 永不出现 → 1 行修好；
   - B2 旧档同父异母兄妹可成婚 → 纯逻辑补距离记录；
   - 同时把「孙恒在外孙前」写进宪法 11.24 与 D154（口径文本，不动代码）。
3. **T-017：修剩余 23 条**（用户指令 m00527「继续修复」）：S1–S9、N1–N14 全部落地。

## 2. 改动清单（按层，含行号与理由）

行号是 2026-11-13 22:40 时的状态。**改动前请重新读文件**——并行会话也在动同一批文件（见 §5）。

### 2.1 规则 / 纯逻辑 / 称谓

| 文件:行 | 改了什么 | 为什么（审查项） |
|---|---|---|
| [Code/Utils/MarriageRuleCore.cs:197-203](../../Code/Utils/MarriageRuleCore.cs#L197-L203) | `UpOf` 遇「共同父/母的 id 不在谱里」时不再只标 incomplete，仍 `distances[parent] = distance + 1` | **B2**：旧档缺节点 → 交集空 → Unknown → 8.7.4 放行，同父异母兄妹可成婚 |
| [Code/Utils/KinshipCore.cs:593-631](../../Code/Utils/KinshipCore.cs#L593-L631) | `DescendantName` / `DescendantTerm` 增第三参 `pMaternal`（默认 false）；经女后代一律 `"外" + 基词`（外孙 / 外曾孙）；`BuildTerm`(:472) 显式传 false | **S7**：外孙被叫成「孙」，与宪法 11.24.3「经女者称外」不符 |
| [Code/Utils/KinAddress.cs:85](../../Code/Utils/KinAddress.cs#L85) / [:186](../../Code/Utils/KinAddress.cs#L186) / [:222](../../Code/Utils/KinAddress.cs#L222) / [:299](../../Code/Utils/KinAddress.cs#L299) | `DescendantStep.maternal`；`CollectDescendants` 传 `IsMaternal(distance, parentId)`；新增 `IsMaternal`（distance≤1 false，==2 看父性别，>2 继承父步） | 同上：世系图卡片要显示「嫡五外孙」 |
| [Code/Utils/KinAddress.cs:292](../../Code/Utils/KinAddress.cs#L292) | 房序键里排行 `"D2"` → `"D4"` | **S8**：同代 ≥100 人时 `ToString("D2")` 溢出，整排行序按字符串比错乱 |
| [Code/Utils/ClanSweepCore.cs:114-127](../../Code/Utils/ClanSweepCore.cs#L114-L127) | `IsLegitFounder` 增第五参 `pFounderCannotFound`；`Provisional` 提前挡掉（在 `pFounderId > 0` 分支之前） | **S9**：太祖死在立族前 → 该国永久无根族，此后每代都是无族野人 |
| [Code/Lineage/PatriarchalSystem.cs:2057-2082](../../Code/Lineage/PatriarchalSystem.cs#L2057-L2082) | `IsLegitFounder(Actor)` 计算并传第五参；命中补立时打日志「太祖未立族，由现任国王补立根族」 | 同上 |
| [Code/Lineage/PatriarchalSystem.cs:2088-2095](../../Code/Lineage/PatriarchalSystem.cs#L2088-L2095) | 新增 `CannotFoundAnyMore(founderId, kingdom)`：太祖 null / 已亡 / 无国 / 不在本国 才算「再也不能立族」 | 防止太祖还活着就被别人抢立根族 |
| [Code/Lineage/PatriarchalSystem.cs:1043](../../Code/Lineage/PatriarchalSystem.cs#L1043) / [:1220-1228](../../Code/Lineage/PatriarchalSystem.cs#L1220-L1228) | 无宗子封锁按族每年至多解一次（`ChiefUnblockedThisYear`）；`ProcessDirtyClans` 每族 try/catch，异常记一次 warning 并把 id 放回队尾；`ResetWorldState`/`OnGameYear` 清这两个集合 | **N12**：一族抛异常会让当年剩余族全部跳过；`MarkClanDirty` 无条件解封锁会死循环 |

### 2.2 账本 / 持久化 / 补丁

| 文件:行 | 改了什么 | 为什么 |
|---|---|---|
| [Code/Debug/LineageLedger.cs:2130-2150](../../Code/Debug/LineageLedger.cs#L2130-L2150) | `ClanTies(long)` 的分家记录改由 `ClanRecord.parentClanId` 派生（年份 = `foundedYear > 0 ? foundedYear : firstSeenYear`），不再读 `_clanEvents` | **S2**：分家行原先从 800 条封顶的事件窗口派生，远古分家会消失；`parentClanId` 当时没有读者 |
| [Code/Debug/LineageLedger.cs:684](../../Code/Debug/LineageLedger.cs#L684) / [:2113-2120](../../Code/Debug/LineageLedger.cs#L2113-L2120) | `MAX_CLAN_TIES = 2000`；`TrimClanTies()` 超限丢最旧并重建 `_clanTieKeys` | **N6**：每对情侣每年一条 tie，往昔氏族关系区能长到几百行 |
| [Code/Debug/LineageLedger.cs:1087-1103](../../Code/Debug/LineageLedger.cs#L1087-L1103) | `Save` 返回 `bool`（只读 / 无目录 / 写盘失败 → false） | **S3**：原先 `void`，失败只 LogWarning，玩家看到「存档成功」却丢了一代谱系 |
| [Code/Debug/LineageLedger.cs](../../Code/Debug/LineageLedger.cs) 的 `EnsureClan`/`ObserveClans`/`RecordClanMarriage`/`FreezeClan` | 首行加 `if (ReadOnly) return;` | **N5**：只读态仍在改内存，只是 Save 时丢弃——白做且掩盖问题 |
| [Code/Lineage/GenealogyArchive.cs:52-59](../../Code/Lineage/GenealogyArchive.cs#L52-L59) | `Save` 透传 `bool` | S3 的调用链 |
| [Code/Patches/LineageLedgerPatch.cs:209-215](../../Code/Patches/LineageLedgerPatch.cs#L209-L215) | 账本写失败时 `ModClass.LogError`，文案点名存档槽与磁盘/权限 | **S3** 的可见面 |
| [Code/Patches/ClanEndPatch.cs:14](../../Code/Patches/ClanEndPatch.cs#L14) / [:43](../../Code/Patches/ClanEndPatch.cs#L43) | 删 `_pending_has_members` 与 Enforced 分支，固定记 `ClanEndKind.Extinct`；注释写清原版唯一调用点与将来并族必须显式 `CloseClan(…, Enforced)` | **S1**：`removeObject` 只在 `units.Count <= 0` 时触发，`Enforced` 从来不可达，并族/裁撤全被记成「绝嗣」 |
| [Code/Utils/SaveFileStampCore.cs:54](../../Code/Utils/SaveFileStampCore.cs#L54) | `WrittenAfter` 改判「时间戳不等（任一方向）即算写入」，长度变化兜底 | **S4**：时钟回拨 / 备份还原让 mtime 倒退时，账本被当成「地图没写」而整代丢失 |
| [Code/Constants/ClanEventKinds.cs](../../Code/Constants/ClanEventKinds.cs)（新，12 行）+ [Code/Debug/LineageReport.cs:920](../../Code/Debug/LineageReport.cs#L920) | `BranchSplit` 字面量收成常量，写/读/报表三处共用 | **N8**：`"BranchSplit"` 三处手写，改一处漏两处 |

### 2.3 UI / 文案

| 文件:行 | 改了什么 | 为什么 |
|---|---|---|
| [Code/UI/ClanIndexData.cs:190](../../Code/UI/ClanIndexData.cs#L190) / [:203](../../Code/UI/ClanIndexData.cs#L203) / [:242](../../Code/UI/ClanIndexData.cs#L242) | 新增共用 `ClanName` / `Span` / `PeakText`（peak≤0 → 「峰值未载」） | **S5** 峰值恒显「峰值 0 人」；**N3** Span/ClanName 在档案窗与目录各写一份 |
| [Code/UI/ClanIndexData.cs:124-125](../../Code/UI/ClanIndexData.cs#L124-L125) | `PeerName` 找不到族名时返回「族名未载」 | **N2** 原先把内部 `#id` 泄漏到界面 |
| [Code/UI/ClanIndexData.cs:162-165](../../Code/UI/ClanIndexData.cs#L162-L165) | `TotalMembers` 缓存加 `ReferenceEquals(_total_graph, archive)` 判据 | **N11** 换世界后 Revision 可能撞值，缓存串世界 |
| [Code/UI/ClanIndexTab.cs:255](../../Code/UI/ClanIndexTab.cs#L255) | 只读态空态改「账本只读：本档的氏族档案未能载入，档案文件仍完整」 | **N5** 的可见面：只读时原显示「尚无氏族档案」，玩家以为数据丢了 |
| [Code/UI/ClanIndexTab.cs:33](../../Code/UI/ClanIndexTab.cs#L33) / [:284](../../Code/UI/ClanIndexTab.cs#L284) | `NativeTopOffset < 0` 时按 `Clamp(视口高 × 0.18, 24, 120)` 兜底 | **N14** 取不到原生头高时内容盖住窗口插图 |
| [Code/UI/ClanArchiveWindow.cs:112](../../Code/UI/ClanArchiveWindow.cs#L112) / [:118-135](../../Code/UI/ClanArchiveWindow.cs#L118-L135) | 用共用 `Span`；峰值未观测写「未载」；终年 Stat 只留年份；已终族「现存」写 0 | S5 / **N1**（年份哨兵 -1 判据）/ **N4**（终年重复、已终族写「—」） |
| [Code/UI/ClanLineageCanvas.cs:364](../../Code/UI/ClanLineageCanvas.cs#L364) | `_countLabel.raycastTarget = true;` | **B1**：`Label()` 统一 raycastTarget=false，`UiRowTip` 靠同物体命中 → 四态 tooltip 永不出现 |
| [Code/UI/ClanLineageCanvas.cs:703](../../Code/UI/ClanLineageCanvas.cs#L703) | 手势守卫（`_dragging \|\| _pinching \|\| Time.unscaledTime < _suppressClickUntil`）移到 marker 分支之前 | **N13** 刚拖完/刚缩放时点「…」会误触展开 |
| [Code/UI/KingdomLineageTab.cs:20](../../Code/UI/KingdomLineageTab.cs#L20) | 过期注释改为「A4 裁决后不再逐行实例化原版 ui/KeyValueFieldStats」 | **N9** 注释与实现相反，误导后来者 |
| [Locales/cz.json](../../Locales/cz.json) + [Locales/ch.json](../../Locales/ch.json) | `cn_clan_index_tab_desc` 改「…（含存续与已亡）」；删孤儿键 `cn_clan_index_founded`；新增 `cn_clan_index_peak_unknown`、`cn_clan_index_readonly`；`cn_clan_index_peer_marriage` → 「通婚」；`cn_clan_index_no_relations` → 「通婚或分家记录」 | **S6** 说明写「已亡氏族」但目录列了活族；**N10** 孤儿键 |

### 2.4 推演工程（测试）

- [Tools/sim/MarriageRuleSim.cs](../../Tools/sim/MarriageRuleSim.cs)：+3 用例（共同父/母 id 不在谱 → Forbidden；中间代缺节点 → Unknown），`BuildMarriageTree` 加 6 个 BanNode。
- [Tools/sim/KinAddressSim.cs:59](../../Tools/sim/KinAddressSim.cs#L59) / [:85-89](../../Tools/sim/KinAddressSim.cs#L85-L89)：新增外孙种子；断言改 `Of(graph,36,7) == "嫡五外孙"`；新增「外曾孙仍在外家」。
- [Tools/sim/ClanSweepSim.cs:45-54](../../Tools/sim/ClanSweepSim.cs#L45-L54)：+4 条 5 参太祖用例（已亡·国王 true、已亡·非国王 false、仍可立族 false、Provisional·已亡 false）。
- [Tools/ledger-sim/PersistenceCases.cs:55](../../Tools/ledger-sim/PersistenceCases.cs#L55)：+「mtime 倒退仍算写入」用例。
- [Tools/ledger-sim/LedgerSim.csproj](../../Tools/ledger-sim/LedgerSim.csproj)：补链 `Code/Diagnostics/PerfProbe.cs`、`SlowWatch.cs`（`Condition="Exists(...)"`）与 `Code/Constants/ClanEventKinds.cs`；
  [LineageRulesStub.cs](../../Tools/ledger-sim/LineageRulesStub.cs) 补 `PERF_LOG`，[GameStubs.cs](../../Tools/ledger-sim/GameStubs.cs) 的 `UnityEngine.Debug` 补 `Log(object)`。**这三处是为并行会话的性能探针兜底，不是本会话的功能改动**（§5）。

### 2.5 文档与记录

- [docs/PATRIARCHAL_CONSTITUTION.md](../../docs/PATRIARCHAL_CONSTITUTION.md)：版本 1.17 → **1.21**；8.3.7 增「补立根族（v1.21）」；11.6 修订表加 1.21 行；11.24.3 增「经女者称外」；11.24.4 补 `IsMaternal`/`maternal`/D4；11.24.6 补锁项。
- [docs/DECISIONS.md](../../docs/DECISIONS.md)：**D154**（孙恒在外孙前）、**D155**（禁婚缺失父代证据计入距离）、**D156**（S1 只记绝嗣 / S2 分家由 parentClanId 派生）、**D157**（S3 Save 返 bool + LogError / S4 时间戳不等即写入）、**D158**（S9 补立根族）、**D159**（其余 18 项合并记录）；D152 边界段已改口指向 D154。
- [docs/HANDOVER.md](../../docs/HANDOVER.md)：规则版本 v1.21；静态校验行换 T-017 数据；§1.1 置顶 T-017 条目（删最旧一条 D150）；§1.2 未验收范围改 D144–D159 / §9–§61。
- [docs/CHECKLIST_INGAME.md](../../docs/CHECKLIST_INGAME.md)：新增 **§61**（16 条实机项）；§60 外孙那条改为指向 §61。
- [docs/audit/2026-11-13-evening-review.md](../../docs/audit/2026-11-13-evening-review.md)：末尾追加「已裁决（m00423）」「已修复（m00527）」两段。
- `.workbuddy/tasks/T-20261113-016.md`、`T-20261113-017.md`，`INDEX.md` 已用 `python Tools/scripts/task.py index` 重建。
- IDC：`work-20261113t133103z-68a450b3`、`work-20261113t140739z-07cefc35`、`work-20261113t142223z-41670812` 三条记录均已 closed/completed。

## 3. 接口与契约变化（最容易撞车的地方）

| 变化 | 兼容性 | 接手时要注意 |
|---|---|---|
| `LineageLedger.Save(string)` → `bool`；`GenealogyArchive.Save(string)` → `bool` | **不兼容**：`void` → `bool` 对调用方是源兼容的，但**返回值必须处理** | 新调用点请判 false 并报错；不要 `_ = Save(...)` 了事 |
| `ClanSweepCore.IsLegitFounder(authority, founderId, actorId, isKing, founderCannotFound = false)` | 源兼容（默认参） | 旧调用能编译但**语义变了**：Provisional 现在恒 false；旧用例若断言 Provisional 放行会红 |
| `KinshipRules.DescendantName(int, bool, bool = false)` / `DescendantTerm` | 源兼容 | 第三参 = 经女；不传就当父系，外孙又会被叫「孙」 |
| `ClanEndPatch` 不再产出 `Enforced` | 枚举值保留 | `ClanEndKind.Enforced` 仍是合法值，但只有「显式并族时自己调 `CloseClan`」才会出现 |
| `LineageLedger.ClanTies(long)` 分家来源改为 `ClanRecord.parentClanId` | 行为变化 | 不再依赖 `_clanEvents`；`RecordClanParent` 若没写，分家行就没了 |
| 宪法 **v1.21** / D154–D159 | 文档 | 改规则先改宪法，别再倒退版本号 |

## 4. 验证证据

```
pwsh -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/run-checks.ps1
```

结果（2026-11-13 22:20，日志 `_tmp/run-checks-20261113-auditfix2.log`）：**EXIT=0，all checks passed**

| 步骤 | 结果 |
|---|---|
| build（整树） | 0 error / 0 warning |
| succession-sim | **1407 通过 / 0 失败**（基线 1402，+5 条 B2 与外孙用例） |
| ledger-sim | **232 cases / 4297 assertions / 0 failures**（+1 条 mtime 用例） |
| naming-sim | 7858 |
| naming-runtime | 6 / 52290 / 15259 / 0 |
| assets | 563 库 / 42 文件 / 605 生成器，locales ch,cz OK |
| clan-size-text | OK（48 / 96 / 192） |
| realm-suffixes | explicit_unknown = 0 |
| name-quality | 0 error / 27 warning |
| vanilla-contract | **92 处一致** |
| architecture | 0 violations |

时效性：22:20 之后只有 `.idc/`、`.workbuddy/`、本文档在动，`Code/`、`Tools/`、`Locales/`、`docs/` 的规则文件没有新写入 → 这份证据覆盖当前树。
若你改了任何 `.cs`，请自己重跑；不要引用本文的结果当作你的证明。

单跑账本：`pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/verify-ledger.ps1`。

## 5. 跨会话注意事项（**接手前必读**）

1. **并行会话正在给账本加性能埋点**（`Code/Diagnostics/PerfProbe.cs`、`SlowWatch.cs`，2026-11-13 22:14 起）。
   它在 `LineageLedger.cs` 加了 `using Chinese_Name.diagnostics;` 与两处 `PerfProbe.Measure`（`Ledger.Diagnostic` / `Ledger.Save`），
   还把埋点铺进了 `ActorAgeNamePatch`、`SuccessionKernel`、`ClanFoundingPatch`、`PatriarchalSystem`（`Yearly.*`）、`LineageYearlyPatch` 等。
   这直接让 `ledger-sim` 编译失败（`error CS0234: 命名空间"Chinese_Name"中不存在类型或命名空间名"diagnostics"`），因为推演工程不编译 `Code/` 整树。
   **本会话的处置**：没改对方任何生产代码，只在 `Tools/ledger-sim/` 侧补链 `PerfProbe.cs`/`SlowWatch.cs` 与两个替身成员。
   对方若改用 `#if !LEDGER_SIM` 或自己补 csproj 链接，这 3 处可以回退。
2. **文件是混合编辑**：`LineageLedger.cs`、`PatriarchalSystem.cs`、`GenealogyArchive.cs`、`LineageYearlyPatch.cs` 同时含本会话与并行会话的改动。
   **不要整文件覆盖**，也不要 `git add` 整文件；按 hunk 取。
3. **别人的 WIP，本会话全程没动**：`Code/UI/CountryIndexTab.cs`、`介绍/index.html`、`_tmp/analyze/`、`_tmp/live-monitor/`、`_tmp/run-checks-20261113-allfix.log`。
4. 工作树规模（22:40）：`git status --porcelain` 约 73 modified / 309 untracked；`git diff --shortstat` 4606 insertions / 1403 deletions。
   这些数字含 11-12 与 11-13 白天的改动，**不全是本会话**。

## 6. 未验证 / 剩余风险

**未实机（重要）**：以上全部只过静态门禁。`docs/CHECKLIST_INGAME.md` §61 的 16 条要进游戏逐条看，
包括 tooltip 四态与触屏、旧档同父异母不再成婚、外孙称谓与房序、峰值未载、只读空态、补立根族、双击「…」、插图兜底。

剩余风险（都是已知取舍，不是漏改）：

1. `ClanEndKind.Enforced` 仍不可达：将来真做并族，必须在并族那一处显式 `LineageLedger.CloseClan(clan, ClanEndKind.Enforced)`，否则仍显示「绝嗣」。
2. `MAX_CLAN_TIES = 2000`：极长存档里最古老的通婚会滚出窗口（档案本身不裁）。
3. 补立根族只覆盖「太祖再也不能立族」；太祖记录指向仍在国的活人时故意不补，避免造出两个根。
4. `WrittenAfter` 放宽后，外部把同一份地图原样重写（mtime 变、内容不变）会多写一次账本——幂等，只是多一次 IO。
5. B2 只对「共同父/母 id 相同」生效；中间代整个缺失且无可比节点时仍判 Unknown（放行），见 D155 的边界说明。

## 7. 建议接手顺序

1. 读 `docs/HANDOVER.md` §一 与 §1.1 最新条目 → 本文 §2 挑你要动的层 → 重新读原文件确认行号。
2. 先跑一次 `Tools/scripts/run-checks.ps1` 确认基线仍是全绿（并行会话可能又改了东西）。
3. 进游戏按 `docs/CHECKLIST_INGAME.md` §61 验收，结果回写 HANDOVER 与卡片。
4. 若并行会话的 PerfProbe 要合入，检查 `Tools/ledger-sim/` 那 3 处补链是否还需要。
5. 并族功能上线时，同时改 `ClanEndPatch` 与 `ClanIndexData` 的终局文案，并补 `Enforced` 用例。

---

生成时间：2026-11-13 22:40（HKT）。本文档只描述本会话改动，不代替 `docs/HANDOVER.md` 的当前状态。