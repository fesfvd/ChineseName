# 2026-11-13 晚间更新团队审查（18:00 后未提交改动）

- 审查时间：2026-11-13 21:30–21:45（Asia/Hong_Kong）
- 范围：工作树中 mtime ≥ 2026-11-13 18:00 的改动，即任务卡 T-009 ~ T-015（54 项；含 13 个新文件）
- 方式：3 个只读审查线（账本/持久化、规则/补丁、UI/性能）+ 主判自证；不跑 build、不改文件
- 结论：**不可按现状交接或打包**。2 个 blocker、9 个 should-fix、12 个 nit；核心实现（T-013 账本表、T-014 称谓、禁婚接线、存档落盘判据）复核通过
- IDC 记录：work-20261113t133103z-68a450b3（closed / completed）

## 一、验证报告（本次实跑）

| 项 | 命令 | 结果 |
|---|---|---|
| 全量门禁 | `pwsh -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/run-checks.ps1` | **EXIT=0**，summary `all checks passed`；日志 `_tmp/run-checks-20261113-evening-review.log` |
| 整树编译 | 同上 | 0 error / **0 warning** |
| 继承推演 | succession-sim | 通过 1399 / 失败 0 |
| 账本回归 | ledger-sim | 232 cases / 4296 assertions / 0 failures |
| 命名 | naming-sim + naming-runtime | 7858；6 / 52290 / 15259 / 0 |
| 资源 | validate-assets | 563 库 / 42 文件 / 605 生成器，locales ch、cz OK |
| 族规模文案 | clan-size-text | OK（48/96/192） |
| 原版契约 | vanilla-contract | **91 处全一致** |
| 架构守门 | architecture | 0 violations |
| 文案键完整性 | 自写脚本扫 176 个 .cs | 237 个字面量 L() 键，cz/ch 均 0 缺失 |

证据时效：21:31 之后仓库内只有 `.idc/` 下 5 个文件变动，`Code/`、`Tools/`、`Locales/`、`docs/` 无改动 → 上述结果覆盖当前树。

**未跑**：游戏内实机（无 NML 启动）、2000 人档性能实测、跨存档切档复现。**不能**据此写「已验收」。

## 二、blocker（2）

### B1 状态行四态说明 tooltip 永不出现（T-012 A3 等于没做）
- `Code/UI/ClanLineageCanvas.cs:1961`：静态 `Label()` 末尾统一 `text.raycastTarget = false;`
- `Code/UI/ClanLineageCanvas.cs:359`：`_countLabel = Label(pHost, …)` → 命中关掉
- `Code/UI/ClanLineageCanvas.cs:947`：`UiRowTip.Attach(_countLabel.gameObject, title, description)`
- `Code/UI/Kit/UiRowTip.cs:18-63`：只实现 `IPointerEnter/Exit/Click`，靠同一物体的 Graphic 被射线命中；`raycastTarget=false` 的 Graphic 不参与命中，事件落到父级，组件收不到
- 失败的玩家动作：悬停/点击状态行右端「第 N 世 · 共 N 人」「外系 · N 人」「世代未记录」→ 无任何反应，四态解释全部不可见
- 触发：任意一次打开谱牒大窗（必现）
- 修法（1 行）：`:360` 之后加 `_countLabel.raycastTarget = true;`（142×16 的文本命中区不影响拖动与滚轮，UiRowTip 不挂 EventTrigger）

### B2 父辈不在谱里时，同父异母兄妹可成婚（宪法 8.7.2 静默失效）
- `Code/Utils/MarriageRuleCore.cs:189-197`：`UpOf` 遇到 `!_graph.Contains(parent)` 只置 `incomplete = true` 后 `continue`，**不把该父 id 记进 distances**
- `Code/Utils/MarriageRuleCore.cs:107-121`：因此两侧 distances 交集为空 → `Incomplete` → 返回 `Unknown` → 放行（8.7.4「不明放行」）
- 但两孩子记录的是**同一个父 id**，同胞身份本可直接证明，不该归入「不明」
- 旧档常态：账本引入前死亡的父辈没有节点；`Actor.isRelatedTo`（`E:/Game/源码/Assembly-CSharp/Actor.cs:3634`）只挡同 family 与直接父母子女，兜不住
- 触发：双方都在账本里，共同父/母 id 存在但没有对应节点（旧档、父在别世界）
- 修法：`:192-196` 缺节点时仍写 `distances[parent] = distance + 1` 再置 incomplete（同胞 best=1 → Forbidden）；并补 sim 用例「共同父 id 相同但父节点缺失 → Forbidden」。祖孙经缺失中间代属实不可证，仍按 Unknown

## 三、should-fix（9）

| # | 位置 | 失败场景 | 触发条件 |
|---|---|---|---|
| S1 | `Code/Patches/ClanEndPatch.cs:27,41` | 被并族/裁撤的族在往昔氏族里一律显示「绝嗣」，`Enforced` 永不落库（`LineageLedger.cs:368` 死代码），`Disbanded` 亦不可达 | 原版 `removeObject` 唯一入口是 `MetaSystemManager.checkDeadObjects`，判据 `MetaObject.cs:37` `units.Count <= 0` → 移除瞬间成员必为空 |
| S2 | `Code/Debug/LineageLedger.cs:2104-2114` + `:1984-1986` | 长局后「分家」关系行静默消失：分家从 `_clanEvents` 派生，而该流水裁到 `MAX_CLAN_EVENTS=800`（`:661`）；本可救场的 `ClanRecord.parentClanId`（`:339`，`:2056` 写入）**全仓无读者** | 事件数超 800 且早期 BranchSplit 已被裁 |
| S3 | `Code/Debug/LineageLedger.cs:1078-1093`、`:1236-1249`；`Code/Patches/LineageLedgerPatch.cs:209` | 地图存了、账本没存，玩家无感：`Save` 返回 void，`WriteTo` 的 false 只用于更新 `_folder`，失败仅 `LogWarning`；原版仍弹「存档成功」，下次读档本纪停在上一代 | 存档目录被占用、磁盘满、杀软锁 `.tmp`/`.bak` |
| S4 | `Code/Utils/SaveFileStampCore.cs:45-51` + `LineageLedgerPatch.cs:202-207` | 反向丢一代：mtime 回退（NTP 校时、从保留时间戳的备份/压缩包还原）且长度不变时判「未写入」→ 跳过账本 | `before` 时间戳在未来且地图字节数不变 |
| S5 | `Code/UI/ClanIndexTab.cs:350`；`Code/UI/ClanArchiveWindow.cs:128` | 新族/旧档首次观测前每一行都显示「峰值 0 人」；`cn_clan_index_unrecorded`（「未载」）已存在却没用 | `ClanRecord.peakSize` 默认 0，只由年度 `ObserveClans` 抬高（`LineageLedger.cs:2141`） |
| S6 | `Locales/cz.json` `cn_clan_index_tab_desc` + `Code/UI/ClanIndexData.cs:44-75` | 页签说明写「已亡氏族的族史与关系目录」，目录里却排着存续族（status 写「存续」） | 打开往昔氏族页 |
| S7 | `Code/Utils/KinshipCore.cs:616-630`；`Code/Utils/KinAddress.cs:180-189,283`；`docs/PATRIARCHAL_CONSTITUTION.md:1701`(11.24.5) | ① 外孙被称「嫡五孙」：`DescendantTerm` 只看代数与性别，不看路径经子还是经女（同文件 :13 与 `Tools/sim/KinAddressSim.cs:58` 注释写「外孙」，`:84` 断言却是「嫡五孙」，自相矛盾）② 宪法 11.24.5 要求「同一代两位父一男一女退回年齿」，代码固定 `ParentSexOrder`（男 0 女 1），孙恒排外孙前 | 焦点有女儿且有外孙；同代同时有孙与外孙且外孙更早生 |
| S8 | `Code/Utils/KinAddress.cs:283` | 房序键 `rank.ToString("D2")`，rank ≥ 100 变三位 → 「100」排在「02」前，整排行序错乱、嫡长/庶次孙标错人 | 焦点某代同性别后代 ≥ 100（硬线 144 的大族、长命国王孙辈） |
| S9 | `Code/Lineage/ClanSweepCore.cs:109-117` | 太祖生前没立成族时，后世国王既不能 FoundRoot，`SettleClanFounding` 又因 `stored_origin<0` 早退 → 该王国**永久无根族**，宗法制与族谱对它整体失效 | `PolityState.DynastyFounderId>0` 而太祖始终无族 |

S9 需先确认 `ApplyDynasticFounding` 是否只在成功建族后写 `founderId`（未复核）。

## 四、nit（12）

| # | 位置 | 问题 |
|---|---|---|
| N1 | `Code/UI/ClanIndexData.cs:191-209` | 年份哨兵是 -1，判据写 `> 0` → 第 0 年建/亡的族显示「年份未载」 |
| N2 | `Code/UI/ClanIndexData.cs:127` | 关系行可能显示「亲家 · #123」原始 id（名与活族名都取不到时） |
| N3 | `Code/UI/ClanIndexData.cs:189-210` 对 `ClanArchiveWindow.cs:266-287`；`ClanIndexData.cs:56-58` 对 `:260-264` | Span 与 ClanName 两处各写一份，违反代码原则 2（单一事实源） |
| N4 | `Code/UI/ClanArchiveWindow.cs:109-112,125-130` | 副标题已写「终年 · 终局」，Stat 又写一遍；已终族「现存」显示「—」而非 0 |
| N5 | `Code/Debug/LineageLedger.cs`（EnsureClan/ObserveClans/RecordClanMarriage/FreezeClan） | 都不看 `ReadOnly`（`:711`）：只读态仍改内存、Save 才丢弃；只读时往昔氏族页显示空目录，玩家以为数据丢了 |
| N6 | `Code/Debug/LineageLedger.cs:2081-2089,2104-2114` | `_clanTies` 与关系行无上限：TieKey 含双方人物 id，每对情侣每年一条；另语义是 becomeLoversWith（结为情人），UI 写「亲家/婚姻」 |
| N7 | `Code/Utils/ClanSweepCore.cs:109-117` 附近 | 两个 HARD_LIMIT 常量的 XML 注释是同一句（复制粘贴） |
| N8 | `LineageLedger.cs:2107`；`PatriarchalSystem.cs:1854`；`LineageReport.cs:920` | `"BranchSplit"` 字面量三处，改名即静默断链，应收进 DataS |
| N9 | `Code/UI/KingdomLineageTab.cs:1-20` | 注释仍称逐行实例化 `ui/KeyValueFieldStats`，实际已自绘（A4 列宽），后续维护会按错误前提改 |
| N10 | `Locales/ch.json:293` | `cn_clan_index_founded` 孤儿键（统计行用 `cn_clan_stat_founded`） |
| N11 | `Code/UI/ClanIndexData.cs:162-176,229-231`；`ClanArchiveWindow.cs:131` | 闭包重复构建：`_total_counts` 超 16 条整表清空；档案窗与宗谱统计各建一份；跨世界靠 `KinGraph.Revision` 相等可能命中上一世界计数 |
| N12 | `Code/Lineage/PatriarchalSystem.cs:1191-1201`；`:1034` | `ProcessDirtyClans` 先出队后处理且无 try/catch，异常丢脏标记并让当年剩余族停摆；`MarkClanDirty` 无条件解除「无宗子」封锁，封锁几乎失效、触发全图重扫 |
| N13 | `Code/UI/ClanLineageCanvas.cs:701-708` | 折叠 marker 分支位于 `_dragging/_pinching/_suppressClickUntil` 守卫之前 → 双指缩放结束时手指落在「…+N」上会误展开并重排视角 |
| N14 | `Code/UI/ClanIndexTab.cs:277-279` | `NativeTopOffset` 返回 -1（viewport 过矮、取不到字段、标题栏高度异常）时 `_content_top` 归 0，页签内容重新盖住公共插图（T-013 修复无兜底） |

## 五、复核通过（不改）

- 禁婚接线：`MarriagePatch.cs:33-47` postfix 参数名与 `Actor.cs:3369 canFallInLoveWith(Actor pTarget)` 一致；只有原版放行后才判；原版仅 3 处候选入口、命中即 break，性能可接受；`setLover` 直调只有读档恢复，无第二婚姻入口
- 存档判据：`LineageLedgerPatch.cs:182-210` 落盘确认 + 未确认警告文本存在；`WriteJsonFile`（`LineageLedger.cs:1263-1293`）tmp→fsync→bak→rename，失败回滚 .bak
- 账本装载顺序：`LineageLedger.cs:781-980` 版本闸前移、高版本拒装只读、v15 旧档空表 + 重建 `_clanTieKeys`；降级回 v14 会让史册面板全空（回滚风险，需在发布说明写）
- 缓存正确性：`MarriageBanIndex.For` 每次比 `graph.Revision`；账本换世界换 `KinGraph` 实例，CWT 按对象分键
- 单入口与幂等：`Split`/`FoundClan` 都在 `BeginCeremonialFounding` 内调 `newClan`；常规四条路由各只走一次 `setClan`/`newClan`
- 纯逻辑隔离：`MarriageRuleCore` / `KinAddress` / `ClanSweepCore` 只 `using System*`
- 排版阈值：文本高/字号最低 1.56（Section 28/18），全部过 1.3；每物体一个 LayoutGroup；`UiKit.TextAt` 的 pY 向下为正，新页落点正确
- 数据口径：`ClanRecord` 哨兵与 `EndKind` 枚举、`ClanTies` 双向查询、`ObserveClans` 只读世界、`CloseClan` 有 WorldReady 门

## 六、建议顺序

1. B1（1 行）+ B2（3 行 + 2 条 sim 用例）——这两条是「承诺了但没生效」
2. S1、S2、S3、S4——档案语义与数据完整性，都是写入/复原路径
3. S5、S6、S7——玩家可见文案与称谓；S7 需先裁决「孙在外孙前」是否为有意口径（是则改宪法 11.24.5 与 11.24.3，否则改 `CompareRank` 并补「外」字）
4. S8、S9 与四条 N12/N13/N14 类——按批处理
5. 实机：手动槽与 autosave 槽各存→退→读一次，确认日志无「本次存档未确认写入」；旧档抽 10 对祖孙/半同胞看是否被拦

## 七、需产品裁决（1 项）

孙与外孙的先后：现行代码「孙恒在外孙前」（`KinAddress.cs:275-291`，sim 已锁死），宪法 11.24.5 写「父母性别不同退回年齿」。二者只能留一个，属规则口径而非缺陷，等用户定。

**已裁决（2026-11-13 22:05，m00423）**：定为「孙恒在外孙前」——宪法 11.24.3/11.24.5/11.24.6 已按代码口径改，DECISIONS 新增 D154；`CompareRank` 与 sim 用例不动。同轮授权修 B1、B2，见 D155 与 CHECKLIST §60；其余 should-fix / nit 未授权。

**已修复（2026-11-13 22:38，m00527「继续修复」）**：本报告 S1–S9 与 N1–N14 共 23 条全部落地，取舍与边界见 DECISIONS **D156–D159**、宪法 **v1.21**（8.3.7 补立根族）、验收单 **§61**、任务卡 **T-20261113-017**；全量 `run-checks.ps1` 退出码 0（继承推演 1407/0、账本 232 用例/4297 断言/0 失败、vanilla-contract 92 处、architecture 0；日志 `_tmp/run-checks-20261113-auditfix2.log`）。**未进游戏**：本报告第六节第 5 条的实机核对仍未做。
