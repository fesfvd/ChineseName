# 文档预算

任何文档只做一件事：**规范**（当前必须遵守）或**记事**（过去发生过什么）。规范有上限，记事不读、不限。

## 三类

| 类型 | 例 | 规则 |
|---|---|---|
| 规范 | AGENTS.md、宪法、CHRONICLE_STYLE.md | 有预算；超了 `run-checks` 直接失败 |
| 状态 | docs/HANDOVER.md | 有预算；只写「现在是什么、哪里没验、下一步」 |
| 参考 | docs/CODE_MAP.md、docs/TOOLS.md | 有预算；只记「东西在哪、怎么跑」，结论以代码与脚本为准 |
| 记事 | docs/decisions/、docs/archive/、docs/audit/ | 不进预算、不进默认读取路径；只追加、不维护 |

判据：一段话若回答「为什么当初这么定」，它属记事；回答「现在必须怎么做」，它属规范。两者都要写时，规范写结论，记事写理由，用编号互指。

## 预算（由 `Tools/scripts/check-doc-budget.ps1` 强制）

<!-- budget:begin -->
AGENTS.md|14000|260
docs/PATRIARCHAL_CONSTITUTION.md|56000|1700
docs/CHRONICLE_STYLE.md|14000|360
docs/HANDOVER.md|12000|200
docs/DECISIONS.md|16000|220
docs/CHECKLIST_INGAME.md|6000|120
docs/CODE_MAP.md|20000|450
docs/TOOLS.md|16000|280
<!-- budget:end -->

格式 `相对路径|字符上限|行数上限`；字符按 UTF-16 码元计（中文 1 字 = 1）。要放宽预算必须同时改这里和任务卡，禁止只改脚本。

## 三条反模式（脚本直接判红）

1. 任意规范文档出现长度 >800 字符的单行——一行装下一整段历史，是最快的膨胀方式。
2. 任意文档出现 `## 附：文档状态`——状态属 HANDOVER，附在别处必然过期。
3. 宪法在 `§11.6 变更记录` 之前出现 `## 11.x 版本 1.y 修订` 标题——修订段必须留在 archive 并以一行指针回指。

## 新增文档

先判类型：会被人反复引用的才是规范，规范才需要预算；一次性的记录直接进 archive 并加日期前缀。预算初值取「必要内容 + 30%」，宁可先宽松再收紧。
