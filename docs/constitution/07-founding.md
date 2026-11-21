# 第七章 开国与法统

> 《宗法制度宪法》分章之一。索引、效力声明与阅读约定见 [docs/PATRIARCHAL_CONSTITUTION.md](../PATRIARCHAL_CONSTITUTION.md)。条文编号跨章连续（如 2.4.1、11.6），引用编号即可，不必带文件名。

## 7.1 建国的定义

7.1.1 “建国”指建立一个新王国。它有两种法统性质：

- `Dynastic`：有新王朝、有太祖、可立皇家氏族；
- `Provisional`：没有新王朝、没有太祖，只是临时政权。

7.1.2 “开国”与“继承”不同。开国产生太祖；继承不产生太祖。

7.1.3 建国五路必须同规：

1. 世界首文明；
2. 普通城市自立；
3. 叛乱/起义；
4. 神启；
5. 破碎王冠。

7.1.4 五路都必须经过 `KingdomManager.makeNewCivKingdom` 的同一门面。不得在某一路径单独写“女性找替身”“首文明特例”“叛乱直接立王”。

## 7.2 开国资格

7.2.1 硬条件：

- 存活；
- 是文明成员；
- 男性；
- 不是已有王国的现任国王（防止重复开国）。

7.2.2 女性 → `Rejected`。不转 Provisional 开国、不找替身、不立新族、不产生女性太祖。任何种族都一样，精灵也不例外。

7.2.3 男性且 `MaleFoundingAllowed = true` → `Dynastic`，`FounderId = ActorId`。

7.2.4 男性且 `MaleFoundingAllowed = false` → `Provisional`，`ProvisionalHolderId = ActorId`；不写 Founder，不立皇家氏族。

7.2.5 开国与立族是两件事。男性可以开国但暂时无族；只要法统是 Dynastic，后续可由 `trySetRoyalClan` 或成年立族补上。不得因为“无族”拒绝开国。

7.2.6 女性被拒绝后，城市不得建立新王国。若城市原属某国，保留原属；若城市已无主，保持无主，等待男性或既有法统处理。不得生成“无王朝但由女性开国”的中间态。

## 7.3 世界首文明

7.3.1 世界首文明也受 7.2 约束。第一位文明领袖是女性 → 不建国；世界可以暂时没有第一个文明，直到男性出现。不得用替身、不得用神启绕过。

7.3.2 首文明建立时可能还没有城市/地块。此时只写“待定王朝”记录：

- `polity_authority = Dynastic`；
- `dynasty_founder_id = ActorId`；
- 不调用完整 `newClan` 事务；
- 等城市、氏族、文化可用后再补正式立族。

7.3.3 不得在无城市时调用 `newClan`，否则会出现无地之族、空族姓、收族失败。

## 7.4 普通建国、叛乱、神启、破碎王冠

7.4.1 普通城市自立：城主必须是男性；女性城主不能带城自立。

7.4.2 叛乱：叛军领袖必须是男性；女性领袖不能建立新王国。她可以继续作为原国的城主/贵族，但不得开国。

7.4.3 神启：神启只改变“谁提出”，不改变资格。女性被神启也不能开国。

7.4.4 破碎王冠：`DISABLE_SHATTERED_CROWN = true` 时，不走原版裂国；按绝嗣/临时执政处理。不得让破碎王冠绕过开国资格。

7.4.5 所有路径的失败都必须返回“不建国”的安全结果，不得把 `__result` 设成 true 却什么都不做。

## 7.5 法统状态机

7.5.1 状态只有三个：

| 状态 | 含义 | 关键数据 |
|---|---|---|
| `None` | 无王国/法统已断 | 清空 live 键，历史留 ledger |
| `Provisional` | 临时非王朝 | `provisional_holder_id` 有值；`dynasty_founder_id` 可保留旧值 |
| `Dynastic` | 王朝 | `dynasty_founder_id` 有值（旧档可为 -1） |

7.5.2 允许的迁移：

| 从 | 到 | 触发 | 写入 |
|---|---|---|---|
| None | Dynastic | 男性开国且允许建朝 | Founder=Actor，Authority=Dynastic |
| None | Provisional | 男性开国但禁止建朝 | Holder=Actor，Founder=-1 |
| Dynastic | Dynastic | 合法继承（含精灵/母系女性） | 不改 Founder |
| Dynastic | Provisional | 无本性别继承人，异性承接/无血亲 | Holder=继承人；保留 Founder |
| Provisional | Dynastic | 旧朝合法本性别继承人出现 | 清 Holder；保留 Founder |
| Provisional | Provisional | 临时持有人更替 | 换 Holder |
| 任意 | None | 王国灭亡 | 清 live 键；ledger 记录 |
| Provisional | Dynastic（新朝） | 男性以新朝取代 | 新 Founder；旧朝结束 |

7.5.3 禁止的迁移：

- 女性开国：None → Dynastic 且 Founder=Female；
- 临时执政直接改 Founder；
- 临时执政把 `royal_clan_id` 改成自己的族；
- 无血亲男性以“复辟”为名继承旧 Founder；
- 旧档无 Founder 时伪造一个太祖。

7.5.4 旧档 `dynasty_founder_id = -1` 且 Authority=Dynastic 时，标为“太祖不可考”，允许继续继承；不得回填假 id。新朝建立时必须写真实 Founder。

## 7.6 女性与法统

7.6.1 任何法度下女性永远不是 `dynasty_founder_id`、不是 `founder_actor_id`、不是小宗始祖（v1.16，11.21；原平权例外废止）。女性仍不是 `Founder`，也不因任何身份取得氏族始祖身份（6.5.4）。

7.6.2 女性可以：

- 在 `MaleOnly` 下作临时执政；
- 在 `FemaleOnly` / `Equal` 下作正常王朝君主；
- 作既有氏族的宗子（按宗祧法度）；
- 归宗、入别支。

7.6.3 女性不可以：

- 开国；
- 建立新氏族；
- 建立小宗；
- 以临时执政身份改朝换代；
- 以“女王”名义把夫族变成皇家氏族。

7.6.4 父系下女性临时执政的子女，若父不是前任国王，则不沿父系成为旧朝后代；不得把子女回填为旧朝法统。母系/平权下女性君主的子女按对应 DescentLaw 判定。

## 7.7 无血亲继承人

7.7.1 无任何血亲候选人时，允许从本国城主中选一名**临时执政**：

- 写 `Provisional`；
- 不写 Founder；
- 不改 `royal_clan_id`；
- 不立族；
- 下次继承仍先搜索旧朝血亲。

7.7.2 这名城主不是“太祖”，不是“代立”，不得称“新朝”。UI 应显示“临时执政”，不得显示“某某朝太祖”。

7.7.3 **[v1.3 已废止]** 原「王国可以灭亡」不再适用，见 11.9.1。「不得为了保住王位而拉外国人或无血缘路人」仍然有效。
