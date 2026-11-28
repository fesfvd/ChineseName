# Intent-Driven Coding Project Marker

This file marks a project that uses Intent-Driven Coding. It is the first file
an AI coding assistant should read after entering this repository.

## Use This Project

1. Identify the current host platform and read its matching adapter guidance.
2. Read `AGENTS.md` for this project's architecture and
   `AI_ENGINEERING_PLAYBOOK.md` for its workflow.
3. Capture actionable requests before substantial work. Promote durable work to
   `IDC-<PROJECT>-<YYYYMMDD>-<NNN>`, keep scenario codes as mutable labels, and
   treat `events.jsonl` as authoritative. `templates/IDC_TASK.md` documents the
   generated projection; dynamic obligations control what must be proved next.
4. Inspect current source, configuration, tests, and runtime evidence before
   deciding implementation details.
5. Apply Adaptive Effort from `AI_ENGINEERING_PLAYBOOK.md`: choose light,
   standard, or intensive work from difficulty, impact, and delivery intent;
   reassess as evidence changes. Direct low-risk work needs no squad. Otherwise
   use the smallest sufficient route in `SQUADS.md` and read Skills on demand.
6. Require fresh verification evidence before claiming completion.
7. Ask only for decisions that change behavior, data, privacy, permissions,
   cost, or irreversible effects. Never infer authorization for commit, push,
    deployment, production writes, paid calls, or destructive actions.
8. At project checkpoints, run `idc learn-check --project . --json`. Keep the
   interaction quiet when it returns `quiet`; only route the low-frequency
   `learning-curator` squad when it returns `due`. Accept, merge, defer, reject,
   or retire candidates explicitly before changing durable project guidance.

## IDC Sources

- Method source and platform installation: the cloned IDC repository's
  `AI_START_HERE.md` and `docs/INSTALLATION.md`.
- Task classification: `docs/TASK_SCENARIOS.md`.
- Authoritative task record: `.idc/work-items/<record-id>/events.jsonl`.
- Generated task projection: `.idc/tasks/<task-id>.md`.
- Project facts: current source, configuration, tests, and `AGENTS.md`.
- Project workflow: `AI_ENGINEERING_PLAYBOOK.md`.
- Accepted formations: `SQUADS.md`.

This marker is an operating pointer, not a copy of the entire framework. Do not
replace it with project facts or treat its presence as proof that host routing
has been accepted.
