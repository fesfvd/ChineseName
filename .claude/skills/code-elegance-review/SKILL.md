---
name: code-elegance-review
description: 质量小队主笔：按 AGENTS §六 审 diff 的优雅与正确性——单一事实源、效率、职责、无补丁式修复、调用方/旧档/测试/文档完整；优先报会导致真实故障的问题。
---
# 代码优雅纪律审查

## 先读

- `AGENTS.md` 开头「代码原则」9 条、§五 不变量、§七 Harmony、§八 已知陷阱。
- 本次 diff 涉及文件的完整函数与调用链；需要时读 `docs/DECISIONS.md` 相关 D 项。
- 项目纯逻辑边界：`Code/Utils/LineageRuleCore.cs`、`Code/Lineage/SuccessionKernel.cs`；账本边界：`Code/Debug/LineageLedger.cs`。

## 审查顺序（先正确，后优雅）

1. **单一事实源**：数据键只在 `DataS`；规则只在 `LineageRuleCore`/`SuccessionKernel`；颜色/字号只在 `UiPalette`；规则条文只在宪法。
2. **根因层**：是不是在症状处加特判、空值兜底、`if (特殊ID)`、`先这样`？必须修在数据模型/调用顺序/缓存语义/挂接点/时序。
3. **效率**：热路径（每帧、每岁、每候选、每节点）有没有 LINQ、闭包、字符串拼接、重复遍历？能查表不遍历，能一次遍历不两次。
4. **优雅**：一个函数只做一件事；纯逻辑不依赖游戏对象；命名说人话；没有「临时/特殊/先这样」分支；重复三次再抽层，不为一次调用造抽象。
5. **完整改动**：调用方、旧档迁移、UI 文案、推演/账本用例、`check-lineage-architecture.ps1`、文档是否一次对齐？有没有半截兼容层？
6. **幂等/可重入**：`Initialize()`、Harmony、冻结/落账/写快照重复执行结果是否不变？
7. **旧档契约**：DataS 键只增不改语义；版本升级有迁移；缺字段用哨兵；禁止在旧键上叠新语义；不重写旧 JSON。
8. **删代码**：被取代的入口、不可达分支、过期注释/文档是否删掉？
9. **文档归属**：规则→宪法；现状→HANDOVER；理由→DECISIONS；工程规矩→AGENTS；操作步骤→skill。有没有同一件事写两处？
10. **注释/文档一致性**：实现改了，它复述的注释、决策、AGENTS/HANDOVER/TOOLS 措辞是否同批改？过期注释、改名后正文没改、脚本改了文档没改，都算缺陷，不能当 nit 放过（实例：S6 分发路径、N1 哨兵注释 vs `-1L`、N2 过期「群雄逐鹿」、N5 步名 vs `doc-hygiene`）。

## 项目专属陷阱

- `Tools/` 下的 `.cs` 会被 NML 整树编译；本地工具必须 `#if <宏>` 包住，且不能声明同名游戏类型。
- Harmony 签名：`__instance` 是目标实例，`__0/__1` 是位置参数；`No parameter found at index` 是参数绑定错。
- `created_time` 不是年龄；`List.Sort` 不稳定；氏族成员列表是脏缓存；`royal_clan_id` 会被清零。
- 窗口页签注入用 `ClanWindow.showStatsRows`，不要 patch 基类；一个物体只能有一个 LayoutGroup。
- 长列表行根挂 `EventTrigger`/`TipButton` 会吞滚轮与拖动，用 `UiRowTip`。
- worktree 不得放进 `Mods/`；同 GUID 只留一份（D46）。
- 账本/回归用例：纯逻辑进 `Tools/sim`，持久化/生命周期进 `Tools/ledger-sim`；替身不复制被测逻辑。

## 输出格式

先给结论，再给逐条 findings；只报能落到文件/行的东西。

```markdown
## 结论
blocker: N  should-fix: N  nit: N

## Findings
[B1] path/file.cs:123 — 一句话说清缺陷
失败场景：什么输入/状态 → 什么错误结果
修法：修在哪一层、怎么改、要补哪个用例

## 承接
S1 → 任务卡 T-... / 记录 work-...（暂不修 → 理由）
```

- 严重度：`blocker`（会崩/会错/违宪/数据损坏）、`should-fix`（维护债/性能/重复真相）、`nit`（命名/可读性）。
- 每条必须带具体失败场景；没有失败场景的“风格偏好”不报。
- 不确定的标 `PLAUSIBLE`，并写“需要什么证据才能确认”。
- 不要为了凑数报问题；没有问题就写“未发现 blocker/should-fix”。
- 每条 finding 必须有承接：任务卡、IDC 记录，或「暂不修」+ 理由。只写「等用户点名」而不给承接清单，视为报告未完成。

## 纪律

- 只审 diff 与直接调用链，不顺手重写整个文件。
- 不凭猜测报错；先读代码/调用方/测试。
- 用户要求修时：按 `concurrent-edit` 只改自己的文件/hunk；修完跑 `project-verify`，再复报。
- 静态通过不等于实机正确；UI/Harmony 改动要提醒「待实机」。
