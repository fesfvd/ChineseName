# 项目入口

工程规矩与路径以 `AGENTS.md` 为准。任务记录主从：IDC 权威记录在 `.idc/work-items/`（`events.jsonl`），`.workbuddy/tasks/` 卡是人读视图（可执行任务先 `python Tools/scripts/task.py new`，卡里引用 record_id，两边不复制内容）。项目级 skill 在 `.claude/skills/`；小队 formation 只在 `SQUADS.md` 注册，路由只在 `team-dispatch`。用户消息含「团队」时先调用 `team-dispatch`；若未自动触发，用 `/team-dispatch`。
