---
name: project-verify
description: 本项目校验门：整树编译、succession-sim、ledger-sim、资源、命名质量、架构守门；区分自己的失败与并行会话的已知失败。
---
# 项目校验门

## 命令

在模组根目录执行：

| 目的 | 命令 | 通过标准 |
|---|---|---|
| 快速编译 | `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/verify-build.ps1` | 0 error / 0 warning |
| 全量 | `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/run-checks.ps1` | 所有步骤绿 |
| 账本 | `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-ledger.ps1` | 0 失败 |
| 资源 | `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/validate-assets.ps1` | OK |
| 架构 | `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/check-lineage-architecture.ps1 -ModRoot E:/Game/WorldBox.God.Simulator/Mods/ChineseName` | 0 违例 |
| 重复副本 | `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/check-mod-copies.ps1` | 通过 |

`run-checks` 的步骤与顺序以 `Tools/scripts/run-checks.ps1` 本体与 `docs/TOOLS.md` 的表为准（当前十二步，含 nml-compat、naming-sim、naming-runtime-sim、vanilla-contract、doc-budget），本 skill 不复制清单。

## 硬规则

1. **0 warning 也是失败**。警告是问题，不习惯性忽略。
2. 不许凭记忆说「全绿」；要么现在跑，要么引用上一次的完整输出与时间。
3. 并行会话的失败单独列，不算自己的；不要替对方改文件。
4. UI/Harmony/prefab 的静态通过不等于实机正确；UI 改动写「待实机」。
5. 全量跑绿前不打包、不写「完成」。
6. 写进 `docs/HANDOVER.md` 的数字以最近一次 `run-checks` 输出为准，不沿用旧数字。

## 常见失败定位

| 步骤 | 失败 | 先查 |
|---|---|---|
| build | 整树编译报错 | `Tools/` 下的 `.cs` 也会被 NML 编译；本地工具必须 `#if <宏>` 包住；是否与游戏类型重名 |
| nml-compat | 旧装载器重编出 CS 诊断 | 只用两版装载器都有的 API；`check-nml-compat.ps1 -NmlDll` 手跑核对 |
| succession-sim | 规则用例 | `Code/Utils/LineageRuleCore.cs` / `Code/Lineage/SuccessionKernel.cs`；先加/改用例再改代码 |
| ledger-sim | 账本用例 | `LedgerSim.csproj` 是否链接真实源码；`GameStubs.cs` 只替游戏边界，不复制被测逻辑 |
| assets | 词库/模板/双语键 | `Locales/ch.json`、`cz.json`、`name_generators/`、`word_libraries/` |
| name-quality | error（warning 不算） | 生成器规则 `Tools/name_quality_rules.json`；全量手动跑 `Tools/Test-NameQuality.ps1 -Strict` |
| architecture | 违例 | 新的账本读写入口要登记进 `check-lineage-architecture.ps1` |
| mod-copies | 重复 GUID | `Mods/` 下另一份 `mod.json`；worktree 是否放进 `Mods/` |

## 报告格式

- 命令 + 时间 + 结果（0/0、通过数/失败数）。
- 失败逐条：步骤、用例、错误、归属（我/对方/环境）。
- 未跑的项与原因。
