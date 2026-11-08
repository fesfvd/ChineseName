# 界面设计规范（UI Design System）

> **地位**：本模组一切界面观感的唯一规范。礼制归 docs/PATRIARCHAL_CONSTITUTION.md，观感归本文；两者冲突时宪法优先。
> **版本**：1.0（2026-11-05）
> **适用**：Code/UI 下所有面板、浮层、列表、按钮、图标、文案排版；以及今后新增的本纪、人物面板家谱等页面。
> **参照物**：.workbuddy/demo/index-standalone.html（君主纪略的视觉样张，已在浏览器里验收过版式）。

---

## 一、五条原则

| 编号 | 原则 | 具体含义 | 反例 |
|---|---|---|---|
| U1 | **同源** | 只用游戏原生资产（windowBig 九宫格、ui/icons 图标）与原生配色体系；不引入外来风格 | 自绘圆角卡片、网页风阴影、Material 色板 |
| U2 | **五层** | 一层窗口底（windowBig）→ 二层漆底（Lacquer）→ 三层发丝线（Hairline）→ 四层文字（Text/Muted/Gold）→ 五层强调（金/朱，极少） | 直接在窗口底上压纯色大块、文字无衬底 |
| U3 | **可读** | 数字必须读完：行高够两行、列宽按内容分配、禁止截断成「第 364-412 年 · 在位」这种半句 | 17 单位行高塞两行文本（D30 的「在位」丢失） |
| U4 | **可点** | 一切可点区域 ≥ 22×22 单位；列表整行可点；图标按钮的命中区不小于图标 | 13px 图标硬当按钮 |
| U5 | **克制** | 金色只用于「值得一眼看到」的信息（名号、页码、选中态）；一屏金色面积 < 5% | 整行金色、金色描边套金色文字 |

一句话：**像一本摊在游戏里的线装书，不像一个网页。**

---

## 二、色板（token）

来源：`Code/UI/Kit/UiPalette.cs`，改色只改这里。`ClanPanelUi` 的同名常量是转发别名（W1-1 起，D38）。

| token | RGBA | 用途 |
|---|---|---|
| TextColor | (0.96, 0.93, 0.84, 1) | 正文主色（米白） |
| MutedColor | (0.78, 0.74, 0.63, 1) | 次要文字、列头、说明 |
| GoldColor | (1.00, 0.79, 0.36, 1) | 名号、选中标签、重点 |
| LineColor | (1, 1, 1, 0.20) | 普通分隔线 |
| RowColor | (0, 0, 0, 0.16) | 斑马纹底色 |
| LacquerColor | (0.13, 0.115, 0.09, 0.92) | 漆底（按钮、卡片） |
| LacquerRaisedColor | (0.22, 0.19, 0.14, 0.96) | 选中态漆底 |
| RuleColor | (0.86, 0.70, 0.42, 0.45) | 金色发丝线 |
| RuleDimColor | (1, 1, 1, 0.10) | 未选中态发丝线 |
| TabIdleColor | (1, 1, 1, 0.06) | 未选中页签的薄底 |
| HintColor | (0.88, 0.74, 0.48, 0.88) | 引子文字（「点此展卷」这类）、本纪年代栏 |
| SealColor | (0.72, 0.24, 0.18, 0.95) | 朱印、附卷标记、警示 |
| RowFaint | (0,0,0,0.14) | 本纪卷行底（比表格斑马纹淡，整卷连读不花） |
| ScrollTrack | (1,1,1,0.07) | 滚动条轨道淡底 |
| ScrollThumb | (0.93,0.86,0.68,0.42) | 滚动条手柄常态（暖白，深底上一眼可认） |
| ScrollThumbHover | (1,0.85,0.50,0.92) | 滚动条手柄悬停/拖动（接近金色） |

规则：
1. 不许在 Code/UI 里写裸 Color 字面量，除 SealColor 与一次性渐变；
2. 不许用纯黑（0,0,0,1）做底——窗口底已经是 #484e42，纯黑会「破洞」；
3. 朱色只做标记（印、附卷、分宗），不做按钮底。

---

## 三、字号与行高

| 级别 | 字号 | 行高 | 用途 |
|---|---|---|---|
| T1 | 11 | 20 | 卷名、面板大标题（「延祐本纪」） |
| T2 | 9–10 | 16 | 君主标题行、行主文、页签 |
| T3 | 8 | 14 | 年表、列头、次要说明 |
| T4 | 7 | 12 | 注、脚标、折叠提示 |

硬约束：
1. **一行只放一层信息**：主文 9 字号 + 次文 8 字号分两行排，行高 30（见 D30 的重做）；
2. 单行行高 22（列头、页脚），行内文字用 MiddleLeft/MiddleRight 垂直居中；
3. 中文不做自动换行（horizontalOverflow = Overflow），换行会导致第二行被行高裁掉；
4. 字体统一取 LocalizedTextManager.current_font；**建面板时可能还是 null**，必须在每次 Refresh 时补挂（D35 教训）。

---

## 四、间距与栅格

| 量 | 值 | 说明 |
|---|---|---|
| 面板内边距 | 8 | 内容距窗口框内缘 |
| 区块间距 | 4 | 页签行与列表之间 |
| 行内左右缩进 | 8 | 文字距行左缘 |
| 图标槽 | 20 | 行首图标固定占位，姓名一律从 20 起排（左缘才齐） |
| 图标尺寸 | 13–15 | 槽内居中 |
| 定位键 | 22×22 | 图标 24 外溢 1 单位（图钉自带留白） |
| 发丝线 | 1 | 高 1 单位的 Image |

**绝对定位优先**：不用 HorizontalLayoutGroup/VerticalLayoutGroup 管尺寸（D35：childControl=false 时子物体保留 100×100，直接把页签撑成大板）。需要流式布局时用 ClanPanelUi.Column + ContentSizeFitter，且子物体必须显式给 LayoutElement。

---

## 五、组件库

| 组件 | 代码位置 | 规格 | 状态 |
|---|---|---|---|
| 窗口框 | ClanLineageWindow.Build（克隆 ScrollWindow._bg_rect.sprite） | 九宫格；标题条高 32；关闭键 54×20 在 (宽-62, 5) | 静态 |
| 漆底键 Plate | UiKit.Plate（`Code/UI/Kit/UiKit.cs`） | 高 20；底 Lacquer；底部 1px Rule；文字居中 9 号 | normal/hover 1.30 亮/pressed 0.80，fade 0.08 |
| 发丝线 Hairline | UiKit.Hairline | 1 单位高，宽自定 | 静态 |
| 标签 Label/AnchoredText | UiKit.Label / UiKit.AnchoredText | Wrap+Truncate 默认（W4 迁移时改 Overflow）；AnchoredText 用 (0,1) 锚点绝对摆位 | 静态 |
| 标签（y 向下）TextAt | UiKit.TextAt | 与 AnchoredText 同实现，但 pY 按「向下」计；家谱卡片、浮层标题用它 | 静态 |
| 滚动列表 | ClanScrollList.Create | host 高 220；viewport 带 RectMask2D；content 用 Column | 4px 暖金手柄 + 淡轨道 + 20px 整轨命中（点/拖任意位置定位，几何见 ScrollThumbMath） |
| 行工具提示 | Kit/UiRowTip（D97） | 与 TipButton 同一套 TooltipData/type="tip"，但只实现指针进出/点击 | 静态；**不许**在滚动列表行根挂 TipButton（EventTrigger 会吞掉滚轮与拖动） |
| 页签 | UiTabs.CreateRow/Add/Place/ApplyLook（`Code/UI/Kit/UiTabs.cs`） | 66×22，间距 6，底部 cn_tab_rule | 选中 LacquerRaised+金线+金字；未选 白 6% |
| 两行行 | KingdomLineageTab.AddRow | 行高 30；姓名 9 号在 (20,0)；年表 8 号在 (20,-15)；右列 MiddleRight | 斑马纹 RowColor；可点整行 |
| 表头/页脚 | KingdomLineageTab.AddHeader/AddFooter | 高 22；底 0,0,0,0.42 / 0.24 | 静态 |
| 列头 | AddHeader(pLeft, pRight, pMiddle) | 三列：主文/名号/关系 | 静态 |
| 本纪列头 | ChronicleWindow.BuildColumnHeader | 高 22；卷次/君主/先君关系/在位；x/宽由 RelationX/KingWidth 共用 | 静态；DetailSize 8 |
| 本纪卷次/世次 | ChronicleWindow.AddVolume | 上格「卷之N」7 号 Muted；同世组首行下格「三世」7 号 Hint，其余行不重复 | 卷次逐任递增；世次只是分组标签（D101） |
| 双击命中 | Kit/UiDoubleClick（D101） | 单击延后 0.3 秒，窗口内第二次点击判双击；不读 clickCount，兼容触屏 | 本纪君主格；透明 Image + UiHover 提亮 |
| 年号小牌 | 本纪页新增 | 描边 1px Rule，内文 8 号 Gold，左右 padding 6 | 静态 |
| 朱印 | 本纪页新增 | 28×28，旋转 -2.5°，SealColor 描边 + 2 字竖排 | 静态 |
| 折叠标记 | ClanLineageNode.BindMarker | 16 号「…」，Gold，副标 +N | 可点 |

新增组件必须先加进本表，再写代码。

W1-1 已就位：令牌 `Code/UI/Kit/UiPalette.cs`、原语 `Code/UI/Kit/UiKit.cs`、页签 `Code/UI/Kit/UiTabs.cs`。`ClanPanelUi` 保留旧签名转发到 Kit，新代码直接调 Kit；W4 再逐页把旧调用点换过去（绞杀式，中间态必须可编译）。

---

## 六、可点与反馈

| 项 | 规则 |
|---|---|
| 最小命中区 | 22×22；图标 13 时用 22 的透明底 Image 承载 |
| 整行点击 | 行本身挂 Button，文字 raycastTarget = false |
| 悬停 | targetGraphic 亮度 ×1.20–1.30，fade 0.08 |
| 按下 | ×0.78 |
| 禁用 | alpha 0.4，不响应 |
| 拖动 | 中键（桌面）或单指（触屏）；拖动中 eligibleForClick = false，结束 0.15s 内不触发点击 |
| 缩放 | 滚轮 / 双指；缩放不改字号，只改节点间距 |
| 空态 | 必须有一行 MutedColor 说明（「尚无继位记录」），不留白板 |
| 错误态 | 不弹窗，写一行 MutedColor + 日志 |

---

## 七、素材来源（三条路，按优先级）

### 7.1 按资源路径取（首选）

~~~csharp
Sprite s = SpriteTextureLoader.getSprite("ui/Icons/iconGPS");
~~~

只对 ResourceManager 路径表里的资源有效。已核实的常用路径（UnityPy 扫 globalgamemanagers 得 11319 条，其中 ui/* 2138 条）：

| 路径 | 语义 | 备注 |
|---|---|---|
| ui/Icons/iconGPS | 红色图钉 | 定位键唯一正确选择（D31） |
| ui/Icons/iconCitySelect | 棕顶小镇+红旗 | 游戏自己的「城镇」页签就是它 |
| ui/Icons/iconCityConquered | 带旗小镇 | 占领 |
| ui/Icons/iconCityDestroyed | 燃烧的城 | 焚毁 |
| ui/Icons/iconCityInspect | 放大镜+屋 | 查看 |
| ui/Icons/iconKings | 紫袍戴冠 | 开国君主 |
| ui/Icons/iconWar | 交叉双剑 | 断代/改朝 |
| ui/Icons/iconArrowDestination | 灰箭头+肉 | 去向 |
| ui/Icons/iconArrowBack | 金箭头 | 返回 |
| ui/Icons/iconClanList | 氏族列表 | 占位头像 |
| ui/Icons/iconClose | 红叉 | 关闭 |
| ui/Icons/iconEdit | 铅笔 | 编辑 |
| ui/Icons/iconFemale | 女 | 性别 |
| ui/Icons/iconAttackRange | 准星 | 范围 |
| ui/button, ui/buttonlong, ui/buttonmedium | 原版按钮底 | 替换自绘底的首选 |
| ui/tab_button, ui/tab_button_selected | 原版页签 | 页签升级时用 |
| ui/tab_title_container | 标题容器 | 面板标题条 |
| ui/toolbar/windowtoolbar | 工具条 | 顶部工具栏 |
| ui/nameplates | 名牌 | 标题牌 |
| ui/clan_window_elements/clan_top | 氏族窗顶饰 | 氏族页专用 |
| ui/scrollwindowpref | 滚动窗 | 列表容器参考 |

**坑**：sprite 名字不能按字面猜。iconCity 在 0.51.2 里画的是「白底人物半身像」，不是城市（D29/D31）。用前必须解包看一眼。

### 7.2 prefab-only 精灵（必须克隆或导出）

窗口框系列**不在** ResourceManager 路径表里（只被 prefab 引用）：windowBig、windowBar、windowInnerSliced、windowNamePlate、scrollBack、clan_frame/frame。两种取法：

1. **克隆（推荐，零发布成本）**：从现成控件拿已切好的 sprite，例如 ScrollWindow._bg_rect.sprite，赋给自建 Image 并设 Image.Type = Sliced；ClanLineageWindow 已这么做。
2. **导出 PNG 随模组发布**：UnityPy 解 resources.assets，按 m_Name 取 Sprite 存 PNG，放 mod 的 resources 目录，用 NML 的贴图加载接口读。只在克隆拿不到时用。

### 7.3 自绘（仅限装饰）

只允许三种自绘：漆底矩形、1px 发丝线、朱印框。颜色必须来自第二节 token。不许自绘图标、不许用 emoji、不许用系统字体以外的字体。

### 7.4 解包配方（复用）

~~~text
C:/Users/lz/AppData/Local/Python312/python.exe -m pip install --quiet UnityPy pillow
python 脚本：
  env = UnityPy.load("E:/Game/WorldBox.God.Simulator/worldbox_Data/resources.assets")
  遍历 env.objects，type.name == "Sprite"，按 m_Name 过滤，d.image.save(png)
路径表在 globalgamemanagers 的 ResourceManager 对象：
  o.read().m_Container → list of (path, pptr)
~~~

---

## 八、窗口与浮层

1. **整屏浮层**（世系图、本纪）：backdrop alpha 0.72 可点关闭；frame = 画布 −20；标题条 32；画布内边距 8。
2. **面板内页**（传承核查、历代宗子）：不新开窗，只换内容区；页签常驻顶部。
3. **层级**：backdrop(0) < frame(1) < 标题条(2) < 画布(3) < 悬浮提示(4)。新建元素必须 SetAsLastSibling 或显式 sibling index，别靠创建顺序（D29 挪错 RectTransform 的教训）。
4. 移动 RectTransform 时挪**根**，不要挪挂在视口上的组件（ClanLineageCanvas.Host 就是为此存在）。

---

## 九、文案与排版

1. 简繁双语同步：Locales/ch.json（繁体）、Locales/cz.json（简体），键数一致。
2. 不用「功能名」当标题：「谱系层 2」→「第 2 世」；「打开世系图」→「点此展卷 · 整屏宗谱」。
3. 数字用阿拉伯数字，年份用「第 364–412 年」，区间用 en dash。
4. 人名不做省略号截断，长了就缩字号（bestfit 下限 7）。
5. 史书体只用于本纪正文（楷体），UI 标签一律正黑（与游戏一致）。

---

## 十、禁则

1. 红色大按钮 + 白字（用户 m02505 明确否掉）；
2. 纯色大块无纹理压在窗口底上；
3. 图标语义靠猜（先解包看）；
4. 一屏两个主焦点；
5. 行高不足导致文字被裁；
6. 用 LayoutGroup 管尺寸却不给子物体显式尺寸；
7. 建面板时把字体设一次就以为完事；
8. 在补丁层做观感判断（观感只在 UI 层）；
9. 新增 DataS 键；
10. 一次改超过两个页面（先做对一页，再复制）。

---

## 十一、验收清单（每页交付前逐条打勾）

1. 框体用的是 windowBig 九宫格，不是自绘矩形；
2. 所有颜色来自 token 表；
3. 字号只用 T1–T4 四档；
4. 每行文字都能读完，无截断（截图放大 2 倍检查最后 3 行）；
5. 可点区 ≥ 22，整行可点，hover/pressed 有反馈；
6. 列表滚动条是 3px 指示条，不是原版粗条；
7. 空态有说明文字；
8. 页签文字与金线在**冷启动第一次打开**时就可见（字体已挂）；
9. 关闭键不与内容键重叠（工具区 y ≥ 32）；
10. 双语键已加，ch/cz 键数一致；
11. 深色背景上金色文字对比度足够（截图取色，亮度差 > 0.35）；
12. 1080p 与手机竖屏（720×1280）各截一张，均无溢出；
13. 打开/关闭不产生每帧分配（Profiler 或日志计时）；
14. 页面在 run-checks 全绿后交付，并在 HANDOVER 记「已实机/未实机」。

---

## 十二、迁移顺序（全面统一升级时按此推进）

1. **本纪页**（新建，按本文档做样板）；
2. 传承核查页（已两行行，补表头/页脚/名号列的对齐）；
3. 历代宗子页（页签、宗谱卡片、定位键已改，统一字号与线；页签已迁 `UiTabs`）；
4. 世系图（工具区已 4 行，改按钮为 Plate，统一节点卡）；
5. 人物面板家谱（最后做，等前四页定稿）。

每页改完跑一次 run-checks，并截「改前/改后」两张图存档到 .workbuddy/shots/。

---

## 附录：演示网页与游戏内单位的换算

演示网页按 **2.6 px / 单位** 渲染（1 单位 ≈ 2.6 CSS px），因为游戏 UI 的 CanvasScaler 参考分辨率下 9 号字在 1080p 上约 23px 高。落地时按此比例回算：

| 演示网页 | 游戏内 |
|---|---|
| 行高 78px | 30 单位 |
| 卷名 30px | 11 号字 |
| 正文 12.5px | 9 号字 |
| 年表 10.5px | 8 号字 |
| 内边距 20px | 8 单位 |
| 窗口 1230×870px | 画布 −20 的整屏浮层 |

演示里 12–13px 的阅读字号在游戏里必须压到 9；本纪页一屏目标 = 8–10 位常规君主（24 高）或 1 位展开的编年（D101 收掉常规承继叙述后）。
### `UiDesign`（D52 起，版式基准）

| 成员 | 用途 |
|---|---|
| `Width = 1180f` / `Height = 880f` / `Aspect` | 设计母本尺寸与比例（1.341），PC 优先 |
| `Scale(frameW, frameH)` | `Clamp(Min(w/1180, h/880), 0.35f, 1f)`，只缩不放，避免 9 号字被放大 |
| `Px(scale, designPx)` | 设计像素 → 游戏单位（坐标、宽高、行高一律走它） |
| `FontSize(scale, designPx)` | 同上，但取整并夹到 ≥8 号（游戏字体下限） |
| `Fit(availW, availH)` | 整屏浮层按 1.341 收边居中；`UiWindow` 用它，`OpenCard` 定尺窗不用 |

新内饰不要再写死 92 / 80 / 17 这类数字：先在样稿上量出 1180×880 下的设计像素，再 `Px`。
