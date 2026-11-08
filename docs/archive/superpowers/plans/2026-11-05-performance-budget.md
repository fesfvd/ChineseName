# 性能预算与优化计划

> **版本**：1.0（2026-11-05）
> **缘起**：用户指示「性能优化也应该早点做，到后面打补丁可能会难；我们的机制结合原版运行逻辑，尽量让优化更好，原版本来就不算优化好。帧数太低就没有游戏体验」。
> **定位**：本文只谈性能；礼制见 docs/PATRIARCHAL_CONSTITUTION.md，观感见 docs/UI_DESIGN_SYSTEM.md。
> **状态**：v1.1（2026-11-05）。**P0 埋点已完成**（见第五章 P0 的「已完成」小节）；P1–P7 待做，每完成一项填附录 A 对应列。

---

## 一、目标与基线

| 项 | 数值 | 来源 |
|---|---|---|
| 目标帧率 | 60 fps（16.7 ms/帧），最低可接受 30 fps | 用户体验底线 |
| 我们要背的额外开销 | 每帧 < 1.5 ms；每游戏年 < 5 ms | 本文预算 |
| 基线存档 | save11：942 活人 / 122 族 / 8 王国（2 存活）/ 30 次继位 | 2026-11-05 审计 |
| 账本体量 | cn_lineage_ledger.json 2.2 MB（v4） | save11 |
| 已知原版弱点 | 单位列表全扫、每帧 UI 重建、MetaObject 脏缓存 | 反编译观察 |

原则：**我们只加常数级成本，绝不把 O(n) 放进每帧或每人每岁。** 任何 O(n) 全扫都必须有触发频率上限或缓存。

---

## 二、怎么测（先有尺子再改）

游戏里没有可用 Profiler，用三条自建通道：

1. **代码计时**：新增 ~~~Code/Diagnostics/PerfProbe.cs~~~（仅由 LineageRules.PERF_LOG 开关控制，默认关）。
   - ~~~PerfProbe.Begin("ReignSelect") / End()~~~，内部 Stopwatch；
   - 每 100 次或每超过阈值一次，写一行 ~~~[CN_PERF] Realm=... ms=... n=...~~~ 到 Player.log；
   - 零分配：不用字符串插值，用 StringBuilder 复用；关闭时全部 ~~~[Conditional]~~~ 掉。
2. **UI 帧采样**：面板打开时记录 Time.unscaledDeltaTime 滑窗（60 帧），关闭时输出平均/最差两行。
3. **存档计时**：GenealogyArchive.Save/Load 前后打点，写进同一日志。

日志位置：C:/Users/lz/AppData/LocalLow/mkarpenko/WorldBox/Player.log（不是游戏根目录）。

**基准脚本**：固定 save11 → 打开世系图 → 展开全卷 → 等 10 秒 → 关闭 → 导出日志，得到「打开/布局/滚动/保存」四组数。每次优化前后各跑一次，数字进本文附录。

---

## 三、预算表

| 场景 | 预算 | 超标处理 |
|---|---|---|
| 每帧（面板未打开） | < 0.2 ms | 说明有每帧钩子漏网，必须改成事件驱动 |
| 每帧（世系图/本纪打开） | < 2.0 ms | 布局缓存 + 虚拟化 |
| 每游戏年（全体 Actor.UpdateAge 回调合计） | < 0.5 ms / 1000 人 | 降频或合并钩子 |
| 单次王位/宗子继承 | < 5 ms | 候选收集与证明加缓存 |
| 单次建族/分宗 | < 15 ms | CountMembers 与迁移改增量 |
| 存档保存 | < 200 ms | 增量或压缩 |
| 存档加载（942 人） | < 1000 ms | 惰性建图 |
| 3000 节点绝嗣遍历 | < 30 ms | BFS visited + 邻接缓存 |

---

## 四、热点清单（已定位到行）

| # | 位置 | 触发 | 复杂度 | 风险 | 措施 |
|---|---|---|---|---|---|
| H1 | Code/Patches/ActorAgeNamePatch.cs:24/28（Actor.UpdateAge postfix） | 每人每年 | O(1) | 942 次/年，若里面做字符串或查表就爆 | 早退 + 零分配；把两件事合并到一个 postfix |
| H2 | Code/Patches/ClanFoundingPatch.cs:24/50（同一个 UpdateAge postfix） | 每人每年 | O(1)+偶尔 IO | 与 H1 重复挂载，各自早退 | 与 H1 合并为单一「年度结算」入口 |
| H3 | Code/Debug/LineageLedger.cs:392（foreach World.world.units） | 保存/统计 | O(n) | 若在 UI 刷新里调用会每帧全扫 | 确认调用点，只在保存/显式刷新时跑 |
| H4 | Code/Lineage/PatriarchalSystem.cs:363 / :825（units_only_alive） | 继承、分宗 | O(n) | 千人族可接受，万人族卡 | 改 ClanRegistryIndex 增量索引 |
| H5 | Code/Lineage/PatriarchalSystem.cs:357 / :415（royal.units） | 继承 | O(族规模) | 皇族大时慢 | 同上 |
| H6 | Code/Utils/KinUtils.cs:210（pClan.units） | 命名/收族 | O(族规模) | 懒加载会触发脏缓存重建 | 用缓存计数，不直接读 units |
| H7 | Code/UI/ClanLineageCanvas.cs:292（pClan.units） | 打开世系图 | O(族规模) | 每次打开全建节点 | 节点池 + 分帧构建 |
| H8 | Code/UI/ClanHistoryTab.cs:1072（pClan.units） | 切页 | O(族规模) | 每次重建行 | 行池 + 只重建变化行 |
| H9 | Code/Utils/ExtinctionFinder.cs:122/139（units.get） | 绝嗣 | O(遍历长度) | 长链深搜 | visited + 邻接表缓存（GenealogyRepository 已有图） |
| H10 | Code/Lineage/GenealogyArchive.cs:21（每次 new GenealogyRepository） | 每次证明 | O(建索引) | 高频调用时重复建 | 版本号缓存单例 |
| H11 | PatriarchalSystem.CountMembers（扫全活人） | 每次分宗 | O(n) | 分宗连发时叠加 | 族计数缓存（脏标记） |
| H12 | ClanLineageCanvas.ApplyFocus（排两次版） | 换焦点/折叠 | O(节点) | 大族重排两次 | 第一次复用，或增量 |
| H13 | LineageLedger.Save（2.2MB JSON） | 每年/事件 | O(文档) | 主线程写盘卡顿 | 拆分静态谱系 + 事件流；gzip；异步 |

---

## 五、任务分解

### P0 埋点（1 天，先做，不做优化）— **已完成 2026-11-05**

已完成：

- `Code/Diagnostics/PerfProbe.cs`：`Measure(name)` 返回 struct 作用域，`using` 包裹即计时；关闭时只花一次 bool 判断、不取时间戳、不分配。嵌套由 `_depth` 兜住（内层不重启秒表，耗时算进外层）。累计满 100 次或单次 > 5ms 打一行 `[CN_PERF] name last= avg= max= n=`。
- 开关 `LineageRules.PERF_LOG`（Code/Constants/LineageRules.cs）。**必须保持 static readonly**：写成 const 会被编译期折叠，分支变成「无法访问的代码」并触发 CS0162，而本项目要求 0 warning。
- 打点位置：`AgeHook`（H1）、`ClanFounding`（H2）、`KingSelect` / `LeaderSelect`（继承门面，H3/H4 的上游）、`Extinction`（H9 + H11）、`Prove` / `LineageDescendants`（H10）、`LedgerLoad` / `LedgerSave`（H13）。`GenealogyArchive.Reset` 会清空统计。

怎么用：把 `LineageRules.PERF_LOG` 改 true → 重启游戏 → 玩到有继承/分宗/存档的一段 → 在 `C:/Users/lz/AppData/LocalLow/mkarpenko/WorldBox/Player.log` 里搜 `[CN_PERF]` → 把数字填进附录 A。测完记得改回 false，别把日志带进发布版。

**验收**：开关关闭时 0 分配、0 日志（已满足）；开关打开时六项耗时可读（待实机填表）。

### P1 仓库缓存（收益最大、风险最低）
- GenealogyArchive.Repository 改惰性单例，以「图版本号」失效：任何 CaptureActor/SeedNode/Reset 递增版本；
- Prove/LegalDescendants 走同一实例。

**验收**：H10 从 O(建索引) 降到 O(1)；推演 702 条不变；基准里「单次继承」下降 ≥ 30%。

### P2 年度钩子合并与降频
- H1 + H2 合并成一个 Actor.UpdateAge postfix，内部按「是否成年边沿 / 是否死亡边沿 / 每 N 岁一次」分派；
- 非边沿年份只做一次 int 比较就返回。

**验收**：942 人 × 1 年 < 0.5 ms；成年/入族/建国行为不变（回归用例全过）。

### P3 氏族成员索引
- 新增 Code/Lineage/ClanRegistryIndex.cs：clan_id → 活人 id 列表（脏标记，setClan/死亡时更新）；
- H4/H5/H6/H11 改走索引；删除 CountMembers 全扫。

**验收**：分宗 20 次连续调用总耗时线性、无二次全扫；分宗结果与现在完全一致。

### P4 UI 虚拟化与行池
- 世系图：只实例化视口内 ±1 层的节点（现有 RenderVisible 已有雏形，扩到池化）；
- 列表：行池复用，滚动时只换文字；
- H7/H8/H12 达标。

**验收**：300 人族的世系图打开 < 50 ms；滚动 60 fps；关闭后节点全部回收不泄漏。

### P5 账本瘦身
- v5 拆分：~~~/ledger/graph.json~~~（谱系，写一次）+ ~~~/ledger/events.jsonl~~~（增量事件，追加）；
- 保存只写增量，加载后重放；超过 4 MB 时 gzip；
- 保留 v4 全量导入路径（旧档兼容）。

**验收**：save11 保存 < 200 ms，文件 < 800 KB；读取 942 人 < 800 ms；v4 旧档可读。

### P6 三千节点压力用例
- Tools/sim 新增 PerfBudgetSim.cs（不打进日常 run-checks 的通过门槛，但要能跑）：
  - 3000 节点链的 LegalDescendants / 绝嗣 BFS / 布局；
  - 断言：单次 BFS < 30 ms（本机），结果与 700 节点用例一致。

**验收**：用例可跑、数字进附录；若超预算，回到 P1/P3 找原因。

### P7 收尾与守门
- check-lineage-architecture.ps1 增一条：Code/Patches 与 Code/Lineage 里不得出现每帧 ~~~Update()~~~ 中的 LINQ/字符串插值（简单文本规则）；
- HANDOVER 增「性能基线」小节，每次发布前复测。

---

## 六、写代码时的硬规矩

1. **tick/每岁路径里禁止**：new List/Dictionary、LINQ、string 拼接、GetComponent、Find、Resources.Load；
2. Harmony postfix 第一行永远是最便宜的早退（null 判断 + 一个 bool）；
3. 需要字符串的日志，先判 ~~~LineageRules.PERF_LOG~~~ 或 Debug.isDebugBuild 再构造；
4. 集合遍历优先 for + 索引，避免 foreach 的枚举器分配（Mono 老版本尤其）；
5. 任何「一次算完存起来」的缓存，必须写明失效条件，并在 Reset/世界切换时清空；
6. 不改原版循环结构（不加 Update、不改 Kingdom.Update），只挂事件；
7. UI 只在打开时计算，关闭即停（不跑隐藏面板的布局）。

---

## 七、风险

| 风险 | 影响 | 应对 |
|---|---|---|
| 缓存失效写错 | 继承选错人（比慢更糟） | 缓存只在纯证据层（Prove/Descendants），判定层不缓存 |
| 合并钩子改变行为时序 | 成年当帧结算错位 | 合并只做分派，不改各自逻辑；用现有 702 条回归兜 |
| 账本拆文件破坏旧档 | 存档打不开 | 保留 v4 导入；先在副本上跑迁移用例 |
| UI 池化引入残留状态 | 名字串行、图标错位 | 池化对象每次 Bind 全字段重置（现有 Bind 已这么做） |
| 过度优化伤害可读性 | 后续难维护 | 每个 P 任务独立提交，附基准数字 |

---

## 附录 A：基准表（待 P0 填）

| 指标 | 优化前 | 目标 | 优化后 |
|---|---|---|---|
| 每游戏年钩子总耗时（942 人） | 待测 | < 0.5 ms | |
| 单次王位继承 | 待测 | < 5 ms | |
| 单次分宗 | 待测 | < 15 ms | |
| 世系图打开（300 人族） | 待测 | < 50 ms | |
| 世系图滚动帧时间 | 待测 | < 2 ms | |
| 账本保存 | 待测 | < 200 ms | |
| 账本加载 | 待测 | < 1000 ms | |
| 3000 节点绝嗣 BFS | 待测 | < 30 ms | |
