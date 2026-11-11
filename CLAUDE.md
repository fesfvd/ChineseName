# 项目入口

工程规矩与路径以 `AGENTS.md` 为准；项目级 skill 在 `.claude/skills/`，任务记录在 `.workbuddy/tasks/`（可执行任务先 `python Tools/scripts/task.py new`）。用户消息含「团队」时先调用 `team-dispatch`；若未自动触发，用 `/team-dispatch`。
