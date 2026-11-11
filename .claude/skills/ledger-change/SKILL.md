---
name: ledger-change
description: 账本/继承/本纪数据层改动：先加 ledger-sim 用例，链接真实源码，不复制逻辑；处理 DTO 版本、旧档哨兵、架构守门。
---
# 账本改动流程

## 范围

`Code/Debug/LineageLedger.cs`、`ReignTitling.cs`、`ReignScore.cs`、`ChronicleExport.cs`、`LineageReport.cs`、`Tools/ledger-sim/`。
命名、纯规则、UI 改动不走这里。

## TDD 顺序

1. 读 `LedgerFileDto` 的 `version` 与注释、相关 API、现有 `*Cases.cs`。
2. 在 `Tools/ledger-sim/<Topic>Cases.cs` 写失败用例；在 `Program.cs` 的 `WithChronicleCases` 或基表注册。
3. `LedgerSim.csproj` 只链接**真实源码**；游戏对象替身放 `GameStubs.cs`，只补边界，不复制逻辑。
4. 跑 `scripts/verify-ledger.ps1`，确认失败信息是用例期望的。
5. 最小实现。
6. 再跑，0 失败；新增/修改 DTO 字段时补旧版本 fixture。
7. 更新 `docs/reference/CHRONICLE_DATA.md`（数据口径）与 `docs/HANDOVER.md`（状态/数字）。
8. 新读写入口登记进 `Tools/scripts/check-lineage-architecture.ps1`。

## 数据契约

- **旧档是契约**：只增字段不改语义；缺字段用默认值/哨兵；禁止在旧键上叠新语义。
- DTO 升版本只在确实加字段时；旧 fixture 必须能读入、按默认值工作、保存后升级。
- 不重写旧 JSON；迁移只做「读取兼容 + 下次保存写新版本」。
- `Reset/Load/Save/Flush/BeginWorldChange/FinishWorldChange` 的生产调用只允许账本自身与 `GenealogyArchive`；新入口必须过架构守门。
- `MAX_RECORDS` / `MAX_LEDGER_EVENTS` 会裁最早记录；新增顶层实体不要跟着裁，加用例证明。
- ID 计数器要落盘并在 `Load` 时取最大值恢复，避免重开档重号。

## 用例设计

- 一行为一用例；时间/随机种子固定；不依赖真实游戏状态。
- 至少覆盖：往返、幂等、旧档缺字段、换世界隔离、裁剪后新实体仍在。
- 纯规则（`LineageRuleCore`/`SuccessionKernel`）进 `Tools/sim`；账本持久化/生命周期进 `Tools/ledger-sim`。不要把两者混在一个工程。

## 提交

- 信息格式：`D## 账本：<一句话>`；正文可写用例数/断言数。
- 提交前跑 `project-verify` 或至少 `scripts/verify-ledger.ps1`。
- 并发会话改同一文件时，按 `concurrent-edit` 只暂存自己的 hunk。
