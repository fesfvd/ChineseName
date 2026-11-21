# HANDOVER 历史日志（2026-11-04 至 2026-11-06）

> 从 `docs/HANDOVER.md` 拆出：这里是逐次改动的长文记录，**不再维护**。
> 要查某一版为什么这么改，看 `docs/DECISIONS.md` 对应 D 编号；这里只保留当时的实施细节与验证输出。
> 注：文中 `ClanChiefsWindow` / `KingdomLedgerWindow` / `Kit/UiSeal`（D59）已在 D61 撤回，勿按本文实现。

## 原「四、本轮新增（2026-11-04 至 2026-11-05）」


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
## 18. 词库风格解析层（M0）与全库尾空行清扫（D60，2026-11-06）

- 用户三件事：扫掉全部词库尾空行、让 `@写实` 在游戏内生效、改进模组设置面板。前两件已完成并通过校验；第三件改了配置与文案，**未实机**。
- `Code/WordLibraryManager.cs`：新增 `current_style_tag`（默认 `base`）与 `SetStyleTag` / `CurrentStyleTag` / `ResolveWordLibraryId`；`GetRandomWord` 先查 `id@tag`、缺失回退基础 id。变体文件由 `LoadAllFrom` 自动加载，id 即「文件名去扩展名」。
- `Code/NameModeSettings.cs`：新增 `RealisticWordLibraries`（默认 true）与 `SetRealisticWordLibraries`；`ReadSwitch` 改为按 `{"命名模式","词库风格","Modset"}` 探测分组（分组改名后旧键取不到，会静默回落默认值，务必保留这段探测）。
- `default_config.json`：顶层分组 `"Modset"` → `"命名模式"` + `"词库风格"`；新开关 `name_mode.word_style_realistic`（`BoolVal: true`）。`Locales/cz.json` / `ch.json` 三个开关文案补「只影响之后生成的名称」，双语各 **155 键**。
- 词库：14 个 `@写实` 变体（宗教 5 / 国名 3 / 城名文化 4 / 组合件城市 2），合计 1,224 词条；词库总数 437 → **451**。
- 尾空行清扫：451 扫描 / 210 修改（删 210 条尾空行）/ 另剥 5 个 BOM。全档质检 **空名 0 / 规则错误 0 / 警告 96**（改前 58 / 75 / 97）。
- 验证：`run-checks.ps1` 退出 0 —— build 0 error / 0 warning、推演 784、账本 60 用例 1455 断言、资源 451/42/604、架构 0 违例、双语各 155。
- 待实机：重启游戏后 ①设置面板应出现「命名模式」「词库风格」两个分组与三个开关 ②写实默认开时新建王国/城市应出唐朝、临安、关学、灵隐寺一类 ③关掉开关后新名称回到幻想词表 ④确认 `@写实` 文件名在手机上能正常加载（Android 文件名合法，但需实测）。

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

## 归档：2026-11-07 至 2026-11-11 的 HANDOVER §一 状态段（2026-11-12 移出，原文照录）

> 移出原因：§一 只保留最近 3 个工作日。这些段落是当时的实施细节，结论已进 `docs/DECISIONS.md` 对应 D 编号；此处只作历史证据。
> 段落里的相对链接按原 `docs/` 位置书写，从 `archive/` 打开需回退一级。

**2026-11-11 世界全史窗与导出落点（D142，T-20261111-010；静态门禁通过，待实机）**：用户点名三件事——世界尺度事件要有自己的入口、「全部导出」不该挂在国史窗、导出要按存档与时间落进模组的分类文件夹。已落地：①原版「历史」窗（world_history）内注入「世界全史」按钮（`Code/Patches/WorldChronicleEntryPatch.cs`，ScrollWindow.clickShow 与 WorldLogWindow.OnEnable 双 postfix、幂等、不碰播报内容），按钮挂在窗标题「历史」二字上方（m00684/m00685 实机反馈后由窗框下缘上移，取 `ScrollWindow.titleText` 顶边反算、无标题退窗框上沿），点开自建宽窗 `Code/UI/WorldChronicleWindow.cs`（单例、按年分节、长条目不截断、空书占位、窗内「全部导出」并显示真实路径）；②国史窗删除「全部导出」与 `ExportAll()`，只留单件导出；③`Code/Debug/WorldChronicle.cs` 纯逻辑只收五类（立国 / 亡国仅 Removed / 改朝 / 分裂子国视角 / 大战开战与收场），不收改名、单城得失、备注与二档灾异，战争起年失载整条跳过；成文按 m00685 修订：改朝写「无嗣可继，异姓承统」、战事收场直写「A胜，B败」/「两国罢兵」/「胜负未分」、亡国由最后一次失城反查「X为Y所灭」；清君侧/群雄逐鹿（DynasticSchism）本轮不入史（只记 LedgerEvent 且会被裁剪，入史须另立第六类，待用户确认）；④`ExportCenter` 根改 `模组目录/导出/`，动作目录 `存档N_yyyyMMdd-HHmmss`（未存档 `未存档_`，撞名 `_2`/`_3`，永不覆盖），不可写回退 `persistentDataPath/中文名导出` 并由 `LastRoot`/`UsedFallback` 报告，索引新增「导出目录」行；分类增 `07-世界全史`（《世界全史_第N年.txt》，空书写占位句）。静态验证：`verify-build` 0 error / 0 warning；六点修订后 `scripts/verify-ledger.ps1` 195 用例 / 3983 断言 / 0 失败（新增「亡国写灭国者」「改朝国号未变」）；上一轮完整 `run-checks.ps1` 退出码 0、`all checks passed`（继承 1229/0；当时 ledger 193/3974/0；naming-sim 7858/81/0；naming-runtime 6 cases / 52290；assets 563/42/605；realm-suffixes 未分类 0；name-quality 0 error / 27 warnings；vanilla-contract 89 处一致；architecture 0），六点修订后完整 `run-checks.ps1` 退出码 0、`all checks passed`（ledger 195 用例 / 3983 断言 / 0 失败，其余同上）。**未进游戏**，按 `CHECKLIST_INGAME.md` §46 验收（按钮位置与观感、宽窗排版与滚动、导出提示真实路径、多存档切换目录名、只读回退、三句文案）。未 commit / push / pack。

**2026-11-11 史书符号隔断、女性改朝太祖禁令与群雄逐鹿可观测性（D139–D141，宪法 v1.16，T-20261111-009；静态门禁通过，待实机）**：三项用户点名修复已落地。①**符号隔断与去叠字**：正文只用「」，事件专名（战名/盟名）整段括起、国号值括起，人名/国名/城名不加；`ChronicleText` 新增 `Quoted` / `HasWarSuffix` / `WarTitle` / `HasAllianceSuffix` / `AllianceTitle`，战名自带「之役/之战/之乱/起义/革命/反正/勤王/保卫战/决战」等后缀时不再补「之役」，盟名末字为「盟/会/约/军/邦」时不再补「之盟」；死亡战殁、开战/结年、同盟成立/解散、初号/国号全部走这组函数，save12 里的 10 条「之役之役」类今后不再产生。②**女性改朝太祖**：宪法 v1.16 新增 §11.21，废止 11.9.6a 的平权例外；`SuccessionKernel.PickLord` / `PickSage` 在资格层硬拦女性，无合格男性落 `SuccessionPending`；既有王朝内女性按法度继位（`Heir`）不受影响；save12 六条旧女性太祖按既成事实保留（11.16.6）。③**群雄逐鹿可观测性**：`LedgerEvent` 增 `wars`（清君侧开战家数，旧档按 0 读），`roll` 降为旧档兼容字段、新事件不再写，`RecordSchism` 删 `pRoll`，报告改显示「开战家数=N」；删除无调用者的 `SuccessionBoundary.SchismGate`，`CanSchism` 与宪法 11.11 注释/条文改口 11.18。静态验证：build 0/0；`run-checks.ps1` 退出码 0 且 `all checks passed`（继承推演 1229/0、ledger 193 用例 / 3974 断言 / 0 失败、assets 563/42/605、realm-suffixes 未分类 0、name-quality 0 error / 27 warnings、vanilla-contract 87 处、architecture 0）。**未进游戏**，实机按 `CHECKLIST_INGAME.md` §42–§45 验收。用户要求的第④项（质量小队全面审计后端规则层、代码质量、注释与代码、文档与代码一致性）已完成：audit-docs 与 audit-rules 两份只读报告（P0 无）已逐条整改，代码/注释/文档/用例同步，整改清单附在 D141 末尾；新增遗留验收见 §45。

**2026-11-11 君主死亡叙述六体（D138，T-20261111-008；静态门禁通过，待实机）**：用户要求把死因归为 5–6 类、各用不同史书体，并点名删除「临终受…攻击」。已落地：叙述分寿终（崩）、病殁（遇疫/寝疾）、遇弑、战殁、横死（饥馑/中毒/溺水/焚火/天罚/邪祟/化异/兽害）、暴崩（失载按年龄病笃/暴崩/崩）；新增 `DeathCauseIllness="病殁"`、`DeathCauseViolent="横死"` 与 `DeathFact.detail`（原版 AttackType 只供成句选词，不落盘）；`DeathClassification` 把 Age、Plague/Infection/AshFever、Tumor、Starvation/Poison/Drowning/Water/Fire/Acid/Gravity/Explosion/Divine/Metamorphosis/Smile、Eaten、None 分别归入六体，`Other`/`Weapon` 保留旧证据链；未知死因分支删除「临终受…攻击」。`CHRONICLE_STYLE` §四/§十、D138、CHECKLIST §41 已同步；旧档 `deathNarrative` 仍永久冻结（D137）。静态验证：build 0 error / 0 warning、succession 1226/0、ledger 183 用例 / 3889 断言 / 0 失败、`run-checks.ps1` 退出码 0 且 `all checks passed`；未进游戏，实机按 `CHECKLIST_INGAME.md` §41 验收。

**2026-11-11 死因失载改写与写实国名后缀（D136/D137，T-20261111-007；静态门禁通过，待实机）**：用户要求国王死因不再写「失载」，按年龄改为「病笃，崩于X」（≥60）/「暴崩于X」（<60）/「崩于X」（年龄缺）；`ChronicleText.DeathSentence` 已改，`deathCause` 仍记「未知」，不编病因/凶手。`RealmName` 补 21 条写实国名后缀（联合酋长国、伊斯兰共和国、教区、汗庭、忽里勒台等），检查器扩扫全部 `word_libraries/**/写实素材/*国名后缀*` 并作硬门禁；`CHRONICLE_STYLE` §四已同步。旧档 `deathNarrative` 永久冻结、75 条「死因失载」保持原样，永不迁移（旧档仅测试数据，D137）。静态验证：build 0/0、succession 1213/0、ledger 183/3881/0、run-checks `all checks passed`；实机按 `CHECKLIST_INGAME.md` §40 验收。理由见 D136/D137。

**2026-11-11 世系图/家谱身份描边与悬停提示（T-20261111-006）**：用户要求按「曾任身份」而非「当前身份」给人物卡描边——国王金、宗子紫、领主银，同时为国王与宗子时按国王金；鼠标悬停给出「第 N 代宗子 / 某王 / 某地领主」多身份说明。已落地：新增 `Code/UI/LineageIdentity.cs` 统一解析身份与优先级（King > Chief > Lord），王号取自 `LineageLedger._actorReigns` 新增的 `CollectReignTitles`，宗子按 `past_chiefs` + `DataS.chief_generations` 取相对本族始祖第 N 世并排除摄理，领主取原版 `City.data.leaderID` 与 `past_rulers`；色号只加在 `UiPalette`（IdentityChief 紫 / IdentityLord 银，国王复用 Gold）；`ClanLineageCanvas` 卡面、图例与悬停接入，`KinWindow` 家谱同步，本纪宗谱因共用画布顺带覆盖；选中态不再抢身份色，改外侧亮白描边环；新增中英/简繁 6 个 Locale 键。静态验证：build 0 error / 0 warning，`run-checks.ps1` 退出码 0 且 `all checks passed`（ledger 183 用例 / 3839 断言 / 0 失败；assets OK；vanilla-contract 87 处一致；architecture 0）。**未进游戏**，悬停、金/紫/银描边、图例与选中环均待实机；旧档不迁移、不新增落盘字段。理由与上限见 DECISIONS D135；实机按 `docs/CHECKLIST_INGAME.md` §39 验收。

**当前命名修订（D131，宪法 v1.14；静态门禁通过，待实机）**：四族三档独立选择、81 种组合、显式模板/词库绑定与族内回退已落地；三族中式西幻仅改人物姓名，短名保留既定姓氏。配置迁移、NML 设置面板、生产命名上下文、质量工具和打包白名单已接通。最终 `run-checks.ps1` 输出 `all checks passed`：build 0 warning；继承推演 1202/0；ledger 183 cases / 3839 assertions / 0 failures；naming-sim 7880 assertions / 81 combinations / 0 failures；naming-runtime-sim 6 cases / 52290 assertions / 15259 production Generate calls / 0 failures；资源 563 库 / 42 文件 / 604 生成器；realm suffixes 0 未分类；name-quality 16950 名、0 error、234 warnings（errors-only）；vanilla-contract 87 处一致；architecture 0。真实 NeoModLoader.dll 反射确认 `OnNormalEnable` / `OnNormalDisable` 为公开实例零参数方法、`_config` 为 `ModConfig`；真实 NML Save/Merge/reload 定向测试 1389 assertions 通过。任务 [T-20261111-004](../.workbuddy/tasks/T-20261111-004.md)，IDC `work-20261111t051014z-e240c690`。

**命名功能待实机**：尚未启动游戏验证设置入口显示、四族点击保存与冷启动、Harmony 回调实际挂接、不同对象新名来源及旧名不回写；按 [CHECKLIST_INGAME.md](CHECKLIST_INGAME.md) §38 验收。工具模拟与真实程序集反射不能替代游戏内 UI/Harmony 验收。未提交、推送、打包发布或写玩家存档。learn-check=due，学习处置待人类决定，未修改长期指导。

**当前争立修订（D127，宪法 v1.13；静态验证通过，待实机）**：用户批准六项方案已落地，规则仅见宪法11.18，句式见CHRONICLE_STYLE十一。纯RebellionPlanner直链sim；无血亲入口尊重旧门且预览不消费；新任幼主/外姓事件只在Install完成检查，旧新族姓及在任城主提前冻结。effects先种子后附城、共用rebellion守方，新增三种DataS v1门，不升DTO；空位participant只认真实在位王任，旧文本与roll哨兵保留。最终全量日志[_tmp/rebellion-run-checks.log](../_tmp/rebellion-run-checks.log)：`all checks passed`，build warnings0，sim1165/0，ledger173用例3742断言0失败，资源563库/42文件/604生成器，name-quality errors0/warnings240（errors-only），vanilla87处一致，architecture0。红灯复现日志`_tmp/rebellion-ledger-red.log`。独立只读审查无确认缺陷，边界缺测已补。任务T-20261110-013，IDC work-20261110t065544z-6f683cb4。

**本轮未验收**：未启动真实游戏；Harmony与internal反射真实执行、种子失败/战争失败、城市归附回调、新君始终在位、新任事件真实保存重载不重复及旧在位不追触发仍待实机。自动测试只覆盖直链纯入口判据、规划与真实账本持久化，不能证明完整effects持久化。learn-check=due，学习窗口处置待人类决定，未修改durable学习指导。未提交、推送、发布或写玩家存档。后文旧版本数字均为历史证据，当前以本段为准。

**当前修复（D120，代码与静态门禁已通过，待实机）**：用户批准的审查缺陷修复已落地，逐项处置与证据见 [T-20261109-014](../.workbuddy/tasks/T-20261109-014.md)。宪法现为 v1.11，账本 DTO v13；朝与王任身份、出生证据、承重/宗祧/分宗、战争退出、任期/死亡及纪年/现场名称已按共同契约修正。2026-11-09 23:05（+08:00）全量 `run-checks` 输出 `all checks passed`，数字见§八。真实出生、皇家提交、摄理年度入口、Harmony战争/死亡时序与UI仍须按验收单§34实机验证。平权换线及多路径择房保持现状，性能索引、Legacy退役和史料在线补核另列后续。旧档歧义保留未知，已丢失或写错的历史不宣称恢复。未提交、未发布、未写真实玩家存档。

**当前规则修订（宪法 v1.12，2026-11-10；代码与静态门禁已通过，全部待实机）**：精灵平权宗祧配套。C21 的「C18 不立女」悬空引用订正到 6.2.1/6.5，精灵平权从「暂不受约束、另议」定为正式例外；C3/C10/2.1.5/7.6.1/11.9.6a/附录 B/C 写明平权女性改朝可为太祖但不得为氏族始祖（皇家族取既有氏族，无族待归宗，不得新建）；6.5.2 母系男性改「不得摄理」向 6.4.1 对齐；`NoteActingChief` 的 NoChief 原因按族法性别出文（「无合法男性宗子」/「无合法女性宗子」/「无合法宗子」）；`SuccessionKernelSim` 补两例 `Equal` 女性宗子。理由见 DECISIONS D124，条文见宪法 11.17，任务卡 T-20261110-008。平权换线、多路径择房与「六处陈旧注释」之外的实机行为不在本轮。

**当前名号修订（D125，2026-11-10；代码与静态门禁已通过，全部待实机）**：谥号/庙号 v3。保留全部恶谥字，改为原版个人层证据门——`ReignRecord` 增 `personalKills/personalLoot/personalLevel/traitMask`，`ReignEvent` 增 `tag`（`ReignTag` 位标），`PersonalChroniclePatch` 在写书/创制/改俗/战盟/仪轨/构乱完成时入账；`ReignScore` 死亡时一次统计，短祚/天灾/战败/得位不正不再自动判恶，殇/伤/冲按年龄，恶谥按 evil/psychopath/lustful/greedy/paranoid/deceitful/hotheaded/madness 与 kills/loot/内乱/灾异/绝盟等证据。庙号按第几任，草头王（朝祚<10年）/幼主/恶谥/亡国不立庙号；祖号只给开国/复国，池尽不借祖号；王号不再拼庙号。账本 DTO v14；旧档不迁移，`--dump-text`/`--audit-titles` 只作测试重算。理由见 D125，任务卡 T-20261110-010。

**当前本纪结构修订（D130，2026-11-11；代码与静态门禁已通过，待实机）**：本纪导出改为卷首 / 卷一诸王 / 卷二补编 / 附卷世系。卷一按 `record.year..EndYear` 只收任内事件；卷二只收跨任战事收场、空位年、去位后死亡，不再复制卷一（save10/save15 dump 卷一卷二完全相同行 0）。普通营建（非新城/迁都/神庙）按十年聚合成「二十三年至二十九年，起货栈三所、码头二座。」，单条保留原句；营建细类写入 `ReignEvent.tag` 第 24–27 位，迁都 bit 28，不升账本版本。新增 `Kingdom.setCapital` 钩子记迁都；附带修 D125 年龄门漏网——`ReignScore.Pick` 改为幼主先走年龄门，不再被 forcedWord 写成荒/厉。理由见 D130，任务卡 T-20261111-003；本纪 UI 逐王行本轮未动。

当前主线：**D79–D109 统一实机验收**（P3 王位接管 → P4 宗祧与分宗 → P5 账本与视图 → P6 UI 与性能；D84–D87 实机反馈修正；D94 播报归因/事件扩充；D95 文言播报设置；D97–D100 Q42–Q49 四阶段修复；D101 本纪卷面收束；D103–D105 国家史/改朝/往昔之国；D106 编年文风；D107 逐战事实与审计修复；D108 死因分类与史书句式；D109 政体断代与国祚重启；D110 导出体系；D111 朝实体化；D112 国号定义修正；D113 国号写入顺序；D114 战事归因；D115 播报称谓与变体；D116 国史纪年合流；D117 宗祧摄理任期化；D118 群雄逐鹿分档与清君侧；D119 史书变体与清君侧纪年；D125 谥号/庙号 v3；D130 本纪结构 v2）。代码全部落地，**统一待实机验收**。
验收口径见 `docs/CHECKLIST_INGAME.md` §9–§10、§20（D94/D95）、§21（D97–D100）、§24（D106）、§25（D107）、§27（D108）、§28（D109）、§29（D110）、§30（D111）、§30.5（D112）、§36（D125）、§37（D130）。D62–D72 是旧内核上的止血，**不是**新内核。

**2026-11-07 最新反馈（Q42–Q49）已按四阶段计划改完（D97–D100）**：行内 `TipButton` 的 `EventTrigger` 阻断滚动/拖动 → 改用 `UiRowTip`；滚动条 3px/alpha .22 → 4px 三档 token + 20px 整轨命中；家谱只有 `RectMask2D` 没有输入链 → viewport/content 三层 + `KinPanInput`，焦点改账本 ID（死者可导航）；本纪无宗谱入口/无语义色/直接展示证据 → 快照宗谱 + 分档配色 + `SuccessionNarrative`（D99），D101 再把每卷「谱」按钮收成工具条「宗谱」总入口、君主格双击进谱，并分离卷次/世次、收束常规承继叙述；死亡播报无正式称谓 → `Kingdom.logKingDead` 源头冻结事实并定谥、`DeathSentence` 稳定变体、DTO v8。根因与四阶段计划见 `docs/archive/superpowers/plans/2026-11-07-chronicle-kin-window-feedback.md`，问题记录见 `docs/archive/ISSUES_2026-11-06.md` Q42–Q49。**代码已改、静态校验全绿，涉及 Unity/EventSystem/Harmony 的行为仍须按 `CHECKLIST_INGAME.md` §21 实机验收。**

**2026-11-08 国家史（D103）C–G + 改朝断代（D104）已落地，统一待实机**：D103 阶段 C 的源头钩子包括建国（`KingdomFoundingPatch`）、改名（`RealmNamer` 唯一入口，建国覆盖不记改名）、改朝（`SuccessionEffects.Install`）、裂国（`PerformSchism` 双侧）、城池转属（`ChronicleSourcePatch`）与正式移除（新增 `KingdomEndPatch` prefix 冻结终局快照）；阶段 D 新增 `CountryHistoryReport` 与 `ChronicleExport.BuildCountryHistory/TryWriteCountryHistory`；阶段 E 的 `LineageReport.BuildHistory` 与 `ChronicleWindow.OpenHistory(long)` 让亡国本纪脱离活 Kingdom；阶段 F 在 `KingdomLineageTab` 增加「国史」入口与范围切换；D105 把「往昔之国」目录从 `CountryHistoryWindow` 独立浮层迁入原版 `windows/list_kingdoms` 左侧页签（`CountryIndexTab`，复用未启用 Dead 槽位），行按原版国家列表骨架排（54×54 DeadKingdom 盾徽仅视觉，取不到退回通用死国盾徽；上排国名 + 状态、下排人口/城/年祚/末王四格），并从传承页移除旧「往昔之国」页脚入口，统一从原版国家列表窗页签进入；`CountryHistoryWindow` 只保留详情/本纪/导出。D105 质量小队修正把年祚/末王/可考性收回 `CountryHistoryReport`（建国年不可考显示 N+、已亡部分可考带「· 部分」、末王缺失写「失载」），并把触屏页签 TipButton 文案改在激活前写入。D104 新增 `DynastyEpochs`/`DynastyScope`，名号池按朝区间取用，报告/导出/本纪/传承页默认本朝并可切全史。**静态校验已全绿（2026-11-08，D105 修正后 run-checks 全过，ledger 105 用例 / 1993 断言 / 0 失败、推演 1041 / 0、build 0/0、资源 OK、架构 0）；实机未跑**：源头钩子的 Harmony 签名与时序、亡国后目录/本纪、名号池与朝界显示、原版国家列表页签注入/切页、窄屏与简繁文案均须按 `docs/CHECKLIST_INGAME.md` 验收。

**2026-11-08 编年文风（D106）已落地，统一待实机**：世界播报死亡句改用 `ChronicleText.WorldTitle`（国家名 + 谥号 + 王，不含庙号；`Regnal` 的国号取都城名时按国家名替换）；即位句改主语前置（「嬴政继位秦国国王」）；新城句改「筑新城 X」（「商国筑新城龟兹」），城名已带「城」时不重复；既有地点营建写「于 X 起 Y」；城新建/城毁/城叛播报补国家名。本纪宗法/战事/城陷模板改为王为施事（「王立某为宗子」「王命别子某出为小宗」「某城陷」）；`AddWarEvent` 接收 attacker/defender/ally，守方获胜不再写「伐 X」。国史改为八节（卷首 / 国号沿革 / 朝代 / 世系 / 战事 / 邦国关系 / 大事 / 国势），卷首叙事化、逐王世系含正常继承、战事写攻守双方，终结原因用「国除」替换「原版移除」。旧档冻结的 `deathNarrative` / `ReignEvent.text` 不重写。**静态校验全绿（run-checks all passed，推演 1047/0、账本 106/2019/0、build 0/0），实机未跑**；按 `docs/CHECKLIST_INGAME.md` §24 验收。存档级文本审查：`Tools/scripts/dump-chronicle-text.ps1 -SaveFolder <存档目录> -Year <当前年>`，输出 `_tmp/text_audit/文本审查_第N年.txt`（逐国国史/本纪 + 可疑模式）。

**2026-11-08 D107 审计修复与逐战国史已落地，统一待实机**：save17 审查（`_tmp/text_audit/文本审查_第332年.txt`）暴露四类问题并已修：①死亡播报仍退回朴素句——原版 `add()` 内先 `getFormatedText`、后由 `add` 后置补死者 `unit_id`，`ChronicleFeed.DeathSentence` 现优先取 `ChronicleDeath.Record`；②亡国本纪起讫/在位/本朝错误（如诃陵国 1–332、末王在位 331 年）——`ChronicleExport.Build` 改取 `CountryRecord.endedYear/endedKnown`，起讫/在位/`EndYear` 贯穿，最后一朝写「末朝」，在位年数含头尾；③文风残留——附卷去「｜」与重复「改朝」、`我折 N` 补空格、十至十九写「十八」、六子补「第六子」、未定谥王号回退「国名+王」；④国史战事整国平铺——新增账本 v10 `wars` / `WarRecord`，开战记战名/发动者/双方/参战者，收场补胜负/伤亡/结束年，国史「战事」逐战成段（战名、开战年在位王、起止、攻守、胜负、本战伤亡），「国势」只做总账；旧档 v9 缺 `wars` 回退旧事件平铺。save17 复跑 dump 可疑模式为「无」（`｜` / `一十` / `王号未定` / `以六子` 均 0）。**静态校验全绿（run-checks all passed，推演 1047/0、账本 114/2077/0、build 0/0），实机未跑**；Harmony 的 `startWar/wonWar/lostWar/madePeace` 与死亡作用域须重启后按 `CHECKLIST_INGAME.md` §25（及 §24）验收。

历史环境排障（NML「所有模组消失」＝目录里的 Windows 保留名 `nul`；启动崩溃＝`Tools/` 桩类型压过游戏类型）已修，细节见 `docs/archive/HANDOVER_LOG_2026-11.md`。

**2026-11-08 死因分类（D108）与政体断代（D109）已落地，统一待实机**：① 死亡播报不再二值——`DeathFacts.Collect` 在死亡前缀一次取齐死因（自然死亡 / 被弑 / 战殁 / 兵害 / 兽害 / 疫 / 未知）、施加暴力的政权名、凶手姓名、在册战名与是否死在都城之外；判据只认现场事实（凶手所属国、`war.isAttacker` 两侧比对、是否人物、`hasTrait("plague"/"infected")`）。文案改表驱动候选句 + 稳定种子选句：他杀一律「为某国兵（姓名）所杀/所弑」，战殁优先「殁于某役」，自然死在都城之外才写「行在」；缺城不写「于」、缺年不写「享年」。**未加任何落盘字段**。② 改朝即政体断代——`CountryRecord.pastPolities` 存已终政体（`endKind = DynastyFall`），本朝 `foundedYear` 重置于改朝年，国祚按政体算；「往昔之国」按政体出行（存续国的本朝不进、前朝进；已亡国两行都在），点进国史按政体切片，导出文件名带朝次；旧档 v10 读档按 `accessionKind` 补前朝（`derived` 标记，只补一遍）。`CountryEventKind.Ended` 仍只归国除，宪法新增 11.13、11.12.1 补一句「亡的是政体」。账本 DTO **v11**，版本号改由 `LineageLedger.FILE_VERSION` 单点维护。**静态校验全绿（run-checks all passed，build 0/0、推演 1058/0、账本 118 用例 / 2147 断言 / 0 失败、assets OK、name-quality 0 error、architecture 0），实机未跑**；按 `CHECKLIST_INGAME.md` §27/§28 验收。
D108当时的internal访问未决项已由D120改为反射取`attackedBy`、`as Actor`与原版`isInWarWith`语义；原版契约校验通过，运行期访问和实际死因命中率仍待实机，见§34。

**2026-11-08 国号定义修正（D112）已落地**：用户指出宪法的国号表述不自洽、史实无据，核对成立。「以族姓为国号」在史书上没有成例（刘裕封宋王故号宋、陈霸先封陈公故号陈，形制全来自封爵封地），旧实现据此造出「国号玉门、国名吴哥国」这种组合。改为**国号 = 国名剥掉政权通名，不截断**，删四参 `Derive` 与 `FromSurname`；改朝时按新国名定号并回填流水，旧档迁移按起始国名重算并 `RebaseReignRealms` 对齐帝号。真实档验证：乌秅国六朝变周/漏卧/隋/梁/元/乌秅，帝号变「东瓯昭襄王」「乌秅荒王」。

**2026-11-08 国号写入顺序修正（D113）已落地，待实机**：真实档 save22 跑 `--audit-save` 报 13 处朝国号与国名不符、9 国国号为空。根因在写路径：改朝时先按旧国名算号、后改名，新朝把上一朝号抄走；建档时又没写号。改为**国号只由国名派生**（`EnsureCountry` 建档即定号；`RecordCountryDynastyChanged` 删外部传号参数），读档起 `NormalizeDynastyRealms` 按国名幂等自愈并 `RebaseReignRealms` 把流水/帝号对齐。save22 副本审计由 13 错误降为 **0 错误 / 31 警告**（17 条读档修正 + 14 条国除提示）；ledger-sim **134 用例 / 2227 断言 / 0 失败**（新增 D113 自愈用例），`run-checks.ps1` **all checks passed**（build 0/0、推演与资源/命名/架构全绿）。落盘要到游戏内下次保存才更新。见 `CHECKLIST_INGAME.md` §30。

**2026-11-08 朝实体化（D111）已落地，待实机**：`CountryRecord.dynasties`（`DynastyRecord`）成为朝的唯一落盘事实，删 `pastPolities` 与七个顶层字段；`PolityView` / `DynastyEpoch` 降为视图，`PolityState` 只作运行时决策。修掉两处数据错误——v11 的 13 个前朝全被贴上下一朝国名（改朝时先改名后取旧名）、在位末任疆域恒为 0。DTO v11 → **v12，不向下兼容**；旧档由 `LegacyPolity` 承接后按 `nameHistory` 迁移纠正。**静态全绿（run-checks all passed、账本 120 用例 / 2175 断言 / 0 失败），真实档回归通过（save21 第 551 年六朝沿革逐项正确）**，实机未跑，按 `CHECKLIST_INGAME.md` §30 验收。

**2026-11-08 导出体系（D110）落地，待实机**：所有导出收进 `<存档目录>/中文名导出/`，按编号分类（`01-世界总览` / `02-国史` / `03-本纪` / `04-传承核查` / `05-数据表` / `06-原始账本`），格式按用途定死（文档 txt 带 BOM、数据表 csv、快照 json），命名只有一处规则（`标题_第N年.ext`，多朝带「（第K朝）」）。整档导出写 `00-索引.txt` 与 `manifest.json`（**2026-11-11 修订**：整档导出入口已移到世界全史窗，根目录改为 `模组目录/导出/存档N_时间戳/`，见 D142；本条其余分类/格式/命名/索引规则仍有效）；单件导出（国史/本纪/传承核查窗口的「导出」）走同一套路径与命名。数据表四张：政体、君主、战事、国家事件；世界总览含存续/已亡两段。**静态校验全绿（run-checks all passed，账本 120 用例 / 2172 断言 / 0 失败），实机未跑**；按 `CHECKLIST_INGAME.md` §29 验收。未决：中文文件名在手机端与同步盘的兼容性、长档整档导出耗时。

**2026-11-09 群雄逐鹿 v1.9（D118）已落地，统一待实机**：用户判断「皇族绝嗣哪有这么和平的交接，大部分时间都是要打着清君侧的名义争夺」，save14 定量证实：79 次继位中真绝嗣 13 次，群雄逐鹿只命中 1 次（1/13 ≈ 7.7%，名义 25%），且命中后仍是和平解体。三项改动——①概率按城数分档：2–3 城 `SCHISM_CHANCE_FEW = 0.70f`、≥4 城 `SCHISM_CHANCE_MANY = 0.85f`（`LineageRules.SchismChance(n)`）；②命中后最强至多 `SCHISM_WAR_REBELS = 2` 家（按 `countUnits` 降序）走 `makeOwnKingdom(pRebellion:true,pFellApart:false)` 并声明原版 `WarTypeLibrary.rebellion` 战争（旧国进攻方，经 AccessTools 调 internal `DiplomacyManager.startWar`），其余城维持和平独立；③择贤收紧——有城主（哪怕全不合格）不再抓路人改朝，返回 `Pending / LORDS_NOT_ELIGIBLE`，只有连一个城主都没有才四维择贤。宪法升 v1.9（11.11.3(c) 一次门订正、11.11.4 分档、11.11.6 清君侧四条、新增 §11.14 理由与代价），DECISIONS 记 D118。推演新增 5 用例（分档边界、清君侧命中/不命中、择贤门槛）。**静态门禁全绿**（见上「静态校验（最新）」）。**待实机**：群雄逐鹿触发率是否上升、清君侧战争是否真实开打（日志键值 `schism kingdom=… rebellion=N` 与战争面板）、旧国首都改朝顺序、单城绝嗣是否仍走领主/择贤；验收项见 `docs/CHECKLIST_INGAME.md` §32。

**2026-11-09 史书变体与清君侧纪年（D119，宪法 v1.10）已落地，统一待实机**：用户批评群雄逐鹿日志「清君侧开战 N 家」太儿戏，并要求「大部分史书与世界事件都增加几种变体（宣战、攻城、讲和等）」。三项改动——①**变体**：新增 `ChronicleText.Pick(seed, options)`，候选[0] 恒为旧句（`seed=0` 逐字等于旧输出）；宣战、受战、总力战、役罢、城陷、失城、结盟、散盟、城叛、裂国、碎国、亡国、开国、公族立/易/绝、宗子立、分宗、空位、营建、饥荒、瘟疫、人口增减与国史开战/收场/得失城，各 2–4 说，种子只取 `StableSeed` / `VariantSeed` / `Seed`（禁 `GetHashCode`、`Random`、时间）；即位与死亡定式不变体。②**账本与日志口径**：`RecordSchism` note 改「国无嗣，诸城自立（；强藩举兵，声言清君侧）」，计数只留字段；开发日志改键值 `[CN_Lineage] schism kingdom=… roll=… self=… rebellion=…`。③**清君侧纪年行**：开战成功后在旧国国史记一条 `REVOLT`（「{城}守臣举兵，声言清君侧。」3 说），史书能读出旗号。宪法升 v1.10（11.11.6.4 纪年行、新增 §11.15），文风规范新增 §十「变体」，DECISIONS 记 D119。测试新增 `Tools/ledger-sim/ChronicleVariantCases.cs` 4 用例，既有精确断言改为候选集断言。**静态门禁全绿**（见上「静态校验（最新）」）。**待实机**：变体读感、同一事件重渲染不换句、清君侧纪年行是否出现在旧国国史、日志是否只剩键值；验收项见 `docs/CHECKLIST_INGAME.md` §33。

**2026-11-09 用户四项内容诉求已落地（D114–D117），统一待实机**：① **战功归因（D114）**——战事记在开战年在位的那一任名下，`WarManager.endWar` postfix 按 `WarRecord.attackerIds/defenderIds` 逐国补记，`ReignRecord.warIds` 去重；reign score 公式不变（战=净胜率，和局不折算）。② **国史纪年（D116）**——删「世系/战事/大事」三节，改为卷首/国号沿革/朝代/纪年/邦国关系/国势六节；即位、开战、城池转属、原版事件、收场、去位落到同一时间轴，同年按 rank（即位 0 < 开战 1 < 城 2 < 事件 3 < 收场 4 < 去位 5）排。③ **播报称谓与变体（D115）**——无谥号回退「国号+王」（秦王，不是秦国王），出奔/去位给 3–4 种稳定变体（同一事件读档不换句），死法不变体，年龄统一「享年」。④ **宗祧摄理（D117）**——皇家空位期改由内核按 6.4.1 出摄理（无摄理人才 `ChiefBlocked` 拦原版）；补王即位时同人转正；`acting_chiefs` 改 `id@起始年` 任期编码，UI 按任期标「摄理」。旧档战功不回溯，只对载入后新收场的战事补记。**静态门禁全绿**（`run-checks.ps1` all checks passed：build 0 error / 0 warning、推演全 PASS、账本 141 用例 / 2290 断言 / 0 失败、assets OK、name-quality 0 error / 239 warning、architecture 0）；对应验收项见 `docs/CHECKLIST_INGAME.md` §31。

**2026-11-09 字体与 UI 规范重整**：随包思源宋体正文／霞鹜文楷标题已在隔离的真实游戏副本验证，缺 bundle 回退 SimSun／KaiTi 通过。NML 流式加载会提前关闭流，已改为 UiFont 直接 LoadFromFile 并持有 bundle；产物及 OFL 位于 AssetBundles。规范 v2 与 ui-design Skill 已重写为秦汉取向、原版组件复用、三种窗口／三种版式；数值归源码，明确现状与目标。证据、构建哈希及限制见 [字体任务](../.workbuddy/tasks/T-20261109-003.md)，规范审查见 [设计任务](../.workbuddy/tasks/T-20261109-004.md)。本轮没有批量迁移页面；公共层后续稳定结果见下段，业务窗口在不同分辨率与语言切换后的观感仍待页面验收。

**2026-11-09 公共 UI 基础设施稳定**：定尺模式在构建前确定，框根统一缩放一次，内容宽高保持逻辑单位；画布尺寸变化时保留逻辑布局并整体适配，重新打开再按新比例构建。字体改为显式 Body/Title 角色，克隆保留角色，本地化回调只恢复已绑定模组文本；原生未绑定 Text 不改。清列表同步停用旧行；拖动提升宿主层级并保留标题把手；UiWindow 返回接入原版导航边界，只关顶层并防同帧连关，Close 幂等。原生页签提示缓存集中刷新，增补字符截断不拆代理对。独立审查未见阻断回归；重复补丁注册另加防重并验证。验证与范围见 [公共层任务](../.workbuddy/tasks/T-20261109-005.md)。**限制**：本轮公共层自动探针不等于所有业务页观感验收；真实键鼠/触屏、整页语言切换与复杂跨 Canvas 排序待验。`ClanTreeWindow` 仍是既有独立 Esc/右键实现，未接入 UiWindow 返回栈。本纪基准页随后已实施，见下段。

**2026-11-09 本纪第一张实机基准页**：阅读窗收为 800×880 设计上限，阅读专用字号与行距独立于原版表格；页首及工具按测量换行，卷次/世次侧栏、君主全称、承继/任期和编年正文分层，长事迹与谥法注完整测高，竖屏纪年改为正文上方。旧 UGUI 的闭标点行首问题按实际 TextGenerator 断行纠正，仅改展示换行，不改账本/导出原文。附带修正本纪标题的嵌套按下/点击归属，单击/双击不再被外层 Button 吞掉，拖动仍交 ScrollRect。**已在隔离真实游戏中调用生产 OpenHistory**，以三朝十八任长文内存样本留取横屏 1280×900、竖屏 720×1280 的收起/展开/标注/全史/卷末/空态截图；每种分辨率探针均 1819 通过/0 失败，公共层与标题路由回归 53/0。最终 run-checks 通过（build 0 error/0 warning CS，继承 1086/0，账本 145 用例/2302 断言/0 失败；命名质量仍有 239 条既存 warning）。证据及重跑方式见 [本纪任务](../.workbuddy/tasks/T-20261109-006.md)。**覆盖边界**：程序化控件回调/滚轮/拖动不是人工键鼠或手机触屏证明；活王入口、宗谱跨窗导航、整页简繁切换、真实玩家存档与磁盘导出仍待玩家世界验收。本轮未迁移其他页面，未提交或打包。

**2026-11-10 三族写实词库落地（T-20261110-011 / 012，静态门禁通过、待实机）**：按用户口述映射，从借来的 1.5.0 改版只搬 `word_libraries` 现实词条——矮人=阿拉伯、兽人=游牧、精灵=法兰西+西方。新增 `word_libraries/default/写实素材/` 83 个库 / 11870 词条（保留原名，5 个同名库不覆盖），三族 `@写实` 变体 29 个 / 5721 词条；复现脚本 `_tmp/import_realistic.py` 幂等。随后按用户要求修国名/地名隔离：删掉 `default` 与 `W_西幻` 两份 `cities.json` 里三族 city 的 `<城市根词><城市后缀>` 东方写实通用分支（各 3 处），变体生成加东方专名黑名单（剔除精灵国名的「苍灵」、兽人国名的「渤海」等，并去掉精灵城名的「西方城名上」单字词）。国名后缀位受 `check-realm-suffixes.py` 硬门禁，只纳入 `RealmName.cs` 通名表已有的 16 条。验证：`run-checks` `all checks passed`；写实层 default 200 样本 61200 名称 0 error / 0 空名，`W_西幻` / `中式西幻` 各 50 样本 PASS，`style=none` 基线同样 PASS；三族城名/国名样本东方写实词 0 条，反向东方写实词库混入三族词 0 条。**未做**：三族 语言/书、兽人名字中缀、氏族无对应现实词库，写实层回退基础库；文化变体是「现实地名 + 文化」派生。实机出词未验。

**2026-11-10 史书文本落地（D123，句层）**：前几轮把文风规范与修补计划写到纸面（`docs/CHRONICLE_VOICE.md`、`docs/CHRONICLE_STYLE.md`、`docs/TEXT_REPAIR_PLAN.md`），本轮把它接到代码：纪年三入口合一为 `ChronicleText.Year`／`Count`（汉字全范围）、国名剥通名统一走 `RealmName`（修「魏王朝国国除」式双通名）、死亡按身份定词（在位君主死因失载仍写「崩」）、攻守分「克／却敌」与「我折／彼折」、攻城「某军破某城」守方「陷／失／没」、17 种灾异东方化并成对（冰煞／火煞）、未识别灾异打 `asset_id`、卷首八行标签改叙述句并并入末王与量词、胜负总账零不记（`WarTallyText` 三处共用）、疆域不变的量只报终值、国史纪年改「年＋任序＋相位」双键排序、城池句补主语「王」。**静态门禁全绿**（`verify-build` 0 error / 0 warning；`run-checks` 168 用例 / 3627 断言 / 0 failures，assets OK、name-quality 0 error、vanilla-contract 82 处一致、architecture 0）；save15 第 319 年 dump 6199 行复核，重算路径的阿拉伯纪年、零项总账、「城由 0 至 0」、悬空「末王 X。」均 0 命中。**口径**：已落盘 `reignEvent.text`／`deathNarrative` 不重算，旧档仍见「王朝国」「，地在」「王师」，不得据此判回归；`docs/TEXT_REPAIR_PLAN.md` §六之一 有分类计数表。**未做**：卷二编年去留、年号附注、`Locales`、B3 即位补关系、A5 谥号互斥、E3 余下长句、F 门禁化、实机目视。

### §一 环境表中被替换的旧行（原文）

| 静态校验 | 2026-11-08 D103 C–G + D104 + D105 + D106 + D107 后全量复跑全绿：整树编译 0 error / 0 warning CS、推演 **1047 通过 / 0 失败**、账本 **114 用例 / 2077 断言 / 0 失败**（含 D103 国家史 12 条、D104 朝纪 8 条、D105 目录轻量口径 1 条、D106 国史世系/战事 1 条、D107 逐战/亡国本纪/文风 8 条）、资源 451 词库 / 42 文件 / 604 生成器、双语各 196 键、命名质量 0 error / 239 warning、架构 0 违例；内核基准 2000 候选 **0.043 ms/次** |
| 静态校验（最新） | 2026-11-12 D144（账本落盘修复 + 三处小修 + 守卫建议）全量门禁通过：build 0 error / 0 warning、继承推演 1229/0、账本 **201 用例 / 4043 断言 / 0 失败**、naming-sim 7858 断言/81 组合/8 迁移/0 失败、naming-runtime 6 用例/52290 断言/15259 次生成/0 失败、assets 563库/42文件/605生成器、realm-suffixes 未分类0、name-quality 0 error / 27 warnings（errors-only，50样本）、vanilla-contract 89处一致、architecture 0；`run-checks.ps1` 退出码 0，summary `all checks passed`（日志 `_tmp/checks-run-002740.log`）。D143 及更早结果仅作历史证据 |
| 静态校验（2026-11-11） | 2026-11-11 D139–D141 及质量审计整改（符号隔断 / 女性改朝太祖 / 群雄逐鹿观测 / 规则层整改）全量门禁通过：build 0 error / 0 warning、继承推演 1229/0、账本 193用例/3974断言/0失败、assets 563库/42文件/605生成器、realm-suffixes 未分类0、name-quality 0 error / 27 warnings（errors-only，50样本）、vanilla-contract 87处一致、architecture 0；`run-checks.ps1` 退出码 0，summary `all checks passed`。D138 及更早结果仅作历史证据 |
| 静态校验（历史） | 2026-11-10 19:19 D124（宪法 v1.12）：build 0/0、推演 1135/0、账本 168/3627/0、assets OK、name-quality 0 error、vanilla-contract 82处、architecture 0；日志 `_tmp/run_checks_20261110.log` |
| 实机验证 | **大面积未验收**。D84–D87 修的是实机反馈项：本纪注文/年号、核查表收口与宽度、世系图拖动/卡片/父母入口、失宗记录、宗子摄理、配偶开关与排行称谓；D94 的播报归因/事件扩充、D95 的文言开关也全部**待实机**。**D97–D100（Q42–Q49：列表输入与滚动条、家谱平移与亡者焦点、本纪宗谱入口/语义配色/承继叙述、死亡事实冻结与 DTO v8）同样只过了静态校验，待实机**。女性继承（Q41）、分宗次数（Q1）、宗子表（Q2）仍需按清单逐项核对。台账见 `docs/archive/ISSUES_2026-11-06.md` |
| **实机（save16）** | 2026-11-08 实跑 **518 年**：女性继位 **0**、分宗 **14/148**、硬性违宪 **0**；9 条「越过在世直系」逐条复核为审计误报（7 条改朝 + 2 条只余女性），修正口径后疑点 **0**；群雄逐鹿 3 次、空位待续 3 次。发现并修复：`Kingdom.logKingDead` / `Alliance.leave` 两处 Harmony 参数编号越界、`FreezeDeath` 把已死 Actor 判成不可用、N22 一岁入族绕过上限。**需重启游戏复验修复**；报告见 `docs/audit/save16_*.md` |

## 2026-11-14：HANDOVER 精简前全文快照（逐字保留）

下面是 2026-11-14 文档精简前的 `docs/HANDOVER.md` 全文。精简只做搬家与降级：§1.1 九轮逐条说明、§八 逐步校验表、§十 缺陷长文、§十一 UI 续接叙事都留在这里，正文只留「现在是什么、哪里没验、下一步」。
**不要按本段判断当前状态。**

```markdown
# 交接文档

接手入口。先看完本文，再按第三节决定读哪份细节文档。
`AGENTS.md` 管「改代码要守什么规矩」，本文管「现在是什么状态、东西在哪、哪里还没做完」。

---

## 一、当前状态（2026-11-14）

> 本节只留**最近 3 个工作日**的状态，单轮 ≤6 行；更早的长文已移入 `docs/archive/HANDOVER_LOG_2026-11.md`（2026-11-07 至 2026-11-11 状态段，2026-11-12 移出）。理由查 `docs/DECISIONS.md` 的 D 编号。

| 项 | 值 |
|---|---|
| 游戏 / 加载器 | WorldBox 0.51.2；NeoModLoader 1.2.1.1（BepInEx + Harmony） |
| 模组形态 | 无预编译 DLL；NML 运行时编译模组目录全部 `.cs`（含 `Tools/`，本地工具须条件编译隔离） |
| 模组名 / 署名 | **中文名宗法制**（原作「一米中文名」）；Inmny（一米，原作）；凸( →_→ )凸（宗法扩展），太一，康康（维护）。GUID 仍为 `一米_中文名`，配置/存档/下游依赖不变 |
| **规则版本** | `docs/PATRIARCHAL_CONSTITUTION.md` **v1.28**（v1.28：母系法度废止，法度只剩父系与平权（精灵）、只由种族判定；太守由宗法任命（硬门 + 本城→有族→年长→id），见 2.3／2.4／2.7／11.32 / D170；v1.27：无地之国跨一年即按原版 `removeObject` 注销、王位空悬改每游戏年主动巡检、无前任同样计时、空位结论带池子证据（到期裂国沿用 11.18 的忠诚判据），见 5.5／5.6／11.31 / D168；v1.26：外亲（经女之枝）一律不标嫡庶，只写外孙／外曾孙，见 3.5.4／11.30 / D167；v1.25：文化接管——唯一「平权」文化供精灵王国使用、所有文化只剥 `matriarchy`、拦下原版 `BehChangeKingdomCulture`，法度仍只由种族判定，见 2.6／11.29 / D166；v1.24：王位空悬满十年强制群雄逐鹿，见 5.5／11.27 / D163；v1.23：记录保留上限提高与诊断快照自适应节流，见 11.26 / D161；v1.22：宗祧空位兜底摄理与锚点回填，见 6.4.6／6.4.7／11.25 / D160；v1.21：太祖不能再立族时由现任国王补立根族，见 8.3.7 / D158；v1.20：下代称谓排行按房序、嫡庶按整条链，见 3.5.4／11.24 / D152；v1.19：血亲禁婚——直系不计代、旁系止于三代（max≤2），见 8.7／11.23 / D150；v1.18：礼制内建族不重复裁决、分宗建族被驳回必须整体放弃，见 8.3.7／8.5.6 / D149；v1.17：族规模改软水位 + 硬保险丝、分宗改宗族巡检、建族单入口、君统直系不分，见 8.1.5／8.3.7／8.4.4／8.5.2／8.5.13／11.9.1(6) / D147；更早 11.9–11.21 的版本记录见宪法 11.6 表） |
| 已实现（代码） | 姓氏、氏族、规模、宗祧、王位继承、绝嗣立后、五服别族、三窗 UI（世系图 / 家谱 / 本纪）、传承核查与历代宗子（原版栏内）、KinIndex 索引与证据层（P1）、纯规则内核（P2）、**王位内核接管（P3，D79）**、宗祧/分宗候选池去脏缓存（D80）、**宗祧内核与分宗调度（P4，D81）**、**账本事件与幼主辅政（P5，D82）**、**UI/性能（P6，D83）**、**播报归因修复与事件扩充（D94）**、**文言播报模组设置（D95）**、**国家史账本 v9 与 C–G（D103）**、**改朝断代与本朝纪年（D104）**、**往昔之国并入原版国家列表窗（D105）**、**编年文风重写（D106）**、**逐战事实与审计修复（D107）**、**宗族软硬水位与自然分宗 / 建族单入口（D147，宪法 v1.17）**、**血亲禁婚（D150，宪法 v1.19）**、**氏族档案 v15 与往昔氏族目录（D151）**、**下代称谓改按房序与整链嫡庶（D152，宪法 v1.20）**、**氏族档案独立宽窗与自绘统计行（D153）**、**审查 blocker 修复：状态行 tooltip 命中与禁婚缺失父代证据（D154/D155）**、**晚间审查 23 项收口（D156–D159，宪法 v1.21）**、**宗祧空位兜底摄理与锚点回填（D160，宪法 v1.22）**、**记录保留上限提高与诊断快照自适应节流（D161，宪法 v1.23）**、**宗子任期独立成表与《氏族宗子表》导出（D162）**、**王位空悬满十年强制群雄逐鹿（D163，宪法 v1.24）**、**P0 性能整改：空悬重试年配额、人数与王储缓存、直系判定去分配、参数按年月刷新（D164–D165；P0-4 评估后不做）**、**文化接管：平权文化、只剥母系特质、拦下原版换文化（D166，宪法 v1.25）**、**外亲不标嫡庶与纪略双击进宗谱（D167，宪法 v1.26；城主职位改称「太守」）**、**无地之国注销与王位空悬年度巡检（D168，宪法 v1.27）**、**谥法两轴 P0：谥字库 133 字、补典走 `A()`（D169）**、**谥法两轴 P1：`TitlingAxes` 纯逻辑（A/B/C 与 R1–R5 判定，未接选字）**、**谥法两轴 P2：`Evaluate` 接 `TitlingAxes.Judge`、删 `DarkCandidate`、亲杀不再单独成罪（D171）**、**法度二档与太守宗法任命（D170，宪法 v1.28）**。全部**未实机** |
| 内核接管范围 | P3：`KingdomBehCheckKing.execute` 无王分支整体接管；两个 `SuccessionTool` 只读适配器；`setKing` 闸门；`trySetRoyalClan` 受控；`reigned_ids`。P4：`Clan.getNextChief` 走 `SelectChief`；NoChief 摄理；分宗事件只标脏、每 10 游戏年巡检（D147 取代原「每游戏年处理 + 20 年维护」）。P5：DTO v7 事件流 / 事务 id / 幼主辅政 / `reigned_ids` 账本重建。P6：字号 10/9/8/7、家谱裁剪与焦点钉、本纪右列夹取、空位提示、Pending 年度节流、N=2000 基准 0.043 ms。D87：账本节点补 `partner`（旧档兼容），世系图配偶卫星卡与全图排行 |
| 静态校验（最新） | 2026-11-14 T-20261114-011（D171，谥法两轴 P2）：build 0 error / 0 warning、继承推演 **1513/0**（谥法 49 例）、账本 **242 用例 / 5279 断言 / 0 失败**、naming-sim 7858 断言、naming-runtime 6 用例/52290 断言/0 失败、assets 563库/42文件/605生成器、name-quality 0 error / 27 warnings（errors-only，50样本）、vanilla-contract **96** 处一致、architecture 0；`run-checks.ps1` 退出码 0，summary `all checks passed`。T-20261114-009（1492/0、5278 断言）及更早结果仅作历史证据。本轮只换判定内核，**已定谥不重算**：新旧判定的谥号差异、恶字字频能否回升都要实机对照；选字层 R6–R9 留 P3 |
| 文档 | 2026-11-08 收口：权威仅 `AGENTS.md` / 宪法 / 本文三份；DECISIONS 记理由，CHECKLIST 为临时验收单，reference/ 为参考，archive/ 为历史。2026-11-13：玩家说明的唯一载体是 `介绍/index.html`（模组设置「模组介绍」经 `Code/UI/ModGuideEntry.cs` 打开，`介绍/` 在 pack-release 白名单与必需目录内；已补禁婚、兜底摄理、宗子任期表、往昔氏族、导出八类）；根目录 `2.x更新说明.txt` 只作发布说明，不进分发白名单；`mod.json` 简介只写总览，不写更新项 |
| 内测反馈 | 收集器随包分发（D91），默认**零提问双击**；triage 接 `audit-save` / `audit-anomalies` / `audit-world`；可选深测 4 条；**首轮内测未开始** |

### 1.1 最近九轮（2026-11-13 至 2026-11-14）

- **T-20261114-011 / D171 谥法两轴 P2：`ReignScore` 接 `TitlingAxes`、删除 `DarkCandidate`**（静态门禁通过，未进游戏）：`Evaluate` 不再自己算 merit——`merit` 公式与五段 if 换成 `ToFacts(pRecord, m)` → `TitlingAxes.Judge(facts)` → 按 `route` 分派（Minor/Mourning/Dark/Weak/其余走 `ApplyUnderlying` 保留乱、灾与上/中分档），`merit` 改存 A，`atrocity/excess/deceit/chaos` 四项私德彻底移出功德；`DarkCandidate` 十六个 if 整段删除，由 `TitlingAxes.DarkWord` 按「得分最高的罪状」取字。**关键修正**：设计单原给 B 的 0.75/1.25/1.5 上限与 R1 的「2 档」算术不相容，照原值炀/灵/荒/携/缪/抗/戾七个恶字全部不可达，故单位统一为「一条独立罪状 1.0、再犯 +0.5、封顶 2.0」。**亲杀不再单独成罪**：`evil + 亲杀 10` 由「必为厉」改为不落恶字（用户 m00126 口径：国王杀人即亲征击杀），只在凶虐 ≥20 人时 +0.5。遭难兜底（户口 ≤−0.3 且 战败/失地 → 哀/愍/悼）移入 `Judge` 作 R5 第三段，未丢。谥法 sim 49 例（含恶字表 15 条逐一断言字与证据），`ledger-sim` 242/5279/0。**遗留（P3）**：恶字重号仍退美字（漕国万易钧判炀、同朝已用炀→末了给「武」）、低治绩仍只落中谥、弱主仍落中谥。见 D171、设计单 §7。
- **谥法实机复核（2026-11-14，只读，未改代码）**：查运行中世界的诊断快照 `C:/Users/lz/AppData/LocalLow/mkarpenko/WorldBox/ChineseName/diag-ledger/cn_lineage_ledger.diag.json`（存档槽里的 `cn_lineage_ledger.json` 只在 `after_save_world` 写，查实机不要等存档）：21 国 / 103 段在位 / 97 段已定谥 / 25 个不同字号，**恶谥 4 例（4%）**，卒年 <15 得恶谥 **0 例**（save10 旧码为 125/255=49%、45 例）——幼主年龄门（`ReignScore.cs:690`、`:963`）实机成立。同时暴露三处选字层缺陷：①同朝重号时 forcedWord 冲突退 `FirstUnusedPositive`，实测「好内失德→武」（`ReignScore.cs:974`）；②隐 15 / 湣 10 / 哀 9 / 殇 9 / 和 8 = 53%，短祚全落中谥、只在本朝去重；③31 个下谥字里 17 个在 16 档 1465 段真账中出现 0 次（Lower 唯一入口是 forcedWord）。设计单已升 v3（R6–R9 + §12），P2 未开工。另记一例待查：车师国·庄展 与 陈朝·龙麟子 在位签名完全相同（1–34 年、51 岁、横死、武成），疑同一段 reign 记在两个王国名下。
- **T-20261114-009 / D170 法度二档（父系/平权）与太守宗法任命**（静态门禁通过，待实机；宪法 v1.28）：实机池子证据写出「城主 1（女 1）」，坐实「父系国诸城皆女太守 → 永久无君」。①母系 `FemaleOnly` 自 v1.28 废止（枚举只为读旧档保留），法度只由种族判定：精灵平权、其余父系，`ResolveGenderMode` 只看种族 id，`LineageCulturePolicy.Resolve` 只判精灵，文化彻底退出判定；上下文只在方向一致时采信 descent，冲突按预设执行并留痕。②新增太守接管：`CityLeaderPatch` 前置换掉原版 `CityBehCheckLeader.execute`，`MagistrateService` 按「硬门（在世/成年/本国/非国王/非现任；父系只男）+ 次序（本城→有族→年长→id）」定人，落笔仍走原版 `City.setLeader`；在位合资格时放行原版让 `checkLeaderClan` 立族；无合格者允许空位、绝不退回女太守；每城每年至多算一次。③旧档就地转：出生上下文不改写，既有女太守首个巡检改任；开关 `ENABLE_MAGISTRATE_TAKEOVER`。见 D170，验收单 §70。
- **T-20261114-008 谥法两轴 P1：`TitlingAxes` 纯逻辑（A/B/C、R1–R5 判定）**（静态门禁通过，未接游戏）：新建 `Code/Debug/TitlingAxes.cs`（自带 `Facts`，不引用 `ReignMetrics`/`Actor`，与 `ReignScore` 同命名空间），暴露 `Merit / Vice / ViceTier / Agency / Judge / IsWeakLord / RouteName`，门槛全收成常量（`DarkFloor=70`、`UpFloor=66` 暂值、弱主四条、`ParanoidUnrestMin=0.3`）；`Judge` 按 R5 → R1 → R2 → R4 → 中谥 写成显式分支，不做权重混合。A 只留事功与治下后果，`atrocity/excess/deceit/chaos` 移出、亲杀完全不计；B 逐条计分并封顶，亲杀仅在凶虐成立时 +0.5。`Tools/sim/TitlingAxesSim.cs` 28 例锁判据（A 精确 72.5、门槛 70 两侧、弱主五个否定条件、R5 两段、C 的次数语义）。**同日四字改档**（用户裁决）：刚→中谥、强→守成、思→上谥文治、野→下谥，故武功档 12/14 未达 90%，其余三档达标；`ledger-sim` 242 例仍全绿（旧朝定谥次序未动）。见设计单 §7 P1。
- **T-20261114-007 / D169 谥法两轴 P0：谥字库 97→133（第二源苏洵《谥法》）**（静态门禁通过，未进游戏）：诊断是「不是门槛松，是池子里没别的水」——旧表单字上 63 / 中 16 / 下 18，上谥是中谥 4 倍，凡有点功业的君主都往美字堆里挤。《逸周书》能再收的字已近枯（余者多为号字或异体），故启用第二源苏洵《谥法》四卷（四库本，168 谥 311 条、明确分恶谥），补 36 字全部走 `A()` 补典层、旧 `W()` 一字未动：武功 5（毅壮刚果强）、守成 5（贞白厚纯谦）、中 14、下 12；新字压低权重并追加在同档末尾，同分先来者胜，故**既有朝代定谥次序不变**。双谥 38→70 判为不可达（凑数只能拆宋明长谥＝造典），弱主族属 P3，闵/饥无典不收。P1 已完成（见下条），P2–P5 未开工，见 `docs/design/TITLING_TWO_AXIS.md`。
- **T-20261114-006 / D168 王位空悬收口：无地之国注销、年度巡检、无前任计时、空位记池子证据**（静态门禁通过，待实机；宪法 v1.27）：实测「十几个国家无君数百年」查出三层原因——①原版 `KingdomManager.removeObject` 全树无调用点，失去全部城市的王国永久残留在列表里（存档里 8 国 `cities=0、pop=1`，骆越国 39 年后再无一条记录）；②空悬确实跑到期过，但 `RebellionPlanner.Build` 要求「非首都 + 忠诚 < 0」，多城国常一个都不满足，每十年记一条 NO_SEED 就完事；③`ApplyVacancyLimit` 对无前任静默早退，既不计时也不记日志。修法：5.6 无地之国跨一个游戏年按原版 `removeObject` 注销；5.5.8 每年主动巡检（`Yearly.VacancySweep`）不再依赖原版 AI 的两处静默早退；5.5.9 无前任同样计时；失败原因分写 NO_SEED_SINGLE／NO_SEED_INELIGIBLE。**同日订正**：初稿让空悬路径跳过忠诚判据，用户指出「看忠诚是后改的、宪法落后」，`pIgnoreLoyalty` 已删、5.5.3 改为沿用 11.18；另加 11.31.7 池子证据（`KingdomDecision.Detail`），空位日志直接写出「血亲 0 · 裂国种子 0 · 城主 1（已即位 1）· 贤者未及评估」。见 D168，验收单 §69。
- **T-20261114-005 / D167 外亲不标嫡庶、纪略双击进宗谱、城主称「太守」**（静态门禁通过，待实机；宪法 v1.26）：①外亲不数嫡庶——`KinAddress.DescendantTerm` 在经女之枝不再拼「嫡/庶」，嫡长女之子由「嫡五外孙」改回「五外孙」，本宗嫡长孙判据不动（宪法 3.5.4／11.30）；②传承纪略的页签与宽窗接上「双击任一行进宗谱」，与本纪共用新建的 `Code/UI/LineageEntry.cs`（校验、提示、日志只有一份），行 tooltip 与页脚都给出可见提示；③世系图图例与人物卡片的城主职位由「领主」改「太守」（「{0} 城主」会与城名里的「城」叠字）。见 D167，验收单 §68。
- **T-20261114-004 / D166 文化接管：平权文化、只剥母系特质、拦下原版换文化**（静态门禁通过，待实机；宪法 v1.25）：莋国案的根因不是继承规则，而是法度的一部分来自会被运行期随机改写的文化特质。法度来源收窄为种族（2.4.1 不动），文化只留可见形态——新增唯一「平权」文化（按名字 + 原始种族识别、抄来源文化的非继承特质与美术、不新增资源）供精灵王国使用；所有文化在 `recalcBaseStats`、`newCulture` 与年度巡检三处只剥 `matriarchy`（其余七项原版继承特质保留）；`BehChangeKingdomCulture` 前置换 false，建国继承与读档写入照旧。旧档读档即剥、就地转父系，不改已固化的出生上下文。见 D166，验收单 §67。
- **T-20261114-002 / D164–D165 P0 性能整改（空悬重试年配额、人数与王储缓存、直系判定去分配、参数按年月刷新）**（静态门禁通过，待实机与 `SlowWatch` 取证）：P0-3 让 `MarkKingdomForRetry` 每国每年最多提前解封一次（未封锁不消耗配额，与宗祧 `ChiefUnblockedThisYear` 同口径）；P0-1 把出生热路径的人数改为「按游戏年重建 + 出生 +1 + 批量迁移作废」，靠硬保险丝 8 人余量切换精确扫描守住规则边界；P0-2 给「王储预览」按王国/年/在位王缓存（换王即失效、王储死亡即重算）；P0-5 把禁婚直系判定的 HashSet/Queue/缓冲提为实例字段；P0-7 让全局命名参数随游戏年月刷新而不是每帧重拼。P0-4（版本号拆结构/展示）评估后放弃，理由写进 D165。详见 `docs/DECISIONS.md` D164、D165 与 `docs/CHECKLIST_INGAME.md` §66。
- **T-20261114-001 / D163 王位空悬满十年强制群雄逐鹿**（静态门禁通过，待实机；宪法 v1.24）：审查单指出「空悬只按年重试、没有年限」，`SuccessionKernel` 两处 `Pending` 在条件不变时等于永久无君——新增 §5.5 与 `KingdomVacancyCore`，王国数据键 `chinese_king_vacant_since` 记起算年，满 `KING_VACANCY_MAX_YEARS = 10` 年即按 11.18 强制裂国一次并重启计时（十年一乱）；母系法度国与无城可裂者保持空悬、每国只记一条；即位清计时，旧档缺键不猜历史。见 D163，验收单 §65。

### 1.2 实机状态与主线

- **大面积未验收**：D84–D87、D94–D95、D97–D100、D110–D130、D144–D170 与 T-20261112-005、T-20261113-012、T-20261113-013、T-20261113-014、T-20261113-015、T-20261113-016、T-20261113-017、T-20261113-018、T-20261113-019、T-20261113-020、T-20261114-001、T-20261114-002、T-20261114-004、T-20261114-005、T-20261114-006、T-20261114-007、T-20261114-008、T-20261114-009 只过静态门禁（D146 另有真实存档导出端到端核对）；逐项按 `docs/CHECKLIST_INGAME.md` §9–§70 走。
- **旧档同名双族不改写**（D137）：实机档 `clan 1` 与 `clan 146` 都叫「寿春苗氏」，后者 `clan_tier=1`、无 `parent_clan_id`、以国王苗修贤为始祖；8.3.7 只保证**新发生**的建族走单入口，不追溯修正旧档，所以该档大宗小宗页仍会把它显示成大宗、世系图仍显示「跨族 · 寿春苗氏」。要修只能新开档或用调试工具手工并族（未做）。
- D62–D72 是旧内核上的止血，**不是**新内核。
- 历史台账与审计：`docs/archive/ISSUES_2026-11-06.md`、`docs/audit/`。

---

## 二、路径

| 用途 | 路径 |
|---|---|
| 模组根目录 | `E:/Game/WorldBox.God.Simulator/Mods/ChineseName/` |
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
| 1 | 本文 | 当前状态、未决项、下一步 |
| 2 | `AGENTS.md` | 工程规矩、代码纪律、构建校验、架构与陷阱 |
| 3 | `docs/PATRIARCHAL_CONSTITUTION.md` | **游戏规则唯一源**（v1.17）：继承、改朝、择贤、群雄逐鹿、宗祧、开国、立族、分宗、族规模 |
| 4 | `docs/DECISIONS.md` | 取舍与理由（只查，不改规则） |
| 5 | `docs/CHECKLIST_INGAME.md` | 当前实机验收单（临时，验收完归档） |
| 6 | `docs/reference/` | 编年数据、UI 设计、原版 UI 逆向、内测流程；以代码为准 |
| 7 | `docs/archive/` | 历史资料（**不要据此实现**） |

继承与宗法条文以宪法为准；任何规格稿、计划稿与宪法冲突时，宪法优先。

---



## 四、变更索引

D50–D104 的取舍与理由全部记在 `docs/DECISIONS.md`；本文只记当前状态，不再维护第二份变更索引。历史日志在 `docs/archive/HANDOVER_LOG_2026-11.md`。

## 五、代码地图

结构与挂接点见 **`docs/CODE_MAP.md`**：分层与依赖方向、四条主链路（命名 / 出生入族 / 继承 / 账本接口面）、游戏方法→补丁挂接点总表、目录职责、纯逻辑可推演白名单、常改路径速查。本文不再复制。

改代码时最常落到这几处：`Constants/DataS.cs`（键）、`Lineage/PatriarchalSystem.cs`（宗法门面）、`Lineage/PatriarchalConstitution.cs`（继承档位）、`Lineage/SuccessionKernel.cs`（王位决策）、`Patches/KingdomSuccessionPatch.cs`（王位接线）、`Debug/LineageLedger.cs`（账本 DTO）。

### 工具

| 路径 | 用途 |
|---|---|
| `Tools/build/ModBuildCheck.csproj` | 引用 Publicized 程序集编译模组整树 `.cs`，排除 `bin/obj`；不要恢复为只编 `Code/` |
| `Tools/sim/SuccessionSim.csproj` + `Program.cs` | 规则推演，链接 `LineageRuleCore.cs` 本体 |
| `Tools/ledger-sim/LedgerSim.csproj` | 链接真实账本代码；`LEDGER_SIM` 隔离游戏类型替身 |
| `scripts/verify-ledger.ps1` | 独立账本回归入口 |
| `Tools/scripts/run-checks.ps1` | 整树编译 + 规则/图谱 + 账本 + 资源，退出码可接 CI |
| `dotnet run --project Tools/sim -- --bench` | P6 内核性能基准（N=2000，当前 0.043 ms/次） |
| `Tools/scripts/audit-save.py` | 只读审计存档继承：死因匹配、谱系重算、违宪/待核/疑点分类 |
| `Tools/scripts/verify-build.ps1` | 只编译 |
| `Tools/scripts/watch-log.ps1` | 实时盯 `Player.log`：过滤 `[CN_Lineage]` / `[CN_Chronicle]` / 异常；`-Once` 看快照，`-Path` 可指 `logs` 目录 |
| `Tools/Test-NameQuality.ps1` | 命名质量权威入口；`run-checks` 以 50 样本挂接（errors-only，输出 `_tmp/name_quality`），全量与 `-Strict` 手动跑 |
| `Tools/scripts/validate-assets.ps1` | 只校验资源与本地化 |
| `Tools/scripts/cache-hit-rate.ps1` | 统计当前 Claude Code 会话的 prompt cache 命中率；`-SessionFile` / `-Last` / `-Json` |
| `dotnet run --project Tools/ledger-sim -- --audit-save <存档目录>` | 新版账本（`LineageLedger.FILE_VERSION`）只读审计：朝表/事件/流水/战争自洽；报告 `_tmp/audit_save/*.md`，退出码 0/1/2 |
| `dotnet run --project Tools/ledger-sim -- --dump-text <存档目录> [年份]` | 本纪全文导出 + 7 类可疑文本模式审查（`_tmp/text_audit`） |
| `Tools/scripts/audit-world.py` / `audit-anomalies.py` | 地图实际状态审计 / 五类异象（旧 v4 口径，v12 档以 `--audit-save` 为准） |
| `DevFeedback.cmd` / `反馈收集器/Feedback.cmd` / `triage-feedback.ps1` | 开发自测一条龙 / 测试者一键反馈包 / 维护者分诊 |
| `Tools/scripts/pack-release.ps1` | 白名单打包 + sha256；输出不得进 `Mods/`（D46） |

**工具总目录（分类、完整参数、输出位置、已知盲区）见 `docs/TOOLS.md`**；本表只列常用入口。

---

## 六、规则

规则唯一源是 `docs/PATRIARCHAL_CONSTITUTION.md`（当前 v1.17；v1.17 族规模软水位与宗族巡检见 8.1.5／8.4.4／8.5.2／8.5.13／8.3.7，v1.16 女性改朝太祖禁令见 11.21，群雄逐鹿按 11.18 确定性规划；既有王位、族属、分宗规则仍在）。本文不重抄条文；代码与推演用例必须服从宪法，冲突时以宪法为准。

## 七、数据契约

键名以 `Code/Constants/DataS.cs` 为准（当前 61 个 `public const string`），禁止别处硬编码；本表只记分组与落盘兼容。

| 组 | 键 |
|---|---|
| 血缘 | `father_id`、`mother_id`、`primary_partner_id`、`primary_partner_evidence_version`、`son_index`、`daughter_index` |
| 族与宗支 | `family_name`、`clan_surname`、`origin_clan`、`ever_clan`、`branch_clan`、`parent_clan_id`、`parent_clan_name`、`founder_generation`、`clan_tier`、`spouse_clan_id` |
| 宗子快照 | `last_chief_{id,father,mother,partner,generation}`、`chief_generations`、`chief_relations`、`acting_chiefs`、`acting_chief_id` |
| 法理证据 | `line_mode`、`line_descent_law`、`line_clan_law`、`line_parent_id`、`line_evidence_version` |
| 法统 | `polity_authority`、`provisional_holder_id`、`dynasty_founder_id` |
| 国王快照 | `last_king_{id,father,mother,partner,generation}`、`last_dynastic_{king,father,mother,partner,generation}` |
| 即位与裂国（P3） | `reigned_ids`（`"id;id;..."`，一生一次）、`schism_rolled_for`（旧版群雄逐鹿一次门，只读兼容；新一次门由 `RebellionPlanner` 版本化键持久化） |
| 幼主辅政（P5） | `regent_id`、`regent_kind`（Mother / ClanElder / RecordedCounsel）、`regent_reason` |

快照存在的原因：国王或宗子死亡后 `Actor` 会被销毁，届时无法再从 `getParents()` 反推亲子关系。`last_dynastic_*` 是 D62 的朝代锚点，专门防女性摄政污染父系链。
账本 DTO 当前为 **v14**（`LineageLedger.FILE_VERSION`）。稳定朝/王任身份、出生证据、逐国战争、任期/死亡与现场名称，以及旧档哨兵和加载迁移，统一见 [编年数据契约](reference/CHRONICLE_DATA.md#朝纪d120v13)。查询保持只读；旧档缺证据不推断，歧义在保存重载后仍保留未知。本文不另列字段语义。

---

## 八、校验

```powershell
Tools/scripts/run-checks.ps1            # 整树编译 + 规则/图谱 + 账本回归 + 资源
Tools/scripts/run-checks.ps1 -Verbose   # 打印每条用例
```

通过标准：编译 0 error 0 warning CS；推演 0 失败；账本 0 失败；资源 OK；架构 0 违例；双语键对齐。

最近一次：2026-11-11 22:52（+08:00）D139–D141 与质量审计整改（宪法 v1.16）全量门禁通过（见上「静态校验（最新）」）；推演逐条见 [_tmp/sim_verbose.log](../_tmp/sim_verbose.log)。前次 D120 日志见 [_tmp/d120-run-checks.log](../_tmp/d120-run-checks.log)。

| 步骤 | 结果 |
|---|---|
| mod-copies | 单一GUID副本，通过 |
| build | 整树Debug编译 0 error / 0 warning |
| succession-sim | **1229通过 / 0失败**，含模糊测试与 D139–D141 新增例（女性改朝→Pending、战殁引号等）；本轮未重跑性能基准 |
| ledger-sim | **193用例 / 3974断言 / 0失败**，含旧档歧义/重载、出生证据、退休死亡、多国离战、史书引号/战名与导出目录隔离 |
| assets | 563词库、42命名文件、605生成器，ch/cz资源通过 |
| name-quality | 50样本 × 339生成器 = 16950名，0 error / 27条既存warning（errors-only通过；未跑Strict） |
| vanilla-contract | 87处AccessTools目标全部与反编译源码一致 |
| architecture | 0违例 |
| summary | `all checks passed` |

这些证明编译、所测规则/账本与资源门禁通过。D124（及 D120）未进游戏：精灵平权的 NoChief 三态文案、既有精灵氏族的女性合法宗子流水、女性太祖的皇家氏族归属仍按 `docs/CHECKLIST_INGAME.md` §10 待实机；真实出生与婚姻、宗祧/摄理/皇家提交、嵌套战争回调与真实死亡、运行期访问权限、UI纪年和导出仍按清单§34待实机；对象替身不证明Harmony时序。
存档审计脚本（只读，不进 `run-checks`）：`python Tools/scripts/audit-save.py save10 --out docs/audit/save10_audit.md`，口径见 `docs/archive/SAVE_AUDIT.md`。

---

## 九、实机验证

完整逐项清单在 `docs/CHECKLIST_INGAME.md`（临时验收单，本轮验收完成后归档）。当前优先：

1. §9 P3 王位接管：无王继位、改朝、群雄逐鹿、一生一次、读档。
2. §10 P4 宗祧与分宗：零分宗（Q1）、宗子摄理、幼主。
3. §20 D94/D95：播报归因与事件扩充、文言开关。
4. §21 D97–D101：Q42–Q49 列表输入/滚动条、家谱平移/亡者焦点、本纪入口与配色、死亡播报。
5. §22 D103/D104：国家史采集、本朝/全史、亡国本纪；§23 D105：往昔之国并入原版国家列表窗页签；§24 D106：播报/本纪/国史文风。

验收发现回归按 Q 编号回查 `docs/archive/ISSUES_2026-11-06.md`；静态校验不能代替 Harmony / EventSystem / UI 行为。

## 十、已知缺陷

### 继承

| 级别 | 问题 | 状态 |
|---|---|---|
| 待实机 | 父系王国连续传女（Q41） | P3 已改：内核在 `MaleOnly` 下不产生女性候选，`setKing` 闸门拦住未审查写入，单城旁路被 execute prefix 覆盖。**代码已接管，行为待实机复验** |
| 待实机 | 四入口各自为政、`setKing` 无闸门 | P3 已改：`execute` 整体接管、两个 picker 退化为适配器、`setKing` 加闸门、`trySetRoyalClan` 事务期受控。**待实机** |
| 待实机 | 分宗 0 次（Q1） | D80 候选池去脏缓存；P4（D81）把分宗改成事件驱动；D147（v1.17）再改为「事件只标脏 + 每 10 游戏年巡检 + 每族每周期最多 1 支 + 60 年/读档全量复算」。**待实机按 §10、§50 复验** |
| 待实机 | 宗子连续摄理（世族 83 年 10+ 摄理） | D120已按宪法v1.11收紧旁支为恰低一代，第五档距离优先；摄理不改合法宗子锚点，合法后继出现后刷新。旧摄理事实不回溯；年度入口与受控转正待§34实机。 |
| 已改 | `SuccessionPending` 无节流 | D81/D83：同游戏年只判一次；出生/死亡/城主变化事件提前解除；每游戏年兜底 |
| 已改 | 改朝 / 裂国缺账本事件 | D82：DTO v7 事件流（`LawfulAccession` / `DynastyEnded` / `DynastyFounded` / `DynasticSchism` / `SuccessionPending` / `RegencyRecorded` / `ChiefAccession` / `NoChief` / `BranchSplit`），带事务 id、roll、城/新国清单 |
| 已改 | 幼主无辅政记录 | D82：`regent_id / regent_kind / regent_reason`，只记录不改法统；核查详情与导出可见 |
| 待实机 | 旧档 `reigned_ids` 不完整 | D82：世界就绪时从账本 `AccessionIds` 合并重建（只增不减）；账本只存近 2000 条（D143，2026-11-11 由 400 提到 2000），更早的仍需实机确认 |

### 族与命名

| 级别 | 问题 | 状态 |
|---|---|---|
| 已改（待实机） | 一岁入族绕过氏族上限（N22） | `ActorAgeNamePatch.SettleFirstYear` 已按出生路径补 `clan.isFull()`（宗子子女放行），与 `PatriarchyPatch` 同口径；旧档已超限成员不回溯，新档复验。 |
| 待修 | 精灵名中间段空串（N21） | 父名段可能拼成空串，出现「奥斯瑞安··月雾」；父名段需回退到首段或两段式。 |
| 已实现 | 外亲不标嫡庶（D167，宪法 v1.26） | `Code/Utils/KinAddress.cs` 的 `DescendantTerm` 在经女之枝不再拼「嫡/庶」，嫡长女之子显示「五外孙」；本宗嫡长孙判据不动（3.5.4／11.30）。已改 `Tools/sim/KinAddressSim.cs` 两条断言。见 `T-20261114-005` |

### 播报与 Harmony

| 级别 | 问题 | 状态 |
|---|---|---|
| 待实机 | `Kingdom.logKingDead` / `Alliance.leave` 参数编号越界 | 2026-11-08 save16 日志实锤：补丁方法把 `__0` 当实例、`__1/__2` 当首参，Harmony 报 `No parameter found at index 1/2`。已改为 `__instance` + `__0/__1`；`ChronicleSourcePatch` 汇总日志现在会报失败数。**需重启复验**。 |
| 已修（待实机） | 死亡播报仍退回朴素句 | 根因：`FreezeDeath` 用 `KinUtils.IsAvailable`（内部 `isRekt()`）判活，而 `Kingdom.logKingDead` 调用时 Actor 已 `setAlive(false)`，冻结永远返回 null。已改为只校验 `data`；并加「冻结未命中」「退回朴素句」两条日志。**需重启复验**。 |

### UI（P6 代码已改，待实机）

| 级别 | 问题 | 状态 |
|---|---|---|
| P0 | 家谱/世系图拖不动（Q37/Q48） | D83/D84：世系图左键拖动画布（不再拖窗口）；家谱内容裁剪、卡片缩到 0.78；框面拖动已撤，只留标题牌。**D98**：家谱补 viewport/content 两层与 `KinPanInput`（中键/左键拖过阈值），卡片上经 `KinPanRelay` 转发。**D129**：补 `IScrollHandler`（滚轮缩放 0.6–2.2、指针锚定）。**D132**：`ClampAxis` 旧规则「内容短于视口就锁死」是「拖不动」的真因（家谱谱面永远比视口窄），改为自由平移 + 两端各留 56；世次竖栏由窗左沿改为贴树左缘。**待实机** |
| P0 | 君主纪略列表停在行上滚不动、中部拖不动（Q42） | **D97**：行内 `TipButton` 的 `EventTrigger` 阻断冒泡，改用 `UiRowTip`。**待实机** |
| P1 | 滚动条太淡、只能最右缘命中（Q43） | **D97**：4px 暖金手柄 + 淡轨道 + 20px 整轨命中，点/拖任意位置定位。**待实机** |
| P1 | 本纪无直达宗谱、文字同色、详情给证据串（Q44/Q45/Q46） | **D99**：快照宗谱、称谓拆段分色 + 语义档位、`SuccessionNarrative` 与证据分层；**D101**：废止每卷「谱」按钮，改工具条「宗谱」总入口 + 双击君主名，卷次/世次分离，常规承继叙述不再占行。**待实机** |
| P1 | 死亡播报无正式称谓、缺死亡城/享年（Q47） | **D100**：`Kingdom.logKingDead` 源头冻结并定谥，`DeathSentence` 稳定变体，DTO v8。**待实机** |
| P0 | 家谱不能定位亡者（Q49） | **D98**：焦点改账本 ID，死者可切换、可看亲属；「地图定位」仍要求活 Actor。**待实机** |
| P0 | 换人后家谱不跟随焦点（Q38） | D83：`_pinnedId` 钉住卡片点击的焦点，面板真换人才解除 |
| P1 | 本纪右列被裁（Q39） | D83：`UiWindow` 框面最终夹进画布并按宽高比回算 `designScale`；D84：本纪直系注文删「共祖/继任一线」，旁支路径正向 |
| P1 | 字号大于原版（Q40） | D83/D84：`UiPalette` 降至 10/8/7/6；传承核查帝系 7 号；世系图默认缩放 0.8–0.85 |
| 已实现 | 纪略双击进宗谱（D167） | 新建 `Code/UI/LineageEntry.cs` 承接校验/提示/日志，本纪 `Code/UI/ChronicleWindow.cs`、纪略页签 `Code/UI/KingdomLineageTab.cs`、纪略宽窗 `Code/UI/KingdomLineageWindow.cs` 三处共用；行由 `Code/UI/KingdomLineageTable.cs` 的 `Row(row, OpenLineage)` 挂 `UiDoubleClick`，tooltip 与页脚都有可见提示。实机需确认双击不与单击/悬停打架。见 `T-20261114-005` |
| P1 | 传承核查列宽在 268 栏内仍偶发压列 | 仍待实机量 prefab 列宽 |
| P1 | 往昔之国目录仍是独立浮层，不像原版列表窗（用户 2026-11-08 要求原版 UI） | **D105**：并入原版 `windows/list_kingdoms` 左侧页签（复用未启用 `Dead` 槽位），`CountryIndexTab` + `ClanScrollList` + 原版 `title_list` 克隆；国史详情保留浮层。**待实机** |

### 结构债

- `KinIndex` 已建（D75）：children 邻接与出生序改查表，`Prove` 走上溯闭包（每候选一次，仍不是距离表）。剩下：`living_by_kingdom` / `male_living_by_kingdom` / `leaders_by_kingdom` / `clan_members_by_provenance` / `descendants_by_root` 未建；当前王位候选仍是「全图活人 + Prove」，Pending 已按年节流，基准见 D83。
- `GenealogyArchive.Repository` 每次访问都 new；`Clan.units` 已不再作为宗祧/分宗候选池（D80/D81）。
- P5 的「五窗统一 ViewModel」以 `LineageReport` + 账本事件实现；没有另造一层 `LineageViewModel` 空壳。族谱/家谱仍读 `ClanHistoryTab` 的 DataS 快照，后续若出现数据不一致再收口。
- 文档已于 2026-11-08 收口：规则=宪法、现状=HANDOVER、理由=DECISIONS、工程规矩=AGENTS；其余在 `docs/reference/` 与 `docs/archive/`，不再维护第二份规则摘要或变更索引。

---

历史问题明细与 2026-11-06 台账见 `docs/archive/ISSUES_2026-11-06.md`。

## 十一、下一步

**D120修复续接**：代码与静态门禁已收口，下一步按`CHECKLIST_INGAME.md` §34验证真实出生/婚姻、摄理年度与皇家提交、战争/死亡回调以及UI。平权换线与多路径择房须后续裁决；性能索引、Legacy全面退役、史料在线补核未实施。学习检查为due，已有策展候选待人工处置，未改长期指导、未重置窗口。下方UI续接属于并行工作，保持其原有范围。

**2026-11-09 UI 续接入口**：先审 HTML，再迁游戏；最终确认为“暖墨绿底、米白正文、克制旧金、深褐控件、原版像素边框、紧凑史册排版”。

- **九页离线样稿（已审）**：审阅 [完整九页离线样稿](../.workbuddy/demo/all-ui-native-standalone.html)，含国史、本纪、往昔之国、氏族宗谱、国家传承核查、人物世系、大宗小宗、个人亲属与总览。已按用户纠正取消虚构三合一“历代表”，保留氏族/国家实际上下文；画布独立采用 8px 原版薄边框，说明收进抽屉，1280×900 预览中人物世系实际画布高 701px（约 82%）。两子代理交付后主线程整合与最终纠正，22:06–22:10（+08:00）九页/四视口检查 169 项、实际单文件 229 项、阅读与列表 99 项、另六组画布场景均通过；未变化的国史沿用 21:55 的 85 项结果，详情见 [T-011](../.workbuddy/tasks/T-20261109-011.md)。旧 [T-008](../.workbuddy/tasks/T-20261109-008.md)/[T-009](../.workbuddy/tasks/T-20261109-009.md) 保留作对照，不再优先审卷轴版。
- **国史阅读窗（已迁入，第一扇）**：2026-11-09 23:13 起 [CountryHistoryWindow](../Code/UI/CountryHistoryWindow.cs) 直接借原版 `windowBig` 精灵做九宫格窗框（不再 `Sprite.Create`——图集 `rect` 与运行期取样区不同源，会取到空白区），新增限定使用的 [UiNativeReader](../Code/UI/Kit/UiNativeReader.cs) 与 `UiPalette` 阅读语义令牌；正文改连续测高 + 章节导航 + 单滚动视口，空国不再重复「国史」主标题。隔离 Unity 探针横屏 1280×900、竖屏 720×1280 各 1047 项通过 / 0 失败，`verify-build` 0 error / 0 warning、架构 0 违例；证据 `.workbuddy/shots/country-history-probe-verify2-20261109-231338-409-f3f5f059` 与 `.workbuddy/shots/country-history-probe-fix1-portrait-20261109-230957-967-3bddd375`，卡片 [T-015](../.workbuddy/tasks/T-20261109-015.md)。真实鼠标/触控、真实存档与手机端未实机。
- **国家传承核查宽窗（形态 B，已实现）**：2026-11-09 23:35 起表格渲染抽到 [KingdomLineageTable](../Code/UI/KingdomLineageTable.cs)（[KingdomLineageTab](../Code/UI/KingdomLineageTab.cs) 页签不变，仅改用共享 `Writer` 并在页脚加「宽窗」入口），新增 [KingdomLineageWindow](../Code/UI/KingdomLineageWindow.cs) 按 `kingdomId` 打开；活国走 `LineageReport.Build`、亡国/无活体退 `BuildHistory`，工具行含范围/本纪/国史/导出；空国与失载仍走同一表体，亡国导出只读。隔离 Unity 探针横屏 1280×900、竖屏 720×1280 各 102 项通过 / 0 失败（含 24 行长表滚动到底、同 id 重开单例、`TryCloseTopmost`、空国「尚无继位记录」），`verify-build` 0 error / 0 warning、架构 0 违例；证据 `.workbuddy/shots/kingdom-lineage-probe-long-1280-20261109-233411-810-56ac77e8` 与 `.workbuddy/shots/kingdom-lineage-probe-long-720-20261109-233500-443-3474a787`，卡片 [T-016](../.workbuddy/tasks/T-20261109-016.md)。页签内嵌表的真实点击、活 Kingdom 场景与真实鼠标/触控仍待实机。
- **氏族宗谱宽窗（形态 B，已实现）**：2026-11-09 23:52 起宗子表抽到共享 [ClanChiefTable](../Code/UI/ClanChiefTable.cs)（[ClanHistoryTab](../Code/UI/ClanHistoryTab.cs) 页签不变，页脚加「宽窗」入口），新增 [ClanHistoryWindow](../Code/UI/ClanHistoryWindow.cs)，按氏族打开，含世系图/大宗小宗两个既有全屏入口；空族「尚无宗子记录」、摄理不占序号、始祖与第 N 世沿用原口径。隔离 Unity 探针横屏 1280×900、竖屏 720×1280 各 48 项通过 / 0 失败（含 24 行长表滚动、同族重开单例、换族自动关窗、`TryCloseTopmost`、空族页脚），`verify-build` 0 error / 0 warning、架构 0 违例；证据 `.workbuddy/shots/clan-history-probe-clan-wide-1280-20261109-235119-106-c12a276a` 与 `.workbuddy/shots/clan-history-probe-clan-wide-720-20261109-235204-699-8f3ae76e`，卡片 [T-017](../.workbuddy/tasks/T-20261109-017.md)。页签内嵌表的真实点击、真实氏族、真实鼠标/触控仍待实机。
- **宽窗字号分层（2026-11-10，已验）**：两扇宽窗表格行改用 `UiPalette.ReaderDetailSize` 16、表头/页脚 `ReaderNoteSize` 14，行高 38（传承核查）/52（宗谱）；窄页签仍为 `DetailSize` 8 与 26/28 行高，调用方不传宽档。隔离 Unity 探针横屏 1280×900、竖屏 720×1280：传承核查各 108 项通过 / 0 失败，宗谱各 50 项通过 / 0 失败；断言按表头 32/28 与数据行 38/52 分开取，并接受窄屏长名按既有 `UiTextFit` 截断。证据 `.workbuddy/shots/kingdom-lineage-probe-wide-font-1280-clean-20261110-001734-704-25b07f30`、`.workbuddy/shots/kingdom-lineage-probe-wide-font-720-20261110-001330-647-a639867b`、`.workbuddy/shots/clan-history-probe-wide-font-clan-1280-20261110-001543-406-786717c3`、`.workbuddy/shots/clan-history-probe-wide-font-clan-720-20261110-001620-219-be20cb63`；`verify-build` exit0、0 error / 0 warning，架构 0 违例。复盘 A/B/C 已落：[D121](DECISIONS.md)、[UI 规范 v2.1](reference/UI_DESIGN_SYSTEM.md) 与本节拆分，卡片 [T-001](../.workbuddy/tasks/T-20261110-001.md)。
- **往昔之国双入口（形态 B，已实现）**：2026-11-10 起目录数据与文本口径（国名 / 末君 / 国祚 / 终局 / 状态 / 起讫 / 盾徽）抽到新 [CountryIndexData](../Code/UI/CountryIndexData.cs)，原版 `list_kingdoms` 页签 [CountryIndexTab](../Code/UI/CountryIndexTab.cs) 不删骨架、只统一视觉（`Reader*` 暖色、像素死国徽章、标题栏下说明、页脚国祚下限注 + 「宽窗」入口），另开独立宽窗 [CountryIndexWindow](../Code/UI/CountryIndexWindow.cs)（`windowBig` 九宫格 + 阅读档分号 + 比页签多一列「起讫」）。隔离 Unity 探针横屏 1280×900、竖屏 720×1280 各 50 项通过 / 0 失败（含四列同表头行、值不出行、每格文本框至少一行高、点行进国史、滚动到底、空态）；证据 `.workbuddy/shots/country-index-probe-linefix-final-20261110-122421-650-b5d91b5a` 与 `.workbuddy/shots/country-index-probe-linefix-portrait3-20261110-122336-867-2657d2b2`，卡片 [T-002](../.workbuddy/tasks/T-20261110-002.md)，取舍 [D122](DECISIONS.md)。
  - **本轮真 bug（已修）**：宽窗行内「国祚 / 末君 / 终局」三列值整片不渲染，而同一份数据在原版页签里正常。根因不在数据、层级、遮罩或字体绑定：单元格矩形高 16（标签 / 14 号）与 20（值 / 16 号）小于一行高，`UiKit.Label` 的 `verticalOverflow=Truncate` 下 UGUI `TextGenerator` 连一行都放不下时生成 **0 个顶点**——对象在、bounds 在、`alpha=1`、`cull=false`，画面上什么都没有。修法：行高 70→80，行内三格按字号给足（国号 29 / 标签 21 / 值 24），并把「每格文本框至少一行高」做成探针断言；同类约束已进 `AGENTS.md` 陷阱表。
  - **顺带两处竖屏修正**：起讫列按 19% 分在竖屏只够 77 像素，`1220—1280` 被截成 `1220—1…`，改为 96 宽下限；状态字原先按起讫列左缘收边，把国号挤成「梁氏山河一统长…」，改为上下两行各占横向区间。
- **共同边界与保护**：上述四扇窗（国史阅读窗、传承核查、氏族宗谱、往昔之国）的真实鼠标/触控、真实存档与手机端均未实机；宽窗字号与往昔之国排版已由隔离探针与截图验证，但游戏需重启才会加载新代码。字体/公共层/本纪基准沿用 [本次交接单](reference/2026-11-09-handoff-ui.md)，继续保护全部旧 WIP。下列 D 系列为既有全项目待办，不代替本次 UI 接续目标。

1. **实机验收**（当前唯一主线）：重启游戏重编 DLL，按 `docs/CHECKLIST_INGAME.md` §1–§25 走；D79–D107 全部只过了静态校验。D106 重点看世界播报去庙号/即位语序、本纪宗法/战事、国史八节与「筑新城 X」；D107 重点看死亡播报不再回退、亡国本纪起讫/在位/末朝、国史逐战与附卷史笔。
2. **D106/D107 存档级文本审查**：对真实存档跑 `Tools/scripts/dump-chronicle-text.ps1 -SaveFolder <存档目录> -Year <当前年>`，输出 `_tmp/text_audit/文本审查_第N年.txt`；逐国看国史/本纪，末尾「可疑模式」应为无（旧档冻结文本命中时逐条确认，不自动改写）。save17 已复跑为「无」；逐战国史要等 D107 代码加载后的新存档才有 `wars`（旧档回退旧事件平铺）。
3. **D107 逐战国史实机**：新开局或读档后打一场普通战/总体战，确认 `wars` 落账（战名、发动者、双方、参战者），国史「战事」一场一段、含开战年在位王与本战伤亡；同一场不因宣战/收场各写一遍；后加入的盟友写「与 X 战」不冒领发动者。
4. **N22复验**：一岁入族上限检查已于save16修正，见§十；此项保留实机回归，不再列为待实现。
5. **修 N21**：精灵名中间段空串（`奥斯瑞安··月雾`），父名段要有回退，不得让空段进入最终名字。
6. **首轮内测**（D91）：只发一句「遇到问题双击反馈收集器，把 zip 拖群里」，流程见 `docs/reference/BETA.md`。
7. **命名线残留**（非宗法主线）：见 `docs/archive/PLAN_WORD_STYLE.md` 的 M1–M3；当前不排期。

未排期想法（只登记，不排期）：字辈、同姓不婚、家族名跟随家长、规则偏差告警、先同母弟、人物面板入口、死者头像快照/支路折叠。

## 十二、交接检查表

1. 规则变了 → 先改 `docs/PATRIARCHAL_CONSTITUTION.md`（写条文 + 11.x 修订段），再改代码，再在 `Tools/sim/Program.cs` 加用例。
2. 新取舍 → `docs/DECISIONS.md`，附理由与被放弃的方案。
3. 新数据键 / 新挂接点 → `Code/Constants/DataS.cs` + 本文第七节。
4. 修了本文第十节的缺陷 → 从表里删掉，并在本文 §十一 或日期日志记一笔。
5. 跑 `Tools/scripts/run-checks.ps1`，结果写进 `.workbuddy/memory/YYYY-MM-DD.md`。
6. 更新本文 §一 状态表与 §八 校验数字。
7. 打包分发前删 `Tools/{build,sim,ledger-sim}/{bin,obj}`。
8. 改模组名/署名 → 同步 `mod.json`、工坊页与 README/CREDITS；GUID 不变时配置、存档、下游依赖都不动；取舍记 `docs/DECISIONS.md`（D96）。
9. 新增文档前先问「是否必须」：规则、现状、理由、工程规矩各只允许一份；能并入现有文档的不新建，同一件事不复制第二份。
```


## 静态门禁历史（2026-11-15，自 HANDOVER §一 移出）

- T-20261115-009 轮（大宗小宗松弛放射）：build 0 error/0 warning、继承推演 1559 通过 0 失败、账本 258 cases 5353 assertions、naming-sim 7858、naming-runtime-sim 6 cases 52290、name-quality 0 error 27 warning、trait-icons 19/19、vanilla-contract 103 处、architecture 0、doc-budget OK，日志 `_tmp/run-checks-clan-tree-relax.log`（nml-compat 无旧 DLL 参数，SKIP）。
- T-20261115-010 轮（性能采样复跑）：同上全绿（1559/258/7858/52290），日志 `_tmp/run-checks-perf-probe.log`。
- T-20261115-011 轮（D182 三批 + D183 写盘外移）：all checks passed，账本改新口径后 258 cases 5360 assertions、图标 19/19、架构 0，日志 `_tmp/run-checks-perf11.log`。
- T-20261115-012 轮次跑（2026-11-16，姓名改两行折行，D184 第 4 条改写）：继承推演 1590 通过 0 失败（较上跑 +9：姓名折行放得下不换行／断两行／每行不越宽／超两行仍两行／超行补省略号／末行不留孤字／借字后不越宽／只给一行等价截断等），账本 258 cases 5360 assertions、naming-sim 7858、naming-runtime-sim 52290、name-quality 0 error 27 warning、trait-icons 19/19、vanilla-contract 103 处、architecture 0、doc-budget OK，日志 `_tmp/run-checks-lineage3.log`。
- T-20261115-012 轮（世系图代沟自适应 / 链上提亮 / 焦点环 / 名单行截断，D184）：继承推演 1581 通过 0 失败（上游 1570，新增轨道计划与焦点链 8 条、共用轨道判定 3 条）、账本 258 cases 5360 assertions、naming-sim 7858、naming-runtime-sim 52290、name-quality 0 error 27 warning、trait-icons 19/19、vanilla-contract 103 处、architecture 0、doc-budget OK，日志 `_tmp/run-checks-lineage2.log`。
- T-20261117-006 轮（纪年补记：账本 v17 战事双方国力/任期五项/陷都；宪法 10.8.17–10.8.18，庙号按功德暂停）：build 0/0、继承推演 1616 通过 0 失败、账本 261 cases 5412 assertions、naming-sim 7858、naming-runtime-sim 52290、name-quality 0 error 27 warning、trait-icons 19/19、vanilla-contract 103 处、architecture 0、doc-budget OK，日志 `_tmp/run-checks-T-20261117-006.log`。
- 自 HANDOVER §一 移出的 T-20261114-015…T-20261115-004 旧轮摘要：往昔双目录改页签直开宽窗、大宗小宗图并入已灭宗与分出层级、出生性别比 105:100（2.8/D174）、兵役性别随法度（2.9/D176）、历史事实层（11.35/D177：lordships/reignFacts 只增不裁、nextSeq 绝对值、clanTies 去上限）、模组介绍对齐 2.2、六参 AddConfigItem 旧装载器兼容 + check-nml-compat、指引层收口（IDC 权威 + .workbuddy 视图 + SQUADS.md 唯一 formation）。

