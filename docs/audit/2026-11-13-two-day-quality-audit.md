# 11-12 ~ 11-13 更新质量审计（T-20261113-008）

审计日期：2026-11-13
范围：11-12 的 4 个提交（c3349ff / 96fca57 / f902d79 / 0777ef1）＋ 11-12~11-13 未提交工作树（63 个已跟踪文件改动、10 个新增源码/用例文件未跟踪）。
方法：账本/存档、规则/挂接、UI/性能三条线并行只读审查＋全量 `run-checks` 取证。只审 diff 与直接调用链，不改代码。

## 结论（2026-11-13 复核后）

`run-checks` 全绿（exit 0，`all checks passed`；build 0 error / 0 warning；ledger-sim 224 用例 / 4226 断言；succession-sim、naming、assets、vanilla-contract、architecture 均通过），**但静态门禁没有覆盖自动存档的真实文件分支**。

初次分级为 blocker 1 / should-fix 13 / nit 10。用户质询后逐条对照 `DECISIONS` D144–D149、`T-20261113-002/003/005` 与代码复核：**其中 6 条是把设计取舍或证据不足当成了缺陷，2 条修法会与既有设计冲突**。复核后的分级：

- **blocker：1**（B1 自动存档）
- **should-fix：6**（A1、A3、B1 规则条、B2、C2、C4）＋低影响清理 1（C3）
- **需要产品/规则决策：2**（A4 只读范围、B3 硬线配额）
- **已排期，不另立**：C1（T-20261113-005：45 秒＋开关）
- **撤回/降级：6**（A2、A5、A6、KinWindow 姻亲、BOM、ReignWidth）
- **nit：约 7**（其余）

复核后真正要先做的只有两条：

1. **自动存档永远不写账本**：原版 autosave 走 `map.wbax`，T-20261113-003 的 mtime 判据只认 `map.wbox`，导致所有 autosave 槽没有 `cn_lineage_ledger.json`，读回后族谱/本纪/国史/战事全空。
2. **加载失败必须置只读**：当前 `catch (Exception)` 只在 `.bad` 改名成功时置只读；IO 占用导致改名失败时，内存是空账本且不设防，下一次存档会覆盖其实完好的文件。

### 复核表

| 项 | 复核结论 | 依据 / 冲突 |
|---|---|---|
| B1 自动存档 | **确认，真 blocker** | `AutoSaveManager.cs:54` 传 `pCompress=false`；`SaveManager.cs:130/136` 该分支写 `map.wbax`。与 D144/8.3.7 无冲突 |
| A1 `.bak` 未 fsync | **确认，硬化项** | T-002 的落盘保证是“要么完整、要么上一代”；代码只 fsync `.tmp`，`.bak` 用 `File.Copy`。断电窗口小，但修法便宜 |
| A2 主档坏自动恢复 | **撤回** | T-20261113-002 明确选择“隔离 `.bad` ＋ 只读”，保留坏档供人工抢救；自动恢复是新需求，不是缺陷 |
| A3 `catch (Exception)` | **确认，修法要改** | 任何加载失败都必须置只读；原报告“IO/权限只记日志”会让空账本在下次存档覆盖好档。JSON 解析失败才隔离，版本闸前移 |
| A4 进程级只读 | **需决策** | 进程级是保守安全设计；按槽自动放开可能用空账本覆盖另一槽的好账本。T-002 文字写“这个槽”，实现是全进程，先统一口径 |
| A5 AccessTools 判空 | **撤回** | `ModClass.cs:49-63` 对每个 patch 单独 try/catch，正常启动只 `Initialize` 一次；不会“重试重复挂接”。当前 fail-loud 比“跳过并告警”更安全 |
| A6 空壳 JSON | **证据不足，降 nit** | 没有真实坏档样例证明 `null`/`{}` 会进内存；原子写也不会产出这种文件 |
| B1 规则条 `FoundSubline` | **确认** | 原版调用方命中 `FoundSubline` 时 `before_new_clan` 放行，但调用方不写 `parent/tier`；`ClanLineagePatch.cs:68` 一律 tier=1，正是 8.3.7 要堵的根族样子 |
| B2 旧档国王兜底 | **确认** | `PolityStateStore.Read` 缺 `polity_authority` 返回 `None`，`IsLegitFounder` 在 `!IsDynastic` 先 return；D147 边界明确写“旧档 `DynastyFounderId <= 0` 放行现任国王” |
| B3 硬线配额 | **需决策/改文档** | D147 明确“到硬保险丝当年破例一次（`SplitQuota` 放开）”，代码与之相符；8.5.2“每族每周期最多 1 支”与“当年破例”存在文字歧义，不能单方面改代码 |
| C1 诊断快照 1.5 秒 | **已排期，不另立** | T-20261113-005 已 contracted（45 秒＋配置开关）；原报告的 44/136ms 是估算，未实测，不据此升级优先级 |
| C2 每年 `MarkClanDirty` | **确认偏差，修法有依赖** | 它确实让 10 年巡检退化成 FIFO；但 `ChiefBlocked` 目前靠这次调用年度解除。只删 `ActorAgeNamePatch.cs:40` 会让无宗族的封锁永久不解除，必须同时把年度解除移到 `OnGameYear` |
| C3 直系例外在软线 | **确认，低影响** | `ClanSweepCore.DecideAdmission` 只在硬线读 `pProtectedLine`；把条件从 `soft` 改到 `HardLimit(soft)` 即可，一行、行为不变 |
| C4 KinAddress O(N×K) | **确认性能项** | `CollectDescendants` 每节点调 `TryGetChildIds`，后者全表扫描＋新建 List；画布已有 `_allChildrenOf`，是新 `KinAddress` 没复用，**不是“旧实现被删”** |
| KinWindow 姻亲世次 | **撤回** | D148 定义“不在图内＝没记”；配偶卡写“世代未记录”符合定义。“配偶卡留空”与 D148 明确否决留空冲突；要写“姻亲”应新增第四态并改 D148 |
| ReignWidth 32 | **降为 nit** | D145 明确按“最长 9999 年 ≈30px”设计；五位数年份是超出假设的边界，不应为它推翻 12px 的列宽分配 |
| BOM | **撤回** | CHECKLIST 572 明确 CSV 要 BOM（Excel 中文）；raw JSON 带 BOM 不影响 Newtonsoft 解析。不是缺陷 |
| CHECKLIST 573 | **nit** | 仍是一处过期文档（D144 已把导出改成内存态） |
| 任务状态/未提交 | **流程/仓库卫生** | 不是代码缺陷；提交需明确授权 |

下文各节保留初次审查原文；与上表冲突处，以复核表为准。

## Blocker

### B1 自动存档写 `map.wbax`，账本判据只认 `map.wbox`，autosave 槽永远无账本

位置：`Code/Patches/LineageLedgerPatch.cs:175-192, 195-222`；原版调用点 `AutoSaveManager.cs:54`、`ButtonEvent.cs:169-174`。

失败场景：`AutoSaveManager.autoSave` 调 `SaveManager.saveWorldToDirectory(text, false, true)`；`pCompress=false` 时 `saveMapData` 写的是 `map.wbax`（`SaveManager.cs:130-139`）。`before_save_world` 记录的 `_mapWrittenAt` 与 postfix 复算的 `MapStamp` 都硬编码 `map.wbox`（`:222`），自动存档前后这个文件都不存在/不前进 → `WrittenAfter` 返回 false → 打一条“账本保持上一代”warning 并 return，`GenealogyArchive.Save` 不执行。只靠自动存档的玩家，所有 autosave 槽都没有账本；读回后历史全空。T-003 的用例只覆盖 `map.wbox`，所以测试全绿但漏掉了自动存档路径。

修法：prefix/postfix 增加与原版同名的 `bool pCompress` 参数，把“wbax/wbox 文件名选择”下沉到 `SaveFileStampCore` 纯函数并按 `pCompress` 取文件；或 before 同时记录两个文件的 stamp，任一前进即视为写入成功。补 ledger-sim 用例：`pCompress=false` 时必须认 `map.wbax`，并实机确认 autosave 目录扩展名。

## Should-fix — 数据安全 / 存档

### A1 `.bak` 没有 fsync，极端断电窗口可能两代全失

位置：`Code/Debug/LineageLedger.cs:1061-1091`（`.bak` 用 `File.Copy`）、`:1097-1107`（只有 `.tmp` 做了 `Flush(true)`）。

失败场景：断电落在删正档之后、改名目录项持久化之前；正档已删，`.bak` 可能仍是零长度/半截。下次 Load 从 `.bak` 还原出一个坏档，再隔离成 `.bad`，两代历史都不可用。修法：备份也走 `FileStream + Flush(true)`，确保备份持久化先于删除正档；补用例断言 `.bak` 可完整反序列化且等于上一代。

### A2 主档损坏但 `.bak` 完好时，不会自动从备份恢复

位置：`Code/Debug/LineageLedger.cs:691-699`（只在主档不存在时还原）、`:812-826`（解析失败直接隔离并只读）。

失败场景：主档被外部截断/改坏，`.bak` 是上一代好档；当前会话历史全空且只读，必须重启（下次主档已不存在才走 `RestoreFromBackup`）才能恢复。修法：隔离成功后若 `.bak` 存在则还原并重试解析一次，仍失败再置只读；补 `CorruptMainWithGoodBackup` 用例。

### A3 `catch (Exception)` 把 IO 错误、迁移异常、未来版本兼容问题都当坏档隔离

位置：`Code/Debug/LineageLedger.cs:702-826`；版本闸在完整 `DeserializeObject` 之后（`:704` vs `:709`）。

失败场景：(a) `File.ReadAllText` 被杀软/网络盘占用抛 IOException → 进隔离；若改名也因锁失败，则既没隔离也没置只读，下次存档直接覆盖其实完好的账本。(b) 旧档在 `MigrateDynasties`/`MigrateReigns` 抛异常 → 被当坏档改名 `.bad`。(c) 未来版本字段形态变化导致反序列化先抛异常 → 版本闸永远到不了，归类和恢复路径错。修法：拆 try；只有 JSON 解析异常走隔离，IO/权限只记日志；迁移/归一化单独 try；用 `JsonTextReader` 预读 `version` 再决定是否反序列化。

### A4 只读态是进程级，加载只读槽后另存新槽也不写账本

位置：`Code/Debug/LineageLedger.cs:618, 880-888`。

失败场景：Load 一个未来版本/坏档槽后 `ReadOnly=true`；同一会话另存为新槽，`Save` 直接 return（不看目标 folder），新槽没有账本。修法：只读态绑定来源目录，目标目录不同则允许写并在成功后清标记。

### A5 AccessTools 目标无 null 校验，游戏更新可静默丢掉存档挂接

位置：`Code/Patches/LineageLedgerPatch.cs:29-51`（7 个 `AccessTools.Method` 全未判空；`_initialized` 在全部挂完后才置位）。

失败场景：任一目标改名/签名变化 → `AccessTools.Method` 返回 null → `Harmony.Patch` 抛异常，其后的 `saveWorldToDirectory` / `finishMakingWorld` 全部不挂；`_initialized` 未置位，下次 Initialize 重试会把已挂成功的 patch 再挂一遍，造成事件重复记录。`vanilla-contract` 只在开发期拦截。修法：封装 `PatchIfFound` helper，逐目标判空、失败只跳过并告警；`_initialized` 语义改为“本次尝试完成”。

### A6 空壳 JSON（`null`/`{}`）不隔离也不置只读

位置：`Code/Debug/LineageLedger.cs:704-705`。PLAUSIBLE：需构造真实坏档确认 `JsonConvert.DeserializeObject("")`/`"null"`/`"{}"` 的具体行为。若可解析为空 DTO，内存就是空账本，下次 Save 覆盖原内容。修法：`data == null` 与 `nodes/countries` 全空且 version 缺失时按坏档处理或至少置只读。

## Should-fix — 规则 / 挂接

### B1 `FoundSubline` 对原版调用方放行但不写宗支键，造出“根族样子的小宗”

位置：`Code/Patches/ClanFoundingPatch.cs:76-78`（FoundSubline 直接 `return true`）＋ `Code/Patches/ClanLineagePatch.cs:68`（`on_clan_created` 一律写 `clan_tier=1`）。

失败场景：硬保险丝拒收、只记了 `origin_clan` 的成年旁支，在年度 `SettleClanFounding` 之前先当上国王/城主；原版 `checkClanCreation`/`checkLeaderClan` 调 `newClan` → 闸门判 FoundSubline → 放行 → 原版建族 → `on_clan_created` 写 tier=1，但没有 `parent_clan_id`/`branch_clan`/支名，原族也未回指。结果正是 8.3.7 要堵的“根族样子的族”：世系图显示为大宗、同辈无法走 `JoinBranch`，之后因 `hasClan()` 永远不会再修。修法：FoundSubline 分支改为取消原版建族，自己调 `FoundClan(pFounder, origin)` 并设 `__result`、返回 false；或加 `newClan` postfix 消费路由标记。补 sim：原版调用方 + 本宗已满 → 必须得到 tier 2 + parent。

### B2 `IsLegitFounder` 的旧档国王兜底不可达（`None` 先返回 false）

位置：`Code/Lineage/PatriarchalSystem.cs:2026-2036`＋`Code/Lineage/PolityStateStore.cs:19-21`。

失败场景：v1.17 之前的旧档没有 `chinese_polity_authority` 键 → `Read` 返回 `None` → `IsDynastic=false` → `:2029` 先 return false，`:2031` 的“现任国王补立根族”永远走不到（该分支只在 authority=Dynastic 但 founder_id 缺失的半套状态可达，而 `ApplyDynasticFounding` 只写 founderId>0）。同时建族单入口已取消原版 `checkClanCreation`，旧档无族国王可能永久无族。修法：`Authority == None` 且 `kingdom.king == pActor` 也视为合法太祖并打一次性日志，或在读档/即位时把旧国迁移成 Dynastic（需评估旧档契约）。补 sim：`None` + 国王 → true、非国王 → false。

### B3 硬保险丝破例绕过“每族每周期最多 1 支”的名额

位置：`Code/Lineage/PatriarchalSystem.cs:1482-1509`。

失败场景：族人数远超硬线且合格别子没有族内后代（迁移只带走候选人本人），分宗后人数仍 ≥ 硬线 → 次年再次进脏集、`at_hard_limit` 仍为真 → 又获得一份 budget；连续 10 年最多分 10 支，而宪法 8.5.3 要求“本次巡检周期该族分宗名额未满（默认 1）”。节拍（8.5.2）应只豁免“何时处理”，代码连名额一起豁免。修法：硬线破例改成按年只额外一次（记录 `LastSplitYear`），或把 `SplitQuota` 锚定到巡检周期；若“每年 1 支”才是本意，应改宪法 8.5.2/8.5.3 文字。补 sim：硬线族 10 年分几支。

## Should-fix — 性能

### C1 诊断快照每 1.5 秒全量序列化＋fsync＋复制 `.bak`

位置：`Code/Debug/LineageLedger.cs:637`（1500ms）、`:901-922`（Flush/FlushChronicle）、`:961-980`（WriteDiagnostic）、`:1061-1091`（WriteJsonFile 共用）。

失败场景：`FlushChronicle` 每 1.5 秒触发 `Flush` → `WriteDiagnostic` → 与正式档同一个 `WriteJsonFile`：整本序列化（4.6MB 约 44ms/17MB 分配；大后期 14.5MB 约 136ms＋30ms/53MB 分配）＋ `.tmp` fsync ＋ 复制上一份诊断档为 `.bak` ＋ 删除 ＋ 改名，全部在主线程。诊断档的 `.bak` 永远不会被 Load 使用。修法：诊断快照走轻量写（不带 `.bak`、可不 fsync），或先落 T-005（45 秒节流＋配置开关）；不要复用正式档的耐久性保证。

### C2 每个活人每年无条件 `MarkClanDirty`，把 10 年巡检退化成永久排队

位置：`Code/Patches/ActorAgeNamePatch.cs:38-40`＋`Code/Lineage/PatriarchalSystem.cs:1023-1039, 1152-1162, 1175-1196`。

失败场景：任何有氏族的活人每年 `updateAge` 都把本族入队（`DirtyClanSet` 只去重当次，出队后次年重新入队），所以 `MarkClansOverSoft`/`MarkAllClans` 加不进新 id，60 年全量复算也失去意义；`ProcessDirtyClans` 的 24 族/年是纯 FIFO 轮转：500 个族的世界里每族约 20 年才轮到一次，刚越软水位的族无法插队，8.5.2“每 10 游戏年处理一次脏集”的承诺对大世界不成立。出生/死亡/宗子更替/族属变化已有独立的 `MarkClanDirty` 调用点（`PatriarchyPatch.cs:105-106`、`LineageLedgerPatch.cs:72`、`ClanBranchSplitPatch.cs:71`、`ClanLineagePatch.cs:85/187`）。修法：`MarkClanDirty(Actor)` 只在族已达/越软水位或真正发生事件时入队；或让 `MarkClansOverSoft` 的 id 插队（双队列）。补日志/用例：500 族下越软族首次处理延迟。

### C3 `IsProtectedLine` 在软水位就触发，白付 `CollectKingshipFacts`

位置：`Code/Lineage/PatriarchalSystem.cs:1941-1951`；`ClanSweepCore.DecideAdmission` 只在硬线才读 `pProtectedLine`（`ClanSweepCore.cs:83-85`）。

失败场景：族人数一到软水位（48/96/192），每次出生都调 `CollectKingshipFacts()`（遍历文明王国并 `TryPreviewKing`，预览会扫全存活单位），但软线到硬线之间的入族结果根本不需要这个信息。修法：条件改成 `count >= ClanSweepCore.HardLimit(soft)`，与注释“接近硬线”一致。

### C4 KinAddress 称谓索引 O(账本节点 × 焦点后代)

位置：`Code/Utils/KinAddress.cs:157-179`（`CollectDescendants` 对每个父节点调 `TryGetChildIds`）＋`Code/Utils/KinshipCore.cs:163-175`（每次 `new List` 并全表扫描 `_nodes.Values`）。

失败场景：万级账本、某族数千后代时，打开世系图/家谱窗、换焦点、切换“配偶/同胞/单支”开关，`CollectDescendants` 对每个访问节点做一次全表扫描＋列表分配；3000 后代约 3000 次全表扫描（千万级比较）。旧实现 `ClanLineageCanvas.BuildIndexes` 单遍建 `_allChildrenOf` 后复用，本次重构删掉了。修法：在 `KinGraph` 上增加按 `Revision` 缓存的反向子女索引，或 `KinAddressIndex` 构造时单遍扫一次建本地索引；补大图一致性用例。

## Nit

- `LineageLedgerPatch.cs:171, 224`：`_saveFolder` 只写不读，死字段。
- `KinWindow.cs:463-476`：卷首世次未先判 `_clanContext != null`，与 `Card` 的口径冲突。
- `KinWindow.cs:602-611`：所有卡片（含外姓配偶/母/祖母）都用 `_clanContext` 查世次，姻亲被写成“世代未记录”；配偶卡应不写世次，非配偶优先用活人自己的族。
- `KingdomLineageTable.cs:24, 242-245`：`ReignWidth=32` 放不下五位数年份（>9999 年时“10000 年”约 34.4px）。
- `ClanChiefTable.cs:251-266`：`TryResolveDescent` 在缓存比较之前执行，缓存命中也要重查族法；把 `law_key` 并入缓存 key。
- `PatriarchalSystem.cs:39, 1462`：`ClanHardLimit` / `TrySplitBranch(Clan, Actor, out Actor)` 全仓无调用方，死 API。
- `PatriarchalSystem.cs:1514, 1042-1055`：`no_split_reported` 未在 `ResetWorldState` 清空，换图后同名 id 的氏族会静默不复报原因。
- `Tools/scripts/check-clan-size-text.py`：只查 Locales 的 `_info` 是否含新数字，不查旧数字/旧身份词回流；硬线 72/144/288、特质显示名、介绍页具体单元格、docs 均未覆盖。
- `ExportRun.cs:117-124`：导出账本经 `ExportCenter.Write` 落 UTF-8 BOM，存档账本是无 BOM（`LineageLedger.cs:1099`）；字节比对/严格解析 BOM 的下游会不一致。
- `docs/CHECKLIST_INGAME.md:573`：仍称“原始账本与存档目录里的账本一致”，与 D144/同文件 L911-913 的“导出=内存态”矛盾。

## 改动间冲突

1. **D144/T-003 与自动存档**：mtime 判据选错文件（B1），是本次最严重的跨改动冲突；修 B1 时文件名选择必须与 `SaveFileStampCore` 同改。
2. **D147 与 `ActorAgeNamePatch` 的每年标脏**：10 年巡检/60 年全量复算的节拍被永久排队稀释（C2）。
3. **D147 8.5.2/8.5.3 与硬保险丝配额**：代码给的是“每年 1 支”，条文更像“每周期 1 支＋硬线额外一次”（B3）。
4. **D148 三态与家谱窗姻亲**：外姓配偶/母系祖先被归入“世代未记录”，与 D148“外系/没记分开”的意图冲突（Nit 3）。
5. **只读态与另存为**：只读是进程级，不是来源槽级（A4）。
6. **礼制作用域与建族单入口**：`Begin/EndCeremonialFounding` 的 try/finally、嵌套计数、自环守卫均已核对，**未发现冲突**；`Split`/`FoundClan` 的“返回 null 或原族即整体放弃”有效。唯一缺口是原版调用方的 FoundSubline（B1 规则条）。
7. **旧档 clan id=4**：自环守卫阻止继续写坏；但 `FindRootClan` 沿 `parent_clan_id=4` 循环会返回 clan 4 自身，后续从它分出的支名仍可能拿被污染的名字当 `root_name`。不恶化，也未修复（按用户“旧档不修”的决定）。
8. **文档口径**：CHECKLIST §06 与 D144 矛盾（Nit 10）；导出 BOM 与存档账本不一致（Nit 9）。
9. **工作树与版本库**：`Code/Lineage/PatriarchalSystem.cs`（已跟踪，已修改）引用 `Code/Utils/ClanSweepCore.cs`（未跟踪）；`KinAddress.cs`、`SaveFileStampCore.cs`、4 个 sim 文件、3 个 ledger-sim 用例文件、`check-clan-size-text.py` 均未跟踪。`git commit -a` 会提交一个编译不过的树；切分支/丢 stash 会丢两天核心规则改动。需按层拆 3-4 个提交并把新文件显式 `git add`。
10. **任务台账**：T-20261111-010 `done`、T-20261112-005/006 `verifying`、T-20261113-001 `in_progress`、T-20261113-006 `done`、T-20261113-007 `verifying` 都是 `task.py` 非法状态，`list --status open` 查不到；11-13 日志已记录部分，仍未清零。

## 验证报告

- 命令：`pwsh -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/run-checks.ps1`（2026-11-13，后台任务 ba9sukys3）。
- 结果：exit 0，`all checks passed`；build 0 error / 0 warning；ledger-sim 224 cases / 4226 assertions / 0 failures；naming-sim 7858/81/8/0；naming-runtime 6/52290/15259/0；assets 563 库 / 42 文件 / 605 生成器；clan-size-text OK (48/96/192)；realm-suffixes explicit_unknown=0；name-quality 0 error / 27 warnings；vanilla-contract 89 处一致；architecture 0。
- 未跑：实机存档往返；自动存档路径（正是 B1 的盲区）；性能基准；故障注入（断电/文件占用）。
- 待实机：CHECKLIST §52/§53；存档 7 读档后是否停止改名/迁移；新分宗是否建出独立小族；tooltip 简繁取词；UI 布局与交互。
- 剩余风险：静态门禁通过不等于实机正确；工作树含并发会话 WIP，检查结果只代表本次运行时刻。

## 后续完善建议

### P0（先堵数据丢失）

1. 修 B1：自动存档按 `pCompress` 认 `map.wbax`；prefix/postfix 增加同名 `bool pCompress`，把文件名选择下沉到 `SaveFileStampCore`；补 autosave 端到端用例与实机往返。
2. 修 A3：任何加载失败都置只读；只有 JSON 解析失败才隔离；IO/权限失败不得进入“空账本可写”状态；用 `JsonTextReader` 预读 `version` 再决定是否反序列化。
3. 修 A1：`.bak` 也走 `FileStream + Flush(true)`（或 `File.Replace`），确保备份持久化先于删除正档；诊断快照不要跟着付这份成本。

### P1（规则与性能）

4. 修 B1 规则条：原版调用方命中 `FoundSubline` 时取消原版建族，转调 `FoundClan` 并写 tier=2/parent/支名；补 sim：原版调用方＋本宗已满 → tier 2 + parent。
5. 修 B2：`Authority == None` 且 `kingdom.king == pActor` 也视为旧档合法太祖；先确认新国不会落进 `None`，再改。
6. 修 C2：恢复 10 年巡检语义；**同时**把 `ChiefBlocked` 的年度解除移到 `OnGameYear`，不能只删 `ActorAgeNamePatch.cs:40`。
7. 修 C4：`KinAddressIndex` 构造时单遍建本地子女索引，或复用画布 `_allChildrenOf` 的建索引思路；补大图一致性用例。
8. 决策 B3：定“硬线每年一次”还是“每巡检周期一次”，同步 8.5.2 与 D147；在此之前不改代码。
9. 决策 A4：只读是“本槽”还是“本会话”；若允许另存，必须禁止覆盖目标槽已有的好账本，不能简单地换个 folder 就写。

### P2（低影响与卫生）

10. C3：`IsProtectedLine` 条件从 `count >= soft` 改到 `count >= ClanSweepCore.HardLimit(soft)`；行为不变，低风险。
11. A2 自动恢复、KinWindow 姻亲第四态（“姻亲”）、五位数年份列宽：都是产品/设计需求，分别改 T-002、D148、D145 后再做，不作为缺陷修。
12. `_saveFolder` 死字段、`no_split_reported` 换图清理、`_clanContext` 卷首判空、ClanChiefTable 缓存顺序、`check-clan-size-text.py` 覆盖面、CHECKLIST §06 订正。
13. 任务台账非法状态与未提交工作树：流程/仓库卫生。提交需明确授权；`PatriarchalSystem.cs` 已跟踪但引用未跟踪的 `ClanSweepCore.cs`，`git commit -a` 会提交编译不过的树，必须先显式 `git add` 新文件。
14. 加 Harmony 签名反射断言（原版契约变化时启动即报警），把 `vanilla-contract` 从“开发期检查”提升为“运行期自检”——这是可观测性增强，不是 A5 的“判空跳过”。

## 模组功能完善建议

以下按“玩家可感知价值 / 与本次审计的关联”排序；其中部分已在 `docs/reference/POSTHUMOUS_MOD_COMPARISON.md` 与 `HANDOVER.md §十一` 登记，这里只做收口与优先级建议。

### 1. 存档安全与可恢复性（与本次 blocker 直接相关）

- **坏档/只读态游戏内提示**：账本版本过高、坏档隔离、只读跳过写盘时，给玩家一枚可见提示＋“打开诊断目录/导出当前账本”按钮，而不是只写日志。
- **备份管理**：提供 `.bak` / `.bad.<时间戳>` 的查看与一键还原入口；`.bad` 只保留最近 N 份，避免长期膨胀。
- **存档健康检查**：读档时在设置页显示“账本版本 / 最后写入 / 备份代数 / 诊断快照大小”，把“史书静默失传”变成可观测状态。
- **自动存档账本回归**：把 autosave 往返（map.wbax + ledger）纳入每次发布前的实机清单。

### 2. 宗法机制深化（已有登记，建议排期）

- **字辈**：按世代取字，写入姓名生成器；与现有 `KinAddress`/世次同源。
- **同姓不婚**：在婚姻判定处加族姓检查，旧档只对新婚生效。
- **家族名跟随家长**：分宗/改姓时保持支名与家长一致，避免“族名与始祖姓不符”。
- **规则偏差告警**：宗子连续摄理、分宗长期为零、硬线长期顶格时，给玩家/日志一条可解释的诊断（现有 `ReportNoSplit` 可扩展）。
- **先同母弟**：在继承候选排序中把同母弟的优先级显式化（需先改宪法，再改内核）。
- **人物面板入口 / 死者头像快照 / 支路折叠**：已有想法，适合与大型氏族性能优化一起做。

### 3. 名号制度（需先改宪法）

- **追封/追尊**：当前全仓只有一句注释；前置冲突是宪法 11.12.4“名号一旦落盘不得改写”，必须先决策。
- **政体分层**：公国称公、王国称王、帝国称帝，年号只给帝制；触及 `Regnal`、`RealmName` 与全部呈现（G4/G12）。
- **亡国号接入**：`EndTemples` 目前是不可达死数据，要么接入“出奔/失国未终朝”，要么从池里删净（G6）。
- **庙号死亡门 / 短祚门声明 / 殇伤阈值**：G7/G8/G9，属规则细化，先改文档再改代码。

### 4. UI 与性能

- **大型氏族模式**：支路折叠、搜索定位、只渲染可见层（现有对象池已具备基础）；配合 C4 的子女索引缓存。
- **多族缓存**：`ClanChiefTable` 的单条目图/世次缓存改为按 founder 的小字典，避免两族窗口交替时反复重建。
- **状态行语义**：明确“外系 · N 人”是“焦点不在法理世系内”，必要时在 tooltip 里解释族法方向。
- **宽窗列宽**：`ReignWidth` 按最长年份动态估算，避免 10000 年后压列。

### 5. 工程能力

- **Harmony 签名自检**：启动时反射校验所有 `AccessTools` 目标，失败即日志＋游戏内提示；补上 A5。
- **旧档 fuzz 语料**：把 `saves/` 里不同年代的档做成只读回归集，覆盖坏 JSON、未来版本、缺键、半套 polity 状态。
- **性能基准**：对 3 个规模（小族/大族/万级账本）记录账本序列化、诊断写、开窗、巡检的单次耗时，防止“平均还行、长局卡死”。
- **任务台账状态机**：把 `done`/`verifying`/`in_progress` 从卡里清掉，统一用 `task.py` 合法状态，避免审阅时漏卡。

## 待实机清单（沿用 CHECKLIST）

- §52：世系图“外系/世代未记录”、状态行“外系 · N 人”、宗子表旧档不误判外系、简繁取词。
- §53：存档 7 读档后停止改名/迁移；新分宗建出独立小族；三档 tooltip 简繁；硬线 72/144/288 文案。
- 新增建议：自动存档一次 → 读回 → 族谱/本纪/国史/战事非空（B1 回归）；杀软占用账本时的只读提示（A3）；另存新槽后新槽有账本（A4）。
