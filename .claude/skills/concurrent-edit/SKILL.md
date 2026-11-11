---
name: concurrent-edit
description: 并发会话安全编辑：识别别的会话的未提交改动，只暂存自己的 hunk，避免把对方 WIP 一起提交；worktree 不得放进 Mods/。
---
# 并发会话安全编辑

## 何时用

- `git status` 里在你开始前就有 `M` / `??`。
- 用户说「另一个对话正在做 X」。
- 要改共享文件：`Code/Debug/LineageLedger.cs`、`Code/Debug/LineageReport.cs`、`docs/HANDOVER.md`、`AGENTS.md`、`docs/DECISIONS.md`、`Tools/ledger-sim/Program.cs`。

## 开工前

1. 快照：

   ```bash
   git status --short
   git diff --name-only
   git diff --stat
   ```

2. 把「会前已修改/未跟踪」的文件列为 **foreign WIP**，写进接手简报。foreign 文件默认不碰。
3. 如果必须碰 foreign 文件：先读最新内容，用 `Edit` 精确替换；禁止用旧快照 `Write` 整个文件。
4. 优先新增独立文件（如 `DynastyEpochCases.cs`、`*-plan.md`），把冲突面降到零。

## 只暂存自己的 hunk

本环境不支持交互式 `git add -p`。用 hash-object 暂存整份「只含自己改动」的 blob：

```bash
# 1) 取 HEAD 版本做底
git show HEAD:path/to/file > _tmp/base.cs

# 2) 在 _tmp/base.cs 上只应用自己的 hunk，存成 _tmp/ours.cs
#    保持原换行（本仓库多为 CRLF）；用二进制写入，别让文本模式改行尾

# 3) 写入对象并替换索引
blob=$(git hash-object -w _tmp/ours.cs)
git update-index --cacheinfo 100644,$blob,path/to/file

# 4) 只检查这一份
git diff --cached -- path/to/file
git diff --cached --stat
```

确认 `git diff --cached` 里没有对方的行，再 `git commit`。提交后：

```bash
git diff -- path/to/file   # 应仍能看到对方尚未提交的 WIP
git status --short
```

**禁止**：`git add -A`、`git add <shared-file>`、`git commit -a`。

## Worktree / 副本

- 并行 worktree 绝不能放在游戏 `Mods/` 下：NML 递归扫描每个 `mod.json`，同 GUID 只留一份，会静默加载另一份源码（D46）。
- 放游戏目录之外；或把 worktree 的 `mod.json` 改名 `mod.json.disabled`。
- 打包/改动前后跑 `Tools/scripts/check-mod-copies.ps1`。

## 文件归属协议

- 开工前说清「我准备改这几个文件」；用户可据此暂停另一个会话。
- 一个文件同一时间只由一方写；对方在写就等，或换文件。
- 合并对方 WIP 时，先看 `git diff`，不要按文件名猜内容。
- 提交信息里不要声称包含对方的改动；需要时在正文写「另含 <会话> 的 WIP」并征得用户同意。

## 报告

- 我暂存了什么（文件、hunk）。
- 对方 WIP 仍在哪些文件里。
- 是否跑过 `check-mod-copies.ps1`。
