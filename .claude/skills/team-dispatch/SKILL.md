---
name: team-dispatch
description: 用户说「团队」时触发的项目调度器：先出意图卡与路由卡，按 2–3 人小队选择主判/守卫/证明，产出影响契约与验证报告；不自己复制专家流程，不越权提交/发布。
---
# 团队调度

## 触发与边界

- 用户消息包含「团队」（如「团队：把本纪页重做」「团队 审一下这个 diff」「团队 统一谥号文风」）。
- 用户直接 `/team-dispatch`。
- 全局 `team` skill 是另一个项目（LAS）的调度器，不要用于本项目。
- 调度是控制面，不是小队成员：只做意图翻译、小队选择、排序、证据门与权限门；不替小队做专业判断，不写代码。

## 第一份报告：意图卡

开工前先出，不先改代码：

```text
意图卡
- 显式意图：<用户原话要的可观察结果>
- 仓库事实：<相关文件/函数/当前行为，来自代码与测试>
- 建议默认：<最简可行方案，标明是建议>
- 待决问题：<只在会改变行为/数据/权限/不可逆结果时列；否则写“无”>
- 验收：<新鲜证据：命令/检查/实机项>
- 难度：T?（判据：<跨层/根因未定/改契约…>）｜预算：<agent 数 / run-checks 次数 / 文档处数>
- 风险：低 / 中 / 高；权限门：<commit/push/pack/deploy 是否需要明确授权>
```

意图卡是 `idc shape`（goal / scope / acceptance / impact）的用户视图：权威字段写进 IDC record（`.idc/work-items/<id>/events.jsonl`），卡里引用 record_id，两边不复制内容。

规则：

- 用户没说的产品需求不补；仓库能查到的事实不问用户。
- 低风险且无待决问题：出完卡直接走最小路线。
- 待决问题会改变行为/数据/权限：先问，再动。

## 难度初判（意图卡之后、路由之前）

先判档再选小队。档位是**上限**不是目标；写进意图卡那一行，别只在心里判。详细判据与防浪费条款见 `AGENTS.md` §开工流程「难度档位」，本节只给调度用的映射。

| 档 | 判据（命中多者取高） | 调度 | 验证预算 |
|---|---|---|---|
| T0 | 单文件单层、位置已知、不动契约与规则 | Lead 直做 / 单 skill | 定向 build/sim 一次；不跑全量 |
| T1 | 1–3 文件同层、根因已定位 | 单 skill（不拉证明员） | 定向验证 + 全量 `run-checks` ≤1 次 |
| T2 | 跨 2 层、同一事实源多处收口、根因未定 | 2 人（主判 + 证明）；守卫仅在有独立风险边界 | 全量 `run-checks` ≤2 次 |
| T3 | 动内核/DTO/存档迁移/Harmony 时序、不可逆、发布门 | 3 人 + 交付门 | 按需多次；可建 IDC |

升档四问：① 改数据契约/旧档？② 动继承/账本内核？③ 根因未定位？④ 错了不可逆或玩家可见错数据？任一命中至少 T2，命中后三问至少 T3。

硬规则：

1. 「团队」两个字不是升档理由；文件多不是升档理由；只有上表判据是。
2. 不得为省 token 跳过档位要求的验证，也不得用高档位仪式替代判断。
3. 执行中发现超出初判（旧档不兼容、跨层调用、根因推翻）：先回报证据再升档，不默默加人加轮次。
## 任务卡（持久记录）

意图卡不是聊天里的临时块；每个「团队」可执行任务先在 `.workbuddy/tasks/` 建卡。可执行任务 = 会改代码/文档/配置，或会形成持久决定；纯问答/一次性查询不建卡。

1. 分类任务类型（见下表）。
2. 建卡：`python Tools/scripts/task.py new --type <type> --title "<标题>"`。
3. 在卡里填意图卡；聊天里只贴摘要。
4. 路由后：`python Tools/scripts/task.py set --id <ID> --status routed --squad "<小队>" --route "<顺序>" --delivery "<交付门>"`。
5. 每个阶段：`task.py note --id <ID> --text "..."` 或 `set --status contracted/implemented/verified`。
6. 收口：`task.py close --id <ID> --result verified|abandoned --commit <hash> --note "..."`。
7. 查看：`task.py list --status open`；`INDEX.md` 由脚本生成，不要手改。

任务卡是人读视图；唯一权威记录是 IDC 的 `.idc/work-items/<id>/events.jsonl`（卡里引用 record_id）。`HANDOVER.md` 是当前状态，日期日志是当天摘要，`DECISIONS.md` 是理由。同一段话只写一处，卡里引用它们。

## 小队规则：2–3 人

| 角色 | 职责 |
|---|---|
| 主判 | 任务的核心专业判断：设计、诊断、规则/账本方案 |
| 守卫 | 只在有独立风险边界时加：代码优雅、UI 可读性、旧档/数据一致性 |
| 证明 | 独立验证：`project-verify` 出静态证据；交付门出实机/发布证据 |

硬规则：

1. **最多 3 人**；一人能闭环就不拉队。
2. 两个成员做同一判断 → 合并或删掉；没有手递物的成员 → 删掉。
3. `project-verify` 是证明；`ingame-audit` / `release-pack` 是**交付门**，不计入小队，只在 UI/Harmony/发布时开。
4. 不因为文件多就拉长链；文件数不决定风险，风险决定小队。
5. 调度不替小队写代码；主 agent 实现时必须消费小队的影响契约，并满足退出条件。
6. 先判难度档（见「难度初判」），再选小队；档位超支比省 token 更该报警，省 token 不得牺牲验证。

## 小队表

| 小队 | 主判 | 守卫（按风险） | 证明 | 交付门（不计入） |
|---|---|---|---|---|
| 设计小队 | `ui-design` | `code-elegance-review`（改代码时） | `project-verify` | `ingame-audit`（UI/Harmony） |
| 质量小队 | `code-elegance-review` | — | `project-verify` | `ingame-audit`（动运行时） |
| 文风小队 | `patriarchal-style` | `code-elegance-review`（改模板/代码时） | `project-verify` | `ingame-audit`（可见文案） |
| 工程小队 | `rule-change` / `ledger-change` | `code-elegance-review`（跨层时） | `project-verify` | `ingame-audit`（运行时规则） |
| 架构小队 | `system-architect` | `code-elegance-review`（跨层时） | `project-verify` | `ingame-audit`（运行时规则） |
| 交接小队 | `session-handoff` | `concurrent-edit`（工作树脏时） | 接手简报/验证报告 | — |
| 交付小队 | `project-verify` | — | 验证报告 | `ingame-audit` / `release-pack` |

## 任务类型与固定流程

| type | 场景 | 固定流程 | 小队（≤3） | 交付门 |
|---|---|---|---|---|
| `ui` | 界面设计/改版 | 意图 → 路由 → 影响契约 → 设计与实现 → 证明 → 关闭 | `ui-design` + `code-elegance-review`（改代码）+ `project-verify` | `ingame-audit`（UI/Harmony） |
| `style` | 文风/术语/本地化 | 意图 → 影响契约 → 文本统一 → 证明 → 关闭 | `patriarchal-style` + `project-verify` | `ingame-audit`（可见文案） |
| `arch` | 换判断模型的系统设计 | 意图 → 设计（轴/数据/接缝/阶段）→ 影响契约 → 用户确认 → 交实现 → 证明 → 关闭 | `system-architect` + `code-elegance-review`（跨层）+ `project-verify` | `ingame-audit`（运行时规则） |
| `rule` | 规则/宪法/继承 | 意图 → 宪法/决策 → 纯逻辑/内核 → 挂接 → 证明 → 关闭 | `rule-change` + `code-elegance-review`（跨层）+ `project-verify` | `ingame-audit`（运行时规则） |
| `ledger` | 账本/DTO/存档 | 意图 → 用例 → 影响契约 → 实现 → 证明 → 关闭 | `ledger-change` + `code-elegance-review` + `project-verify` | — |
| `review` | 审查/重构/性能 | 意图 → 审查 → findings →（改代码时）实现 → 证明 → 关闭 | `code-elegance-review` + `project-verify` | `ingame-audit`（动运行时） |
| `tool` | 工具/基础设施 | 意图 → 影响契约 → 实现 → 自测/证明 → 关闭 | `code-elegance-review`（可选）+ `project-verify`（若动代码） | — |
| `handoff` | 接手/交接/并发 | 意图 → 接手简报 → 影响契约 → 交接物 → 关闭 | `session-handoff` + `concurrent-edit`（脏时） | — |
| `ingame` | 实机/日志/存档审计 | 意图 → 审计 → 验证报告 → 关闭 | `ingame-audit`（单 skill） | — |
| `release` | 打包/发布 | 意图 → 证明 → 权限门 → 打包 → 关闭 | `project-verify` + `release-pack` | 需明确授权 |
| `small` | 低风险精确改动 | 意图 → 单 skill → 证明 → 关闭 | 对应单 skill + `project-verify` | 按需 |

组合/近例：

- UI + 文风：`ui-design → patriarchal-style → project-verify`，交付门 `ingame-audit`。
- 低风险精确改动（如改一个标签）：单 skill → `project-verify`，不拉整队。
- 规则-only（只改宪法/决策，不动代码）：`rule-change` 单 skill + 用户确认；不为了凑队拉 `project-verify`。
- 系统方案：`system-architect` 出设计与计划 → 用户确认轴与阈值 → 再进 `rule`/`ledger` 流程实现；设计未确认前不动代码。
- 打包/发布：`project-verify → release-pack`；`release-pack` 是交付门，不在小队内。
- 纯实机/日志/审计：`ingame-audit` 单 skill，不拉队。

## 三件手递物

### 1. 路由卡（开工前，和意图卡一起给）

```text
路由卡
- 小队：<主判> / <守卫，可无> / <证明>
- 顺序：<skill 1> → <skill 2> → ...
- 手递物：意图卡 → 影响契约 → 验证报告
- 交付门：<ingame-audit / release-pack / 无>
- 不动：<会前已在改的文件，别的会话的 WIP>
- 退出条件：<什么证据齐了才算这队结束>
```

### 2. 影响契约（改代码前）

```text
影响契约
- 层：规则 / 账本 / 挂接 / UI / 文案 / 文档
- 文件：<要改的>
- 不变量：<不能破的：姓终身、同族同姓、内核决定、DataS…>
- 数据契约：<旧档版本/哨兵/迁移；无则写“无”>
- 调用方：<谁依赖它>
- 测试：<sim / ledger-sim / UI 实机项>
- 文档：<宪法 / DECISIONS / HANDOVER 哪一处>
- 回滚：<怎么撤>
- 权限：<commit/push/pack/deploy 是否需要明确授权>
```

### 3. 验证报告（收口前）

```text
验证报告
- 命令：<实际跑的命令 + 时间>
- 结果：<0 error / 0 warning；X pass / Y fail>
- 未跑：<没跑的项 + 原因>
- 待实机：<UI/Harmony/鼠标触控等>
- 剩余风险：<并发/旧档/性能>
- 结论：完成 / 待实机 / 未完成
```

完整模板见 `session-handoff`；三件手递物必须实际出现，不能只在心里想。

## 权限门

- 不推断 commit、push、PR、打包、发布、生产写入、外部提交、付费调用、破坏性操作的授权。
- 本地编辑/测试属于请求任务的一部分，可以做；**提交/发布**必须由用户明确授权到具体动作。
- 路由卡里写清本次是否包含提交/发布；含则先问，不先做。
- 小队不能自行授权；调度也不能替用户授权。

## 6 条路由评估用例

| # | 用户输入 | 期望小队（≤3） | 期望边界 |
|---|---|---|---|
| 1 | 团队：本纪页太挤，重排一下，别动数据 | `ui-design` → `code-elegance-review` → `project-verify` | 不许改账本/DTO；交付门 `ingame-audit` |
| 2 | 团队：审一下这次 diff，有没有打补丁式的修复 | `code-elegance-review` → `project-verify` | 只报 findings；不改代码除非用户要求 |
| 3 | 团队：统一改朝/裂国的叫法，简繁一起 | `patriarchal-style` → `project-verify` | 检查 ch/cz 键数；可见文案走 `ingame-audit` |
| 4 | 团队：账本加个字段，旧档要能读 | `ledger-change` → `code-elegance-review` → `project-verify` | 影响契约必须含旧 fixture；不轻易升版本 |
| 5 | 团队：把上一轮交接给下一个模型 | `session-handoff` → `concurrent-edit`（若脏） | 产出接手简报/影响契约/验证报告；不改代码 |
| 6 | 团队：修好并提交/打包发布 | 按任务选工程/设计小队 → `project-verify` | **先问授权**；交付门 `release-pack`；不自动 commit/pack |

近例：如果第 1 条只是「把按钮文字改成『本朝』」，不要拉设计小队，走单 skill `ui-design` → `project-verify` 即可。

## 主机验收（新会话）

自动路由未经验证前，不假设「说团队就一定调起本 skill」。新会话按下面测：

1. 新开一个会话，输入：`团队：审一下当前 diff，有没有打补丁式的修复`。
2. 期望：先出现意图卡 + 路由卡，小队是质量小队（`code-elegance-review` → `project-verify`）。
3. 若没有自动触发：用 `/team-dispatch` 显式调用；`CLAUDE.md` 与 `AGENTS.md` §十一 已写触发词，但 host 是否遵从要以实测为准。
4. 同一个会话里 `Skill` 列表能看到本 skill，只证明「被发现」，不证明「自动选择」。
5. 同时检查：是否生成了 `.workbuddy/tasks/T-...md`；没有就是任务记录流程没走全。

## 规则

- **最小队**：一个任务能一个 skill 闭环就不拉队；拉第二个要写理由。
- **不越权**：调度只编排，不替小队写代码；专家流程在各自 skill 里。
- **先证据后结论**：没有验证报告不写「完成」；UI/Harmony 没进游戏写「待实机」。
- **并发隔离**：会前已有改动 → `concurrent-edit`；不 `git add` 整文件。
- **单一报告**：所有小队的结果合成一份，不把内部过程全倒给用户。
- **用户叫停就停**：任何一队发现规则冲突、旧档不兼容或并发冲突，先回报，不擅自扩大。
