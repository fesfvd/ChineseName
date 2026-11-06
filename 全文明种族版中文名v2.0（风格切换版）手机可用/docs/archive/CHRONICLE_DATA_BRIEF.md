# 宗正史局任务书：编年事件 · 接管原版播报 · 谥法庙号

> **[已归档 2026-11-06]** 本文件不再维护，仅作历史记录。现行规则见 `docs/PATRIARCHAL_CONSTITUTION.md`，当前状态见 `docs/HANDOVER.md`，实现主线见 `docs/WorldBox「一米_中文名」宗法  继承内核重写方案.md`。

> 这是一份给「第二个会话」的独立任务书。你只做数据与文案层，不碰界面。

## 0. 你是谁

世界模拟器 WorldBox 模组《全文明种族版中文名》的**史官（宗正史局）**。主线那边正在改 UI（世系图、本纪窗口、人物家谱），你负责把「史料的粒度」做厚：编年事件够多、原版播报被我们接管、谥法庙号有典可依。

## 1. 环境（先做这三步）

```bash
# 1) 建独立 worktree，避免和主线抢 bin/obj、抢文件
cd "E:/Game/WorldBox.God.Simulator/Mods/全文明种族版中文名v2.0（风格切换版）手机可用"
git worktree add ../wb-chronicle -b feat/chronicle-data

# 2) 你的模组根（后面所有路径都相对它）
#    ../wb-chronicle/全文明种族版中文名v2.0（风格切换版）手机可用

# 3) 只跑这一条校验（不要跑 run-checks.ps1，它会编 Tools/build，和主线撞车）
cd "../wb-chronicle/全文明种族版中文名v2.0（风格切换版）手机可用"
dotnet run --project Tools/ledger-sim
```

现状基线：`Tools/ledger-sim` **29 用例 / 589 断言全绿**；账本文件版本 **6**（本轮不要动版本号）；推演 704 条在 `Tools/sim`（**你不动它**）。

## 2. 硬边界（越界即返工）

| | 路径 |
| --- | --- |
| 可改 | `Code/Debug/**`、`Code/Patches/**`（新增事件钩子）、`Tools/ledger-sim/**`、新建 `docs/CHRONICLE_DATA.md` |
| 禁改 | `Code/UI/**`、`Code/UI/Kit/**`、`Code/Utils/**`、`Locales/**`、`Tools/sim/**`、`Tools/build/**`、`docs/{DECISIONS,HANDOVER,BACKLOG}.md` |
| 禁做 | `git add -A`、改账本版本号、跑 `run-checks.ps1`、改 `.csproj` 的链接以外的东西 |

提交：`git -c user.name="mod-agent" -c user.email="mod-agent@local" commit`，每个工作包一提交，消息前缀 `[chronicle-data]`；只 `git add` 你自己改的路径。

## 3. 工作包 A：编年事件种类扩充

现状：`Code/Debug/ReignEvent.cs` 只有 4 种 kind —— `accession` / `war` / `territory` / `division`。本纪卷里因此只有即位、战事、疆域三类，读起来很空。

要做：新增 kind 常量 + 触发钩子 + 文言文本（文本在事件发生当时拼好，这是文件里已有的约定，不要事后拼）：

| 类别 | kind 建议 | 触发点（游戏侧） | 文本样式 |
| --- | --- | --- | --- |
| 灾异 | `disaster` | 饥荒 / 瘟疫 / 火山 / 雷击 / 旱涝 | 「七年，大饥，开仓赈之，死者相枕。」 |
| 营建 | `build` | 新建城池 / 道路 / 奇观 | 「十一年，筑城于东鄙，徙民三百。」 |
| 外交 | `diplomacy` | 结盟 / 和亲 / 罢兵 / 朝贡 | 「十九年，与南越和亲，罢兵。」 |
| 内乱 | `revolt` | 叛乱 / 内战 / 篡位 / 割据 | 「二十三年，宗室作乱，讨平之。」 |
| 法理 | `law` | 入继 / 过继 / 复国 / 立储 | 「二十四年，立嫡孙承业为嗣。」 |
| 人口 | `people` | 大迁徙 / 人口暴增 / 流亡 | 「三十年，民徙者万余，城为空。」 |

要求：每种 kind 至少有一条 `Tools/ledger-sim` 用例断言「文本 + 年份 + kind」；文本用文言，不要现代白话；数量词写「万/千/三百」这种。

## 4. 工作包 B：接管原版事件播报（重点）

### 已核实的事实（反编译 `E:/Game/源码/Assembly-CSharp/`）

- 原版所有世界播报（左上角历史流 + 存档日志）最终都走**同一个收口**：
  `WorldLogMessageExtensions.add(this WorldLogMessage)` → `HistoryHud.instance.newHistory(pMessage)` + `DBInserter.insertLog(pMessage)`。
  `WorldLog.cs` 里的 `logNewKing(Kingdom)`、`logRoyalClanNew(Kingdom, Clan)`、`logRoyalClanChanged(Kingdom, Clan, Clan)`、`logRoyalClanNoMore(Kingdom, Clan)` 等只是「构造 `WorldLogMessage` 再 `.add()`」。
- 播报记录 `WorldLogMessage`（`[Preserve][Skip][Serializable]`）字段：`asset_id`、`timestamp`、`special1..3`、`color_special_1..3`、`kingdom`（get/set 映射 `kingdom_id`）、`unit`（映射 `unit_id`）、`x/y`。
- 文案在 `WorldLogMessageExtensions.getFormatedText(this WorldLogMessage, Text pTextField)` 里生成：`asset.getLocaleID()` 取本地化键 → `WorldLogAsset.text_replacer`（委托 `WorldLogTextFormatter(WorldLogMessage, ref string)`）再替换 → 写 `pTextField.color`。

### 要做的事

1. 新建 `Code/Patches/WorldLogPatch.cs`：Harmony **postfix** `WorldLogMessageExtensions.add`，把 `__0`（`WorldLogMessage`）交给 `ChronicleFeed.Observe(...)`。
2. 新建 `Code/Debug/ChronicleFeed.cs`：
   - `asset_id` → `(kind, 模板)` 的映射表（至少覆盖：新王即位、王族新建、王族改易、王族绝嗣、宣战、战胜、战败、和议、城陷、灭国、灾异、营建、迁徙、叛乱）；
   - 能取到 `kingdom` / `unit` 时，把事件挂到该王国**当前** `ReignRecord.events`（沿用 `LineageLedger.RecordWarOutcome` 的判定：只记给 `kingdom.data.kingID` 对应的最后一任）；
   - 去重：与已有 `ReignEvent` 按 `(kingdomId, year, kind, 前 8 字)` 比对，同一条不要二次写入（我们自己的战事钩子已经写过一次）。
3. 文案接管（可选开关）：Harmony **prefix** `WorldLogMessageExtensions.getFormatedText`，当 `ChronicleFeed.Render(pMessage, out text)` 返回 true 时 `__result = text; return false;`，把原版「Kingdom X declared war on Y」换成「三年，伐西羌。」
   - 开关用 `LineageRules.CHRONICLE_TAKEOVER`（`public static readonly bool`，**默认 false**，不要写 `const`——本项目 0 warning，const 会触发 CS0162）。
4. 不要抢 UI：不改 `HistoryHud`、不建自己的播报条目；接管只在「文本生成」这一层。

### 验收

`Tools/ledger-sim` 里加 `ChronicleFeedCases`：喂 12 条伪造的 `WorldLogMessage`（构造 asset_id 与 special），断言 ①映射到正确 kind；②同一条播报重复投递只产生一条事件；③取不到 kingdom 时不抛异常；④`Render` 在开关关闭时返回 false。

## 5. 工作包 C：谥法 / 庙号 / 导出器

- 谥号现状：单谥 93 字（皆有《谥法解》出处）、有典双谥 25 条（带 `Source` 与史实 `Gate`）、派生双谥 1165 组合。要求：**只补有出处的**，补一条就在 `docs/CHRONICLE_DATA.md` 记一行「字 / 释义 / 出处 / 适用档位」；不要自造字义。
- 庙号现状：四张偏好池 + 「本朝第一个空位」（`FirstFree`）。要求：补池时保证「一朝不重号」，并加用例断言同一朝 60 位君主无重号。
- 导出器：新建 `Code/Debug/ChronicleExport.cs`，纯文本 + Markdown 两种（卷首统计、每任卷、编年、附卷），供 UI 的「导出本纪」调用；**不要写任何 uGUI 代码**。

## 6. 交付时给我什么

1. `git log --oneline` 你这一支的提交列表；
2. 新增 kind 清单 + 每条对应的一条真实触发点；
3. 播报接管的覆盖清单（哪些 asset_id 已映射、哪些仍走原版）；
4. `docs/CHRONICLE_DATA.md`（谥字表 + 庙号池 + 映射表）；
5. `dotnet run --project Tools/ledger-sim` 的最终输出（用例数 / 断言数）。

合并由主线做：我会 review diff、跑全量 `run-checks.ps1`、再 `git merge --no-ff`。你**不要**自己合进 main，也不要动模组目录里的 `CompiledMods/*.dll`（那是游戏启动时编的）。