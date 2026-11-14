# save15 存档审查（2026-11-10）

审查结论：**账本与宗法数据自洽，未发现硬性违宪；发现 2 项未修缺陷（本地化键缺失、审计脚本硬编码污染）与 1 处文档口径过时。** 本轮按用户裁定只报告，未改任何代码、文档与存档。

## 一、测了什么

| 项 | 值 |
|---|---|
| 存档 | `C:\Users\lz\AppData\LocalLow\mkarpenko\WorldBox\saves\save15` |
| 保存时间 | 2026-11-10 15:01:10 |
| 世界年 | 318 |
| 账本版本 | **v13**（`LineageLedger.FILE_VERSION = 13`，D120 之后） |
| 本次启动日志 | `Player.log`（3832 行），`logs/error_2026_11_10_14_31_54.log` |
| 流程 | 日志检查 → `ledger-sim --audit-save` → 三支 Python 审计 → `--dump-text` → 交叉对账 |
| 只读 | 未改游戏文件、未改存档、未改 `Code/` |

产物：`docs/audit/save15_audit.md`、`save15_audit.json`、`save15_anomalies.md`、`save15_world.md`、`_tmp/audit_save/save15_audit.md/.json`、`_tmp/text_audit/文本审查_第318年.txt`。

存档目录内无 `中文名导出/`，本轮不涉导出产物验收。`familytree_records.json`（14.7 MB）不在既定审计面，未纳入判定。

## 二、日志原文与统计

模组加载与钩子：

```
010: Load Resources From Mod 中文名宗法制      = 0.0001
[NML]: [中文名宗法制]: OnLoad
[NML]: [中文名宗法制]: Loaded
021: Init Mod 中文名宗法制                     = 0.0001
030: Post-Init Mod 中文名宗法制                = 0.0000

[CN_Chronicle] 事件源头钩子已挂接：灾异/宣战/同盟/城陷/营建
[CN_Lineage] 已挂接 ScrollWindow.clickShow，用于注入往昔之国页签
[CN_Chronicle] 死亡取证已挂接：Actor.die / Kingdom.logKingDead
[CN_Lineage] 国家终结钩子已挂接：KingdomManager.removeObject
[CN_Lineage] 战事采集已挂接：removeFromWar / endWar / joinAttackers / joinDefenders
[CN_Lineage] 已挂接 StatsWindow.OnEnable，用于注入王国传承页签
[CN_Lineage] 传承采集已挂接：setKing / removeKing / 国除 / 销毁前快照 / 存档生命周期 / 世界就绪
[CN_Chronicle] 播报接管已挂接：add / getFormatedText
```

群雄逐鹿日志为 D119 之后的键值格式，说明运行的是最新代码：

```
[CN_Lineage] schism kingdom=35 roll=0.421 self=4/4 rebellion=2 (old kingdom keeps capital; next round by lords or pending)
[CN_Lineage] schism kingdom=6 roll=0.175 self=0/1 rebellion=0 (old kingdom keeps capital; next round by lords or pending)
```

| 日志项 | 次数 |
|---|---|
| 继承内核：血亲继位 | 81 |
| 继承内核：举国择贤改朝 | 38 |
| 继承内核：领主改朝 | 10 |
| `[CN_Lineage] schism kingdom=` | 11（其中举兵 rebellion>0 共 6 次，self=0 共 5 次） |
| `error CS` | **0** |
| `No parameter found` / `MethodAccessException` | **0 / 0** |
| `死亡冻结未命中账本` | **0** |
| `死亡播报退回朴素句` | 5 |
| `无合法宗子：` / `五服别族未分宗：` | 720 / 1332 |
| `[CN_Lineage]` / `[CN_Chronicle]` 总行 | 2272 / 11 |

三类内核决定 81 + 38 + 10 = **129**，与 `audit-save.py` 报出的继位次数 129 完全一致；账本 170 条王任记录减去 41 条开国记录也等于 129。

5 条死亡播报回退：

```
[CN_Chronicle] 死亡播报退回朴素句：asset=king_killed kingdom=11 unit=-1 year=79   （4 条）
[CN_Chronicle] 死亡播报退回朴素句：asset=king_killed kingdom=13 unit=-1 year=71   （1 条）
```

## 三、审计数字

| 项 | 数值 |
|---|---|
| 账本内部自洽（`--audit-save`） | **通过：0 错误 / 36 警告**，退出码 0 |
| 36 条警告类型 | 全部 `COUNTRY_ENDED_INFO`（国除提示，请核对 map 侧已移除） |
| 硬性违宪 / 疑点 / 法线待核 / 原因未匹配 | **0 / 0 / 0 / 0** |
| 女性继位 / 跨种族继位 | **0 / 0** |
| 死因分布 | 正常 38、被弑 87、出逃离位 4、不明 0 |
| 继位记录 / 继位次数 | 170 / 129 |
| 前后代无关系 | 47（跨种族 0） |
| 继位者缺 context | 27 |
| 氏族超限 | 1 / 415（孟理氏 25/24，+1） |
| 宗主缺失或已亡 | 115 / 415 |
| 王国 / 城市 / 人口 / 氏族 / 家族 | 5 / 22 / 2592 / 415 / 690 |
| 分宗 / 同姓多支 / 最深代 | 90（22%） / 76 姓 / 17 代 |
| 账本八表 | nodes 17043、contexts 14981、kingdoms 41、clanEvents 800、countries 41、countryEvents 469、wars 45 |
| 朝表 | 89 朝，`DynastyFall` 48 = `DynastyChanged` 48 |
| 文本审查 | 275565 字节 / 41 国本纪，**可疑模式：无** |

**交叉对账（三份报告与 map.meta 一致）**

- `kingdomsCreated = 41` = 账本 `countries 41`；其中已亡 36、现存 5，正好对应 36 条国除警告，地图侧确实已移除。
- `warsStarted = 45` = 账本 `wars 45`，且 45 场全部 `ended`，与 `peacesMade = 45` 一致。
- 城市 22、人口 2592、氏族 415 在 `map.meta`、`audit-world.py`、`audit-anomalies.py` 三处一致。
- 世界年 318，账本王任记录止于 305 年：末 13 年无继位，非数据缺失。

**D120 落盘证据**

- `birthEvidenceVersion = 1` 的节点 14981 个，与 `contexts` 数一致；`= 0` 的 2062 个为无 context 的初始人口，按哨兵保留。
- 王任记录含 D120 全套字段：`dynastyIndex / dynastySource / reignEndYear / endKind / endSnapshotFinalized / endSource / deathActorId / deathCity / deathCause / deathNarrative / posthumousFinalized / warIds` 等；`deathNarrative` 164/170 有值。
- 45 条 `wars` 全带双方主国、发动者、参战者、伤亡与胜负字段。

## 四、判读

### 通过

- 账本 v13 内部自洽：朝表 index 连续、朝界年份衔接、国号派生、事件年份不回退、继位流水 seq 连续、战争起止与胜负合法，全部 0 错误。
- 继承合法性：硬性违宪 0、疑点 0、跨种族 0、女性继位 0；事件史与账本全部对齐，无未匹配死因。
- Harmony 与编译：本次启动无 `error CS`、无参数编号越界、无访问级别异常，8 条钩子全部挂接，模组加载成功。
- 死亡链路：源头冻结未命中 0；D107/D100 的 `ChronicleDeath.Record` 路径在本次运行生效。
- 国家史文本：可疑模式无，41 国本纪的卷首/纪年/附卷世系与死亡定式可通读。
- 账本与地图的数字对账全部一致（见第三节）。

### 设计内现象，不是缺陷

- **36 条国除警告**：审计器只验账本内部，无法判断 map 侧是否移除，故一律提示。`audit-world.py` 已证实 36 国确实不在世界，属口径差。
- **5 条死亡播报退回朴素句**：均为 `unit=-1` 的读档回放老消息（year 79 / 71，远早于当前 318 年）。`Code/Debug/ChronicleFeed.cs` 第 325–326 行注明：无 `unit_id` 时按「王国 + 死亡年」找唯一一任，零命中或多命中一律退回朴素句。查账本：kingdom 11 / 79 年命中 3 任（冯非乾、夜拈花、崔贤非），kingdom 13 / 71 年命中 3 任（江基、江学乐、鲍峰），均属**多命中**降级。三任各自都有 `deathNarrative`，是定位规则而非数据缺失。
- **Player.log 第 251 / 282 / 283 行的 `FeatureLoadException`、`UnrecognizableResourceFileException`、`UnsupportedFileTypeException`**：这三行夹在 `[NeoModLoader] <类型名>` 的逐行类型清单里（240–300 行全是类型名），是类型名不是异常实例。
- **宗主缺失 115 / 415**：日志对应 720 条 `无合法宗子：…原因=NO_CHIEF_NO_ACTING / ACTING_CHIEF`，摄理按设计不写合法宗子，审计脚本把「无宗主」记为 issue，属口径差（save19 同理，当时为 21 / 141）。
- **孟理氏 25/24（+1）**：`Code/Patches/ActorAgeNamePatch.cs:84` 的 `if (chief_child || !clan.isFull())` 对宗子子女放行；`audit-anomalies.py:230-233` 按 `saved_traits` 硬上限 24 判定，未考虑该放行。+1 很可能是放行所致，需按成员名单逐一复核才能定论，本轮不判缺陷。
- **前后代无关系 47 次**：改朝与紧急继位，跨种族 0，符合宪法 11.9 的内核接管路径。
- **继位者缺 context 27**：账本限制，按保守解释处理，未据此定罪。

### 未通过（只登记，未修）

1. **本地化键缺失 10 条（P1，真缺陷，未修且扩散）**
   `logs/error_2026_11_10_14_31_54.log` 有 10 条 `LocalizedTextManager: missing text`，其中 9 条确定来自本模组：
   `开国君主，无先君可承。`、`以先君之次子承统。`、`以先君之长子承统。`、`两位君主同出水云江：…`、`与先君无共同祖先，承继出于宗法之外。`、`以先君之兄承统。`、`旧朝告终，由异姓承统，改朝换代。`、`两位君主同出水美：…`、`独立大窗 · 全目录`；另 1 条 `??????` 来源未定。
   根因未变：`Code/UI/Kit/UiRowTip.cs:57-61` 把中文 `title / description` 直接写进 `TooltipData.tip_name / tip_description`，原版 `TooltipLibrary` 把这两个字段当本地化键查。save19 审查已报同源 4 条，本轮增至 9 条，其中 `独立大窗 · 全目录` 是 D122 往昔之国宽窗新引入的。后果是悬停刷 error 日志；显示是否受影响仍需实机确认。

2. **`audit-anomalies.py` 硬编码别的存档结论（P1，工具缺陷，未修）**
   `Tools/scripts/audit-anomalies.py:467-470` 无条件写入「绿蔓共和国 104 年…」「越王国 431 年起…精灵 758 / 矮人 683 / 人类 20」；`:471-473` 的条件分支也带同一组硬编码数字。save15 只有 318 年、主要种族仅人类、国家表里根本没有越王国或绿蔓共和国，这些段落是历史存档残留，**不属本档事实**。同文件 `:382-387` 把所有氏族超限一律归因「N22 旧档不回溯」，同样是固定措辞，与新档口径不符。
   读 `docs/audit/save15_anomalies.md` 时须跳过第四节末尾两行与结论速览中的对应句子。save19 审查当时修过 `audit-world.py` 的同类硬编码，`audit-anomalies.py` 漏改。

3. **`docs/TOOLS.md` §3.1 口径过时（P2，文档缺陷，未修）**
   文中写审计器「只认 v12：`version != 12` 直接报 `SCHEMA_VERSION`」；源码 `Tools/ledger-sim/AuditSave.cs:157` 实际用 `LineageLedger.FILE_VERSION`（当前 13）动态判定，v13 档直接可审，本轮已实证通过。`_tmp/audit_save/save15_audit.md` 的「审计边界」段也仍印着「只验新档 v12」，属于报告模板未同步。

### 未测

- UI 交互（真实键鼠 / 触屏、四扇宽窗排版、整页简繁切换、手机端）不在存档审查范围，仍按 `CHECKLIST_INGAME.md` §34 待实机。
- 播报条数 ↔ 账本事件一一对应没有自动对账器；`--dump-text` 只扫 7 类文本模式。
- 存档目录无 `中文名导出/`，导出体系（D110）本轮未验。
- `familytree_records.json`（14.7 MB，DeathRecords 结构）未纳入任何既定审计面。
- 三支 Python 脚本停在 v4 口径，不认 `countries[].dynasties / countryEvents / wars`；本轮以其作地图侧与旧口径旁证，判定以 `--audit-save` 为准。

## 五、剩余风险

1. 本地化键缺失随每扇新 UI 窗口扩散，每加一行行内提示就多一条 error 日志；修 `UiRowTip` 之前不会自行收敛。
2. 日志刷屏：`无合法宗子` 720 + `五服别族未分宗` 1332 = 2052 行，占本次 3832 行日志的 53.5%，长时间挂机会持续堆积（save19 已提，未改善）。
3. 宗主缺失比例由 save19 的 21/141（14.9%）升至 115/415（27.7%）。按现有口径属摄理设计内，但 D117/D120 收紧摄理任期后比例反而上升，需要在新档上按「合法宗子 / 摄理」分开统计才能排除规则回退。
4. 读档回放的死亡播报在同年多任死亡时退回原版朴素句，玩家重看历史消息会看到文风不一致；这是 `TryDeceasedRecord` 的唯一定位约束，不是数据错误，但属于可见体验缺口。
5. `audit-anomalies.py` 的硬编码会污染此后每一份存档审查报告；在修掉之前，该脚本的结论段不能单独采信。

## 六、复现命令

```powershell
dotnet run --project Tools/ledger-sim -- --audit-save "C:\Users\lz\AppData\LocalLow\mkarpenko\WorldBox\saves\save15"
dotnet run --project Tools/ledger-sim -- --dump-text "C:\Users\lz\AppData\LocalLow\mkarpenko\WorldBox\saves\save15" 318
python Tools/scripts/audit-save.py save15 --out docs/audit/save15_audit.md --json docs/audit/save15_audit.json
python Tools/scripts/audit-anomalies.py save15 --out docs/audit/save15_anomalies.md
python Tools/scripts/audit-world.py save15 --out docs/audit/save15_world.md
```

记录：IDC `IDC-CHINESENAME-20261110-002`（work-20261110t070533z-a9e590a1），任务卡 `.workbuddy/tasks/T-20261110-003.md`。
