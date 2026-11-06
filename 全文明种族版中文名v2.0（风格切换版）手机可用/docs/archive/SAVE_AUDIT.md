# 存档继承审计

> **[已归档 2026-11-06]** 本文件不再维护，仅作历史记录。现行规则见 `docs/PATRIARCHAL_CONSTITUTION.md`，当前状态见 `docs/HANDOVER.md`，实现主线见 `docs/WorldBox「一米_中文名」宗法  继承内核重写方案.md`。

只读审计一张 WorldBox 存档的继位流水与谱系，判断哪些继位可能违反《宗法宪法》。
数据来自存档目录里的两个文件：`cn_lineage_ledger.json`（模组账本，v3/v4）与
`map_stats.s3db`（游戏事件史）。不写存档、不改游戏状态。

## 用法

```powershell
python Tools/scripts/audit-save.py                 # 自动取 saves 下账本最新的一张
python Tools/scripts/audit-save.py save10          # 指定存档目录名
python Tools/scripts/audit-save.py save10 --kingdom 影狼部落  # 追加该国完整时间线
python Tools/scripts/audit-save.py save10 --out docs/audit/save10_audit.md
python Tools/scripts/audit-save.py save10 --json audit.json
python Tools/scripts/audit-save.py save10 --strict  # 有硬性违宪时退出码 1
```

依赖 Python 3.8+ 标准库（`json`、`sqlite3`、`pathlib`），无需第三方包。

## 它做什么

1. 读账本：每个王国的 `records[]` 是一条继位记录（前任、继任者、年份、同族、关系、LCA）。
2. 读事件史：`WorldLogMessage` 的 `king_dead` / `king_killed` / `king_left` / `king_fled_capital` 给出前任死因。
3. 对每条继位重算谱系关系（父系只沿 father、母系只沿 mother、平权双亲；断链返回 Unknown）。
4. 按「正常死亡才检查宗法排序」分类，输出违宪、法线待核、疑点、未匹配死因。

死因匹配优先「王国名 + 前任人名」精确匹配，其次只按人名，最后才退回「王国 + 年份 ±5」。
原因是账本年份与事件时间戳会差 1–3 年，不能只按年份对齐。

## 分类口径

| 分类 | 含义 |
|---|---|
| 女性开国 | 王国首任为女性。宪法禁止女性成为新王国太祖，属硬性违宪 |
| 同族无血缘 | `sameClan=true` 但全谱系无共同祖先，属硬性违宪 |
| 同族但法线不通 | 有共同祖先，但按继承法度单线证明不通。可能来自收族/族属口径，不直接判违宪 |
| 女性以男系法度继位 | 正常死亡后由女性承接，但继任者 context 是男系；应核对是否无男性继承人、是否只记为 Provisional |
| 越过在世直系 | 正常死亡时仍有在世直系后代却选了非直系；账本不记录当时是否同国/合格，只作疑点 |
| 被弑 / 出逃 / 弃城 | 紧急继位，不按正常排序定罪，只计入统计 |

「法线待核」存在的原因是：账本 `sameClan` 按实际族属判定，而严格父系单线只看父亲链；
收族、母系婚姻、女性前任都会让两者不一致。要判定违宪，还需要按该王朝的法统太祖复核。

## 当前基线（save10，2026-11-04 22:57，账本 v4）

- 45 王国、186 条记录、141 次继位
- 正常死亡 42、被弑 95、出逃/离位 4、原因不明 0
- 女性开国 12（硬性）、同族无血缘 2（硬性）、同族但法线不通 10、继位者缺 context 35
- 完整报告：`docs/audit/save10_audit.md`

## 限制

- 账本只记录继位结果，不记录候选人池、当时是否同国、是否 `fitToRule`，所以「越过在世直系」只能提示人工复核。
- 女性前任之后的继位，严格应按其法统太祖而不是前任本人作证明根；当前仍以前任为根，故可能误报，已降级到「法线待核」。
- 账本 v4 起才有 `contexts`；旧档缺 context 时按默认男系/父系解释，相关判断会偏保守。
- 女性开国来自世界开局路径，`KingdomFoundingPatch` 目前不拦世界首文明；Task 7 实现前该违宪会持续出现。
