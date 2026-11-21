
#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""反编译源码查询工具（WorldBox / Assembly-CSharp）。

为什么要它：游戏本体行为只写在反编译源码里，但在此之前我们只有 rg 和猜。
本工具把反编译树变成可检索、可跳转、可校验的索引：

  find <regex>        按正则搜源码行（永远读真实源码，不会过期）
  show <Type[.Member]> 打印类型成员表 / 方法完整体（带行号）
  callers <symbol>    谁调用了它（codegraph，镜像索引）
  callees <symbol>    它调用了谁
  impact <symbol>     改它会影响谁
  check               校验 Code/ 里 AccessTools 引用与反编译源码是否对得上
  sync                把反编译树镜像到模组目录之外（默认 %LOCALAPPDATA%/ChineseName/vanilla-src）并更新 codegraph 索引
  status              查看源码/镜像/索引状态

源码根默认 E:/Game/源码/Assembly-CSharp，可用 --src 或环境变量 VANILLA_SRC 覆盖。
镜像与索引写在模组目录之外（默认 %LOCALAPPDATA%/ChineseName/vanilla-src），不碰游戏与反编译目录；
放模组里会被 NML 当源码一起编译，2026-11-09 已实测炸过整树构建。
"""

import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
from datetime import datetime, timezone
from pathlib import Path

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    sys.stderr.reconfigure(encoding="utf-8", errors="replace")

REPO = Path(__file__).resolve().parents[2]
DEFAULT_SRC = os.environ.get("VANILLA_SRC", "E:/Game/源码/Assembly-CSharp")
# 镜像必须放在模组目录之外：NML 编译模组目录下所有 .cs（含 _tmp/），
# 2443 个反编译文件放进去会让游戏侧编译直接炸掉。
_LOCAL = Path(os.environ.get("LOCALAPPDATA") or Path.home())
MIRROR = Path(os.environ.get("VANILLA_MIRROR") or (_LOCAL / "ChineseName" / "vanilla-src"))

CLASS_RE = re.compile(
    r"^\s*(?:\[[^\]]*\]\s*)*"
    r"(?:(?:public|internal|private|protected|static|sealed|abstract|partial|unsafe|readonly|ref|record|new)\s+)*"
    r"(class|struct|interface|enum)\s+([A-Za-z_]\w*)",
    re.M,
)
MODS = r"(?:public|private|protected|internal|static|virtual|override|sealed|abstract|async|extern|unsafe|new|readonly|const|partial)"
DECL_RE = re.compile(
    r"(?m)^\s*(?:\[[^\]]*\]\s*)*(?:" + MODS + r"\s+)+[^;{}\n]*?\b([A-Za-z_]\w*)\s*(?:[\(<;={])"
)
# 带初始化器的字段：类型可能本身就是泛型（List<T> name = ...），DECL_RE 会先撞上 List< 而记成 List，
# 所以再用「名字紧跟 = 或 ;」补一遍，保证 AccessTools.Field 的契约校验能认到这些字段。
FIELD_RE = re.compile(
    r"(?m)^\s*(?:\[[^\]]*\]\s*)*(?:" + MODS + r"\s+)+[^;{}\n=]*?\b([A-Za-z_]\w*)\s*(?:=(?![=>])|;)"
)
AT_RE = re.compile(
    r"(?:AccessTools\.(Method|Property|Field)|RequireMethod)\s*\(\s*typeof\s*\(\s*([\w\.]+)\s*\)\s*,\s*"
    r"(?:\"([^\"]*)\"|nameof\s*\(\s*([\w\.]+)\s*\))"
    r"\s*(?:,\s*new\s+(?:Type\s*)?\[\s*\]\s*\{([^}]*)\})?"
)
ANSI_RE = re.compile(r"\x1b\[[0-9;]*m")


def die(msg, code=2):
    print(msg, file=sys.stderr)
    sys.exit(code)


def rel(path, base):
    try:
        return Path(path).relative_to(base).as_posix()
    except ValueError:
        return Path(path).as_posix()


def iter_sources(src):
    for dirpath, dirnames, filenames in os.walk(src):
        dirnames[:] = sorted(d for d in dirnames if not d.startswith(".") and d not in ("bin", "obj"))
        for name in sorted(filenames):
            if name.endswith(".cs"):
                yield Path(dirpath) / name


def read_text(path):
    with open(path, "r", encoding="utf-8-sig", errors="replace") as fh:
        return fh.read()


def newest_source_mtime(src):
    """反编译树里最新的 .cs 修改时间（用于判断镜像索引是否过期）。"""
    newest = 0.0
    for path in iter_sources(src):
        try:
            newest = max(newest, path.stat().st_mtime)
        except OSError:
            continue
    return newest


def index_warning(src, mirror):
    """索引缺失/过期时返回提示，健康时返回 None。"""
    if not (mirror / ".codegraph").exists() or not (mirror / ".vanilla-source.json").exists():
        return "镜像索引尚未建立：先运行 python Tools/scripts/vanilla.py sync"
    try:
        synced = datetime.fromisoformat(json.loads((mirror / ".vanilla-source.json").read_text(encoding="utf-8"))["syncedAt"])
    except (OSError, ValueError, KeyError, TypeError):
        return "镜像指纹不可读：建议重跑 python Tools/scripts/vanilla.py sync"
    if newest_source_mtime(src) > synced.timestamp() + 1:
        return "镜像索引可能过期（源码比索引新）：运行 python Tools/scripts/vanilla.py sync"
    return None


def block_end(text, open_idx):
    """从 '{' 起找到配对 '}'，跳过字符串与注释。返回结束下标（不含）。"""
    depth = 0
    i = open_idx
    n = len(text)
    state = "code"
    while i < n:
        ch = text[i]
        if state == "code":
            if ch == '"':
                state = "str"
            elif ch == "'":
                state = "char"
            elif text.startswith("//", i):
                state = "line"
            elif text.startswith("/*", i):
                state = "block"
            elif ch == "{":
                depth += 1
            elif ch == "}":
                depth -= 1
                if depth == 0:
                    return i + 1
        elif state == "str":
            if ch == "\\":
                i += 1
            elif ch == '"':
                state = "code"
        elif state == "char":
            if ch == "\\":
                i += 1
            elif ch == "'":
                state = "code"
        elif state == "line":
            if ch == "\n":
                state = "code"
        elif state == "block":
            if text.startswith("*/", i):
                state = "code"
                i += 1
        i += 1
    return n


def line_of(text, pos):
    return text.count("\n", 0, pos) + 1


class Index:
    def __init__(self, src):
        self.src = Path(src)
        self.types = {}
        self.files = 0
        for path in iter_sources(self.src):
            self.files += 1
            try:
                text = read_text(path)
            except OSError:
                continue
            for m in CLASS_RE.finditer(text):
                self.types.setdefault(m.group(2), []).append((path, m.start(), m.group(1)))

    def type_locations(self, name):
        short = name.split(".")[-1]
        return self.types.get(short, [])

    def type_body(self, path, decl_pos):
        text = read_text(path)
        brace = text.find("{", decl_pos)
        if brace < 0:
            return text, text, 0
        end = block_end(text, brace)
        return text, text[brace:end], brace


def cmd_find(args):
    src = Path(args.src)
    pattern = re.compile(args.regex)
    shown = 0
    for path in iter_sources(src):
        try:
            text = read_text(path)
        except OSError:
            continue
        if args.type and not re.search(r"\b(?:class|struct|interface|enum)\s+" + re.escape(args.type) + r"\b", text):
            continue
        for no, line in enumerate(text.splitlines(), 1):
            if pattern.search(line):
                print(f"{rel(path, src)}:{no}: {line.strip()[:220]}")
                shown += 1
                if shown >= args.max:
                    print(f"... 达到 --max {args.max}，用 --max 放宽")
                    return 0
    if shown == 0:
        print("未命中。")
    return 0


def find_member(body, body_offset, text, member):
    pat = re.compile(
        r"(?m)^\s*(?:\[[^\]]*\]\s*)*(?:" + MODS + r"\s+)+[^;{}\n]*?\b" + re.escape(member) + r"\s*(?:[\(<;={])"
    )
    for m in pat.finditer(body):
        start = body_offset + m.start()
        brace = text.find("{", start)
        semi = text.find(";", start)
        arrow = text.find("=>", start)
        if arrow >= 0 and (semi < 0 or arrow < semi) and (brace < 0 or arrow < brace):
            end = text.find(";", arrow) + 1
        elif brace >= 0 and (semi < 0 or brace < semi):
            end = block_end(text, brace)
        else:
            end = semi + 1 if semi >= 0 else len(text)
        return start, end
    return None


def cmd_show(args):
    idx = Index(args.src)
    parts = args.symbol.split(".")
    type_name = parts[0] if len(parts) == 1 else ".".join(parts[:-1])
    member = None if len(parts) == 1 else parts[-1]
    locs = idx.type_locations(type_name)
    if not locs:
        die(f"反编译源码里找不到类型：{type_name}")
    printed = False
    for path, pos, kind in locs:
        text = read_text(path)
        start_line = line_of(text, pos)
        if member is None:
            brace = text.find("{", pos)
            end = block_end(text, brace) if brace >= 0 else len(text)
            body = text[brace:end]
            decl = text[pos:text.find("\n", pos)].strip()
            print(f"# {rel(path, idx.src)}:{start_line}  {kind} {type_name}")
            print(decl)
            members = []
            for m in DECL_RE.finditer(body):
                name = m.group(1)
                if name in ("get", "set", "if", "for", "while", "switch", "return", "new"):
                    continue
                sig_pos = brace + m.start()
                sig_line = text[sig_pos:text.find("\n", sig_pos)].strip()
                members.append((line_of(text, sig_pos), sig_line[:180]))
            print(f"# 成员 {len(members)} 个")
            for no, sig in members:
                print(f"  {no}: {sig}")
        else:
            brace0 = text.find("{", pos)
            body0 = text[brace0:block_end(text, brace0)] if brace0 >= 0 else text[pos:]
            found = find_member(body0, brace0 if brace0 >= 0 else pos, text, member)
            if not found:
                continue
            printed = True
            s, e = found
            print(f"# {rel(path, idx.src)}:{line_of(text, s)}  {type_name}.{member}")
            for no, line in enumerate(text[s:e].splitlines(), line_of(text, s)):
                print(f"{no:5d}: {line}")
    if member is not None and not printed:
        die(f"{type_name} 里找不到成员 {member}（可能是别的类型的方法，或用 show {type_name} 看成员表）。")
    if member is not None and getattr(args, "calls", False) and printed:
        print("")
        print(f"# 调用关系（codegraph 镜像索引）：{args.symbol}")
        for sub in ("callers", "callees"):
            print(f"# {sub}")
            codegraph([sub, args.symbol], Path(args.mirror), Path(args.src))
    return 0


def codegraph(args, mirror, src=None):
    exe = shutil.which("codegraph")
    if not exe:
        die("找不到 codegraph，可先安装或用 find/show 兜底。")
    if not (mirror / ".codegraph").exists():
        die("镜像索引尚未建立，先运行：python Tools/scripts/vanilla.py sync")
    if src is not None:
        warning = index_warning(Path(src), mirror)
        if warning:
            print("注意：" + warning, file=sys.stderr)
    proc = subprocess.run([exe] + args, cwd=str(mirror), capture_output=True, text=True, encoding="utf-8", errors="replace")
    out = ANSI_RE.sub("", (proc.stdout or "") + (proc.stderr or "")).strip()
    print(out)
    return 0 if proc.returncode == 0 else 1


def cmd_sync(args):
    src = Path(args.src)
    mirror = Path(args.mirror)
    if not src.exists():
        die(f"源码目录不存在：{src}")
    mirror.mkdir(parents=True, exist_ok=True)
    copied = 0
    removed = 0
    wanted = set()
    total = 0
    for path in iter_sources(src):
        total += 1
        dst = mirror / path.relative_to(src)
        wanted.add(dst)
        need = True
        try:
            st = dst.stat()
            if st.st_size == path.stat().st_size and st.st_mtime >= path.stat().st_mtime:
                need = False
        except OSError:
            pass
        if need:
            dst.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(path, dst)
            copied += 1
    for path in mirror.rglob("*.cs"):
        if path not in wanted:
            path.unlink()
            removed += 1
    fingerprint = {
        "source": str(src),
        "files": total,
        "syncedAt": datetime.now(timezone.utc).isoformat(timespec="seconds"),
    }
    (mirror / ".vanilla-source.json").write_text(json.dumps(fingerprint, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"镜像 {total} 个 .cs → {rel(mirror, REPO)}（复制 {copied}，删除 {removed}）")
    if total == 0:
        die("源码目录里没有 .cs，检查 --src。")
    exe = shutil.which("codegraph")
    if not exe:
        print("提示：未找到 codegraph，callers/callees/impact 不可用；find/show/check 仍可用。")
        return 0
    if (mirror / ".codegraph").exists():
        r = subprocess.run([exe, "sync", "."], cwd=str(mirror), capture_output=True, text=True, encoding="utf-8", errors="replace")
    else:
        r = subprocess.run([exe, "init", "-f", "."], cwd=str(mirror), capture_output=True, text=True, encoding="utf-8", errors="replace")
    tail = ANSI_RE.sub("", (r.stdout or "") + (r.stderr or "")).strip().splitlines()
    print("\n".join(tail[-6:]))
    if r.returncode != 0:
        die("codegraph 索引失败，见上面的输出。", 1)
    return 0


def cmd_status(args):
    src = Path(args.src)
    mirror = Path(args.mirror)
    print(f"源码目录：{src}（存在={src.exists()}）")
    if src.exists():
        print(f"源码文件：{sum(1 for _ in iter_sources(src))} 个 .cs")
    print(f"镜像目录：{mirror}（存在={mirror.exists()}）")
    if (mirror / ".vanilla-source.json").exists():
        print("镜像指纹：" + (mirror / ".vanilla-source.json").read_text(encoding="utf-8").replace("\n", " "))
    if (mirror / ".codegraph").exists():
        codegraph(["status", "."], mirror)
    else:
        print("codegraph 索引：未建立（运行 sync）")
    return 0


def parse_types(body, text, body_offset):
    """返回 {成员名: [(行号, 签名, 参数个数)]}，只收声明行。"""
    out = {}
    for m in DECL_RE.finditer(body):
        name = m.group(1)
        if name in ("get", "set", "if", "for", "while", "switch", "return", "new"):
            continue
        pos = body_offset + m.start()
        line_end = text.find("\n", pos)
        line = text[pos:line_end].strip()
        arity = None
        paren = line.find("(")
        if paren >= 0:
            depth = 0
            close = -1
            for i in range(paren, len(line)):
                if line[i] == "(":
                    depth += 1
                elif line[i] == ")":
                    depth -= 1
                    if depth == 0:
                        close = i
                        break
            if close > 0:
                inner = line[paren + 1:close]
                arity = 0 if not inner.strip() else split_top(inner).__len__()
        out.setdefault(name, []).append((line_of(text, pos), line, arity))
    for m in FIELD_RE.finditer(body):
        name = m.group(1)
        if name in ("get", "set", "if", "for", "while", "switch", "return", "new", "var"):
            continue
        if name in out:
            continue
        pos = body_offset + m.start()
        line = text[pos:text.find("\n", pos)].strip()
        out.setdefault(name, []).append((line_of(text, pos), line, None))
    return out


def split_top(text):
    parts, depth, cur = [], 0, []
    for ch in text:
        if ch in "(<[":
            depth += 1
        elif ch in ")>]":
            depth -= 1
        if ch == "," and depth == 0:
            parts.append("".join(cur))
            cur = []
        else:
            cur.append(ch)
    if "".join(cur).strip():
        parts.append("".join(cur))
    return parts


def cmd_check(args):
    if not Path(args.src).exists():
        if args.soft:
            print("反编译源码目录不存在，跳过契约校验。")
            return 0
        die(f"反编译源码目录不存在：{args.src}")
    idx = Index(args.src)
    code_dir = REPO / "Code"
    violations = []
    total = 0
    literal = 0
    for path in sorted(code_dir.rglob("*.cs")):
        text = read_text(path)
        for m in AT_RE.finditer(text):
            total += 1
            kind = m.group(1) or "Method"
            type_name = m.group(2).split(".")[-1]
            name = m.group(3) if m.group(3) is not None else m.group(4).split(".")[-1]
            if m.group(3) is not None:
                literal += 1
            line_no = line_of(text, m.start())
            locs = idx.type_locations(type_name)
            if not locs:
                violations.append(f"{rel(path, REPO)}:{line_no} 类型 {type_name} 不存在于反编译源码（{kind} {name}）")
                continue
            found = False
            arity_ok = True
            for fpath, decl_pos, _kind in locs:
                ftxt = read_text(fpath)
                brace = ftxt.find("{", decl_pos)
                end = block_end(ftxt, brace) if brace >= 0 else len(ftxt)
                members = parse_types(ftxt[brace:end], ftxt, brace)
                if name not in members:
                    continue
                found = True
                if m.group(5) is not None:
                    want = split_top(m.group(5).replace("typeof", "").replace("new[]", "").replace(" ", "").replace("Type[]", ""))
                    want_count = len([w for w in want if w.startswith("typeof") or w])
                    arities = [a for _no, _sig, a in members[name] if a is not None]
                    if arities and want_count not in arities:
                        arity_ok = False
                        violations.append(
                            f"{rel(path, REPO)}:{line_no} {type_name}.{name} 参数个数不匹配：调用处 {want_count}，源码 {sorted(set(arities))}"
                        )
            if not found:
                violations.append(f"{rel(path, REPO)}:{line_no} {type_name}.{name} 在反编译源码里找不到声明（{kind}，可能是改名/删除）")
            elif not arity_ok:
                pass
    print(f"AccessTools 引用 {total} 处（其中字面量名称 {literal} 处，其余为 nameof）。")
    if violations:
        print(f"发现 {len(violations)} 处不一致：")
        for v in violations:
            print("  [MISS] " + v)
        return 1
    print("全部与反编译源码一致。")
    return 0


def main():
    ap = argparse.ArgumentParser(description="反编译源码查询工具")
    ap.add_argument("--src", default=DEFAULT_SRC, help="反编译源码根目录")
    ap.add_argument("--mirror", default=str(MIRROR), help="codegraph 索引镜像目录")
    sub = ap.add_subparsers(dest="cmd", required=True)

    p = sub.add_parser("find", help="按正则搜源码行")
    p.add_argument("regex")
    p.add_argument("--type", help="只搜包含该类型声明的文件")
    p.add_argument("--max", type=int, default=50)
    p.set_defaults(func=cmd_find)

    p = sub.add_parser("show", help="打印类型成员表或成员实现")
    p.add_argument("symbol", help="Type 或 Type.Member")
    p.add_argument("--calls", action="store_true", help="追加 codegraph 的 callers/callees")
    p.set_defaults(func=cmd_show)

    p = sub.add_parser("sync", help="镜像源码并更新 codegraph 索引")
    p.set_defaults(func=cmd_sync)

    p = sub.add_parser("status", help="查看源码/镜像/索引状态")
    p.set_defaults(func=cmd_status)

    p = sub.add_parser("check", help="校验 Code/ 内 AccessTools 引用")
    p.add_argument("--soft", action="store_true", help="源码目录不存在时跳过而不是报错")
    p.set_defaults(func=cmd_check)

    for name, help_text in (("callers", "谁调用了它"), ("callees", "它调用了谁"), ("impact", "改它影响谁")):
        p = sub.add_parser(name, help=help_text)
        p.add_argument("symbol")
        p.set_defaults(func=lambda a, n=name: codegraph([n, a.symbol], Path(a.mirror), Path(a.src)))

    args = ap.parse_args()
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main())
