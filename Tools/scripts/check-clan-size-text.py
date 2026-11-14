#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""氏族规模：数值与文案必须同源。

阈值只在 Code/Constants/LineageRules.cs 的 CLAN_SIZE_* 里维护；本脚本把它们读出来，
再核对玩家可见文案里的中文数字是否一致，防止下次只改数值、忘了改文案
（2026-11-13：数值从 24/48/96 提到 48/96/192，Locales 与介绍页仍写旧值）。

退出码 0 = 全部一致；1 = 有不一致（run-checks 记为失败）。
只读文件，不改任何东西。
"""

import io
import json
import os
import re
import sys

DIGITS = "零一二三四五六七八九"

SIZE_KEYS = {
    "CLAN_SIZE_SMALL": "cn_lineage_best_five_info",
    "CLAN_SIZE_MEDIUM": "cn_lineage_divine_dozen_info",
    "CLAN_SIZE_LARGE": "cn_lineage_we_are_legion_info",
}

# 规模档只回答「多少人触发分家」，不得占用宗法身份词（小宗/大宗/强宗）。
NAME_KEYS = {
    "cn_lineage_best_five": "小族",
    "cn_lineage_divine_dozen": "大族",
    "cn_lineage_we_are_legion": "巨族",
}

# 已经废止的说法：软水位不再是入族门槛，直系也不占「免额」。
OBSOLETE_PHRASES = ["族长子女不占", "族满旁支不入"]


def chinese_number(value):
    if value < 0 or value > 999:
        return str(value)
    if value < 10:
        return DIGITS[value]
    if value < 20:
        rest = DIGITS[value % 10] if value % 10 else ""
        return "十" + rest
    if value < 100:
        tens, ones = divmod(value, 10)
        return DIGITS[tens] + "十" + (DIGITS[ones] if ones else "")
    hundreds, rest = divmod(value, 100)
    head = DIGITS[hundreds] + "百"
    if rest == 0:
        return head
    if rest < 10:
        return head + "零" + DIGITS[rest]
    return head + chinese_number(rest)


def read_text(path):
    with io.open(path, "r", encoding="utf-8") as handle:
        return handle.read()


def parse_sizes(root):
    source = read_text(os.path.join(root, "Code", "Constants", "LineageRules.cs"))
    sizes = {}
    for key in SIZE_KEYS:
        match = re.search(key + r"\s*=\s*(\d+)", source)
        if not match:
            raise RuntimeError("LineageRules.cs 里找不到 " + key)
        sizes[key] = int(match.group(1))
    return sizes


def check_locale(root, rel_path, sizes, problems):
    path = os.path.join(root, rel_path)
    if not os.path.exists(path):
        problems.append("%s 不存在" % rel_path)
        return
    data = json.loads(read_text(path))
    for key, locale_key in SIZE_KEYS.items():
        text = data.get(locale_key)
        expected = chinese_number(sizes[key])
        if text is None:
            problems.append("%s 缺少 %s" % (rel_path, locale_key))
            continue
        if expected not in text:
            problems.append("%s 的 %s 写「%s」，但 %s = %d（应含「%s」）"
                            % (rel_path, locale_key, text, key, sizes[key], expected))

    # 特质显示名与数值分开维护：改回「小宗/大宗/强宗」会让 tier=2 小宗同时显示「大宗」。
    for key, expected in NAME_KEYS.items():
        actual = data.get(key)
        if actual != expected:
            problems.append("%s 的 %s 是「%s」，应为「%s」"
                            % (rel_path, key, actual, expected))


def check_contains(root, rel_path, tokens, problems):
    path = os.path.join(root, rel_path)
    if not os.path.exists(path):
        problems.append("%s 不存在" % rel_path)
        return
    text = read_text(path)
    for token in tokens:
        if token not in text:
            problems.append("%s 应包含「%s」" % (rel_path, token))


def check_absent(root, rel_path, tokens, problems):
    path = os.path.join(root, rel_path)
    if not os.path.exists(path):
        problems.append("%s 不存在" % rel_path)
        return
    text = read_text(path)
    for token in tokens:
        if token in text:
            problems.append("%s 仍含已废止/旧值「%s」" % (rel_path, token))


def main():
    root = sys.argv[1] if len(sys.argv) > 1 else os.path.dirname(
        os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    root = os.path.abspath(root)
    problems = []

    sizes = parse_sizes(root)
    expected = {key: chinese_number(value) for key, value in sizes.items()}

    check_locale(root, "Locales/ch.json", sizes, problems)
    check_locale(root, "Locales/cz.json", sizes, problems)

    triple = "%d / %d / %d" % (sizes["CLAN_SIZE_SMALL"], sizes["CLAN_SIZE_MEDIUM"],
                               sizes["CLAN_SIZE_LARGE"])
    triple_plain = "%d、%d、%d" % (sizes["CLAN_SIZE_SMALL"], sizes["CLAN_SIZE_MEDIUM"],
                                   sizes["CLAN_SIZE_LARGE"])
    hard = [sizes["CLAN_SIZE_SMALL"] * 3 // 2, sizes["CLAN_SIZE_MEDIUM"] * 3 // 2,
            sizes["CLAN_SIZE_LARGE"] * 3 // 2]
    hard_triple = "%d / %d / %d" % (hard[0], hard[1], hard[2])
    hard_plain = "%s、%s、%s" % (chinese_number(hard[0]), chinese_number(hard[1]),
                                 chinese_number(hard[2]))

    check_contains(root, "docs/PATRIARCHAL_CONSTITUTION.md", [triple, hard_triple], problems)
    # 验收单按轮归档、归档即冻结（T-20261114-010：§0–§68 移入 docs/audit/ingame/）。
    # 历史轮次不该被拿去对现值——数值一改，冻结的归档必然假红。
    # 现值只由「必须保持最新」的文档与玩家可见文案负责；当前验收单只需不含旧值。
    check_absent(root, "docs/CHECKLIST_INGAME.md",
                 ["24 / 48 / 96", "36 / 72 / 144"], problems)
    check_contains(root, "介绍/index.html",
                   ["%d · %d · %d" % (sizes["CLAN_SIZE_SMALL"], sizes["CLAN_SIZE_MEDIUM"],
                                      sizes["CLAN_SIZE_LARGE"]), hard_plain], problems)
    check_contains(root, "模组简介.txt", [triple_plain], problems)

    check_absent(root, "介绍/index.html",
                 ["24 · 48 · 96", "二十四人", "24、48、96", "36 / 72 / 144",
                  "三十六、七十二、一百四十四"] + OBSOLETE_PHRASES, problems)
    check_absent(root, "模组简介.txt",
                 ["24、48、96", "二十四人", "36、72、144"] + OBSOLETE_PHRASES, problems)

    if problems:
        print("clan-size-text: FAILED")
        for item in problems:
            print("  - " + item)
        return 1

    print("clan-size-text: OK (%d / %d / %d)" % (sizes["CLAN_SIZE_SMALL"],
                                                 sizes["CLAN_SIZE_MEDIUM"],
                                                 sizes["CLAN_SIZE_LARGE"]))
    return 0


if __name__ == "__main__":
    sys.exit(main())
