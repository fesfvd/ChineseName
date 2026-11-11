---
name: release-pack
description: 分发打包：run-checks 全绿后按白名单打包，输出不得放进 Mods/，附 sha256 清单与版本号。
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

- 默认输出：`E:\Game\输出mod\中文名<版本>（宗法制）-workshop-<时间戳>\`
- 包含：干净模组目录 + zip + `files.sha256.json`（+ 发布说明）。
- 白名单：`mod.json`、`icon.png`、`default_config.json`、`LICENSE`、`Code/`、`Locales/`、`name_generators/`、`word_libraries/`；`Tools/`、`docs/`、`scripts/`、`_probe/`、`_tmp/`、`.git/` 不进包。
- 例外：`反馈收集器/Feedback.cmd` 与 `collect-feedback.ps1` 随包。

## 硬规则

1. **输出绝不能放进 `Mods\`**：NML 递归扫描每个 `mod.json`，同 GUID 只留一份，会静默加载另一份源码（D46）。
2. 只打 `run-checks` 全绿后的代码。
3. PS1 含中文必须 UTF-8 带 BOM；读无 BOM 的 `mod.json` 要 `-Encoding UTF8`。
4. 打包前删掉 `Tools/*/bin`、`obj`（`.gitignore` 已列，但打包脚本应拒收）。
5. 打包后核对 `files.sha256.json` 与 zip 内容；不要把开发目录的 WIP 带进去。

## 报告

- 版本、输出目录、zip 路径、文件数/字节数。
- 是否跑了 `-WithChecks`，结果。
- 未包含的项与原因。
