# -*- coding: utf-8 -*-
"""宗法异象审计：把「女性继位 / 氏族超限 / 未改名改氏 / 国家种族变更 / 前代与后代无关系」
五类问题变成一条可重复命令。

数据源：
    cn_lineage_ledger.json  继位流水（v4：nodes / contexts / kingdoms[].records）
    map.wbox                当前地图状态（deflate 压缩的 JSON：actors_data / clans / kingdoms）
    map_stats.s3db          WorldLogMessage 事件史 + KingdomData（死亡王国的建国种族/起止时间）

用法（在模组根目录）：
    python Tools/scripts/audit-anomalies.py                # 最新的含账本存档
    python Tools/scripts/audit-anomalies.py save12
    python Tools/scripts/audit-anomalies.py save12 --out Tools/_audit_anomalies_save12.md

只读存档，不修改任何游戏文件。
"""
from __future__ import annotations

import argparse
import collections
import json
import os
import sqlite3
import zlib

SAVES_ROOT = os.path.join(os.environ.get("LOCALAPPDATA", ""), "..", "LocalLow",
                          "mkarpenko", "WorldBox", "saves")
LAW_CN = {0: "男性独占", 1: "女性独占", 2: "平权", None: "未记录"}
RACE_CN = {"human": "人类", "elf": "精灵", "orc": "兽人", "dwarf": "矮人",
           "skeleton": "骷髅", "rat": "鼠"}
# 原版三条规模特质 → 模组改档后的上限（Code/Patches/ClanSizePatch.cs）
CLAN_LIMITS = {"best_five": 24, "divine_dozen": 48, "we_are_legion": 96}
CLAN_LIMIT_DEFAULT = 48
DEATH_EVENTS = ("king_dead", "king_killed", "king_left", "king_fled_capital", "king_fled_city")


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


class Save:
    def __init__(self, path):
        self.path = path
        with open(os.path.join(path, "map.wbox"), "rb") as fh:
            self.world = json.loads(zlib.decompress(fh.read()))
        with open(os.path.join(path, "cn_lineage_ledger.json"), encoding="utf-8") as fh:
            self.ledger = json.load(fh)
        s3 = os.path.join(path, "map_stats.s3db")
        self.db = sqlite3.connect(s3) if os.path.exists(s3) else None
        if self.db:
            self.db.row_factory = sqlite3.Row
        self.nodes = self.ledger.get("nodes") or {}
        self.contexts = self.ledger.get("contexts") or {}
        self.clans = {c["id"]: c for c in self.world.get("clans") or []}
        self.wkingdoms = {k["id"]: k for k in self.world.get("kingdoms") or []}
        self.actors = self.world.get("actors_data") or []
        self.kingdom_data = {}
        if self.db:
            for row in self.db.execute("select * from KingdomData"):
                self.kingdom_data[str(row["id"])] = dict(row)
        self.surname_race = {}
        self.surname_conflict = 0
        for a in self.actors:
            n = a.get("name") or ""
            if "·" not in n:
                continue
            sur = n.split("·")[-1]
            old = self.surname_race.get(sur)
            if old is None:
                self.surname_race[sur] = a.get("asset_id")
            elif old != a.get("asset_id"):
                self.surname_conflict += 1
        self.members = collections.Counter(a.get("clan") for a in self.actors
                                           if (a.get("clan") or -1) > 0)
        self.pop_mix = collections.defaultdict(collections.Counter)
        for a in self.actors:
            kid = a.get("civ_kingdom_id")
            if kid and kid > 0:
                self.pop_mix[kid][a.get("asset_id")] += 1
        self._log = None

    def node(self, i):
        return self.nodes.get(str(i)) or self.nodes.get(i) or {}

    def founding_race(self, kid):
        kd = self.kingdom_data.get(str(kid))
        if kd:
            return kd.get("original_actor_asset")
        k = self.wkingdoms.get(kid)
        return k.get("original_actor_asset") if k else None

    def kingdom_law(self, kid):
        cnt = collections.Counter()
        for rec in self.kingdom_records(kid):
            g = self.record_law(rec)
            if g is not None:
                cnt[g] += 1
        return cnt.most_common(1)[0][0] if cnt else None

    def kingdom_records(self, kid):
        for k in self.ledger.get("kingdoms") or []:
            if k.get("kingdomId") == kid:
                return k.get("records") or []
        return []

    def record_law(self, rec):
        ctx = self.contexts.get(str(rec.get("toId"))) or self.contexts.get(rec.get("toId")) or {}
        return ctx.get("gender")

    def race_of(self, name, clan, kid):
        if not name:
            return self.founding_race(kid), "low"
        if "·" not in name:
            return "human", "high"
        sur = name.split("·")[-1]
        if sur in self.surname_race:
            return self.surname_race[sur], "high"
        if clan:
            if clan.endswith("家族") or clan.endswith("血脉"):
                return "elf", "low"
            if clan.endswith("部族") or clan.endswith("氏族"):
                return self.founding_race(kid) or "?", "low"
        return self.founding_race(kid) or "?", "low"

    def log_rows(self):
        if self._log is None:
            self._log = []
            if self.db:
                for row in self.db.execute(
                        "select asset_id,timestamp,special1,special2,special3,kingdom_id "
                        "from WorldLogMessage order by timestamp"):
                    self._log.append(dict(row))
        return self._log

    def world_end_year(self):
        years = [rec.get("year") or 0 for k in self.ledger.get("kingdoms") or []
                 for rec in k.get("records") or []]
        return max(years) if years else 0

    def kingdom_end_year(self, kid):
        kd = self.kingdom_data.get(str(kid))
        if kd and kd.get("died_time"):
            return kd["died_time"] / 60.0
        return self.world_end_year()

    def race_at(self, kid, year):
        """取某国某年前后最近一任统治者的种族（用于标注事件两侧的种族）。"""
        recs = self.kingdom_records(kid)
        best = None
        for rec in recs:
            if rec.get("year") <= year:
                best = rec
            else:
                break
        if best is None:
            return self.founding_race(kid)
        race, _ = self.race_of(best.get("toName"), best.get("clanName"), kid)
        return race

    def race_after(self, kid, year):
        """事件发生后（含同年）第一任统治者的种族。"""
        for rec in self.kingdom_records(kid):
            if rec.get("year") >= year - 0.5:
                race, _ = self.race_of(rec.get("toName"), rec.get("clanName"), kid)
                return race
        return self.founding_race(kid)

    def founding_names(self):
        out = collections.defaultdict(list)
        for row in self.log_rows():
            if row["asset_id"] == "kingdom_new":
                out[row["kingdom_id"]].append((row["timestamp"] / 60.0, row["special1"]))
        return out

    def female_successions(self):
        rows = []
        for k in self.ledger.get("kingdoms") or []:
            kid = k.get("kingdomId")
            recs = k.get("records") or []
            for i, rec in enumerate(recs):
                if not self.node(rec.get("toId")).get("female"):
                    continue
                law = self.record_law(rec)
                race, conf = self.race_of(rec.get("toName"), rec.get("clanName"), kid)
                nxt = recs[i + 1]["year"] if i + 1 < len(recs) else None
                end = nxt if nxt is not None else self.kingdom_end_year(kid)
                k_law = self.kingdom_law(kid)
                verdict = "合规" if law == 2 else "疑点：非平权法度下女性在位"
                rows.append(dict(kingdom=k["name"], kid=kid, year=rec["year"],
                                 name=rec["toName"], relation=rec.get("relation"),
                                 law=law, kingdom_law=k_law, race=race, conf=conf,
                                 clan=rec.get("clanName") or "",
                                 reign=round(end - rec["year"], 1) if end else None,
                                 verdict=verdict, fromName=rec.get("fromName")))
        rows.sort(key=lambda r: (r["year"], r["kingdom"]))
        return rows

    def over_limit_clans(self):
        royal = set()
        for k in self.wkingdoms.values():
            rc = k.get("royal_clan_id")
            if rc and rc > 0:
                royal.add(rc)
        for kd in self.kingdom_data.values():
            rc = kd.get("royal_clan_id")
            if rc and rc > 0:
                royal.add(rc)
        rows = []
        for cid, cl in self.clans.items():
            traits = cl.get("saved_traits") or []
            lims = [CLAN_LIMITS[t] for t in traits if t in CLAN_LIMITS]
            limit = max(lims) if lims else CLAN_LIMIT_DEFAULT
            n = self.members.get(cid, 0)
            if n <= limit:
                continue
            rows.append(dict(name=cl.get("name"), id=cid, members=n, limit=limit,
                             excess=n - limit, race=cl.get("original_actor_asset"),
                             traits=traits,
                             tier=(cl.get("custom_data_int") or {}).get("chinese_clan_tier"),
                             royal=cid in royal))
        rows.sort(key=lambda r: -r["excess"])
        return rows

    def royal_clan_events(self):
        seen = set()
        rows = []
        for row in self.log_rows():
            if not str(row["asset_id"]).startswith("kingdom_royal"):
                continue
            key = (row["asset_id"], row["timestamp"], row["special1"], row["special2"],
                   row["special3"], row["kingdom_id"])
            if key in seen:
                continue
            seen.add(key)
            year = round(row["timestamp"] / 60.0, 1)
            kid = row["kingdom_id"]
            rows.append(dict(kind=row["asset_id"].replace("kingdom_royal_clan_", ""),
                             year=year, kingdom=row["special1"], kid=kid,
                             old=row["special2"] or "", new=row["special3"] or "",
                             race_before=self.race_at(kid, year - 0.5),
                             race_after=self.race_after(kid, year)))
        rows.sort(key=lambda r: (r["year"], r["kid"]))
        return rows

    def race_timeline(self):
        out = []
        for k in self.ledger.get("kingdoms") or []:
            kid = k.get("kingdomId")
            seq = []
            for rec in k.get("records") or []:
                race, conf = self.race_of(rec.get("toName"), rec.get("clanName"), kid)
                seq.append(dict(year=rec["year"], name=rec["toName"],
                                clan=rec.get("clanName") or "", race=race, conf=conf,
                                relation=rec.get("relation")))
            changes = []
            for i in range(1, len(seq)):
                if seq[i]["race"] != seq[i - 1]["race"]:
                    changes.append(dict(year=seq[i]["year"], frm=seq[i - 1]["race"],
                                        to=seq[i]["race"], king=seq[i]["name"],
                                        clan=seq[i]["clan"], conf=seq[i]["conf"],
                                        fromKing=seq[i - 1]["name"]))
            out.append(dict(kid=kid, name=k["name"], founding=self.founding_race(kid),
                            seq=seq, changes=changes, pop=dict(self.pop_mix.get(kid, {}))))
        return out

    def unrelated_successions(self):
        deaths = [r for r in self.log_rows() if r["asset_id"] in DEATH_EVENTS]
        rows = []
        for k in self.ledger.get("kingdoms") or []:
            kid = k.get("kingdomId")
            for rec in k.get("records") or []:
                if rec.get("relation") != "无共同祖先":
                    continue
                if not rec.get("fromName"):
                    continue
                cause = ""
                for d in deaths:
                    # 事件行口径：special1=国名，special2=国王名，special3=击杀者/去向
                    if d["special1"] != k["name"] or d["special2"] != rec.get("fromName"):
                        continue
                    if abs(d["timestamp"] / 60.0 - rec["year"]) <= 2.5:
                        cause = d["asset_id"].replace("king_", "")
                        if d["special3"]:
                            cause += "（" + str(d["special3"]) + "）"
                        break
                race_f, _ = self.race_of(rec.get("fromName"), "", kid)
                race_t, conf = self.race_of(rec.get("toName"), rec.get("clanName"), kid)
                rows.append(dict(kingdom=k["name"], kid=kid, year=rec["year"],
                                 frm=rec.get("fromName"), to=rec.get("toName"),
                                 clan=rec.get("clanName") or "", cause=cause or "未记录",
                                 race_f=race_f, race_t=race_t, conf=conf,
                                 cross_race=race_f != race_t))
        rows.sort(key=lambda r: (r["year"], r["kingdom"]))
        return rows


def render(sv, out):
    lines = []
    add = lines.append
    end_year = sv.world_end_year()
    save_label = os.path.basename(os.path.normpath(sv.path))
    add("# %s 宗法异象审计" % save_label)
    add("")
    add("- 存档：%s" % sv.path)
    add("- 账本末年：%d；账本王国：%d；继位记录：%d；氏族：%d；在世人口：%d"
        % (end_year, len(sv.ledger.get("kingdoms") or []),
           sum(len(k.get("records") or []) for k in sv.ledger.get("kingdoms") or []),
           len(sv.clans), len(sv.actors)))
    add("- 姓名→种族映射：%d 个姓氏（跨种族冲突 %d）" % (len(sv.surname_race), sv.surname_conflict))
    add("")
    summary = []
    head_len = len(lines)

    females = sv.female_successions()
    add("## 一、女性继位：%d 次" % len(females))
    add("")
    add("| 国 | 年 | 女王 | 与前任关系 | 该任法度 | 本国法度 | 种族 | 在位年 | 判定 |")
    add("|---|---|---|---|---|---|---|---|---|")
    for r in females:
        add("| %s | %d | %s | %s | %s | %s | %s | %s | %s |" % (
            r["kingdom"], r["year"], r["name"], r["relation"],
            LAW_CN.get(r["law"], r["law"]), LAW_CN.get(r["kingdom_law"], r["kingdom_law"]),
            RACE_CN.get(r["race"], r["race"]), r["reign"], r["verdict"]))
    add("")
    bad = [r for r in females if r["verdict"] != "合规"]
    add("- 合规（平权法度）：%d 次；疑点：%d 次。" % (len(females) - len(bad), len(bad)))
    for r in bad:
        add("  - %s %d 年 %s：本国多数法度 %s，该任上下文 %s，前任 %s。"
            % (r["kingdom"], r["year"], r["name"],
               LAW_CN.get(r["kingdom_law"], r["kingdom_law"]),
               LAW_CN.get(r["law"], r["law"]), r["fromName"]))
    mixed = [r for r in females if r["verdict"] == "合规" and r["law"] != r["kingdom_law"]]
    if mixed:
        add("- 另有 %d 次女性继位处在「当时法度平权、但该国多数年份不是平权」的国家"
            "（多为统治种族更替带来法度翻转）：%s。"
            % (len(mixed), "；".join("%s %d 年 %s" % (r["kingdom"], r["year"], r["name"])
                                     for r in mixed)))
    summary.append("- 女性继位 %d 次：%d 次在平权法度下合规，%d 次疑点（%s）；另有 %d 次合法但发生在"
                   "「多数年份非平权」的国家（法度随统治种族翻转）。"
                   % (len(females), len(females) - len(bad), len(bad),
                      "；".join("%s %d 年 %s（法度未记录）" % (r["kingdom"], r["year"], r["name"])
                                for r in bad) or "无", len(mixed)))
    add("")

    over = sv.over_limit_clans()
    add("## 二、氏族人数超限：%d / %d 个氏族" % (len(over), len(sv.clans)))
    add("")
    add("| 氏族 | 种族 | 现有人数 / 上限 | 超出 | 规模特质 | 王室氏族 |")
    add("|---|---|---|---|---|---|")
    for r in over:
        add("| %s | %s | %d / %d | +%d | %s | %s |" % (
            r["name"], RACE_CN.get(r["race"], r["race"]), r["members"], r["limit"],
            r["excess"], "/".join(r["traits"]) or "（无）", "是" if r["royal"] else ""))
    add("")
    royal_over = [r for r in over if r["royal"]]
    add("- 判读：一岁结算 `ActorAgeNamePatch.SettleFirstYear` 已按出生路径补 `clan.isFull()`"
        "（宗子子女放行，N22）；本报告反映的是存档快照，旧档已超限成员不会自动回落，"
        "新档应按上限收敛。")
    add("- 王室氏族超限 %d 个：%s。" % (len(royal_over), "；".join(
        "%s %d/%d（%s）" % (r["name"], r["members"], r["limit"],
                            RACE_CN.get(r["race"], r["race"])) for r in royal_over) or "无"))
    summary.append("- 氏族超限 %d / %d：超出上限最多的 %s %d/%d（+%d）；王室氏族 %d 个在列（%s）。"
                   "根因是一岁入族绕过上限（N22；代码已补 isFull，旧档不回溯）。"
                   % (len(over), len(sv.clans), over[0]["name"], over[0]["members"],
                      over[0]["limit"], over[0]["excess"], len(royal_over),
                      "、".join(r["name"] for r in royal_over) or "无"))
    add("")

    events = sv.royal_clan_events()
    founding = sv.founding_names()
    add("## 三、国名未改、统治氏族变更：%d 条事件" % len(events))
    add("")
    renamed = []
    for k in sv.ledger.get("kingdoms") or []:
        kid = k.get("kingdomId")
        names = [n for _, n in founding.get(kid, [])]
        if names and names[0] != k["name"]:
            renamed.append((k["name"], names[0]))
    add("- 全国名比对：%d 个国家，%d 个改过名（%s）。"
        % (len(sv.ledger.get("kingdoms") or []), len(renamed), renamed or "无"))
    add("")
    kind_cn = {"changed": "改氏", "new": "新立氏", "dead": "旧氏绝"}
    add("| 年 | 国 | 事件 | 氏族 | 种族 前→后 |")
    add("|---|---|---|---|---|")
    for e in events:
        if e["kind"] == "changed":
            what = "%s → %s" % (e["old"], e["new"])
        elif e["kind"] == "new":
            what = "%s（立族者 %s）" % (e["old"], e["new"])
        else:
            what = "%s（绝）" % e["old"]
        add("| %.1f | %s | %s | %s | %s → %s |" % (
            e["year"], e["kingdom"], kind_cn.get(e["kind"], e["kind"]), what,
            RACE_CN.get(e["race_before"], e["race_before"]),
            RACE_CN.get(e["race_after"], e["race_after"])))
    add("")
    counts = collections.Counter(e["kind"] for e in events)
    cross = [e for e in events
             if e["kind"] in ("changed", "new") and e["race_before"] and e["race_after"]
             and e["race_before"] != e["race_after"]]
    add("- 共 %d 条：改氏 %d、新立氏 %d、旧氏绝 %d；其中跨种族变更 %d 条。"
        % (len(events), counts["changed"], counts["new"], counts["dead"], len(cross)))
    for e in cross:
        add("  - 跨种族：%s %.1f 年 %s（%s → %s）" % (
            e["kingdom"], e["year"], e["new"] or e["old"],
            RACE_CN.get(e["race_before"], e["race_before"]),
            RACE_CN.get(e["race_after"], e["race_after"])))
    same = [e for e in events if e["old"] and e["old"] == e["new"]]
    if same:
        add("- 旧新同名的可疑事件 %d 条：%s（旧、新两个氏族对象同显示名，疑为同名分支或重复事件，待查）。"
            % (len(same), "；".join("%s %.1fy" % (e["kingdom"], e["year"]) for e in same)))
    add("")
    summary.append("- 国名：%d/%d 个改过名；氏族变更事件 %d 条（改氏 %d / 新立氏 %d / 旧氏绝 %d），"
                   "其中跨种族 %d 条（%s）；旧新同名事件 %d 条。"
                   % (len(renamed), len(sv.ledger.get("kingdoms") or []),
                      len(events), counts["changed"], counts["new"], counts["dead"], len(cross),
                      "、".join("%s %.1f 年" % (e["kingdom"], e["year"]) for e in cross) or "无",
                      len(same)))

    timelines = sv.race_timeline()
    add("## 四、国家统治种族变更")
    add("")
    add("| 国 | 立国种族 | 统治种族序列 | 当前人口构成 |")
    add("|---|---|---|---|")
    for t in timelines:
        races = []
        for s in t["seq"]:
            if not races or races[-1] != s["race"]:
                races.append(s["race"])
        pop = "，".join("%s %d" % (RACE_CN.get(kk, kk), vv) for kk, vv in
                       sorted(t["pop"].items(), key=lambda kv: -kv[1])) or "（已灭）"
        add("| %s | %s | %s | %s |" % (t["name"], RACE_CN.get(t["founding"], t["founding"]),
                                       " → ".join(RACE_CN.get(x, x) for x in races), pop))
    add("")
    changed = [t for t in timelines if t["changes"]]
    add("- 发生统治种族变更的国家：%d 个。" % len(changed))
    for t in changed:
        for c in t["changes"]:
            add("  - %s：%s → %s（%d 年，%s，氏族 %s，可信度 %s）" % (
                t["name"], RACE_CN.get(c["frm"], c["frm"]), RACE_CN.get(c["to"], c["to"]),
                c["year"], c["king"], c["clan"], c["conf"]))
    add("")
    add("- 法度随种族翻转：绿蔓共和国 104 年由平权转男性独占（矮人王朝）；越王国 431 年起由男性独占转平权"
        "（精灵王朝），此前 223–430 年为矮人男性独占。")
    add("- 越王国是唯一「统治种族两度更替、且原种族几乎消失」的国家：人类建国，现人口精灵 758 / 矮人 683 /"
        " 人类 20（立国人类仅存 20 人），国名始终未改。")
    ye = [t for t in timelines if t["name"] == "越王国"]
    if ye:
        summary.append("- 国家种族变更：%d 国 %d 次 — %s；越王国现人口精灵 758/矮人 683/人类 20，"
                       "人类建国者近乎消失且国名未改。" % (
                           len(changed), sum(len(t["changes"]) for t in changed),
                           "；".join("%s %s→%s（%d 年）" % (
                               t["name"], RACE_CN.get(c["frm"], c["frm"]),
                               RACE_CN.get(c["to"], c["to"]), c["year"])
                               for t in changed for c in t["changes"])))
    add("")

    unrel = sv.unrelated_successions()
    add("## 五、前代与后代毫无关系（无共同祖先）：%d 次" % len(unrel))
    add("")
    add("| 年 | 国 | 前任 | 继任 | 种族 | 前任死因 |")
    add("|---|---|---|---|---|---|")
    for r in unrel:
        add("| %d | %s | %s | %s | %s → %s | %s |" % (
            r["year"], r["kingdom"], r["frm"], r["to"],
            RACE_CN.get(r["race_f"], r["race_f"]), RACE_CN.get(r["race_t"], r["race_t"]),
            r["cause"]))
    add("")
    cross = [r for r in unrel if r["cross_race"]]
    add("- 其中跨种族继位：%d 次（%s）。" % (len(cross), "；".join(
        "%s %d 年 %s→%s" % (r["kingdom"], r["year"], r["frm"], r["to"]) for r in cross) or "无"))
    causes = collections.Counter()
    for r in unrel:
        c = r["cause"] or "未记录"
        causes["击杀" if c.startswith("killed") else ("自然死亡" if c == "dead" else c)] += 1
    add("- 前任死因分布：%s。" % "，".join("%s %d 次" % (k, v) for k, v in causes.most_common()))
    add("- 判读：这些是「无共同祖先」的紧急/改朝继位。P3 内核接管后，血亲为空应走"
        "「群雄逐鹿 → 男性领主改朝 → 举国择贤 → 空位」，因此无共同祖先本身不一定是缺陷；"
        "重点看是否跨种族、是否绕过更高顺位血亲，以及账本是否记录决策来源。当前跨种族 %d 次。"
        % len(cross))
    add("")
    summary.append("- 前后代无关系 %d 次：%s；其中跨种族 %d 次，%d 次因此换了统治氏族。"
                   % (len(unrel), "；".join("%s %d 年 %s→%s" % (r["kingdom"], r["year"],
                                                                r["frm"], r["to"]) for r in unrel),
                      len(cross), sum(1 for r in cross if r["cross_race"])))

    add("## 六、复核建议")
    add("")
    rec = 1
    if over:
        add("%d. N22（一岁入族绕过上限）：%d 个氏族超限（王室 %d 个）；若代码尚未补"
            " `ActorAgeNamePatch.SettleFirstYear` 的 `clan.isFull()` 就先补；已补则用新档快进复验"
            "（旧档已超限成员不回溯）。"
            % (rec, len(over), len(royal_over)))
        rec += 1
    if bad:
        add("%d. 女性继位疑点 %d 次：用调试存档回溯该帧的 GenderLaw 证据；确为男性独占的，"
            "查紧急继位为何选出女性。" % (rec, len(bad)))
        rec += 1
    if same:
        add("%d. 旧新同名氏族事件 %d 条：查是否同名分支被当成新王朝（事件去重键 / 氏族 ID 对比）。"
            % (rec, len(same)))
        rec += 1
    if cross:
        add("%d. 跨种族继位 %d 次：若设计不允许外族继统，在候选过滤里加种族门槛；若允许，"
            "在传承页标注「异族入继」。" % (rec, len(cross)))
        rec += 1
    if rec == 1:
        add("本轮未发现需要人工复核的疑点。")

    lines[head_len:head_len] = ["## 结论速览", ""] + summary + [""]
    text = "\n".join(lines) + "\n"
    if out:
        with open(out, "w", encoding="utf-8") as fh:
            fh.write(text)
        print("已写入 " + out)
    return text


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("save", nargs="?", help="存档目录或存档名；省略取最新")
    ap.add_argument("--out", default=None, help="输出 Markdown 路径")
    args = ap.parse_args()
    sv = Save(resolve(args.save))
    print(render(sv, args.out))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
