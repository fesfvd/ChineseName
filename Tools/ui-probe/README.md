# UI 实机回归探针

`UiInfrastructureProbe.cs.txt` 是加载在隔离 WorldBox 副本中的临时探针，直接调用当前模组公共 UI 源码与真实 Unity/Harmony/原版组件。保持 `.cs.txt` 扩展名，避免生产 NML 自动编译执行；探针结束会调用 `Application.Quit()`。

## 运行

1. 在游戏 `Mods/` 目录之外准备独立可启动的 WorldBox 副本，包含 NML、当前模组代码、字体 bundle 和许可证。不要在原游戏模组目录内复制第二个 `mod.json`。
2. 仅在隔离副本，将模板复制为 `Mods/ChineseName/Code/Debug/UiInfrastructureProbe.cs`；移除或禁用该副本里其他自动退出的旧探针。每轮先同步本仓库最新 `Code/`。
3. 启动隔离 `worldbox.exe -screen-fullscreen 0 -screen-width 1280 -screen-height 900 -logFile <独立日志绝对路径>`。启动后约 15 秒自动执行，完成后退出。
4. 检查该副本模组根的 `ui-probe-results.txt` 末行，以及日志中的异常与进程退出码。没有 TOTAL 行表示探针未完成，不能按已有 PASS 行推断全过。

## 覆盖与边界

- 定尺/整屏窗：逻辑尺寸、单次等比缩放、画布尺寸变化后的适配。测试画布为 1280×720、720×1280、320×720、1920×1080 **画布单位**，不是物理设备分辨率切换。
- 语义字体：大号正文、小号标题、克隆保留角色、原生未绑定文本不改字体、真实 LocalizedText Start/updateText。
- 同帧清理、活动/置顶顺序、Close 幂等、真实 HotkeyLibrary 返回入口、重复初始化补丁数。
- 原生页签：Awake 后修改提示、重复配置、活动克隆提示缓存。
- 程序化 PointerEventData 拖动与边界；UTF-16 增补字符截断另由 ledger-sim 覆盖。
- 本纪标题嵌套命中区：按 UGUI 的 pointerDown → pointerPress/click 目标一致性规则路由，再检查延迟单击、双击抑制单击及拖动仍由父 ScrollRect 接管。这里不是直接调用子点击回调代替路由。

这里没有验证实际键鼠/触屏输入链、所有业务页视觉、多语言整页切换或复杂跨 Canvas 排序。已打开的整屏窗在旋转时保留逻辑布局，仅整体适配；重开才按新比例构建。`ClanTreeWindow` 的既有独立 Esc/右键路径尚未接入公共窗栈。

本轮基线、红例与最终报告见 `.workbuddy/shots/ui-infrastructure-*.txt`，当前状态见 `docs/HANDOVER.md`。

## 本纪基准页

`ChronicleBenchmarkProbe.cs.txt` 同样保持惰性扩展名，只在隔离副本启用。它以真实 `LineageLedger` 内存账本造三朝、十八任、每任八条长事件，调用生产 `ChronicleWindow.OpenHistory`，检查本朝/全史、展开/收起、标注、空态、长文测高、闭标点禁则、段落矩形、字体、滚轮/拖动位移和卷末末段可达。

- 使用原版 `ClanWindow` 所在 Canvas，避免随意选择一个 Canvas 造成原版工具栏压住窗口。
- 每幅截图等待帧尾；可分别以 1280×900 和 720×1280 启动游戏。`_tmp/run-chronicle-probe.ps1` 是当前机器的运行入口，会检查 TOTAL 并把结果与截图复制到 `.workbuddy/shots/`。路径固定为游戏目录外的隔离副本，超时只终止自己启动的进程。
- `GenealogyArchive.Reset` 后确认 `LineageLedger.Folder == null`，不读写真实存档，不调用导出。游戏副本仍共用 Unity persistentDataPath，所以不要在探针中加载或保存玩家世界。
- 字符生成校验比较同宽的 Truncate 与 Overflow 结果，富文本标签不当作可见字数；相邻矩形仅边界接触不算重叠；很长的展开卷只要求末段能到达视口。
- 控件回调和 UGUI 事件是程序化验证，不能宣称人工键鼠或手机触屏通过；活王选择入口、宗谱导航、整页简繁切换与磁盘导出仍需玩家世界验收。

本纪结果、截图与限制集中见 `.workbuddy/tasks/T-20261109-006.md`。
