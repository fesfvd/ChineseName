# docs 索引

四层分工，**规则只有一份**：

| 层 | 文件 | 管什么 |
|---|---|---|
| 规则 | `PATRIARCHAL_CONSTITUTION.md` | 宗法宪法 **v1.5**：王位五步阶梯、嫡庶、幼主、王祧分离、宗祧成丁、族属、分宗、群雄逐鹿。改规则先改这里。 |
| 取舍 | `DECISIONS.md` | D1–D74，每条记「选了什么 / 为什么 / 放弃了什么」。 |
| 现状 | `HANDOVER.md` | 当前状态、D50–D74 变更索引、规则摘要、43 个数据键、校验数字、实机清单、已知缺陷、接手顺序、交接检查表。 |
| 进度 | `BACKLOG.md` | U 编号待办与完成状态、最新全量校验数字。 |
| 缺陷 | `ISSUES_2026-11-06.md` | Q1–Q41 台账：现象、截图、期望、初判位置、状态。 |
| 实机 | `CHECKLIST_INGAME.md` | 按窗分组的验收清单，可直接勾。 |
| 实现主线 | `WorldBox「一米_中文名」宗法  继承内核重写方案.md` | P0–P6 分期、Kernel 接口、KinIndex 字段、接管点、迁移与风险。 |
| 规格 | `SUCCESSION_SPEC.md`、`CLAN_SPEC.md` | 继承与氏族的规格对照（候选池口径已按 v1.5 改）。 |
| 专题 | `CHRONICLE_DATA.md`（编年数据）、`UI_DESIGN_SYSTEM.md`（UI 设计系统） | 单点说明，非规则。 |
| 实施计划 | `superpowers/plans/2026-11-07-chronicle-kin-window-feedback.md` | Q42–Q49 根因、四阶段修复与测试/实机验收。 |
| 内测 | `BETA_FEEDBACK.md`、`BETA_TASKS.md` | 零提问双击收集、维护者分诊、可选深测清单。 |
| 历史 | `archive/` | 已归档，**不要据此实现**；每份文件头有横幅。 |

## archive 里有什么

| 文件 | 内容 | 为什么归档 |
|---|---|---|
| `HANDOVER_LOG_2026-11.md` | 原 HANDOVER 第 4 节（11-04～11-05 新增）与第 12–31 节全文 | 与 DECISIONS 重复，且第 12/13/17 节描述的 720×840 整屏窗已被 D61 撤回 |
| `LINEAGE_CHANGES.md` | 2026-11-03 那一轮改动的总览（数据键、挂接点、行为变化） | 内容已并入 HANDOVER 第七节与宪法 |
| `DESIGN_LINEAGE_KERNEL.md` | 内核重写顶层设计 v2（KinIndex→Kernel→Effects→Ledger→VM） | 已被外部方案取代，架构思想保留在方案里 |
| `HANDOFF_LINEAGE_REWRITE.md` | 给接手者的重写交接稿（41 条问题、D1–D10 难点、11 条硬约束） | 问题已进 ISSUES，约束已进宪法/方案 |
| `PROMPT_FOR_DESIGN_AGENT.md` | 发给设计 agent 的提示词 | 一次性投递物 |
| `KINGDOM_LINEAGE_PLAN.md` | 早期王位世系计划 | 已由 D66/D67 落地 |
| `CHRONICLE_DATA_BRIEF.md` | 给「第二个会话」的编年任务书 | 任务已实施，口径进了 `CHRONICLE_DATA.md` |
| `SAVE_AUDIT.md` | 存档审计脚本口径（v3/v4 账本） | 脚本仍在 `Tools/scripts/audit-save.py`，口径说明留档 |
| `PLAN_ISSUES_PHASES.md` | P0–P5 的 32 问题分阶段计划 | 已完成，后续按方案的 P1–P6 |

## 一条规矩

同一件事只写一处：规则写宪法、理由写 DECISIONS、现状写 HANDOVER、待办写 BACKLOG。别在 HANDOVER 里重抄规则条文，也别在 DECISIONS 里改规则——抄一遍就多一处会过期的副本。
