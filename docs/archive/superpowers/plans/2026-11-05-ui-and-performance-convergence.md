# UI 统一与性能整合路线图

> 版本：v1.0（2026-11-05）
> 缘起：用户指示「搞性能优化也应该是一个统筹性的工作，目前的很多东西都需要整合。包括你设计的这个新 UI 还没有落实到游戏里面，既然要建立高标准，那其他的 UI 必然也要进行改造了」。
> 定位：这是**排期与依赖**的总图，不重复三份子文档的内容——礼制见 docs/PATRIARCHAL_CONSTITUTION.md，观感标准见 docs/UI_DESIGN_SYSTEM.md，性能预算见 docs/superpowers/plans/2026-11-05-performance-budget.md，本纪功能见 docs/superpowers/plans/2026-11-05-clan-registry-and-royal-chronicle.md。
> 已完成的旧账不重复排期：性能 P0 埋点（Code/Diagnostics/PerfProbe.cs，提交 af0d4cb）、C18/C21 君统不立女的否决链。

---

## 一、为什么必须合成一条线（三条真交集，不是行政合并）

| 交集 | 事实 | 后果 |
|---|---|---|
| A. 池化就是组件库 | 性能 P4 要求「行池 + 节点池 + 只重建变化行」，但现在的行是 Code/UI/KingdomLineageTab.cs:568 的 AddRow、节点是 Code/UI/ClanLineageCanvas.cs 的 Bind——池化没有统一挂载点，只能在两处各写一套 | 先做 Kit，P4 才是「给组件加池」而不是「再写两套池」 |
| B. 本纪是全项目最复杂排版 | 卷首三行 + 徽记 + 编年缩进 + 折叠段落 + 年号小牌 + 朱印 + 导出（演示稿 8 屏）；现有 Kit 只有 5 件（Plate/Hairline/Label/AnchoredText/Column），撑不住 | 拿本纪当 Kit 的验收样板：它需要什么，组件库就补什么；其余页面只做减法 |
| C. 「关闭即停」两边都要 | 性能预算第六条第 7 款「UI 只在打开时计算」与 UI 规范的「面板打开 < 2ms/帧」是同一件事 | 组件库内建可见性生命周期（OnEnable 注册 / OnDisable 回收），而不是每页自己记得停 |

结论：顺序只能是 **Kit → 本纪（样板）→ 其余页面 → 池化**，性能主线（P1/P2/P3）与之并行但互不碰文件。

---

## 二、现状盘点（2026-11-05 18:10）

### 2.1 页面

| 页面 | 代码 | 行数 | 已统一 | 缺口 |
|---|---|---|---|---|
| 历代宗子 | Code/UI/ClanHistoryTab.cs | 1137 | 页签 66×22、宗谱卡、iconGPS 图钉（透明底）、两行行 28 | 表头仍是 Label 现拼；行未池化；页签/卡片组件私有，第三页要复制 |
| 世系图（整屏） | Code/UI/ClanLineageWindow.cs + ClanLineageCanvas.cs | 198 + 1486 | 整屏浮层、折叠「…+N」、按父级分组连线、Plate 工具区、层标签（第 N 世 / 尔雅称谓） | 节点未池化（每次 ApplyFocus 全建）；层标签仍可能与卡片重叠；无缩略图 |
| 传承核查 | Code/UI/KingdomLineageTab.cs | 877 | 行高 30 两行行、名号列、在位纪略折叠、表头/页脚/分隔线 | AddRow/AddHeader/AddFooter 只此一处，别处想用只能复制 |
| 本纪 | 无 C# | — | 仅有 HTML 演示（卷首/编年/折叠/导出，8 屏）与 UI 规范第五节的两件规格（年号小牌、朱印） | **整页未落地**：账本 v5 事件流、谥号/庙号/年号、卷册模型、窗口、导出 |
| 人物面板家谱 | 无 | — | — | 未开工；用户明说「后面再考虑」 |

### 2.2 组件库

Code/UI/ClanPanelUi.cs 只有 220 行、5 件：Hairline / Plate / Label / AnchoredText / Column。
散落在页面里、本该共享的：页签（ClanHistoryTab.cs:505 MakeSwitchButton）、两行行与表头页脚（KingdomLineageTab.cs:568/641/700 附近）、滚动列表（ClanScrollList 188 行，接口还行）、窗口框（ClanLineageWindow.cs:100 自建九宫格）。
裸 SimpleButton 已清零（Code/UI/ClanPanelUi.cs:51 与 Code/UI/ClanLineageCanvas.cs:1181 只剩注释提及）。

### 2.3 性能

| 编号 | 项 | 状态 |
|---|---|---|
| P0 | PerfProbe 埋点（7 处） | 已完成，PERF_LOG 默认 false |
| P1 | GenealogyArchive.Repository 惰性单例 + 图版本号 | 待做（收益最大、风险最低） |
| P2 | H1+H2 年度钩子合并、非边沿年份早退 | 待做 |
| P3 | ClanRegistryIndex（clan_id → 活人 id，脏标记） | 待做 |
| P4 | UI 虚拟化与行池 | 待做（本图 W5） |
| P5 | 账本 v5（graph.json + events.jsonl）+ gzip | 待做（本图 W2 的前半） |
| P6 | 3000 节点压测用例 | 待做 |
| P7 | 守门与基线复测 | 待做（本图 W8） |

---

## 三、目标（可验收，不谈感觉）

1. **组件**：共享组件 ≥ 12 个；页面里 0 处自建 Image+Button、0 处 new Color（颜色只从 UiPalette 取）、0 处魔法字号（只用 T1–T4）；新页面 ≥ 80% 的块由 Kit 拼装。
2. **一致**：四个页面（宗子/世系图/传承核查/本纪）全部过《UI_DESIGN_SYSTEM》第十一节 14 条清单，1080p 与 720×1280 各留截图。
3. **性能**：300 人族的世系图打开 < 50 ms、滚动 < 2 ms/帧、关闭后每帧 0 分配（PerfProbe UI 采样）；942 人存档保存 < 200 ms；单次继承 < 5 ms；每游戏年钩子 < 0.5 ms/1000 人。
4. **可维护**：任何一个页面新增一行，只写「数据 → 文本」，不写坐标与颜色；组件表（UI_DESIGN_SYSTEM 第五节）与代码一一对应，缺一即架构检查失败。

---

## 四、架构：三层 + 一个开关 + 绞杀式迁移

### L1 Token 层 —— Code/UI/Kit/UiPalette.cs
把 Code/UI/ClanPanelUi.cs:22-29 的颜色块、字号、行高（30/28/22/20/17）、间距（4/6/8/16）集中成常量；页面禁止出现字面量颜色。

### L2 组件层 —— Code/UI/Kit/
| 组件 | 取代谁 | 备注 |
|---|---|---|
| UiWindowFrame | ClanLineageWindow.Build 的九宫格 + 标题条 + 关闭键 | 统一 32 高标题、关闭键 (宽-62,5,54,20) |
| UiTabs | ClanHistoryTab.MakeSwitchButton + cn_switch_rule | 66×22、间距 6、选中漆底加亮 + 金线 + 金字 |
| UiRow | KingdomLineageTab.AddRow（两行行）+ ClanHistoryTab 的宗子行 | 行高可配；左槽 20 放图标；右列 MiddleRight |
| UiHeader / UiFooter / UiDivider | KingdomLineageTab.AddHeader/AddFooter/AddDivider | 表头 22 高 0,0,0,0.42；页脚 0.24 |
| UiScroll | ClanScrollList（保留实现，包一层统一接口） | 3px 指示条 |
| UiSeal / UiEraBadge | 本纪专用（朱印 28×28 旋转 -2.5°；年号小牌描边 1px） | 先做静态，不做动画 |
| UiRowPool / UiNodePool | W5 池化（挂在上面的 Row/Node 上） | 复用即 Bind 全字段重置 |
每个组件自带：可见性生命周期（OnEnable 注册、OnDisable 回收）、hover/pressed 反馈、raycastTarget 规范。

### L3 页面层
页面只保留：数据读取（已有 GenealogyRepository / LineageLedger / LineageReport）、文本映射（KinTermText / KingTitles / ReignStatsText / LineageTerms）、事件接线。页面不再 new GameObject 画框、不再写颜色。

### 开关与迁移方式
- 开关：复用 LineageRules.PERF_LOG 作为 UiPerf 采样开关，不新增第二个全局开关。
- 绞杀式：新类先建 → 页面逐个换 → 旧函数标 [Obsolete] 并留一个版本 → 最后删。**任何一步都可以编译、可以交付**，不做一次性大爆炸重写。
- 每次改动只碰 Code/UI、Locales、docs；账本 v5 单独碰 Code/Lineage + Code/Debug，避免与 UI 同时改同一文件。

---

## 五、任务分解（8 个工作包）

| 包 | 内容 | 依赖 | 估时 | 验收 |
|---|---|---|---|---|
| **W1 Kit 地基** | UiPalette + 从 ClanPanelUi 抽出 5 件 + 新建 UiTabs/UiRow/UiHeader/UiFooter/UiDivider + 把 ClanHistoryTab 作为第一个用户迁过去 | 无 | 2 轮 | build 整树 0 error/0 warning；页签冷启动首开即见字与金线；run-checks 全绿；改前/改后截图 |
| **W2 本纪数据** | 账本 v5（graph.json + events.jsonl，v4 可导入）+ ReignTitling（谥法/庙号/年号，即 m02174 谥号本体）+ 编年条目生成 + 继承事件写入 | W1 不必，但建议同批 | 2 轮 | 新增纯逻辑用例 ≥ 20 条（谥法判据、庙号、年号唯一性、事件重放等价）；v4 旧档可读；save11 保存 < 200 ms、< 800 KB |
| **W3 本纪窗口** | UiWindowFrame 整屏 + 卷首三行 + 编年折叠 + 导出文本 | W1、W2 | 2 轮 | 一屏 3 位君主标题 + 1 位展开；导出与页面同源；四语键一致 |
| **W4 其余页面迁移** | 传承核查 → 世系图工具区/节点卡 → 宗子表头与空态（三份可并行，文件不重叠） | W1 | 3 轮 | 每页过 14 条清单；页面里 0 new Color；截图存档 |
| **W5 P4 池化** | UiRowPool 接 UiRow、UiNodePool 接世系图节点、分帧构建 | W1、W4 的世系图部分 | 1.5 轮 | 300 人族打开 < 50 ms；滚动 < 2 ms/帧；关闭后节点全回收 |
| **W6 性能主线** | P1 仓库缓存 → P2 钩子合并 → P3 氏族索引（→ P6 压测） | 无（与 UI 并行） | 2 轮 | 三项基准各降 ≥ 30%；702+ 条推演回归不变 |
| **W7 人物面板家谱** | 入口 + 三代小谱 + 跳整屏世系图 | W1、W4 定稿 | 1.5 轮 | 从人物面板两级可达；不改原版布局 |
| **W8 守门** | check-lineage-architecture 增 UI 规则（禁 new Color/禁自建 Button/组件表同步）；PerfProbe UI 采样进 perf 模式；HANDOVER 增「UI 版本 + 性能基线」 | 全部 | 1 轮 | 违反规则时脚本退出非 0；发布前基线表有数 |

关键路径：**W1 → W2 → W3 → W4 → W5 → W7**；W6 全程并行。合计 12–14 轮。

---

## 六、为什么是这个顺序

1. **先 Kit 再本纪**：本纪要 12 件组件里的 6 件（窗口框/卷首线/年号牌/朱印/编年行/折叠段）。先写本纪会把这些全写成私有方法，等于把今天的债复制一遍。
2. **先本纪再其余页面**：本纪是唯一没有历史包袱的页面，用它定标准不会与现有观感打架；反过来先改老页面，标准会被「顺手保留原样」稀释。
3. **池化放最后（W5）**：池化会改变 Row 的生命周期，若与迁移同时做，出问题分不清是迁移还是池化。先让四页跑在统一组件上，再给组件加池。
4. **性能主线并行**：P1/P2/P3 只碰 Code/Lineage 与 Code/Patches，与 Code/UI 零重叠，适合插空做；且 P1 是收益最大、风险最低的一项，可立刻拿数字。

---

## 七、交付纪律（每包都适用）

- 一个工作包一个 commit（提交信息带 W 编号），提交前跑 Tools/scripts/run-checks.ps1；
- 每包更新 DECISIONS（记「为什么」）、HANDOVER（记「怎么验」）、BACKLOG（记「还剩什么」）；
- **实机验收才算完成**：改完必须重启游戏重编 DLL（CompiledMods/一米_中文名.dll 的 mtime 必须晚于源码），否则交付的说明是假的——这条已经踩过两次；
- 截图存 .workbuddy/shots/，命名带 W 编号与日期。

---

## 八、风险与对策

| 风险 | 影响 | 对策 |
|---|---|---|
| 抽 Kit 时改坏 ClanPanelUi 签名 | 三个页面同时编译失败 | 绞杀式：新类并存、旧函数保留到最后一包；每步可编译 |
| 池化残留状态 | 名字串行、图标错位 | Bind 全字段重置（现有 ClanLineageNode.Bind 已这么做），池化用例覆盖 |
| 账本 v5 迁移破坏旧档 | 存档打不开 | 保留 v4 导入路径；先在 save11 副本上跑迁移用例；事件重放与全量快照比对等价 |
| 字体冷启动 | 页签空白（D35 已踩） | 组件在 OnEnable 与首次 Refresh 各挂一次 LocalizedTextManager.current_font |
| LayoutGroup 尺寸 | 100×100 大板（D35 已踩） | Kit 的 Row/Tabs 一律绝对定位，不进布局组；布局组只用于整列 |
| 并发进程改同一文件 | 编译红、内容被覆盖 | 动手前看 mtime；只改自己声明的文件；build 红先查 mtime |
| 实机验收滞后 | 「你看的是旧 DLL」 | 每包交付说明必写「需重启」；必要时比对 DLL 与源码 mtime |

---

## 九、需要拍板的三件事

1. **起手顺序**：按本图 W1 → W2 → W3（先把本纪落地，顺带定标准），还是先 W6（P1/P2/P3 拿性能数字）？建议前者——标准定不下来，后面每页都要返工。
2. **是否允许改 ClanPanelUi 的旧签名**（牵动 ClanHistoryTab / ClanLineageCanvas / KingdomLineageTab 三处）？建议允许，但用绞杀式分两包做，保证中间态可编译。
3. **人物面板家谱（W7）本轮做还是继续压后**？你之前说「后面再考虑」，本图按压后排在 W4 之后。

---

## 十、附：与既有文档的关系

| 文档 | 本图如何引用 |
|---|---|
| docs/UI_DESIGN_SYSTEM.md | 第十二节迁移顺序与本图 W1–W7 一致；第五节组件表是 W1 的清单来源 |
| docs/superpowers/plans/2026-11-05-performance-budget.md | P1/P2/P3/P4/P5/P6/P7 拆进 W2/W5/W6/W8，预算数字直接沿用 |
| docs/superpowers/plans/2026-11-05-clan-registry-and-royal-chronicle.md | Task 7（账本 v5）= W2；Task 8/9（谥号/庙号/年号、本纪文本）= W2；Task 10（本纪 UI）= W3 |
| docs/DECISIONS.md | 每个 W 完成后追加一条，记录取舍与代价 |