# save19 存档审计（2026-11-08）

## 一、测了什么

| 项 | 值 |
|---|---|
| 存档 | `C:\Users\lz\AppData\LocalLow\mkarpenko\WorldBox\saves\save19` |
| 保存时间 | 2026-11-08 18:59:03 |
| 世界年 | 254 |
| 账本版本 | v10（谱系节点 4243，contexts 2641） |
| 本次启动日志 | `Player.log`，18:48 启动，模组「中文名宗法制」加载成功 |
| 流程 | 日志检查 → `audit-save` / `audit-anomalies` / `audit-world` → `dump-chronicle-text` |
| 只读 | 未改游戏文件，未改存档 |

产物：`docs/audit/save19_audit.md`、`save19_audit.json`、`save19_anomalies.md`、`save19_world.md`、`_tmp/text_audit/文本审查_第254年.txt`。

## 二、日志原文与统计

钩子全部挂上，汇总行无失败数：

```
[CN_Chronicle] 事件源头钩子已挂接：灾异/宣战/同盟/城陷/营建
[CN_Lineage] 已挂接 ScrollWindow.clickShow，用于注入往昔之国页签
[CN_Chronicle] 君主死亡源头钩子已挂接：Kingdom.logKingDead
[CN_Lineage] 国家终结钩子已挂接：KingdomManager.removeObject
[CN_Lineage] 战事采集已挂接：wonWar / lostWar / madePeace
[CN_Lineage] 传承采集已挂接：setKing / 销毁前快照 / 存档生命周期 / 世界就绪
[CN_Chronicle] 播报接管已挂接：add / getFormatedText
```

内核决定样例：

```
[CN_Lineage] 继承内核：举国择贤改朝：岑凌霄 即位（高车国），档位=Sage，原因=SAGE_REFORM
[CN_Lineage] 群雄逐鹿命中（金王朝）：roll=0.202，自立 2/5 城，旧国只余首都，下一轮按领主改朝或空位收尾。
[CN_Lineage] 继承内核：血亲继位：祁阑夜 即位（匈奴国），档位=OtherChild，原因=HEIR
```

| 日志项 | 次数 |
|---|---|
| 继承内核：血亲继位 | 33 |
| 继承内核：举国择贤改朝 | 27 |
| 继承内核：领主改朝 | 15 |
| 群雄逐鹿命中 | 4 |
| `error CS` | 0 |
| `No parameter found` / `MethodAccessException` | 0 |
| `死亡冻结未命中账本` / `死亡播报退回朴素句` | 0 |

内核三类决定 33 + 27 + 15 = **75**，与账本继位次数 75 完全对齐。
`error CS0234` 只出现在 2026-10-20 至 11-05 的历史 error 日志，本次 `Player.log` 为 0，与本次运行无关。

## 三、审计数字

| 项 | 数值 |
|---|---|
| 王国 / 城市 / 氏族 / 家族 | 2 / 10 / 141 / 181 |
| 人口 | 855（人类 849、angle 4、boat_fishing 2） |
| 账本王国 | 17（现存 2，已亡 15） |
| 继位记录 / 继位次数 | 92 / 75 |
| 死因分布 | 正常 19、被弑 49、出逃离位 7、不明 0 |
| **硬性违宪 / 疑点** | **0 / 0** |
| 法线待核 | 1（匈奴国 73 年 赵无痕 → 赵黎捷） |
| 继位者缺 context | 20 |
| **女性继位** | **0** |
| **氏族超限** | **0 / 141** |
| 分宗 | 15 / 141（11%），同姓多支 33 姓，最深 12 代 |
| 前后代无关系 | 34（改朝/紧急继位；跨种族 0） |
| 名字空中间段「··」 | 0 |
| 引用悬空（氏族 / 王国） | 0 / 0 |
| 世界完整性 issues | 1（宗主缺失或已亡 21 / 141） |
| 文本审查 | 3473 行，可疑模式：无 |

## 四、判读

**通过**

- 继位合法性：硬性违宪 0、疑点 0；事件史与账本全部对齐，无未匹配死因。
- 女性继位 0（Q41）、氏族超限 0（N22）、名字空中间段 0（N21）——三项旧缺陷的修复在实机存档上生效。
- 死亡链路：源头冻结、定谥、文言播报全程无回退告警。
- Harmony：无参数越界、无访问级别异常，钩子汇总无失败数。
- 国家史文本：可疑模式无，国史八节与本纪逐年叙述正常。

**设计内现象，不是缺陷**

- 宗主缺失 21 / 141：日志里对应大量 `无合法宗子：…，原因=NO_CHIEF_NO_ACTING / ACTING_CHIEF；交原版尊长摄理，不写成合法宗子`。P4 的摄理机制按设计不写合法宗子，审计脚本把「无宗主」列为 issue，属口径差异。
- 前后代无关系 34：对应 27 次举国择贤改朝 + 15 次领主改朝，跨种族 0。内核接管后血亲为空走改朝，符合宪法 11.9。
- 群雄逐鹿 4 次里有 2 次「自立 0/1 城」：单城国家掷中时非首都城为 0，日志按「旧国只余首都，下一轮按领主改朝或空位收尾」处理，符合 11.11。
- 法线待核 1、继位者缺 context 20：账本限制，前者需按法统太祖复核，后者是旧档缺 context 按保守解释。

**未通过**

- 无。

**未测**

- 页签注入后的 UI 交互（滚动、切页、触屏 tip、窄屏布局）不在存档审计范围，仍待实机逐项勾选 `CHECKLIST_INGAME.md`。

## 五、本轮修的审计工具（不是游戏代码）

| 文件 | 问题 | 修法 |
|---|---|---|
| `Tools/scripts/audit-anomalies.py` | 零超限氏族时 `over[0]` 越界，`IndexError` 导致报告生成失败 | 按 `over` 是否非空分支生成摘要 |
| `Tools/scripts/audit-world.py` | 结论段硬编码「四个主种全部在场 / 五国并存 / 账本 20 个王国」 | 改为按本次数据动态生成 |

两处均已重跑，`py_compile` 通过。

## 六、剩余风险

1. **本地化键缺失**：本次启动的 `error_2026_11_08_18_48_09.log` 有 4 条 `LocalizedTextManager: missing text`，其中 3 条确定来自本模组：`旧朝告终，由异姓承统，改朝换代。`、`以先君之长子承统。`、`两位君主同出孟维苑：…`。根因是 `UiRowTip.Show()` 把中文叙述直接塞进 `TooltipData.tip_name / tip_description`，原版 `TooltipLibrary` 对这两个字段调 `LocalizedTextManager.getText()`，把它们当本地化键查。后果是悬停时刷 error 日志；显示是否受影响需实机确认。另 1 条 `??????` 来源未定，历史日志里同名条目 120 次，混有其他模组。
2. **氏族提案密度**：日志里「五服别族未分宗：没有满五服的合法男性旁支」「无合法宗子」占多数行，属年度调度的正常输出，但日志量大，长时间挂机会持续刷屏。
3. **UI 字号**：往昔之国页字号相对原版偏大，本轮未改。已另建任务卡。

## 七、复现命令

```bash
python Tools/scripts/audit-save.py save19 --out docs/audit/save19_audit.md --json docs/audit/save19_audit.json
python Tools/scripts/audit-anomalies.py save19 --out docs/audit/save19_anomalies.md
python Tools/scripts/audit-world.py save19 --out docs/audit/save19_world.md
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/dump-chronicle-text.ps1 -SaveFolder "C:\Users\lz\AppData\LocalLow\mkarpenko\WorldBox\saves\save19" -Year 254
```
