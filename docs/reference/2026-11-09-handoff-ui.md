# UI 工作交接（2026-11-09）

这是本次 UI 会话的交接快照；当前状态归 [HANDOVER](../HANDOVER.md)，工程纪律归 [AGENTS](../../AGENTS.md)，数值以源码为准。用户要求准备交接，让下个对话继续 UI；本次只做交接，不启动下一页实现。

## 接手简报

- 工作区：E:/Game/WorldBox.God.Simulator/Mods/ChineseName；分支 main，HEAD d58bbfb。本会话未提交、未暂存、未打包；已有暂存区属于会前 WIP，必须原样保留。
- 用户目标：秦汉取向，参考 [.workbuddy/demo](../../.workbuddy/demo/index-standalone.html)，优先复用原版组件；先验证字体，再稳定公共层，再以本纪作为第一张真实游戏基准页。前三步与本纪已完成，不要从头再装 Unity/做字体试验/重写规范。
- 已核对的完成卡：[字体 T-003](../../.workbuddy/tasks/T-20261109-003.md)、[规范与 Skill T-004](../../.workbuddy/tasks/T-20261109-004.md)、[公共层 T-005](../../.workbuddy/tasks/T-20261109-005.md)、[本纪 T-006](../../.workbuddy/tasks/T-20261109-006.md)；均已收口。交接卡：[T-007](../../.workbuddy/tasks/T-20261109-007.md)。
- 本纪 IDC：work-20261109t103025z-16d200bf / IDC-CHINESENAME-20261109-005，已 completed；交接 IDC：work-20261109t112012z-49de11b9 / IDC-CHINESENAME-20261109-007。下一页是新实施任务，不要重新打开已完成的本纪记录。
- 首先读 [UI 规范 v2](UI_DESIGN_SYSTEM.md)、[ui-design Skill](../../.claude/skills/ui-design/SKILL.md)、本纪任务与截图，再读目标页面整条调用链。

## 已完成与关键实现

| 范围 | 实际结果与入口 |
|---|---|
| 字体 | [UiFont](../../Code/UI/Kit/UiFont.cs) 随包正文 SourceHanSerifSC-Regular、标题 LXGWWenKai-Medium；显式 Body/Title，不按字号猜角色。用 AssetBundle.LoadFromFile 并持有 bundle；NML 流式加载提前关流的问题已证实并绕开。缺 bundle 回退 SimSun/KaiTi。许可证在随包资源内。 |
| 公共层 | [UiWindow](../../Code/UI/Kit/UiWindow.cs) 定尺构建前确定，框根缩放一次、逻辑 content 尺寸不重复缩放；画布变化整体适配，重开重建比例。返回仅关顶层、Close 幂等。[UiFontBinding](../../Code/UI/Kit/UiFontBinding.cs) 序列化角色保留克隆状态；[UiInfrastructurePatch](../../Code/Patches/UiInfrastructurePatch.cs) 对接原生导航/本地化并防重复注册。 |
| 本纪 | [ChronicleWindow](../../Code/UI/ChronicleWindow.cs) 阅读窗上限 800×880、页边距24；ReaderWidth、LayoutHead、PlaceParagraph、AddVolume 按真实字体和最终宽度测高。工具换行，正文完整换行，窄版纪年放正文上方；本朝/全史、展开/收起、标注、宗谱与导出调用链保留。 |
| 阅读令牌 | [UiPalette](../../Code/UI/Kit/UiPalette.cs) ReaderTitleSize=26、ReaderBodySize=18、ReaderDetailSize=16、ReaderNoteSize=14、ReaderLineSpacing=1.5。仅阅读页语义，不替换原生表格 10/9/8/7。 |
| 标点与点击 | Chronicle 的 KeepReaderPunctuation(Text pText) 按 TextGenerator 原始富文本索引纠正闭标点行首，测高前完成，保护代理对与终止；仅改展示换行，不改账本/导出。[UiDoubleClick](../../Code/UI/Kit/UiDoubleClick.cs) 实现 IPointerDownHandler 统一嵌套标题的 press/click 目标，仍让 ScrollRect 接拖动。 |

设计方向已定：标题文楷、正文宋体，原版外壳与操作习惯优先；阅读/表格/画布三版式分开，不加朱印，不以 HTML 的像素效果作为游戏已还原证据。不要把本纪的阅读字号直接灌进原版列表，也不要在国史迁移前泛化一个巨型公共阅读框架。

## 本纪的真实证据与边界

- [验证摘要](../../.workbuddy/shots/chronicle-verification.txt)、[横屏报告](../../.workbuddy/shots/chronicle-landscape-results.txt)、[竖屏报告](../../.workbuddy/shots/chronicle-portrait-results.txt)：各 1819 pass / 0 fail。生产 OpenHistory，原版 ClanWindow 所在 Canvas；真实 Unity 游戏进程，三朝十八任144条长事件的内存样本。
- 最终图：[横屏展开](../../.workbuddy/shots/chronicle-landscape-chronicle-current-expanded.png)、[竖屏展开](../../.workbuddy/shots/chronicle-portrait-chronicle-current-expanded.png)、[卷末](../../.workbuddy/shots/chronicle-landscape-chronicle-bottom-long-history.png)。另含收起、标注、全史、空态，两种物理窗口1280×900 / 720×1280各六张。
- 公共层与嵌套标题点击回归53/0；点击红例50/3、标点红例1812/1均留存于本纪卡。直接调用 click 回调不能证明标准按下/抬起归属，后续探针继续保留该边界。
- 未证明：人工鼠标/真实手机触屏，玩家存档活王入口，宗谱跨窗导航，磁盘导出，整页简繁切换，长期游玩性能。程序化回调/滚轮/拖动有覆盖，不能据此扩大声明。
- 本纪基准可供审美复核，不代表所有页面已经统一。其余业务页尚未按本轮基准迁移。

## 新鲜校验与复现

2026-11-09 19:21–19:22（+08:00）交接前重新执行全量校验，exit 0；[完整原始输出](../../.workbuddy/shots/ui-handoff-20261109-checks.txt)：build 0 error / 0 warning CS，继承1086/0，账本145用例/2302断言/0失败，资源451词库/42文件/604生成器OK，vanilla76处一致，架构0违例；命名15300样本0 error、239条既存 warning。这里没有声称所有工具零警告；早前编译曾出现 MSB3277 Immutable 6/8 引用冲突提示，编译脚本的警告计数只统计 C# warning。

在模组根运行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/run-checks.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File _tmp/run-chronicle-probe.ps1 -Width 1280 -Height 900 -Label chronicle-landscape
powershell -NoProfile -ExecutionPolicy Bypass -File _tmp/run-chronicle-probe.ps1 -Width 720 -Height 1280 -Label chronicle-portrait
powershell -NoProfile -ExecutionPolicy Bypass -File _tmp/run-ui-probe.ps1 -Label chronicle-click-green
```


探针方法见 [README](../../Tools/ui-probe/README.md)。[本纪模板](../../Tools/ui-probe/ChronicleBenchmarkProbe.cs.txt) 与 [基础设施模板](../../Tools/ui-probe/UiInfrastructureProbe.cs.txt) 必须保持 .cs.txt；只在游戏目录外的隔离副本启用，它们结束会 Application.Quit。运行入口在当前机器的 _tmp，若丢失按 README 重建，不要将探针装入生产模组。

隔离副本 E:/Game/_fontprobe_game，工作目录 E:/Game/_fontprobe_work；虽然安装目录分开，Unity persistentDataPath 仍与主游戏共用。保持 GenealogyArchive.Reset 后 Folder=null，不加载/保存玩家存档，不调用真实导出。用 ClanWindow.GetComponentInParent<Canvas>() 选择窗口 Canvas，不要取第一个 Canvas；曾有原版底栏压住探针窗的误差。只能结束自己启动的 PID，保留用户主游戏。NML 运行时编译，主游戏已有进程未因本轮源码编辑自动更新。

## 工作树归属与未关闭任务

- [现场快照](../../.workbuddy/shots/ui-handoff-20261109-worktree.txt) 保存暂存/未暂存清单。不能用 git diff HEAD 的全部变化当作本次 UI diff；AM/A 状态早已存在。本次交接仅编辑文档、任务记录与证据，不碰业务源码。
- 先前 UI 工作也叠在已有 WIP 上：[ChronicleWindow](../../Code/UI/ChronicleWindow.cs)、[UiPalette](../../Code/UI/Kit/UiPalette.cs)、公共层及多个页面不是整文件归本会话所有。使用 concurrent-edit，只做目标 hunk，禁止整文件恢复、覆盖或整树暂存。
- 勿顺手修改的旧 WIP：Code/Debug 的账本/报告/导出，Code/Lineage，规则补丁，Locales，ledger-sim/sim，宪法/DECISIONS，构建脚本及 mod.json。要改目标页仍先读现状与差异，不能顺带清理其业务实现。
- task.py list --status open 显示：20261109-001 implemented、002 captured；20261108 的002/003/004/005/006/008/009/010/011/017/018 implemented，007/012/013/014/015 captured。这些不是本次交接新增的 UI 待办，不要擅自关闭或认领；精确内容现查任务列表。
- 交接时没有未收集的相关后台作业，没有仍在写文件的子代理。本轮未启动游戏；旧的 UI 探针进程已退出。

## 下一页建议与接手第一步

用户指定“下个对话继续 UI”，还没有指定下一页。推荐顺序：国史阅读页 → 王国/氏族内表格与往昔之国目录 → 家谱/世系图/大宗小宗画布；这是建议，不是已批准的新实施范围。

1. 先只读接手并核对本纪两张最终展开图，向用户报告目标/范围/验收；明确下一页再建该页实施卡与 IDC。不要再次询问已批准的字体、秦汉方向或是否完成公共层。
2. 推荐先 [CountryHistoryWindow](../../Code/UI/CountryHistoryWindow.cs)：与本纪同属阅读版式，成本最小。只迁移页首、阅读宽度、分节、测高与滚动，保留既有六节国史数据、沿革/纪年语义、本纪跳转与各导出路径；不改报告/账本/文风，不先迁移目录。
3. 按 ui-design → project-verify → ingame-audit；最多两页，建议一次一页。涉及原版类型/私有成员/事件时序先 vanilla.py show，再确认真实调用面；继续使用源码数值单一来源及语义字体。

其他已知边界：[ClanTreeWindow](../../Code/UI/ClanTreeWindow.cs) 仍有独立 Esc/右键实现，未接公共返回栈；跨Canvas sortingLayer/overrideSorting复杂排序未覆盖；旋转保留旧逻辑布局，重开才重新计算宽度。不要为迁移国史顺手扩成全套画布返工。

## 可直接发给下一对话

> 继续中文名宗法制的 UI 工作。先按 session-handoff 接手，读 docs/HANDOVER.md 与 docs/reference/2026-11-09-handoff-ui.md，核对现有工作树和本纪最终横竖屏截图。字体、UI规范v2、公共层和本纪基准页已完成，不重做。请先给出下一页的目标、范围和验收；推荐国史阅读页。保留全部已有暂存/未暂存WIP，不提交、不打包，未指定的新页面不要先动手。
