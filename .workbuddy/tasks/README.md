# 开发任务卡

每个「团队」任务一张卡，记意图、路由、影响契约、验证与过程记录。卡是**开发记录**，不是规则源；规则仍以宪法 / `AGENTS.md` / `HANDOVER.md` 为准。

## 卡的生命周期

```text
captured -> routed -> contracted -> implemented -> verified -> closed
                                                   \-> abandoned
```

- `captured`：意图卡已写。
- `routed`：任务类型、小队、顺序、交付门已定。
- `contracted`：影响契约已写。
- `implemented`：代码/文档已改。
- `verified`：验证报告已写。
- `closed` / `abandoned`：收口或放弃。

## 命令

```bash
python Tools/scripts/task.py new --type ui --title "本纪页重排"
python Tools/scripts/task.py list --status open
python Tools/scripts/task.py set --id T-20261108-001 --status routed \
  --squad "设计小队" --route "ui-design -> code-elegance-review -> project-verify" \
  --delivery ingame-audit
python Tools/scripts/task.py note --id T-20261108-001 --text "影响契约已写"
python Tools/scripts/task.py close --id T-20261108-001 --result verified \
  --commit abc1234 --note "run-checks 全绿"
python Tools/scripts/task.py index
```

`INDEX.md` 由脚本生成，不要手改。任务类型 → 固定流程见 `.claude/skills/team-dispatch/SKILL.md`。

## 与其他记录的分工

| 记录 | 粒度 | 写什么 |
|---|---|---|
| `.workbuddy/tasks/` | 每个任务 | 意图、路由、影响契约、验证、过程 |
| `docs/HANDOVER.md` | 当前状态 | 现在做到哪、下一步、未决 |
| `.workbuddy/memory/YYYY-MM-DD.md` | 每天 | 当天摘要，引用任务卡 ID |
| `docs/DECISIONS.md` | 每次取舍 | 为什么这样选 |
| git log | 每次提交 | 代码/文档的实际变更 |

同一段话只写一处；卡里引用其他记录，不复制。
