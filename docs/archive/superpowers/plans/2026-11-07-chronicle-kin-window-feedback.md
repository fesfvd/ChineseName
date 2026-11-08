# 本纪、家谱与承继交互问题修复计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 修复 Q42–Q49 中已证实的滚动/拖动/亡者导航/证据文案/死亡播报根因，并让本纪更易读、可直达君主宗谱。

**Architecture:** 保持现有 `ClanScrollList`、`ClanLineageCanvas`、`KinRelations`、`LineageReport`、`ChronicleFeed` 和账本边界，不另造通用 UI 框架。把 UI 输入修复、快照驱动家谱、玩家文案、死亡事件身份与事实快照拆成独立批次；证据数据和玩家叙述分层，历史播报使用稳定身份及发生时快照，不以当前 Actor/国名事后反推。实现中的事件数据变更须显式迁移账本 DTO 并覆盖旧档。

**Tech Stack:** C# / Unity UGUI / Harmony / Newtonsoft JSON；`Tools/ledger-sim`（链接生产账本代码）、`Tools/sim`（纯逻辑文本）；`Tools/scripts/run-checks.ps1`；WorldBox 0.51.2 实机验收。

---

## 已定位根因与边界

1. **Q42/Q43 列表**：`ClanScrollList.Create` 已在 viewport 放可射线透明 Image，列表行也实现 hover tooltip（`KingdomLineageTab.AddRow` 在行根同时放 `UiHover` 与 `TipButton`）。真实游戏 `TipButton.Start()` 对 Button 调 `ButtonExtensions.OnHover`；后者在同 GameObject 增加 `EventTrigger`，而 Unity `EventTrigger` 实现拖动/滚轮事件接口，因此行根成为 `ScrollRect` 之前的首个 handler。事件在 hierarchy 首个 handler 处处理，viewport/ScrollRect 收不到。`ClanScrollThumb` 已有 14px 透明命中区，但条本身只有 3px 且 alpha 0.22；当前热区锚最右边，玩家称只能在屏幕最右边缘命中。代码证据：`Code/UI/ClanScrollList.cs:62`、`:73`、`:89`、`:100`、`:115`、`:247`；`Code/UI/KingdomLineageTab.cs:1200`、`:1271`；真实接口 `E:/Game/源码/Assembly-CSharp/TipButton.cs:23`、`ButtonExtensions.cs:25`。实现前仍要在实际事件系统确认事件确实落在行根 EventTrigger，避免把一般 UGUI 路由规则套错事件。
2. **Q48 家谱平移**：`KinWindow.Open` 只给 Content 加 `RectMask2D`，未创建 viewport/content 双层，也没有 `IBeginDragHandler/IDragHandler/IScrollHandler`（`KinWindow.cs:101`）。宗谱 `ClanLineageCanvas` 则有 LocalPoint、pan 累加和滚轮缩放（`:1368–1410`）。故家谱目前裁剪有了，但内部平移输入链根本不存在。标题/窗口拖动与内容平移是不同输入目标。
3. **Q49 亡者焦点**：树投影 `KinRelations.Of(LineageLedger.Graph, id, lover)` 本身不要求 Actor 存活；但 `KinWindow.FocusOn`（`:524–545`）和 `Locate`（`:562–573`）先调 `ClanLineageCanvas.Live(id)`，死者必然被拒。`Update` 又以活 `SelectedUnit` 做面板跟随（`:597–627`）。焦点身份需从 Actor 改为 ledger graph 中的 ID/快照，并与地图上的活 Actor 操作分开。
4. **Q44 本纪宗谱入口**：目前 `ChronicleWindow` 没有节点导航按钮，只有导出/标注/展开工具（`:121–142`）。`ClanLineageWindow.Open(Clan, ...)` 仅从 live Clan 建图并随后 `Locate(focusId)`（`ClanLineageWindow.cs:45`、`:83`）；死者/灭族后找不到 live Clan 时，须使用账本图及 founder 快照入口，不可伪造 live Clan。宗谱 `Locate` 能直接按存档图节点定位（`ClanLineageCanvas.cs:535–570`）。
5. **Q45 本纪颜色**：`ChronicleWindow.AddVolume` 各类文字已有少数 Gold/Muted/Hint/EventColor，但关系、在位、卷次、注文均是 Muted，尚未按明确事件语义区分；统一 token 位于 `Code/UI/Kit/UiPalette.cs`。
6. **Q46 详情**：`LineageReport.BuildDetail`（`:461–495`）把 KinshipCore 的 note、LCA 两侧路径直接展示；它们是计算证据，不是玩家文案。保留 `lcaId/name`、distance、path/pathVersion 等核查数据，另提供叙事字段/纯函数；不从距离猜嫡庶、长幼、具体房次。`LedgerRow.detail` 当前同时被 tooltip、展开详情和导出引用，须明确技术证据只留核查/诊断导出，玩家界面和本纪导出改用 narrative。
7. **Q47 死亡播报**：`ChronicleFeed.Compose` 的 `king_dead/king_killed` 只用 `Throne(国家名, special2姓名)`（`ChronicleFeed.cs:228–234,321–326`），不读 `ReignRecord`。`Observe` 只按 `special2` 名字倒查最近同名任期（`ChronicleEvents.cs:112–117`、`LineageLedger.cs:761–791`），会有同名/同国重名风险。`ReignEvent.text` 是事件发生时固化的不可变文案（`ReignEvent.cs:4–10`）；`Render` 刻意不查当前账本（`ChronicleFeed.cs:171–190`），避免用后来状态改写旧历史。谥号目前在下一任 `RecordAccession → Grant` 时才给上一任定（`LineageLedger.cs:1025–1026`、`ReignTitling.cs:251–289`），死亡先发生时不能立刻引用正式全称。Actor 销毁前的 `CaptureBeforeDestroy` 已保留人员 birth/death year 和亲属图节点，但 ReignRecord 未存 death actor ID/time/city/age/cause（`LineageLedger.cs:619–664`）。需在死亡源头、清城/销毁前冻结事件事实并定谥，后续 Grant 必须幂等不覆盖。

## 文件与职责

- `Code/UI/ClanScrollList.cs`：滚动 viewport、滚动条视觉与 thumb 命中几何；可能新增独立转发组件（如 `ClanScrollRelay`），不要在每个页面复制事件逻辑。
- `Code/UI/KingdomLineageTab.cs`：只调整 hover/tooltip/button 的挂载目标与本纪入口上下文。
- `Code/UI/ChronicleWindow.cs`：本纪可读颜色、宗谱入口控件和按行绑定当前 `LedgerRow` 的回调。
- `Code/UI/ClanLineageWindow.cs`、`Code/UI/ClanLineageCanvas.cs`：增加 ledger graph/snapshot 入口，沿用现有图构建与 Locate；地图打开 Actor 仍单独要求 live actor。
- `Code/UI/KinWindow.cs`：加入 viewport/content 平移输入、ID 焦点、快照重绑、谱内定位与地图定位分离。
- `Code/Utils/ChronicleText.cs` 或新增纯文本 helper：证据到玩家叙述与死亡事件句式，保证确定性、易测。
- `Code/Debug/LineageReport.cs`、`Code/Debug/ReignTitling.cs`、`Code/Debug/ChronicleFeed.cs`、`Code/Debug/ChronicleEvents.cs`、`Code/Debug/LineageLedger.cs`、`Code/Debug/ReignEvent.cs`：证据/narrative 分层、身份键、死亡时事实冻结、老档默认值与序列化。
- `Code/Patches/LineageLedgerPatch.cs` 与新增/现有死亡 Harmony 源头 patch：在原版死亡日志调用且 Actor/城市尚可解析的时刻捕获 king ID、city、age、cause 并冻结定谥。需先按反编译 Actor.cs / WorldLog.cs 确认真实目标方法签名与调用顺序；若日志前缀跨方法传递 ID，用 scoped try/finally 上下文，仅给对应死亡 WorldLogMessage 写 unit_id，禁止以姓名/位置模糊匹配。
- `Tools/ledger-sim/*Cases.cs`、`Tools/sim/ChronicleTextSim.cs`、必要 `.csproj` 链接、GameStubs：纯逻辑/账本回归。`Locales/ch.json`、`cz.json` 及 `docs/CHECKLIST_INGAME.md`：新增按钮和提示键、实机清单。

## 阶段 1：修君主列表输入与滚动条（Q42/Q43）

**目标**：悬停任一行时滚轮照常滚；从行中部纵向拖动可滚；thumb 对比度清楚且热区能从视觉滚动轨道的中段抓取；保留 hover tooltip 和行点击。

- [x] **1.1 先加回归观察/测试夹具**：为新纯几何 helper（建议将 `ThumbGeometry` 的 handle height / drag normalized delta 计算从 MonoBehaviour 拆成纯静态函数，或在现有 LedgerSim 中测试）覆盖 content≤viewport 无 thumb、长列表最小 thumb、拖动上下边界 clamp、任意屏幕 Y 轨迹映射 0..1。此测试不替代 UGUI 事件验证。
- [x] **1.2 将悬停/tooltip 与行点击拆开**：不要让负责 `Button` 点击与 `TipButton` 自动 `EventTrigger` 的同一个行根 Graphic 同时占满并截获滚动接口。把 `TipButton`/tooltip 放到纯文字/局部目标上，或用专用 `ClanScrollRelay` 在行内拦截 `IScrollHandler`/拖拽并委托父级 `ScrollRect`，同时保留 Button 按下/松开点击。不得直接把 `EventTrigger` 替换成另一个仍实现同接口且吞事件的组件。对 drag 使用潜在拖拽阈值；只有确实成为滚动手势时令 Button 不可点击，拖动结束后 0.15 秒抑制误点。若采用 relay，完整转发 BeginDrag/Drag/EndDrag/Scroll，并以 host 的 ScrollRect 为明确目标，不依赖不确定的父层自动转发。
- [x] **1.3 修 thumb 拖拽映射**：在 thumb 可视条中心/手柄上按 pointer 局部坐标直接算目标位置，而非只累加 `delta / range`；pointer down/drag 可在整条轨道上定位并让手柄跟指针，拖动期间调用 `scroll.StopMovement()`。扩展透明 hit rect 使其覆盖可视条两侧和行区内缘，不能仅锚在最右缘；确保 thumb/track sibling 顺序不会挡列表主体滚轮和内容拖拽。尺寸、位置转换统一用 UI local space，兼容 CanvasScaler。
- [x] **1.4 视觉 token**：把 `ClanScrollList` 的 3px / alpha .22 条改为颜色 token（UiPalette 新增如 `ScrollThumb` / `ScrollThumbHover` / `ScrollTrack`），提高静态对比；hover/drag 更醒目。不要私写另一套色值到每个页面。
- [ ] **1.5 验收**（实机待验；滚动条几何已有 30 条推演）：测试 kingdom list 与 chronicle 两个使用者；鼠标停在姓名、帝系文字、Tooltip 热区、行空白时滚轮都滚动；左键轻点仍触发行行为/tooltip；向下拖行中部滚动且无误点击；滚动条可视中心与相邻两侧都能抓取、从顶部一拖到底/反向、拖动结束不跳；不同分辨率/CanvasScaler 与触屏单指滚动检查。运行 `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/run-checks.ps1`。

## 阶段 2：家谱内部平移与亡者谱内导航（Q48/Q49）

**目标**：家谱中键拖动只平移谱内容；卡片点击可切到账本中存在的死者并保持焦点；“地图定位”仍对死者明确不可用。

- [x] **2.1 分离坐标层**：`KinWindow.Open` 建固定 viewport (`Image.raycastTarget=true` + `RectMask2D`) 和可平移 content root；卡片/连线/层标签放 content root，卷首与按钮放 viewport 外固定层。不要对 `_window.Content` 整体 pan，否则按钮、标题及输入会一起漂移。
- [x] **2.2 添加输入 handler**：新增 `KinCanvasInput : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler`（命名可按代码风格调整）；BeginDrag 只接受中键（桌面）或单指触屏，转换 pointer 到 viewport local point，Drag 累加 anchoredPosition，EndDrag 清状态并抑制点击 0.15 秒；滚轮缩放先作为可选增强，用户本轮仅要求中键平移则默认不加 zoom。卡片 Button 左键点击保持独立，不复用标题牌 `UiDrag`。背景及所有装饰 Image 的 raycastTarget 配置要使中键空白区和卡片区均到输入 handler。
- [x] **2.3 先纯 ID 构树再投影活人**：提供 `BuildTree(long focusId, long loverId = -1L)` 从 `KinRelations.Of(LineageLedger.Graph, focusId, loverId)` 建树；Actor overload 仅用于 `CaptureKin` 和获取 live lover 后委托 ID overload。维护 `_focusId`，`FocusOn(id)` 先确认 Graph.TryGet 并生成树；不调用 `Live(id)` 来决定谱焦点。`Update` 只在 `SelectedUnit` ID 真变化时清钉/改焦点，selected ID 未变时尊重 `_pinnedId`，避免死者无 Actor 时回弹。死者卡头像仍传 null Actor，让 `ClanLineageNode` 用已有的快照占位图。
- [x] **2.4 区分谱内定位与地图定位**：卡片单击/谱内“定位此人”按钮以 snapshot ID 调 `FocusOn(id)` 并重画/居中 content。地图按钮单独命名/提示，仍 `Live(id)`；死者反馈“只能在宗谱中查看，无法定位到地图”，不可关闭家谱或清除当前地图选中。移除或重定义现有 `Locate` 的混合语义。
- [x] **2.5 快照不足状态**：ID 不在图中时显示“谱系档案缺失/未记录”，不显示“已不在世”；有死者节点但亲属边不完整时仍显示该人的姓名、生卒与已知亲属，缺失一侧单独标记。严禁为家谱点击死者重新扫描全世界、创建/复活 Actor。
- [ ] **2.6 测试**（推演已完成：死者家谱 + 焦点钉；实机待验）：在 `Tools/sim` 链接真实 `KinRelations`，造 dead root graph 验证本人、姓名、生卒、性别、祖先、同胞、子女；缺失 ID 返回 unknown；焦点 pin 状态纯逻辑测试（面板选中 ID 未变保持、真的换 ID 才跟随）。实机：中键空白处/卡片处拖动，左键仍切焦点；点死者切家谱且不回弹；地图定位死者提示失败但谱不关闭；大亲属组裁剪正常；从家谱进宗谱返回后人物面板入口仍可重开。

## 阶段 3：本纪宗谱导航、语义色与承继叙述（Q44/Q45/Q46）

**目标**：每一卷有清楚的“查看宗谱”入口，能聚焦到对应君主快照；本纪各类文本用颜色表达信息角色；玩家视图不再暴露原始 LCA 路径计算串。

- [x] **3.1 做 snapshot-aware 宗谱入口**：`ChronicleWindow.AddVolume` 给每卷增加至少 22×22 的图标按钮/短按钮，回调捕获 `LedgerRow.toId`、所属 kingdom ledger 与当前卷 context。`ClanLineageWindow` 增加 `OpenSnapshot(KinGraph graph, long founderId, KinNode founderOverride, Transform anchor, Action<long> openActor, long focusId)` 或等价 overload，直接复用 `ClanLineageGraph.Build(graph, founderId, founderOverride)`、既有布局与 `Locate(focusId)`；若 graph 中找不到确定始祖，不从 `clanName` 猜 clanId，不伪造 live Clan，提供临时 root/明确“始祖身份缺失”状态。死者只允许谱内定位，不调 `OpenActor`；同 kingdom 窗切换时刷新当前卷 focus。
- [x] **3.2 按含义分配本纪颜色**：新增并仅使用 `UiPalette` token；建议规则：卷次/列头与说明 Muted，现任君主称谓 Gold（已退位君主使用 Text 或 Muted，不能全卷金色），正式谥号/关键入继关系采用 Gold 的有限强调，年代 Hint，日常事件 Text，旁注 Muted，附卷标识 Seal，未知/补录 Muted。由于目前 `LedgerRow` 将 Style 合为一个字符串，若要独立着色庙号/谥号/姓名，需拆成短 Text segments 并用共享布局宽度，禁止整串同色却宣称分语义。对比度须与暗底满足 `UI_DESIGN_SYSTEM.md` 的要求，朱色仅标记不用大段正文。
- [x] **3.3 证据字段与面向玩家的文案分离**：保留 KinshipCore 的 `note/lcaName/fromDistance/toDistance/fromPath/toPath/pathVersion` 作为证据。新增纯函数 `ChronicleText.SuccessionNarrative(KinDegree degree, bool sameClan, string relationship, string commonAncestor, int fromDistance, int toDistance, string fromBranch, string toBranch, bool evidenceComplete)`（精确签名可调整但参数均为稳定证据值，不收 Unity 类型），输出自然叙述。按已知关系与证据表达“同出某祖一支”“由某旁支承继”；证据不够则“具体支系关系失载”，不把图距离转成堂叔/几房/长幼/嫡庶。用户样例若证据完整，可表达：“两位君主同出苍熙一支：前任承苍德明一系，继任者承苍九劫一系，故由旁支宗亲承统。”
- [x] **3.4 使用新的 narrative 字段**：`LineageReport.BuildDetail` 改构建/读取 `narrative`；ChronicleWindow 展开段和玩家 tooltip 使用 narrative，`LineageReport.Export` 可并列输出“承继叙述”和“谱系证据（核查）”两节或由现有核查导出保留证据。不要覆盖既有 `note/path` 或在 v7 里改它们含义；若 narrative 不持久化，可从当前行证据确定性派生，旧账本也可显示。避免详情 tooltip 再把 `pRow.detail` 生搬过去。
- [ ] **3.5 测试/实机**（叙述与入口的纯逻辑断言已完成；实机待验）：在 `Tools/sim/ChronicleTextSim.cs` 增加直系、旁支共祖、完整双方路径、缺始祖/缺路径/未知 degree、入继/改朝场景断言；确保绝不从距离猜亲等。入口测试验证传入 focusId 精确等于 LedgerRow.toId、死者不调用地图 Actor delegate、缺始祖安全降级。实机看本纪首任、直系继承、旁支入继、死者卷与始祖失载卷；按钮可点且不会触发整卷折叠；语义色区别明显、色盲/灰阶不致丢失唯一信息。

## 阶段 4：死亡时完成正式称谓与事实播报（Q47）

**目标**：自然死亡和被弑实时、本纪落账文本与接管的 HistoryHud 文本使用同一正式人物身份；有据则写死亡城市与享年；句式可变但跨存档/重排完全稳定。

- [x] **4.1 先定 DTO 与测试**：`ReignRecord` 增加有向后兼容默认值字段：`deathActorId`（-1）、`deathTime` 或稳定 year/timestamp（未知 sentinel）、`deathAge`（-1）、`deathCity`（空）、`deathCause`（自然/被弑/未知）、`deathNarrative`（空）、`posthumousFinalized`（false）。保留王国 ledger `kingdomId` 与任期 `toId`；v7→v8 对新增可空/缺省字段读写测试。真实死亡日志消息已有 `kingdom_id` 但无 `unit_id`，在源头 hook 用严格作用域绑定 actor ID 至恰好这条消息，禁止按同名/位置推测。
- [x] **4.2 死亡前冻结并定谥**：检查 WorldBox 反编译 `Actor.cs` 与 `WorldLog.cs` 方法签名/顺序；在 `WorldLog.logKingDead/logKingMurder` 进入时，Actor 仍存活快照且城市未清除。由 Harmony 前缀以死者 actor ID 找对应 ReignRecord，先冻结死亡年、年龄、可解析 City 与死因；以冻结的任期结束统计调 `ReignTitling.Posthumous(...)` 和 Temple（若缺），写 `posthumousFinalized=true`。不要用首都替代 city。死亡日志创建后在 WorldLogMessageExtensions.add 附加 `unit_id` 和 `kingdom_id`，只对当前 scoped death message 赋值；scope 用 try/finally 清理，避免递归、下一条消息或其他国误继承。
- [x] **4.3 使 Grant 幂等**：`ReignTitling.Grant` 在补 `pPrevious` 时若 `posthumousFinalized` 为 true，保留已有死亡事实、temple、posthumous、reason；退位但未死的旧君仍沿现有 Grant 定谥路径。死亡钩子与交接先后任意时只产生一个最终结果；禁止 Grant 因为 `posthumous` 已有值但死亡快照缺字段而覆盖/猜补。
- [x] **4.4 单一死亡文案 formatter**：新增纯函数（建议 `ChronicleText.DeathSentence(formalTitle, recordedName, cause, city, age, stableVariantSeed)`）；称谓优先“庙号 + 谥号王号 + 姓名”，谥号尚缺或旧档缺失则回退该任已存 `toName`，不拼当前王国名/现任王/今天国号。按已知 cause 分流自然死亡/被弑/未知；城市/年龄只在字段可证时附加。以 `kingdomId + actorId + deathYear/time + cause` 的稳定散列选择固定模板表，不用 `string.GetHashCode()`、`UnityEngine.Random` 或运行时当前文化；同一身份无论重开、排序、调用次数都得同句。模板仅换语序，不改因果、地点和年龄事实。`ChronicleFeed.Compose` 的 Observe 和 Render 都调用同一 formatter，但 Render 只按 WorldLogMessage 已落盘身份/快照取得称谓，绝不能查今天的 actor/current king/current realm。若历史消息没有 unit_id 或已有 death snapshot，则原样回退现有安全文案，不按同名强行补绑。
- [x] **4.5 接管显示/账本一致**：确认 WorldLogMessage 的 `unit_id`、时间戳与 kingdom id 能在存档回放恢复；若运行时 WorldLogMessage 本身无法持久化额外 deathNarrative，则把 identity 映射按 `(kingdomId, actorId, deathTime)` 存账本并由旧消息时间匹配，唯一命中才替换；零/多命中保持旧文本。账本事件 text 在死亡发生时即写最终句；本纪 Render 只读该 text。不得在 HistoryHud 重排时按当前 ReignRecord 重写历史。
- [x] **4.6 用例覆盖**：`Tools/ledger-sim/ChronicleFeedCases.cs` 测自然死亡/被弑、同名不同 actor、老王退位后死亡、新王同名、国号后来变化、缺 actor ID 不模糊绑定、缺城/年龄/称号回退；`TitlingCases.cs` 测死亡 finalized 后 Grant 不覆盖与退位未死仍定谥；`ChronicleExportCases.cs` 测播报/本纪导出文本一致；固定种子跨序列化重开得到相同 variant；DTO v7 加载缺字段默认值与 v8 round-trip。
- [ ] **4.7 实机验收**（账本侧 11 条用例已完成；Harmony 与实机顺序待验）：确认原版死亡源头 hook 顺序、Actor.age/city 的有效时刻、正常死亡与谋杀两路只有一条账本事件且 HistoryHud 接管同步、本纪标题谥号及时出现、死亡城市不是首都 fallback、年龄正确、同名角色不串账、旧消息无 ID 时安全保留原文、重新打开历史窗或读档后句式不变。

## 交付与统一验收

- 每阶段独立提交，先添加失败用例，再实现；修改同一大文件前读取完整目标段并检查当前工作区/mtime，保留仓库已有 WIP。
- 每阶段运行 `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/run-checks.ps1`；要求整树 build 0 C# error/warning、succession-sim 与 ledger-sim 0 fail、assets/locales/architecture 全绿。若改账本 DTO，必须更新所有版本写死断言与旧版本迁移用例。
- 新增任何双语可见标签/提示，都同步 `Locales/ch.json` 与 `Locales/cz.json` 并验证键数与 key 集一致。
- 实机必须冷启动触发 NML 重编，确认 `CompiledMods/一米_中文名.dll` 时间晚于源码；按阶段清单截图，不能用纯逻辑用例替代 Unity/EventSystem/Harmony 验收。
- 更新 `docs/ISSUES_2026-11-06.md`：Q42–Q49 从“只登记”改为根因已证/已改/待实机，不能删历史反馈；更新 `docs/CHECKLIST_INGAME.md` 新专项；`docs/HANDOVER.md` 更新主线与 DTO 版本/验证结果；`docs/BACKLOG.md` 按四阶段登记；需要新增产品取舍时在 `docs/DECISIONS.md` 追加决定。

## 交接阅读

先读 `AGENTS.md`、`docs/HANDOVER.md`、`docs/DECISIONS.md` D83–D95、`docs/UI_DESIGN_SYSTEM.md`、`docs/ISSUES_2026-11-06.md` Q42–Q49；继承与宗祧规则不得因 UI 文案修改而改变。