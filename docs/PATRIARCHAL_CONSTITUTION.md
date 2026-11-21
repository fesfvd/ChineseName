# 宗法宪法（索引）

> **地位**：本模组宗法制度的唯一规范来源（Single Source of Truth）。宪法本体 = 本索引 + `docs/constitution/` 下十二章，效力相同；索引只负责路由与阅读约定，条文只写在分章。
> **版本**：1.44（2026-11-20）。版本史、每次修订改了什么、改在哪一节，见第十一章 §11.6 变更记录。
> **生效**：2026-11-04。
> **解释**：本宪法只规定规则。实现状态与偏差统一在 `docs/HANDOVER.md`；发生歧义时以条文为准，不以代码或旧文档为准。
> **取代**：`docs/archive/SUCCESSION_SPEC.md`、`docs/archive/CLAN_SPEC.md` 等旧规格。
> **分则**：《特质与门第条例》（`docs/PATRIARCHAL_TRAITS.md`），§2.10 指向。

## 怎么读

按章读：动哪块读哪章，不必通读。条文编号跨章连续（2.4.1、11.6 都指同一份宪法），代码注释、提交信息与测试名只引编号。整部宪法约五万五千字，全量通读只在整体校准时做。

## 阅读约定

- **必须 / 禁止**：无条件约束，代码与测试都必须遵守。
- **应当**：默认遵守；偏离必须在代码注释和测试名里写明理由。
- **可以**：允许的实现空间，不构成礼制要求。
- **✅ 已实现**：已有契约与推演覆盖。
- **🟡 部分实现**：契约存在，但语义或接线不完整。
- **⬜ 未实现**：只有条文，等待计划中的任务。
- **⚠️ 已知偏差**：当前代码与条文不一致，必须按第十章的偏差表修正。
- 条文编号（C1、R1……）用于代码注释、提交信息和测试名。改规则必须引用条文编号。

## 分章

| 章 | 文件 | 讲什么 |
|---|---|---|
| 一 | [01-effects-and-terms.md](constitution/01-effects-and-terms.md) | 效力、唯一规范源、修订程序、术语、条文状态 |
| 二 | [02-general.md](constitution/02-general.md) | 总则：三个概念、根本原则、两套法度、文化接管、太守、性别比、兵役、特质与门第 |
| 三 | [03-genealogy.md](constitution/03-genealogy.md) | 谱系与证据：合法单线、证据层级 |
| 四 | [04-succession-common.md](constitution/04-succession-common.md) | 继承通例：排序、资格、嫡庶、入继 |
| 五 | [05-kingship.md](constitution/05-kingship.md) | 王位继承：君统、改朝、择贤 |
| 六 | [06-clan-headship.md](constitution/06-clan-headship.md) | 宗祧继承：宗子、大宗小宗 |
| 七 | [07-founding.md](constitution/07-founding.md) | 开国与法统 |
| 八 | [08-clan.md](constitution/08-clan.md) | 氏族：立族、收族、分宗、族规模、禁婚 |
| 九 | [09-extinction-regency.md](constitution/09-extinction-regency.md) | 绝嗣、摄理与亡国 |
| 十 | [10-data-layers.md](constitution/10-data-layers.md) | 数据、分层、补丁边界与偏差表 |
| 十一 | [11-tests-revisions.md](constitution/11-tests-revisions.md) | 测试、废止、修订与 §11.6 变更记录 |
| 十二 | [12-appendix.md](constitution/12-appendix.md) | 附录：档位速查、法度参数对照、术语索引、与旧文档关系 |

分则：[docs/PATRIARCHAL_TRAITS.md](PATRIARCHAL_TRAITS.md)（特质、门第与生育）。分则与宪法同等效力，冲突时以宪法为准。

## 改规则的顺序

1. 先改条文：只改对应章的文件，条文编号不变；新增小节接在本章末。
2. 修订理由写 `docs/archive/CONSTITUTION_REVISIONS.md`，正文只留一行指针（§11.6 之前的旧修订段一律不搬回正文）。
3. 第十一章 §11.6 加一行版本记录，头部版本号与 `AGENTS.md` 同步。
4. 再改代码，再在 `Tools/sim` 加用例；`Tools/scripts/check-doc-budget.ps1` 只判三条文档反模式，无字数上限。
