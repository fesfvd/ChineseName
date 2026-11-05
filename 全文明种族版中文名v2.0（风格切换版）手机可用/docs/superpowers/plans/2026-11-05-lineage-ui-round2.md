# 世系与宗族 UI 第二轮：本纪独立 + 世系图可读性 + 人物家谱 实施计划

> **For agentic workers:** 本计划按任务顺序执行，每个任务自带验收与提交点。UI 任务无法单测，所以每个任务都先把「纯逻辑」抽到 `Code/Utils` 并用 `Tools/sim` 覆盖，再接线到 UI。

**Goal:** 把「本纪」做成独立整屏窗口（不与传承核查合并），并修掉世系图的六类可读性问题（称谓、长名、间距、分支隔离、连线重叠、有无男女标识），给人物面板加家谱（含兄弟姐妹），给大宗小宗换成统一的语义配色。

**Architecture:** 先抽一个 `UiWindow` 壳（遮罩 + 九宫格框 + 标题条 + 关闭键），三个整屏窗口共用；把行/bus 轨道/颜色映射这类可判定逻辑抽成 `Code/Utils` 下的纯函数，用 `Tools/sim` 的断言兜住；UI 层只做摆放与绑定。

**Tech Stack:** Unity uGUI（Text/Image/Button/ScrollRect/Mask）、Harmony（入口注入）、C# net6（NML 运行时编译整树 `Code/**/*.cs`）、PIL 用于出样式稿。

---

## 全局事实（零上下文的人先读这段）

- 模组根：`E:/Game/WorldBox.God.Simulator/Mods/全文明种族版中文名v2.0（风格切换版）手机可用/全文明种族版中文名v2.0（风格切换版）手机可用`。NML **编译整树 `Code/**/*.cs`**，不是只编 `Code/UI`。
- 游戏国名/人名都是多字（如「帕斯卡德·杜尔森·玄晶」）；姓名卡宽只有 64 单位。
- 坐标系：所有自绘控件用 `ClanPanelUi.Place(rect, x, y, w, h)`（anchor/pivot 都是左上，y 取负方向）。
- 颜色只用 `Code/UI/Kit/UiPalette.cs` 的令牌；新颜色先加令牌再引用。
- 关键常量：`ClanLineageCanvas.NodeWidth = 64`、`NodeHeight = 88`、`LayerGap = 158`；`ClanLineageWindow.TitleHeight = 32`、`Margin = 8`；`ClanLineageCanvas.ChromeHeight = 92`、`StatusHeight = 18`。
- 节点卡当前行高（`Code/UI/ClanLineageCanvas.cs:1396-1409`）：姓名 `y=29 h=17`、生卒 `y=45 h=12`、身份 `y=57 h=18` → **姓名与生卒重叠 1 单位**，这就是「子和名字太近」的来源。
- 校验：`powershell -NoProfile -ExecutionPolicy Bypass -File <模组根>/Tools/scripts/run-checks.ps1`，要求 **0 error / 0 warning**（warning 也算失败）。
- 提交：`git -c user.name="mod-agent" -c user.email="mod-agent@local" commit`，**只 add 自己本任务的路径**，禁止 `git add -A`。
- 改完必须重启游戏才会重编 `CompiledMods/一米_中文名.dll`，交付说明里要写这一句。

## 文件结构（先锁边界，再动手）

| 文件 | 责任 | 状态 |
| --- | --- | --- |
| `Code/UI/Kit/UiWindow.cs` | 整屏浮层壳：遮罩、九宫格框、标题条、关闭键、内容区尺寸计算 | 新建 |
| `Code/UI/ChronicleWindow.cs` | 本纪整屏窗口：卷首、朱印、四键、每任卷、编年行、附卷 | 新建 |
| `Code/Utils/ChronicleText.cs` | 编年行文案与卷首统计的纯函数（可单测） | 新建 |
| `Code/UI/KinWindow.cs` | 人物家谱窗口：上三代、焦点、子女排行、兄弟姐妹、配偶、两键 | 新建 |
| `Code/Utils/KinRelations.cs` | 从 Actor 收集父/母/子女/兄弟姐妹（含排行、性别、跨度）的纯逻辑 | 新建 |
| `Code/Utils/BranchFilter.cs` | 单支过滤：给定焦点，返回「到始祖的路径 + 其直系后代」集合 | 新建 |
| `Code/Utils/LaneAllocator.cs` | 横向连线轨道分配（每条父组横线独占一条轨道，间距 6） | 新建 |
| `Code/Utils/ClanTierColors.cs` | 大宗小宗语义色（本宗/君统/大宗/小宗/孤儿 → 颜色） | 新建 |
| `Code/UI/ClanLineageCanvas.cs` | 节点卡行距、性别标识、称谓、单支/兄弟姐妹开关接线 | 改 |
| `Code/UI/ClanLineageWindow.cs` | 改用 `UiWindow` 壳 | 改 |
| `Code/UI/ClanTreeWindow.cs` | 改用 `UiWindow` 壳；卡片色改 `ClanTierColors` | 改 |
| `Code/Patches/UnitWindowKinPatch.cs` | 人物窗口右上角入口按钮 | 新建 |
| `Tools/sim/{LaneAllocatorSim,BranchFilterSim,KinRelationsSim,ClanTierColorsSim,ChronicleTextSim}.cs` | 纯逻辑用例 | 新建 |
| `Tools/sim/SuccessionSim.csproj` | 链接上面 5 个 `Code/Utils` 文件 + 用例 | 改 |

---

## Task 1: `UiWindow` 壳（三个整屏窗口共用）

**Files:** Create `Code/UI/Kit/UiWindow.cs`；Modify `Code/UI/ClanTreeWindow.cs`（先拿最不敏感的它试壳）。

- [x] 定义 `internal sealed class UiWindow`：`static UiWindow Open(string pName, string pTitle, Transform pParent)`；字段 `RectTransform Frame`、`RectTransform Content`、`float ContentWidth/ContentHeight`。
- [x] 遮罩：全屏 `Image` alpha 0.72，点击关闭；`Frame` 尺寸 = 画布 − 20（宽高各减 10 边距），九宫格取 `ScrollWindow._bg_rect` 的 `Image.sprite`，`Image.Type = Sliced`。
- [x] 标题条：高 32，标题居中 9 号金字，宽 `ContentWidth - 72`；关闭键 54×20 放在 `(ContentWidth - 62, 5)`——**必须与标题一起建，先建关闭再建内容**（D29 的教训是层级/坐标弄反，别重犯）。
- [x] `Content` 用 `Place(Content, 8, 34, ContentWidth, ContentHeight)`，`ContentHeight = FrameHeight - 32 - 8`。
- [x] 提供 `Close()`、`IsOpen`、`OnClose`。
- [x] 把 `ClanTreeWindow.Build` 的遮罩/框/标题/关闭四段删掉，改调 `UiWindow.Open`；其余（viewport、geometry、nodes、footer）不动。
- [x] 校验：`run-checks.ps1` 退出 0；实机（重启后）点「大宗小宗」页签，窗口外观与原来一致、关闭键能关。
- [x] 提交：`UI 壳：抽出 UiWindow（遮罩/九宫格/标题/关闭），ClanTreeWindow 先接`。

## Task 2: 节点卡行距与长名（对上「子与名字太近」「名字看不到后段」）

**Files:** Modify `Code/UI/ClanLineageCanvas.cs:1396-1409, 1432-1451`。

- [x] 行距重排（88 高卡片，头像 26 在 y2..28）：姓名 `y=27 h=16`（27..43）、生卒 `y=44 h=12`（44..56）、身份 `y=57 h=16`（57..73）。留 1 单位缝，不再重叠。
- [x] 姓名不再 Wrap：`horizontalOverflow = Overflow`、`verticalOverflow = Truncate`、`resizeTextForBestFit = true`、`resizeTextMinSize = 5`、`resizeTextMaxSize = 9`。9 号放不下自动缩到 5，**不换行、不截半字**。
- [x] 生卒同样 bestfit 6→7；身份行 bestfit 7→8。
- [x] 给 `TipButton` 补一条：`_actor == null || isRekt()` 时也显示文本提示——内容 `姓名 + 生卒 + 身份`（死者现在完全没有 tooltip，名字又看不见，等于无信息）。
- [x] 单测（纯逻辑）：`Tools/sim/NodeTextSim.cs` 断言 `ChronicleText.ShortName("帕斯卡德·杜尔森·玄晶")` 至少保留末段「玄晶」的规则；**先写用例再改**。
- [x] 校验 + 提交：`节点卡：行距 27/44/57、姓名 bestfit 5-9、死者也给提示`。

## Task 3: 男女标识与正确称谓（「标着父其实是母亲」）

**Files:** Create `Code/Utils/LineageRelationText.cs`；Modify `Code/UI/ClanLineageCanvas.cs`（`GenerationOf` 与 `RenderLayerLabels`）。

- [x] 纯逻辑：`LineageRelationText.Of(int pGenerationDelta, LineageParentKind pKind)`：与焦点同辈 → `本世`；上 1 代且 `Kind == Mother` → `母`，`Father` → `父`，未知 → `上 1 代`；上 2 代按 `祖母/祖父`；以此类推，超出 `LineageTerms.Ancestors` 范围回退 `上 N 代`。
- [x] 节点身份行改为「称谓 · 第 N 世」：焦点本人 `本世 · 第 3 世`，其母 `母 · 第 2 世`。称谓只对**直系祖先/后代**成立，旁支一律「旁支 · 第 N 世」——不知道就别说「父」。
- [x] 层标签（`RenderLayerLabels`）改为「上 1 代 / 本世 / 下 1 代」这类中性词；仅当该层所有节点对焦点是同一种关系（全父或全母）时才写「父」「母」。
- [x] 性别标识：卡片右上角 10×10 图标，`ui/Icons/iconMale` / `ui/Icons/iconFemale`（解包确认过存在；取不到时回退文字 ♂/♀ 不显示）。死者也显示（性别不随死亡消失）。
- [x] 单测：`Tools/sim/LineageRelationTextSim.cs` 覆盖 父/母/祖父/祖母/旁支/本世/越界回退 7 条。
- [x] 校验 + 提交：`世系图：称谓按父母区分、层标签中性化、卡片加性别标识`。

## Task 4: 只看单支（「家族庞大后想单看一支无从寻找」）

**Files:** Create `Code/Utils/BranchFilter.cs`；Modify `Code/UI/ClanLineageCanvas.cs`（工具区加开关、`ApplyFocus` 前插过滤）。

- [x] 纯逻辑：`BranchFilter.Descendants(graph, rootId)` 返回 root 的直系后代集合；`BranchFilter.LineToFounder(graph, id, founderId)` 返回该节点的父链；`BranchFilter.Isolate(graph, scope, id)` 返回 `子集 + 边`（只留两端都在集合内的边）。
- [x] UI：工具区第三行加「只看此支」开关（`UiKit.Plate`，激活态金色描边）。开启后 `_scope` 换成 `Isolate` 结果，状态行显示「单支 · N 人 · 第 X 世起」，再点一次恢复全族。
- [x] 与折叠共存：先 `Isolate` 再 `ClanLineageCollapse.Apply`（顺序不能反，否则额度按错误人数算）。
- [x] 单测：`Tools/sim/BranchFilterSim.cs` 8 条（含：根自己、无子、孙子跨层、旁支不进集合、边不悬空、路径含焦点、路径到始祖、空图）。
- [x] 校验 + 提交：`世系图：只看此支（直线后代 + 到始祖的路径）`。

## Task 5: 连线不重叠（「不同线叠在一块」）

**Files:** Create `Code/Utils/LaneAllocator.cs`；Modify `Code/UI/ClanLineageCanvas.BuildIndexes/DrawSiblingGroup`（`:880-960`）。

- [x] 纯逻辑：`LaneAllocator.Allocate(List<(float minX, float maxX, float preferredY)> groups, float top, float bottom, float gap)`：按 `preferredY` 从下往上、按 x 左缘排序做贪心；同一 y 上 x 区间不重叠的两组可共用轨道；每条轨道 `gap = 6`。返回每组实际 y。
- [x] 现状问题：`DrawSiblingGroup` 的 `bus = clamp(top - 14 - pRung*10)` 只有 3 档（`i % 3`），第 4 组起必然与前面某组同 y 且 x 重叠 → 用户看到的「并拢」。改为全层统一分配轨道。
- [x] 竖直段只在子节点 x 处从本轨道落到卡片顶；父到横线的竖段同理，**禁止竖线穿过别人的轨道区间**。
- [x] 单测：`Tools/sim/LaneAllocatorSim.cs` 10 条：三组不重叠、五组各占轨、区间可共用、轨道间距 6、数量多于可用轨道时压缩、空输入、单组、逆序输入结果稳定、贴合 top/bottom、结果可复现。
- [x] 校验 + 提交：`世系图：横向连线按轨道分配，不再并线`。

## Task 6: 兄弟姐妹开关（用户明确要在宗族世系里加）

**Files:** Create `Code/Utils/SiblingSet.cs`；Modify `Code/UI/ClanLineageCanvas.cs`（工具区开关 + 高亮）。

- [x] 纯逻辑：`SiblingSet.Of(graph, actorId)` 取同父或同母的其它子女，按 `BirthOrder` 升序，返回 `(id, rank, isMale)` 列表；同父异母要标 `庶`。
- [x] UI：工具区加「兄弟姐妹」开关；开启且有焦点时，把兄弟姐妹并入视野（与既有 `_scope` 求并集），卡片描边改藕荷色 `(0.87,0.62,0.70)` 并在身份行标「兄/弟/姊/妹」。焦点本身保持金框。
- [x] 关闭开关即回到原视野（不重建窗口，只重算 scope）。
- [x] 单测：`Tools/sim/SiblingSetSim.cs` 7 条（同父同母、同父异母标庶、无兄弟姐妹、排行序、死者也在集合、跨族不入、空图）。
- [x] 校验 + 提交：`世系图：兄弟姐妹开关（旁系高亮 + 庶出标注）`。

## Task 7: 本纪整屏窗口（**独立**，不与传承核查合并）

**Files:** Create `Code/UI/ChronicleWindow.cs`、`Code/Utils/ChronicleText.cs`；Modify `Code/UI/KingdomLineageTab.cs`（页签顶部加「本纪」入口按钮）。

- [x] 数据：`LineageReport.Build(...)` 已给出 `LedgerRow` 的 `realm/regnal/era/posthumousReason/events/reignUntil/reigning/startCities/endCities/...`；本任务**只读**，不改账本。
- [x] 卷首（沿用样式稿）：标题「{国号}本纪」，右上一枚朱印「宗正之印」；卷首统计一行 `国 X　氏 Y　世 N 主　年 M　城 C　民 P`（`ChronicleText.Headline(summary)` 纯函数）。
- [x] 四键：`展开全卷`（全部卷展开编年）、`收起`（只留卷头）、`标注`（显示/隐藏谥法判据与法理注）、`导出本纪`（写存档目录 `chronicle-{国号}.txt`，复用 `LineageReport.Export` 的编年段）。
- [x] 每任一卷：`一世 · 太祖武皇帝 · 承光 · 1-24 年 · 在位 24 年 · 首任`，下挂 `events` 逐年行（`元年　王即位，改元承光…`）；`restored/权领` 走「附卷」样式（暗红底、标「非太祖后」）。
- [x] 滚动：整页 `ScrollRect` + `RectMask2D`（复用 `ClanScrollList` 的三层结构，别自己写滚轮）。
- [x] 入口：`KingdomLineageTab` 页签里加一个 `本纪` 按钮（放在「导出文本」上方一行），点击 `ChronicleWindow.Open(kingdom)`；**不改**传承核查现有行结构。
- [x] 单测：`Tools/sim/ChronicleTextSim.cs` 6 条（卷首统计无数据时写「失载」、元年行、改元行、附卷标记、空事件、事件按年排序）。
- [x] 校验 + 提交：`本纪：独立整屏窗口（卷首/朱印/四键/逐年编年/附卷）`。

## Task 8: 人物家谱（含兄弟姐妹）

**Files:** Create `Code/UI/KinWindow.cs`、`Code/Utils/KinRelations.cs`；Create `Code/Patches/UnitWindowKinPatch.cs`；Modify `Code/Patches` 注册（`ModClass` 扫描 `IPatch` 自动注册，无需改列表）。

- [x] 纯逻辑：`KinRelations.Of(actor)` 返回 `父亲/母亲/配偶(Actor.lover)/子女（按 BirthOrder）/兄弟姐妹/上三代父系`；全部带 `id + name + isMale + birth + death + rankText`。跨族（不同 clan）打 `cross` 标。
- [x] 窗口：360×430（样式稿 B）——身份行、上三代三行、焦点金卡、子女按排行两列、兄弟姐妹一行、配偶一行、底部两键「看整屏世系图」「定位此人」。
- [x] 入口：`UnitWindow` 右上角克隆 `iconFavorite` 那类小按钮（参考 `Mods/0.51.+数据流家庭树FamilyTree_0.4.0/.../Patch/PatchUnitWindow.cs`），点击 `KinWindow.Open(actor)`。
- [x] 生育/死亡未知写 `?`（`KinNode.UNKNOWN_BIRTH == int.MinValue`，别直接打印）。
- [x] 单测：`Tools/sim/KinRelationsSim.cs` 9 条（全空、只有父、只有母、父母异族、子女排行序、兄弟姐妹含庶出、配偶在、死者仍在谱、跨族标）。
- [x] 校验 + 提交：`人物家谱：上三代/焦点/子女排行/兄弟姐妹/配偶 + 人物窗口入口`。

## Task 9: 大宗小宗语义配色（「颜色完全混乱」）

**Files:** Create `Code/Utils/ClanTierColors.cs`；Modify `Code/UI/ClanTreeWindow.cs:416-443`。

- [x] 定义四档 + 两特殊，全部进 `UiPalette`：`本宗` 金 `(0.94,0.80,0.48)`、`君统`（族中出过本朝国王）朱 `(0.80,0.36,0.30)`、`大宗`（始祖直系，未称王）竹绿 `(0.62,0.81,0.64)`、`小宗` 天青 `(0.55,0.73,0.86)` 并按代数每层降 12% 明度、`失宗/孤儿` 灰、`旁支` 藕荷。
- [x] 判定纯函数：`ClanTierColors.Tier(clanId, homeId, rootId, royalClanIds)` → 枚举；`ColorOf(tier, depth)`。
- [x] 卡片：底色由 `ColorOf` 决定，不再用 `clan.getColor()`（那套是每个族随机色，正是混乱来源）；描边：本宗金、君统朱、其余 `(0,0,0,0.45)`。
- [x] 标题下加一行图例：「■ 本宗　■ 君统　■ 大宗　■ 小宗」（小方块 8×8 + 8 号字）。
- [x] 单测：`Tools/sim/ClanTierColorsSim.cs` 7 条（本宗优先、君统次之、大宗再次、小宗按深度递减、孤儿、未知族、颜色不重复）。
- [x] 校验 + 提交：`大宗小宗：四档语义配色 + 图例，去掉每族随机色`。

## Task 10: 世系图窗口接壳 + 文档与总校验

**Files:** Modify `Code/UI/ClanLineageWindow.cs`；Modify `docs/{DECISIONS,HANDOVER,BACKLOG}.md`；两份 `.workbuddy/memory/2026-11-05.md`。

- [x] `ClanLineageWindow.Build` 改走 `UiWindow`，删除自绘遮罩/框/标题/关闭；工具区随内容区高度重算（`ChromeHeight` 仍 92）。
- [x] 文档：DECISIONS 追加一条（为什么本纪独立、为什么不再用每族随机色、轨道分配算法）；HANDOVER 加一行表格；BACKLOG 更新条目与末行统计。
- [x] 全量校验 `run-checks.ps1` 退出 0；`verify-build.ps1` 0 warning。
- [x] 提交并提示用户重启游戏。

---

## 验收清单（交付前逐条勾）

1. 本纪是**独立整屏窗口**，从王国传承页进入，传承核查行结构未变；
2. 节点卡三行不重叠，长名缩字号不截断，死者也有提示；
3. 卡片有男女标识；母亲显示「母」不是「父」；层标签为「上 1 代」这类中性词；
4. 「只看此支」能把一个支系单独拎出来，状态行给出人数；
5. 同一层多条父组横线各占一条轨道，间距恒 6，不再并线；
6. 「兄弟姐妹」开关能高亮旁系并标庶出；
7. 人物家谱有兄弟姐妹、子女按汉字排行、配偶跨族标注；
8. 大宗小宗四档语义色 + 图例，同色不再满天飞；
9. `run-checks.ps1` 退出 0（0 error / 0 warning），新增用例全绿。

## 并行施工建议（另一个会话能干什么）

见对话里的答复：把**数据与文案层**切给第二个会话（编年事件种类、谥法/庙号考据扩充、导出器、用例），它在独立 `git worktree` 里干活，不碰 `Code/UI/**`、不碰 `Locales/**`、不运行 `Tools/build`，合并时由主线跑全量校验。

## 完成情况（2026-11-05 收尾）

- T1–T9 全部完成；提交分两批：D44（T1/T2/T3/T9）与 D45（T4–T8）。
- T7「右上一枚朱印宗正之印」作废：用户 m06845 要求去掉所有朱印，本纪窗口只留文字标记。
- T8 入口改方案：原版人物面板自带家谱页（`UnitWindow._button_genealogy_tab` + `UnitGenealogyElement`），改为 Harmony 挂 `UnitGenealogyElement.showContent` 后置加一枚「家谱」键，不再克隆 `iconFavorite`（坐标不可靠）。
- 本纪四个开关里的「导出本纪」直接复用 `LineageReport.Export` 的编年段，不另写导出器。
