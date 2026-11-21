# 项目记忆入口（已合并）

长期工程约定已合并至模组根 `AGENTS.md`；本文件只保留入口，不再重复维护规则或进度。

1. `AGENTS.md`：工程规矩、代码纪律、构建校验、架构与陷阱。
2. `docs/HANDOVER.md`：当前状态、未决项、下一步。
3. `docs/PATRIARCHAL_CONSTITUTION.md`：游戏规则唯一源。
4. `docs/DECISIONS.md`：取舍与理由（只查，不改规则）。
5. `docs/CHECKLIST_INGAME.md`：本轮临时验收单；`docs/reference/` 参考资料；`docs/archive/` 历史。
6. `.claude/skills/`：项目级 skill；换会话/换模型先 `session-handoff`，改代码前看 `concurrent-edit` / `project-verify`。用户说「团队」→ `team-dispatch`（设计/质量/文风/工程/交接/交付小队）。
7. `.workbuddy/tasks/`：任务卡（意图/路由/影响契约/验证/记录）；`python Tools/scripts/task.py list --status open` 看未完成。

日期日志保留为历史记录；旧日志中的规则与验证数字不代表当前状态。

## git 提交范围

提交范围 = 打包白名单，规则与权威清单已上收 `AGENTS.md` §三「git 提交范围」（2026-11-17 定，2026-11-18 上收；以 `Tools/scripts/pack-release.ps1` 脚本头清单为唯一权威，本文不再复制清单）。
