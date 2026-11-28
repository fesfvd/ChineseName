# 宗法制 AI Engineering Playbook

## Principles

- Read the project-root `IDC.md` first when the framework is installed; it is the operating pointer, not a replacement for project facts.
- Think before coding and read current code before proposing implementation.
- Translate ordinary language into an executable task without inventing product behavior.
- Present user-facing conclusions, reports, and status in the user's resolved language preference; preserve code, commands, identifiers, APIs, and maintainer-only document conventions unless translation is requested.
- Make the smallest correct change; avoid speculative abstractions and adjacent cleanup.
- Preserve unrelated workspace changes.
- Use the narrowest check that proves the behavior, then expand verification according to risk.
- Require explicit authorization for external writes, production operations, destructive actions, and paid calls.
- Treat a Skill as one professional capability and a squad as two or three complementary Skills closing one outcome.

## Requirement Translation

Classify task information internally:

- **Explicit intent**: stated by the user.
- **Repository fact**: proven by source, configuration, tests, or runtime evidence.
- **Proposed default**: the simplest recommended approach, labeled as a proposal.
- **Open decision**: an ambiguity that changes behavior, data, permissions, privacy, cost, or irreversible effects.
- **Presentation preference**: explicit user language first, then current user language, then an explicitly established target-audience language for final user-facing output.

Ask only about open decisions. Discover files, tests, architecture, and implementation details independently.

## Task Contract

Capture each actionable request before substantial work and promote durable work
to `IDC-<PROJECT>-<YYYYMMDD>-<NNN>`. `.idc/work-items/<id>/events.jsonl` is the
single authoritative record; `.workbuddy/tasks/` cards are a human-readable view
that references the record id — do not duplicate content between them.
[`docs/TASK_SCENARIOS.md`](docs/TASK_SCENARIOS.md) supplies
mutable labels. Current impact and uncertainty derive dynamic obligations.

For non-trivial work, establish:

```markdown
- Goal:
- Scope:
- Preserve:
- Acceptance:
- Risks:
- Verification:
- Presentation language:
- Repository facts:
- Proposed defaults:
- Open decisions:
```

Skip a written contract for obvious, one-file, low-risk corrections.

Write acceptance as separate checkable statements (`a-001`, `a-002`, ...) instead of one catch-all
sentence: each names an observable behavior or command and its pass condition. When scope
legitimately changes, amend the statements; do not let them drift unrecorded.

Attach each evidence item to the acceptance id it proves (`idc add-evidence --acceptance a-001`).
Evidence without an acceptance id satisfies no gate and will block closure; run `idc show` before
`idc close` to list the ids still pending.

## Adaptive Effort

Assess difficulty (clarity, uncertainty, coupling), consequence (impact and
reversibility), and delivery intent (exploration, quick result, maintained
change) separately. A short diff is not proof of low risk. Use a compact note
in the existing task record; no score sheet or extra approval is required.

| Mode | Use when | Effort boundary |
|---|---|---|
| Light | The solution is clear, localized, reversible, and low impact | Direct change plus the smallest fresh check proving acceptance; no ceremonial squad, separate design document, or new test framework |
| Standard | Maintained behavior or known component interactions need work | Inspect affected consumers; short plan when useful; focused regression or integration checks |
| Intensive | Uncertainty, coupling, or high consequences require more proof | Add investigation, review, and checks only for the specific unresolved or consequential boundary |

Choose the smallest mode supported by evidence; use standard while the path is
unclear. Reassess after initial inspection, failed assumptions, and before
substantially expanding work. Escalate for a failed reproduction, unresolved
cause, or newly discovered consumer/data/trust boundary. Attribute failures
before broadening checks. Downgrade when evidence isolates the change or proves
existing checks sufficient; cancel optional work that is no longer useful.

Every added check must cover acceptance, a plausible regression, a changed
boundary, or a mandatory project rule. Read-back, manual inspection, or a
representative local run can suffice for a simple correction. Add automated
tests for meaningful maintained behavior or recurring failures, not merely to
mirror the implementation. Run broader suites only when the affected boundary
or project rules justify them.

Every added guard, retry, fallback, compatibility layer, or abstraction must
address a concrete failure or current requirement. Validate at real trust
boundaries, reuse established error handling, and avoid duplicated internal
checks, swallowed errors, or speculative generality. For a bounded prototype,
state supported inputs and prove the useful path without silently dropping
accepted behavior.

Stop when acceptance and applicable obligations/checks are satisfied and no
material contradiction remains. Repeat verification only for relevant changes,
new evidence, or a required gate. If a time budget expires first, report the gap
instead of weakening acceptance or claiming completion. Speed never waives
authorization, recovery, security/privacy obligations, or required project
checks. Record material effort changes and reasons through existing task events;
report actual verification and material omissions concisely.

## Workflow By Risk

Risk sets the required proof and gates. Effort mode controls the work needed to meet them.

| Risk | Boundary | Workflow |
|---|---|---|
| Low | Local module; no persisted data, API, permission, or production impact | Read -> edit -> focused check -> verify |
| Medium | Cross-module, UI flow, contract adaptation, generated artifact | Contract -> specialist if needed -> implement -> test -> review -> verify |
| High | Authentication, authorization, persisted schema, billing, privacy, destructive or production effect | Contract -> test/contract -> implement -> security/review -> verify -> permission gate |

## Squad Selection

- `SQUADS.md` is the only formation registry; routing and intent cards live in the
  `team-dispatch` Skill; difficulty tiers live in `AGENTS.md` (开工流程).
- The router/control plane is not a squad member. Direct low-risk work does not
  need a ceremonial squad.
- Use `meta-skill-designer -> skill-creator` when designing or evolving the Skill system itself.

## Daily Loop

1. Translate the request and resolve blocking product ambiguity.
2. Locate the production entry, direct call path, consumers, and existing tests.
3. Define the smallest failing reproduction or acceptance condition.
4. Change the fewest necessary files.
5. Run the focused checks needed to resolve current evidence gaps.
6. Inspect the diff for unrelated changes and cross-file synchronization requirements.
7. Ensure fresh verification covers the final state. Repeat checks when relevant changes require them.
8. Report evidence, omitted checks, residual risk, and gated external actions.
9. Run `idc learn-check --project . --json` when closing a task group. If it returns `due`, run the
   learning-curation pass and close it with `idc learn-session`; a checkpoint without a recorded
   session keeps every learned change deferred. IDC 1.2.0 can still report `due` after a recorded
   session (`completed_since_review` equal to the total; observed 2026-11-17 after reviewing all 96
   records): trust `learning-state.json` (`session_count`, `last_review_at`) and do not re-review
   the same records.

## Verification Commands

Project checks live in `docs/TOOLS.md` (command table, per-change minimums) and
`.claude/skills/project-verify/SKILL.md` (gates and pass criteria). This file
does not copy commands.

Tests are evidence for specific claims, not proof that every requirement is met. Re-read acceptance criteria before completion.

## Safety Boundaries

Explicit authorization is required before:

- commit, push, pull request, release, or deployment;
- production database or storage writes;
- paid or quota-consuming external calls;
- secret or credential changes;
- destructive cleanup or migration.

Never print secrets or private production data. Prefer dry-run and read-only modes. Protect unrelated worktree changes.

## Completion Standard

Before claiming completion, report:

- What changed and why.
- Files, contracts, or interfaces affected.
- Commands actually run and their results, with the raw values they printed: paste the command and the number it output (e.g. `git diff --shortstat` → 94 files, 2305 insertions, 4274 deletions), never a hand-copied or rounded figure. Numbers and line references in reviews, decisions and handoff notes carry a symbol anchor (`path/file.cs:123`) so the next reader can re-run and compare; a re-measured value that differs from the write-up is a defect in the write-up. Example drift: `docs/decisions/D193.md:18` kept 5514 after the suite reported 5519.
- Manual checks actually performed.
- Known limitations, skipped checks, and residual risks.
- Any next action that remains permission-gated.

Close as `completed` when the authorized scope is done, including work that still needs in-game
verification, which must be stated as such. Reserve `unresolved` for an open root cause or a result
that needs evidence you cannot obtain; do not use it to mean "static checks passed, not yet
played", or the open-item list stops reflecting reality.
