---
name: rule-change
description: 规则改动：先改宪法，再改纯逻辑/内核/挂接/UI；DECISIONS 记理由，HANDOVER 记状态。禁止先写代码再补规则。
---
# 规则改动流程

## 判定

玩家能观察到的行为规则（继承顺序、性别法度、绝嗣、改朝、群雄逐鹿、名号、氏族上限、纪年）→ 规则改动。
纯显示/性能/重构，不改判定 → 实现改动，不碰宪法。

## 顺序

1. 读宪法相关条文 + 最近 D 项，确认现状。
2. 规则改动：先写宪法修订（版本号 + 修订表 + 条文），用户确认后再动代码。
3. `docs/DECISIONS.md` 新增 D 项：选项、取舍、理由；DECISIONS 不是规则源。
4. 纯逻辑：`Code/Utils/LineageRuleCore.cs` / `Code/Lineage/SuccessionKernel.cs` + `Tools/sim` 用例。
5. 内核/状态机：`SuccessionKernel`、`PolityStateMachine`、`DynasticAnchor`。
6. 挂接：`Code/Lineage/SuccessionEffects.cs`、`Code/Patches/*`；Harmony 签名按 `__instance` + `__0/__1`。
7. UI/文案/本地化。
8. `docs/HANDOVER.md` 当前状态/下一步；`docs/CHECKLIST_INGAME.md` 加实机项。
9. 全量 `project-verify`；实机前写「待实机」。

## 文档纪律

- 宪法只写规则，不写进度/状态/实现细节。
- HANDOVER 只写现状/未决/下一步，不重复规则。
- AGENTS 只写工程规矩与陷阱，不写规则。
- DECISIONS 只写理由，不写规则正文。
- 同一件事只写一处，其余用链接/引用。

## 旧档

- 数据键只增不改语义；版本升级配显式迁移；缺字段按哨兵；禁止在旧键上叠新语义。
- 规则变更不能回写旧档历史；旧档是既成事实。

## 提交

- 信息格式：`D## 宪法 vX：<一句话>` 或 `D## <规则>：<一句话>`。
- 一次规则改动一次提交，代码/测试/文档同批。
