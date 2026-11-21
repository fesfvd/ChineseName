---
name: release-pack
description: 发布交付门：run-checks 全绿后打包的权限门与核对单；白名单与命令以 pack-release.ps1 为准。
---
# 分发打包

## 前置

- `run-checks.ps1` 全绿（0 error/0 warning；sim/ledger 0 失败；assets/name-quality/architecture 通过）。
- `mod.json` 的 `version` 是版本号唯一来源；需要时先改它。
- 分发说明（可选）准备好，`-NotesFile` 传入。

## 命令

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/pack-release.ps1 -WithChecks
```

白名单、输出目录与随包例外以 `pack-release.ps1` 头部 `$copyFiles`/`$copyDirs` 为准（脚本只改暂存副本，不动源目录）；本 skill 不复制清单，避免清单漂移。交付 zip 名由脚本的 `$DeliveryName` 决定：`<游戏版本>+<短名><模组版本>.zip`（如 `0.51+宗法制2.2.1.zip`），游戏版本号默认 `0.51`、短名默认 `宗法制`、模组版本号取 `mod.json`；不带英文名、不加括号。

## 硬规则

1. **输出绝不能放进 `Mods\`**（D46，机制见 AGENTS §三）；`-OutDir` 显式覆盖同样受脚本拒收。
2. 只打 `run-checks` 全绿后的代码。
3. 含中文的 `.ps1` 必须 UTF-8 带 BOM；命令用 Windows PowerShell 5.1，系统 ANSI 代码页为 936，无 BOM 会把脚本内中文按 GBK 解析成乱码。改脚本后核对首 3 字节为 `EF BB BF`；读无 BOM 的 `mod.json` 要显式 `-Encoding UTF8`。
4. 打包前删掉 `Tools/*/bin`、`obj`（`.gitignore` 已列，但打包脚本应拒收）。
5. 打包后核对 `files.sha256.json` 与 zip 内容；不要把开发目录的 WIP 带进去。
6. 发布本身是权限门：commit / push / 上传 workshop 必须由用户对该动作明确授权，skill 不自行推断。

## 报告

- 版本、输出目录、zip 路径、文件数/字节数。
- 是否跑了 `-WithChecks`，结果。
- 未包含的项与原因。
