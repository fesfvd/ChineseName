#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""开发任务卡：把「意图卡 → 路由卡 → 影响契约 → 验证报告」落成可检索的记录。

用法（在模组根目录）：
    python Tools/scripts/task.py new --type ui --title "本纪页重排"
    python Tools/scripts/task.py list
    python Tools/scripts/task.py list --status open
    python Tools/scripts/task.py set --id T-20261108-001 --status routed \
        --squad 设计小队 --route "ui-design -> code-elegance-review -> project-verify" \
        --delivery ingame-audit
    python Tools/scripts/task.py note --id T-20261108-001 --text "影响契约已写"
    python Tools/scripts/task.py close --id T-20261108-001 --result verified \
        --commit abc1234 --note "run-checks 全绿"
    python Tools/scripts/task.py index

任务卡是开发记录，不是规则源；规则仍以宪法/AGENTS/HANDOVER 为准。
INDEX.md 由本脚本生成，不要手改。
"""
from __future__ import annotations

import argparse
import datetime as _dt
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_DIR = ROOT / ".workbuddy" / "tasks"

TYPES = {
    "ui": "界面",
    "style": "文风",
    "rule": "规则",
    "ledger": "账本",
    "review": "审查",
    "tool": "工具",
    "handoff": "交接",
    "ingame": "实机",
    "release": "发布",
    "small": "小改",
}
STATUSES = ["captured", "routed", "contracted", "implemented", "verified", "closed", "abandoned"]
OPEN_STATUSES = {"captured", "routed", "contracted", "implemented"}
FIELDS = ["id", "date", "type", "title", "status", "squad", "route",
          "delivery_gate", "commit", "verified"]

TEMPLATE = """# {{ID}} {{TITLE}}

## 意图卡
- 显式意图：
- 仓库事实：
- 建议默认：
- 待决问题：无
- 验收：
- 风险 / 权限门：低；commit/push/pack/deploy 需明确授权

## 路由卡
- 任务类型：{{TYPE}}
- 小队：{{SQUAD}}
- 顺序：{{ROUTE}}
- 交付门：{{DELIVERY}}
- 不动：
- 退出条件：

## 影响契约
- 层：
- 文件：
- 不变量：
- 数据契约：
- 调用方：
- 测试：
- 文档：
- 回滚：
- 权限：

## 验证报告
- 命令：
- 结果：
- 未跑：
- 待实机：
- 剩余风险：
- 结论：

## 记录
- {{DATE}} captured：建卡
"""


def _tasks_dir(p_arg: str | None) -> Path:
    return Path(p_arg).expanduser().resolve() if p_arg else DEFAULT_DIR


def _read_card(p_path: Path) -> tuple[dict[str, str], str]:
    text = p_path.read_text(encoding="utf-8").replace("\r\n", "\n").replace("\r", "\n")
    if not text.startswith("---\n"):
        return {}, text
    end = text.find("\n---\n", 4)
    if end < 0:
        return {}, text
    meta: dict[str, str] = {}
    for line in text[4:end].splitlines():
        if ":" not in line:
            continue
        key, value = line.split(":", 1)
        meta[key.strip()] = value.strip().strip('"')
    return meta, text[end + 5:]


def _write_card(p_path: Path, p_meta: dict[str, str], p_body: str) -> None:
    lines = ["---"]
    for key in FIELDS:
        lines.append(f"{key}: {p_meta.get(key, '-')}")
    lines.append("---")
    p_path.write_text("\n".join(lines) + "\n" + p_body, encoding="utf-8")


def _find_card(p_tasks: Path, p_id: str) -> Path:
    path = p_tasks / f"{p_id}.md"
    if not path.exists():
        raise SystemExit(f"找不到任务卡：{path}")
    return path


def _next_id(p_tasks: Path) -> str:
    today = _dt.datetime.now().strftime("%Y%m%d")
    prefix = f"T-{today}-"
    numbers = []
    for path in p_tasks.glob(prefix + "*.md"):
        tail = path.stem[len(prefix):]
        if tail.isdigit():
            numbers.append(int(tail))
    return f"{prefix}{max(numbers, default=0) + 1:03d}"


def _append_note(p_path: Path, p_text: str) -> None:
    meta, body = _read_card(p_path)
    stamp = _dt.datetime.now().strftime("%Y-%m-%d %H:%M")
    if "## 记录" not in body:
        body = body.rstrip() + "\n\n## 记录\n"
    body = body.rstrip() + f"\n- {stamp} {p_text}\n"
    _write_card(p_path, meta, body)


def _title(p_meta: dict[str, str], p_path: Path) -> str:
    title = (p_meta.get("title") or "").strip()
    if title:
        return title
    return p_path.stem


def _write_index(p_tasks: Path) -> Path:
    cards = []
    for path in p_tasks.glob("T-*.md"):
        meta, _ = _read_card(path)
        title = _title(meta, path)
        cards.append((meta, title, path))
    cards.sort(key=lambda item: item[0].get("id", item[2].stem), reverse=True)

    lines = [
        "# 开发任务索引",
        "",
        "> 由 `Tools/scripts/task.py index` 生成，不要手改。任务卡是开发记录，不是规则源。",
        "",
        f"更新于 {_dt.datetime.now().strftime('%Y-%m-%d %H:%M')}",
        "",
        "| ID | 日期 | 类型 | 标题 | 状态 | 小队 | 提交 |",
        "|---|---|---|---|---|---|---|",
    ]
    for meta, title, path in cards:
        title = title.replace("|", "\\|")
        lines.append(
            f"| {meta.get('id', path.stem)} | {meta.get('date', '-')} | "
            f"{meta.get('type', '-')} | {title} | {meta.get('status', '-')} | "
            f"{meta.get('squad', '-')} | {meta.get('commit', '-')} |"
        )
    if not cards:
        lines.append("| — | — | — | 尚无任务卡 | — | — | — |")

    index_path = p_tasks / "INDEX.md"
    index_path.write_text("\n".join(lines) + "\n", encoding="utf-8")
    return index_path


def cmd_new(p_args: argparse.Namespace) -> None:
    if p_args.type not in TYPES:
        raise SystemExit("任务类型必须是：" + " / ".join(TYPES))
    tasks = _tasks_dir(p_args.dir)
    tasks.mkdir(parents=True, exist_ok=True)

    template_path = tasks / "_TEMPLATE.md"
    template = template_path.read_text(encoding="utf-8") if template_path.exists() else TEMPLATE
    if template.startswith("---\n"):
        end = template.find("\n---\n", 4)
        if end >= 0:
            template = template[end + 5:]

    task_id = _next_id(tasks)
    date = _dt.datetime.now().strftime("%Y-%m-%d")
    meta = {
        "id": task_id,
        "date": date,
        "type": p_args.type,
        "title": p_args.title,
        "status": "captured",
        "squad": p_args.squad or "",
        "route": p_args.route or "",
        "delivery_gate": p_args.delivery or "",
        "commit": "-",
        "verified": "-",
    }
    body = (template
            .replace("{{ID}}", task_id)
            .replace("{{TITLE}}", p_args.title)
            .replace("{{DATE}}", date)
            .replace("{{TYPE}}", p_args.type)
            .replace("{{SQUAD}}", p_args.squad or "")
            .replace("{{ROUTE}}", p_args.route or "")
            .replace("{{DELIVERY}}", p_args.delivery or ""))
    path = tasks / f"{task_id}.md"
    _write_card(path, meta, body)
    index_path = _write_index(tasks)
    print(path)
    print(index_path)


def cmd_list(p_args: argparse.Namespace) -> None:
    tasks = _tasks_dir(p_args.dir)
    rows = []
    for path in tasks.glob("T-*.md"):
        meta, _ = _read_card(path)
        status = meta.get("status", "-")
        if p_args.status == "open" and status not in OPEN_STATUSES:
            continue
        if p_args.status not in ("all", "open") and status != p_args.status:
            continue
        rows.append((meta, _title(meta, path), path))
    rows.sort(key=lambda item: item[0].get("id", item[2].stem), reverse=True)

    print("| ID | 日期 | 类型 | 标题 | 状态 | 小队 | 提交 |")
    print("|---|---|---|---|---|---|---|")
    for meta, title, path in rows:
        title = title.replace("|", "\\|")
        print(f"| {meta.get('id', path.stem)} | {meta.get('date', '-')} | "
              f"{meta.get('type', '-')} | {title} | {meta.get('status', '-')} | "
              f"{meta.get('squad', '-')} | {meta.get('commit', '-')} |")
    if not rows:
        print("| — | — | — | 没有匹配的任务卡 | — | — | — |")


def cmd_set(p_args: argparse.Namespace) -> None:
    tasks = _tasks_dir(p_args.dir)
    path = _find_card(tasks, p_args.id)
    meta, body = _read_card(path)

    if p_args.status and p_args.status not in STATUSES:
        raise SystemExit("状态必须是：" + " / ".join(STATUSES))

    changes = []
    updates = {
        "title": p_args.title,
        "status": p_args.status,
        "squad": p_args.squad,
        "route": p_args.route,
        "delivery_gate": p_args.delivery,
        "commit": p_args.commit,
        "verified": p_args.verified,
    }
    for key, value in updates.items():
        if value is None:
            continue
        old = meta.get(key, "-")
        if old == value:
            continue
        meta[key] = value
        changes.append(f"{key}: {old} -> {value}")

    _write_card(path, meta, body)
    if changes:
        _append_note(path, "；".join(changes))
    _write_index(tasks)
    print(path)


def cmd_note(p_args: argparse.Namespace) -> None:
    tasks = _tasks_dir(p_args.dir)
    path = _find_card(tasks, p_args.id)
    _append_note(path, p_args.text)
    print(path)


def cmd_close(p_args: argparse.Namespace) -> None:
    if p_args.result not in ("verified", "abandoned"):
        raise SystemExit("result 必须是 verified 或 abandoned")
    tasks = _tasks_dir(p_args.dir)
    path = _find_card(tasks, p_args.id)
    meta, body = _read_card(path)
    meta["status"] = p_args.result
    meta["commit"] = p_args.commit or "-"
    meta["verified"] = _dt.datetime.now().strftime("%Y-%m-%d")
    _write_card(path, meta, body)
    note = f"close: {p_args.result} commit={meta['commit']}"
    if p_args.note:
        note += f"；{p_args.note}"
    _append_note(path, note)
    _write_index(tasks)
    print(path)


def cmd_index(p_args: argparse.Namespace) -> None:
    print(_write_index(_tasks_dir(p_args.dir)))


def main() -> int:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")

    parent = argparse.ArgumentParser(add_help=False)
    parent.add_argument("--dir", default=None, help="任务卡目录；默认 .workbuddy/tasks")

    parser = argparse.ArgumentParser(description="开发任务卡：新建、列出、更新、关闭、生成索引")
    sub = parser.add_subparsers(dest="command", required=True)

    new = sub.add_parser("new", parents=[parent], help="新建任务卡")
    new.add_argument("--type", required=True, choices=sorted(TYPES))
    new.add_argument("--title", required=True)
    new.add_argument("--squad")
    new.add_argument("--route")
    new.add_argument("--delivery", dest="delivery")
    new.set_defaults(func=cmd_new)

    lst = sub.add_parser("list", parents=[parent], help="列出任务卡")
    lst.add_argument("--status", default="all", help="all / open / 具体状态")
    lst.set_defaults(func=cmd_list)

    st = sub.add_parser("set", parents=[parent], help="更新任务卡字段")
    st.add_argument("--id", required=True)
    st.add_argument("--title")
    st.add_argument("--status")
    st.add_argument("--squad")
    st.add_argument("--route")
    st.add_argument("--delivery", dest="delivery")
    st.add_argument("--commit")
    st.add_argument("--verified")
    st.set_defaults(func=cmd_set)

    note = sub.add_parser("note", parents=[parent], help="追加一条记录")
    note.add_argument("--id", required=True)
    note.add_argument("--text", required=True)
    note.set_defaults(func=cmd_note)

    close = sub.add_parser("close", parents=[parent], help="关闭任务卡")
    close.add_argument("--id", required=True)
    close.add_argument("--result", required=True, choices=["verified", "abandoned"])
    close.add_argument("--commit")
    close.add_argument("--note")
    close.set_defaults(func=cmd_close)

    idx = sub.add_parser("index", parents=[parent], help="重建 INDEX.md")
    idx.set_defaults(func=cmd_index)

    args = parser.parse_args()
    args.func(args)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
