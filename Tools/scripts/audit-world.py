# -*- coding: utf-8 -*-
"""世界状态审计：把「跑了上千年之后世界到底成了什么样」变成一条可重复命令。

与 audit-save.py 的分工：
    audit-save.py  只看继位流水是否合宗法（违宪/疑点），数据源是账本 + 事件史。
    audit-world.py 看整张地图的实际状态（种族/王国/氏族/姓氏/法度/分宗/引用完整性），
                   数据源是 map.wbox（deflate 压缩的存档 JSON）+ 账本做交叉核对。

用法（在模组根目录）：
    python Tools/scripts/audit-world.py                    # 最新的含账本存档
    python Tools/scripts/audit-world.py save12
    python Tools/scripts/audit-world.py "C:/.../saves/save12" --out report.md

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
RACES = ["human", "elf", "orc", "dwarf"]
RACE_CN = {"human": "人类", "elf": "精灵", "orc": "兽人", "dwarf": "矮人"}
LAW_CN = {0: "男性独占", 1: "女性独占", 2: "平权"}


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
    ledger = None
    lp = os.path.join(save, "cn_lineage_ledger.json")
    if os.path.exists(lp):
        with open(lp, encoding="utf-8") as fh:
            ledger = json.load(fh)
    return world, ledger


def cstr(entity, key):
    return (entity.get("custom_data_string") or {}).get(key, "") or ""


def cint(entity, key, default=0):
    v = (entity.get("custom_data_int") or {}).get(key)
    return default if v is None else v


def clong(entity, key, default=-1):
    v = (entity.get("custom_data_long") or {}).get(key)
    return default if v is None else v


def is_female(actor):
    # 存档省略默认值：ActorSex.Male = 0 不写，Female = 1 才写。
    return actor.get("sex") == 1


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("save", nargs="?", help="存档目录或存档名；省略取最新")
    ap.add_argument("--out", default=None, help="输出 Markdown 路径")
    args = ap.parse_args()

    save = resolve(args.save)
    world, ledger = load(save)
    stats = world.get("mapStats", {})
    actors = world.get("actors_data", [])
    kingdoms = world.get("kingdoms", [])
    clans = world.get("clans", [])
    cities = world.get("cities", [])
    families = world.get("families", [])
    year = stats.get("history_current_year", 0)

    by_id = {a["id"]: a for a in actors}
    clan_by_id = {c["id"]: c for c in clans}
    kingdom_by_id = {k["id"]: k for k in kingdoms}
    clan_members = collections.Counter(a.get("clan") for a in actors if a.get("clan") in clan_by_id)
    kingdom_members = collections.Counter(a.get("civ_kingdom_id") for a in actors)
    race_actors = collections.defaultdict(list)
    for a in actors:
        race_actors[a.get("asset_id", "?")].append(a)

    out = []
    w = out.append
    w("# 世界状态审计（实际地图）")
    w("")
    w(f"- 存档：`{save}`")
    w(f"- 世界年 **{year}**；人口 {stats.get('population', 0)}；王国 {len(kingdoms)}；城市 {len(cities)}；"
      f"氏族 {len(clans)}；家族 {len(families)}；活人存档 {len(actors)}")
    if ledger:
        w(f"- 账本 v{ledger.get('version')}：谱系节点 {len(ledger.get('nodes', {}))}，"
          f"contexts {len(ledger.get('contexts', {}))}，记过继位的王国 {len(ledger.get('kingdoms', []))}")
    w("")

    # ---------- 结论 ----------
    branch_clans = [c for c in clans if clong(c, "chinese_branch_clan", -1) not in (-1, 0)]
    groups = collections.defaultdict(list)
    for c in clans:
        root = cstr(c, "chinese_clan_surname").split("·")[0]
        if root:
            groups[root].append(c)
    big_lines = [(s, cs) for s, cs in groups.items() if len(cs) > 1]
    w("## 结论")
    w("")
    w(f"- 世界已跑 **{year} 年**，在册种族："
      + "、".join(f"{RACE_CN.get(r, r)} {len(race_actors[r])}" for r in RACES if race_actors.get(r)))
    w(f"- {len(kingdoms)} 个王国并存，种族上 " + "、".join(
        f"{k['name']}（{RACE_CN.get(collections.Counter(
            a.get('asset_id') for a in actors if a.get('civ_kingdom_id') == k['id']).most_common(1)[0][0], '?')}）"
        for k in kingdoms))
    w(f"- 姓氏与氏族贯通：{len(clans)} 个氏族、{len(groups)} 个姓氏大宗；"
      f"分宗 {len(branch_clans)} 个（占 {len(branch_clans)/max(1,len(clans))*100:.0f}%），"
      f"{len(big_lines)} 个姓开出多支小宗")
    if ledger:
        ledger_kingdoms = ledger.get("kingdoms", [])
        recs = [r for e in ledger_kingdoms for r in e.get("records", [])]
        w(f"- 继位流水 {len(recs)} 条，跨度 {min((r['year'] for r in recs), default=0)}–"
          f"{max((r['year'] for r in recs), default=0)} 年；账本 {len(ledger_kingdoms)} 个王国中 "
          f"{len(kingdoms)} 个仍存续")
    w("")

    # ---------- 种族 ----------
    w("## 一、种族分布")
    w("")
    w("| 种族 | 人口 | 占比 | 占王国 | 氏族 | 姓氏种数 | 样例 |")
    w("|---|---|---|---|---|---|---|")
    for race, lst in sorted(race_actors.items(), key=lambda kv: -len(kv[1])):
        fams = {cstr(a, "chinese_family_name") for a in lst if cstr(a, "chinese_family_name")}
        kcount = len({a.get("civ_kingdom_id") for a in lst if a.get("civ_kingdom_id") in kingdom_by_id})
        ccount = len({a.get("clan") for a in lst if a.get("clan") in clan_by_id})
        w(f"| {RACE_CN.get(race, race)} | {len(lst)} | {len(lst)/max(1,len(actors))*100:.1f}% | "
          f"{kcount} | {ccount} | {len(fams)} | {'、'.join(a['name'] for a in lst[:3])} |")
    w("")

    # ---------- 王国 ----------
    w("## 二、现存王国")
    w("")
    w("| 王国 | 统治种族 | 国王 | 性别 | 王室氏族 | 城市 | 人口 | 在位代数 | 继位 | 原版历任 | 均位年 |")
    w("|---|---|---|---|---|---|---|---|---|---|---|")
    ledger_by_kid = {e.get("kingdomId"): e for e in (ledger or {}).get("kingdoms", [])}
    for k in sorted(kingdoms, key=lambda k: -kingdom_members[k["id"]]):
        kid = k["id"]
        races = collections.Counter(a.get("asset_id") for a in actors if a.get("civ_kingdom_id") == kid)
        rname = RACE_CN.get(races.most_common(1)[0][0], races.most_common(1)[0][0]) if races else "—"
        king = by_id.get(k.get("kingID"))
        royal = clan_by_id.get(k.get("royal_clan_id"))
        ncity = sum(1 for c in cities if c.get("kingdomID") == kid)
        recs = (ledger_by_kid.get(kid) or {}).get("records", [])
        avg = (recs[-1]["year"] - recs[0]["year"]) / max(1, len(recs) - 1) if len(recs) > 1 else 0
        w(f"| {k['name']} | {rname} | {king['name'] if king else '（无）'} | "
          f"{'女' if king and is_female(king) else ('男' if king else '—')} | {royal['name'] if royal else '—'} | "
          f"{ncity} | {kingdom_members[kid]} | {cint(k, 'chinese_last_king_generation')} | {len(recs)} | "
          f"{len(k.get('past_rulers', []))} | {avg:.0f} |")
    w("")

    # ---------- 氏族 ----------
    w("## 三、氏族（按现存成员）")
    w("")
    w("| 氏族 | 姓 | 种族 | 当前王国 | 宗主 | 成员 | 代深 | 分宗自 |")
    w("|---|---|---|---|---|---|---|---|")
    def clan_kingdom(c):
        cnt = collections.Counter(a.get("civ_kingdom_id") for a in actors
                                  if a.get("clan") == c["id"] and a.get("civ_kingdom_id") in kingdom_by_id)
        return kingdom_by_id[cnt.most_common(1)[0][0]]["name"] if cnt else "—"
    for c in sorted(clans, key=lambda c: -clan_members.get(c["id"], 0))[:15]:
        chief = by_id.get(c.get("chief_id"))
        branch = clong(c, "chinese_branch_clan", -1)
        bname = clan_by_id[branch]["name"] if branch in clan_by_id else "—"
        w(f"| {c['name']} | {cstr(c, 'chinese_clan_surname')} | {c.get('creator_species_id', '?')} | "
          f"{clan_kingdom(c)} | {chief['name'] if chief else '（缺）'} | {clan_members.get(c['id'], 0)} | "
          f"{cint(c, 'chinese_last_chief_generation')} | {bname} |")
    w("")

    # ---------- 姓氏 ----------
    w("## 四、中文姓氏分布（每族前 8）")
    w("")
    for race in RACES:
        lst = race_actors.get(race, [])
        if not lst:
            continue
        cnt = collections.Counter(cstr(a, "chinese_family_name") for a in lst if cstr(a, "chinese_family_name"))
        no = sum(1 for a in lst if not cstr(a, "chinese_family_name"))
        w(f"- **{RACE_CN[race]}**：姓氏 {len(cnt)} 种，无姓氏 {no} 人；"
          + "、".join(f"{s}×{n}" for s, n in cnt.most_common(8)))
    w("")

    # ---------- 宗法 ----------
    w("## 五、宗法数据与分宗")
    w("")
    law_by_race = collections.defaultdict(collections.Counter)
    for a in actors:
        law_by_race[a.get("asset_id", "?")][cint(a, "chinese_line_mode", None)] += 1
    w("| 种族 | line_mode（性别法） |")
    w("|---|---|")
    for race, cnt in law_by_race.items():
        w(f"| {RACE_CN.get(race, race)} | " + "、".join(
            f"{LAW_CN.get(k, k)}×{v}" for k, v in cnt.most_common()) + " |")
    w("")
    gaps = []
    for c in branch_clans:
        b = clong(c, "chinese_branch_clan", -1)
        if b in clan_by_id:
            gaps.append(cint(clan_by_id[b], "chinese_founder_generation", 0)
                        - cint(c, "chinese_founder_generation", 0))
    w(f"- 分宗氏族 **{len(branch_clans)} / {len(clans)}**；"
      + (f"分宗时距本源立族最早 {min(gaps)} 代、最晚 {max(gaps)} 代"
         if gaps else "暂无可对上的分宗代差"))
    w(f"- 同姓多支（大宗/小宗）：{len(big_lines)} 个姓，最多的是 "
      + "、".join(f"{s} {len(cs)} 支" for s, cs in sorted(big_lines, key=lambda kv: -len(kv[1]))[:5]))
    w(f"- 最深谱系代：{max((n.get('generation', 0) for n in (ledger or {}).get('nodes', {}).values()), default=0)}"
      if ledger else "- 无账本，跳过谱系深度")
    w("")

    # ---------- 完整性 ----------
    w("## 六、引用与法度完整性")
    w("")
    issues = []
    dd = [a["name"] for a in actors if "··" in a["name"]]
    if dd:
        races = sorted({a.get("asset_id", "?") for a in actors if "··" in a["name"]})
        issues.append(f"- 名字出现空中间段「··」：{len(dd)} 人（种族：{'、'.join(races)}），例：{'、'.join(dd[:5])}")
    for race in RACES:
        bad = [a for a in race_actors.get(race, []) if not cstr(a, "chinese_family_name")]
        if bad:
            issues.append(f"- {RACE_CN[race]}无中文姓氏：{len(bad)} 人")
    dangling_clan = sum(1 for a in actors if a.get("clan") not in (None, -1) and a.get("clan") not in clan_by_id)
    if dangling_clan:
        issues.append(f"- 引用不存在的氏族：{dangling_clan} 人")
    dangling_k = sum(1 for a in actors if a.get("civ_kingdom_id") not in (None, -1) and a.get("civ_kingdom_id") not in kingdom_by_id)
    if dangling_k:
        issues.append(f"- 引用不存在的王国：{dangling_k} 人")
    missing_chief = [c for c in clans if c.get("chief_id") not in by_id]
    if missing_chief:
        issues.append(f"- 宗主缺失或已亡：{len(missing_chief)} / {len(clans)} 个氏族")
    mixed = {cid: dict(c) for cid, c in
             ((cid, collections.Counter(a.get("asset_id") for a in actors if a.get("clan") == cid))
              for cid in clan_by_id) if len(c) > 1}
    if mixed:
        issues.append(f"- 跨种族氏族：{len(mixed)} 个")
    bad_surname = 0
    for a in actors:
        c = clan_by_id.get(a.get("clan"))
        s = cstr(a, "chinese_family_name")
        if c and s and cstr(c, "chinese_clan_surname") and not s.startswith(cstr(c, "chinese_clan_surname")):
            bad_surname += 1
    if bad_surname:
        issues.append(f"- 成员姓氏与本族姓不符：{bad_surname} 人")
    female_kings = []
    for k in kingdoms:
        king = by_id.get(k.get("kingID"))
        if king and is_female(king):
            law = cint(king, "chinese_line_mode", 0)
            female_kings.append((k["name"], king["name"], LAW_CN.get(law, law)))
    if female_kings:
        illegal = [f for f in female_kings if f[2] != "平权"]
        tag = "**违反男性独占**" if illegal else "均在平权法度下，合法"
        issues.append(f"- 女性国王：{len(female_kings)} 位（{tag}）："
                      + "、".join(f"{n}（{kn}，{law}）" for n, kn, law in female_kings))
    king_not_royal = [(k["name"], by_id[k["kingID"]]["name"]) for k in kingdoms
                      if k.get("kingID") in by_id and k.get("royal_clan_id") not in (None, -1)
                      and by_id[k["kingID"]].get("clan") != k.get("royal_clan_id")]
    if king_not_royal:
        issues.append(f"- 国王不属于王室氏族：{len(king_not_royal)} 例，例：{king_not_royal[:3]}")
    name_bad = [a["name"] for a in actors if cstr(a, "chinese_family_name") and cstr(a, "chinese_family_name") not in a["name"]]
    if name_bad:
        issues.append(f"- 姓名里找不到对应姓氏：{len(name_bad)} 人，例：{'、'.join(name_bad[:5])}")
    w("\n".join(issues) if issues else "未发现引用悬空或法度异常。")
    w("")

    # ---------- 账本 ----------
    if ledger:
        w("## 七、账本对账")
        w("")
        nodes = ledger.get("nodes", {})
        ctx = ledger.get("contexts", {})
        alive_nodes = sum(1 for n in nodes.values() if n.get("alive"))
        gens = [n.get("generation", 0) for n in nodes.values()]
        w(f"- 谱系节点 {len(nodes)}（存档时仍 alive {alive_nodes}），最深 {max(gens) if gens else 0} 代")
        law_ctx = collections.Counter(LAW_CN.get(c.get("gender"), c.get("gender")) for c in ctx.values())
        w(f"- contexts {len(ctx)}：法度分布 " + "、".join(f"{k}×{v}" for k, v in law_ctx.most_common()))
        alive_kids = {k["id"] for k in kingdoms}
        gone = [e for e in ledger.get("kingdoms", []) if e.get("kingdomId") not in alive_kids]
        w(f"- 账本记过继位的王国 {len(ledger.get('kingdoms', []))} 个；现存 {len(alive_kids)} 个；已灭亡 {len(gone)} 个")
        if gone:
            w(f"  - 灭亡：{'、'.join(e.get('name', '?') for e in gone)}")
        recs = [(e.get("name", "?"), r) for e in ledger.get("kingdoms", []) for r in e.get("records", [])]
        if recs:
            w(f"- 继位记录 {len(recs)} 条，最早 {min(r['year'] for _, r in recs)} 年，最晚 {max(r['year'] for _, r in recs)} 年")
            fem = [(n, r["year"], (nodes.get(str(r['toId'])) or {}).get("name", "")) for n, r in recs
                   if (nodes.get(str(r['toId'])) or {}).get("female")]
            w(f"- 女性继位 {len(fem)} 次" + (f"：{'、'.join(f'{n} {y}年 {nm}' for n, y, nm in fem[:6])}" if fem else ""))
            diff = [(k["name"], len(k.get("past_rulers", [])), len(ledger_by_kid[k["id"]].get("records", [])))
                    for k in kingdoms if k["id"] in ledger_by_kid
                    and len(k.get("past_rulers", [])) != len(ledger_by_kid[k["id"]].get("records", []))]
            if diff:
                w("- 原版历任数 ≠ 账本记录数：" + "；".join(f"{n} 原版{m}/账本{l}" for n, m, l in diff)
                  + "（账本比原版完整，原版历史会被截断）")
        w("")

    report = "\n".join(out)
    target = args.out or os.path.join(os.getcwd(), "audit_world_%s.md" % os.path.basename(save.rstrip("/\\")))
    with open(target, "w", encoding="utf-8") as fh:
        fh.write(report + "\n")
    print("save:", save)
    print("year:", year, "pop:", len(actors), "kingdoms:", len(kingdoms), "clans:", len(clans),
          "cities:", len(cities), "branch:", len(branch_clans), "surname-groups:", len(groups))
    print("issues:", len(issues))
    print("report:", target)


if __name__ == "__main__":
    main()
