"""长局持续采样：从运行中的存档与日志抓一次快照，追加到时间序列。

只读，不改游戏/存档。产物落 _tmp/longrun/：
  samples.jsonl   每次采样一行（年份、人口、国数、继承/分宗/改朝等累计计数）
  events.jsonl    按日志新增行抽取的 [CN_Lineage]/[CN_Chronicle] 事件（带游戏内序号去重）
  .cursor          上次采到的 Player.log 字节偏移（跨采样去重）

用法：
  python Tools/scripts/longrun-sample.py save2
  python Tools/scripts/longrun-sample.py save2 --out _tmp/longrun
"""

import argparse
import json
import os
import re
import sys
import zlib
from datetime import datetime

SAVE_ROOT = r"C:\Users\lz\AppData\LocalLow\mkarpenko\WorldBox\saves"
PLAYER_LOG = os.path.join(
    os.environ.get("USERPROFILE", r"C:\Users\lz"),
    "AppData", "LocalLow", "mkarpenko", "WorldBox", "Player.log",
)

# 只抽这些事件计数，避免把「未分宗」这类高频噪声写进 events.jsonl。
EVENT_RULES = [
    ("succession", re.compile(r"继承内核：(血亲继位|篡位|举国择贤改朝|禅让|拥立)")),
    ("branch", re.compile(r"分宗(建族|成功)|\b分宗\b(?![^，。]*未)")),
    ("vacancy", re.compile(r"王位空悬待续|宗祧空位")),
    ("stateless", re.compile(r"无地之国(：|注销)")),
    ("usurp", re.compile(r"继承内核：篡位")),
    ("reform", re.compile(r"举国择贤改朝")),
    ("senior_fallback", re.compile(r"无合法宗子")),
    ("refounder", re.compile(r"太祖未立族，由现任国王补立根族")),
    ("anomaly", re.compile(r"死亡冻结未命中|播报退回朴素句|巡检异常|被驳回")),
    ("compile_error", re.compile(r"error CS|Failed to compile|NullReferenceException|MethodAccessException")),
]


def load_save(save):
    """读取存档快照。游戏运行中可能正好落盘，解压/解析失败就重试。"""
    import time
    last = None
    for attempt in range(4):
        try:
            with open(os.path.join(save, "map.wbox"), "rb") as fh:
                world = json.loads(zlib.decompress(fh.read()))
            with open(os.path.join(save, "cn_lineage_ledger.json"), encoding="utf-8") as fh:
                ledger = json.load(fh)
            terms_path = os.path.join(save, "cn_lineage_chief_terms.json")
            terms = {"terms": []}
            if os.path.exists(terms_path):
                with open(terms_path, encoding="utf-8") as fh:
                    terms = json.load(fh)
            return world, ledger, terms
        except (zlib.error, json.JSONDecodeError, OSError) as exc:
            last = exc
            time.sleep(1.5)
    raise SystemExit("存档读取失败（游戏可能正在落盘）：%r" % (last,))


def stats_of(world, ledger, terms):
    hist = world.get("mapStats", {}) or {}
    year = hist.get("history_current_year", 0)
    pop = hist.get("population", 0)
    kingdoms = world.get("kingdoms", []) or []
    cities = world.get("cities", []) or []
    clans = ledger.get("clans", []) or []
    nodes = ledger.get("nodes", {}) or {}
    reigns = ledger.get("reignFacts", []) or []
    country_events = ledger.get("countryEvents", []) or []

    def cint(entity, key, default=0):
        v = (entity.get("custom_data_int") or {}).get(key)
        return default if v is None else v

    branches = sum(
        1 for c in clans
        if cint(c, "chinese_branch_clan", -1) not in (-1, 0)
    )
    kinds = {}
    for e in country_events:
        k = e.get("kind", "?")
        kinds[k] = kinds.get(k, 0) + 1

    events_by_year = {}
    for e in country_events:
        y = e.get("year", 0)
        events_by_year[y] = events_by_year.get(y, 0) + 1

    return {
        "year": year,
        "population": pop,
        "kingdoms": len(kingdoms),
        "cities": len(cities),
        "clans_total": len(clans),
        "clans_branch": branches,
        "ledger_nodes": len(nodes),
        "ledger_reigns": len(reigns),
        "chief_terms": len(terms.get("terms", [])),
        "next_reign_id": ledger.get("nextReignId", 0),
        "ledger_version": ledger.get("version", -1),
        "country_event_kinds": kinds,
        "country_events_total": len(country_events),
        "last_event_year": max(events_by_year) if events_by_year else 0,
    }


def read_new_log_lines(out_dir):
    """读 Player.log 自上次游标以来的新增行，返回 (新 CN 事件列表, 新字节位置)。"""
    cursor_path = os.path.join(out_dir, ".cursor")
    pos = 0
    if os.path.exists(cursor_path):
        with open(cursor_path, encoding="utf-8") as fh:
            try:
                pos = int(fh.read().strip() or 0)
            except ValueError:
                pos = 0
    if not os.path.exists(PLAYER_LOG):
        return [], pos
    size = os.path.getsize(PLAYER_LOG)
    if size < pos:  # 游戏重启，日志轮转/截断，从头再扫
        pos = 0
    raw = []
    with open(PLAYER_LOG, "rb") as fh:
        fh.seek(pos)
        chunk = fh.read()
        new_pos = fh.tell()
    text = chunk.decode("utf-8", errors="replace")
    for line in text.splitlines():
        if "[CN_Lineage]" not in line and "[CN_Chronicle]" not in line:
            continue
        matched = []
        for name, rx in EVENT_RULES:
            if rx.search(line):
                matched.append(name)
        if matched:
            raw.append({"at": datetime.now().isoformat(timespec="seconds"),
                        "tags": matched, "line": line.strip()})
    return raw, new_pos


def counts_from_events(events):
    c = {name: 0 for name, _ in EVENT_RULES}
    for e in events:
        for t in e["tags"]:
            c[t] += 1
    return c


def load_event_history(out_dir):
    p = os.path.join(out_dir, "events.jsonl")
    if not os.path.exists(p):
        return []
    out = []
    with open(p, encoding="utf-8") as fh:
        for line in fh:
            try:
                out.append(json.loads(line))
            except json.JSONDecodeError:
                pass
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("save", nargs="?", default="save2", help="存档名或绝对路径")
    ap.add_argument("--out", default="_tmp/longrun", help="产物目录")
    args = ap.parse_args()

    out_dir = os.path.abspath(args.out)
    os.makedirs(out_dir, exist_ok=True)
    save = args.save if os.path.isabs(args.save) else os.path.join(SAVE_ROOT, args.save)
    if not os.path.isdir(save):
        raise SystemExit("找不到存档目录：" + save)

    world, ledger, terms = load_save(save)
    stats = stats_of(world, ledger, terms)

    new_events, new_pos = read_new_log_lines(out_dir)
    history = load_event_history(out_dir)
    with open(os.path.join(out_dir, "events.jsonl"), "a", encoding="utf-8") as fh:
        for e in new_events:
            fh.write(json.dumps(e, ensure_ascii=False) + "\n")
    with open(os.path.join(out_dir, ".cursor"), "w", encoding="utf-8") as fh:
        fh.write(str(new_pos))

    all_events = history + new_events
    counts = counts_from_events(all_events)

    sample = {
        "at": datetime.now().isoformat(timespec="seconds"),
        "save": save,
        **stats,
        "log_new_lines": len(new_events),
        "log_event_counts": counts,
        "log_events_total": len(all_events),
    }
    with open(os.path.join(out_dir, "samples.jsonl"), "a", encoding="utf-8") as fh:
        fh.write(json.dumps(sample, ensure_ascii=False) + "\n")

    print(json.dumps({
        "at": sample["at"], "year": sample["year"],
        "pop": sample["population"], "kingdoms": sample["kingdoms"],
        "reigns": sample["ledger_reigns"], "branch": sample["clans_branch"],
        "events_total": sample["log_events_total"],
        "new": {k: v for k, v in counts.items() if v},
    }, ensure_ascii=False))


if __name__ == "__main__":
    main()
