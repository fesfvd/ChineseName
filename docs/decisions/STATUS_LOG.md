# 决策记录：历史状态块（已过期）

2026-11-14 从 `docs/DECISIONS.md` 原样切出。这些「附：文档状态」块是逐次追加的现场状态快照，
当时记的进度、计数、待办早已被 `docs/HANDOVER.md` 取代；留在这里只为追溯某条决定的验收情形。

**不要据本文件判断当前状态。** 当前状态只认 `docs/HANDOVER.md`。

---

## 附：文档状态
- 双语键 73 → 74（`cn_lineage_collapsed`「已折叠 {0} 人」）。
- 推演 446 → 458（新增 `Tools/sim/ClanLineageCollapseSim.cs` 12 条：额度裁剪、标记 id、标记层号、边不悬空、折叠后更窄、再点一批、额度足够后不折叠、人少不折叠、空视野回退）。
- 人物面板入口（U20）用户明确「暂且按下不表」，BACKLOG 标为 paused，不再排期。

## 附：文档状态（D29 追加）
- 无新增双语键（74 键不变），无新增推演用例——这轮改的是坐标与 sprite 名。
- 图标解包工具：`python -m pip install UnityPy pillow`，用 `UnityPy.load(resources.assets)` 遍历 `Sprite` 按 `m_Name` 存 png；抽出的 5 张均为 28×28。

## 附：文档状态（D30 追加）
- 双语键 74 不变（只改了 `cn_lineage_gestures` 的值）；无新增推演用例。
- 图标对照图：`Temp/cnprobe/icons_city.png`（19 枚 28×28 原版图标，4 倍最近邻 + 名字），临时产物不进仓。

## 附：文档状态（D31 追加）
- 双语键 74 不变；无新增推演用例（这轮改的是 sprite 与按钮构造）。
- 预览图 `.workbuddy/shots/locate-icon-preview.png`（640×250，旧红钮+iconCitySelect / 新深钮+iconGPS / 1x、2x 实际尺寸）与 `.workbuddy/shots/icon-gps-28.png`（原始 28×28）留在仓内 shots 目录；解包脚本 `Temp/cnprobe/pin3.py`、`pptr.py`、`gps.py` 为临时产物，不进仓。

## 附：文档状态（D32 追加）
- 双语键 74 不变；新增纯逻辑文件 `KinTermText.cs`、`KingTitles.cs`（已链进 `Tools/sim/SuccessionSim.csproj` 与 `Tools/ledger-sim/LedgerSim.csproj`）。
- 预览图 `.workbuddy/shots/lineage-relation-title-mock.png`（748×917，按真实单位 2.6 倍渲染的版式 mock：名号列 + 长子/次子 + 定位键改前/改后对照），非实机截图。

## 附：文档状态（D33 追加）
- 双语键 74 不变（折叠箭头的 ▲/▼ 与明细行都是硬编码字符，没有走本地化——它们是符号与数字）。
- 新增文件：`Code/Utils/ReignStatsText.cs`、`Code/Patches/KingdomWarPatch.cs`、`Tools/sim/ReignStatsSim.cs`；`Tools/ledger-sim/GameStubs.cs` 补了 `KingdomData.kingID`、`War`/`WarData`、`Kingdom.getWars`（只在这份可执行文件里生效，带 `#if LEDGER_SIM` 护栏）。
- 预览图 `.workbuddy/shots/reign-chronicle-mock.png`（按真实单位 2.6 倍渲染：折叠态 / 展开态两栏 + 四行明细），非实机截图。

## 附：文档状态（D34 追加）
- 双语键 74 不变（本轮的台阶、分色、描边都是代码量，没有新增文案）。
- 无新增推演用例（连线是渲染几何，没有可断言的数据面；折叠与布局的用例仍在 ClanLineageCollapseSim 里）。
- 未生成新预览图：连线效果依赖真实族谱数据，mock 只会误导。

## 附：文档状态（D35 追加）
- 双语键 74 不变；无新增推演用例（这轮是布局与渲染，没有可断言的数据面）。
- 顺手查清并补上：外层 wrapper 的 `.git` **一次提交都没有**（HEAD 只有 `ref: refs/heads/main`，`logs/HEAD`、`packed-refs`、`refs/heads/main`、`COMMIT_EDITMSG` 全都不存在），所以「git 有历史」是记忆偏差，回滚不了任何改动。已就地建立基线 `904509a`（617 文件，`.gitignore` 排除约 48MB 的 `bin/obj`，`core.autocrlf=false` + `* -text` 防 git 改写词库行尾），此后每轮可回滚。

## 附：文档状态（D36 追加）
- 双语键 93（并发 UI 进程另加了「与前任关系」三键，本轮未新增键）。
- 推演 702 通过；账本 20 用例 / 326 断言。
- 规范文档已同步：`docs/SUCCESSION_SPEC.md`、`docs/CLAN_SPEC.md` 整篇按宪法重写；`docs/LINEAGE_CHANGES.md` 补「宪法整合」一节与旧档迁移说明。

## 附：文档状态（D38 追加）

- 无新增双语键，仍是 93 键；无新增推演用例（纯重构，推演数不变）。
- `docs/UI_DESIGN_SYSTEM.md`：色板来源改指 `UiPalette`，补 `TabIdle` / `Hint` 两行；组件表把 Plate / Hairline / Label / 页签的位置改到 Kit，并加一段「W1-1 已就位」的说明。

## 附：文档状态（D39 追加）

- 无新增双语键，仍是 93 键；新增推演用例 5 条（账本 20 → 25 用例）。
- 新增文件：`Code/Debug/ReignEvent.cs`、`Code/Debug/ReignTitling.cs`、`Tools/ledger-sim/TitlingCases.cs`。
- 本纪窗口（W3）仍按样式稿实现，但数据来源已固定为账本 v5 的 `era/temple/posthumous/events`。

## 附：文档状态（D40 追加）

- 无新增双语键（谥法解与判据都是数据里的中文，不进 Locales），仍是 93 键。
- 新增文件：`Code/Debug/ReignScore.cs`；账本用例数不变（25），断言 372 → 377。
- 谥号文案（含谥法解）目前直接写在代码里，若日后要做双语，需先把它挪进词库。

## 附：文档状态（D41 追加）

- 双语键 93 不变（谥字、谥法解、出典都是数据里的中文，不进 Locales）。
- 双谥表与字库都在 `Code/Debug/ReignScore.cs` 一张表里，加字/加双谥只改数据。
- 账本断言 377 → 381（新增双谥出处、王号收尾、字库规模三类断言）。

## 附：文档状态（D42 追加）

- 双语键 93 不变（庙号字池、前缀白名单、谥法解都是代码里的中文数据，不进 Locales）。
- 庙号字池与谥号三层数据都在 `Code/Debug/ReignTitling.cs` 与 `Code/Debug/ReignScore.cs` 两张表里，加庙号/加字/加前缀只改数据。
- 账本断言 381 → 550（新增庙号唯一、谥号唯一、派生双谥可读三类断言）。

## 附：文档状态（D44 追加）

- 双语键 93 不变（称谓、层标签、「旁支」都是代码里的中文常量，与谥号同理；要进 Locales 得等 UI 文案统一收口）。
- 新增 `Tools/sim/LineageRelationSim.cs`，`Program.cs` 里在 `RunLineageTermsScenarios()` 后调用。
- 样稿 PNG 已重出（`.workbuddy/shots/mock2-*.png`），朱印不可见。

## 附：文档状态（D43 追加）

- 双语键 93 不变（国号是代码里的中文数据，不进 Locales）。
- 派生规则全在 `Code/Debug/RealmName.cs` 一张后缀表 + 一个截断函数里，加通名只改数据。
- 账本断言 550 → 589；新增的 `realms.txt` / `names.txt` 是调参产物，不入库。

## 附：文档状态（D45 追加）

- 双语键 93 → **121**（此前各条记录里的 93 是 D38 时的数；本轮实测 `Locales/ch.json`、`cz.json` 各 121 键）。
- 新增 5 个用例文件：`Tools/sim/BranchFilterSim.cs`、`LaneAllocatorSim.cs`、`SiblingSetSim.cs`、`ChronicleTextSim.cs`、`KinRelationsSim.cs`；
  `SuccessionSim.csproj` 各加一条 `Link`，`Program.cs` 依次在 `RunLineageRelationScenarios()` / `RunChronicleTextScenarios()` 之后调用。
- 本纪窗口按用户裁决**不画朱印**；计划 T7 里「右上一枚朱印」一条作废。

## 附：文档状态（D46 追加）

- 无新增编译单元、无新增双语键（仍 121）、无新增推演用例（仍 784）。
- `run-checks.ps1` 多一步 `mod-copies`，排在 `build` 之前：后面的全绿都要建立在「游戏加载的是这一份」之上。

## 附：文档状态（D47 追加）

- 双语键 121 不变（编年文言与庙号池都是代码内数据，不进 Locales）。
- `docs/CHRONICLE_DATA.md` 是数据侧权威表（庙号池容量、kind 表、文言模板）；D42 只保留结论与理由，数字改动两处同步。
- 账本新增两个 internal 测试钩子（`ChronicleFlushPending` / `ResetChronicleFlushClock`），只读写静态时钟，不参与玩法。

## 附：文档状态（D48 追加）

- 双语键 121 -> **130**（`cn_kin_open_wide`、`cn_kin_children`、`cn_kin_siblings`、`cn_kin_ancestors`、`cn_kin_no_ancestors`、`cn_kin_more_siblings`、`cn_kin_father`、`cn_kin_mother`、`cn_kin_spouse`）。
- 样稿仍是 PIL 画的，本轮只对齐了「壳 + 家谱」两处；世系图与大、小宗两扇窗接 `UiWindow` 时会自动继承纸纹与双层金线，版式微调另计。
- 版式示意（按代码坐标 1:1 算出来的，不是游戏截图）在 `.workbuddy/shots/kinwindow-layout.png`。

## 附：文档状态（D49 追加）

- 无新增双语键（仍 130），无新增用例。
- 四张样稿重出（头像改方）：`.workbuddy/shots/mock2-lineage.png`、`mock2-kin.png`、`mock2-clan-tree.png`、`mock2-pages.png`。
- 游戏内已对齐样稿的部分：纸纹、双层金线、标题牌、卡片漆底/顶色条/金边/方头像。尚未对齐：左栏竖排层标签、底部图例脚注、工具区按钮的卷面样式。

## 附：文档状态（D50 追加）

- 双语键 130 -> 136（`cn_lineage_count`、`cn_lineage_legend_home/royal/major/minor/fold`），ch 繁体、cz 简体。
- 无新增推演用例；无新增账本用例。
- 样稿仍是 PIL 画的，但 `UiChrome.Frame()` 的像素规则与样稿边框同源（外框 2px、金线 inset 4、圆角 7、四角刻线）。