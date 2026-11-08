> **已归档（2026-11-08）**：历史资料，不据此实现。现行规则见 `docs/PATRIARCHAL_CONSTITUTION.md`，当前状态见 `docs/HANDOVER.md`，工程规矩见 `AGENTS.md`。

# 待办与状态

状态：`done` / `doing` / `next` / `idea`
每次会话结束更新本文件，别让下一个人从代码里猜进度。

整体状态与接手入口见 `docs/HANDOVER.md`。

## 最新实机反馈（2026-11-07）

- [done] **Q42/Q43 列表输入与滚动条**（D97，待实机）：行内 `TipButton` 的 `EventTrigger` 阻断滚轮/拖动 → 改用不自带 EventTrigger 的 `UiRowTip`；指示条 4px + `ScrollTrack/ScrollThumb/ScrollThumbHover` 三档 token + 20px 整轨命中，点/拖任意位置定位（几何在 `ScrollThumbMath`，推演 30 条）。验收：`CHECKLIST_INGAME.md` §21。
- [done] **Q48/Q49 家谱平移与亡者导航**（D98，待实机）：家谱改「固定卷首/页脚 + 裁剪 viewport + 可平移谱面」三层，新增 `KinPanInput`/`KinPanRelay`；焦点改账本 ID（死者可切、可看亲属），谱内定位与地图定位分开；新增 `ClanLineageWindow.OpenSnapshot`/`ClanLineageCanvas.ShowSnapshot` 与 `KinRelations.RootAncestor`；`KinFocus` 纯逻辑推演焦点钉。
- [done] **Q44/Q45/Q46 本纪入口/配色/叙述**（D99，待实机）：每卷 22×22「谱」按钮按 `toId` 开快照宗谱并定位；称谓拆「庙号+谥号+年号」与「姓名」两段分色 + 语义档位（`RowFaint` 新 token）；`ChronicleText.SuccessionNarrative` 只按证据叙述，`LedgerRow.narrative` 与 `detail` 分层，导出并列两节。
- [done] **Q47 死亡播报与正式称谓**（D100，待实机）：`Kingdom.logKingDead` 前缀冻结死亡年/享年/城/死因并定谥（`FreezeDeath`，幂等），`add` 后置把死者 `unit_id` 写到恰那一条消息；`ChronicleText.DeathSentence` + `StableSeed` 出稳定变体；`ReignTitling.Grant` 对已冻结的死亡不再覆盖；账本 DTO **v8**。
- [next] **四阶段实机验收**：`docs/CHECKLIST_INGAME.md` §21 逐项走；重点盯 EventSystem 冒泡、中键在卡片上的拖动、Harmony 死亡钩子顺序、读档后死亡句式不变。

## 已完成

- [done] **C1 父系定姓**：删除一岁 50/50，姓终身不变。
- [done] **C2 世系不断代**：父有族则子入族，出生即入，不受统治者身份限制。
- [done] **C3 族姓绑定**：氏族存族姓，入族即同姓；旧档按始祖→宗子→成员顺序补写一次。
- [done] **C4 收族**：立族时收始祖直系三代，受规模上限约束。
- [done] **C5 家族父系化**：新生儿进父方家族（母系文化进母方）。
- [done] **C6 宗子继承**：子→弟→侄→同代→族内，与王位共用排序器。
- [done] **C7 氏族规模**：24 / 48 / 96，无特质兜底 48；特质文案改为小宗/大宗/强宗。
- [done] **C8 王位继承宗法化**：接管 `getKingFromRoyalClan`，缓存历代国王血缘。
- [done] **C9 修 `royal_clan_id` 清零**：每次检查结束补 `trySetRoyalClan`。
- [done] **C10 工程基建**：编译校验、规则推演、资源校验、工程手册、决策记录。
- [done] **C11 按种族划分继承方向**：人类/矮人/兽人父系，精灵平权，母系种族女系（D12）。
- [done] **C12 别子立族**：成年无族且本宗满员的旁支自立一族；本宗有位则归宗，别支有位则入别支（D14）。
- [done] **C13 五服别族**：距始祖满五世的旁支在宗子更替时分出，以别子名为氏（D16）。
- [done] **C14 氏族世系页**：左侧新增页签，默认历代表，可切世系树（D17）。
- [done] **C15 王朝传承核查**：`setKing` 采集交接，加冕时拍五代谱系快照，随存档落盘；
  王国面板加一行入口，浮层列表 + 导出 txt（D18）。
  - 验收：杀国王/换侄子/换堂亲三种情况，关系词分别给出子、侄、堂兄，且标注断代。
  - 残留：只做了静态校验与 19 条推演用例，未实机验证。

## 继承内核重写（实现主线，验收见方案第 9 节）

- [done] **P0 规则封版**：宪法 v1.5（11.9 改朝 / 11.10 择贤 / 11.11 群雄逐鹿），D71–D73。
- [done] **P1 KinIndex / 证据层**：children 邻接、出生序、证据分级、epoch、上溯闭包，D75。
- [done] **P2 纯规则内核**：`SelectKing` / `SelectChief` / `TransitionPolity`，D76。
- [done] **P3 王位接管**：execute 整体接管 + 两工具适配器 + `setKing` 闸门 + `trySetRoyalClan` 受控 + `reigned_ids` + 群雄逐鹿一次门 + 改朝国号，D79。**待实机：`CHECKLIST_INGAME.md` §9。**
- [done] **P4 宗祧与分宗**（D80/D81，待实机）：候选池去 `Clan.units`；`Clan.getNextChief` 接入 `SuccessionKernel.SelectChief`；NoChief 摄理；事件脏集 + 每游戏年处理 + 每 20 年维护 + 每族每年最多 1 支；平权女性宗子修正。
- [done] **P5 账本与视图**（D82，待实机）：DTO v7 事件流（`LawfulAccession` / `DynastyFounded` / `DynastyEnded` / `DynasticSchism` / `SuccessionPending` / `RegencyRecorded` / `ChiefAccession` / `NoChief` / `BranchSplit`）、事务 id、幼主辅政、`reigned_ids` 账本重建、导出事件段。
- [done] **P6 UI 与性能**（D83，待实机）：`SuccessionPending` 提示、字号 10/8/7/6、家谱裁剪/拖动/焦点钉、本纪右列夹取、Pending 事件重试/每年兜底、N=2000 基准 0.043 ms。
- [done] **实机反馈轮次 D84–D87**（待实机复验）：本纪注文/年号、核查表去展开与按视口收宽、世系图左键平移/缩卡、失宗保留父宗名、宗祧下一辈同线恢复、家谱→世系图独立开窗、配偶开关、全图排行称谓、开关 ●/○ 选中态。清单见 `CHECKLIST_INGAME.md` §11–§14。

## 内测反馈（D91）

- [done] **F1 反馈闭环工具**：`Tools/scripts/collect-feedback.ps1` 随包以 `反馈收集器/` 分发；`triage-feedback.ps1` 解压后直接跑 `audit-save` / `audit-anomalies` / `audit-world`；可选深测见 `docs/BETA_TASKS.md`。
- [next] **F2 首轮内测**：群里只发一句「遇到问题双击反馈收集器，把 zip 拖群里」；不派作业、不要求填表。每周收口一次，可选深测不设 KPI。

## 下一步候选

- [done] **N0 精灵族属按法理**：平权种族的女王/女宗子，其子女入母族、承母姓（D13）。
  - 父系种族不适用：人类女王的孩子仍归夫族，王朝可能到此为止，这是有意为之。
  - 残留：精灵女王与另一位国王结婚、层级持平时仍随父族。
- [done] **N1 绝嗣兜底统一**：女系后代 → 女系孙辈 → 本国城主，替代原版裂国（D15）。
  - 验收：无嗣的 3 城王国，国王死后仍是一个王国，王位由血亲或城主接任。
  - 残留：`unbroken_chain` 仍然生效，但它现在只影响原版那条已经很少走到的分支。
- [done] **N2 女王子女归属**：定案为「子女归父族，王朝到她为止」（D13/D21）。
  - 子女归族由 `PatriarchyPatch` 按父系/母系判定，原版「随在位者」的顺序已被覆盖。
  - 开国之君一律为男性（`KingdomFoundingPatch`），「女性开国→换姓」从源头消除；女性仍可经继承临朝。
- [done] **N3 满员后的别子立族**：见 C12 / D14。满员氏族的新生旁支成年后自动归宗或另立别支。
- [idea] **N4 字辈**：按 `generation - 始祖代` 从字辈表取中间字。数据已具备。
- [done] **N5 五服别族**：距始祖满五世、非宗子直系的旁支，在宗子更替时分出，另立小宗（D16）。
- [idea] **N6 同姓不婚**：入口 `canFallInLoveWith`；需要先有可用的亲属/同姓判定口径。
- [idea] **N7 家族名跟随当代家长**：现在家族名固定为创建者（常是祖母一代）的姓。
- [done] **N8 独立画布**：二维拖动、滚轮/双指缩放和完整后代图已接入，待实机交互验收。
- [next] **N9 传承核查实机验证**：按 `HANDOVER.md` 第九节的「传承核查」清单逐条走一遍。
  重点盯三处静默失效：统计行反射、浮层 Canvas、读写档钩子。
- [idea] **N10 核查扩展到宗子**：现在只记王位。氏族的 `setChief` 可以走同一套账本，
  顺带把 U1（死亡族谱快照）一并解决——宗子加冕时拍谱系，和国王完全同构。
- [done] **N12 开国门槛改为宪法判定**：五条建国路径统一收口 `KingdomManager.makeNewCivKingdom`，开国资格由 `PatriarchalConstitution.DecideFounding` 判；女性**不再代立**（旧 `MALE_ONLY_FOUNDING` 已删）。实机验证项移到 `HANDOVER.md` 第九节。
  - 验收：女性城主自立时不会冒出一个男性开国者；有资格者正常立国并同时立族（D36）。
- [dropped] **N13 无代立者的退化**：已由 D36 取代——不再有「代立者」，女性本就不新立统，这条退化路径不存在了。若原版在下游自己造出女性国王，由补丁转发后的回退逻辑接管，不在氏族侧补人。
- [done] **N14 大宗即君统**：皇家氏族的宗子＝国君，国王一换宗子跟着换（D21）。
  - 验收：氏族页与王国页的「族长/国王」为同一人；废王后宗子立即跟随新王。
- [idea] **N15 建国即立族与开局第一文明**：`makeNewCivKingdom` postfix 只给已有城的开国者补族。
  验收：新建立的王国出生当帧 `royal_clan_id` 非 -1；开局第一文明仍由原版顺序立族。
- [done] **N16 君统与宗祧分立**：族长按宗祧法度（嫡→庶→承重孙→侄→下代），
  兄终弟及/堂亲入继/立女只属君统（D22）。推演用例 12 条。
  - **口径已改（D36）**：宗祧不再由 `LineageRuleCore.PickId` 判定，改走 `PatriarchalSystem.TrySelectClanChief` → `PatriarchalConstitution.SelectSuccessor(ClanHeadship)`；旧入口已标 `[Obsolete]`，只留历史推演。
- [idea] **N17 先同母弟**：君统的兄终弟及按《皇明祖训》应先同母弟，需要把前任之母 id 传入排序器。
- [next] **N18 死者档案用于继承**：人员谱系档案已完成，但承重孙适配器尚未利用它区分孙与侄孙；
  与 N10（宗子加冕拍谱系）同源，做了它两处一起解决。
- [next] **N19 传承页实机复验**：氏族「世系」按钮回归（PlaceTab 改量真实间距，与王国页签同法）；
  王国页签内容改为照抄原版内容元素的定位，不再压到窗框外；关系词带排行「第 2 子」。
- [idea] **N20 谥号与年号（缓做）**：用户明确不要急着做。做之前必须先定三件事：
  谥法判据（依据什么事实定美谥恶谥）、在位纪要的数据来源（城数/战争/人口逐年快照）、
  庙号与谥号的取舍（游戏是分封制诸侯，无庙号）。数据键 era/posthumous 已预留。
- [bug] **N21 精灵名字空中间段「··」**（save12 实机发现，11 例，全为精灵）：`奥斯瑞安··月雾`、`诺维尔··碧羽`、
  `加百列··银月` 等，中间那段父名拼成了空串。父亲中文名只有两段（如 `洛斯卡瑞安·碧羽`）或父亲已不在场时出现。
  父名段生成要加回退：取父名首段，或直接用两段式名字，不能让空段落到最终名字里。
- [bug] **N22 一岁入族绕过氏族上限**（save12 审计发现，18/398 氏族超限）：出生入族受 `isFull()` 约束
  （`Code/Patches/PatriarchyPatch.cs:108`），但一岁结算 `ActorAgeNamePatch.SettleFirstYear` 在
  `Code/Patches/ActorAgeNamePatch.cs:67` 直接 `setClan(line_parent.clan)`、不查上限，满一岁补入可越过上限；
  `docs/CLAN_SPEC.md:51` 写的是「收族与出生都受上限约束」，实现与规约相悖。
  最严重 `雪漫·提里安瑞安家族` 329/24（+305），两个王室氏族在列（秋叶家族 95/48、钢梁氏族 83/48）。
  修法：`setClan` 前补 `clan.isFull()` 判断（宗子子女按规约放行），再跑 `Tools/scripts/run-checks.ps1`
  与快进存档复验；观察分宗后是否回落到上限附近。
- [idea] **N11 规则偏差告警**：账本已经能判「断代」。可以在浮层里标出「本应按嫡长子继位、实际选了堂亲」这类
  偏离，做法是把 `LineageRuleCore` 的排序结果与实际问题对照。先要有实机数据。

## 王朝传承视图（规划见 KINGDOM_LINEAGE_PLAN.md）

- [done] **K1 线性链视图**：表格化，列＝序号／年份／国王／与前任关系／世／状态／名号／纪要。
  形态定死为一条向下的链，不做家族树——一国同时只有一个王。
- [done] **K2 世代与复辟**：王朝内第几世（同辈不变、改朝重置、缺快照记「?」）；同一人二次在位标「复辟」。
- [done] **K3 年号谥号地基**：`ReignRecord` 预留 `era` / `posthumous` / `posthumous_reason` /
  在位城数与人口；名号列**有值才显示**，全空时整列隐藏。
- [idea] **K4 年号生成**：加冕时从词库抽二字，同朝不重名。不做改元。
- [idea] **K5 谥号判定**：下一次继位时按在位得失定谥，**判据文字必须一起存**；恶谥可关。
- [idea] **K6 导出升级**：世系表 + 纪年表 + 谥号判据附录。

## 本轮总览

改动全貌见 `docs/LINEAGE_CHANGES.md`：分层清单、数据键、补丁挂接点、前后行为对照、开关、未做项与残留。

## 世系页待修（见 HANDOVER 第十节）

- [done] **U1 历史误连/死亡档案**：仅用真实父母边；账本保留死者身份与关系。死亡头像快照未做。
- [done] **U2 固定始祖根**：不再以临时在世成员作根；始祖资料缺失仅作 UI 占位。
- [next] **U3 表头与右列对齐**：待实机确认 prefab 列宽后继续调整。
- [done] **U4 数据行底色**：明确按数据序号调用原版 checkOddEvenColor，待实机复验。
- [done] **U5 整行点击**：列表姓名节点也绑定对应角色跳转。
- [done] **U6 可视区域头像池**：可见节点空间索引、头像复用与分批连线，不截断数据。
- [done] **U7 页签索引**：克隆页签跟随模板相邻插入，不再固定索引 2。
- [idea] **U8 版本兼容层**：prefab 路径、反射字段、挂接方法名集中一处，升级只改那里。
- [done] **U9 本地化**：列表与画布简繁体键补齐，资源校验检查 UI 引用。
- [done] **U10 双轴缩放与定位**：全图、回始祖、搜索/当前所选/历代行定位已接入，窄窗待实机。
- [done] **U11 焦点分代**：默认只画焦点上下两代（`ClanLineageScope`），上代+/下代+ 展开、返回弹栈、全图作导航；两千人族的「一坨色带」由此消失（D24）。待实机。
- [done] **U12 世系图大窗**：自绘浮层，背景九宫格复用原版云纹/工字纹，窄窗按画布收缩；单击换焦点、双击开人物面板（D24）。待实机。
- [next] **U13 大窗实机复验**：九宫格边缘是否随尺寸拉伸、遮罩是否挡住世界输入、Esc/关窗/切族是否收起、双击间隔是否顺手。
- [done] **U14 两个长列表页自带滚动**：传承核查与历代宗子都超出窗口且拖不动——外层滚动量取决于 content 高度，传承页根 `ignoreLayout`、氏族页 CSF 不被采纳，外层恒认为只有一屏。改为页内 `ScrollRect + RectMask2D`（`ClanScrollList`），高度跟随窗口视口，右侧 3px 指示条（D25）。待实机。
- [done] **U15 行排版与图标**：不再用原版 `KeyValueFieldStats`（右值列窄、文字压左列），改自绘定宽两列；宗子行拆两行（姓名 + 代际 / 年份与在位）；定位压成 16×16 图标键（D25）。待实机。
- [done] **U16 行图标改占槽对齐**：逐行图标按用户要求保留（开国 `iconKings`、断代/改朝 `iconWar`），但每行都留 17px 图标槽，无图标的行姓名也从同一 x 起排（D26，取代 U15 的「删逐行图标」）。待实机。
- [done] **U17 世系图改整屏窗口**：页签里那栏画布撤掉，只留「打开世系图」按钮；窗口改为画布级浮层（`宽-20` × `高-20`，无上限），工具区压到 92px 四行 + 18px 状态行，其余全给图；点「世系图」页签即弹窗，宗子行定位改为弹窗并居中该人（D26，取代 D24 的 1000×760）。待实机。
- [next] **U18 整屏窗口实机复验**：手机窄屏下 1600 宽是否被正确夹取、工具区四行按钮在 24px 行高下是否好点、九宫格云纹在 1600×1000 是否糊、遮罩关闭与 Esc、宗子行定位后焦点是否真的居中、打开人物面板时浮层是否先收起。

## 技术债

- **没有游戏内自动化测试**。`run-checks` 只能保证编译、规则自洽、资源完整；行为正确性必须按 `AGENTS.md` 第九节人工验证。
- **旧档迁移是隐式的**：读档时会按族姓改名，玩家会看到名字变化，没有提示。
- **规则与游戏对象耦合仍在**：`LineageRanker` 依赖 `Clan.units` 的脏缓存语义，`setClan` 后 `units.Count` 不立即更新，批量操作必须自己计数。
- **`Tools/*/bin`、`obj` 会留在模组目录**，打包分发给玩家前必须删掉。
- **绝嗣不做过继**：新王带着自己的族登基，原王朝的姓与宗祧随旧族一起消失。要做「过继改姓」得先解决皇族已灭时无处可继的问题。
- **世系页没有实机验证**：tab 注入、原版行 prefab、树布局都只过了编译。
- **sprite 名不能按字面猜**：0.51.2 的 `ui/Icons/iconCity` 画的是白底人物半身像，真小镇是 `ui/Icons/iconCitySelect`。要确认原版图标长什么样，解包 `worldbox_Data/resources.assets`（UnityPy）取 Sprite 最稳，别相信名字。
- **交付前要比对 DLL 与源码 mtime**：`worldbox_Data/StreamingAssets/mods/NML/CompiledMods/*.dll` 是上一次启动时编译的产物，源码改了不重启游戏就看不到效果（D29 的修复就这样被当成「没修好」）。
- **图标是否「对」只能靠眼**：`iconCity` 是人物像、`iconCitySelect` 才是城镇（D29）；而用户说的「红色定位图钉」确实存在，是 `ui/Icons/iconGPS`（D31）——名字正则扫 `pin/locat/center` 是**扫不到**它的，只能靠截屏取主色做调色板匹配。再遇到「图标不像」，先解包 resources.assets 出对照图让用户指，别猜名字。
- **UI Image 不能用 UnityPy 按类型读**：`type=="Image"` 的对象在 assets 里根本不存在（它是 MonoBehaviour 脚本，没有类型树），硬读会报 `Expected to read 136 bytes, but only read 32 bytes`。要查某个按钮用哪张图，得把组件原始字节按 4 字节对齐扫 PPtr（fileID==0 且 pathID 命中对象表）。
- **资源路径表在 `globalgamemanagers`，不在 assets**：`resources.assets` / `sharedassets*` 的 `env.container` 全是空的；11319 条 `path → PPtr` 全在那个 15.4MB 的 SerializedFile 的 ResourceManager 对象里（`m_Container`）。`special_button*` 这类只在 prefab 里引用的图不在 Resources，按路径加载不到。
- **装饰性符号要先查字体覆盖**：设计稿上的 ▸/▾（U+25B8/U+25BE）在中文字体里没有字形，`Text` 会渲染成豆腐块；`▶`(U+25B6) 也不在 GB2312。能放心用的几何符号是 `▲▼■□●○◆◇`（GB2312 与 Liberation Sans 双覆盖）。查法：`fontTools.ttLib.TTCollection` 读 `getBestCmap()` 看码位在不在。
- **跨任战事不分账**：战果与阵亡一律记在「战事结束时在位的君主」名下（D33）。一场跨两任的十年战争，前一位会显示「无战事」。要真分账得按年采样双方阵亡数，代价是每年一次遍历全部战争；目前判断不值得，等有人抱怨再算。
- **大文件禁止 read-全文 + write-全文 回写**：`read` 的返回有上限，2026-11-04 因此把 `Code/UI/ClanLineageCanvas.cs` 从 1157 行处截断，丢了 `SpatialIndex` 余下方法、`AxisComparer`、`ClanLineageInputBlocker`、`ClanLineageGeometry`、`ClanLineageNode` 约 250 行（git 无历史可回滚，靠 `ilspycmd` 反编译旧 DLL 才补回，见 D34 附录）。改大文件一律 `edit` 分块，回写前核对 `totalLines`。
- **新建 RectTransform 默认锚在父级中心**：`new GameObject(name, typeof(RectTransform))` 出来是 `anchorMin = anchorMax = (0.5,0.5)`、`pivot = (0.5,0.5)`，直接设 `anchoredPosition` 会以父级中心为原点算。绝对定位面板一律先 `AnchorTopLeft`（`Code/UI/Kit/UiKit.cs` 有现成方法），否则整块跑到中间——编译器不报，只能靠肉眼或读代码发现（D38 的页签差点栽在这）。
- **布局组 `childControl*=false` 时子物体保留默认 100×100**：`HorizontalLayoutGroup` 不接管尺寸时只按各自 `sizeDelta` 排位，忘了写尺寸的子物体就以 100×100 占位（D35 的两个页签被拉成大板就是这么来的）。要么显式设 `sizeDelta`，要么干脆别进布局组、自己绝对定位。
- **git 基线已在 2026-11-04 23:10 建立**：此前外层 wrapper 的 `.git` 只有 `HEAD → ref: refs/heads/main`，`logs/HEAD`、`packed-refs`、`refs/heads/main`、`COMMIT_EDITMSG` 全不存在，`git log --all` 为空（D34 的截断事故因此只能靠反编译旧 DLL 救）。现在 `904509a`（617 文件，排除 `bin/obj`）起步，`.gitignore` 挡掉约 48MB 构建产物，`core.autocrlf=false` + `* -text` 保证 git 不改写词库文本的行尾。**以后每轮改完记得提交**，否则下次改坏还是只能靠反编译。
- **展示文案要在显示侧归一化，不要改存档**：`ReignRecord.relation` 是落盘字符串，旧档里是「第 2 子」。改写入口救不了历史行、迁移存档又要牵动版本与回滚，所以 `LineageReport.Build` 统一过 `KinTermText.Normalize`（D32）。同类问题（称号、爵位）以后照这个位置做。
- **编年文本在发生时写死**：`ReignEvent.text` 存的是当时拼好的文言句子（对手名、伤亡数只有当时知道），以后改措辞只能写迁移，或让新旧两种句子共存；谥号判据同理，判据一改，旧档的旧谥就解释不通。
- **账本版本号在用例里写死**：三条旧用例是 `Equal(5, …"version"…)`，每次升版本必须同步，漏一处就红。
- **谥号派生靠前缀白名单**：派生双谥（前缀字 + 主评字）读得顺全靠四张手工前缀表，加一族字就得同时排一张前缀表；白名单外的组合能拼出来但读不通，所以 `Pick` 只用白名单（D42）。
- **庙号池用尽改为跨池借号**：直系、旁支各 62 个实有宗号、全朝 70（`docs/CHRONICLE_DATA.md`）；六十二位以上的直系会借到「太祖」一类祖号——不重号，但长朝里开国号会落到第六十几代身上。池子数字改动必须同步 CHRONICLE_DATA.md 与 D42（D47）。
- **谥号权重是手工调的**：`ReignScore` 的 91 个字 / 25 条双谥、八个维度权重没有回归语料，只靠 12 条场景用例兜住「武功→武、辟地→襄、守成→平、暴君→厉」这类大方向。改权重前先跑 `Tools/ledger-sim`，改完再跑一次全量；如果新增场景与现有断言冲突，先确认是断言过严还是权重偏了，不要直接改断言迎合输出。
- **双谥门槛是史实判断，不是拟合参数**：`ReignScore.Gate` 里每条双谥的准入条件（如「光武须继统 ≤0.2」「昭襄须疆域 ≥0.4 且战功 ≥0.3」）是照那位君主的实际功业写的，不是拿场景用例反推的系数。加一条双谥要同时说清「凭什么给他这个号」，否则宁可不开。
- **源码文件一律用 UTF-8 写**：本轮曾用 PowerShell/python 混写 `Code/Debug/ReignScore.cs`，中文被写成 GBK，C# 按 UTF-8 读成乱码，编译能过但运行期打出来的全是乱码字（`谥号` 变成 `��`）。新增/改写 .cs 一律走 `tools.write`；怀疑编码坏了，用 python 按 `utf-8` 解码看有没有 `U+FFFD`，或直接看字节里有没有 `0x80` 以上的孤立字节。
- **国号只有 4458 个，同号必然重出**：word_libraries 全部国名派生下来只有 4458 个国号（661002 样本），史书亦然（两个「秦」隔着几百年）。同号不额外去重，区分靠「国号 + 氏」（D43）。
- **音译名截两字会生硬**：法洛斯迪尔 → 法洛、米斯兰迪尔 → 米斯。两字上限是史书口径，代价是长音译名被硬切，不另做音译规则（D43）。
- **称谓与层标签是两件事**：称谓属于某个人（父/母/祖父），层标签属于整排（上 N 代）。一排里既有父辈又有叔伯，写「父」就是错的；反过来卡片上只写「上 1 代」又丢了信息。改任一处前先分清是哪一层（D44）。
- **整屏壳不许再各写一遍**：`UiWindow` 之后新增整屏窗口一律走它；`ClanTreeWindow` 还是旧壳，属已知并存，换的时候连卡片几何一起验（D44）。


## 人工验证记录

| 日期 | 版本 | 验证内容 | 结果 |
|---|---|---|---|
| 2026-11-03 | 2.0 + 宗法改造 | 仅完成静态校验 | 未进游戏 |

## 始祖谱系重构验收（2026-11-04）

- [done] **G1 完整 DAG 与布局**：四槽双亲去重、跨族/死亡后代、损坏环保护、稳定分层排序，700 层深链与宽支测试。
- [done] **G2 账本回归**：Tools/ledger-sim 链接真实源码；16 用例、253 断言通过，已接全量入口。
- [done] **G3 历史页接入**：删除旧主干与固定截断；原版历代表独立，姓名可点、行有定位按钮。
- [next] **G4 游戏验收**：新旧档、死亡重载、跨族/双亲、手势/滚动冲突、窄窗、关窗重开与切族。
- [next] **G5 后续交互**：死者头像快照、支路折叠、普通原版成员行的独立定位按钮。

## 启动崩溃修复（2026-11-04）

- [done] **E1 工具源码隔离**：`Tools/ledger-sim/` 的 `GameStubs.cs` / `OwnedSandbox.cs` / `Program.cs` 在全局命名空间声明了 `Actor`、`Clan`、`World`、`ModClass`、`KinUtils` 等与游戏同名类型，被 NML 的整树编译带进游戏，压过 `Assembly-CSharp-Publicized.dll`，`Code/` 全线报「不存在该成员」。三个文件已整体包进 `#if LEDGER_SIM … #endif`，`LedgerSim.csproj` 定义该宏。
- [done] **E2 校验盲区**：`Tools/build/ModBuildCheck.csproj` 原只编 `Code/**`，所以本地全绿、进游戏编译失败。已改为按 NML 口径整树编译（`**\*.cs`，排除 `bin/obj`），并用探针文件验证 `Tools/` 下的错误确实会被抓到。
- [next] **E3 实机确认**：重启游戏，确认 `Player.log` 不再出现 `[NML]: Failed to compile mod 一米_中文名`，并确认模组正常加载。
- 备注：`Mods/全文文明种族版中文名v2.0（风格切换版）手机可用`（「全文」错字目录）只会让 NML 打一行 `No mod.json file` 警告，不影响本模组加载。

- [done] **U18 借鉴 FamilyTree：节点生卒年 + 代际标签**：节点 64×88 三行（姓名 / 生–卒 / 身份），账本未知年写「?」而不是 `int.MinValue`；每层最左侧标「上 2 代 / 焦点 / 下 1 代」，固定字号不随缩放变小（D27）。待实机。
- [done] **U19 同代过载的「…」折叠**（原议题是「代际换列」，用户改要折叠）：`ClanLineageCollapse` 按层裁剪，每层额度 14 × (1 + 已展开批次)，标记「…+N」，点一下多放一批；标题栏写「已折叠 N 人」（D28）。待实机。
- [done] **U21 定位键图标 + 工具区错位**：定位键改用真小镇 `ui/Icons/iconCitySelect`（原 `iconCity` 是人物像）；世系图右上角「搜索 / 关闭」重叠的根因是 `ClanLineageWindow` 挪了视口而不是画布根（工具区整体上移 32px、左移 8px），已改为 `Place(_canvas.Host, …)`（D29）。待实机。
- [done] **U22 传承核查页两行行 + 世系图中键拖动**：行高 17 → 30，姓名/关系一行、年表占第二行，「在位 N 年」不再被裁；列头带金色底线、行间分隔线、页脚窄行拉开层级；`IsPanButton` 让中键（或触屏单指）平移、单击只认左键；组件改挂画布根，`transform == Host`（D30）。待实机。
- [done] **U23 定位键换成真·红色图钉 `iconGPS`**：用户指认「城市的那个红色小定位按钮」= `ui/Icons/iconGPS`（红圆头 + 收尖 + 白底座，28×28）。定位键不再 Instantiate `SimpleButton.Prefab`，改为 22×22 深色方钮（`0.16,0.17,0.14,0.92`）+ 24px 图钉（外溢 1px 边距，钉自带留白看不见）；按钮底色必须深，红钉压在红按钮上会糊成一片（D31）。待实机。
- [done] **U24 定位键融进面板 + 关系改汉字排行 + 名号列留位**：定位键底板全透明（`background.color = (1,1,1,0)`，热区仍按矩形判定），`targetGraphic` 指向图钉，悬停只染图标；`KinTermText` 把「第 2 子」写成「次子」（写入端与显示端都过一遍，旧档在显示侧归一化）；`KingTitles` 把单字谥补成「宣王」，`KingdomLineageTab` 在 `summary.hasTitles` 时多出右对齐的「名号」列（`TitleWidthMax=64`），谥法落地后自动出现（D32）。待实机。
- [done] **U25 每任可折叠「在位纪略」**：传承核查页行尾加 ▲/▼（`ChevronWidth=14`，整行可点；▸/▾ 在中文字体里是缺字形，见技术债），展开显示疆域（城 `start → end`）、人口、战事（胜/败/和/进行中）、战损（我方/敌方/比）。数据侧新增 `ReignRecord` 的 `statsKnown/endCities/endPopulation/warWon/warLost/warPeace/deadOurs/deadTheirs`，`KingdomWarPatch` 挂 `wonWar/lostWar/madePeace` 采集，旧档显示「无可考」而不是 0；导出主表后追加「在位纪略（供定谥参考）」（D33）。谥号本体（国名 + 词库 + 判据）仍未做。待实机。
- [done] **U26 谱系连线按房分组 + 三级台阶 + 按父级分色**：连线不再全层共用一条横线（旧实现横线 y 一律取「父底到孩子顶」正中，堂亲看着接在同一根总线上），改为按父级归组、横线只跨本组、按父级 x 序错开三级台阶；`LayerGap` 108 → 158 拉开层距；`BranchColor`（溯远祖）换成 `GroupColor(pParentId)`，同父母同色、堂亲各色；层标签加 `Outline` 衬底防压卡片（D34）。待实机。
- [done] **U27 页签被拉成大板、字与金线全不见**：`cn_switch_row` 挂着 `HorizontalLayoutGroup` 且不接管尺寸，两个页签保留默认 `sizeDelta(100,100)`，在屏上成了两块 234×99px 的空板，字与金线缩在板内左上被压住（D35）。改为页签不进布局组、`PlaceSwitch` 绝对定位（66×22，间隔 6），字用 `AnchoredText` 铺满整块再居中，`ApplySwitchLook`/`Refresh` 每次补挂字体。待实机。
- [done] **U28 宗法宪法整合（Task 8/9/10）**：氏族立族门禁改调 `PatriarchalSystem.EvaluateClanFounding`，收族改走 `GenealogyArchive.LegalDescendants(founder, descent, 3)`（只收合法单线三代），宗祧改 `TrySelectClanChief`（皇家宗主=国王、普通族出示始祖证明、无合格者交回原版），分宗改 `TrySplitBranches`（世数用 `GenealogyProof.DownDepth`、迁全部合法后代、受族上限约束）。补丁层去掉全部 `LineageRules.` 直读（改门面属性）；`LineageRanker.Pick` 删除，只留 `ToSuccessionCandidate`；`LineageRuleCore` 四个旧入口标 `[Obsolete]`。新增 `check-lineage-architecture.ps1` 六项守门并挂进 `run-checks`（D36）。待实机。
- [done] **U29 UI 设计规范（v1.0）**：新增 `docs/UI_DESIGN_SYSTEM.md`——五条原则（同源/五层/可读/可点/克制）、色板 token（与 `ClanPanelUi` 常量一一对应）、字号 T1–T4 与行高档位、间距栅格、组件库表（含代码位置与状态）、素材三条取用路径（`SpriteTextureLoader` 路径 / prefab-only 克隆或导出 / 仅装饰自绘）、已核实图标语义表、窗口与浮层层级、文案排版、十条禁则、十四条验收清单、五页迁移顺序（本纪 → 传承核查 → 历代宗子 → 世系图 → 人物面板）。
- [done] **U30 性能预算与优化计划（v1.0）**：新增 `docs/superpowers/plans/2026-11-05-performance-budget.md`——目标 60fps / 额外开销每帧 < 1.5ms、每岁 < 5ms；三条自建测量通道（`PerfProbe` 计时、UI 帧采样、存档打点）；七项预算表；十三处热点定位到行（H1–H13，含 `ActorAgeNamePatch`/`ClanFoundingPatch` 双 `UpdateAge` postfix、`CountMembers` 全扫、每次 `new GenealogyRepository`、账本 2.2MB）；P0–P7 任务（先埋点、再缓存、合并年度钩子、氏族成员索引、UI 池化、账本拆分、3000 节点压测、守门）。
- [done] **U31 P0 性能埋点 + C21 的原版否决**：新增 `Code/Diagnostics/PerfProbe.cs`（struct 作用域计时；关闭时零分配零日志；`[CN_PERF]` 只打汇总行）与 `LineageRules.PERF_LOG` 开关（必须 static readonly，const 会触发 CS0162）。埋 7 处：AgeHook / ClanFounding / KingSelect / LeaderSelect / Extinction / Prove+LineageDescendants / LedgerLoad+LedgerSave。`KingdomSuccessionPatch` 给 `SuccessionTool.getKingFromRoyalClan` 加 postfix `veto_female_king`：原版不看性别，选出的人与法度不符即置 null，交回城主摄政或裂国（C21）；新增 `PatriarchalSystem.ResolveKingdomGender` 供补丁只读法度。待实机。
- [done] **U32 大宗小宗页改用氏族原生色 + 图钉改开氏族页**：卡片底借原版统计行 prefab（`ui/KeyValueFieldStats` 根 Image 的九宫格 sprite），底色按 `World.world.clans.get(id).getColor()` 的 `getColorMain()` 与深棕 `(0.07,0.06,0.05)` 做 `Color.Lerp`（焦点 0.18 / 普通 0.32），文字用 `getColorText()`；图钉从「开宗子人物页」改成「开该卡片所属氏族的原版氏族页」（`OpenClanPage` → `SelectedMetas.selected_clan` + `ScrollWindow.showWindow("clan")`），且每张卡都显示图钉。标题 15 号金色、view 底色 alpha 0.28、祖先连线金 / 后代连线灰（D37）。待实机。
- [done] **U33 UI 组件库第一包（W1-1）**：令牌收进 `Code/UI/Kit/UiPalette.cs`（色板 12 项，含 `TabIdle` 未选中页签 / `Hint` 引子 / `Seal` 朱印；字号 T1–T4、四档行高、间距与控件尺寸、三套 ColorBlock），原语收进 `Code/UI/Kit/UiKit.cs`（Hairline / Plate / Label / AnchoredText / Column / Clear / AnchorTopLeft / TopLeft / Years），页签收进 `Code/UI/Kit/UiTabs.cs`（静态助手而非有状态组件——氏族页按名字找回按钮，引用必须留在页面字段）。`ClanPanelUi` 退为门面保留旧签名转发，`ClanHistoryTab` 三个页签改走 UiTabs（D38）。纯重构、视觉零变化。待实机看一眼页签位置。
- [done] **U34 账本 v5：年号、庙号、谥号与编年（W2 数据层）**：`ReignRecord` 增 `temple` 与 `events`，账本 v4 → v5；新增 `ReignEvent`（year/kind/text，文本发生时写定）与 `ReignTitling`（年号定序枚举且同国唯一、庙号按世系与入继方式、谥号按疆域战事人口在位长短分档并把判据与谥号同存）；`Grant` 在即位时给新君年号庙号、给上一任定谥；战事收场记「伐X，克之」「与X战，败绩」「与X和，罢兵」并附双方战损；导出新增「本纪（编年）」段。5 条新用例（账本 25 用例 / 372 断言）。**数据先于样式**，本纪窗口（W3）等数据落定再做（D39）。待实机。
- [done] **U35 谥号公式化 + 52 字字库**：新增 `Code/Debug/ReignScore.cs`，把定谥从 if 分支改成「八项事功（疆/民/战/损/和/德/久/灾）→ 功德分 → 三档 → 先定族再族内挑字」；功德 `50 + 20·疆 + 14·民 + 16·战 + 6·损 + 6·德 + 4·久 + 3·和 − 12·灾`，三条否决（天灾过半 / 继统极不正 / 在位≤2 年且功德<60）直接下谥；字库上 35 / 中 7 / 下 10，每字带谥法解原文与八维权重；`Explain` 把八项与功德分写进判据，与谥号同存。年号池扩到 576、旁支庙号扩到 15 个。谥号用例重写为 17 条断言（账本 25 用例 / 377 断言）（D40）。待实机。
- [done] **U36 诸侯王称「王」+ 双谥 + 有典字库（W2 收尾）**：`ReignTitling.Regnal` 收尾由「皇帝」改「王」（本作无政体设定，机制里君主都是 king）；改元按用户裁决不做。字库从 52 字扩到 **91** 字，全部改从《逸周书·谥法解》取释义，删掉查无出处的「敏/哲/素/惑/昏」；新增 `PosthumousPair` **25** 条双谥，整条带史实出处（赵武灵王、秦昭襄王、汉武帝、汉光武帝……），判据里写出处；`Gate` 给每条双谥绑准入条件，避免「光武」这类权重全面的号盖住所有武功之主；下谥一律单字（D41）。
- [done] **U37 庙号一朝不重 + 谥号派生双谥（W2 二次收尾）**：庙号改「本朝第一个空位」——四张按偏好排序的字池（开国/中兴/第二代/直系 48/旁支 48），`Temple(record, usedTemples)` 按继统选池再 `FirstFree` 取未用者，补旧任庙号也走同一张 used 表，480 年内一朝不重（旧做法按世代奇偶轮转，八世王朝必出四个世宗）。谥号从「有典双谥 25 条」扩到三层：单谥 93 + 有典 25 + **派生**（前缀字 + 主评字，`CombinationCount` = 1165）。派生不是乱拆，前缀按族给白名单（武功 29 / 文治 18 / 文治避「武文」12 / 守成 26；中谥只允许「孝」，下谥不派生）。灾异字（湣愍哀悼隐冲声绍殇怀）加准入门槛，中谥档追加温和退路（安定静简夷靓），派生三遍扫描（主评字未用 → 按已用次数轮转 → 才放开灾异字）。族判定改 `HasWordFamily` 直查字库。新增 `NameDump`（`--dump-names`）调参工具：48 位君主实测 **47 个不同谥号、重号 0**。账本 **27 用例 / 550 断言**（D42）。待实机。
- [done] **U38 国号：开国取都城、改朝取族姓，截到两字（W2 续）**：新增 Code/Debug/RealmName.cs——Derive(改朝, 都城, 国名, 族姓) 四级回退（开国取都城 → 同朝沿用 → 改朝取族姓 → 「新」），剥政权通名（都护府/王朝/帝国/王国/公国/汗国/联邦/自治领/伯爵领/亲王国/国/朝）后截两字（史书国号上限），开头「大」仅超两字时去掉，两字里还剩通名单字再取首字（擎国邦 → 擎），族姓超两字取首字；ReignRecord.realm 落盘，账本 v5 → v6；导出抬头加「国号：」，本纪按国号变化分段。新增 --dump-realms（word_libraries 661002 样本 → 4458 个国号，三字以上 0）；用例 29/589（RealmNameFromNames + RealmNameFollowsDynasty）。见 D43。
- [done] **U39 UI 第二轮 T1/T2/T3/T9**：整屏壳收进 `UiWindow`（遮罩/九宫格/标题牌/关闭/Esc），世系图先接；节点卡行距 26/43/56、姓名 bestfit 5–9 不换行；称谓按父母分（`KinshipRules.AncestorName/DescendantName` + `RelationTerm` 上溯下探，非直系写「旁支」）、层标签改中性「上 N 代/本世/下 N 代」（`LineageTerms.LayerSpan`）；宗法四档语义色 `ClanTierColor` 替换 `clan.getColor()` 随机色。样稿朱印全去。推演 720 / 账本 29 用例 589 断言（D44）。待实机。
- [done] **U40 UI 第二轮 T4–T8 + 收尾**：世系图「只看此支」（`BranchFilter` = 后代 ∪ 到始祖父链，先 Filter 再 Collapse）、横向连线改区间贪心分轨（`LaneAllocator`，间距 6，废掉 `i%3` 三档）、「兄弟姐妹」开关（`SiblingSet` + 藕荷描边 + 庶出标「庶」）；本纪独立整屏 `ChronicleWindow`（只读 `LineageReport.Build`、卷首统计、四键、逐年编年、正卷/附卷、不画印）；人物家谱 `KinWindow` 真树（上三代/本世同胞/子女三列，点卡跳整屏世系图）+ `KinRelations` 数据层 + 入口挂原版 `UnitGenealogyElement.showContent`。推演 746 → 784，双语 101 → 121 键（D45）。待实机。
- [done] **U41 重复 mod 副本导致加载旧 DLL**：并行 worktree 落在 `Mods/wb-chronicle` 且带同 GUID 的 `mod.json`，NML 只加载一份、恰好是 worktree 那份，于是 UI 改动「毫无变化」。处置：数据层 `--no-ff` 合并、worktree 的 `mod.json` 改名 `.disabled`、新增 `Tools/scripts/check-mod-copies.ps1` 并挂为 `run-checks.ps1` 第一步、推源码 mtime 逼重编。见 D46。
- [done] **U42 编年数据分支验收 + 编年落盘合并窗口**：验收 `feat/chronicle-data`（20 files +2836/−11、禁改路径 0 命中、账本 version 仍 6；worktree 内 ledger-sim 55/1425、架构 0 违例），确认 `FlushChronicle` 门面可接受、`ReignScore` 不读编年。发现每条播报整本重写账本（最大 7496KB / 17464 节点）→ `CHRONICLE_FLUSH_INTERVAL_MS = 1500` 合并窗口 + `_chroniclePending`，`Flush()` 落盘并清 pending，内部钩子 `ChronicleFlushPending`/`ResetChronicleFlushClock`；新用例后账本 56 用例 / 1434 断言。清掉 worktree 副本；D42 庙号口径同步为「池尽跨池借实有庙号」。见 D47。
- [done] **U43 家谱与浮层壳按样稿重做**：`UiKit.TextAt`（y 向下）/`VLine`；`UiWindow` 加纸纹（64x64 噪点平铺）与双层金线；`KinWindow` 重排为「左 34 世次栏 + 80x36 三行卡 + 夫妻横线 + 父子折线」，窗高按行数算（旧版固定 564 空一片）；入口从页签条移到窗口右下角并改名「展开家谱」。双语 130 键（D48）。待实机。
- [done] **U44 节点卡卷面化**：漆底不透、顶 3 单位身份色条、四边 1px 发丝线、头像 30 单位方牌 + 1px 框；不再用 `Outline` 当边框。演示稿圆头像改方并重出四图（D49）。待实机。
- [done] **U45 框面程序化**：UiChrome 自绘九宫格（圆角、金线、四角刻线）替掉原版九宫格；世系图补竖排层栏、图例、世代计数；双语 136 键（D50）。待实机。
- 技术债：每张节点卡多 6 个 Image，一屏 40 卡时对象偏多；若后续卡顿，改成一张自绘网格或合批。
- 技术债：`UiKit.AnchoredText` 的正 y 朝上，新页面一律改用 `TextAt`；老页面的负号暂时别动，等 W4 换调用点时一并清。
- 技术债：家谱的同胞上限 2、子女上限 3 是坐标算出来的硬限（卡 80 + 世次栏 34）；要更多得做卡片池与分页。
- 技术债：家谱窗口的同胞只画 2 个、子女只画 6 个（3 列 × 2 行），再多就只剩「另有 N 人」——要翻页得先做卡片池，别直接堆 GameObject。
- 技术债：家谱入口依赖 `actor.asset.inspect_genealogy`；没有家谱页的种族点不到这扇窗，以后要么补入口，要么在 `UnitWindow` 上另挂。
- [paused] **U20 人物面板入口**：仿 `FamilyTree/Patch/PatchUnitWindow.cs`，在 `UnitWindow` 上克隆 `iconFavorite` 那类小按钮。用户 2026-11-04 明确「暂时不做，暂且按下不表」，不排期。

- 程序化贴图 Sprite.Create 的 pixelsPerUnit 必须给 1；UGUI 默认按 100 换算会把 24px 边框缩成 0.24 单位（编译器不报，只是框看不见）。
- [done] **U46 版式基准 1180×880（D52）**：新增 `UiDesign`（Scale/Px/FontSize/Fit），整屏浮层按 1.341 收边居中；标题牌宽与字号随比例。剩余：内饰死数字（工具栏 92、卡 80×104、行高）改 `Px`。
- [done] **U47 本纪表头拆年号 / 谥号两列（D54）**：`EraWidth/PosthumousWidth = 42f`，行序 年号 → 谥号 → 人名 → 关系；`LedgerRow.posthumous` 新增，旧档单列回退。待实机。
- [done] **U48 谥号长度分层与王号带国号（D56）**：`IsPremium`（上谥 + merit≥84）才双谥，中下谥一律单字；`Regnal` 补国号。账本 56 用例 / 1438 断言。待实机。原记：现在 `KingTitles` 是「一级谥 × 一级谥」双池死拼，故清一色两字、且不带国号。目标：国号二字简称 + 谥号（1–3 字按功业分层）+ 王（楚武王 / 秦惠文王 / 魏安釐王），同朝不重复；连带改推演 784 条里的命名用例。
- [done] **U49 本纪字号与行距（D55）**：姓名 11、其余 9，行高 38、列头/页脚 26、纪略 18。待实机。
- [done] **U50 传承核查世次列（D55）**：`GenerationWidth=30f` 常驻图标之后，`ChronicleText.Volume` 写「一世」，未见记录写「?」。待实机。
- [x] **U51 家谱改族谱同款并覆盖原版入口**：`KinWindow` 已改用 `ClanLineageNode` 卡片（80×104）、左栏竖排世次、`UiWindow.OpenCardDesign` 设计单位定尺；原版家谱页由 `KinWindow.TakeOver` 接管（D57）。
- [x] **U52 宗子表排除女性**：`SUCCESSION_SPEC.md` 第三节补「摄理与宗子分开记」；女性由原版回退选出时只写 `DataS.acting_chiefs`（不碰 `last_chief_*` 与宗子流水），历代表排除并重排序号，摄理不触发五服别族（D58）；推演 4 条（`Tools/ledger-sim/ActingChiefCases.cs`）。
- [x] **U53 原版事件接管排查（D94）**：补丁本身已挂接（`[CN_Chronicle] 播报接管已挂接`），但显示开关 `CHRONICLE_TAKEOVER=false`；数据层另有 `kingdom.data.kingID` 只在存档时同步的缺陷——新王即位到下次保存之间的事件全被 `CurrentRecord` 丢弃。save16 实测 73 条王崩/被弑只入账 11 条、`kingdom_new` 0/10。已在 U73 修复。
- [done] **U73 D94 事件扩充与本纪改版**：当前王改认运行时 `kingdom.king`，死亡/国体/空位三条例外走命名 API；即位瞬间公族播报有界挂起队列；补源头钩子（灾异/宣战/总体战/结盟/散盟/城陷/营建/年度人口饥疫）；补 `ReignTitling` 即位来路、宗室宗子/分宗、空位事件；本纪加固定表头「卷次/君主/先君关系/在位」、先君关系列、年号纪年事件行；导出同步。事件准入按每国每年每 kind 上限。**未实机**：需重启游戏看 `[CN_Chronicle] 事件源头钩子已挂接` 与 §3 清单。
- [done] **U74 D95 文言播报改模组设置**：`LineageRules.CHRONICLE_TAKEOVER` 改 `public static bool = true`；`default_config.json` 新增「编年与史官 → 历史播报：文言」（`chronicle.takeover`）；`NameModeSettings.Initialize` 读配置、`SetChronicleTakeover(bool)` 运行时切换；简繁各补 2 键。**未实机**：设置项位置/文案、切换即时生效、旧行不改写。
- [done] **U75 D96 模组更名与署名**：`mod.json` 名称改「中文名宗法制」，署名分层「Inmny（一米，原作）；凸( →_→ )凸（宗法扩展），太一，康康（维护）」，简介写明基于原作二次开发；GUID 仍 `一米_中文名`，配置/存档/下游依赖不动。**未实机**：模组列表新名、作者行、旧配置读取。
- [撤回] **U54 历代宗子 / 传承核查整屏化（D59，2026-11-06 由 D61 撤回）**：两页从原版 268 宽右栏搬到 720×840 设计单位整屏窗（`ClanChiefsWindow`、`KingdomLedgerWindow`、`UiSeal` 朱印），页签一点即开；数据仍走 `past_chiefs`−`acting_chiefs` 与 `LineageReport`，新增 17 个本地化键。待实机。
- [x] **U55 传承核查 / 历代宗子退回原版栏内（D61）**：删 `ClanChiefsWindow`、`KingdomLedgerWindow`、`Kit/UiSeal`，页签回调不再开整屏窗（世系图整屏窗保留）；`KingdomLineageTab` 列序改「图标 + 姓名 / 名号(58) / 与前任关系(84)」，`name_x = IconSlot + 2 = 24`，名号依次取谥号→庙号→年号，`RegnalColor` 三档（金 / (0.88,0.80,0.58) / muted），`RowIcon` 四级（开国 / 复辟 / 断代 / 空槽）；删 10 个整屏窗专用本地化键，双语各 145。待实机。
- [x] **U56 君统不立女：宗祧锚点与城主性别门（D62）**：新增 `Code/Lineage/DynasticAnchor.cs`（`Id/Father/Mother/Partner/Generation` 与 `Choose(provisional, lastKing, lastDynastic)`）和 `DataS.last_dynastic_king/father/mother/partner/generation` 五键；`PatriarchalSystem.ChooseAnchor/ReadAnchor` 让临时法统改从朝代锚点取血亲（摄政者不再当锚），`SeedPrevious` 增锚点分支，`TryPickSeniorClanMember` 补 `SexMatchesLaw`；`KingdomSuccessionPatch.on_set_king` 只在非 Provisional 且合于法度时更新宗祧锚点；`ExtinctionFinder.PreferLawfulSex` 让城主层先取合法度性别，为空则原样回退。推演 795 通过。待实机。

- [x] **U57 摄理单列一段 + 宪法 1.2 承认城主软门（D63）**：`Code/UI/ClanHistoryTab.cs` 的 `RenderList` 不再 `continue` 掉摄理者，改「宗子照常编号 → 插一行『以下为摄理 · 不列宗子』→ 摄理行无号、姓名压暗、前缀『摄理 · 』」；空态条件改 `shown == 0 && acting_shown == 0`；`AddChiefRow` 加 `bool pActing` 参数。`Locales/ch.json`、`Locales/cz.json` 各加 `cn_clan_history_acting`、`cn_clan_history_acting_note` 两键（各 147 键）。`docs/PATRIARCHAL_CONSTITUTION.md` 升到 1.2：11.7.4.1 的「城主层不设性别门」改为法向 11.8 的软门（用户 2026-11-06 拍板保留，不按 11.7.4.1 撤销）。
- [x] **U58 五服别族零分宗（D64）**：`LineageRuleCore.GenerationRank`（0 基→1 基）+ `PatriarchalSystem.BuildSplitRequest` 换算世次；`ClanBranchSplitPatch` 删 `getChief() != pActor` 早退守卫；`TrySplitBranchAt` 增 `out string pReason`，零分宗时 `ReportNoSplit` 按族只报一次日志。宪法补 8.5.10–8.5.12。推演 795→**800**。
- [x] **U59 家谱窗焦点/关闭/拖动（D65）**：`KinWindow.Close(bool pRemember)` 区分「用户关」与「为进世系图而关」；`Update` 换人即 `Rebind`；新增 `Code/UI/Kit/UiDrag.cs` 并把标题牌挂成把手（四扇浮层通用）；卡片点击改 `FocusOn`。
- [x] **U60 称谓三件套与核查单行版式（D66）**：`LedgerRow.temple` 新增，`Honorific`/`Style`/`StyleShort` 三属性拼「庙号+谥号（王）+（年号）+姓名」；`KingdomLineageTab` 改单行 26 高、列序「图标│序号│帝系│在位│承继│▲」、在位列只写年数；表头换「帝系 / 在位 / 承继」（新增键 `cn_ledger_header_reign`，删 `cn_ledger_header_regnal`）；`KingdomWindowLedgerPatch.AddEraRow` 在「传承纪略」后插「年号」行（`LineageReport.CurrentEra`，缺失写「—」）；世系图卡片性别改汉字「男／女」（`cn_sex_male/cn_sex_female`），`RelationTerm` 祖先方向修正（子代不再被标成父/母）；双语各 **149** 键。待实机（Q26 的「—」文案待用户确认）。
- [x] **U61 本纪改定尺卷轴（D67）**：`Code/UI/ChronicleWindow.cs` 重写——`UiWindow.OpenCardDesign` 定尺 **960×880**（取自 `.workbuddy/demo/index.html`），不再铺满画布；卷次行改用 `LedgerRow.Style`（庙号+谥号（王）+（年号）+　姓名），姓名回位、三件套同现；新增 `DetailLines(row)` 把 `detail` 按 `\n` 拆成多条 16 高注文（共祖/前任一线/继任一线各一行），行高按条数累加，修掉注文压编年行的老 bug；编年一年一行 20 高（左 44 宽纪年 + 右记事），谥法注独立行；字号 11/9/8/7 分层。待实机。
- [x] **U62 斑马纹、悬停、图例分行（D68）**：`UiPalette.Row` 0.16→0.28 并新增 `RowAlt = 0.12`（Q27：浅档不能透明）；新增 `Code/UI/Kit/UiHover.cs`（`IPointerEnter/Exit` 把 `Image.color` 向淡金插值 0.75），挂核查页可点行与历代宗子行；`KingdomWindowLedgerPatch.MatchStripes` 按第三、四行重涂插入的两行；`ClanLineageCanvas.LegendHeight = 16` 计入 `TotalHeight`，图例搬出视口独立一行、状态行再下移，左内边距 6 让开四角刻线（Q32）。待实机。
- [x] **U63 家谱缩卡与相对称谓、世系图层栏归位（D69）**：`KinWindow.NodeScale = 0.85f`（卡 68×88.4）、`RowStride 118`、`Measure()` 上限 900→860（必须 ≤880，否则溢屏，Q10）；`AncestorSpouse(delta)` 补母/祖母/曾祖母、本人配偶写「配偶」（Q18）；`SiblingSet.Term(entry, order)` + `KinTermText.SiblingOrdinal`（同性别各自数、本人占号 → 庶长姊、二弟，Q15）；`ClanLineageCanvas.LayerGutter = 26f`、标签锚层最左卡左外缘 −4、字号随 zoom 8..13（Q19/Q30）。待实机。
- [x] **U64 P5 收口与实机核对清单（无代码改动）**：Q2 定性为与 Q3 同源（该族 12 任里 11 位是女性摄理，D58 在 `RenderList` 里整段 `continue` 掉、只剩首任；D63 已改摄理单列，根因由 D62 修）；新增 `docs/CHECKLIST_INGAME.md`（重启 → 王国面板 → 核查 → 本纪 → 家谱 → 世系图 → 氏族，逐窗勾选，附 `[CN_Lineage]` 日志检索行）；`docs/ISSUES_2026-11-06.md` 索引表 16 行状态与会话结论同步，32 项全部有归属。

- [x] **U65 单行文本按列宽降级（D70）**：新增 `Code/UI/Kit/UiTextFit.cs`（`Estimate`/`Fit`/`Truncate`，CJK 1 字宽、ASCII 0.55，不用 `Text.preferredWidth`）；核查页帝系走 `Fit(StyleText, StyleShort, style_width, BodySize)`、承继列与页脚概况右值同改、三处 `Overflow`→`Wrap`；历代宗子姓名列同改（摄理行前面的「摄理 · 」也算进宽度）；摄理提示语改图例口径（`cn_clan_history_acting_note`「「摄理」＝摄政 · 不占宗子序号」，简繁各一）。新增 `Tools/ledger-sim/TextFitCases.cs` 四条用例并链进 LedgerSim。待实机。

- [x] **U66 宪法 v1.3 封版（D71）**：国除改为改朝（本国男性领主继统 + 改国号）、嫡庶定谳（首位正式伴侣，三条同时满足）、幼主优先、王位与宗祧分离、全国无男才女性摄政、分宗改事件驱动；5.4.3 / 7.7.3 / 9.4.4 三条「可以灭亡」作废，新增 `## 11.9`。`AGENTS.md` 不变量 5/9 与 `SUCCESSION_SPEC.md` 候选池同步。
- [x] **U68 宪法 v1.4：无血亲举国择贤（D72）**：11.9.1(5) 改为「血亲 → 男性领主改朝 → 举国择贤（四维）改朝 → `SuccessionPending`」，女性摄政不再作王位兜底；新增 11.10（`score = 30×战争 + 30×管理 + 25×外交 + 15×智略`，平票 总和→年龄小→id 小）；平权法度女性可为太祖；`AGENTS.md` 三处同步。待实现（P2 的 L8 档）。
- [x] **U69 宪法 v1.5：改朝前的群雄逐鹿（D73）**：血亲为空且 ≥2 城、非首都至少 1 城有活城主、非读档时先掷 `LineageRules.SCHISM_CHANCE`（0.25）；命中则非首都诸城按原版起义自立，旧国余首都下一 tick 走改朝。新增宪法 `## 11.11`（11.11.1–11.11.9），`AGENTS.md` 宗法链路与不变量 5/9 同步。规则已封版，实现落 P2/P3。
- [x] **U70 文档分层与归档（D74）**：`HANDOVER.md` 117 KB → 18.9 KB（只留现状 + D50–D74 索引 + 规则摘要 + 43 键 + 校验 + 缺陷 + 接手顺序 + 检查表）；历史日志移到 `docs/archive/HANDOVER_LOG_2026-11.md`；8 份一次性文档 `git mv` 进 `docs/archive/` 并加「已归档」横幅；补 `docs/DECISIONS.md` 的 D61、D73、D74；新增 `docs/README.md` 作索引。
- [ ] **U67 继承内核实现（P1–P6）**：KinIndex 与证据层 → 纯规则 Kernel → 王位接管 → 宗祧与分宗 → Ledger/ViewModel → UI/性能。最高风险是 P3 接管 `KingdomBehCheckKing.execute`（无王分支），可先留总开关。

- [x] **U71 P1 KinIndex 与证据层（D75）**：新增 `Code/Lineage/KinIndex.cs`（纯 C#）——children 邻接（父系只 `father`、母系只 `mother`、平权并集）、出生序 1 基、证据四级（`Conflicted` / `Unknown` / `Confirmed` / `Estimated`）、`parent_epoch` / `alive_epoch`、上溯闭包（FIFO 64）；`KinGraph` 加 `Revision`（`Set` 比 `SameNode`，同内容重写不推版本），`KinIndex.For` 按版本缓存、`GenealogyArchive.Repository` 不再每次 new；`GenealogyRepository` 重写为走索引 + `Normalize` 逐段校验路径。新增 `Tools/sim/KinIndexSim.cs` 41 条断言，推演 800 → 841；架构白名单加入 `KinIndex.cs`。规则与接管点未动，回滚只需把 `Repository` 改回 `new`。待实机。
- [x] **U72 P2 纯规则内核（D76）**：新增 `Code/Lineage/SuccessionKernelTypes.cs`（请求/候选/决策 DTO，含 `PathConsort`/`PathBirthOrder` 与 `NextPolity`）与 `Code/Lineage/SuccessionKernel.cs`（684 行纯函数）——`SelectKing`（王位 1–7 档严格映射、嫡庶与房秩沿路径逐层比、幼主只作平票键、`reigned_ids` 一生一次、血亲为空后群雄逐鹿→领主→择贤→Pending 四步不可换）、`SelectChief`（只纵向、不认兄终弟及、女性只 Acting/Vacant）、`TransitionPolity`（不追认太祖）、`SexAllowed`、`SageScore`。24 组推演用例，推演 841→**880**；架构白名单与 `SuccessionSim.csproj` 已接线。**未接 Harmony、生产行为不变**。待 P3 接管。

最新全量（2026-11-08，D79–D101 检查点提交前复跑）：build 0 error / 0 warning（整树口径）；推演 **1038 通过 / 0 失败**；账本 **84 用例 / 1666 断言 / 0 失败**；资源 **451 词库** / 42 文件 / 604 生成器；架构 0 违例；双语 ch、cz 各 **168** 键；内核基准 2000 候选 **0.043 ms/次**。P0–P6、D84–D88 反馈修正、外部审查 D89 与传承核查重排 D90、长列表滚动 D92、历代宗子与大宗小宗 D93、事件扩充与本纪改版 D94、文言播报模组设置 D95、更名与署名 D96、Q42–Q49 四阶段（D97–D100）与本纪卷面收束 D101 全部落地，**统一待实机验收**；按 `CHECKLIST_INGAME.md` §1–§21 走（重启才重编 DLL）。
