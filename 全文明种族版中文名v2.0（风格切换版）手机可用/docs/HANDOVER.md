# 交接文档

接手入口。先看完本文，再按第三节决定读哪份细节文档。
`AGENTS.md` 管「改代码要守什么规矩」，本文管「现在是什么状态、东西在哪、哪里还没做完」。

---

## 一、当前状态

| 项 | 值 |
|---|---|
| 游戏版本 | WorldBox 0.51.2 |
| 加载器 | NeoModLoader 1.2.1.1（BepInEx + Harmony；Player.log 确认） |
| 模组形态 | 无预编译 DLL，NML 运行时编译模组目录全部 `.cs`，含 `Tools/`；本地测试源码须用条件编译隔离 |
| 已完成 | 姓氏、氏族、继承、规模、绝嗣立后、五服别族、氏族世系页、王朝传承核查、大宗小宗页、宗法宪法整合（D36） |
| 静态校验 | 全部通过（2026-11-05 接手复跑：推演 704、账本 20/326、资源 437/42/604、双语 93 键、架构守门 0 违例） |
| 实机验证 | 早期世系页曾显示；焦点分代、世系图大窗、大宗小宗页与本次新画布尚未实机验收，传承核查未完成实机验收；宪法整合后的立族/收族/宗祧/分宗全未在游戏里观察过 |
| 最大未知 | 世系页的滚动、点击、悬停、缩放尚未复验；五服别族完全没在游戏里观察过；传承核查的统计行入口与浮层未跑过；世系页三页签排布与统计行入口未跑过 |

当前状态：新始祖后代图与独立画布已接入，编译和账本回归通过；本次画布尚未实机验收。现行设计见 DECISIONS.md D23。

2026-11-05 环境排障：NML 一度出现「所有模组消失」。根因不是 NML 或模组代码，而是模组目录里被 Git Bash 写入了 Windows 保留名文件 `nul`，导致 NML 枚举模组时间戳时抛 `IOException: 参数错误`，整批编译任务被取消。已删除内层与外层两处 `nul`，未改模组代码；重启游戏后需确认模组列表恢复，详见 4.23。

2026-11-04 世系图可读性重构（D24）：实机里两千余人的氏族一开世系图就是一条扁色带——整图宽高比约 10:1，`Fit()` 算出的缩放约 0.004，64 像素节点只剩 0.25 像素，放大窗口也无用。现改为「焦点分代」：`ClanLineageScope` 从完整 DAG 抽焦点上下两代的诱导子图，画布只画这一块并居中；`上代+`/`下代+` 逐层展开到 6 代上限，`返回` 弹焦点历史，`全图` 留作宏观导航。单击换焦点、双击才打开人物面板（单击延迟 0.28 秒执行，否则重排会把节点从手指下移走，双击永远打不中同一个人）。另加独立大窗 `ClanLineageWindow`：自绘浮层，背景取 `ScrollWindow._bg_rect` 的九宫格 sprite 保留云纹与工字纹，不克隆 `TabbedWindow`。两侧本地化各补 12 键（共 65 键），`Tools/sim/ClanLineageScopeSim.cs` 12 条用例接入 `run-checks`。

2026-11-04 修复启动崩溃（编译失败）：`Tools/ledger-sim/` 下的 `GameStubs.cs` 等在全局命名空间声明了 `Actor`/`Clan`/`World`/`ModClass` 等与游戏同名的类型，NML 编译整个模组目录时会把这些工具源码一起编进去，源码内类型压过 `Assembly-CSharp-Publicized.dll`，于是 `Code/` 全线报「不存在该成员」。现三个工具源文件已整体包进 `#if LEDGER_SIM … #endif`（`LedgerSim.csproj` 定义该宏），`Tools/build/ModBuildCheck.csproj` 也从只编 `Code/` 扩成整树编译，堵住「本地校验全绿、进游戏编译失败」的盲区。

---

## 二、路径

| 用途 | 路径 |
|---|---|
| 模组根目录 | `E:/Game/WorldBox.God.Simulator/Mods/全文明种族版中文名v2.0（风格切换版）手机可用/全文明种族版中文名v2.0（风格切换版）手机可用/` |
| 游戏根目录 | `E:/Game/WorldBox.God.Simulator/` |
| 游戏源码（反编译） | `E:/Game/源码/Assembly-CSharp/` |
| 源码工程 / 说明 | `E:/Game/源码/Assembly-CSharp.sln`、`E:/Game/源码/CLAUDE.md` |
| 编译引用程序集 | `E:/Game/WorldBox.God.Simulator/worldbox_Data/StreamingAssets/mods/NML/Assembly-CSharp-Publicized.dll` |
| 加载器程序集 | 同目录 `NeoModLoader.dll` |

源码是反编译产物，命名与真实签名一致，可按行号定位。
改补丁前先确认参数名：对不上时 Harmony 静默注入失败，表现只是「行为没变化」，不会报错到屏幕。

---

## 三、读什么

| 顺序 | 文件 | 用途 |
|---|---|---|
| 1 | 本文 | 状态、路径、新增内容、缺陷、优化空间 |
| 2 | `AGENTS.md` | 已合并长期记忆：工程不变量、实际路径、整树编译、效率流程与谱系约定 |
| 3 | `docs/PATRIARCHAL_CONSTITUTION.md` | **宗法唯一规范源**：继承、宗祧、开国、立族、收族、分宗、证据与偏差 |
| 4 | `docs/DECISIONS.md` | D1–D37，每个取舍的理由与被放弃的方案 |
| 5 | `docs/SUCCESSION_SPEC.md` | 旧继承规格（已被宪法取代，仅作历史对照） |
| 6 | `docs/CLAN_SPEC.md` | 旧氏族规格（已被宪法取代，仅作历史对照） |
| 7 | `docs/LINEAGE_CHANGES.md` | 宗法改造全部增改：数据键、挂接点、行为对照 |
| 8 | `docs/BACKLOG.md` | 进度板、技术债 |
| 9 | `docs/KINGDOM_LINEAGE_PLAN.md` | 王朝传承视图规划：线性链的数据列、世代口径、年号谥号的占位与后续 |

继承与宗法的条文以 `docs/PATRIARCHAL_CONSTITUTION.md` 为准；`SUCCESSION_SPEC.md`、`CLAN_SPEC.md` 与宪法冲突时，宪法优先。

---

## 四、本轮新增（2026-11-04 至 2026-11-05）

### 4.1 五服别族

| 项 | 内容 |
|---|---|
| 规则 | 旁支距始祖满五世、且不属于宗子直系时，在宗子更替那一刻分出，另立小宗 |
| 入口 | `ClanBranchSplitPatch`，postfix `Clan.setChief` |
| 计数 | `generation - founder_generation + 1`，始祖本人 = 1 |
| 限流 | 每次宗子更替最多分出 1 支 |
| 新族 | `parent_clan_id` 指向原族，`clan_tier = 2`，`founder_generation` 从别子这代重算 |
| 命名 | 以别子名为氏：本族「徐氏」→ 小宗「徐子安氏」 |
| 纯规则 | `LineageRuleCore.ShouldSplitBranch`，7 条推演用例覆盖 |
| 验证 | 仅静态校验，未进游戏观察 |

### 4.2 氏族世系页（本次重构后）

- 根为本族 founder_actor_id，始祖死亡或宗子更换不改变根；小宗以自己的始祖为根。
- 范围为始祖全部可考后代，含跨族；图内双亲均连边，一人一个节点，不引入外部配偶家系。
- v3 档案保存四槽父母与死亡年份。死者显示灰色图标与姓名，没有头像快照。
- 独立视口支持二维拖动、滚轮/双指缩放、全图、回始祖、当前所选定位、姓名/ID 搜索。
- 最长路分层、父母中心排序，无固定深度/节点/子女数截断；可视区索引、头像池与分批连线。
- 历代宗子表独立，每行新增定位按钮；缺始祖或血缘时明确提示，不猜测祖先关系。
- 支路折叠、死者头像快照和普通原版成员行单独定位按钮尚未实现。普通成员可搜索/所选定位。

### 4.3 其他

- `Tools/build/ModBuildCheck.csproj` 补 `UnityEngine.TextRenderingModule`、`UIModule`、`IMGUIModule` 引用，否则 `TextAnchor` 编不过。
- `Locales/ch.json`、`cz.json` 新增页签文案 `cn_clan_history_tab_name`、`cn_clan_history_tab_desc`。

### 4.4 传承核查（同日追加）

给规则做体检用的调试工具：记录每次王位交接的「谁传给谁、算哪门子亲戚、断没断代」。

| 项 | 内容 |
|---|---|
| 采集 | `Kingdom.setKing` prefix 抓前任、postfix 记一笔；加冕时顺带把新王往上 5 代谱系拍成快照 |
| 落盘 | 存档同目录 v3 `cn_lineage_ledger.json`；`loadData` 读取并暂停采集，`finishMakingWorld` 恢复补录，`saveWorldToDirectory` 前补录、后保存 |
| 关系判定 | `KinshipCore`（纯逻辑）→ 共同祖先 + 两边代距 → 子/弟/侄/堂/从堂/族/伯叔/侄孙… |
| 断代口径 | 继任者不是前任的子、女、孙、孙女即算断代（只描述，不干预继承） |
| 入口 | 王国窗口左侧页签（王冠图标，排在现有页签最后），与氏族世系页同一套注入；另在统计页顶部加一行同款入口 |
| 界面 | 逐行实例化原版 `ui/KeyValueFieldStats`，与统计页同一套 prefab 与奇偶底色。行内容：`第 N 年　国王` / 关系；末行「导出文本」 |
| 分类 | 直系（子/女/孙）、同辈（兄终弟及）、旁支（侄/堂/族）、入继（同族无血缘）、改朝（换族）、开国（首任） |
| 世代 | 王朝内第几世：同辈不变、父传子 +1、改朝重置为一世、缺快照记「?」 |
| 复辟 | 同一人第二次在位，名字后缀「（复辟）」 |
| 名号 | 年号 · 谥号字段，本轮留空；页签暂不显示该列，导出里保留 |
| 导出 | utf-8 BOM 的 txt，制表符列，含旁支与改朝逐条 |
| 用例 | `Tools/sim/KinshipSim.cs` 19 条（子/孙/弟/侄/堂/从堂/族/五服外/表亲/伯父/伯叔祖/无血缘/缺快照） |
| 验证 | 仅静态校验与推演，未进游戏 |

### 4.5 世系图焦点分代与独立大窗（同日追加）

| 项 | 内容 |
|---|---|
| 起因 | 实机截图：2568 人的族谱在 980×220 的画布里压成一条色带，放大后是密密麻麻的梯子 |
| 根因 | 整图按最长路平铺，宽度上万像素、宽高比约 10:1；`ClanLineageCanvas.Fit()` 取 min(视口/图宽, 视口/图高) 后缩放 ≈0.004 |
| 数据层 | 新增 `Code/Utils/ClanLineageScope.cs`：从 `ClanLineageGraph` 取「焦点 ±N 代」诱导子图（只保留两端在视野内的边），并统计边界人物被折叠的直接父/子数；`MaxDepth = 6` |
| 布局层 | `ClanLineageLayout` 新增按节点集合与边集合建布局的重载，原 `Build(graph,...)` 委托给它 |
| 交互 | 单击换焦点（延迟 0.28 秒执行）、双击开人物面板（0.4 秒窗口）、`返回`/`回始祖`/`全图`/`−`/`+`、`上代+`/`下代+`/`定位所选` |
| 大窗 | `Code/UI/ClanLineageWindow.cs`：自绘遮罩 + 居中浮层，背景复用原版窗口 `_bg_rect` 的九宫格 sprite（云纹四角 + 工字纹边条），窄窗按画布收缩；Esc / 切族 / 原窗口失活时收起 |
| 小窗 | `ClanHistoryTab.LineageViewportHeight` 220 → 300，chrome 140 → 170，多一个「放大」按钮 |
| 文案 | `Locales/ch.json`、`cz.json` 各 51 → 65 键（返回、上代+、下代+、放大、关闭、全图、焦点行、折叠数量等） |
| 用例 | `Tools/sim/ClanLineageScopeSim.cs` 12 条：诱导子图、边界计数、深度夹取、子图布局包围盒 |
| 验证 | 整树编译 0 error / 0 warning，`run-checks` 全绿（推演 446 通过）；**未实机验收** |

### 4.6 两个长列表页自带滚动与行排版（同日追加）

| 项 | 内容 |
|---|---|
| 起因 | 实机截图：传承核查页与历代宗子页都超出窗口且拖不动；传承核查页逐行图标让左缘参差；历代宗子页右侧大红「定位」按钮挤掉行宽，长文本压到姓名上 |
| 根因 | 外层 `ScrollRect` 的滚动量取决于 content 高度：传承页内容根 `LayoutElement.ignoreLayout = true`（布局组看不见它，高度恒 0），氏族页内容根只有 CSF 也没被外层采纳，所以外层永远认为只有一屏 |
| 滚动 | 新增 `Code/UI/ClanScrollList.cs`：页内 `ScrollRect + RectMask2D`，高度每帧跟随 `ScrollWindow.transform_viewport`，右侧 3px 细指示条；`ResetToTop()` 在重建后回顶 |
| 行排版 | 不再用原版 `ui/KeyValueFieldStats`（右值列窄、文本溢出压左列）；改为 `ClanPanelUi.AnchoredText` 定宽两列自绘，左列截断、右列定宽；宗子行拆两行（姓名 + 右列代际 / 年份与在位） |
| 图标 | 传承核查页逐行图标**已按 D26 改回占槽对齐**；宗子页「定位」压成 16×16 图标键，图标按 D26 换成原版城市 `ui/Icons/iconCity` |
| 点击 | 行内文字 `raycastTarget = false`，点到底色/按钮才触发；拖动冒泡到内层 `ScrollRect`，不被外层窗口抢走 |
| 文案 | `ch.json`、`cz.json` 各加 `cn_clan_history_generation_header`（65 → 66 键；D26 又加 3 键至 69） |
| 决策 | 见 `docs/DECISIONS.md` D25 |
| 验证 | 整树编译 0 error / 0 warning，`run-checks` 全绿（推演 446 通过）；**未实机验收** |

### 4.7 行图标占槽、城市图标与整屏世系窗口（同日再追加）

| 项 | 内容 |
|---|---|
| 起因 | 用户返工三条：① 传承核查页的小图标不该删，只要没有图标的行别把姓名顶偏；② 宗子页「定位」键要换成原版那个红顶城市图标；③ 世系图「根本不算独立窗口」，说明文字占掉半屏，必须是全屏级 |
| 行图标 | `IconSlot = 17px`（2 + 13 + 2）固定留槽，无图标的行姓名也从同一 x 起排；图标规则回滚为开国 `iconKings`、断代/改朝 `iconWar`，其余行空槽 |
| 定位图标 | `iconCity` → `iconCitySelect` → `iconArrowDestination` 三级回退，键 20×20（图标 16px 居中） |
| 世系窗口 | `ClanLineageWindow` 改画布级浮层：宽 `画布宽-20`、高 `画布高-20`（无上限）；标题条 32px；工具区压到 `ChromeHeight = 92` 四行 + 18px 状态行；其余全给画布 |
| 页签简化 | 氏族页签里不再建画布，只留「打开世系图」整宽按钮 + 一行提示；点「世系图」页签即弹满屏窗口；历代宗子行定位改为打开满屏窗口并把该人居中 |
| 遮挡 | 打开原版人物面板前先 `Close()` 浮层，否则 0.72 遮罩压住面板 |
| 文案 | 新增 `cn_lineage_open_window`、`cn_lineage_open_hint`、`cn_lineage_summary`（66 → 69 键） |
| 决策 | 见 `docs/DECISIONS.md` D26（同时取代 D25 的「删逐行图标 / 箭头图标」与 D24 的窗口尺寸） |
| 验证 | 整树编译 0 error / 0 warning，`run-checks` 全绿（推演 446 通过、账本 253 断言、双语 69 键）；**未实机验收** |

### 4.8 从 FamilyTree 模组借来的节点信息与代际标签（同日追加）

| 项 | 内容 |
|---|---|
| 起因 | 用户指路 `Mods/0.51.+数据流家庭树FamilyTree_0.4.0/FamilyTree_0.4.0`，让我看它有什么可借鉴 |
| 卡片 | 节点 64×88 三行：姓名 9pt / 生–卒 7pt（在世写「今」，未知写「?」）/ 身份 8pt；数据取自 `KinNode.birth`、`deathYear`、`alive` |
| 代际标签 | `RenderLayerLabels` 在每层最左侧标「上 2 代 / 焦点 / 下 1 代」，固定字号不随缩放变小；层带按 `ClanLineagePosition.layer` 分组取 minX 与 y 中位 |
| 未采纳 | 它的「一代超过 12 人换列」（`MaxRowsPerGenerationColumn`）、每节点一个 GameObject + 每条边一个 Image 的渲染、中键平移/线性缩放；理由见 D27 |
| 文案 | 新增 `cn_lineage_now`、`cn_lineage_gen_focus`、`cn_lineage_gen_up`、`cn_lineage_gen_down`（69 → 73 键） |
| 决策 | `docs/DECISIONS.md` D27 |
| 验证 | 整树编译 0 error / 0 warning；**未实机验收**（生卒年字号 7 在手机上是否可读、层标签会不会压住最左节点） |

### 4.9 同代人数过载的「…」折叠（同日追加）

| 项 | 内容 |
|---|---|
| 起因 | 用户：「人数多了之后，剩下的就变成三个点那种待展开的状态」——否掉 D27 的「代际换列」 |
| 逻辑 | `Code/Utils/ClanLineageCollapse.cs`：按层裁剪，额度 = `DefaultCap`(14) × (1 + 该层已展开批次数)，保留离焦点 x 最近的，其余收进左/右两个标记 |
| 流程 | `ApplyFocus` 里排两次版：第一次拿层号与 x → `ClanLineageCollapse.Apply` → 第二次用裁剪后的集合重排，标记落在被折叠人群的位置 |
| 标记 | id 从 `MarkerBase = -1000000` 往下；卡片显示「…」+「+N」；点击 = `ExpandLayer(layer)` 多放一批，不换焦点 |
| 提示 | 标题栏追加「已折叠 N 人」（`cn_lineage_collapsed`），否则用户会以为族里只有这些人 |
| 状态清理 | `_layerExtra` 换族/回始祖时清空，同族重开保留 |
| 文案 | 73 → 74 键 |
| 决策 | `docs/DECISIONS.md` D28 |

### 4.10 工具区错位 32px 与定位键图标（同日追加）

| 项 | 内容 |
|---|---|
| 起因 | 用户：「（定位键里）这是个什么东西啊」「世系图右上角这两个按钮好像重叠了」 |
| 图标根因 | 0.51.2 的 `ui/Icons/iconCity` 是**白底人物半身像**，真小镇是 `ui/Icons/iconCitySelect`（棕屋顶+红旗）；回退链改为 `iconCitySelect` → `iconCity` → `iconArrowDestination` |
| 重叠根因 | `ClanLineageCanvas.Create` 把组件挂在**视口**上，`ClanLineageWindow.Build` 却 `Place(_canvas.transform, …)`，被挪的是视口，根（工具区+状态行）留在 frame 原点 → 工具区整体上移 32px、左移 8px，「搜索」正好压在标题条的「关闭」上 |
| 修法 | `ClanLineageCanvas` 新增 `internal RectTransform Host`（根）；窗口改 `Place(_canvas.Host, Margin, TitleHeight, …)` |
| 决策 | `docs/DECISIONS.md` D29 |
| 验证 | 整树编译 0 error / 0 warning；`run-checks` 全绿（推演 458、账本 253 断言、资源 437/42/604、双语 74 键）；**未实机验收** |

### 4.11 传承核查页两行行 + 世系图中键拖动（同日再追加）

| 项 | 内容 |
|---|---|
| 起因 | 用户 m01567：「感觉完全是在平铺……怎么连在位的数字都没有了」「定位按钮怎么还是这个白色的城市图标」「搜索和退出重叠还是没解决」「世系图改成中键拖动」 |
| 「在位」消失 | 姓名与年表挤在同一行（9pt / 行高 17 / Wrap+Truncate），折行后第二行被裁；改行高 30，年表独占第二行 |
| 「没变化」真相 | `CompiledMods/一米_中文名.dll` mtime `20:08:05` 早于 `Code/UI/*.cs` 的 `20:18:57–20:19:05`：D29 的图标与归位修复没进那次编译，必须重启游戏 |
| 视觉层级 | 列头 22px 深色带 + 金色 1px 底线；行间 9px 分隔带 + 细线；页脚 22px 窄行，可点的「导出文本」染淡金底 |
| 中键拖动 | `IsPanButton`：中键始终可拖；左键仅 `Input.touchCount > 0` 时可拖；`OnPointerClick` 只认左键；提示文案改「中键或单指拖动 · 滚轮/双指缩放 · 单击换焦点 · 双击查看」 |
| 结构根治 | `ClanLineageCanvas` 组件改挂 `cn_lineage_canvas` 根（`transform == Host`），不再挂视口 |
| 图标 | 资产里确无「红色定位针」：25307 个 Sprite + 名字正则 + 350 枚偏红图标扫描均无图钉；游戏自己的「城镇」页签就是 `iconCitySelect` |
| 决策 | `docs/DECISIONS.md` D30 |
| 验证 | 整树编译 0 error / 0 warning；推演 463 通过 / 0 失败；账本 16 用例 253 断言；资源 437/42/604；双语 74 键；**未实机验收** |

### 4.12 定位键换成真·红色图钉 iconGPS（同日再追加）

| 项 | 内容 |
|---|---|
| 起因 | 用户 m01758/m01759 只发两张图：一枚红色图钉特写 + 全屏截图红框标出它在城市窗口左下角。D30 里「资产里没有图钉」的结论是错的。 |
| 找到它 | 截屏取图钉主色 (200,48,48)，在 `resources.assets` 全量 Sprite（8–80px）里筛「近色 ±26 ≥40 像素 + 浅灰 ≥10 + 红重心在浅灰之上」→ 11 个候选，命中 **`iconGPS`**（28×28，红圆头 + 中间镂空 + 收尖 + 白灰底座）。 |
| 为什么之前扫不到 | 名字正则 `pin\|locat\|center\|focus\|zoom\|goto` 零命中——它叫 GPS；且 `CityWindow.cs` 里没有这个按钮，反编译源码读不到。 |
| 资源路径 | `ui/icons/icongps`（Unity 路径大小写不敏感），游戏内 `SpriteTextureLoader.getSprite("ui/Icons/iconGPS")`。路径表在 `worldbox_Data/globalgamemanagers` 的 ResourceManager（`m_Container`，11319 条），不在 `resources.assets`（那里的 `env.container` 全是空）。 |
| 读 UI 图标的坑 | Unity UI 的 `Image` 是 MonoBehaviour，assets 里没有 `type=="Image"` 对象，硬读报 `Expected to read 136 bytes, but only read 32 bytes`；要按 4 字节对齐扫 PPtr（fileID==0 + pathID 命中对象表）。 |
| 改法 | `Code/UI/ClanHistoryTab.cs`：`MakeLocateButton` 不再 Instantiate `SimpleButton.Prefab`，改 `new GameObject(..., RectTransform, Image, Button)`；22×22（`LocateSize`）、深色方钮 `LocateButtonColor=(0.16,0.17,0.14,0.92)`、`ColorTint` 三态；图钉 24px（`LocateIconSize`，外溢 1px，图钉自带留白看不见）；回退链 `iconGPS` → `iconCitySelect` → `iconArrowDestination`。 |
| 为什么底色改深 | 红图钉压在红 `SimpleButton` 上糊成一片，认不出是图钉。 |
| 决策 | `docs/DECISIONS.md` D31 |
| 验证 | 整树编译 0 error / 0 warning；推演 463 通过 / 0 失败；账本 16 用例 253 断言；资源 437/42/604；双语 74 键（未新增键）；**未实机验收，须重启游戏重编 DLL** |
| 预览 | `.workbuddy/shots/locate-icon-preview.png`（旧红钮+小镇 / 新深钮+图钉 / 1x 2x 实际尺寸）、`.workbuddy/shots/icon-gps-28.png` |

### 4.13 定位键融进面板、关系改汉字排行、名号列留位（同日再追加）

| 项 | 内容 |
|---|---|
| 起因 | 用户 m01976：定位键「旁边的颜色」要融进面板、只留图标；关系改成有代入感的「长子 / 次子」；UI 给未来的君王、诸侯王名号（周宣王、周武王）留位。 |
| 定位键 | `Code/UI/ClanHistoryTab.cs`：`background.color = (1,1,1,0)`（全透明但仍接点击，命中按矩形不看 alpha）；`button.targetGraphic = icon`，悬停/按下只染图钉；尺寸仍 22×22 钮位、24px 图钉。 |
| 关系词 | 新增 `Code/Utils/KinTermText.cs`：`ForBirthOrder(2,false)` → 「次子」，1/3/10/21 → 长子/三子/十子/二十一子，>99 退回「第 N 子」；`Normalize` 把旧档的「第 2 子」翻回来。 |
| 旧档怎么办 | `LineageReport.Build` 显示/导出一律过 `Normalize`。**不改写存档**：账本 JSON 是玩家资产，改写要牵动版本与回滚；纯函数翻译零风险。 |
| 名号列 | 新增 `Code/Utils/KingTitles.cs`：`Compose(era, posthumous)` 把单字谥补成「宣王」「武王」，年号在前用「 · 」连；`ReignRecord.Title` 改为调用它。`KingdomLineageTab` 按 `summary.hasTitles` 决定列头是否出现第三列，列宽 `TitleWidthMax = 64f`（或 28%），右对齐贴关系列左 6px。 |
| 为什么列现在是空的 | 谥法判据未定（BACKLOG N20 / K5 仍是 idea，用户说不急）。只做通道：日后账本填入 `posthumous`，列自动出现。 |
| 决策 | `docs/DECISIONS.md` D32 |
| 验证 | 整树编译 0 error / 0 warning；推演 533 通过 / 0 失败（新增 `Tools/sim/LineageTextSim.cs` 22 条）；账本 16 用例 253 断言；资源 437/42/604；双语 74 键；**未实机验收，须重启游戏重编 DLL** |
| 预览 | `.workbuddy/shots/lineage-relation-title-mock.png`（名号列 + 长子/次子 + 定位键改前改后） |

### 4.14 每任一行「在位纪略」折叠（同日再追加）

| 项 | 内容 |
|---|---|
| 起因 | 用户 m02174：谥号要结合国名、在位国土、战争胜负，还得配词库；预计在面板上给每一任一个默认可折叠的按钮，展开显示在位期间的国家数据、战争胜负与战损比。 |
| 本轮范围 | 只做「数」与「折」，不做谥号本体（词库 + 判据仍在 BACKLOG N20/K5）。 |
| 疆域与人口 | 即位时记 `reignCities`/`reignPopulation`（原有）；卸任快照在新王即位那一刻补写进上一条记录（`previous.endCities/endPopulation`）。现任行缺 end，`LineageReport.Build` 实时读 `countCities()`/`getPopulationPeople()` 补上。 |
| 战事采集 | 新增 `Code/Patches/KingdomWarPatch.cs`：`Kingdom.wonWar/lostWar/madePeace` 三个 postfix → `LineageLedger.RecordWarOutcome(kingdom, war, outcome)`。只写「最后一条记录且 `record.toId == kingdom.data.kingID`」那条；阵亡按 `war.isAttacker(kingdom)` 取我方/敌方。 |
| 统计口径 | 战事记在**战事结束时在位的君主**名下（跨任不分账——游戏没有逐兵记录，插值等于编数据）；未收场的战争只在现任行显示「进行中 N」，不进胜负和。 |
| 旧档 | 新字段 `statsKnown` 默认 false，展开显示「本模组记账之后才有统计（旧档无数据）」，不显示一排 0。 |
| 文案 | 新增 `Code/Utils/ReignStatsText.cs`：`Cities`/`Population`/`Territory`/`Wars`/`Ratio`/`Losses`/`Unknown`/`Note`，战损比一位小数手拼（避开逗号小数点 locale）。 |
| UI | `Code/UI/KingdomLineageTab.cs`：行尾固定 `ChevronWidth = 14f`（▲ 收起 / ▼ 展开，展开时金色；不用 ▸/▾——中文字体缺这两个字形，实测出豆腐块），名号列与关系列整体左移；整行可点切换；展开行下方插 `AddReignStats` 四行明细（疆域 / 人口 / 战事 / 战损），高 `StatsLineHeight*4 + StatsPadding`、底色 `StatsBandColor`。`Refresh(false)` 保证展开不跳回顶部；展开键 `toId:year:index`，换王国清空。 |
| 导出 | `LineageReport.Export` 主表后新增「在位纪略（供定谥参考）」段，含两行体例说明（战事归属、比例读法）。 |
| 决策 | `docs/DECISIONS.md` D33 |
| 验证 | 整树编译 0 error / 0 warning；推演 585 通过 / 0 失败（新增 `Tools/sim/ReignStatsSim.cs` 18 条；另有同日并行的谱系重构新增用例）；账本 17 用例 273 断言（新增 WarChronicle）；资源 437/42/604；双语 74 键；**未实机验收，须重启游戏重编 DLL** |
| 预览 | `.workbuddy/shots/reign-chronicle-mock.png`（折叠态 / 展开态对照，非实机截图） |

---

### 4.15 谱系连线按房分组、三级台阶与分色（同日再追加）

| 项 | 内容 |
|---|---|
| 起因 | 用户 m02585/m02586：连线混乱、有横穿与并拢（明明不是同一父母却是堂亲）、层间距太近、不同线颜色划分不明显。 |
| 病根 | ①逐边画线，横线 y 一律取「父底到孩子顶」的正中，同层所有家庭共用一条横线，视觉上成了贯穿全图的总线；②`LayerGap` 只有 108，卡片高 88，只剩 20px 容横线与台阶；③`BranchColor` 沿 parentOf 溯到根再取色位，而全族共一个始祖，于是全图一个颜色。 |
| 归组 | `Code/UI/ClanLineageCanvas.cs` `BuildIndexes`：先用 `parentOf`+`bestRank` 给每个孩子只选一条边（`KindRank` 父系 0 / 母系 1 / 其它 2，单遍 O(n)），再按父级分组；只有同父级的孩子共享一条横线，横线只跨本组 x 区间（含父级 x），不再横贯整层。 |
| 台阶 | 横线高度取 `top - 14 - (i%3)*10`（按父级 x 序轮换），并 `Mathf.Clamp` 在 `parentBottom+6` 与 `top-4` 之间；相邻两家的横线不会重合到一条。 |
| 分色 | `GroupColor(pParentId)`：色位按父级分配（`_branchSlots` 0..7 循环），同一父母同色、堂亲各色；调色板 `BranchPalette` 八色（琥珀/天青/竹绿/藕荷/紫藤/秋香/松石/缃色）。 |
| 间距 | `LayerGap` 108 → 158（卡片 88，空档 70）。 |
| 层标签 | `MakeLayerLabel` 给 Text 加 `Outline`（0.05/0.04/0.03, 0.95；偏移 1,-1）当衬底，浮在卡片上也读得清；仍 `SetAsLastSibling`。 |
| 事故 | 用 read-全文 + write-全文 回写时 read 返回被截断（回到 1157 行），该文件丢掉 `SpatialIndex` 其余方法、`AxisComparer`、`ClanLineageInputBlocker`、`ClanLineageGeometry`、`ClanLineageNode` 约 250 行。git 无历史可回滚，改用 `ilspycmd` 反编译 `CompiledMods/一米_中文名.dll`（20:55 版）取回结构，重写为 idiomatic C#（节点 64×88、头像 28px、姓名 9pt 生卒 7pt 身份 8pt 坐标、`iconClanList` 占位、`cn_lineage_hit` 命中层等原值）。 |
| 附带修复 | `Code/UI/ClanPanelUi.cs` 补 `using UnityEngine.Events;`（`Plate` 用 `UnityAction`）；`Locales/ch.json`、`cz.json` 末尾多一个逗号导致 JSON 非法，已删。 |
| 决策 | `docs/DECISIONS.md` D34 |
| 验证 | 整树编译 0 error / 0 warning；推演 631 通过 / 0 失败；账本 20 用例 326 断言 0 失败；资源 437/42/604；双语 ch、cz 各 74 键；**未实机验收，须重启游戏重编 DLL** |

---

### 4.16 页签被拉成大板、字与金线全不见（同日再追加）

| 项 | 内容 |
|---|---|
| 起因 | 用户 m02830（实机截图，历代宗子页）+ m02831「git 有历史，然后关于UI你好像整砸了」：顶部两块巨大空白板，没有任何字。 |
| 取证 | 反编译 `CompiledMods/一米_中文名.dll`（22:38 那版，类型全名 `Chinese_Name.ui.ClanHistoryTab`，注意是小写 `ui`）：`BuildContent`/`MakeSwitchButton`/`ApplySwitchLook` 与源码逐行一致 ⇒ 字与金线的子物体**确实建出来了**。运行日志在 `C:/Users/lz/AppData/LocalLow/mkarpenko/WorldBox/Player.log`，无任何运行时异常。像素量算（约 2.27 px/单位）：两块板各约 103×44 单位、左板底色 (57,49,38) 正是 `LacquerRaisedColor` 压面板底、右板 (83,88,77) 正是白 0.06 压面板底 ⇒ 板子就是页签本身；子物体所在区域颜色只有底色 8 种、无金色像素。 |
| 病根 | `cn_switch_row` 挂了 `HorizontalLayoutGroup` 且 `childControlWidth/Height = false`，布局组不接管子物体尺寸，页签保留默认 `sizeDelta(100,100)` 被拉成大板；板内 label 与 `cn_switch_rule` 定位在板内左上 60×16 的一小块，被 100×100 的板子与后续行盖住/挤出可见区（面板建得早时 `LocalizedTextManager.current_font` 可能还没挂上，字也会空白）。 |
| 修法 | 页签不进布局组：`cn_switch_row` 只留 RectTransform + LayoutElement（`TabRowHeight = 26`），两个 `SwitchWidth = 66`/`SwitchHeight = 22`/`SwitchGap = 6` 的板子用新增的 `PlaceSwitch(button, x)` 绝对定位在 x=0 与 x=72。`MakeSwitchButton` 显式设 `sizeDelta`，字改用 `ClanPanelUi.AnchoredText` 铺满整块再居中（`cn_switch_label`，Overflow/Truncate，关掉 bestfit），金线固定在 `SwitchHeight - 1`。`ApplySwitchLook` 与 `Refresh` 每次都对一遍字体（`if (label.font == null) label.font = LocalizedTextManager.current_font;`）与配色。 |
| 决策 | `docs/DECISIONS.md` D35 |
| 验证 | 整树编译 0 error / 0 warning；推演 631 通过 / 0 失败；账本 20 用例 326 断言 0 失败；资源 437/42/604；双语 ch、cz 各 74 键；**未实机验收，须重启游戏重编 DLL** |

---

### 4.17 大宗小宗页（同日再追加）

| 项 | 内容 |
|---|---|
| 起因 | 用户 m04928：「可以，这样的话，我觉得也有必要做一个新的按钮，新的页面用来展示氏族之间的关系了，大宗小宗。」 |
| 入口 | ① 氏族统计页顶部新增一行「大宗小宗 / 查看」，不用先点「世系」；② 世系页第三个页签「大宗小宗」。两处都打开同一个整屏浮层。 |
| 数据层 | 新增 `Code/UI/ClanTreeModel.cs`：只按 `parent_clan_id` 建树，`ClanTreeEntry` → `ClanTreeNode`（Depth/IsRoot/IsOrphan/IsSelected/IsRoyal）；根按 Tier→Generation→Id，子按同级排序；选中节点所在树整组置顶；父宗缺失作失宗根，父子成环不死循环。 |
| 页面 | 新增 `Code/UI/ClanTreeWindow.cs`：遮罩 + 原版 `ScrollWindow._bg_rect` 九宫格边框 + 标题条 + 关闭/「回到本宗」+ 摘要行 + 自建 `ClanScrollList`。每行 48px：缩进/竖线/横线、左缘金色选中条、「大宗/小宗」badge、族名（本宗/君统后缀）、第二行「始祖 X · 宗子 Y · N 人」、右侧 GPS 图钉打开该氏族页。 |
| 汇总 | 摘要 `大宗 {0} · 小宗 {1} · 共 {2} 族`；失宗根计入小宗；空数据只显示「尚无氏族记录」。 |
| 交互 | Esc / 切族 / 原窗口失活自动关闭；「回到本宗」按行位置滚回当前氏族；点图钉先关浮层再打开该氏族页，避免遮罩压住面板。 |
| 统计行 | `Code/Patches/ClanWindowTabPatch.cs` 复用 `StatsWindow.showStatRow` 反射签名，行名 `cn_clan_tree_entry`，图标 `iconClanList`；重复调用先查重，不叠行。 |
| 文案 | `Locales/ch.json`、`cz.json` 各加 16 键：tab/title/close/locate/summary/empty/hint/unknown/root/branch/selected/royal/missing/detail/no_chief/orphan。 |
| 用例 | `Tools/sim/ClanTreeModelSim.cs` 21 条：大宗置顶、长支/长孙支顺序、深度、本宗标记、父宗缺失失宗根、成环不死循环、选中树优先、同辈代次排序、大宗先于小宗、空表。 |
| 验证 | 整树编译 0 error / 0 warning；推演 682 通过 / 0 失败（原 661，+21）；账本 20 用例 326 断言 0 失败；资源 437/42/604；**未实机验收，须重启游戏重编 DLL** |

### 4.18 宗法宪法整合：判定收归一层（同日再追加）

| 项 | 内容 |
|---|---|
| 起因 | 用户 m04259 附来《宗法宪法顶层整合实施计划》。问题不是某条规则写错，而是同一条规则在五六个补丁里各写一遍，口径互相打架。 |
| 结构 | 纯宪法 `PatriarchalTypes`/`PatriarchalConstitution`/`GenealogyRepository`（不引用 Unity）→ 证据 `GenealogyArchive` → 适配 `PatriarchalContextResolver` → 门面 `PatriarchalSystem` → Harmony 边界 `Code/Patches/*`（只转发、填 `__result`、写回）。 |
| 氏族立族 | `ClanFoundingPatch` 删 `LineageRuleCore.DecideClanFounding` 与 `sex_matches`，改调 `PatriarchalSystem.EvaluateClanFounding(actor, origin, branch)`；`JoinOrigin`/`JoinBranch` 允许女性，`FoundNew`/`FoundSubline` 必须合资格男性，`Reject` 不找替身。 |
| 收族 | `ClanLineagePatch.CollectFounderLine` / `RecruitKin` 改走 `GenealogyArchive.LegalDescendants(founder, descent, 3)`：父系下女儿入族、不沿女儿下收；母系镜像；查不到的节点记日志、不强行入族、不阻塞建族。`MAX_RECRUIT` 改读 `PatriarchalSystem.MaxRecruit`。 |
| 宗祧 | `ClanSuccessionPatch.pick_next_chief` 只剩三行：空判 → `TrySelectClanChief(clan, exclude, out chief)` → 填 `__result`。皇家宗主=国王由门面判；普通族出示始祖证明；无合格者返回 true 交原版 `getNextChief`。 |
| 分宗 | `ClanBranchSplitPatch.on_chief_set` 只剩「只处理就任 + `PatriarchalSystem.TrySplitBranches(clan)`」。世数用 `GenealogyProof.DownDepth`，迁全部合法后代（`ClanBranchPlanner` 算名额），`newClan` 失败不动人。 |
| 配置单源 | `PatriarchalConfig` 新增 `NormalizeSurnameOnClanJoin`、`DisableShatteredCrown`、族规模 24/48/96/48；`PatriarchalSystem` 暴露门面属性，`Code/Patches` 里 `LineageRules.` 代码引用清零。 |
| 旧实现退场 | `LineageRanker` 从 199 行删到 42 行，只留 `ToSuccessionCandidate`；`LineageRuleCore` 的 `PickId`/`DecideClanFounding`/`PickFallbackId`/`ShouldSplitBranch` 标 `[Obsolete]`（历史推演用例加 `#pragma warning disable 0618`）；`ExtinctionFinder` 已是薄包装。 |
| 守门 | 新增 `Tools/scripts/check-lineage-architecture.ps1`（六项：补丁禁旧引擎符号、禁代立/旧开关、分宗禁 `IsDescendantOf`/`depth < 4`/`created_time`、纯逻辑层禁 Unity 类型、补丁必须调门面、`DataS` 键必须已声明），挂进 `run-checks.ps1`。已用探针文件验证能失败（2 条、退出 1），探针已删。 |
| 规范文档 | `docs/SUCCESSION_SPEC.md`、`docs/CLAN_SPEC.md` 整篇按宪法重写；`DECISIONS.md` 新增 D36 并给 D20–D22 加「已被 D36 取代（部分）」标注；`BACKLOG.md` 改写 N12/N13/N16、新增 U28。 |
| 用例 | 新增 `Tools/sim/ClanLineageSim.cs` 17 条：女性可归宗/不得新立/不得为小宗始祖/可入别支、父系收女不收女之子女、母系镜像、只收三代、证明深度不受全局 generation 影响、五服分宗与名额、`ClanBranchPlanner` 名额三例。 |
| 验证 | 整树编译 0 error / 0 warning；推演 **702 通过 / 0 失败**；账本 20 用例 / 326 断言 0 失败；资源 437/42/604；双语 93 键；架构守门 0 违例。**未实机验收，须重启游戏重编 DLL** |

---

### 4.19 大宗小宗改为中心发散思维导图 + 宗子表关系列 + 页签崩溃（同日再追加）

| 项 | 内容 |
|---|---|
| 起因 | 用户 m05184：① 大宗小宗页不要全图总览，要「由一个中心向外发散」的思维导图，能看出从属关系；② 历任宗子表头加「与前任关系」；③ 实机测试时游戏崩溃，附 `Player.log` / `error_2026_11_05_10_59_11.log`。 |
| 布局 | 新增 `Code/UI/ClanTreeRadialLayout.cs`（纯逻辑，不引用 Unity）：本宗在中心；祖先链沿正上方（270°）；本宗后代向下扇面（90°）；祖先各支其余子女在两侧交替；环半径按 `max(上一环+RingGap, MinArc/最小角)` 计算，单节点环不撑半径。失宗根、`parent_clan_id` 成环、选中族不存在分别退到最小根/断环/最小根，未覆盖节点放最外圈。 |
| 页面 | 重写 `Code/UI/ClanTreeWindow.cs`（535→950 行）：整屏自绘浮层，中心大卡 210×96、普通卡 158×72；祖先边为金色直线，后代边为二次贝塞尔；拖动平移、滚轮/双指缩放、点卡片换中心、「回到本宗」「全图」、GPS 图钉打开氏族页。空数据显「尚无氏族记录」；焦点失效时把 `_focusId` 同步到布局中心。 |
| 数据 | `Code/UI/ClanTreeModel.cs` 只增 `ClanTreeAdjacency` / `CollectComponent` / `Compare`：双向 BFS 取本宗连通树，visited 防环；旧 `Build()` 扁平 DFS 顺序与 `Tools/sim/ClanTreeModelSim` 断言原样保留。 |
| 关系列 | `Code/UI/ClanHistoryTab.cs` 历任宗子表在表头加「与前任关系」，每行从 `DataS.chief_relations` 流水读关系词；缺流水时首任显示「首任」，其余显示「—」；关系列定宽不随窄窗缩，姓名列可截断。 |
| 崩溃根因 | 页签注入的复用路径 `TryUseHiddenTab` 绕过了 `CloneTab` 的 `SanitizeTabObject`：`ConfigureTab` 直接激活原版隐藏页签，继承来的 `DragOrderElement.Start` 重复挂 Canvas（日志 `Can't add component 'Canvas' to cn_clan_history_tab`），继承来的 `LocalizedText` key 为 null，`Start` 调 `LocalizedTextManager.getText(null)` 抛 `ArgumentNullException`，异常穿过 `MapBox.Update` 后每帧 NRE，整局卡死。 |
| 崩溃修法 | `ClanHistoryTab.ConfigureTab` 与 `KingdomLineageTab.ConfigureTab` 都在 `SetActive(true)` 之前调用 `ClanLineageCanvas.SanitizeTabObject(pTab.gameObject)`；该函数先关对象，销毁 `DragOrderElement`，对 key 空/null/`??????` 的 `LocalizedText` 置 `autoField=false`/`enabled=false` 并销毁。克隆路径原本已调用，现在两条路径都在激活前清理。 |
| 用例 | 复用 `Tools/sim/ClanTreeModelSim.cs` 21 条（大宗置顶、长支/长孙支、深度、本宗、失宗根、成环、选中树优先、同辈代次、大宗先于小宗、空表）；布局器另用仓库外临时工程跑三层树/12 子/8 级链/选中缺失/成环五场景，无节点丢失、无悬空边、无同环重叠。 |
| 验证 | 整树编译 0 error / 0 warning；推演 **702 通过 / 0 失败**；账本 20 用例 / 326 断言 0 失败；资源 437/42/604；架构守门 0 违例；`git diff --check` 干净。**未实机验收，须重启游戏重编 DLL** |

### 4.20 大宗小宗页视觉向原版靠拢 + 图钉改开氏族页（同日再追加）

| 项 | 内容 |
|---|---|
| 起因 | 用户 m05577：「思维导图做的还行，就是整体的UI风格和原版差别有点大。还有点击定位，为什么会点击定位到宗子身上？应该是直接跳转到相应的氏族页面。」 |
| 卡片材质 | `ClanTreeWindow.CardSkin()` 取 `Resources.Load<KeyValueField>("ui/KeyValueFieldStats")` 的根 `Image.sprite` 作九宫格底，与统计页同一套 prefab；加载失败退回纯色。 |
| 卡片配色 | 按卡片所属氏族 `World.world.clans.get(id).getColor()` 取原生 `ColorAsset`：底色 `Color.Lerp(getColorMain(), 深棕(0.07,0.06,0.05), 焦点 0.18 / 普通 0.32)`（alpha 0.98/0.94），标题与细节用 `getColorText()`（明细行同色 0.78）；无氏族或无颜色时退回漆色与 `TextColor`。 |
| 轮廓 | 保留焦点金 2px、本宗金 0.85、大宗金 0.55、失宗灰 0.60、普通黑 0.45；不再用统一深漆底盖住氏族色。 |
| 图钉语义 | 从「打开宗子人物面板」改为「打开该卡片所属氏族的原版氏族页」：`OpenClanPage(id)` → `Clan target = World.world.clans.get(id)` 空判 → `Close()` → `SelectedMetas.selected_clan = target` → `ScrollWindow.showWindow("clan")`。与原生 `SelectedClan.openPeopleTab` 同一条窗口路径，先关浮层避免遮罩压住面板。 |
| 图钉覆盖 | 每张卡都显示图钉（原先只有有宗子的卡才有），闭包传氏族 id；`Open` 不再接收 `Action<long> openActor` 参数。`ClanHistoryTab` 的宗子姓名点击仍走原 `OpenActor` 人物页，语义不变。 |
| 其它视觉 | 标题 15 号金色；viewport 底色 alpha 0.28；祖先连线金 `(0.95,0.82,0.55,0.55)`、后代连线中性灰 `(0.86,0.86,0.86,0.34)`；页脚提示改「…图钉打开氏族页」。 |
| 文案 | `Locales/ch.json`、`cz.json` 的 `cn_clan_tree_hint` 改为「圖釘打開氏族頁」/「图钉打开氏族页」。 |
| 验证 | 整树编译 0 error / 0 warning；推演 702 通过 / 0 失败；账本 20 用例 / 326 断言 0 失败；资源 437/42/604；架构守门 0 违例。**未实机验收，须重启游戏重编 DLL** |

### 4.21 君统不立女（C21）+ UI 规范 + 性能预算（2026-11-05 追加）

| 项 | 内容 |
|---|---|
| 起因 | 用户 m05158：「君统也不许女……我们可以确定一个 UI 的设计原则和高标准和所需要取用的材料的地方了……性能优化也应该早点做吧」。 |
| 宪法 | docs/PATRIARCHAL_CONSTITUTION.md 升 **v1.1**：新增 **C21 君统不立女**（父系只传男、母系镜像只传女；无本性别则过继 → 旁支 → 城主摄政 → 国除；C8 的异性承接只在宗祧保留；精灵平权暂不受约束）；新增 11.7 修订说明（含 save11 三重漂移证据、实现契约、旧档不回写、待补测试）；附录 A/B 与术语「临时执政」同步改写。 |
| 计划 | docs/superpowers/plans/2026-11-05-clan-registry-and-royal-chronicle.md 的「待拍板第 1 条」改为**已定：禁**，契约基线第 2 条与条文表加入 C21。 |
| UI 规范 | 新增 docs/UI_DESIGN_SYSTEM.md（v1.0）：五原则、色板 token、T1–T4 字号、间距栅格、组件库表、素材三路径（含 15 条已核实 ui/Icons 语义、prefab-only 克隆法、UnityPy 解包配方）、窗口层级、文案规则、十禁则、十四项验收、五页迁移顺序。 |
| 性能 | 新增 docs/superpowers/plans/2026-11-05-performance-budget.md（v1.0）：60fps 目标与预算表、三条测量通道、H1–H13 热点（全部定位到文件与行）、P0–P7 任务、写码硬规矩、风险表、待填基准表。 |
| 后续 | 当时未做的两件已在同日补上（见 ### 4.22）：门面排除异性 + 补丁 veto + 5 条新用例；性能 P0 埋点。`ApplyProvisionalHeir` 补血亲证明（C19）仍待做。 |
| 验证 | 本轮只改文档，未跑 run-checks（上一轮 702/326/437-42-604/守门 0 违例仍有效）；代码改动待实现时同批复跑。 |

### 4.22 P0 性能埋点 + C21 的原版否决（2026-11-05 追加）

| 项 | 内容 |
|---|---|
| 起因 | 用户 m05306：「P0 埋点 + C21 的原版否决」。 |
| 埋点 | 新增 `Code/Diagnostics/PerfProbe.cs`：`Measure(name)` 返回 struct 作用域，`using` 包裹即计时，关闭时只花一次 bool 判断、零分配；嵌套由 `_depth` 兜住（内层不重启秒表，其耗时算进外层）。每 100 次或单次 > 5ms 打一行 `[CN_PERF] name last= avg= max= n=` 到 Player.log。开关是新加的 `LineageRules.PERF_LOG`（**必须是 static readonly，不能是 const**——const 会被折成「无法访问的代码」触发 CS0162，而本项目要求 0 warning）。 |
| 埋点位置 | `AgeHook`（`ActorAgeNamePatch.Actor_UpdateAge_Postfix`，每年每人，H1）、`ClanFounding`（`ClanFoundingPatch.on_update_age`，H2）、`KingSelect` / `LeaderSelect`（`KingdomSuccessionPatch` 两个 prefix 内的门面调用）、`Extinction`（`PatriarchalSystem.TryExtinction` 里的 `ExtinctionFinder.Pick`，H9/H11）、`Prove` 与 `LineageDescendants` 与 `LedgerLoad` / `LedgerSave`（`GenealogyArchive`，H10/H13）。`GenealogyArchive.Reset` 同时清空统计。 |
| C21 否决 | `KingdomSuccessionPatch` 给 `SuccessionTool.getKingFromRoyalClan` 加 **postfix** `veto_female_king`：选出的人若与王国法度性别不符（`PatriarchalSystem.ResolveKingdomGender` + `SexMatchesLaw`），置 `__result = null` 并打 `[CN_Lineage] 君统不立女` 日志。置空安全——反编译确认 `KingdomBehCheckKing.findKingFromRoyalClan` 与 `execute` 都把 null 当「没人可继」，随后走 `getKingFromLeaders` 或「单城首府 leader 即位」，多城则裂国。城主层不设性别门（临时执政，C21 允许）。 |
| 新入口 | `PatriarchalSystem.ResolveKingdomGender(Kingdom, Actor)`（internal，包私有的 `ResolveLaws`），避免补丁自己读文化重算一遍法度。 |
| 验证 | `run-checks.ps1` 退出 0：整树 build 0 error / 0 warning；推演 **704 通过 / 0 失败**；账本 20 用例 326 断言 0 失败；资源 437/42/604；架构守门 **0 违例**。**未实机**（PERF_LOG 默认 false，本轮不产生任何运行期日志）。 |

### 4.23 NML 全部模组消失：模组目录里的 `nul` 保留名（2026-11-05 环境排障）

- **起因**：用户 m05943：「我的模组加载器怎么直接不运作了，打开游戏无法加载模组，所有模组都消失，重新核查一下」。
- **现象**：NML 1.2.1.1 本身加载成功（`Player.log` 64–506 行），`ForceLoadMods` 也成功触发 `Initialize()`；但模组列表为空，游戏仍继续生成世界。
- **根因**：模组根目录存在 Windows 保留设备名文件 `nul`。`ModInfoUtils.getModNewestUpdateTimestamp` 用 `new FileInfo(...).CreationTimeUtc` 枚举文件时对它抛 `System.IO.IOException: 参数错误`；`TaskReplicator` 的 `stopOnFirstFailure` 取消整批 `CompileModNodes`，所以所有模组一起不加载。
- **关键日志**：`C:/Users/lz/AppData/LocalLow/mkarpenko/WorldBox/Player.log` 522–582 行：`System.AggregateException: One or more errors occurred. (参数错误。 : '...\全文明...\全文明...\nul')`；栈含 `getModNewestUpdateTimestamp` → `doesModNeedRecompile` → `CompileModFromSource` → `CompileNodeInSession` → `CompileModNodes` → `WorldBoxMod.Update`。
- **现场**：两处 `nul`：内层模组根 `E:/Game/WorldBox.God.Simulator/Mods/全文明种族版中文名v2.0（风格切换版）手机可用/全文明种族版中文名v2.0（风格切换版）手机可用/nul`（64 B，`taskkill` 错误输出）、外层包装目录 `E:/Game/WorldBox.God.Simulator/Mods/全文明种族版中文名v2.0（风格切换版）手机可用/nul`（165 B，`dir` 错误输出）。均为 Git Bash 将 `nul` 当普通文件名重定向产生，不是模组代码生成。
- **修法**：普通 `del` / `Remove-Item` 对保留名无效；用 `\\?\` 扩展路径删除。删除后递归扫描整个 `Mods`，保留名文件 0 个；PowerShell 对模组目录 869 个文件逐个读 `CreationTimeUtc` 无异常。
- **旁证**：`Player.log` 519 行：旧目录 `Mods/全文文明...` 没有 `mod.json`，NML 已跳过，不是本次原因。
- **验证边界**：未启动游戏；需要重启游戏让 NML 重新编译。若仍为空，先看最新 `Player.log` 是否还有 `getModNewestUpdateTimestamp` 异常或其他模组目录的保留名。
- **防复发**：Git Bash 重定向用 `/dev/null`，不要用 `>nul`；模组目录不得出现 `nul`/`con`/`aux`/`prn`/`com1-9`/`lpt1-9`。

---

### 4.24 UI 组件库第一包：令牌、原语、页签收进 Kit（W1-1，2026-11-05）

| 项 | 内容 |
|---|---|
| 起因 | 用户 m05425：「既然要建立高标准，那其他的 UI 必然也要进行改造了」，并要求把 UI 与性能合成一条统筹路线；拍板顺序「W1→W2→W3：先抽组件库，再让本纪落地」，允许改 `ClanPanelUi` 签名但必须绞杀式分两包、中间态可编译。 |
| 新增 | `Code/UI/Kit/UiPalette.cs`（色 12 / 字号 4 / 行高 7 / 间距 8 / 控件 7 / 三套 ColorBlock）；`Code/UI/Kit/UiKit.cs`（Hairline、Plate、Label、AnchoredText、Column、Clear、AnchorTopLeft、TopLeft、Years）；`Code/UI/Kit/UiTabs.cs`（CreateRow / Add / Place / ApplyLook）。 |
| 迁移 | `ClanPanelUi` 退为门面：旧签名原样保留、实现转调 Kit、色常量改成 `UiPalette.*` 别名，只有 `Row()`（`Resources.Load("ui/KeyValueFieldStats")`）留本地。`ClanHistoryTab` 三个页签改 `UiTabs.CreateRow` + 三次 `UiTabs.Add`（按钮名仍是 `cn_history_list_button` / `cn_history_tree_button` / `cn_clan_tree_button`，供 `BindExisting` 按名字找回），删掉 `MakeSwitchButton` / `PlaceSwitch` / `ApplySwitchLook` 与本地 `PlaceTopLeft`。 |
| 等价性 | 视觉、尺寸、文案一律未改；`Label` 仍是 `Wrap + Truncate`（规范要求 `Overflow`），这条偏差留到 W4 逐页验证，不混进抽取包。 |
| 坑 | ① `ColorBlock` 在 `UnityEngine.UI`，`UiPalette` 少写这个 using 就 CS0246（一次报 3 个）；② 新建 RectTransform 默认锚在父级中心，`UiTabs.Place` 必须显式 `AnchorTopLeft`，否则页签跑到行中间——编译器不报。 |
| 验证 | build 整树 0 error / 0 warning；推演 **704** 通过 / 0 失败；账本 20 用例 / 326 断言；资源 437/42/604；双语 93 键；架构守门 0 违例。**未实机**。 |
| 下一步 | W1-2：抽 `UiTable`（表头 / 页脚 / 分隔线 / 两行行 / 列头）并迁移传承核查页；W4 再逐页把调用点从门面换到 Kit。 |

---


### 4.25 账本 v5：年号、庙号、谥号与编年（W2 数据层，2026-11-05）

| 项 | 内容 |
| --- | --- |
| 起因 | 用户 m05582：本纪样式稿里的卷首统计、逐年事件、庙号谥号年号都没有数据支撑，「先把数据做了再谈样式」 |
| 新增 | `Code/Debug/ReignEvent.cs`（year/kind/text，文本在发生时写定）；`Code/Debug/ReignTitling.cs`（`NextEra` / `Temple` / `Posthumous` / `Grant` / `AddWarEvent` / `Regnal`） |
| 数据 | `ReignRecord` 增 `temple` 与 `events`；账本 v4 → **v5**；`RecordAccession` 调 `Grant`（新君年号庙号 + 上一任谥号）；`RecordWarOutcome` 追加战事事件并取对手名 |
| 规则 | 年号两字、定序枚举、同国唯一；庙号：太祖/太宗/中宗/旁支世宗一系/直系世宗高宗轮转；谥号按疆域、战事、人口、在位长短分档，判据 `posthumousReason` 与谥号同存 |
| 导出 | `LineageReport.Export` 新增「本纪（编年）」段：在位区间 + 御名 + 年号 + 名号，下附谥法与逐年事件 |
| 用例 | `Tools/ledger-sim/TitlingCases.cs` 5 条（年号唯一与确定性 / 庙号五分支 / 谥号八分支 / 交接写回上一任 / 战事事件文本），账本 20 → **25 用例 / 372 断言** |
| 坑 | ① 账本 sim 的 `Program` 原本不是 `partial`，加用例文件后报 CS0260；② 用例签名必须是 `Action<string>`（要吃 folder 参数）；③ GameStubs 的 `War` 缺 `getMainAttacker/getMainDefender`；④ 三条旧用例把版本号写死成 4，v5 后必须同步 |
| 验证 | build 整树 0 error / 0 warning；推演 704；账本 25 用例 372 断言；资源 437/42/604；架构 0 违例。**未实机** |

### 4.26 谥号公式化：八项事功、四族字库、52 个谥字（2026-11-05）

| 项 | 内容 |
| --- | --- |
| 起因 | 用户 m05710：「设计的太简单了吧，字库也不够多吧，现在在位期间的评价只简单的弄了领土数量，人口数量和战争三个来评价。应该搞一个公式啊」 |
| 新增 | `Code/Debug/ReignScore.cs`：`ReignMetrics`（八项事功）、`ReignVerdict`（功德/档位/族/判据）、`ReignScore.Evaluate/Pick/Explain`、52 字表驱动字库 |
| 公式 | `merit = 50 + 20·疆 + 14·民 + 16·战 + 6·损 + 6·德 + 4·久 + 3·和 − 12·灾`，夹在 0..100；≥66 上谥、≥42 中谥、其余下谥；天灾 ≥0.5、继统 ≤−0.5、在位 ≤2 年且功德 <60 三条否决直接下谥 |
| 字库 | 上谥 35 / 中谥 7 / 下谥 10，共 **52** 字；每字带谥法解原文、八维权重、所属族（武功 / 文治 / 守成 / 失德） |
| 选字 | 先按事功定族，再在族内取「权重 × 事功」点积最大者；德、久参与点积前先减常态基准（−0.8 / −0.5），避免长寿君主一律谥「文」 |
| 接改 | `ReignTitling.Posthumous` 改为调 `ReignScore.Evaluate → Pick → Explain`；失载仍直接给「平」并写明「疆域战事失载，依例称平」；年号池扩到 24×24、旁支庙号扩到 15 个 |
| 判据 | `Explain` 写全八项与功德分（如「谥法「克定祸乱曰武」；功德 83（疆 0.40，民 0.50，战 0.55…），在位 30 年。」），与谥号一起进存档 |
| 用例 | `Tools/ledger-sim/TitlingCases.cs` 谥号用例重写为 17 条断言（武 / 襄 / 无战之襄 / 败绩下谥 / 户口腰斩下谥 / 文 / 平 / 殇 / 失载 / 字库 ≥52 / 三档都有字 / 功德随疆域单调 / 定谥可复现），账本 **25 用例 / 372 → 377 断言** |
| 坑 | ① 第一版全字库直接点积，所有场景都判「文」（德、久 是每位长寿君主都有的免费正分）→ 改为基准化 + 先分族；② `KinDegree` 在 `Chinese_Name.utils`，`ReignScore` 在 `Chinese_Name.debug`，漏 `using` 报 5 处 CS0103；③ 账本把亲等存成 `int`，`switch` 前必须 `(KinDegree)` 强转，否则 CS0266；④ 用 PowerShell/python 混写源码会把中文写成 GBK，C# 按 UTF-8 读成乱码——新增文件一律走 `tools.write` |
| 验证 | build 整树 0 error / 0 warning；推演 704 通过 / 0 失败；账本 25 用例 377 断言 0 失败；资源 437/42/604；架构 0 违例。**未实机，须重启游戏才重编 DLL** |

### 4.27 诸侯王称「王」、谥用双谥、字库改从《谥法解》（2026-11-05）

| 项 | 内容 |
| --- | --- |
| 起因 | 用户 m05879：「大家都是诸侯王，那就定王吧，不要定皇。改元暂时不要做。谥号需要上双谥号，你需要收集历史资料和历史上曾出现过的……感觉像乱编的」 |
| 王号 | `ReignTitling.Regnal` 收尾由「皇帝」改「王」——本作没有政体/国体设定，机制里各国君主都是 king，称皇帝等于凭空加一级。新读法「太祖昭襄王」「太祖孝武王」 |
| 改元 | 不做。一任一号，只在该任即位时发一次；代码里没有留半成品开关 |
| 字库 | `PosthumousWord` 91 条（上谥武功 9 / 文治 48 / 守成 6 / 中谥 13 / 下谥 16），每字带《逸周书·谥法解》原文与八维权重。上一版 52 字里「敏」「哲」「素」「惑」「昏」查无经典出处，已全部删除 |
| 双谥 | `PosthumousPair` 25 条，整条带出处：武灵(赵武灵王)、昭襄(秦昭襄王)、庄襄(秦庄襄王)、威烈(周威烈王)、孝武(汉武帝)、武成、昭烈、光武、惠文、孝文、孝宣、孝昭、孝成、孝元、桓惠、安釐、景湣、孝景、贞定、慎靓、考烈、顷襄、悼襄、孝平、孝哀 |
| 为何不自由拼 | 「主字 + 副字」自由组合会造出史书里没有的「敏哲」「昭敏」，正是用户嫌没底蕴的根源。战国两汉的双谥有限且可枚举，宁可只有 25 条也不造第 26 条假的 |
| 门槛 | `Gate` 给每条双谥绑史实准入条件（光武须继统 ≤0.2；昭襄/孝武须疆域 ≥0.4 且战功 ≥0.3；武灵/威烈须战功 ≥0.4；孝文/孝景须户口 ≥0.25 且和戎 ≥0.3；安釐/贞定须和戎 ≥0.5；顷襄/悼襄须有疆无战；孝哀须天灾 ≥0.2）。只按权重点积会让「光武」盖住所有武功之主 |
| 下谥 | 一律单字（周厉王、隋炀帝、汉灵帝都是单字），在位一两年又无功德者仍给「殇」 |
| 判据 | `Explain(verdict, phrase, source)` 写「谥法「辟地有德曰襄；昭德有劳曰昭」（双谥出典：秦昭襄王）；功德 87（…），在位 30 年。」出处可回溯 |
| 用例 | `Tools/ledger-sim/TitlingCases.cs` 谥号用例重写：孝武（断言含「汉武帝」）、昭襄（含「秦昭襄王」）、武成、孝文、和、殇、败绩单字、字库 ≥90 字 / ≥20 双谥、名号 `太祖孝武王` 且以「王」结尾；账本 25 用例 **381** 断言 |
| 坑 | ① 双谥若不设门槛，「光武」权重全面，开疆之主全被判中兴；② 谥字/谥法解是中文数据，不进 Locales（键数仍 93）；③ 长文档追加不能 read 全文再 write（CRLF 丢失、anchor 失配），改用 python 追加模式 |
| 验证 | build 整树 0 error / 0 warning；推演 704 通过 / 0 失败；账本 25 用例 381 断言 0 失败；资源 437/42/604；架构 0 违例。**未实机，须重启游戏才重编 DLL** |
| 下一步 | W3 本纪窗口（把名号、编年、判据搬进整屏窗口）；W1-2 抽 UiTable 迁移传承核查页 |

### 4.28 庙号一朝不重、谥号改「派生双谥」（2026-11-05）

| 项 | 内容 |
| --- | --- |
| 起因 | 用户 m06060：「庙号你搞得也太随便了吧，世宗和高宗轮转……还有谥号你整多一点啊……把前后字拆开，保证这些前后字在随机搭配时都能产生还不错的效果」 |
| 庙号 | 改成「本朝第一个空位」。四张按偏好排序的字池：`FounderTemples`（太祖/高祖/烈祖/显祖/圣祖/成祖）、`RestoredTemples`、`SecondTemples`、`DirectTemples` 48、`CollateralTemples` 48；`Temple(record, usedTemples)` 按继统选池 + `FirstFree` 取未用者；给上一任补庙号也走同一张 used 表 |
| 为何改 | 旧做法 `generation % 2` 只有两个值，八世王朝必出四个世宗。庙号是「这一朝第几个某某宗」，不是「第几代」的函数 |
| 谥号三层 | ① `Words` 单谥 93 条（全部有《逸周书·谥法解》原文）；② `Pairs` 有典双谥 25 条（带史书出处）；③ 派生双谥 = 前缀字 + 主评字，`CombinationCount` = 1165 |
| 前缀白名单 | `MartialPrefixes` 29 字配武襄桓庄威烈翼；`CivilPrefixes` 18 字配文治；`CivilPrefixesForWen` 12 字（去掉武襄烈威庄桓，避免「武文」）；`SteadyPrefixes` 26 字配守成；**中谥只允许「孝」**（汉制帝谥统冠孝字）；**下谥不派生** |
| 灾异字门槛 | `CalamityWords`（湣愍哀悼隐冲声绍殇怀）须 `disaster >= 0.15` 或 `years <= 6` 或 `legitimacy <= -0.3` 或 `people <= -0.3`；不合者进 `deferred` 排最后 |
| 温和退路 | 中谥档字少，用尽会掉进灾异字 → 正常候选后追加 `MildFallback`（安定静简夷靓），保证第 12 个平庸君主读作「孝静」而不是「孝湣」 |
| 三遍扫描 | pass0 主评字本朝未用；pass1 允许重复主评但按 `OrderBySuffixCount` 升序轮转（否则连出「昭安昭静昭定昭靓」）；pass2 才放宽到灾异字 |
| 族判定 | 旧 `HasFamily` 用「双谥里出现过该字」推断，导致中谥档被误判为空、满屏「平」；改 `HasWordFamily(grade, family)` 直查字库 |
| 实测 | `--dump-names` 打印四类君主各 12 位：48 位君主 **47 个不同谥号、重号 0**；可选名号 1165。战功 孝武/武灵/昭襄/庄襄/威烈/光武…；文治 孝平/孝靖/孝顷/孝和…；守成 孝夷/孝简/昭安/昭静…；失德 丑/抗/厉/刺/躁/荒/炀/缪/戾/丁/携 |
| 工具 | `Tools/ledger-sim/NameDump.cs`（`--dump-names`），输出 `names.txt`（UTF-8 无 BOM，控制台 GBK 会乱码），临时产物不入库 |
| 用例 | 新增 `TitlingNeverRepeatsInsideDynasty`（40 任旁支，庙号/谥号各自不重）与 `TitlingDerivedPairsAreReadable`（`CombinationCount >= 800`、占掉六个有典双谥后须给两字派生号、两字都在字库、判据含「；」且无出处）；账本 **27 用例 / 550 断言** |
| 坑 | ① 缺 `using System.Collections.Generic;` 报 CS0246；② 缺「德」字时派生判据出现空串「谥法「；在国逢难曰湣…」」；③ 「湣」原落 default → 判成文治，和平君主满屏「湣」；④ 控制台 GBK，dump 必须写 UTF-8 文件 |
| 验证 | build 整树 0 error / 0 warning；推演 704 通过 / 0 失败；账本 27 用例 550 断言 0 失败；资源 437/42/604；架构 0 违例。**未实机，须重启游戏才重编 DLL** |
| 下一步 | W3 本纪窗口；W1-2 抽 UiTable 迁移传承核查页 |

### 4.29 国号：开国取都城、改朝取族姓（2026-11-05）

| 项 | 内容 |
| --- | --- |
| 起因 | 用户 m06321：「你还没有解决国号的问题吧，如何确定它是什么国呢？不是所有的国家名字都是单字啊」 |
| 此前状况 | 账本里没有国号：`KingdomLedger` 只有 `kingdomId`/`name`/`records`；游戏国名是 `{国名}{后缀}` 的多字串（琉璃甸国、金狼庭国、黑水靺鞨国、辉焰联邦） |
| 新文件 | `Code/Debug/RealmName.cs`：`Derive(bool 改朝, string 都城, string 国名, string 族姓)`、`FromName`、`FromSurname`、`Strip`（最多两轮、绝不剥空）、`IsTitleChar` |
| 四级规则 | 开国取都城 → 同朝继位沿用 → 改朝取新君族姓（陈、齐之例）→ 全无字取「新」（王莽之例） |
| 截两字 | 史书国号上限两字（汉/唐单字，北魏/南唐两字）；剥通名（都护府/王朝/帝国/王国/公国/汗国/联邦/自治领/伯爵领/亲王国/国/朝）后取前两字；开头「大」仅在超两字时去掉；两字里还剩通名单字则取首字（擎国邦 → 擎） |
| 接入点 | `LineageLedger.RecordAccession`：`usurped = previous != null && pPrevId >= 0 && kinship.known && !kinship.related`，然后 `realm = 同朝 ? previous.realm : RealmName.Derive(...)`；新增 `CapitalName`（`pKingdom.capital.name`，取不到返 null）与 `ClanSurname`（`KinUtils.GetClanSurname`） |
| 账本 | v5 → **v6**（`ReignRecord.realm`）；旧档字段缺失按空串，界面/导出显示「—」 |
| 报告 | `LedgerRow.realm`、`LedgerSummary.realm`；导出抬头加「国号：」，本纪段按国号变化插 `── 国 玄晶 ──` 分段 |
| 实测 | 新增 `--dump-realms`：`word_libraries` 全部国名 + 国名×后缀共 **661002** 样本 → **4458** 个国号，字数分布 一字 30647 / 两字 630355 / **三字以上 0** |
| 用例 | `RealmNameFromNames`（18 条：剥通名、截两字、大唐保留、擎国邦→擎、族姓取首字、四级回退）+ `RealmNameFollowsDynasty`（9 条：开国取都城、父传子沿用、篡位换号、改朝从一世起、存读不丢） |
| 坑 | ① `Kingdom` 没有 `getName()`，只能 `pKingdom.name`；`City` 同（`NanoObject.name` 是 virtual）；② 模拟器 `GameStubs.cs` 的 `Kingdom` 原先没有 `capital`，补了 `City` 桩与 `KinUtils.GetClanSurname` 夹具；③ 只截两字会把「擎国邦」截成「擎国」，故补 `IsTitleChar` 再取首字 |
| 验证 | build 整树 0 error / 0 warning；推演 704 通过 / 0 失败；账本 29 用例 589 断言 0 失败；资源 437/42/604；架构 0 违例。**未实机，须重启游戏才重编 DLL** |
| 下一步 | W3 本纪窗口（把国号、庙号、谥号、编年搬进整屏窗口）；W1-2 抽 UiTable 迁移传承核查页 |

### 4.30 UI 第二轮：整屏壳 UiWindow、卡片三行、称谓分父母、宗法四档色（2026-11-05）

| 项 | 内容 |
| --- | --- |
| 起因 | 用户 m06733 要求所有样稿达到本纪那份的标准（卷面语言、不是平铺）；m06845「去掉所有朱印，其他的照做」 |
| 新文件 | `Code/UI/Kit/UiWindow.cs`（遮罩/九宫格/标题牌/关闭键/Esc 自关）、`Code/UI/Kit/ClanTierColor.cs`（四档语义色）、`Tools/sim/LineageRelationSim.cs` |
| 壳 | `UiWindow.Open(anchor, title, onClose)`；标题牌宽 `min(360, frameWidth-140)`；关闭键 54×22 在 `(frameWidth-62,5)`；内容 `(8,32)`。`ClanLineageWindow` 已接，`ClanTreeWindow` 待接 |
| 卡片 | 行距 29/45/57 → **26/43/56**（各留 1 缝）；姓名 `Overflow` + bestfit 5..9；右上角 9×9 性别图标（♀藕荷 / ♂天青），死者也显示 |
| 称谓 | `KinshipRules.AncestorName/DescendantName` 公开；`RelationTerm` 上溯 ≤32 步 / 下探 BFS，非直系写「旁支」；层标签改 `LineageTerms.LayerSpan` |
| 配色 | 本宗金/君统朱/大宗竹绿/小宗天青/失宗灰；`Of` 优先级 失宗>本宗>君统>大宗>小宗；卡片底压暗到 0.60/0.70，左带 3 单位原色条 |
| 朱印 | 样稿脚本删 `seal_at`；`UiPalette.Seal` 保留给「附卷/分宗」标记 |
| 坑 | ① `ClanTreeWindow` 在 `Chinese_Name.ui`、色板在 `Chinese_Name.ui.kit`，漏 using 直接 CS0246；② 推演工程没有 `Equal` 助手，字符串断言沿用 `Check(name, expr == "…")` 写法；③ 节点行距若不留缝，9 号字的行盒会压住下一行 |
| 验证 | build 整树 0/0；推演 **720 通过**；账本 29 用例 589 断言；资源 437/42/604；架构 0 违例；双语 93 键。未实机 |
| 下一步 | T4 只看此支、T5 轨道分配、T6 兄弟姐妹开关、T7 本纪窗口、T8 人物家谱、T10 世系图收尾 |

### 4.31 UI 第二轮收尾：只看此支、轨道分配、兄弟姐妹、本纪窗口、人物家谱（2026-11-05）

| 项 | 内容 |
| --- | --- |
| 起因 | 用户「继续，剩余项全部」；计划 `2026-11-05-lineage-ui-round2.md` 的 T4–T8 未做 |
| 新增 | `Code/Utils/BranchFilter.cs`、`LaneAllocator.cs`、`SiblingSet.cs`、`KinRelations.cs`、`ChronicleText.cs`；`Code/UI/ChronicleWindow.cs`、`KinWindow.cs`；`Code/Patches/KinWindowPatch.cs` |
| 改动 | `ClanLineageCanvas`（两个开关 + 单支/同胞状态行 + 轨道分配 + 同胞描边）、`UiWindow`（`OpenCard` 固定尺寸）、`KingdomLineageTab`（页脚加「本纪」入口）、`Locales` 各 +20 键 |
| 关键决定 | 单支 = 后代 ∪ 到始祖的父链，且**先 Filter 再 Collapse**；横线改区间贪心分轨（间距 6），废弃 `i%3` 三档；家谱入口挂原版 `UnitGenealogyElement.showContent` 而不是克隆图标（原版本就有家谱页）；本纪独立整屏、只读账本、不画印 |
| 测试 | 推演 784（+62）；账本 29 用例 / 589 断言；build 整树 0/0；资源 437/42/604；架构 0 违例；双语 121 键 |
| 下一步 | 实机验收本轮全部 UI（须重启游戏）；性能预算 P4 再看是否需要缓存轨道 |

### 4.32 重复 mod 副本：改完「毫无变化」的真凶（D46，2026-11-05）

| 项 | 内容 |
| --- | --- |
| 现象 | 用户重启后仍看不到新 UI；DLL 确实重编过（404480B，13:15:58Z） |
| 取证 | `Player.log` 第 520 行 `[NML]: Repeat Mod with 一米_中文名, Only load one of them`；DLL 里有 `ChronicleFeed` 却没有 `KinWindow/UiWindow` |
| 根因 | 并行 worktree `Mods/wb-chronicle/…` 也带 `mod.json`，GUID 相同，NML 递归扫 `Mods/` 只留一份，留了 worktree |
| 处置 | `git merge --no-ff feat/chronicle-data`；worktree 的 `mod.json` → `mod.json.disabled`（提交 `3e71988`）；新增 `Tools/scripts/check-mod-copies.ps1` 并挂为 `run-checks.ps1` 第一步；`Code/UI/KinWindow.cs` 的 mtime 推到 21:23:02 逼 NML 重编 |
| 验证 | `run-checks.ps1` 退出 0：`mod copies: OK (single copy)`；build 0/0；推演 784；账本 **55 用例 / 1425 断言**；双语 121 键 |
| 教训 | 并行 worktree 不得落在 `Mods/` 下；排查「没变化」先查「游戏编的是哪份源码」 |
### 4.33 编年数据分支验收与落盘合并窗口（D47，2026-11-05）

| 项 | 内容 |
| --- | --- |
| 起因 | 第二会话交付 `feat/chronicle-data`（编年六类 + 接管 WorldLog + 谥法庙号 + 导出器），请主线 review 后合并 |
| 验收 | 20 files / +2836 −11（多一行 `mod.json.disabled`）；禁改路径 0 命中；账本 version 仍 6；worktree 内 ledger-sim 55 用例 / 1425 断言、架构 0 违例 |
| 增补 | `FlushChronicle` 加 1.5 秒合并窗口（`CHRONICLE_FLUSH_INTERVAL_MS`），窗口内只标脏；`ChronicleFlushPending` / `ResetChronicleFlushClock` 两个 internal 钩子；新用例后账本 56 用例 / 1434 断言 |
| 口径 | D42 庙号池 48 → 62（直系、旁支各），全朝兜底 70，池尽跨池借实有庙号；D42 正文已同步 |
| 清理 | `git worktree remove Mods/wb-chronicle` + `prune`；分支保留 |
| 验证 | `run-checks.ps1` 退出 0：`mod-copies` OK、build 0/0、推演 784、账本 56/1434、资源 437/42/604、架构 0 违例、双语 121 |
| 下一步 | 实机四步冒烟（`CHRONICLE_TAKEOVER` 默认 false）；灾异入账需在触发处调 `ChronicleEvents.Register` |

### 4.34 家谱与浮层壳按样稿重做：世次栏、三行卡、纸纹与双层金线（D48，2026-11-05）

| 项 | 内容 |
| --- | --- |
| 起因 | 用户 m07687 看过实机图后说「你这UI有啥变化和你样稿有一点像的吗」——结构在、样式不在 |
| 根因一 | `UiKit.AnchoredText` 的 y 是 Unity 语义（正值朝上），家谱卡写 `3/15/25` 于是整行字飘到卡片上方；截图里「子 · -17–今」就是这样 |
| 修法 | `UiKit.TextAt`（y 向下）+ `UiKit.VLine`；`AnchoredText` 语义不动，避免改到老页面 |
| 壳 | `UiWindow` 加 64x64 静态纸纹（`RawImage` + `uvRect` 平铺，0.5 alpha）与双层金线（5 / 9 内缩，`Rule` / `RuleDim`） |
| 家谱版式 | 左 34 世次栏（曾祖/祖父/父/本世/子女）-> 卡 80x36 三行（名/生卒/身份·第 N 世）-> 夫妻横线、父子折线；同胞占两侧空位（<=2）、子女一行（<=3），超出进脚注 |
| 窗高 | 由行数算 `TitleHeight + 56 + 行数 x 54 + 54 + 8`，夹 320..560（旧版固定 564，空一大片） |
| 入口 | 「家谱」键从页签条移到 `ScrollWindow` 右下角，改名「展开家谱」——原来那枚贴着页签，像第二个「家谱」页签 |
| 文案 | 新增 9 键：`cn_kin_open_wide`、`cn_kin_children`、`cn_kin_siblings`、`cn_kin_ancestors`、`cn_kin_no_ancestors`、`cn_kin_more_siblings`、`cn_kin_father`、`cn_kin_mother`、`cn_kin_spouse`（ch/cz 各 130 键） |
| 验证 | build 整树 0/0；推演 784；账本 56 用例 1434 断言；资源 437/42/604；架构 0 违例。未实机，须重启游戏重编 DLL |
| 下一步 | 世系图、大宗小宗两扇窗接新版 `UiWindow` 壳后逐项对样稿（层标签位置、卡片三行、轨道色） |

### 4.35 节点卡卷面化：漆底、顶色条、1px 金线、方头像（D49，2026-11-05）

| 项 | 内容 |
| --- | --- |
| 起因 | 用户 m07798：游戏里要看到样稿的效果；演示图的圆头像要改方（原版立绘是方的） |
| 头像 | 游戏一直用原版 `UiUnitAvatarElement`（28 方形），圆是画稿的错；`m2a.card` 与 `m2b.K` 已改方形并补 1px 框，四张样稿重出 |
| 卡片 | 漆底 0.13/0.12/0.10/0.94（未知者 0.18/0.17/0.15/0.92）；顶 3 单位身份色条；四边 1px 发丝线；头像衬 30 单位方牌 + 1px 框 |
| 取色 | `ClanLineageNode.Position` 先算 accent（君统/选中金、同胞藕荷、城主银、宗子暗金、常人淡线），顶条 85%、边线 45%、头像框 70% |
| 弃用 | 不再拿 `Outline` 当边框（模糊，缩放到 0.6 变脏灰边）；Outline 只留作柔光 |
| 代价 | 每卡多 6 个 Image；一屏 40 卡时对象数上升，批量绘制留待后续 |
| 验证 | build 0/0；推演 784；账本 56 用例 1434 断言；资源 437/42/604；架构 0 违例；双语 130 键。未实机 |
| 下一步 | 左栏竖排层标签、底部图例脚注、工具区按钮的卷面化 |

### 4.36 框面自己画：程序化九宫格 + 世系图竖排层栏/图例/计数（D50，2026-11-05）

| 项 | 内容 |
| --- | --- |
| 起因 | 用户 m07879：「UI 几乎和完全没动一样……你不会照着做？」整屏浮层仍用原版九宫格，放大后四角云纹被拉直、中段成平色 |
| 新增 | Code/UI/Kit/UiChrome.cs：72x72 贴图 + Sprite.Create(border 24)，纸色底、2px 外框、inset 4 金线、圆角 7、四角刻线；pixelsPerUnit = 1（否则 24px 边框缩成 0.24 单位） |
| 改 | UiWindow.Build：优先 UiChrome.Frame() + Image.Type.Sliced，回退原版九宫格；纸纹层两条路都留，只在回退时补八根线；标题牌 360→380、标题字号 +2 |
| 改 | ClanLineageCanvas：层栏改竖排（Stack() 插换行，中文不能旋转）；视口下沿加 16 单位图例（五色块，窗宽≥420 才画）；状态行右端「第 {0} 世 · 共 {1} 人」；搜索框四边框线；节点姓名 9→10 |
| 键 | 双语 130 → 136（cn_lineage_count + 五个 cn_lineage_legend_*，ch 繁体、cz 简体） |
| 验证 | run-checks.ps1 退出 0：build 整树 0/0、推演 784、账本 56 用例 1434 断言、资源 437/42/604、架构 0、双语 136 |
| 待办 | 实机验收整屏世系图/家谱/本纪三窗的框面与图例；家谱卡仍是 80x36，下一步按样稿加高到三行 |
## 五、代码地图

| 文件 | 职责 | 挂接点 |
|---|---|---|
| `Constants/DataS.cs` | 全部自定义数据键 | — |
| `Constants/LineageRules.cs` | 开关、规模、五服阈值 | — |
| `Utils/LineageRuleCore.cs` | 继承排序、性别方向、族属、立族、绝嗣排序、五服判定（纯逻辑） | — |
| `Utils/LineageRanker.cs` | `Actor` ↔ `HeirCandidate` 适配 | — |
| `Utils/ExtinctionFinder.cs` | 绝嗣候选：女系后代 → 孙辈 → 城主 | — |
| `Utils/KinUtils.cs` | 亲属、姓氏、族姓、法理层级、宗支命名 | — |
| `Patches/PatriarchyPatch.cs` | 记父母、出生定族、记本宗、家族改父系 | `setParent1/2`、`applyParentsMeta` |
| `Patches/ActorNamePatch.cs` | 定姓次序 | `getName` |
| `Patches/ActorAgeNamePatch.cs` | 一岁定族与族姓对齐 | `updateAge` |
| `Patches/ClanLineagePatch.cs` | 建族写族姓、校正已入族者、收三代、入族即同姓 | `ClanManager.newClan`、`setClan` |
| `Patches/ClanFoundingPatch.cs` | 成年无族：归宗 → 入别支 → 别子立族 | `updateAge`、`setClan` |
| `Patches/ClanSuccessionPatch.cs` | 宗子按宗法顺序继承、记录历代代际、大宗即君统 | `getNextChief`、`setChief`、`Kingdom.setKing` |
| `Patches/KingdomSuccessionPatch.cs` | 王位继承、绝嗣立后、修 `royal_clan_id` | `getKingFromRoyalClan`、`getKingFromLeaders`、`setKing`、`KingdomBehCheckKing.execute` |
| `Patches/ClanSizePatch.cs` | 规模 24/48/96 与特质文案 | `ClanTraitLibrary.init`、`getMaxMembers` |
| `Patches/MarriagePatch.cs` | 发妻、女性夫族 | `setLover` |
| `Patches/ClanBranchSplitPatch.cs` | 五服别族 | `setChief` |
| `Patches/ClanWindowTabPatch.cs` | 注入世系页签 + 统计行「大宗小宗」入口 | `ClanWindow.showStatsRows` |
| `UI/ClanPanelUi.cs` | 字体、配色、左上角锚定文本、原版统计行 prefab 封装 | — |
| `UI/ClanScrollList.cs` | 页内 ScrollRect + RectMask2D + 细指示条，高度跟随窗口视口 | — |
| `UI/ClanHistoryTab.cs` | 页签、独立历代表（自绘两列 + 图标定位）与画布入口 | — |
| `UI/KingdomLineageTab.cs` | 传承核查表：页内滚动、自绘两列、导出 | — |
| `UI/ClanLineageCanvas.cs` | 独立画布、手势、搜索、聚焦导航、可视头像池与连线 | — |
| `UI/ClanLineageWindow.cs` | 世系图独立大窗：遮罩、九宫格原版边框、内嵌画布 | — |
| `UI/ClanTreeModel.cs` | 大宗小宗树纯逻辑：父宗建树、排序、失宗根、成环保护、本宗连通分量 | — |
| `UI/ClanTreeRadialLayout.cs` | 放射思维导图布局：中心/祖先链/后代扇面/兄弟支、环半径、包围盒（纯逻辑） | — |
| `UI/ClanTreeWindow.cs` | 大宗小宗整屏思维导图：中心卡、贝塞尔连线、拖动/缩放/换中心、图钉打开氏族页 | — |
| `Utils/ClanLineageGraph.cs` / `ClanLineageLayout.cs` | 始祖完整后代 DAG 与稳定分层布局 | — |
| `Utils/ClanLineageScope.cs` | 焦点 ±N 代诱导子图与折叠边界计数（纯逻辑） | — |
| `Utils/KinshipCore.cs` | 亲等判定纯逻辑：谱系图、共同祖先、称谓表 | — |
| `Debug/LineageLedger.cs` | 谱系节点表 + 每国继位流水 + JSON 落盘 | — |
| `Debug/LineageReport.cs` | 账本转表格行 + 导出 txt | — |
| `Patches/LineageLedgerPatch.cs` | 交接、最终快照、存档与世界隔离 | `setKing`、`destroyObject`、`loadData`、`saveWorldToDirectory`、`generateNewMap`、`finishMakingWorld` |
| `Patches/KingdomWindowLedgerPatch.cs` | 王国面板「传承核查」入口 | `KingdomWindow.showStatsRows` |
| `Patches/KingdomFoundingPatch.cs` | 开国前置门禁（女性不得开国）、建国即立族 | 六处建国入口 + `KingdomManager.makeNewCivKingdom` |
| `UI/SuccessionLogWindow.cs` | 传承核查浮层：列表、导出、关闭 | — |

工具：

| 路径 | 用途 |
|---|---|
| `Tools/build/ModBuildCheck.csproj` | 引用 Publicized 程序集编译模组整树 `.cs`，排除 `bin/obj`；不要恢复为只编 `Code/` |
| `Tools/sim/SuccessionSim.csproj` + `Program.cs` | 规则推演，链接 `LineageRuleCore.cs` 本体 |
| `Tools/ledger-sim/LedgerSim.csproj` | 链接真实账本代码；`LEDGER_SIM` 隔离游戏类型替身 |
| `scripts/verify-ledger.ps1` | 独立账本回归入口 |
| `Tools/scripts/run-checks.ps1` | 整树编译 + 规则/图谱 + 账本 + 资源，退出码可接 CI |
| `Tools/scripts/audit-save.py` | 只读审计存档继承：死因匹配、谱系重算、违宪/待核/疑点分类 |
| `Tools/scripts/verify-build.ps1` | 只编译 |
| `Tools/scripts/validate-assets.ps1` | 只校验资源与本地化 |

---

## 六、规则摘要

**继承顺序**（父系/母系每档先取本性别，平权不分性别）

- 君统（王位）：嫡出 → 庶出 → 承重孙 → 同父弟 → 侄 → 同代 → 族内其余 → 异性兜底。
- 宗祧（非皇家族长）：嫡出 → 庶出 → 承重孙 → 侄 → 下代其余；不承同辈、长辈或女性，无人可立时回退原版作尊长摄理。
- 两者共用 `LineageRuleCore`，通过 `SuccessionKind` 区分，详见 D22；皇家氏族同步国君的既有例外见 D21。

成人优先只在当前继承档内生效：有合格子女时子女档优先于成年旁支；无可继承子女时，后续亲属档仍优先成人。

**性别方向**：`elf` 平权；文化带 `matriarchy` 为女系；其余（人类、矮人、兽人）父系。

**族属**：父系随父、母系随母，不看爵位；只有精灵按法理层级（国王 3 > 城主 2 > 宗子 1 > 平民 0）。

**立族**：统治者立族；成年无族者按「本宗有位 → 归宗；否则入别支；都满 → 别子立族」。

**五服别族**：宗子更替时，距始祖满五世、非宗子直系的旁支分出，另立小宗，每次最多一支。

**绝嗣**：女系后代 → 女系孙辈 → 本国城主；不裂国，不做过继改姓。

**规模**：24 / 48 / 96，无特质兜底 48。宗子子女不占名额。

---

## 七、数据契约

22 个键，全部在 `DataS`，禁止别处硬编码。

| 组 | 键 |
|---|---|
| 血缘 | `father_id`、`mother_id`、`primary_partner_id`、`spouse_clan_id` |
| 族 | `clan_surname`、`origin_clan`、`ever_clan`、`branch_clan` |
| 宗支 | `parent_clan_id`、`founder_generation`、`clan_tier`、`chief_generations` |
| 宗子快照 | `last_chief_{id,father,mother,partner,generation}` |
| 国王快照 | `last_king_{id,father,mother,partner,generation}` |

快照存在的原因：国王或宗子死亡后 `Actor` 会被销毁，届时无法再从 `getParents()` 反推亲子关系。

---

## 八、校验

```powershell
Tools/scripts/run-checks.ps1            # 整树编译 + 规则/图谱 + 账本回归 + 资源
Tools/scripts/run-checks.ps1 -Verbose   # 打印每条用例
```

通过标准：编译 0 error 0 warning；推演 0 失败；资源 OK。

最近一次（2026-11-05 接手复跑，D37 大宗小宗页视觉改造之后）：

| 步骤 | 结果 |
|---|---|
| build | 0 error，0 warning |
| succession-sim | 规则、宪法、谱系、宗祧、绝嗣、分宗命名、图与布局、大宗小宗树、氏族立族/收族/分宗，含 300 例模糊；**704 通过 / 0 失败** |
| ledger-sim | 真实账本源码与对象替身；20 用例、326 断言、0 失败 |
| assets | 437 词库、42 命名文件、604 生成器、双语 93 键对齐 |
| architecture | 0 违例（补丁无旧引擎符号、纯逻辑层无 Unity 类型、`DataS` 键全声明） |

这些只能证明「编译过、规则自洽、资源完整」，不证明游戏里行为正确。

2026-11-05 的 NML 全模组消失是环境问题（见 4.23），未改模组代码，故未重跑；上表结果仍有效。

2026-11-05 接手复跑（D37 与页签清理补丁落盘后）：`run-checks.ps1` 退出 0，上表五项全绿；模组目录 Windows 保留名扫描 0 个。仍**未启动游戏**，第九节实机清单一条未销。

存档继承审计（只读，不进 `run-checks`）：

```powershell
python Tools/scripts/audit-save.py save10 --out docs/audit/save10_audit.md
```

口径、分类与限制见 `docs/SAVE_AUDIT.md`；当前基线报告在 `docs/audit/save10_audit.md`。它查的是账本与事件史，不是实时游戏状态。

---

## 九、实机验证清单

### 宗法规则

- [ ] 新建世界第一座城立族：族名是否等于始祖姓
- [ ] 国王生 3 个孩子：是否都在族内
- [ ] 国王死亡：继位者是否为子而非最年长的弟弟
- [ ] 国王留下未成年子女与成年远房同宗成员时，王国面板继承人是否仍显示亲生子女
- [ ] 王国面板「继承人」与实际继位是否为同一人
- [ ] 连续传三代：族内是否仍同姓
- [ ] 建族瞬间随母姓的子女是否被改回族姓
- [ ] 杀光 3 城王国的王室：国家是否仍完整，新王是否优先来自皇族女性子嗣
- [ ] 读旧档：第一次继承是否按族内长幼而非 `created_time`
- [ ] 氏族特质提示是否显示「小宗 / 大宗 / 强宗」
- [ ] 满员氏族的新生旁支成年后是否归宗或另立别支
- [ ] 加速到五代以上：旁支是否在宗子更替时分出小宗，新族名是否形如「徐子安氏」

### 世系页（新画布待实机验收）

- [ ] 新世界始祖向下多代多支完整；宗子更换与始祖死亡不改根
- [ ] 跨族后代保留、通婚双亲边完整、同人不重复、未知性别原生槽不丢边
- [ ] 父母销毁后仍连接，存档重载一致，切世界不混入旧人物
- [ ] 旧档缺始祖/关系明确提示；任职序不生成血缘边
- [ ] 历代表姓名/右列打开活人，独立定位按钮切图居中
- [ ] 姓名/ID 搜索、重名下一个、当前所选、回始祖与全图可用
- [ ] 横纵拖动和滚轮缩放正常，拖动不误开人物，外层滚动不抢画布输入
- [ ] 手机单指/双指、双指改单指不跳动；按钮与搜索优先，不穿透世界
- [ ] 深宽图无截断、缩略点击恢复可读；窄窗和卡片边缘不裁切
- [ ] 原版 tooltip 与活人窗口正常；死者显示姓名/卒年与无头像提示
- [ ] 切页、关窗重开、切氏族时数据、根与焦点正确
- [ ] 默认打开是否只画焦点上下两代，焦点居中且节点可读；「另有多少祖先/后代未显示」数字是否合理
- [ ] 单击换焦点是否跟手（约 0.28 秒延迟），双击是否打开人物面板而不是只换焦点
- [ ] 上代+/下代+ 逐层展开到 6 代是否仍可读，返回是否回到上一个焦点，全图能否切回整树
- [ ] 「放大」大窗是否与画布同族同焦点，背景云纹/工字纹是否被拉伸成糊边，遮罩是否挡住底下的世界输入
- [ ] 大窗里 Esc / 关闭 / 切族 / 打开人物面板后是否收起，重开是否保留展开层数

### 宗法宪法整合（D36，本轮全未实机）

- [ ] 女性城主自立：不出现男性替身开国者；日志无 `FindStandIn` 相关痕迹
- [ ] 有资格男性城主自立：新国出生当帧即有皇家氏族，宗子＝国王
- [ ] 成年无族者：先归宗、本宗满再入别支、都不行才立新族；女性只走前两条
- [ ] 建族收人：族内是否只收合法单线三代（父系下女儿在、女儿的孩子不在）
- [ ] 宗子更替：新宗子是否出自始祖证明（不是族内最年长），无合格者时原版摄理是否接管
- [ ] 五服分宗：第 5 代旁支是否在宗子更替时分出，宗子一系是否不动，新族人数是否受上限约束
- [ ] 旧档（无 `line_evidence_version`）：继承不崩、不静默把断链当直系，宗祧可回退原版
- [ ] 大型存档（数千人）下继承与宗子更替是否明显卡顿（证明计算的开销）

### 传承核查

- [ ] 王国面板统计区是否多出「传承核查」一行，文案是否为中文而不是 `cn_succession_log`
- [ ] 点右列是否弹出浮层，点左列无反应（原版行为，只有值可点）
- [ ] 浮层遮罩是否挡住底下的游戏输入，点空白是否关闭
- [ ] 摘要是否显示「继位 N 次（有族谱记录 N 次）· 共 N 世」与现任国王
- [ ] 表头八列是否对齐，行内文字是否被截断
- [ ] 「世」列：父传子是否 +1，兄终弟及是否不变，改朝是否回到第 1 世
- [ ] 同一人二次在位是否标出「（复辟）」
- [ ] 「名号」列在全空时是否整列隐藏（本轮应当隐藏）
- [ ] 杀一个国王：新记录是否出现，关系是否为子/弟，标「直系」还是「断代」
- [ ] 连杀两代让王位落到侄子：关系是否为「侄」，是否标「断代」并变色
- [ ] 让堂亲继位：关系是否给出「堂兄/堂弟」，应带共祖名
- [ ] 皇族灭、城主继位：关系是否为「无共同祖先」
- [ ] 列表超出可视区能否拖动/滚轮滚动
- [ ] 点导出：文件是否落在存档目录，名字是否为「传承核查_<王国>_第N年.txt」，记事本打开是否不乱码
- [ ] 存档、读档后账本是否还在（存档目录里是否有 `cn_lineage_ledger.json`）
- [ ] 新建世界后账本是否清空
- [ ] 长局（几十任国王、上百行）能否在页内上下拖动，松手是否停在手指位置，右侧细指示条是否随位置移动
- [ ] 每行左缘是否对齐（开国/战争图标已删，关系只靠配色）
- [ ] 窄窗（宽约 180）时关系列是否仍不压到左列文字
- [ ] 点「导出文本」整行（含文字）是否都能触发导出

### 历代宗子页（本轮改造）

- [ ] 行是否分两行：第一行姓名 + 右列「第 N 世」，第二行年份与在位；姓名与代际是否不再重叠
- [ ] 右侧定位键是否是小箭头图标（不再是红色大按钮），手机上 16px 是否点得中
- [ ] 列表能否上下拖动；切页、关窗重开、换族是否回到顶部
- [ ] 点姓名是否打开人物面板；拖动行是否不误触；点定位是否切到画布并居中

---

## 十、已知缺陷

### 本次新画布的验收与边界

1. 新画布尚未运行真实游戏，鼠标/触控、窗口输入隔离、原版头像与 tooltip、最终排版均需按第九节实机验收。
2. 旧档未记录且已销毁的人物关系无法恢复；缺始祖快照仅 UI 占位，不猜测关系。
3. 死者头像快照、支路折叠、原版普通成员行独立定位按钮尚未实现。普通成员可通过姓名/ID 搜索或游戏当前所选定位，历代宗子行已有独立按钮。
4. 历代表表头与右列、窄窗定位按钮布局仍需实机确认；行奇偶色已按数据序号明确调用原版 API。
5. 页签注入依赖内部结构，版本兼容层与启动自检未做；只复用无内容隐藏页签。
6. 人员谱系随世界历史增长，尚无压缩/归档。新增档案未接入承重孙排序适配器，不能声称该规则缺口已解决。

旧宗子主干、临时在世根、按任职序串祖先、固定深度/节点/子女数截断与横向压扁已移除。死亡前采集、原生父母槽和切世界隔离已接入；无可靠始祖代数时不按当前成员最小代数猜测。

### 传承核查专项

独立编号，避免打乱上面按严重度排的序号。

| 级别 | 问题 |
|---|---|
| P0 | **完全没进过游戏。** 统计行反射签名、浮层 Canvas、导出落盘、存档生命周期钩子，任一处对不上都是静默失效：屏幕上只是「没出现这一行」或「点了没反应」。实机第一件事就是按第九节清单逐条走 |
| P0 | **`showStatRow` 靠反射。** 真实程序集里是 `internal`，直接调用会 `MethodAccessException`。签名一变（加参数、换类型）就取不到方法，日志里只会有一行 warning |
| P1 | **旧档第一次交接判不深。** 前任的祖辈只有他自己加冕时被拍过才有；读旧档后的第一笔最多判到子/弟/侄，堂亲以上显示「共祖未知」 |
| P1 | **账本只增不删。** 每国流水上限 400 条，但谱系节点表没有上限，长局会持续增长 |
| P1 | **截断后序号重排。** 超过 400 条时丢最早的记录并重排 seq，前后两次导出对不上号 |
| P1 | **浮层尺寸写死。** 面板 980×700、行宽 928，按 1920×1080 参考分辨率匹配；超宽屏或极窄窗口下可能出血 |
| P2 | **称谓只取一条血缘路径。** 两边有多个共同祖先时只认「代数和最小 + 父系优先」那一条，不枚举全路径 |
| P2 | **`LineageReport` 与 `SuccessionLogWindow` 有重复的氏族名查询逻辑**（`RoyalClanName` / `RoyalClan`），应合并 |

### 本次已通过的静态与回归检查

- build：0 error / 0 warning。
- succession-sim：规则、宪法、谱系、宗祧、绝嗣、分宗命名、图与布局、焦点视野、大宗小宗树共 682 断言通过，含 300 例模糊、700 层深链与宽支。
- ledger-sim：链接真实账本/谱系代码与最小游戏对象替身，20 用例、326 断言、0 失败，覆盖存读档、死亡/复活、世界切换隔离与重复替换写盘、v3/v4 上下文往返。
- assets：437 词库、42 命名文件、604 生成器，简繁体键对齐，并检查 UI 实际引用键。
- 入口：Tools/scripts/run-checks.ps1；独立账本入口 scripts/verify-ledger.ps1。

本次未运行游戏或手机触控验收，未提交、发布。

### 规则层

| 项 | 说明 |
|---|---|
| 五服触发时机 | 只在 `setChief` 检查，宗子长寿或永生则永不分宗。可加「每 20 年一次」的兜底检查 |
| 分宗积压 | 每次只分一支，深代旁支可能积压。可在无旁支可立时放宽到多支 |
| 分宗深度 | `MoveDescendants` 只带 4 代，更深的留在原族。要么加深，要么明确写规则 |
| 王室候选池 | 小宗成员不能继承大宗王位（`fitToRule` 只看本族），王朝候选会变窄。需要确认是否符合预期 |
| 双分宗叠加 | 五服（`setChief`）与满员别支（`updateAge`）可能短时间内各产生一族 |
| 旧档宗支 | `parent_clan_id` / `clan_tier` 在旧族上不存在，旧档小宗会被当成大宗显示 |

### 世系页下一步

- 首先按第九节验收新世界与旧档，重点检查跨族后代、通婚双亲边、死亡后重载、手势与外层滚动；再验焦点分代与独立大窗（默认两代、单击换焦点、双击开人、九宫格边框、大窗收起时机）。
- 再补死者头像快照、支路折叠、普通原版成员行的独立定位按钮。
- 主要文件：Code/UI/ClanLineageCanvas.cs（输入/可视池/几何/焦点导航），ClanLineageWindow.cs（大窗），ClanHistoryTab.cs（原版窗口接入）；Code/Utils/ClanLineageGraph.cs、ClanLineageLayout.cs、ClanLineageScope.cs（纯逻辑）。

### 两个列表页（本轮改造）

| 项 | 说明 |
|---|---|
| P1 | 列表高度靠 `LateUpdate` 跟随窗口视口，窗口缩放的那一帧列表高度可能短暂不匹配 |
| P1 | 行高固定（传承 17 / 宗子 28），字体放大或超长姓名只截断不换行；窄窗下右列按 35% 夹取，可能只剩几个字 |
| P2 | 右侧指示条只有 3px，不可拖；滚动只能拖内容区 |
| P2 | 传承核查页的行点击用「整行按钮 + 文字不接收射线」，若以后给行加 tooltip 要重新确认点击归属 |

### 工程

| 项 | 说明 |
|---|---|
| 拆分文件 | `ClanTabInjector`（注入）、`ClanTreeModel`（数据）、`ClanTreeView`（绘制）、`ClanHistoryView`（表格） |
| 常量集中 | 布局尺寸、上限、缩放下限进一个 `ClanUiConst` |
| 纯逻辑单测 | 根选择、代际、主干、折叠计数抽出来，接进 `Tools/sim` |
| 版本兼容层 | 把 prefab 路径、反射字段、挂接方法名集中到一处，升级时只改那里 |
| 启动自检 | 模组加载后打日志：页签是否注入、prefab 是否加载、补丁是否生效 |

---

## 十一、本次交接与建议接手顺序

### 文档归并

- 外层 `.workbuddy/memory/MEMORY.md` 的有效内容已合并到内层模组 `AGENTS.md`，包括双层目录、阅读顺序、路径预检、成批编辑、阶段校验、PowerShell 调用、并行边界、失败处理和谱系约定。
- 原 MEMORY.md 保留为入口指引，不再保存重复的工程规则；日期日志不删除，作为历史记录。
- 合并时修正旧记忆：编译范围是模组整树，不只 Code；君统/宗祧共用核心但档位有别；已完成的功能不再从旧记忆重新列为待开发。

### 当前代码与验证边界

- 新始祖后代图、跨族/死亡节点、双亲边、二维画布、搜索与定位已编码；简繁体与回归入口已接入。
- 最新已记录的源码修复为本页首部的 `LEDGER_SIM` 类型隔离与整树编译覆盖。接手时首先确认这两项仍在，不能只凭此前 Code-only 校验判断启动可用。
- 第八节记录此前全量结果；本次归并只修改文档，核对内容、路径与入口，不重跑编译或游戏，不把历史通过结果当成本次实机验收。
- 没有提交或发布。旧档无法恢复的祖先、死者头像快照、支路折叠和普通成员行直达按钮的边界见第十节。

### 下一步按顺序执行

1. 确认整树编译与 `LEDGER_SIM` 宏隔离，运行 `Tools/scripts/run-checks.ps1`，留下本次结果。
2. 启动前确认模组目录没有 `nul` 等 Windows 保留名（见 4.23）；再实际启动游戏并查看 NML/模组日志，先验证编译、加载、补丁与世系入口。
3. 用新世界与旧档执行第九节：未成年亲子继承、多代/跨族/双亲、死亡重载及切世界隔离。
4. 复验鼠标、手机触控、外层滚动、窄窗、tooltip、关窗重开与切族，再按实际缺陷修复布局。
5. 核心体验通过后，继续死亡头像、支路折叠与普通成员行定位，不先扩展年号或谥号。

## 十二、交接检查表

改完代码、离开之前：

1. 规则变了 → 更新 `docs/SUCCESSION_SPEC.md` 或 `docs/CLAN_SPEC.md`，并在 `Tools/sim/Program.cs` 加用例。
2. 新取舍 → 记进 `docs/DECISIONS.md`，附理由与放弃的方案。
3. 新数据键、新挂接点 → 补进 `docs/LINEAGE_CHANGES.md` 与本文第五节。
4. 修了本文第十节的缺陷 → 从清单删掉，并在 `docs/BACKLOG.md` 记一笔。
5. 跑 `Tools/scripts/run-checks.ps1`，把结果写进 `.workbuddy/memory/YYYY-MM-DD.md`。
6. 更新 `docs/BACKLOG.md` 的状态位。

打包分发前删掉 `Tools/build/bin`、`Tools/build/obj`、`Tools/sim/bin`、`Tools/sim/obj`、`Tools/ledger-sim/bin`、`Tools/ledger-sim/obj`。

## 12. 版式基准（D52，2026-11-05）

- 设计母本：**1180×880**，PC 优先，暂不做手机专用版式；字体固定用游戏自带字体。
- `Code/UI/Kit/UiDesign.cs` 是唯一的换算口：`Scale(frameW, frameH)` 取 `Min(w/1180, h/880)` 并夹在 `0.35..1`（只缩不放），`Px` / `FontSize` / `Fit` 三个静态方法。
- `UiWindow` 整屏浮层按 `UiDesign.Fit` 收成 1.341 比例、居中留边；`DesignScale` 暴露给内饰，标题牌宽与字号已经走它。
- 下一轮：把 `ClanLineageCanvas`、`KinWindow`、`ClanTreeWindow` 里的死数字（ChromeHeight 92、卡 80×104、行高 17/24/54）改成 `Px(scale, 设计像素)`，工具栏与卡片才会随窗等比。

## 13. 整屏窗与传承核查（D53 / D54 / D55，2026-11-06）

- **D53 修正 D52 的收边**：整屏浮层不再按 1.341 收边，改为铺满画布（`canvas - 2*Edge`），比例系数改按**高度**算（`UiDesign.ScaleByHeight`）。1180/880=1.341 而 16:9 是 1.78，收边会让世系图缩成一小块。
- 关闭键 62×26，并在 `Build` 末尾 `SetAsLastSibling()`——之前下半截被后建的内容层吃掉，只能点上半个。
- **D54 表头拆列**：`LedgerRow.posthumous` 新增（落盘格式未变，`ReignRecord` 本就分开存 `era`/`posthumous`）；列序 世次 → 年号 → 谥号 → 人名 → 关系；旧档 `hasTitles=false` 时省掉年号谥号两列。
- **D55 字号与行距**：姓名 11、其余 9；`RowHeight 38`、列头/页脚 26、纪略行 18；`GenerationWidth 30`，世次写「一世/二世」（`ChronicleText.Volume`）。
- 实机验证清单未动：仍需重启游戏重编 dll，再逐项看三窗。

## 14. 谥号分层与王号（D56，2026-11-06）

- 谥号不再清一色两字：`ReignScore.IsPremium`（上谥 + merit ≥ 84）才配双谥，其余（含所有中谥、下谥）一律单字。分界线 `DoubleThreshold = 84f`。
- 王号 = 国号 + 谥号 + 王（`ReignTitling.Regnal`），例「楚武王」「秦昭襄王」；庙号单独成列，不进王号。谥号未定时王号整列为空。
- `KingTitles.Compose(era, realm, posthumous)` / `WithHonorific(realm, posthumous)` 是唯一拼接口，旧两参重载留给老调用点。
- 导出的「庙谥」一行拆成「庙号」「王号」两行。
- 账本用例随之改：56 用例 / 1438 断言 / 0 失败；build 0 error / 0 warning。未实机。
- 尚未做：U51 家谱改族谱同款并接管原版入口、U52 宗子表排除女性。
## 15. 家谱与族谱同款（D57，2026-11-06）

- `Code/UI/KinWindow.cs` 已重写：卡片复用 `ClanLineageNode`（80×104、顶色条、方头像框、性别徽记），左栏竖排世次，焦点染金；窗宽设计 720、行距按可用高度自适应（130..170）。
- 新入口 `UiWindow.OpenCardDesign(anchor, title, w, h, onClose)`：定尺窗也能按 1180×880 的设计单位排版并整体等比缩放。
- 原版「家谱」页被接管：`KinWindowPatch` 在 `UnitGenealogyElement.showContent` 后置里调 `KinWindow.TakeOver`，关窗后同一人不再自动弹（`_dismissedId`）。上一版的「展开家谱」角上按钮已删。
- 未实机：重启游戏后看 ①点人物→家谱页是否直接出窗 ②卡片是否与世系图同款 ③窄窗是否整体缩小而不裁行。

## 16. 摄理与宗子分开记（D58，2026-11-06）

- 宗祧选人本来就不立女（`TrySelectClanChief` 的 `AllowOppositeSex=false`）；问题在记录层：`ClanSuccessionPatch.on_chief_set` 把原版回退选出的女性摄理者也当宗子写进 `last_chief_*` 与宗子流水。
- 现在 `on_chief_set` 见女性只写 `DataS.acting_chiefs`（`ActingChiefs.Append`，30 条上限）就返回，宗祧锚点停在最近一位合法宗子；`ClanHistoryTab` 按这份流水跳过该行并重排序号，只有摄理者时给空态；`ClanBranchSplitPatch` 遇女性不分宗。
- 推演：`ActingChiefs` 在 `Code/Lineage/PatriarchalTypes.cs`（已链进 ledger-sim），新增 4 条用例；账本 **60 用例 / 1455 断言**。
- 未实机：重启游戏后看「历代宗子」表里是否不再出现「妹 / 姐」这类摄理者，且序号连续。
## 17. 历代宗子 / 传承核查改成整屏窗（D59，2026-11-06）

- 两页都从「原版窗口 268 宽右栏」搬到独立的 720×840 设计单位整屏窗（`UiWindow.OpenCardDesign`，等比缩放），页签一点就开，关掉后页签栏里仍留入口。
- 新增 `Code/UI/ClanChiefsWindow.cs`（宗谱卡 + 页签行 + 世次右列 + 定位图钉）、`Code/UI/KingdomLedgerWindow.cs`（卷首汉字统计 + 三名列表头 + 两行式行可展开在位纪略 + 金底导出条）、`Code/UI/Kit/UiSeal.cs`（朱印「宗正之印」，2×2 字序右列先读）。
- 未新算数据：宗子仍按 `past_chiefs` − `acting_chiefs`（D58）；核查仍走 `LineageReport.Build`，图标与标记色复用 `KingdomLineageTab.RowIcon/MarkerColor`（两者放宽为 `internal static`）。
- 新增 17 个本地化键（`cn_seal_clan`、`cn_chiefs_*`、`cn_ledger_*`），双语各 153 键；`run-checks.ps1` 退出 0，build 0 error / 0 warning。
- 未实机：重启后看 ①点「历代宗子」是否直接整屏开窗 ②行内「世次」与图钉是否对齐 ③核查行能否展开在位纪略 ④导出条是否真把文本写进存档目录。
- 字号（同日补记）：每扇窗自带设计字号 15/12/11/10，行高 44/48，卡高 108、`HeadHeight` 96；不要再拿 `UiPalette.BodySize`（9）这类屏幕字号去排设计页——在 720 宽的页里它只有页宽的 1.4%。
- 传承核查的卷首与表头已钉在窗根（原先建在滚动列表里，会跟着滚走且页顶空一条带子）。

## 19. 传承核查与历代宗子退回原版栏内（D61，2026-11-06）

- 用户判 D59 整屏窗「只有 20% 相似」（m09333），要求恢复原版窗口宽度、复用原版样式，只调表头顺序、图标、语义色。
- 已删 `Code/UI/ClanChiefsWindow.cs`、`Code/UI/KingdomLedgerWindow.cs`、`Code/UI/Kit/UiSeal.cs`；`KingdomLineageTab` 页签回调不再开窗，`ClanHistoryTab.SetView` 不再换成整屏宗子表。世系图整屏窗保留。
- `Code/UI/KingdomLineageTab.cs` 新列序：图标 + 姓名（`name_x = IconSlot + 2`）→ 名号（`RegnalWidth = 58`，`RegnalText` 依次取谥号/庙号/年号）→ 与前任关系（84）。`RegnalColor` 谥号金、年号 `(0.88,0.80,0.58)`、其余 muted。
- `RowIcon` 四级：`iconKings`（开国）/ `iconArrowBack`（复辟）/ `iconWar`（断代、异姓夺位）/ 空槽。
- 本地化两档各 145 键（删掉 10 个只服务整屏窗的键），栏内标签走 `cn_ledger_*`。
- 校验：build 0/0；`run-checks.ps1` 退出 0。**未实机**：重启游戏后看「传承核查」列序、图标、名号颜色，以及「历代宗子」是否仍在原版右栏滚动。

## 20. 君统不立女：宗祧锚点与城主性别门（D62，2026-11-06）

- 判读：连续女王朝不是「门没关」，是 `on_set_king` 把摄政者写成血亲锚点后自我续期；`DISABLE_SHATTERED_CROWN`、`EXTINCTION_FALLBACK` 都开着，无男时必须有摄政。
- 改动：`Code/Lineage/DynasticAnchor.cs`（新）、`DataS` 五个 `last_dynastic_*` 键、`PatriarchalSystem`（`ChooseAnchor` / `ReadAnchor` / `SeedPrevious` 签名 / `TryPickSeniorClanMember` 性别门）、`KingdomSuccessionPatch`（只在合于法度且非临时时写锚）、`ExtinctionFinder.PreferLawfulSex`。
- 推演：`Tools/sim/DynasticAnchorSim.cs` 的 `RunDynasticAnchor()`，`SuccessionSim.csproj` 加 Link，`Program.cs` 注册；现在 **795** 条。
- 边界：`PreferLawfulSex` 收窄为空会回退全域候选，所以「完全没有男性可继」时仍可能出现女性摄政——这是设计允许的兜底，不是回归。
- 待办：记录层仍把摄政者当国王（`LineageReport` 会给他生成一行「与前任关系」），随 P2 处理；实机未验。


## 21. 摄理单列与宪法 1.2（D63，2026-11-06）

- `Code/UI/ClanHistoryTab.cs`：历代宗子表不再过滤摄理者。合法宗子连续编号；第一次遇到摄理者插一行「以下为摄理 · 不列宗子」；摄理行不占号、左列「摄理 · 姓名」、姓名色 `ClanPanelUi.MutedColor`；空态条件 `shown == 0 && acting_shown == 0`；`AddChiefRow` 末位加 `bool pActing`。
- 本地化：`cn_clan_history_acting`、`cn_clan_history_acting_note` 两键，ch/cz 各 **147** 键。
- `docs/PATRIARCHAL_CONSTITUTION.md` 升 **1.2**：11.7.4.1 的「城主层不设性别门」作废，改按 11.8「法度性别优先、收窄为空则回退」（用户裁决保留软门）。以后改继承相关代码前先读 11.8，别按 1.1 原文撤门。
- 校验：build 0/0；`run-checks.ps1` 退出 0（推演 795、账本 60/1455、词库 451、架构 0）。未实机。


## 22. 五服别族零分宗的两个病根（D64，2026-11-06）

- 世次差一：`GenealogyProof.DownDepth` 是 0 基，宪法 8.5.1 的世次是 1 基。`PatriarchalSystem.BuildSplitRequest` 必须写 `LineageRuleCore.GenerationRank(proof.DownDepth)`，直接写 DownDepth 就等于要求「满六世」。
- 守卫：`ClanBranchSplitPatch.on_chief_set` 已删 `getChief() != pActor` 早退（setChief 的 postfix 里 data.chief 未必就位，会导致分宗整段静默跳过）。别再把它加回来。
- 零分宗现在会写日志：`[CN_Lineage] 五服别族未分宗：<原因>（族=…，始祖=…，成员=…）`，每族一次。排障先看这行。
- 推演 800（新增 5 条世次断言）；`run-checks.ps1` 退出 0。未实机。


## 23. 家谱窗的焦点、关闭与拖动（D65，2026-11-06）

- `KinWindow.Close(bool pRemember)`：只有用户自己关才记 `_dismissedId`；`OpenLineage`／`Locate` 必须传 `false`，否则进过一次世系图，同一个人再点家谱永远不弹（Q12）。
- `KinWindow.Update()` 跟随 `SelectedUnit`：换人就 `Rebind`，不是关窗（面板池化时 `showContent` 后置可能早于换人，旧写法会把窗留在上一个人的谱上）。
- 拖动在 `Code/UI/Kit/UiDrag.cs`，由 `UiWindow` 把标题牌当把手挂上；新增浮层不用另写拖动。
- 家谱卡片点击＝换焦点（`FocusOn`），整屏世系图入口在页脚。

## 24. 称谓三件套与传承核查单行版式（D66，2026-11-06）

| 项 | 内容 |
| --- | --- |
| 起因 | 用户 m09497：「怎么还是名称在前，名号在后」「庙号，年号，谥号，你怎么给我安排的」。ISSUES 的 Q4/Q9/Q20/Q21/Q29 定下规则。 |
| 称谓 | `LedgerRow.temple` 新增；`Honorific`（谥号补「王」、不叠）、`Style`（庙号+谥号+（年号）+姓名，无庙号用国号）、`StyleShort`（去年号括注）。 |
| 列序 | 图标 │ 序号 │ 帝系 │ 在位 │ 承继 │ ▲；`RowHeight 26`、`HeaderHeight 24`、9 号；`ReignShort` 只写年数，全区间进展开纪略。 |
| 表头 | 「帝系 / 在位 / 承继」；新增键 `cn_ledger_header_reign`，删 `cn_ledger_header_regnal`。 |
| 王国面板 | `AddEraRow` 在「传承纪略」后插「年号」行；`LineageReport.CurrentEra` 取现任年号，取不到写「—」。 |
| 性别 | 世系图卡片右上角改汉字「男／女」（`cn_sex_male/cn_sex_female`）。 |
| 方向修正 | `RelationTerm` 的祖先判定从「pId 往上找焦点」改成「焦点往上找 pId」，子代不再被叫成父/母。 |
| 验证 | build 0/0；`run-checks.ps1` 退出 0：推演 800、账本 60/1455、资源 451、架构 0、双语各 149。**未实机**。 |

## 25. 本纪改定尺卷轴（D67，2026-11-06）

| 项 | 内容 |
| --- | --- |
| 起因 | 用户 m09494/m09495：本纪铺满整屏、字小看不清、只有王号没有姓名、共祖行与事件行叠字。 |
| 定尺 | `UiWindow.OpenCardDesign(anchor, title, 960f, 880f, onClose)`，960×880 出自 demo 父本；按画布等比缩放。 |
| 称谓 | 卷次行用 `pRow.Style`：「庙号 + 谥号（王）+（年号）+　姓名」，如「昭襄王（光武）　梦寂言」。 |
| 注文 | 新增 `DetailLines(row)` 按 `\n` 拆行，共祖 / 前任一线 / 继任一线各占一行 16 高，行高按条数累加。 |
| 编年 | 一年一行 20 高，左列纪年 44 宽、右列记事；谥法注独立一行。 |
| 字号 | 正文 9（`BodySize`）、辅助 8、标签 7、卷名 11；不再出现「一行塞两条」。 |
| 验证 | build 0/0；`run-checks.ps1` 退出 0（账本 60/1455、资源 451、架构 0、双语 149）。**未实机**。 |

## 26. 斑马纹、悬停、图例分行（D68，2026-11-06）

| 项 | 内容 |
| --- | --- |
| 起因 | Q5 字位与原版脱节、Q17 以原版 `ui/KeyValueFieldStats` 为视觉基准、Q27 斑马纹缺深色、Q32 图例压住手势提示。 |
| 斑马纹 | `UiPalette.Row = 0.28` + 新增 `UiPalette.RowAlt = 0.12`；`KingdomLineageTab` 的 `RowBandColor/RowBandAltColor` 同步，偶数行不再透明。 |
| 插行条纹 | `KingdomWindowLedgerPatch.MatchStripes`：取第三、四行原色重涂最前两行（后面整体挪 2 位、奇偶不变）。 |
| 悬停 | 新增 `Code/UI/Kit/UiHover.cs`，`Image.color` 向淡金插值 0.75；挂核查页可点行与历代宗子行。 |
| 图例 | `ClanLineageCanvas.LegendHeight = 16f` 计入 `TotalHeight`；图例移到视口下方独立一行，状态行再下移一行；文字左内边距 6 让开四角刻线。 |
| 验证 | build 0/0；`run-checks.ps1` 退出 0（账本 60/1455、资源 451、架构 0、双语 149）。**未实机**。 |

## 27. 家谱缩卡与相对称谓、世系图层栏归位（D69，2026-11-06）

| 项 | 内容 |
| --- | --- |
| 起因 | Q10 家谱溢出屏幕、Q16 卡片过大、Q15/Q18 卡片不写关系、Q19/Q30 层栏竖字压卡片。Q22 口径：范围不改。 |
| 卡片 | `KinWindow.NodeScale = 0.85f`，卡 68×88.4；行距 118、栏宽 40、卷首 76、页脚 60。 |
| 窗高 | `Measure()` 上限 900→860（必须 ≤ 880 基准，否则缩放系数算大、整窗溢屏）。 |
| 称谓 | 新增 `AncestorSpouse(delta)`：母／祖母／曾祖母；本人配偶写「配偶」；同胞走 `SiblingSet.Term(entry, order)`。 |
| 序次 | `KinTermText.SiblingOrdinal`（长/二/三…），同性别各自数、本人占号，庶在前（庶长姊、二弟）。 |
| 层栏 | `ClanLineageCanvas.LayerGutter = 26f`；`Fit()` 宽扣掉沟；标签锚在层最左卡片左外缘 −4，字号随 zoom 夹 8..13。 |
| 验证 | 整树 0/0；`run-checks.ps1` 退出 0（推演通过、账本 60/1455、451 词库、架构 0、双语 149）。**未实机**。 |

## 28. P5 收口：32 问题全部有归属 + 实机核对清单（2026-11-06）

| 项 | 内容 |
| --- | --- |
| 起因 | 用户 m10135：「一共32个待办问题…自主执行，我要出门了」。P0–P4 已逐阶段提交（D62–D69），P5 收尾。 |
| Q2 定性 | 「历代宗子只剩始祖」不是记录丢失：该族 12 任里除始祖梦寂言是男性，其余都是女王潮（Q3）选出的女性摄理者；D58 当时在 `ClanHistoryTab.RenderList` 里对 `ActingChiefs.Contains(...)` 直接 `continue`，整段摄理被跳过。D63 已改「摄理单列一段」（不占宗子序号、姓名压暗、段首一行说明），同一份 `past_chiefs` 现在 12 行都画得出来；根因（女性连任）由 D62 修，旧档既成的女王不会倒退。 |
| 索引同步 | `docs/ISSUES_2026-11-06.md` 索引表 16 行状态补齐（Q5/Q10–Q19/Q23/Q27/Q30/Q32 → 各自 D 号），Q20/Q21 明细补「结论（D66）」「结论（D66/D67）」，Q2 补结论与状态；32 项全部有归属，无「待定位」。 |
| 核对清单 | 新增 `docs/CHECKLIST_INGAME.md`：0 准备（必须重启重编 DLL、旧档既成事实不倒退）→ 1 王国面板 → 2 传承核查 → 3 本纪 → 4 家谱 → 5 世系图 → 6 氏族（历代宗子／大宗小宗）→ 7 `Player.log` 检索行 → 8 已知不做/限制。 |
| 代码改动 | 无。P5 只做定性、同步与交付清单。 |
| 验证 | 沿用 D69 的全绿结果：整树 build 0 error / 0 warning；`run-checks.ps1` 退出 0（推演 800、账本 60 用例 1455 断言、资源 451 词库 / 42 文件 / 604 生成器、架构 0 违例、双语各 149 键）。**未实机**。 |

## 29. 单行文本按列宽降级（D70，2026-11-06）

| 项 | 内容 |
| --- | --- |
| 起因 | 用户截图 m10754：夏王朝核查页第 1 行帝系与「在位」叠成「8伊」。 |
| 根因 | KingdomLineageTab.AddRow 三列都 horizontalOverflow = Overflow；帝系列在 268 宽栏里只有约 95 像素，古制称谓约 117 像素，向右溢出。 |
| 新增 | Code/UI/Kit/UiTextFit.cs：Estimate（CJK 1、ASCII 0.55×字号）、Fit（原文→简写→截断加省略号）、Truncate（至少留一字）。不依赖 Text.preferredWidth（建面板时 font 常为 null）。 |
| 落点 | 核查页帝系（先退 StyleShort 去掉年号括注）、承继列、页脚概况右值；历代宗子姓名列。三处 Overflow 改回 Wrap。 |
| 文案 | 摄理提示改为图例口径：「「摄理」＝摄政 · 不占宗子序号」（简繁各一）；行序仍按年代，摄理与宗子混排是设计。 |
| 测试 | Tools/ledger-sim/TextFitCases.cs 四条用例；链 Code/UI/Kit/UiTextFit.cs 进 LedgerSim。账本 64 用例 / 1468 断言。 |
| 验证 | build 0/0；run-checks.ps1 退出 0（推演 800、账本 64/1468、资源 451、架构 0、双语各 149）。未实机。 |

## 30. 宪法 v1.3 封版：国除改为改朝（D71，2026-11-06）

| 项 | 内容 |
| --- | --- |
| 触发 | 用户裁决国除改为改朝；外部设计方案要求先封版规则、再改代码。 |
| 宪法 | 1.2 → 1.3；5.4.3 / 7.7.3 / 9.4.4 标 `[v1.3 已废止]`；9.5.1 补注；新增 11.9（六条硬线）。 |
| 六条硬线 | ①国除废止：无血亲 → 本国男性领主继统并改国号；②嫡庶＝首位正式伴侣，三条同时满足才判嫡；③幼主顺位永远高于旁支成年人；④王位与宗祧可分离；⑤全国无男才女性摄政，仍无 → `SuccessionPending`；⑥分宗改事件驱动、每游戏年处理、每族每次 1 支、20 年兜底。 |
| AGENTS | 不变量 5 改「继承由内核决定，不回退原版」；不变量 9 改「绝嗣不裂国、不国除」；宗法链路绝嗣行同步。 |
| SPEC | `docs/SUCCESSION_SPEC.md` 候选池 `Clan.units` → KinIndex。 |
| 未做 | 一行代码没动；宪法 11.9.5 标 ⬜，实现按 `docs/DESIGN_LINEAGE_KERNEL.md` P1–P6。 |
| 待裁决 | 精灵女性改朝能否为太祖；`SuccessionPending` 重试限频。 |
| 验证 | 仅文档；无代码改动，未跑 run-checks。 |

## 31. 无血亲时举国择贤（D72，2026-11-06）

| 项 | 内容 |
| --- | --- |
| 触发 | 用户裁决「从王国里择贤而立，四维属性公式」；原「全国无男才女性摄政」退场。 |
| 宪法 | 1.3 → 1.4；11.9.1(5) 重写为「血亲 → 男性领主改朝 → 举国择贤改朝 → Pending」；新增 11.10；5.4.3 / 9.4.4 残留改择贤；附录 B、C 同步。 |
| 公式 | `30×warfare + 30×stewardship + 25×diplomacy + 15×intelligence`，取 `Actor.stats`，整数无骰；平票 总和→年龄小→id 小。 |
| 候选池 | 举国存活成年男性文明成员，排除前任本人与 `reigned_ids`；`GenderLaw.Equal` 不限性别。 |
| 原版对照 | `ActorTool.attributeDice` 只加三维且掷两次随机（`ai/ActorTool.cs:331`），故不复用。 |
| Provisional | 王位路径不再产生；旧档遗留按 9.4 转 Dynastic。 |
| 未做 | 一行代码没动；11.10.7 ⬜，落点 P2 `SelectKing` 的 L8 档。 |
| 验证 | 仅文档；无代码改动，未跑 run-checks。 |
