---
name: ingame-audit
description: 实机验证与存档审计：watch-log 盯日志、NML 重启、save16 审计脚本、核对死亡/继承/氏族上限。
---
# 实机验证与存档审计

## 路径

- 日志：`C:\Users\lz\AppData\LocalLow\mkarpenko\WorldBox\Player.log`
- 日志目录：`...\WorldBox\logs`
- 存档：`...\WorldBox\saves\save16`
- 项目监听输出：`_tmp/watch-session.log`

## 启动监听

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/watch-log.ps1 -Tail 2000 -OutFile "E:/Game/WorldBox.God.Simulator/Mods/ChineseName/_tmp/watch-session.log"
```

后台跑，不要重复启动。重启游戏后日志会截断，脚本已处理。

## 改代码后必须重启游戏

NML 在启动时编译模组目录下**全部** `.cs`；只重载存档不会加载新 DLL。改完代码要退出游戏再启动。

## 先看日志

抓 `[CN_Lineage]` / `[CN_Chronicle]`：

- `事件源头钩子已挂接` 后面不应带失败数。
- `No parameter found at index` / `MethodAccessException` → Harmony 签名/访问级别问题。
- `死亡冻结未命中账本` / `死亡播报退回朴素句` → 死亡播报链路。
- `[CN_Lineage] 继承内核：...` → 本次继承决定。
- 编译失败会出现在日志开头（`error CS`）；游戏内不会弹。

## 存档审计

在模组根目录：

```bash
python Tools/scripts/audit-save.py save16 --out docs/audit/save16_audit.md --json docs/audit/save16_audit.json
python Tools/scripts/audit-anomalies.py save16 --out docs/audit/save16_anomalies.md
python Tools/scripts/audit-world.py save16 --out docs/audit/save16_world.md
```

三条分工：

- `audit-save.py`：继位是否合宗法（违宪/疑点/未匹配）；`--strict` 有硬性违宪时退出 1。
- `audit-anomalies.py`：女性继位、氏族超限、未改名改氏、国家种族变更、前后代无关系。
- `audit-world.py`：整张地图的种族/王国/氏族/姓氏/法度/分宗/引用完整性。

只读存档，不改游戏文件。

## 验收单

- `docs/CHECKLIST_INGAME.md` 按功能追加节；逐项勾。
- 静态校验不能证明 Harmony/UGUI/prefab/鼠标触控；没实机验的写「待实机」。
- 死亡/改朝/裂国这类低频事件，必要时用调试手段触发，并记录日志证据。

## 报告

- 测了什么（存档/年份/操作）。
- 日志关键行（原文）。
- 审计数字（继位数、女性继位、分宗、硬性违宪、疑点）。
- 通过/未通过/未测，剩余风险。
