"""长局采样汇总：把 samples.jsonl + events.jsonl 汇总成一份可读报告。

只读。输出默认写到 _tmp/longrun/report.md。
  python Tools/scripts/longrun-report.py --out _tmp/longrun/report.md
"""

import argparse
import json
import os
from collections import Counter


def read_jsonl(path):
    if not os.path.exists(path):
        return []
    out = []
    with open(path, encoding="utf-8") as fh:
        for line in fh:
            try:
                out.append(json.loads(line))
            except json.JSONDecodeError:
                pass
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default="_tmp/longrun")
    args = ap.parse_args()
    base = os.path.abspath(args.out)
    samples = read_jsonl(os.path.join(base, "samples.jsonl"))
    events = read_jsonl(os.path.join(base, "events.jsonl"))

    out = []
    w = out.append
    w("# 长局持续采样汇总")
    w("")
    if not samples:
        w("（暂无样本）")
        print("\n".join(out))
        return

    first, last = samples[0], samples[-1]
    w("- 采样次数：**%d**；首样 %s，末样 %s" %
      (len(samples), first["at"], last["at"]))
    w("- 世界年：%d → %d（跨度 +%d）；人口 %d → %d" %
      (first["year"], last["year"], last["year"] - first["year"],
       first["population"], last["population"]))
    w("- 现存国 %d → %d；城 %d → %d；氏族 %d；分宗族 %d → %d" %
      (first["kingdoms"], last["kingdoms"], first["cities"], last["cities"],
       last["clans_total"], first["clans_branch"], last["clans_branch"]))
    w("- 账本：v%d，继位记录 %d → %d，谱系节点 %d，宗子任期 %d" %
      (last["ledger_version"], first["ledger_reigns"], last["ledger_reigns"],
       last["ledger_nodes"], last["chief_terms"]))
    w("")

    w("## 一、静态推演答不了、只看实机的问题")
    w("")
    # 分宗：日志里没有「分宗」成功文案，以账本 clans_branch 的跨样本增长为准。
    branch_delta = last["clans_branch"] - first["clans_branch"]
    if branch_delta > 0:
        w("- **分宗次数**：账本分宗族由 %d 增至 %d，净增 %d（本采样窗内）。" %
          (first["clans_branch"], last["clans_branch"], branch_delta))
    else:
        w("- **分宗次数**：本采样窗内账本分宗族恒为 %d，未观察到新分宗。" %
          last["clans_branch"])
    # 女性继承：审计口径在 chief_terms 里没有性别，用继位事件的名字无法判定；
    # 由 audit-anomalies.py 单独给。这里只标出需要外部审计。
    w("- **女性继承**：本汇总不含性别判定，需跑 `audit-anomalies.py <save>` 的「女性继位」一节。")
    w("- **宗子表**：见存档 `cn_lineage_chief_terms.json`（本窗 %d 条任期）。" %
      last["chief_terms"])
    # 群雄逐鹿 = 改朝/篡位频次
    c = last["log_event_counts"]
    w("- **群雄逐鹿**（本窗日志累计）：继位决定 %d 次（其中篡位 %d、举国择贤改朝 %d）、"
      "无地注销 %d、空悬 %d。" %
      (c.get("succession", 0), c.get("usurp", 0), c.get("reform", 0),
       c.get("stateless", 0), c.get("vacancy", 0)))
    w("")

    w("## 二、异常信号")
    w("")
    w("- 编译错误 %d；冻结/播报/巡检异常 %d；补立根族 %d；无合法宗子摄理 %d。" %
      (c.get("compile_error", 0), c.get("anomaly", 0),
       c.get("refounder", 0), c.get("senior_fallback", 0)))
    w("")

    w("## 三、事件明细（最近 20 条）")
    w("")
    for e in events[-20:]:
        w("- [%s] %s" % (",".join(e["tags"]), e["line"]))
    w("")

    text = "\n".join(out)
    path = os.path.join(base, "report.md")
    with open(path, "w", encoding="utf-8") as fh:
        fh.write(text)
    print("report:", path)
    print("samples=%d year=%d→%d events=%d" %
          (len(samples), first["year"], last["year"], len(events)))


if __name__ == "__main__":
    main()
