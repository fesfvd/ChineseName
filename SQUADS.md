# 宗法制 Professional Squads

This file registers reusable two- or three-Skill formations around project outcomes. The router selects a squad; it is not counted as a squad member.

Member name conventions: names in backticks with a `(host)` suffix are host/global
Skills, not project Skills; everything else lives in `.claude/skills/`. A member
named `main agent` means the primary agent implements directly without a Skill.

Read `AGENTS.md` for current architecture and `AI_ENGINEERING_PLAYBOOK.md` for risk and permission rules.

## Formation Rules

- Prefer two Skills: primary judgment plus independent proof.
- Add a third only for a distinct material domain or risk boundary.
- Name the artifact passed at every handoff.
- Keep implementation with the main agent unless a project-specific implementation Skill is genuinely useful.
- Do not create a squad for obvious low-risk work that direct implementation and focused verification can close.
- Derive dynamic obligations from current risk and evidence; activities may repeat in any safe order. Legacy compatibility note: a pipeline phase path per task type is an import hint, not the current lifecycle.

## Registered Squads

### Learning Curation

| Field | Definition |
|---|---|
| Outcome | Periodically extract evidence-backed project rules and remove stale or duplicate guidance |
| Activity hints | observe -> learn -> review |
| Members | `code-reviewer` (host) -> `verify` (host) |
| Handoff | Cadence report, completed-task evidence, candidate table, duplicate/supersession links |
| Exit | Every candidate has a human disposition, the proof check passes, and the review window is reset |
| Permission | Updating project guidance, Skills, tests, or squads requires explicit human acceptance |

### Bug Resolution

| Field | Definition |
|---|---|
| Outcome | Locate an unknown root cause, implement the smallest fix, and prove the original symptom is resolved |
| Activity hints | discover/debug -> build -> verify |
| Members | main agent -> `verify` (host) |
| Handoff | Reproduction, first broken layer, evidence, root cause, and regression target |
| Exit | Original symptom and relevant regressions have fresh evidence |
| Permission | Production evidence or writes follow project policy |

### Cross-Layer Feature

| Field | Definition |
|---|---|
| Outcome | Implement a feature that changes interfaces, persistence, routing, or multiple consumers |
| Activity hints | design/architecture -> build -> verify -> review when obligated |
| Members | `system-architect` -> `code-reviewer` (host) -> `verify` (host) |
| Handoff | Contract/impact map -> implementation diff and risks -> acceptance evidence |
| Exit | No blocking findings and acceptance checks are supported |
| Permission | Migration, external write, and release remain separately authorized |

### Skill System Design

| Field | Definition |
|---|---|
| Outcome | Derive or improve the project's professional roster and squads |
| Activity hints | learn/design -> build |
| Members | `meta-skill-designer` (host) -> `skill-creator` (host) |
| Handoff | Role map, squad contracts, trigger hypotheses, and evaluation plan |
| Exit | Candidate Skills have realistic positive, near-miss, handoff, and safety evaluations |
| Permission | Installation and publication remain explicitly authorized |

## Project Squads

实际派工用的八张项目小队；触发、意图卡与路由在 `team-dispatch`，本文是唯一注册表。

| 小队 | 主判 | 守卫（按风险） | 证明 | 交付门（不计入） |
|---|---|---|---|---|
| 设计小队 | `ui-design` | `code-elegance-review`（改代码时） | `project-verify` | `ingame-audit`（UI/Harmony） |
| 质量小队 | `code-elegance-review` | — | `project-verify` | `ingame-audit`（动运行时） |
| 文风小队 | `patriarchal-style` | `code-elegance-review`（改模板/代码时） | `project-verify` | `ingame-audit`（可见文案） |
| 工程小队 | `rule-change` / `ledger-change` | `code-elegance-review`（跨层时） | `project-verify` | `ingame-audit`（运行时规则） |
| 架构小队 | `system-architect`（宏观） | `code-elegance-review`（跨层时） | `project-verify` | `ingame-audit`（运行时规则） |
| 计划小队 | `impl-plan` | `code-elegance-review`（动契约时） | `project-verify` | — |
| 交接小队 | `session-handoff` | `concurrent-edit`（工作树脏时） | 接手简报/验证报告 | — |
| 交付小队 | `project-verify` | — | 验证报告 | `ingame-audit` / `release-pack` |

Routing (who is picked for a task) lives in the `team-dispatch` Skill; difficulty
tiers and escalation questions live in `AGENTS.md` (开工流程). This file only
registers formations.

## Evaluation

For each registered squad maintain:

- positive selection cases;
- near misses that should route elsewhere;
- handoff usability cases;
- permission-boundary cases;
- one case proving the third member is necessary, when present.

Legacy templates called the activity-hint field `Phase route`; retain that name
only when importing an old contract. It is not a fixed state machine.
