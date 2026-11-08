# -*- coding: utf-8 -*-
"""宗法存档审计：把「读存档查继承」从一次性手工作业变成可重复命令。

用法（在模组根目录）：
    python Tools/scripts/audit-save.py
    python Tools/scripts/audit-save.py "C:/.../saves/save10"
    python Tools/scripts/audit-save.py save10 --kingdom 明国 --out report.md
    python Tools/scripts/audit-save.py save10 --strict      # 有违宪项时退出码 1

数据源（都在存档目录内）：
    cn_lineage_ledger.json   v4 账本：nodes / contexts / kingdoms[].records
    map_stats.s3db           WorldLogMessage 事件史，用于区分正常死亡、弑君、出逃

输出：Markdown 报告。默认写到当前目录 audit_<存档名>.md。
只读存档，不修改任何游戏文件。
"""
from __future__ import annotations

import argparse
import json
import os
import sqlite3
import sys
import time
from collections import defaultdict

SAVES_ROOT = os.path.join(os.environ.get("LOCALAPPDATA", ""),
                          "..", "LocalLow", "mkarpenko", "WorldBox", "saves")

CAUSE_PRIORITY = ["king_killed", "king_left", "king_dead", "king_fled_capital"]
CAUSE_TEXT = {
    "king_killed": "被弑",
    "king_left": "出逃/离位",
    "king_fled_capital": "弃都",
    "king_dead": "正常死亡",
    "unknown": "原因不明",
}


def find_save(arg):
    if arg:
        p = os.path.abspath(arg)
        if os.path.isdir(p) and os.path.exists(os.path.join(p, "cn_lineage_ledger.json")):
            return p
        root = os.path.abspath(SAVES_ROOT)
        if os.path.isdir(root):
            cand = os.path.join(root, arg)
            if os.path.isdir(cand):
                return cand
        raise SystemExit("找不到存档目录或账本：" + arg)

    root = os.path.abspath(SAVES_ROOT)
    if not os.path.isdir(root):
        raise SystemExit("找不到 WorldBox saves 目录，请显式传入存档路径")

    best, best_t = None, -1.0
    for name in os.listdir(root):
        folder = os.path.join(root, name)
        ledger = os.path.join(folder, "cn_lineage_ledger.json")
        if os.path.exists(ledger):
            t = os.path.getmtime(ledger)
            if t > best_t:
                best, best_t = folder, t
    if not best:
        raise SystemExit("saves 下没有找到 cn_lineage_ledger.json")
    return best


def load_ledger(save_dir):
    path = os.path.join(save_dir, "cn_lineage_ledger.json")
    with open(path, "r", encoding="utf-8") as f:
        return json.load(f)


def load_events(save_dir):
    """返回两套事件索引；缺库时返回空表。

    by_kingdom[(kingdom_id, year)] -> [asset_id]
    by_actor[(kingdom_name, actor_name)] -> [(asset_id, year)]
    """
    empty = (defaultdict(list), defaultdict(list))
    path = os.path.join(save_dir, "map_stats.s3db")
    if not os.path.exists(path):
        return empty
    con = sqlite3.connect(path)
    try:
        rows = con.execute(
            "select asset_id, timestamp, kingdom_id, special1, special2 "
            "from WorldLogMessage").fetchall()
    except sqlite3.Error:
        return empty
    finally:
        con.close()

    by_kingdom = defaultdict(list)
    by_actor = defaultdict(list)
    for asset_id, timestamp, kingdom_id, special1, special2 in rows:
        year = int(timestamp // 60) + 1
        if kingdom_id is not None and kingdom_id >= 0:
            by_kingdom[(kingdom_id, year)].append(asset_id)
        if special1 and special2:
            by_actor[(special1, special2)].append((asset_id, year))
    return by_kingdom, by_actor


def _best_cause(candidates, year):
    best = None
    for asset, y in candidates:
        if asset not in CAUSE_PRIORITY:
            continue
        key = (abs(y - year), CAUSE_PRIORITY.index(asset))
        if best is None or key < best[0]:
            best = (key, asset)
    return best[1] if best else None


def cause_of(by_kingdom, by_actor, kingdom_id, year, kingdom_name, from_name):
    """判定前任的死因。

    账本年份与事件时间戳会差 1-3 年，因此优先按「王国名 + 前任人名」精确匹配，
    其次只按人名，最后才退回王国 + 年窗口。
    """
    if kingdom_name and from_name:
        found = _best_cause(by_actor.get((kingdom_name, from_name), []), year)
        if found:
            return found, "actor+kingdom"

    if from_name:
        merged = []
        for (_k, actor), vals in by_actor.items():
            if actor == from_name:
                merged.extend(vals)
        found = _best_cause(merged, year)
        if found:
            return found, "actor-only"

    window = []
    for y in range(year - 5, year + 6):
        for asset in by_kingdom.get((kingdom_id, y), ()):
            window.append((asset, y))
    found = _best_cause(window, year)
    if found:
        return found, "kingdom-window"
    return "unknown", "none"


def legal_parents(node, descent):
    """0 父系 / 1 母系 / 2 平权。只返回合法单线；parent1/2 仅作血亲边，不在此列。"""
    if descent == 1:
        return [node.get("mother", -1)]
    if descent == 2:
        return [node.get("father", -1), node.get("mother", -1)]
    return [node.get("father", -1)]


def ancestors(nodes, start, descent):
    """返回 (距离表, 是否遇到断链)。断链口径与 GenealogyRepository 一致。"""
    dist = {start: 0}
    stack = [start]
    broken = False
    limit = len(nodes) + 1
    steps = 0
    while stack:
        steps += 1
        if steps > limit:
            broken = True
            break
        cur = stack.pop()
        node = nodes.get(cur)
        if node is None:
            broken = True
            continue
        for pid in legal_parents(node, descent):
            if pid is None or pid < 0:
                continue
            if pid not in nodes:
                broken = True
                continue
            nd = dist[cur] + 1
            if pid in dist and dist[pid] <= nd:
                continue
            dist[pid] = nd
            stack.append(pid)
    return dist, broken


def relation(nodes, root, cand, descent):
    if root == cand or root <= 0 or cand <= 0 or root not in nodes or cand not in nodes:
        return "Unknown"
    d_root, b_root = ancestors(nodes, root, descent)
    d_cand, b_cand = ancestors(nodes, cand, descent)
    if root in d_cand:
        return "Direct"
    common = set(d_root) & set(d_cand)
    if common:
        return "Collateral"
    if b_root or b_cand:
        return "Unknown"
    return "Unrelated"


def build_child_index(nodes):
    kids = defaultdict(list)
    for cid, node in nodes.items():
        f = node.get("father", -1)
        m = node.get("mother", -1)
        if f is not None and f >= 0:
            kids[f].append(cid)
        if m is not None and m >= 0:
            kids[m].append(cid)
    return kids


def legal_descendants(nodes, kids, root, descent):
    result = set()
    seen = {root}
    frontier = [root]
    while frontier:
        nxt = []
        for pid in frontier:
            for cid in kids.get(pid, ()):
                if cid in seen:
                    continue
                node = nodes.get(cid)
                if node is None:
                    continue
                if pid not in legal_parents(node, descent):
                    continue
                seen.add(cid)
                result.add(cid)
                nxt.append(cid)
        frontier = nxt
    return result


def alive_at(node, year):
    death = node.get("deathYear")
    if death is None:
        return True
    return int(death) > year


def born_by(node, year):
    birth = node.get("birth")
    if birth is None or birth == -2147483648:
        return True
    return int(birth) <= year


def name_of(nodes, actor_id):
    node = nodes.get(actor_id)
    if not node:
        return "#" + str(actor_id)
    return node.get("name") or ("#" + str(actor_id))


def law_text(context):
    if not context:
        return "无证据"
    gender = {0: "男系", 1: "女系", 2: "平权"}.get(context.get("gender"), "?")
    descent = {0: "父系", 1: "母系", 2: "双系"}.get(context.get("descent"), "?")
    return gender + "/" + descent


def audit(save_dir):
    ledger = load_ledger(save_dir)
    nodes = {int(k): v for k, v in ledger.get("nodes", {}).items()}
    contexts = {int(k): v for k, v in ledger.get("contexts", {}).items()}
    kingdoms = ledger.get("kingdoms", [])
    by_kingdom, by_actor = load_events(save_dir)
    kids = build_child_index(nodes)

    violations = []
    line_checks = []
    suspicions = []
    unknowns = []
    timelines = {}
    per_kingdom = []

    stats = {
        "kingdoms": len(kingdoms),
        "records": 0,
        "transitions": 0,
        "normal": 0,
        "killed": 0,
        "left": 0,
        "unknown": 0,
        "female_founders": 0,
        "context_missing": 0,
        "same_clan_unrelated": 0,
        "line_checks": 0,
    }

    for kingdom in kingdoms:
        kid = kingdom.get("kingdomId", -1)
        kname = kingdom.get("name") or ("#" + str(kid))
        records = kingdom.get("records", [])
        stats["records"] += len(records)
        timeline = []
        transitions = 0

        if records:
            first = records[0]
            founder = nodes.get(first.get("toId"))
            if founder is not None and founder.get("female"):
                stats["female_founders"] += 1
                violations.append({
                    "kind": "女性开国",
                    "kingdom": kname,
                    "year": first.get("year"),
                    "detail": "首任 " + name_of(nodes, first.get("toId")) +
                              " 为女性；宪法禁止女性成为新王国太祖",
                })

        for i, rec in enumerate(records):
            to_id = rec.get("toId", -1)
            if to_id not in contexts:
                stats["context_missing"] += 1
            if i == 0:
                timeline.append((rec.get("year"), None, to_id, "开国",
                                 law_text(contexts.get(to_id))))
                continue

            prev = records[i - 1]
            prev_id = prev.get("toId", -1)
            year = int(rec.get("year", 0))
            from_name = rec.get("fromName") or name_of(nodes, prev_id)
            cause, cause_source = cause_of(
                by_kingdom, by_actor, kid, year, kname, from_name)
            transitions += 1
            stats["transitions"] += 1
            if cause == "king_dead":
                stats["normal"] += 1
            elif cause == "king_killed":
                stats["killed"] += 1
            elif cause in ("king_left", "king_fled_capital"):
                stats["left"] += 1
            else:
                stats["unknown"] += 1
                unknowns.append({
                    "kind": "死因未匹配",
                    "kingdom": kname,
                    "year": year,
                    "detail": from_name + " → " + name_of(nodes, to_id) +
                              "；账本与事件史都没给出可匹配的死因（" + cause_source + "）",
                })

            context = contexts.get(to_id) or contexts.get(prev_id)
            descent = int((context or {}).get("descent", 0))
            rel = relation(nodes, prev_id, to_id, descent)

            lca_id = rec.get("lcaId", -1)
            if rec.get("sameClan") and rel in ("Unrelated", "Unknown"):
                if lca_id is None or lca_id < 0:
                    stats["same_clan_unrelated"] += 1
                    violations.append({
                        "kind": "同族无血缘",
                        "kingdom": kname,
                        "year": year,
                        "detail": name_of(nodes, prev_id) + " → " + name_of(nodes, to_id) +
                                  "；同族 " + (rec.get("clanName") or "?") +
                                  " 但全谱系无共同祖先",
                    })
                else:
                    stats["line_checks"] += 1
                    line_checks.append({
                        "kind": "同族但法线不通",
                        "kingdom": kname,
                        "year": year,
                        "detail": name_of(nodes, prev_id) + " → " + name_of(nodes, to_id) +
                                  "（" + (rec.get("relation") or "?") +
                                  "，共同祖先 " + (rec.get("lcaName") or "?") +
                                  "）；有共同祖先，但按 " + law_text(context) +
                                  " 单线证明不通。若前任是女性/临时执政，"
                                  "需按其法统太祖复核，不能直接判违宪",
                    })

            if (cause == "king_dead" and context and context.get("gender") == 0
                    and nodes.get(to_id, {}).get("female")):
                suspicions.append({
                    "kind": "女性以男系法度继位",
                    "kingdom": kname,
                    "year": year,
                    "detail": name_of(nodes, prev_id) + " → " + name_of(nodes, to_id) +
                              "；正常死亡后由女性承接，应核对是否无男性继承人、"
                              "是否只记为 Provisional",
                })

            if (cause == "king_dead" and prev_id > 0
                    and rec.get("accessionKind", "LawfulAccession") == "LawfulAccession"):
                descendants = legal_descendants(nodes, kids, prev_id, descent)
                living = []
                gender_law = int((context or {}).get("gender", 0))
                for d in descendants:
                    if d == to_id:
                        continue
                    node = nodes.get(d)
                    if node is None:
                        continue
                    if not (alive_at(node, year) and born_by(node, year)):
                        continue
                    # 法度性别先过滤：男系下的女性、女系下的男性都不是合格继承人。
                    if gender_law == 0 and node.get("female"):
                        continue
                    if gender_law == 1 and not node.get("female"):
                        continue
                    living.append(d)
                if living and rel != "Direct":
                    living.sort(key=lambda d: (nodes[d].get("generation", 0), d))
                    sample = "、".join(name_of(nodes, d) for d in living[:3])
                    suspicions.append({
                        "kind": "越过在世直系",
                        "kingdom": kname,
                        "year": year,
                        "detail": name_of(nodes, prev_id) + " → " + name_of(nodes, to_id) +
                                  "（" + (rec.get("relation") or "?") + "）；" +
                                  "当时仍有在世直系后代：" + sample +
                                  (" 等" if len(living) > 3 else "") +
                                  "。可能因其已离国/不合格，需人工复核",
                    })

            timeline.append((year, prev_id, to_id,
                             CAUSE_TEXT.get(cause, cause) + "/" + (rec.get("relation") or "?"),
                             law_text(contexts.get(to_id))))

        if transitions:
            per_kingdom.append((kname, transitions, records[0].get("year"),
                                records[-1].get("year")))
        timelines[kname] = timeline

    per_kingdom.sort(key=lambda x: -x[1])
    return {
        "save_dir": save_dir,
        "ledger_mtime": time.strftime("%Y-%m-%d %H:%M:%S",
                                      time.localtime(os.path.getmtime(
                                          os.path.join(save_dir, "cn_lineage_ledger.json")))),
        "stats": stats,
        "violations": violations,
        "line_checks": line_checks,
        "suspicions": suspicions,
        "unknowns": unknowns,
        "timelines": timelines,
        "per_kingdom": per_kingdom,
        "ledger": ledger,
    }


def render(report, kingdom_filter):
    s = report["stats"]
    lines = []
    lines.append("# 宗法存档审计")
    lines.append("")
    lines.append("- 存档：" + report["save_dir"])
    lines.append("- 账本时间：" + report["ledger_mtime"] +
                 "，版本 v" + str(report["ledger"].get("version")))
    lines.append("- 王国 " + str(s["kingdoms"]) + " 个，继位记录 " + str(s["records"]) +
                 " 条，继位 " + str(s["transitions"]) + " 次")
    lines.append("")
    lines.append("## 总览")
    lines.append("")
    lines.append("| 项目 | 数量 |")
    lines.append("|---|---|")
    lines.append("| 正常死亡继位 | " + str(s["normal"]) + " |")
    lines.append("| 被弑继位 | " + str(s["killed"]) + " |")
    lines.append("| 出逃/离位继位 | " + str(s["left"]) + " |")
    lines.append("| 原因不明 | " + str(s["unknown"]) + " |")
    lines.append("| 女性开国 | " + str(s["female_founders"]) + " |")
    lines.append("| 同族无血缘 | " + str(s["same_clan_unrelated"]) + " |")
    lines.append("| 同族但法线不通 | " + str(s["line_checks"]) + " |")
    lines.append("| 继位者缺 context | " + str(s["context_missing"]) + " |")
    lines.append("")

    lines.append("## 违宪项（硬性）")
    lines.append("")
    if report["violations"]:
        lines.append("| 类型 | 王国 | 年份 | 说明 |")
        lines.append("|---|---|---|---|")
        for v in report["violations"]:
            lines.append("| " + v["kind"] + " | " + v["kingdom"] + " | " +
                         str(v["year"]) + " | " + v["detail"] + " |")
    else:
        lines.append("无。")
    lines.append("")

    lines.append("## 疑点（需人工复核）")
    lines.append("")
    if report["suspicions"]:
        lines.append("| 类型 | 王国 | 年份 | 说明 |")
        lines.append("|---|---|---|---|")
        for v in report["suspicions"]:
            lines.append("| " + v["kind"] + " | " + v["kingdom"] + " | " +
                         str(v["year"]) + " | " + v["detail"] + " |")
    else:
        lines.append("无。")
    lines.append("")

    lines.append("## 法线待核（不算违宪）")
    lines.append("")
    if report["line_checks"]:
        lines.append("| 王国 | 年份 | 说明 |")
        lines.append("|---|---|---|")
        for v in report["line_checks"]:
            lines.append("| " + v["kingdom"] + " | " + str(v["year"]) + " | " + v["detail"] + " |")
    else:
        lines.append("无。")
    lines.append("")

    lines.append("## 原因未匹配的继位")
    lines.append("")
    if report["unknowns"]:
        lines.append("| 王国 | 年份 | 说明 |")
        lines.append("|---|---|---|")
        for v in report["unknowns"]:
            lines.append("| " + v["kingdom"] + " | " + str(v["year"]) + " | " + v["detail"] + " |")
    else:
        lines.append("无。事件史与账本全部对齐。")
    lines.append("")

    lines.append("## 继位次数最多的王国")
    lines.append("")
    lines.append("| 王国 | 继位次数 | 起年 | 止年 |")
    lines.append("|---|---|---|---|")
    for kname, count, start, end in report["per_kingdom"][:15]:
        lines.append("| " + kname + " | " + str(count) + " | " + str(start) + " | " + str(end) + " |")
    lines.append("")

    if kingdom_filter:
        lines.append("## 王国时间线：" + kingdom_filter)
        lines.append("")
        timeline = report["timelines"].get(kingdom_filter)
        if not timeline:
            lines.append("未找到该王国。")
        else:
            nodes = {int(k): v for k, v in report["ledger"].get("nodes", {}).items()}
            lines.append("| 年 | 前任 | 继任 | 性质 | 法度 |")
            lines.append("|---|---|---|---|---|")
            for year, prev_id, to_id, kind, law in timeline:
                prev_name = name_of(nodes, prev_id) if prev_id else "—"
                lines.append("| " + str(year) + " | " + prev_name + " | " +
                             name_of(nodes, to_id) + " | " + kind + " | " + law + " |")
        lines.append("")

    lines.append("## 口径说明")
    lines.append("")
    lines.append("- 只看 cn_lineage_ledger.json 的继位流水与谱系，加上 map_stats.s3db 的死因事件。")
    lines.append("- 只有「正常死亡」才检查宗法排序；被弑、出逃、弃都属于紧急继位，不按正常排序定罪。")
    lines.append("- 「越过在世直系」只对 `LawfulAccession` 检查，且按法度性别过滤"
                 "（男系排除女性、女系排除男性）；改朝/裂国不适用。是否同国、是否合格仍须人工复核。")
    lines.append("- 女性开国、同族无血缘是硬性违宪，可直接据此修规则。")
    lines.append("- 「同族但法线不通」是账本族属与严格单线证明的口径差，可能来自收族、母系婚姻或女性前任；需按该王朝法统太祖复核，不直接判违宪。")
    return "\n".join(lines) + "\n"


def main():
    parser = argparse.ArgumentParser(description="审计 WorldBox 宗法存档")
    parser.add_argument("save", nargs="?", help="存档目录，或 saves 下的目录名；省略则取最新")
    parser.add_argument("--kingdom", help="额外输出该王国的完整时间线")
    parser.add_argument("--out", help="报告路径；默认 audit_<存档名>.md")
    parser.add_argument("--json", help="额外输出机读 JSON（统计、违宪、法线待核、疑点、未匹配）")
    parser.add_argument("--strict", action="store_true", help="存在硬性违宪时返回退出码 1")
    args = parser.parse_args()

    save_dir = find_save(args.save)
    report = audit(save_dir)

    out = args.out or os.path.join(os.getcwd(), "audit_" + os.path.basename(save_dir) + ".md")
    with open(out, "w", encoding="utf-8") as f:
        f.write(render(report, args.kingdom))

    if args.json:
        slim = {
            "save": save_dir,
            "stats": report["stats"],
            "violations": report["violations"],
            "line_checks": report["line_checks"],
            "suspicions": report["suspicions"],
            "unknowns": report["unknowns"],
        }
        with open(args.json, "w", encoding="utf-8") as f:
            json.dump(slim, f, ensure_ascii=False, indent=2)
        print("json:", args.json)

    s = report["stats"]
    print("save:", save_dir)
    print("kingdoms=%d records=%d transitions=%d" % (s["kingdoms"], s["records"], s["transitions"]))
    print("normal=%d killed=%d left=%d unknown=%d" % (s["normal"], s["killed"], s["left"], s["unknown"]))
    print("violations=%d suspicions=%d" % (len(report["violations"]), len(report["suspicions"])))
    print("report:", out)
    if args.strict and report["violations"]:
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
