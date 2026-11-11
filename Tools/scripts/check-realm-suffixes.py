# -*- coding: utf-8 -*-
"""国号通名覆盖检查：生成器感知，不拿“所有词库”硬匹配。

为什么不能直接扫全部词库：
  - `夏人国名后缀.txt` 是宗/派/阁/宫……（教派/洞府），不是政权通名；
  - `人类国名.txt` 本身是全名（原火教团、白垩圣约城……），后缀嵌在名字里；
  - `野性后缀.txt` 是野性王国的地貌/群落词，不是文明国号。
所以本脚本只做四件事：
  1. 读 `name_generators/**/kingdoms.json`，认出模板里的“后缀位”词库；
  2. 后缀位词库的每一条都必须归入 `RealmName.RawStripSuffixes` 或 `KeepSuffixes`；
  3. 写实素材下的国名后缀库（`word_libraries/**/写实素材/*国名后缀*.txt`）
     即使尚未接入任何生成器，也全部按后缀位硬门禁——它们是写实国名的备用素材，
     不能因为暂时没接线就漏掉；
  4. 模板里没有后缀位的全名库（如 `{人类国名}`）做结尾匹配，
     把未分类的重复尾词列为候选，供一次性分类。

用法（模组根目录）：
    python Tools/scripts/check-realm-suffixes.py
    python Tools/scripts/check-realm-suffixes.py --strict
    python Tools/scripts/check-realm-suffixes.py --include-wild --out _tmp/realm_suffixes.md

退出码：0 通过；1 有未分类显式后缀（或 --strict 下有未分类全名尾词）；2 环境/文件错误。
"""
from __future__ import annotations

import argparse
import collections
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
REALM = ROOT / "Code" / "Debug" / "RealmName.cs"
GENERATOR_GLOB = "name_generators/**/kingdoms.json"
WILD_GLOB = "name_generators/**/wild_kingdoms.json"
WORD_LIBS = ROOT / "word_libraries"
REALISTIC_SUFFIX_GLOB = "word_libraries/**/写实素材/*国名后缀*.txt"

# 教派/洞府后缀，不是政权通名；这些库只做 info，不参与硬门禁。
SECT_LIBS = {"夏人国名", "夏人国名后缀"}
# 野性王国是地貌/群落名，默认不参与文明国号门禁。
WILD_LIBS = {"野性根词", "野性后缀"}

TOKEN_RE = re.compile(r"#.*?#|\{.*?\}|<.*?>|\$.*?\$|[^#{}<>$]+")


def read_text(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def read_realm_table() -> tuple[list[str], list[str]]:
    if not REALM.exists():
        raise SystemExit("找不到 RealmName.cs：" + str(REALM))
    text = read_text(REALM)

    def block(name: str) -> list[str]:
        match = re.search(
            name + r"\s*=\s*\{(.*?)\};", text, re.S)
        if not match:
            raise SystemExit("RealmName.cs 找不到数组：" + name)
        return re.findall(r'"([^"]+)"', match.group(1))

    strip = block("RawStripSuffixes")
    keep = block("KeepSuffixes")
    if not strip:
        raise SystemExit("RawStripSuffixes 为空")
    return strip, keep


def library_index() -> dict[str, list[Path]]:
    index: dict[str, list[Path]] = collections.defaultdict(list)
    for path in sorted(WORD_LIBS.rglob("*.txt")):
        stem = path.stem
        base = stem.split("@", 1)[0]
        index[base].append(path)
    return index


def library_entries(paths: list[Path]) -> list[str]:
    entries: list[str] = []
    for path in paths:
        for line in read_text(path).splitlines():
            value = line.strip()
            if not value or value.startswith("#"):
                continue
            entries.append(value)
    # 去重保序：同一 @风格 变体重复的词只报一次
    seen = set()
    unique = []
    for value in entries:
        if value in seen:
            continue
        seen.add(value)
        unique.append(value)
    return unique


def token_kind(token: str) -> tuple[str, str]:
    if token.startswith("#") and token.endswith("#"):
        return "literal", token[1:-1]
    if token.startswith("{") and token.endswith("}"):
        return "lib", token[1:-1]
    if token.startswith("<") and token.endswith(">"):
        return "required", token[1:-1]
    if token.startswith("$") and token.endswith("$"):
        return "param", token[1:-1]
    return "literal", token


def templates_of(path: Path) -> list[tuple[str, str]]:
    """返回 (generator_id, format)；不关心 default_template 的元数据。"""
    data = json.loads(read_text(path))
    if isinstance(data, dict):
        data = [data]
    out: list[tuple[str, str]] = []
    for generator in data:
        if not isinstance(generator, dict):
            continue
        gid = str(generator.get("id") or path.stem)
        for key in ("default_template", "templates"):
            value = generator.get(key)
            if isinstance(value, dict):
                value = [value]
            if not isinstance(value, list):
                continue
            for template in value:
                if isinstance(template, dict) and template.get("format"):
                    out.append((gid, str(template["format"])))
    return out


def classify_template(fmt: str, libs: dict[str, list[Path]]):
    """返回 (suffix_lib, suffix_literal, full_name_lib, unresolved)。

    后缀位 = 模板最后一个带名字的 token：
      - `{X}` / `<X>`：X 是词库；若模板只有这个 token，它是全名库，否则是后缀库；
      - `#X#` / 纯文本：X 是字面后缀；
      - `$X$`：参数，跳过（野性/特殊命名）。
    """
    tokens = [t for t in TOKEN_RE.findall(fmt) if t.strip()]
    named = []
    for token in tokens:
        kind, value = token_kind(token)
        if kind in ("lib", "required", "literal"):
            if value.strip():
                named.append((kind, value.strip()))
        elif kind == "param":
            return None, None, None, "param"
    if not named:
        return None, None, None, "empty"

    last_kind, last_value = named[-1]
    if last_kind in ("lib", "required"):
        if last_value in SECT_LIBS:
            return None, None, None, "sect:" + last_value
        if last_value in WILD_LIBS:
            return None, None, None, "wild:" + last_value
        if last_value not in libs:
            return None, None, None, "missing-lib:" + last_value
        # 只有一个 token：模板本身就是全名库；否则最后一个库是后缀库。
        if len(named) == 1:
            return None, None, last_value, None
        return last_value, None, None, None

    # 字面后缀：只取最后一段连续文本（`#无名国#` 或 `{...}国`）
    literal = last_value
    if literal in ("", "#"):
        return None, None, None, "empty-literal"
    return None, literal, None, None


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--strict", action="store_true",
                        help="全名库未分类尾词也退出 1；默认只警告")
    parser.add_argument("--include-wild", action="store_true",
                        help="把 wild_kingdoms.json 的野性后缀也列入报告")
    parser.add_argument("--out", default="_tmp/realm_suffixes.md")
    args = parser.parse_args()

    strip, keep = read_realm_table()
    # 长后缀优先，与 RealmName 运行时一致
    strip_sorted = sorted(strip, key=len, reverse=True)
    keep_sorted = sorted(keep, key=len, reverse=True)
    known = set(strip) | set(keep)
    libs = library_index()

    files = sorted(ROOT.glob(GENERATOR_GLOB))
    if args.include_wild:
        files += sorted(ROOT.glob(WILD_GLOB))
    if not files:
        print("找不到 kingdoms.json", file=sys.stderr)
        return 2

    explicit_libs: dict[str, list[Path]] = {}
    full_name_libs: dict[str, list[Path]] = {}
    literal_suffixes: set[str] = set()
    skipped: dict[str, str] = {}
    unresolved: list[str] = []

    for path in files:
        for gid, fmt in templates_of(path):
            suffix_lib, suffix_literal, full_lib, reason = classify_template(fmt, libs)
            if reason:
                if reason.startswith(("sect:", "wild:", "param")):
                    skipped[reason] = gid
                elif reason.startswith(("missing-lib:", "empty")):
                    unresolved.append(f"{path.relative_to(ROOT)} / {gid}: {reason}")
                continue
            if suffix_lib:
                explicit_libs.setdefault(suffix_lib, libs[suffix_lib])
            if full_lib:
                full_name_libs.setdefault(full_lib, libs[full_lib])
            if suffix_literal:
                literal_suffixes.add(suffix_literal)

    # 写实素材里的国名后缀库可能还没接入 kingdoms.json，但同样是「后缀位」素材，
    # 必须一并过表；否则检查器只覆盖已接线的那几套，写实词库永远漏检。
    realistic_files = sorted(ROOT.glob(REALISTIC_SUFFIX_GLOB))
    if not realistic_files:
        print("找不到写实素材国名后缀词库：" + REALISTIC_SUFFIX_GLOB, file=sys.stderr)
        return 2
    for path in realistic_files:
        name = path.stem.split("@", 1)[0]
        if name not in libs:
            unresolved.append(f"{path.relative_to(ROOT)}: 词库索引缺失")
            continue
        explicit_libs.setdefault(name, libs[name])

    explicit_unknown: list[tuple[str, str, list[Path]]] = []
    explicit_rows: list[tuple[str, int, list[Path]]] = []
    for name, paths in sorted(explicit_libs.items()):
        entries = library_entries(paths)
        explicit_rows.append((name, len(entries), paths))
        for entry in entries:
            if entry not in known:
                explicit_unknown.append((name, entry, paths))

    literal_unknown = sorted(s for s in literal_suffixes if s not in known)

    def ends_with_known(value: str):
        for suffix in keep_sorted:
            if value.endswith(suffix):
                return "keep", suffix
        for suffix in strip_sorted:
            if value.endswith(suffix):
                return "strip", suffix
        return None, None

    full_rows: list[tuple[str, int, int, list[tuple[str, int, list[str]]]]] = []
    fullname_unknown_total = 0
    for name, paths in sorted(full_name_libs.items()):
        entries = library_entries(paths)
        matched = 0
        tails: dict[str, list[str]] = collections.defaultdict(list)
        for entry in entries:
            kind, _suffix = ends_with_known(entry)
            if kind:
                matched += 1
                continue
            # 未命中：取最后 2–4 字做候选；只报重复出现的尾词
            for size in (4, 3, 2):
                if len(entry) > size:
                    tail = entry[-size:]
                    if tail not in tails[entry]:
                        tails[tail].append(entry)
                    break
        repeated = [(tail, len(examples), examples[:5])
                    for tail, examples in tails.items() if len(examples) >= 2]
        repeated.sort(key=lambda item: (-item[1], item[0]))
        fullname_unknown_total += len(entries) - matched
        full_rows.append((name, len(entries), matched, repeated))

    out = ROOT / args.out
    out.parent.mkdir(parents=True, exist_ok=True)
    lines: list[str] = []
    lines.append("# 国号通名覆盖检查\n")
    lines.append(f"- RealmName 表：strip {len(strip)} 条，keep {len(keep)} 条")
    lines.append(f"- 扫描生成器：{len(files)} 个文件；写实后缀库：{len(realistic_files)} 个文件")
    lines.append("")
    lines.append("## 一、后缀位词库（生成器引用 + 写实素材，硬门禁）\n")
    lines.append("| 词库 | 条目 | 状态 | 文件 |")
    lines.append("|---|---:|---|---|")
    for name, count, paths in explicit_rows:
        bad = [entry for lib, entry, _p in explicit_unknown if lib == name]
        status = "OK" if not bad else "未分类：" + "、".join(bad)
        file_list = "<br>".join(str(p.relative_to(ROOT)) for p in paths)
        lines.append(f"| {name} | {count} | {status} | {file_list} |")
    if literal_suffixes:
        lines.append("")
        lines.append("后缀位字面量：" + "、".join(sorted(literal_suffixes)))
    lines.append("")
    lines.append("## 二、全名库结尾匹配（默认警告）\n")
    lines.append("| 词库 | 条目 | 已分类 | 未分类尾词候选 |")
    lines.append("|---|---:|---:|---|")
    for name, count, matched, repeated in full_rows:
        candidates = "；".join(f"{tail}×{num}（{ '、'.join(examples) }）"
                               for tail, num, examples in repeated[:8]) or "无"
        lines.append(f"| {name} | {count} | {matched} | {candidates} |")
    lines.append("")
    if skipped:
        lines.append("## 三、跳过（非政权通名）\n")
        for reason, gid in sorted(skipped.items()):
            lines.append(f"- {reason}（{gid}）")
        lines.append("")
    if unresolved:
        lines.append("## 四、无法解析的模板\n")
        for item in unresolved:
            lines.append("- " + item)
        lines.append("")

    explicit_total = sum(count for _name, count, _paths in explicit_rows)
    lines.append("## 结论\n")
    lines.append(f"- 显式后缀：{explicit_total} 条，未分类 {len(explicit_unknown)} 条")
    lines.append(f"- 全名库未命中：{fullname_unknown_total} 条（候选见上）")
    if literal_unknown:
        lines.append("- 字面后缀未分类：" + "、".join(literal_unknown))
    lines.append("")
    out.write_text("\n".join(lines), encoding="utf-8")

    print(f"realm-suffixes: explicit_unknown={len(explicit_unknown)} "
          f"fullname_unmatched={fullname_unknown_total} "
          f"literal_unknown={len(literal_unknown)}")
    print("report: " + str(out))

    if explicit_unknown or literal_unknown:
        return 1
    if unresolved:
        return 1
    if args.strict and fullname_unknown_total > 0:
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
