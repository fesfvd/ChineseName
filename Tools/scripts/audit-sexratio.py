# -*- coding: utf-8 -*-
"""性别比审计：核对宪法 2.8（出生性别比 105:100）在存档里的真实表现，
并区分「出生偏」与「死亡率偏」——出生队列偏了是规则问题，现存人口偏
多半是战争死亡，两者不能混为一谈。

附带账本契约自查（version / lordships / reignFacts），供分诊直接看版本。

数据源：
    cn_lineage_ledger.json  谱系档案 nodes（birth 年份 + female），lordships / reignFacts
    map.wbox                当前地图 actors_data（sex 字段：省略默认男，1=女）

用法（在模组根目录）：
    python Tools/scripts/audit-sexratio.py                # 最新的含账本存档
    python Tools/scripts/audit-sexratio.py save3
    python Tools/scripts/audit-sexratio.py save3 --out _tmp/sexratio.md

只读存档，不修改任何游戏文件。
"""
from __future__ import annotations

import argparse
import collections
import json
import os
import zlib

SAVES_ROOT = os.path.join(os.environ.get("LOCALAPPDATA", ""), "..", "LocalLow",
                          "mkarpenko", "WorldBox", "saves")
LEDGER_VERSION = 16
AGE_BANDS = ((0, 5, "0-5岁"), (6, 16, "6-16岁"), (17, 50, "17-50岁"), (51, 10 ** 9, "50岁+"))
COHORT_SPAN = 30  # 出生队列合并跨度（游戏年）
MIN_BUCKET = 30   # 少于该样本量的队列不进表，避免小样本噪声


def newest_save():
    root = os.path.abspath(SAVES_ROOT)
    best, best_t = None, -1.0
    for name in os.listdir(root):
        folder = os.path.join(root, name)
        for f in ("map.wbox", "cn_lineage_ledger.json"):
            p = os.path.join(folder, f)
            if os.path.exists(p):
                t = os.path.getmtime(p)
                if t > best_t:
                    best, best_t = folder, t
    return best


def resolve(arg):
    if not arg:
        return newest_save()
    for c in (os.path.abspath(arg), os.path.join(os.path.abspath(SAVES_ROOT), arg)):
        if os.path.isdir(c):
            return c
    raise SystemExit("找不到存档目录：" + arg)


def load(save):
    with open(os.path.join(save, "map.wbox"), "rb") as fh:
        world = json.loads(zlib.decompress(fh.read()))
    with open(os.path.join(save, "cn_lineage_ledger.json"), encoding="utf-8") as fh:
        ledger = json.load(fh)
    return world, ledger


def is_female(node_or_actor):
    """谱系 nodes 显式写 female；存档 actor 省略默认值（Male=0 不写，Female=1 才写）。"""
    v = node_or_actor.get("female", node_or_actor.get("sex", 0))
    if isinstance(v, str):
        return v.lower() == "true" or v == "1"
    return bool(v)


def ratio(male, female):
    if female <= 0:
        return "—" if male > 0 else "（无样本）"
    return "%.1f:100" % (male / female * 100.0)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("save", nargs="?", help="存档目录或存档名；省略取最新")
    ap.add_argument("--out", default=None, help="输出 Markdown 路径")
    args = ap.parse_args()

    save = resolve(args.save)
    world, ledger = load(save)
    nodes = ledger.get("nodes", {})
    if isinstance(nodes, list):
        nodes = {n.get("id", str(i)): n for i, n in enumerate(nodes)}
    year = world.get("mapStats", {}).get("history_current_year", 0)

    out, issues = [], []
    w = out.append

    # ── 账本契约 ──
    w("# 性别比审计（%s）" % os.path.basename(save.rstrip("/\\")))
    w("")
    w("## 一、账本契约")
    w("")
    version = ledger.get("version")
    lordships = ledger.get("lordships", [])
    reign_facts = ledger.get("reignFacts", [])
    w("- 存档：`%s`；世界年第 **%d** 年" % (save, year))
    w("- 账本 version：**%s**（期望 %d）%s" % (
        version, LEDGER_VERSION,
        "✓" if version == LEDGER_VERSION else "⚠ **版本不符，旧包或迁移失败**"))
    w("- lordships：%d 条；reignFacts：%d 条%s" % (
        len(lordships), len(reign_facts),
        "" if lordships and reign_facts else "⚠ **缺表**"))
    if version != LEDGER_VERSION or not lordships or not reign_facts:
        issues.append("账本契约不符：version=%s lordships=%d reignFacts=%d" % (
            version, len(lordships), len(reign_facts)))

    # ── 出生队列（谱系 nodes，含死者，按出生年计）──
    w("")
    w("## 二、出生队列（谱系档案，共 %d 人；含已死者，口径=出生年）" % len(nodes))
    w("")
    bands = {label: [0, 0] for _, _, label in AGE_BANDS}
    bands["未知"] = [0, 0]
    cohorts = collections.defaultdict(lambda: [0, 0])
    total = [0, 0]
    for n in nodes.values():
        female = is_female(n)
        try:
            birth = int(n.get("birth", -999))
        except (TypeError, ValueError):
            birth = -999
        bucket = "未知" if birth < 0 else None
        if bucket is None:
            total[0 if not female else 1] += 1
            for lo, hi, label in AGE_BANDS:
                age = year - birth
                if lo <= age <= hi:
                    bucket = label
                    break
            dec = (birth // COHORT_SPAN) * COHORT_SPAN
            cohorts[dec][0 if not female else 1] += 1
        else:
            total[0 if not female else 1] += 1
        bands[bucket][0 if not female else 1] += 1

    w("| 年龄段 | 男 | 女 | 男:女 |")
    w("|---|---|---|---|")
    for _, _, label in AGE_BANDS:
        m, f = bands[label]
        w("| %s | %d | %d | %s |" % (label, m, f, ratio(m, f)))
    w("| 全体（不含未知出生年） | %d | %d | **%s** |" % (total[0], total[1], ratio(*total)))
    m, f = bands["未知"]
    w("| 未知出生年（0 年前/旧档种子） | %d | %d | %s |" % (m, f, ratio(m, f)))

    w("")
    w("### 按 %d 年出生队列（样本 ≥ %d 才进表）" % (COHORT_SPAN, MIN_BUCKET))
    w("")
    w("| 出生年代 | 男 | 女 | 男:女 |")
    w("|---|---|---|---|")
    worst = None
    for dec in sorted(cohorts):
        m, f = cohorts[dec]
        if m + f < MIN_BUCKET:
            continue
        w("| %d–%d | %d | %d | %s |" % (dec, dec + COHORT_SPAN - 1, m, f, ratio(m, f)))
        if f > 0:
            r = m / f * 100.0
            if worst is None or abs(r - 105) > abs(worst[1] - 105):
                worst = (dec, r)
    if not cohorts:
        w("（样本不足）")

    w("")
    if total[1] > 0 and total[0] > 0:
        r = total[0] / total[1] * 100.0
        if 95 <= r <= 115:
            w("**判读：出生队列全体 %s，在 105:100 目标的统计噪声内。**" % ratio(*total))
        else:
            w("**判读：出生队列全体 %s，偏离 105:100 目标超过噪声带，需复核。**" % ratio(*total))
            issues.append("出生队列性别比偏离：%s" % ratio(*total))
        w("注意：现存人口性别比受战争死亡率影响（男性战死多则女多），不算出生规则问题，看下节。")

    # ── 现存人口 ──
    w("")
    w("## 三、现存人口（地图实况，含全部生物）")
    w("")
    actors = world.get("actors_data", [])
    live = [0, 0]
    for a in actors:
        live[1 if is_female(a) else 0] += 1
    w("- 现存：%d（男 %d · 女 %d）· 男:女 = **%s**" % (
        len(actors), live[0], live[1], ratio(live[0], live[1])))
    w("- 出生队列看第二节，现存人口只是死亡率的结果；两者偏差方向相反属正常（战争）。")

    w("")
    w("## 四、结论")
    w("")
    if issues:
        w("发现 %d 项异常：" % len(issues))
        for it in issues:
            w("- ⚠ %s" % it)
    else:
        w("账本契约与出生性别比均正常，无异常。")

    report = "\n".join(out) + "\n"
    if args.out:
        os.makedirs(os.path.dirname(os.path.abspath(args.out)), exist_ok=True)
        with open(args.out, "w", encoding="utf-8") as fh:
            fh.write(report)
        print("report: " + args.out)
    print("ledger version: %s | lordships %d | reignFacts %d | birth cohorts M:F=%s | live M:F=%s"
          % (version, len(lordships), len(reign_facts), ratio(*total), ratio(live[0], live[1])))
    if issues:
        raise SystemExit(1)


if __name__ == "__main__":
    main()
