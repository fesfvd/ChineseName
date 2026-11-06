# 宗法内核（顶层设计）· v2 · 2026-11-06

> **[已归档 2026-11-06]** 本文件不再维护，仅作历史记录。现行规则见 `docs/PATRIARCHAL_CONSTITUTION.md`，当前状态见 `docs/HANDOVER.md`，实现主线见 `docs/WorldBox「一米_中文名」宗法  继承内核重写方案.md`。

> 一内核 + 四适配器。现有四套选人逻辑（宪法七档 / ExtinctionFinder 五阶段 / 原版 SuccessionTool 两入口 / 我加的 veto 与摄理）收成一套：
> `KinIndex → SuccessionKernel（纯函数）→ Effects（唯一写世界）→ Ledger → ViewModel → 五窗`。
> 不再新增第五套规则，也不再把原版当成最终决定者。

## 0 先纠正上一轮的三处错（已复查）

| 我说过的 | 事实 | 出处 |
|---|---|---|
| 「嫡庶要不要新增判定」 | 已定：`primary_partner_id`＝首位正式伴侣（正妻）。**当前代码有 bug**：`Code/Utils/LineageRanker.cs:24` 父系只判 `mother == pPrevPartner`，漏了「父必须是前任」 | 宪法 4.3.1–4.3.2 |
| 「幼主算不算无嗣」 | 不算。宪法 4.2.3 明令禁止全池成人过滤；`Actor.isUnitFitToRule()` 只判 `isAlive() && isKingdomCiv()`，**不含成年**，幼主本就压过旁支成人 | 宪法 4.2.3；反编译 `Actor` |
| 「全种族男系」 | 错。精灵按 `SuccessionLaw.Equal` 男女皆正统王朝 | 宪法 4.4.5 |

## 1 「国除」改为「改朝」：王国不销毁，领主继统

用户裁决（m10995）：国除不能直接销毁，「形式上应该是国家直接改个名字，变为领主继承国家了」。

无合法男嗣（阶梯 L1–L7 全空）时的动作序列：

1. **保留王国实体**：城池、人口、外交、文化全部不断档（不走 `destroyKingdom`）。
2. 选本国最强领主（`Kingdom` 内非皇族城主，按 `ActorTool.attributeDice`，即原版 `getKingFromLeaders` 的语义），由**内核决定**，不是原版决定。
3. `Kingdom.setKing(lord)` 内建 `trySetRoyalClan()` 把皇族换成领主族——这是游戏自己的唯一漏斗，我们不绕过。
4. 法统写 `Dynastic` + 新 `dynasty_founder_id`（必须男性）；旧朝在 ledger 收尾（`ended_year`、`ended_reason = 绝嗣`）。
5. 国号改名：复用 `Code/Debug/RealmName.cs` 的 `Derive(pUsurped: true, pPlace, pKingdom, pSurname)`（注释原文「王莽代汉改号新」），由 `KingdomNamePatch` 同款 postfix 落到 `kingdom.name`。

结果：玩家看到「改朝换代」，不是「国家消失」。

**唯一例外**：全国找不到任何合格男性（连领主都是女性）时，允许女性城主任 `Provisional` 临时执政（宪法 7.7 / 9.4）。临时执政不改朝、不改族、不写 Founder、不进王表正统。

## 2 复辟：一条铁律 + 四种情形

铁律：**同一个人一生只即一次位**（读档恢复除外）。

实现：`DataS.reigned_ids`（`"id;id"`，复用 `ActingChiefs.Append/Contains` 同款字符串工具），`Elector` 第一步就排除。

| 情形 | 现在会怎样 | 新规则 |
|---|---|---|
| 退位（`setKing` 换人）后若干年 | 宪法 5.3.4 只挡「上一任」；隔两任后他又是合法候选 → **真的会二次即位** | `reigned_ids` 挡住，只能当普通宗亲 |
| 逃亡（离国）→ 夺回 | 5.3.7 要求在本国，逃亡期不候选；回来若未即过位可以即 | 保留；已即过位则挡 |
| 儿子短命，父已退位 | 父会被当成「最近血亲」再次入选 | 同上挡 |
| 改朝后旧朝后裔想复国 | 宪法 9.5.1 明令不实现自动复辟 | v1 不做。旧朝后裔只是普通贵族；「复国」列为 v2 显式事件（打下旧都 + 血统校验） |

## 3 幼主与辅政（只记录，不加机制）

- 排序不变：嫡子 > 庶子 > 嫡孙 > 直系后代 > 兄弟 > 兄弟之子 > 同代堂亲 > 同线宗亲。`Adult` 永远是第三键，**不越过血缘档位**。
- 即位时 `!isAdult`：写 `DataS.regent_id`，本纪写「幼主即位，宗正 X 辅政」；王表仍是他本人，辅政不入王表。
- 辅政人选：族内最年长在世男性（宗正）优先；无则生母（太后）。
- 不引入「摄政王掌权」玩法机制（那是新功能，不是修 bug）。

## 4 国王与宗子分离

- 王位：全族男性按档位（宪法 5.1 七档）。
- 宗子：同一引擎，候选限定本族，**不因王位更替而重置**；宗祧不认兄终弟及、同代堂亲、叔伯上行支（宪法 6.2.1）。
- 王位落旁支时，宗子仍归大宗 → 大宗小宗树才有意义（宪法 6.5）。

## 5 分宗：脏标记 + 低频兜底（取代「每 5 年全扫」）

用户问「5 年会不会太频繁」：会。真正的成本不在判定，而在每次都要遍历全图氏族与成员。

| 机制 | 触发 | 成本 |
|---|---|---|
| 脏族扫描 | 换宗子 / 族内成年 / 族内死亡 / 建族 → 该族进 `dirty_clans`，每游戏年处理 | 常态 0–3 族，≈0 |
| 全量兜底 | 每 **20 年**一次 | O(氏族数 × 族规模)，游戏年一次，可接受 |
| 每族配额 | 每次最多分 1 支（沿用 `MAX_BRANCH_SPLIT_PER_CHIEF = 1`） | — |

候选池改 `KinIndex`（见 6），**不读 `clan.units`**——已确诊是脏缓存（`Code/Lineage/PatriarchalSystem.cs:815`，89 条日志「成员=1」，同文件 920 行自注「clan.units 是脏缓存」）。

## 6 架构与性能

```
KinIndex（唯一事实，增量维护，带 epoch）
   ↓ 只读快照（纯数据，无 Actor/Unity）
SuccessionKernel（纯函数：档位、嫡庶、绝嗣、分宗判定）
   ↓ Election { id, tier, reason, lawfulness }
Effects（唯一写世界：setKing / setChief / DataS / 国号 / ledger）
   ↓ 追加事件
Ledger → ViewModel → 历代宗子 / 世系图 / 传承核查 / 本纪 / 家谱
```

四入口全部降级为适配器，只做「取上下文 → 问内核 → 写结果」：
`pick_king`（`SuccessionTool.getKingFromRoyalClan` prefix）、`pick_from_leaders`（prefix）、`on_check_king`（单城兜底）、`on_set_king`（记录 + 锚点）。

### 6.1 性能：现状 vs 新

| 环节 | 现状 | 复杂度 | 新 | 复杂度 |
|---|---|---|---|---|
| 子女查询 | `KinshipCore.cs:116 TryGetChildIds` 线性扫全部节点 | O(N) | `children` 邻接表一次建成 | O(1) |
| 证明 | `GenealogyRepository.cs:40 Prove` 每个候选两遍祖先 BFS | O(N·D) | 根闭包一次 + 上行命中 | O(N + C·D) |
| 仓库实例 | `GenealogyArchive.Repository` 每次访问 `new GenealogyRepository(...)` | 每次分配 | 单例 + `epoch` 失效 | 0 |
| 候选池 | `CollectCandidates` 遍历全图活人 + 每人 Prove | O(N·D) | 按族取索引成员，再筛档位 | O(C·D) |

量级：N=2000 的王国一次继位，现状 ≈ 2000 候选 × 2×祖先深度（约 400 万次字典操作）+ 每候选一次全图扫描；新 ≈ 2000 次数组读 + 数百候选 × 深度 20。**10^6–10^7 → 10^3–10^4**。

> 本轮 `dotnet` 恢复失效（`NuGet.targets(649,5): Value cannot be null (Parameter 'path1')`，连既有 `Tools/build/ModBuildCheck.csproj` 同样失败，原因是本会话 `process.env` 没有 `USERPROFILE/HOME`），bench 未跑成；M1 落地时补实测。

## 7 迁移（4 步，每步可回滚）

| 步 | 内容 | 通过标准 |
|---|---|---|
| M0 | KinIndex：索引建成，`Prove/LegalChildren/Children` 走它，旧路径保留对拍 | 既有 60 用例全绿；合成谱系新旧选人结果一致（白名单除外） |
| M1 | Kernel：八级阶梯、嫡庶修正（父与母都要判）、`reigned_ids`、幼主辅政、国除→改朝 | 属性测试：王必男（Equal 法度除外）、有合法男嗣则非空、世次单调、无人二次即位 |
| M2 | 四入口接管；删 `veto_female_king`、`DataS.acting_chiefs` 摄理、`PreferLawfulSex` | 实机日志无「否决原版人选」、无「摄理」；改朝出现国号变更 |
| M3 | 分宗脏标记 + 20 年兜底 | 老档跑 300 年，日志出现「扫 N 族，分 M 支」 |
| M4 | VM 收口五窗 + 字号 6/7 | 实机截图对齐样稿 |

## 8 待拍板

1. 分宗兜底间隔：**20 年**（建议）/ 10 年 / 只靠事件不兜底。
2. 改朝后旧朝国号：ledger 保留「前朝」显示（建议）/ 完全不留。
3. 幼主辅政人：宗正（族内最年长男）优先、无则太后（建议）/ 只记太后。
