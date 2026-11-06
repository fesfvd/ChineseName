# WorldBox 原版 UI 模组设计指导

> 版本基线：WorldBox 0.51.2
>
> 目的：为未来模组设计一套贴合原版、可维护、可扩展、适合桌面与移动端的 UI 指导。
>
> 证据范围：`E:/Game/源码/Assembly-CSharp/` 的反编译 C# 源码，以及原版公开可见的资源加载路径和组件调用方式。
>
> 重要边界：C# 源码能够证明行为、调用链、颜色常量、部分交互阈值和部分布局常量；prefab 内序列化的 RectTransform、字体字号、锚点、图片切片边界、CanvasScaler 实例值，不能仅凭 C# 可靠推断。本文对这类内容统一标记为“需运行时采样”。

---

## 1. 设计结论

WorldBox 原版 UI 的核心不是一套网页式设计系统，而是一个围绕游戏对象建立的“窗口系统”：

```text
ScrollWindow
  ├─ WindowMetaGeneric<T>
  │    ├─ StatsWindow
  │    │    └─ StatsRowsContainer
  │    │          └─ KeyValueField
  │    └─ TabbedWindow
  │          └─ WindowMetaTabButtonsContainer
  ├─ ScrollRect / ScrollRectExtended
  ├─ Tooltip / TipButton
  └─ WindowHistory
```

原版风格可以概括为：

1. **对象优先**：窗口服务于一个城市、人物、氏族、王国或战争对象，而不是服务于抽象的“页面”。
2. **统计行优先**：大多数信息以“左侧语义 + 右侧值 + 可选图标”的短行呈现。
3. **窗口结构由 prefab 决定**：代码负责填数据、切页、刷新和少量动态尺寸，不在每个窗口里重新发明完整布局。
4. **信息密度高但分层明确**：常用事实放统计行，次要解释放 Tooltip，短时反馈放 WorldTip，长列表才使用滚动区。
5. **交互具有平台分流**：鼠标使用 hover Tooltip；触屏通过点击、选中态和 WorldTip 获取说明。
6. **状态和生命周期集中管理**：打开、关闭、切换、历史、Tooltip 清理和滚动复位由基础设施负责。
7. **颜色表达对象状态**：原版更依赖对象自身的 `ColorAsset`、行底色、图标和选中态，而不是大量装饰性颜色。

因此，未来模组最可靠的方向是：

> **复用原版窗口壳、页签、统计行、Tooltip 和字体管线；只有原版组件表达不了的信息结构，才增加自定义控件。自定义控件仍必须遵守原版的密度、对齐、反馈和生命周期。**

---

## 2. 证据等级

为了避免把猜测写成规范，所有结论按以下等级处理。

### A 级：C# 源码直接确认

例如：

- 原版统计行使用 `Resources.Load<KeyValueField>("ui/KeyValueFieldStats")`。
- 页签切换时先隐藏所有页签内容，再显示目标页签，并重置滚动。
- `KeyValueField` 有奇偶行颜色和悬停颜色。
- `ScrollWindow` 打开时清理 Tooltip、重置滚动、执行窗口动画。
- `LocalizedText` 会把当前语言字体赋给 `Text`。

这类结论可以作为硬规则。

### B 级：源码中存在明确常量，但依赖 prefab 或运行时环境

例如：

- `ScrollWindow` 的窗口动画约 0.35 秒。
- 原版滚动条显示/隐藏动画约 0.35 秒，隐藏延迟约 0.25 秒。
- Tooltip 小标题布局高度存在 17 和 21.6 的分支。
- `LocalizedText` 在字号小于 9 时，某些语言会自动加阴影。

这类内容可以作为行为参考，但不能推断整个 UI 的统一字号或实际屏幕像素。

### C 级：必须从 prefab 或运行时采样

以下内容不能从当前 C# 源码可靠确认：

- `ui/KeyValueFieldStats` 内部 `Text.fontSize` 的最终值。
- 统计行实际高度、图标槽宽度、左右文本 RectTransform 宽度。
- `windows/*` prefab 的实际窗口宽高、九宫格边界、标题区域高度。
- `ui/tab_button_vertical` 的最终尺寸和文字框尺寸。
- `CanvasScaler` 在具体平台和设置下的运行时 `referenceResolution`、`scaleFactor`。
- prefab 序列化的 `ScrollRectExtended` 惯性、弹性和滚动条尺寸。

这类值必须通过 Unity/游戏运行时读取，不能凭截图或经验写死成“原版标准”。

---

## 3. 原版窗口架构

### 3.1 `ScrollWindow` 是窗口壳，不是业务页面

原版 `ScrollWindow` 在 `Awake` 中读取窗口资产、CanvasGroup、背景 RectTransform，并调用 `initComponents`；初始化逻辑见 `ScrollWindow.cs:42-66`。窗口资源通过 `Resources.Load("windows/" + id)` 加载，首次创建后放入 `_all_windows` 缓存，见 `ScrollWindow.cs:268-350`。

这说明未来模组应该优先采用以下方式：

- 通过已有窗口 ID 打开原版窗口。
- 通过 `GetComponentInParent<ScrollWindow>()` 找到宿主窗口。
- 复用宿主的 Canvas、窗口背景、滚动视口和页签容器。
- 只有原版没有合适窗口语义时，才创建独立浮层。

不要为每个功能创建一个完全独立的 Canvas、窗口动画和关闭逻辑。这样会绕开原版的窗口缓存、历史、Tooltip 清理、输入锁和窗口切换。

### 3.2 打开与关闭是有状态的流程

`ScrollWindow.showWindow` 会先清理选择按钮高亮，动画期间拒绝重复操作，然后创建或取出窗口实例，再调用 `clickShow`，见 `ScrollWindow.cs:268-291`。

窗口激活时：

- 清理 WorldTip 和 Tooltip。
- 设置 CanvasGroup 可交互并允许接收射线。
- 触发 show-start 回调。
- 设置当前窗口。
- 重置滚动。
- 从屏幕外滑入。

对应源码见 `ScrollWindow.cs:591-649`。正常显示动画约 0.35 秒，结束位置的 y 为 `-6f`，见 `ScrollWindow.cs:653-679` 和 `ScrollWindow.cs:1026-1036`。

关闭时：

- 清理当前窗口状态。
- 触发 close 回调。
- 清理 Tooltip。
- 解锁或恢复玩家控制。
- 让窗口滑出后禁用。

见 `ScrollWindow.cs:703-748`。

**模组设计规则：**

1. 内容不能假设窗口打开后永远存在。
2. `OnDisable` 必须停止协程、解除监听、清理对象引用和 Tooltip。
3. 独立浮层必须在宿主窗口失活、对象被销毁、切换选中对象和按下 Esc 时关闭或刷新。
4. 不要在 `Update` 中每帧重建列表或扫描整个世界。
5. 打开窗口时不要立即在动画中弹出复杂 Tooltip；应遵守原版的动画抑制机制。

### 3.3 窗口历史是导航系统的一部分

`ScrollWindow` 在显示窗口时根据 `historyActionEnabled` 写入 `WindowHistory`，并使用前一个窗口的图标显示返回入口，见 `ScrollWindow.cs:448-468`。`WindowHistory` 会保存窗口及选中对象，返回时恢复上下文，见 `WindowHistory.cs:18-34`、`WindowHistory.cs:48-88`。

未来模组打开原版对象窗口时，应尽量使用原版导航链：

```text
设置 SelectedMetas.selected_xxx
→ ScrollWindow.showWindow("xxx")
```

不要自己在浮层内复制一套“返回上一级对象”的历史。若必须做独立浮层，应明确它是临时阅读层，关闭后回到原版宿主，而不是伪装成一个新的原版历史节点。

---

## 4. 页签设计

### 4.1 页签是原版垂直导航，不是网页 Tab

`WindowMetaTabButtonsContainer.init` 会读取：

- `ui/tab_button_vertical_selected`
- `ui/tab_button_vertical`

并将 prefab 中的 `WindowMetaTab` 注册到容器，见 `WindowMetaTabButtonsContainer.cs:15-43`。

原版页签由按钮、CanvasGroup、`tab_elements` 和 `tab_action` 组成。点击时 `WindowMetaTab.doAction` 调用动作，并根据平台显示 Tooltip 或 WorldTip，见 `WindowMetaTab.cs:9-55`。

未来模组新增页签应遵守：

- 优先复用原版隐藏页签槽位或克隆现有页签 prefab。
- 保留原版垂直排列、图标语言和选中精灵。
- 使用一个稳定的 tab ID，避免按显示文字查找。
- 页签按钮只负责切换，数据内容放在 `tab_elements`。
- 不在页签按钮里直接塞复杂列表。

### 4.2 切页的标准生命周期

`startTabAction` 的顺序是：

1. 检查页签是否已销毁。
2. 如果允许跳过同页，则直接返回。
3. 记录当前页签。
4. 隐藏所有页签内容。
5. 切换选中页签精灵。
6. 激活目标页签的全部 `tab_elements`。
7. 触发 tab-show 回调。
8. 重置窗口滚动。
9. 隐藏 Tooltip。

见 `WindowMetaTabButtonsContainer.cs:152-212`。

这给出一条非常重要的模组规范：

> **页签切换必须是“先清理旧内容，再激活新内容”，不能只把新内容 SetActive(true)。**

否则会出现：

- 旧列表仍然接收射线。
- 旧 Tooltip 悬在新页签上。
- 新页签打开时滚动位置不确定。
- 多个页签内容同时参与布局，窗口高度异常。

### 4.3 页签文案与提示

原版 `WindowMetaTab` 的 Tooltip 由 `TipButton.textOnClick`、`textOnClickDescription` 和 `text_description_2` 组成；触屏没有鼠标 hover，会在点击后通过 `WorldTip` 显示组合文本，见 `WindowMetaTab.cs:42-55`、`WindowMetaTab.cs:90-98`。

页签文案应采用：

- 名称：短，描述内容类型，不写实现名。
- 描述：说明玩家能在该页看到什么。
- 触屏提示：不要依赖 hover 才能理解页面用途。

不要使用：

- `Debug`、`Data`、`Internal` 等实现名作为页签标题。
- 只有图标、没有 Tooltip 的新页签。
- 需要鼠标 hover 才能知道“这个按钮能点什么”的交互。

---

## 5. 统计行：最重要的原版组件

### 5.1 `KeyValueField` 的视觉和交互契约

原版统计行由 `KeyValueField` 表达。其公开字段包括：

- `background`
- `icon`
- `icon_secondary`
- `name_text`
- `value`
- `odd_color`
- `even_color`
- `highlight_color`
- `auto_odd_even_coloring`

见 `KeyValueField.cs:214-261`。

原版默认颜色在源码中明确给出：

- 奇数/深色行：`#2A2C26`
- 偶数/浅色行：`#30322B`
- hover/选中高亮：`#3A3C36`

见 `KeyValueField.cs:214-222`。

这三种颜色是最可靠的原版色彩证据之一。未来模组自绘统计表时，应优先从这个 prefab 读取颜色，而不是重新设计一套黑底、白底或高饱和色板。

### 5.2 统计行的结构

`StatsRowsContainer` 在 `Awake` 中加载 `ui/KeyValueFieldStats` 并创建对象池，见 `StatsRowsContainer.cs:22-27`。`showStatRow` 的工作顺序是：

1. 从对象池取得行。
2. 设置行名。
3. 设置图标并根据是否有图标激活图标对象。
4. 本地化左侧名称。
5. 设置右侧值。
6. 设置 MetaType、Tooltip 和点击行为。

见 `StatsRowsContainer.cs:56-99`。

原版王国、城市和氏族窗口都通过 `showStatRow` 添加信息。例如王国窗口按“创建时间、历代国王、国王、继承人、性格、在位年数、金钱、贡赋、始祖种族”等顺序建立统计行，见 `KingdomWindow.cs:169-190`。

这体现了原版的信息顺序：

```text
身份/历史 → 当前核心对象 → 当前状态 → 可操作或可解释的数据
```

未来模组的统计页不要先放一大块概况卡，再把核心信息藏在后面。更贴合原版的顺序是：

1. 这个对象是什么。
2. 它从何时存在。
3. 当前的核心人物或核心状态是什么。
4. 与它有关的次级对象是什么。
5. 需要展开解释的内容通过 Tooltip 或第二层页面访问。

### 5.3 统计行的点击与 hover

`KeyValueField.Awake` 为 value 按钮注册 hover 和 click：

- 鼠标设备：hover 时执行 Tooltip 或关联对象的 hover 行为。
- 鼠标点击：恢复普通底色，并执行 click 行为。
- 触屏设备：点击时先显示 hover 信息、设置选中对象，再由第二次操作完成后续行为。

见 `KeyValueField.cs:10-63`。

行本身的 hover 和触屏选中分别由 `OnPointerEnter/Exit` 与 `OnSelect/OnDeselect` 实现，见 `KeyValueField.cs:115-154`。

因此，未来模组的统计行至少应具备：

| 状态 | 鼠标 | 触屏 |
|---|---|---|
| 常态 | 奇偶底色 | 奇偶底色 |
| 悬停 | 高亮底色 | 不适用 |
| 选中 | 通常不持久化 | 高亮底色 |
| 点击 | 执行对象跳转或 Tooltip | 先展示说明，再执行明确动作 |
| 禁用 | 不接收射线、降低可见度 | 不接收触摸 |

如果自绘行只画文字而没有背景、选中态和 Tooltip，视觉上就会像外部插件，而不是原版信息行。

### 5.4 什么时候不要强行使用 `KeyValueField`

`KeyValueField` 适合：

- 一行一个事实。
- 左侧是短标签，右侧是短值。
- 可选一个图标。
- 值可以跳转到一个 Meta 对象或显示 Tooltip。

它不适合直接承载：

- 三列以上互相对齐的表格。
- 长篇编年正文。
- 多行谱系卡片。
- 可拖动、缩放和连线的图形画布。
- 需要复杂排序、筛选和批量操作的列表。

这时可以自绘，但必须继续使用原版行的原则：深浅交替底色、短字段、明确右列、统一图标槽、hover/选中反馈和 Tooltip。

---

## 6. 字体、字号与本地化

### 6.1 原版字体管线

`LocalizedTextManager.current_font` 先读取当前语言字体，若没有则回退到默认字体；默认字体在 `create` 中加载为 `Fonts/Roboto-Bold`，见 `LocalizedTextManager.cs:15-31`、`LocalizedTextManager.cs:149-154`。

部分语言使用专用字体，例如：

- 简体中文：`Fonts/NotoSansCJKsc-Bold`
- 日文：`Fonts/MPLUSRounded1c-Medium`
- 韩文：`Fonts/NanumGothicCoding-Bold`
- 波斯文：`Fonts/Vazirmatn-Bold`
- 阿拉伯文：`Fonts/Tajawal-Bold`

见 `LocalizedTextManager.cs:49-116`。

`LocalizedText.updateText` 会在更新文字时重新设置当前字体，见 `LocalizedText.cs:57-72`。`checkTextFont` 和 `checkSpecialLanguages` 还会处理 RTL、强制字体样式、阴影和特殊文字排版，见 `LocalizedText.cs:137-219`。

**模组规则：**

1. 不要硬编码系统字体。
2. 不要假设所有语言的字宽、字高和换行行为相同。
3. 动态创建的 `Text` 必须在创建时取 `LocalizedTextManager.current_font`，并在刷新时补挂字体。
4. 能使用 `LocalizedText` 的地方不要绕开原版本地化管线。
5. 不要把中文字体只当作“中文字形资源”，它还参与对齐、阴影、RTL 和特殊语言处理。

### 6.2 原版源码不能给出的“统一字号”

C# 源码中几乎没有一个能够代表全游戏的统一字号常量。很多 `Text.fontSize` 值序列化在 prefab 中，源码只读取或改变文字，而不创建文字。

因此不能严谨地说“原版 UI 全部是 9 号”或“原版正文是 12 号”。唯一可以直接确认的字号相关行为包括：

- `LocalizedText` 在 `text.fontSize < 9` 且语言强制样式要求阴影时会添加阴影，见 `LocalizedText.cs:179-185`。
- 页签 WorldTip 的描述使用 `<size=9>`，见 `WindowMetaTab.cs:90-98`。
- Tooltip 小标题布局在背景高度小于 27 时使用 17 高，否则使用 21.6 高，见 `Tooltip.cs:253-277`。
- `WorldTip` 是独立的短时提示，并不在源码中固定其字体字号，见 `WorldTip.cs:17-51`。

### 6.3 建议的字号层级

以下是供未来模组使用的**建议层级**，不是声称为原版 prefab 的已核实数值：

| 语义层 | 建议字号范围 | 建议用途 | 备注 |
|---|---:|---|---|
| 页面/对象标题 | 10–12 | 窗口对象名、页签主标题、卷名 | 不要用 15–20 的网页式大标题 |
| 核心正文 | 9–10 | 人名、当前王、主要数值 | 9 是最安全的跨语言基准 |
| 次要正文 | 8–9 | 年份、关系、状态、列头 | 适合高密度统计表 |
| 注释/图例 | 7–8 | Tooltip 补充、脚注、操作提示 | 低于 9 时要检查低分辨率和语言阴影 |

最终字号应由以下流程决定：

1. 从实际目标 prefab 读取 `Text.fontSize`。
2. 在简体中文、英文、日文、RTL 语言中测量最长标签。
3. 检查文字框的实际宽度和垂直裁切。
4. 在桌面横屏和手机竖屏运行截图。
5. 只有在四种语言都能读完时，才把数值写入模组的 token。

### 6.4 行高优先于字号

原版大量信息通过短行和滚动展示，而不是把一行压成极小字体。未来模组应优先保证：

- 单行文本有足够的垂直居中空间。
- 需要两层信息时拆成两行，不要把两句文字塞在一个行高里。
- 不要用自动换行去解决列宽问题，除非父容器会随文字真实增高。
- 不要让第二行文字被下一行或 Mask 裁掉。

一个实用的设计顺序是：

```text
先确定信息层级
→ 再决定一行还是两行
→ 再给每列宽度
→ 最后选择字号
```

不能反过来先定大字号，再把所有信息压进剩余空间。

---

## 7. 阅读宽度与布局层级

### 7.1 原版窗口不是“固定设计稿”

`ScrollWindow` 的窗口背景、内容、viewport 和滚动条都是 prefab 引用，字段包括 `_bg_rect`、`scrollRect`、`transform_content`、`transform_viewport` 和 `transform_scrollRect`，见 `ScrollWindow.cs:1090-1128`。

窗口的滑入位置会根据 Canvas 与背景 RectTransform 的宽度计算，见 `ScrollWindow.cs:901-919`。这说明窗口宽度主要由 prefab 和 Canvas 共同决定，而不是由某个固定的 1180×880 设计稿决定。

未来模组不要把自己的“网页设计像素”直接当成 WorldBox 的通用 UI 单位。正确做法是：

- 读取宿主窗口的实际 viewport 宽高。
- 读取内容区和滚动条占用的宽度。
- 以当前可用宽度计算列宽。
- 让关键列保留最小宽度，让名称列弹性伸缩。
- 在窄屏时减少同时显示的列，不是把全部文字整体缩小。

### 7.2 三种阅读模式

#### A. 统计模式

适合对象属性、简单传承摘要、成员数量、状态列表。

规则：

- 使用原版 `KeyValueField` 或等价结构。
- 每行一个事实。
- 标签短、值短。
- 图标有明确语义。
- 可跳转对象的值设置 Tooltip 和点击行为。
- 行数多时由原版 ScrollRect 滚动。

#### B. 表格模式

适合历代君主、宗子历史、事件索引、继承核查。

规则：

- 固定列只放语义稳定的字段，例如年份、序号、关系、状态。
- 名字或描述列使用剩余宽度。
- 表头与正文必须调用同一个列宽计算函数。
- 每列有独立的文本 RectTransform，禁止横向 Overflow 到邻列。
- 长文本应提供 Tooltip、详情页或展开行。
- 列表底部要有可滚动余量，最后一行不能贴住 Mask 边缘。

#### C. 画布模式

适合谱系图、地图式关系图、族群分布和其他需要拖动/缩放的内容。

规则：

- 画布只负责空间关系，不承担所有解释文字。
- 初次打开显示局部可读视图，而不是把全图压到不可读。
- “全图”应是导航模式，节点缩小到阈值以下时减少文字或换成标记。
- 通过单击、双击、定位、返回和搜索提供确定性导航。
- 画布外的工具栏、图例、状态行必须有独立高度，不能压在视口边缘。

### 7.3 可读宽度建议

下表是未来模组的设计建议，不是原版 prefab 的硬编码尺寸：

| 内容 | 建议可读宽度 | 设计理由 |
|---|---:|---|
| 统计行标签 | 约 25%–40% | 保留短标签和本地化扩展空间 |
| 统计行值 | 约 45%–65% | 值可能含对象名、数量和颜色附注 |
| 两列表格 | 标签列 30%–40%，值列余量 | 不让右列被压缩为不可读短词 |
| 三列历史表 | 序号/关系固定，姓名弹性，年份固定 | 姓名是最需要空间的列 |
| 编年正文 | 避免无限横向拉长 | 长行应靠换行或展开，不靠极宽窗口 |
| 图形节点 | 按最小可读字号反推节点宽度 | 不先定卡片数量再硬塞文字 |

### 7.4 层级结构

原版 UI 的层级应采用以下顺序：

```text
World / 地图
  ↓
主 Canvas
  ↓
窗口 Canvas
  ↓
ScrollWindow 背景与窗口壳
  ↓
标题/返回/关闭区域
  ↓
页签或工具栏
  ↓
viewport / content
  ↓
统计行、列表、对象卡片
  ↓
Tooltip / WorldTip
```

新控件的层级必须明确：

- 背景不应拦截内容点击，除非它是关闭遮罩。
- 文本通常不应抢走父级 Button 的射线。
- Tooltip 不应作为窗口内容的子节点，否则容易被 Mask 裁切。
- 独立浮层必须放到窗口 Canvas 的最后 sibling，但不能覆盖原版 Tooltip Canvas。
- 移动视口时移动视口的根，不要只移动视口内部的一层，避免工具栏和内容错位。

---

## 8. 滚动与内容生成

### 8.1 原版 ScrollRect 行为

`ScrollRectExtended` 负责滚轮、拖动、惯性、弹性、边界和滚动条更新。滚轮事件会先检查窗口是否可用、添加 Tooltip 显示延迟、屏蔽修饰键滚动，再按方向和 `m_ScrollSensitivity` 移动内容，见 `ScrollRectExtended.cs:448-487`。

拖动时：

- 禁止非预期鼠标按钮。
- 记录起始光标和内容位置。
- 根据 `m_ScrollFactor` 计算位移。
- 根据 MovementType 做 Clamp 或 Elastic。
- 在拖动结束时停止拖动状态。

见 `ScrollRectExtended.cs:490-565`。

模组若使用自己的 `ScrollRect`，至少应验证：

- 鼠标滚轮方向和原版一致。
- 触屏拖动不会被行内 Button 吃掉。
- 长列表能滚到最后一行。
- 内容变化后重新计算 content 高度。
- 切页和切对象时是否应回到顶部。
- 拖动中不会误触发行点击。

### 8.2 动态内容的生命周期

`WindowMetaElementBase` 在 `OnEnable` 中清理并启动 `showContent` 协程，刷新时停止全部协程、清空现有内容并重新生成，禁用时清理，见 `WindowMetaElementBase.cs:8-75`。

这是原版可迁移的动态列表模板：

```text
OnEnable
  → clear
  → start coroutine / build content

refresh
  → stop previous work
  → clear
  → rebuild

OnDisable
  → clear listeners / references / content
```

模组不可采用“每次打开都追加一遍”的方式。否则窗口切换几次后会出现重复行、重复 Tooltip、重复点击监听和越来越大的布局。

### 8.3 对象池与分帧生成

原版 `StatsRowsContainer` 使用 `ObjectPoolGenericMono<KeyValueField>`，并在 `showRows` 协程中逐帧激活行，见 `StatsRowsContainer.cs:22-43`。这说明原版在长内容窗口中有两个明确取向：

1. 尽量复用 UI 对象，避免频繁 Instantiate。
2. 长内容不要在同一帧全部激活，避免打开窗口卡顿。

未来模组的长列表建议：

- 统计行使用原版对象池或自己的池。
- 只在数据变化时重建，不在每帧重建。
- 长篇内容分帧生成，或者采用可见区虚拟化。
- 图形节点和连线也应考虑池化，避免每次缩放都销毁并新建全部 GameObject。

---

## 9. Tooltip 与 WorldTip

### 9.1 两种提示的职责不同

`Tooltip.show` 是较完整的上下文说明系统。它会检查：

- 当前是否仍在 Tooltip 延迟时间内。
- 窗口是否正在动画。
- 玩家是否正在拖动物品。
- 鼠标按键是否处于不适合显示提示的状态。
- 鼠标滚轮是否正在滚动。

见 `Tooltip.cs:112-151`。

显示时会：

- 清理同类型 Tooltip。
- 取 Tooltip prefab/资产。
- 填充 TooltipData。
- 强制布局重建。
- 根据屏幕边界重新定位。
- 更新本地化字体和特殊语言样式。

见 `Tooltip.cs:170-225`。

`WorldTip` 是短时反馈，默认显示约 3 秒，支持顶部、中心和鼠标位置，颜色默认为橙色 `#F3961F`，见 `WorldTip.cs:17-63`、`WorldTip.cs:171-236`。

### 9.2 未来模组的提示分层

| 信息类型 | 应用方式 |
|---|---|
| 图标/按钮是什么 | Tooltip 标题 + 一句描述 |
| 某行数值如何解释 | value hover Tooltip |
| 刚刚执行了什么 | WorldTip，短时显示 |
| 空态/错误/缺失数据 | 窗口内一行 Muted 文本，必要时再加日志 |
| 复杂历史或详情 | 新页签/对象窗口，不把长文塞进 Tooltip |

不要把所有反馈都做成 WorldTip。WorldTip 会消失、不能滚动，也不适合解释复杂规则。也不要把所有短反馈都做成 Tooltip，否则玩家需要主动 hover 才能看到“已完成”。

### 9.3 Tooltip 的尺寸策略

源码可以确认 Tooltip 会根据内容重建布局并重新定位，但不能确认最终背景宽度、文字字号和各个 prefab 的边距。未来模组必须：

- 使用原版 Tooltip 资产和 `TooltipData`。
- 不在窗口内容里手工模拟一张 Tooltip 黑框。
- 为长文提供合理换行和最大宽度。
- 检查 Tooltip 在窗口边缘、手机竖屏和滚动期间不会离屏。
- 切页、关闭窗口、开始拖动时主动隐藏 Tooltip。

---

## 10. 颜色、图标和视觉层级

### 10.1 原版颜色的使用方式

原版统计行直接使用深色背景和高亮背景；对象行还可以使用 `ColorAsset` 的文字色。`StatsMetaRowsContainer` 会根据对象的 `ColorAsset` 取得文本颜色，并把对象名与数量组合显示，见 `StatsMetaRowsContainer.cs:24-56`。

这说明颜色应优先表达：

- 对象所属王国、氏族或阵营。
- 当前选中对象。
- 可交互状态。
- 重要警告或异常。

颜色不应主要用于：

- 给每一块卡片添加装饰性渐变。
- 给不同字段随意分配彩虹色。
- 用红色大面积覆盖窗口底。
- 用颜色替代文字说明。

### 10.2 图标必须有原版语义

统计行的 icon 路径由 `StatsRowsContainer.showStatRow` 以 `ui/Icons/` 为前缀加载，见 `StatsRowsContainer.cs:67-75`。原版窗口使用 `iconAge`、`iconKings`、`iconChildren`、`iconClock`、`iconMoney`、`iconKingdomList` 等已存在语义图标，见 `KingdomWindow.cs:169-190`。

未来模组选择图标时：

1. 先找原版已有语义。
2. 用 `SpriteTextureLoader.getSprite` 按已核实路径读取。
3. 若没有合适图标，优先使用无图标统计行，而不是用语义不相关的图标。
4. 不用 emoji 代替功能图标。
5. 不按图标名称猜语义，先在游戏中或资源中核验。

### 10.3 视觉层级建议

一个原版风格的对象窗口通常应只有三层视觉重点：

1. 当前对象标题或当前核心人物。
2. 当前状态或可操作值。
3. 次要历史、解释和辅助信息。

可以使用：

- 当前对象颜色或高亮。
- 选中行底色。
- 少量图标。
- 窗口标题和页签选中精灵。

不要同时使用大字号、金色文字、粗描边、强阴影和亮色底来强调同一个元素。原版的密度来自重复的行结构，而不是海报式视觉冲击。

---

## 11. 响应式与移动端

### 11.1 原版 Canvas 的缩放事实

`CanvasMain` 为主 UI、窗口 UI、Tooltip 和地图名称分别维护 `CanvasScaler`。主 UI 在横屏时使用参考宽度 285、参考高度 500，在竖屏时使用参考高度 360；具体参考高度还会根据用户设置调整，见 `CanvasMain.cs:108-129`。窗口 Canvas 的具体参考尺寸字段和 prefab 运行时设置不能仅由这段源码推导。

因此未来模组不能只在 1920×1080 上设计一张截图，然后假定坐标会自动正确。

### 11.2 移动端设计硬规则

1. 所有重要点击目标必须有比图标更大的命中区。
2. 不要依赖 hover 才能获得核心信息。
3. 列表行点击和滚动拖动必须能区分。
4. 触屏点击页签后要显示 WorldTip 或明显的选中态。
5. 复杂图形支持单指拖动、双指缩放，或提供明确的按钮替代。
6. 竖屏下优先隐藏次要列，不要把整张表缩到看不清。
7. 关闭键、返回键和主要操作键必须处于稳定位置。
8. 文本框要测试中文、英文、日文和长名，不允许依赖固定字符数。
9. 方向改变时不要保留一个已经不适合当前窗口尺寸的浮层布局；原版在方向变化时会关闭活动窗口，见 `CanvasMain.cs:144-155`。

### 11.3 可用性阈值

下面是模组实现可以使用的工程建议，不是原版源码硬编码值：

- 交互命中区：建议不小于 22×22 UI 单位；移动端最好按实际 CanvasScaler 再验证。
- 短按钮高度：建议不低于 20–24 UI 单位。
- 统计行：至少保证一行核心文字垂直居中且不裁切。
- 两行信息：使用明确的两行高度，不依赖 `Wrap` 在固定高度内碰运气。
- 最后列表项：底部额外留出一小段滚动余量。

这些数值需要在目标设备上以运行时截图和触摸测试验收，不能把 UI 单位直接等同于物理像素。

---

## 12. 原版与自定义 UI 的边界

### 12.1 应该复用原版的部分

优先复用：

- `ScrollWindow` 窗口壳和生命周期。
- `WindowMetaTab` 与 `WindowMetaTabButtonsContainer`。
- `KeyValueFieldStats`。
- `StatsRowsContainer` 的对象池与统计行填充方式。
- `ScrollRectExtended` 或原版 ScrollRect 配置。
- `Tooltip`、`TipButton`、`WorldTip`。
- `LocalizedText`、`LocalizedTextManager`。
- `WindowHistory` 的对象跳转路径。
- `SpriteTextureLoader` 和原版图标路径。

### 12.2 可以自定义的部分

可以自定义：

- 原版没有对应信息模型的特殊表格。
- 编年史的连续阅读布局。
- 谱系图、关系图和空间画布。
- 对象之间的可视化连线。
- 需要额外搜索、筛选或展开的内容区域。

但自定义区域仍应：

- 使用当前语言字体。
- 使用原版窗口 Canvas 或正确的 Tooltip Canvas。
- 遵守窗口开关和清理生命周期。
- 提供鼠标和触屏两套反馈。
- 使用原版颜色和图标语义。
- 有空态、错误态、加载态和对象失效态。

### 12.3 不应自定义的部分

尽量不要自定义：

- 全新的全局字体系统。
- 与原版 Tooltip 平行的一套浮动提示框。
- 与 `ScrollWindow` 平行的窗口历史系统。
- 每个模组功能各自不同的按钮和页签视觉。
- 以纯色大卡片替代原版统计行的所有窗口。
- 依靠每帧扫描对象来维持 UI 的实时刷新。

---

## 13. 推荐的未来模组 UI 分层

一个可维护的模组 UI 可以按以下层次组织：

```text
ModUiEntry
  ├─ WindowAdapter
  │    ├─ 找宿主 ScrollWindow
  │    ├─ 注册/复用 WindowMetaTab
  │    └─ 处理打开、关闭、选中对象
  │
  ├─ ViewModel
  │    ├─ 从游戏对象读取数据
  │    ├─ 处理空态、死亡、缺失和旧档
  │    └─ 输出纯数据显示模型
  │
  ├─ OriginalStyleKit
  │    ├─ KeyValueField 行
  │    ├─ 原版页签
  │    ├─ 原版 Tooltip / WorldTip
  │    ├─ 本地化 Text
  │    └─ 图标与对象颜色
  │
  ├─ CustomLayout
  │    ├─ 表格列布局
  │    ├─ 编年列表
  │    └─ 谱系/关系图画布
  │
  └─ LifetimeController
       ├─ OnEnable / OnDisable
       ├─ 刷新与协程取消
       ├─ Tooltip 清理
       └─ 对象销毁与选中对象变化
```

关键原则是：

- ViewModel 不创建 Unity UI。
- Layout 不直接扫描世界。
- WindowAdapter 不推导业务规则。
- StyleKit 不保存页面状态。
- LifetimeController 不拥有业务数据。

这样未来改字体、改行底色或替换一个原版 prefab 时，不需要逐页修改业务代码。

---

## 14. 运行时采样方案

在把字号、窗口宽度或间距写进模组 token 之前，应做一次原版采样。建议开发一个仅在调试模式启用的 UI Inspector，记录：

```text
window screen_id
window RectTransform.rect.width / height
window background RectTransform.sizeDelta
window viewport RectTransform.rect.width / height
window content RectTransform.rect.width / height
window CanvasScaler.referenceResolution
window CanvasScaler.scaleFactor
window CanvasScaler.uiScaleMode

KeyValueField
  background color
  background rect
  icon rect
  name_text font / fontSize / rect / alignment
  value font / fontSize / rect / alignment
  LayoutElement preferredHeight / minHeight

WindowMetaTab
  button rect
  button Image sprite
  label font / fontSize / rect
  tooltip textOnClick / description

ScrollRectExtended
  viewport rect
  content rect
  sensitivity
  scrollFactor
  movementType
  inertia
  decelerationRate
  scrollbar rect / width
```

采样矩阵至少包括：

| 场景 | 分辨率/设备 | 语言 | 需要确认 |
|---|---|---|---|
| 桌面横屏 | 1920×1080 或实际开发分辨率 | 简体中文 | 基准窗口、统计行、页签 |
| 小桌面/窗口化 | 1280×720 | 简体中文 | 长名与滚动 |
| 手机竖屏 | 实机目标尺寸 | 简体中文 | 命中区、Tooltip、换行 |
| 拉丁文 | 同上 | 英文 | 字宽与列宽 |
| CJK | 同上 | 日文 | 字体和字面密度 |
| RTL | 同上 | 阿拉伯文/波斯文 | 对齐和布局镜像 |

采样之后，才把实际值分成：

- `OriginalMeasured`：实际 prefab 读取值。
- `RecommendedToken`：模组统一使用值。
- `MinimumConstraint`：窄屏或长文的下限。
- `FallbackBehavior`：超出时的降级方式。

---

## 15. 性能规范

### 15.1 不在每帧做 UI 数据重建

原版窗口只在打开、刷新、对象变化和布局变化时更新。模组应采用事件驱动：

- 对象创建/销毁事件触发数据失效。
- 选中对象变化触发当前窗口刷新。
- 语言变化触发文本刷新。
- 窗口尺寸变化触发布局重算。
- 滚动和缩放只改变视图，不重新查询世界数据。

### 15.2 控制 GameObject 数量

统计行优先使用对象池。大图形优先使用：

- 节点池。
- 连线批量 Mesh 或批量 Graphic。
- 可见区索引。
- 分支/层级折叠。
- 缩略态减少文本对象。

不要为每个不可见关系创建一套包含多个 Text、Image 和 Button 的完整对象树。

### 15.3 避免布局组的隐式尺寸陷阱

原版窗口大量依赖 prefab 内已配置好的 RectTransform 和布局对象。模组动态创建布局时必须显式设置：

- `RectTransform.sizeDelta` 或 anchors。
- `LayoutElement.preferredWidth`。
- `LayoutElement.preferredHeight`。
- `minWidth`、`minHeight`。
- ContentSizeFitter 的方向。

不要把一个没有明确尺寸的子对象放入 LayoutGroup 后再期待它自动变成正确大小。实际尺寸必须在运行时检查。

---

## 16. 反模式清单

### 16.1 视觉反模式

- 用网页卡片、圆角大面板和渐变背景覆盖原版窗口。
- 用大字号标题抢走对象信息的注意力。
- 用红色大按钮表示所有操作。
- 用金色、发光、粗描边同时强调同一个对象。
- 用不相关的图标填充空位。
- 让每一行都有不同颜色，破坏统计列表的扫描节奏。
- 把长篇文字塞进单行统计行。

### 16.2 结构反模式

- 自己创建一个窗口，但不接入 `ScrollWindow` 的打开/关闭和 Tooltip 清理。
- 只激活新页签内容，不隐藏旧内容。
- 在 `Update` 中每帧重新生成列表。
- 修改一个 prefab 实例，却没有处理语言、窗口重开和对象销毁。
- 把 Tooltip 放在会被 viewport Mask 裁切的内容层里。
- 用文字内容长度猜固定列宽。
- 把 `Text.horizontalOverflow = Overflow` 当成布局方案，让文字压到相邻列。
- 用 `Input.mousePresent` 作为唯一交互路径，导致移动端没有反馈。

### 16.3 证据反模式

- 没有运行时采样就声称“和原版一样大”。
- 把一个 prefab 的字号当成整个游戏的全局字号。
- 把 C# 中的窗口动画常量当成所有控件动画标准。
- 把自绘 UI 的经验值写成原版事实。
- 用单张截图推断所有分辨率和语言的布局。

---

## 17. 未来模组交付验收

### 源码与架构

- [ ] 窗口是否复用了正确的 `ScrollWindow` 或明确说明为何需要独立浮层。
- [ ] 页签是否接入 `WindowMetaTabButtonsContainer`。
- [ ] 是否在关闭、切页和对象销毁时清理内容与监听。
- [ ] 是否使用 `LocalizedTextManager.current_font` 或 `LocalizedText`。
- [ ] 是否使用原版 Tooltip / WorldTip，而不是另起一套提示系统。
- [ ] 长列表是否使用对象池或分帧生成。
- [ ] 是否避免每帧全量扫描和重建。

### 尺寸与文字

- [ ] 目标 prefab 的字号、行高、图标槽和文字框是否已运行时采样。
- [ ] 表头与行是否共用列宽计算。
- [ ] 长文本是否有 Tooltip、展开、详情页或明确截断策略。
- [ ] 文字是否在简体中文、英文、日文和 RTL 语言下测试。
- [ ] 低于 9 号的文字是否检查阴影、糊字和触屏可读性。
- [ ] 是否把窄屏问题通过隐藏次要列解决，而不是整体缩小。

### 交互

- [ ] 鼠标 hover 是否有反馈。
- [ ] 触屏点击是否有选中态或 WorldTip。
- [ ] 拖动列表时是否不会误触发行点击。
- [ ] Tooltip 是否在窗口动画、滚动、拖动和切页时正确隐藏。
- [ ] 关闭键、返回键和主要操作在竖屏下是否稳定。
- [ ] 列表是否能滚到最后一项。

### 视觉

- [ ] 是否沿用原版窗口、页签、统计行和图标语义。
- [ ] 是否使用深浅交替行底色和原版高亮逻辑。
- [ ] 是否只有一个主要视觉焦点。
- [ ] 是否没有网页化卡片、无意义渐变和大面积装饰。
- [ ] 自定义控件是否仍然看起来属于同一个游戏窗口系统。

### 实机

- [ ] 冷启动第一次打开文字可见。
- [ ] 切换语言后文字和字体正确。
- [ ] 关闭后重新打开不重复追加内容。
- [ ] 切换对象后旧对象内容被清理。
- [ ] 方向改变后没有悬空浮层。
- [ ] 在目标桌面分辨率和手机竖屏各有截图记录。
- [ ] 记录哪些结论已实机验证，哪些仍是未验证项。

---

## 18. 最终推荐

未来模组 UI 的最佳实践不是“把所有页面做成原版 prefab”，也不是“做一套完全独立的古风设计系统”。更稳妥的分工是：

```text
原版负责：窗口、页签、对象导航、统计行、Tooltip、字体、本地化、输入反馈
模组负责：自己的数据模型、特殊表格、编年布局、谱系画布和领域交互
```

对于不同内容，采用不同阅读模式：

- 属性和概况：原版统计行。
- 历史和核查：原版窗口里的高密度表格。
- 复杂谱系和关系：独立画布，但复用原版窗口生命周期和输入习惯。
- 长文和本纪：限制阅读宽度、按段落分层、使用滚动，而不是无限拓宽窗口。

字号方面，不要先从“看起来更大”开始，而应从原版 prefab 采样开始；在无法采样前，只把 9 号作为稳妥的核心正文建议值，把 7–8 号限制在注释和图例，把 10–12 号限制在窗口或对象标题。任何超过这一范围的设计都必须有明确的信息层级理由和小屏实机证据。

真正贴合原版的判断标准不是“颜色像不像”，而是：

> 玩家能否用原版已经建立的窗口、页签、统计行、Tooltip、返回和触屏习惯，直接理解并操作模组新增的信息。

这比单纯复制一张背景或换一套颜色更重要，也更能保证未来多个模组同时运行时仍然像同一个游戏的一部分。

---

## 附：本次源码证据索引

| 主题 | 证据 |
|---|---|
| 窗口缓存、打开、资源加载 | `ScrollWindow.cs:268-350` |
| 窗口激活、Tooltip 清理、滚动复位 | `ScrollWindow.cs:591-649` |
| 窗口动画与位置 | `ScrollWindow.cs:653-679`、`1026-1036` |
| 窗口关闭与控制锁 | `ScrollWindow.cs:703-748` |
| 窗口历史 | `WindowHistory.cs:18-34`、`48-88` |
| TabbedWindow 连接 ScrollWindow | `TabbedWindow.cs:17-38` |
| 页签注册和默认页 | `WindowMetaTabButtonsContainer.cs:15-69` |
| 页签切换、内容隐藏、滚动复位 | `WindowMetaTabButtonsContainer.cs:152-212` |
| 页签 Tooltip/WorldTip | `WindowMetaTab.cs:9-55`、`90-98` |
| 统计行对象池 | `StatsRowsContainer.cs:22-43` |
| 统计行填充与图标 | `StatsRowsContainer.cs:56-99` |
| 统计行颜色与交互 | `KeyValueField.cs:104-212` |
| 统计行公开字段和默认色 | `KeyValueField.cs:214-261` |
| 元数据窗口刷新 | `WindowMetaGeneric.cs:31-72` |
| 动态内容清理与刷新 | `WindowMetaElementBase.cs:8-75` |
| 字体回退与语言字体 | `LocalizedTextManager.cs:15-31`、`149-154` |
| 本地化文字更新与字体 | `LocalizedText.cs:57-72`、`137-219` |
| Tooltip 抑制与重排 | `Tooltip.cs:112-225` |
| WorldTip 短时反馈 | `WorldTip.cs:17-63`、`171-236` |
| 滚动输入与拖动 | `ScrollRectExtended.cs:448-565` |
| CanvasScaler 与横竖屏参考值 | `CanvasMain.cs:108-155` |
| 王国窗口的原版信息顺序 | `KingdomWindow.cs:169-209` |
