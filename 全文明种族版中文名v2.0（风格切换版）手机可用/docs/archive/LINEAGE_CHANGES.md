# 宗法改造总览（本轮全部增改）

> **[已归档 2026-11-06]** 本文件不再维护，仅作历史记录。现行规则见 `docs/PATRIARCHAL_CONSTITUTION.md`，当前状态见 `docs/HANDOVER.md`，实现主线见 `docs/WorldBox「一米_中文名」宗法  继承内核重写方案.md`。

记录 2026-11-03 这一轮改造的完整范围。目的：任何人接手时，能从这一份看到「改了什么、为什么、动到哪些文件、还有哪些没做」，不必翻会话记录。

规则规格见 `SUCCESSION_SPEC.md`（继承）与 `CLAN_SPEC.md`（氏族）；取舍理由见 `DECISIONS.md`；进度见 `BACKLOG.md`。

---

## 一、改造起点：原版与本模组的原始状态

原版（Assembly-CSharp）本身没有「姓氏」这一数据结构，也没有宗族概念：

| 项 | 原版行为 |
|---|---|
| 角色姓名 | 单个字符串 `data.name`，懒生成，只按文化与种族名模板抽取，不看父母 |
| 氏族成员 | 只有创立者、创立者的部分子女、父母为统治者时出生的新生儿 |
| 氏族建立 | 只有三种入口：建立首个文明城市、无族的国王、无族的城市领袖 |
| 氏族人数 | 特质三档：5 / 12 / 1000，无特质 = 0（无上限）；人类默认带 `divine_dozen`（12） |
| 族长 | 死亡后按年龄与特质临时选，不世袭 |
| 王位 | 皇家氏族内按 `created_time` 排序取最年长，再被文化特质覆盖 |
| 亲属 | 只有 `parent_id_1/2` 两个槽位，不区分父母；`isRelatedTo` 只认同 Family 与父子 |

本模组原有状态：姓氏存于每个角色自己的 `chinese_family_name`，出生随父、一岁 50% 改随母；氏族名只在建族时快照一次。族与姓是两套互不校验的变量。

本轮改造把「姓」「族」「继承」三件事收成一套：姓是族的属性，族随父系（或母系）传播，继承按宗法顺序。

---

## 二、分层清单

### 数据层

新增 22 个自定义数据键，全部跟随存档序列化（`Code/Constants/DataS.cs`）。

| 键 | 载体 | 用途 |
|---|---|---|
| `chinese_father_id` | 角色 | 显式父系。游戏两个父母槽位不分父母，靠性别推断后缓存 |
| `chinese_mother_id` | 角色 | 显式母系，用于嫡庶与母系镜像 |
| `chinese_primary_partner_id` | 角色 | 发妻/发夫，只记第一次，用于嫡庶判定 |
| `chinese_spouse_clan_id` | 角色 | 女性所嫁夫族。女性不改姓，只记归属 |
| `chinese_clan_surname` | 氏族 | 族姓。由始祖定，全族同姓的唯一来源 |
| `chinese_parent_clan_id` | 氏族 | 上一级宗，用于大宗/小宗与世系树 |
| `chinese_founder_generation` | 氏族 | 始祖代数，五服别族的计数基准 |
| `chinese_clan_tier` | 氏族 | 1 大宗 / 2 小宗 |
| `chinese_chief_generations` | 氏族 | 历任宗子代际，`id:gen;id:gen` |
| `chinese_last_chief_id` | 氏族 | 上一任宗子 id |
| `chinese_last_chief_father` / `_mother` / `_partner` / `_generation` | 氏族 | 上一任宗子的血缘快照，人物对象销毁后仍可判亲 |
| `chinese_origin_clan` | 角色 | 出生时的本宗 id，成年后归宗用 |
| `chinese_ever_clan` | 角色 | 是否曾入过族。被逐出者不再自动归宗 |
| `chinese_branch_clan` | 氏族 | 本宗最近开出的别支，抑制氏族数量膨胀 |
| `chinese_last_king_id` | 王国 | 上一任国王 id |
| `chinese_last_king_father` / `_mother` / `_partner` / `_generation` | 王国 | 上一任国王的血缘快照 |

血缘之所以要缓存快照，是因为国王/宗子死亡后 `Actor` 对象会被销毁，届时无法再从 `getParents()` 反推亲子关系。

### 规则层（纯逻辑，无游戏类型）

| 文件 | 内容 |
|---|---|
| `Code/Utils/LineageRuleCore.cs` | 继承排序、性别方向、族属归属、立族决策。只依赖 `HeirCandidate` 结构体 |
| `Code/Lineage/BranchNaming.cs` | 分宗命名纯逻辑：根宗根干 + 别子名 + 支后缀；中文直拼、西幻用「·」分隔，重名插父宗名/房号 |
| `Code/Constants/LineageRules.cs` | 全部取舍开关与规模档位 |
| `Code/Utils/LineageRanker.cs` | 适配层：`Actor` ↔ `HeirCandidate`，本身不含规则 |

适配层（依赖游戏对象，不被推演工程链接）：

| 文件 | 内容 |
|---|---|
| `Code/Utils/ExtinctionFinder.cs` | 绝嗣立后：收集女系后代、女系孙辈、本国城主三层候选 |

规则核心被 `Tools/sim` 以 `<Compile Include>` **链接同一份源码**，不是复制。规则只有一份实现。

### 补丁层（7 个新增或重写，2 个改写）

| 补丁 | 挂接点 | 职责 |
|---|---|---|
| `PatriarchyPatch` | `Actor.setParent1/2`、`BabyHelper.applyParentsMeta` | 落父母 id；出生定族属与族；记本宗；家族改父系 |
| `ActorNamePatch`（改） | `Actor.getName` | 定姓次序：族姓 > 本人已定姓 > 父姓 > 母姓 > 词库随机 |
| `ActorAgeNamePatch`（改） | `Actor.updateAge` | 一岁定族（与出生同一套判定）；有族则对齐族姓 |
| `ClanLineagePatch` | `ClanManager.newClan`、`Actor.setClan` | 建族写死族姓并校正已在族内者的姓；收始祖直系三代；入族即同姓 |
| `ClanFoundingPatch` | `Actor.updateAge`、`Actor.setClan` | 成年无族时：归宗 → 入别支 → 别子立族；记 `ever_clan` |
| `ClanBranchSplitPatch` | `Clan.setChief` | 五服别族：距始祖满五世的旁支分出，立小宗 |
| `ClanWindowTabPatch` | `ClanWindow.showStatsRows` | 注入氏族世系页签；并在统计页顶部加「大宗小宗」入口 |
| `ClanSuccessionPatch`（重写） | `Clan.getNextChief`、`Clan.setChief` | 宗子按宗法顺序继承；缓存上一任血缘 |
| `KingdomSuccessionPatch` | `getKingFromRoyalClan`、`getKingFromLeaders`、`Kingdom.setKing`、`KingdomBehCheckKing.execute` | 王位按宗法顺序；无王朝时也从城主中按长幼选人；缓存血缘；修 `royal_clan_id` 被清零 |
| `ClanSizePatch` | `ClanTraitLibrary.init`、`Clan.getMaxMembers` | 规模改档 24/48/96，并换掉写死人数的特质文案 |
| `MarriagePatch` | `Actor.setLover` | 记发妻/发夫；记女性夫族 |
| `ClanNamePatch`（改） | `Clan.newClan` | 建族前先落名，避免族名取到「无名」 |

### 呈现层

| 项 | 改动 |
|---|---|
| 特质名称 | `best_five` → 小宗（24）、`divine_dozen` → 大宗（48）、`we_are_legion` → 强宗（96） |
| 特质描述 | 三档共 9 条文案改写到模组自己的键 `cn_lineage_*`，`ch.json` / `cz.json` 各一份 |
| 氏族名 | 别支以根宗族名为基 + 别子名 + 支后缀：本宗「玄月台武氏」→ 别支「玄月台武翰野氏」，精灵「绿谷家族」→「绿谷·阿斯塔妮娅家族」；规则见宪法 8.5.9 |
| 族名一致性 | 建族时先 `getName()` 再取名，族名与族姓同源 |
| 大宗小宗页 | `ClanTreeWindow` 整屏浮层按 `parent_clan_id` 展示宗族树：大宗置顶、小宗缩进、始祖/宗子/人数、GPS 定位宗子；两个入口见下节 |

### 工程层

| 文件 | 用途 |
|---|---|
| `Tools/build/ModBuildCheck.csproj` | 引用 NML 同款 `Assembly-CSharp-Publicized.dll` 编译整个 `Code/` |
| `Tools/sim/SuccessionSim.csproj` + `Program.cs` | 继承推演：18 组场景 + 300 例模糊 |
| `Tools/scripts/verify-build.ps1` | 只编译 |
| `Tools/scripts/validate-assets.ps1` | 校验 `mod.json`、命名模板、词库引用、双语键对齐 |
| `Tools/scripts/run-checks.ps1` | 全量，退出码可直接接 CI |
| `AGENTS.md` | 架构地图、8 条不变量、Harmony 约定、7 个陷阱、交接协议、进游戏验证清单 |
| `docs/SUCCESSION_SPEC.md` | 继承规则规格，与推演用例一一对应 |
| `docs/CLAN_SPEC.md` | 氏族规则：入族、立族、规模、命名、缺口 |
| `docs/DECISIONS.md` | D1–D14，附理由与被放弃的方案 |

---

## 三、行为变化对照

### 姓氏

| 场景 | 改造前 | 改造后 |
|---|---|---|
| 平民新生儿 | 出生随父，一岁 50% 改随母 | 出生随父，终身不变 |
| 父母一方是统治者 | 出生随父，入族后改取「族内第一个有姓成员」 | 入族后取族姓；族姓由始祖定，不随宗子更替漂移 |
| 女性出嫁 | 可能改随母姓或族内首人 | 终身不改姓，只记 `spouse_clan_id` |
| 父母在命名前已死 | 从词库随机 | 仍随机（无姓可继），不改姓 |

### 氏族

| 场景 | 改造前 | 改造后 |
|---|---|---|
| 新生儿入族 | 仅父母此刻是国王/城主 | 父有族即入，与统治者身份无关；再受规模上限约束 |
| 宗子的子女 | 同上，常入不了 | 不占上限名额，保证宗子有后 |
| 立族 | 仅统治者 | 统治者，或成年无族的旁支（归宗 → 入别支 → 别子立族） |
| 收族 | 同 Family 内、创立者的、无氏族子女，一次性 | 始祖向下三代，受规模上限约束 |
| 族内多姓 | 无法收敛 | 入族即被族姓覆盖并重建名字 |
| 人数上限 | 5 / 12 / 1000，人类默认 12 | 24 / 48 / 96，无特质兜底 48 |
| 被逐出者 | 下个生日可能自动归宗 | `ever_clan` 阻断，不再自动归宗或立族 |

### 继承

| 场景 | 改造前 | 改造后 |
|---|---|---|
| 候选人 | 皇家氏族内按 `created_time` 取最年长 | 嫡子 → 庶子 → 同父弟 → 侄 → 同代 → 族内 → 异性 |
| 幼主 | 无成年判定，可能婴儿登基 | 子女档优先于旁支；成人优先限于当前继承档 |
| 宗子 | 与王位各用一套，可能国王不是宗主 | 共用 `LineageRuleCore`，不会分叉 |
| 性别方向 | 由文化特质决定，人类无特质 = 不分性别 | 人类/矮人/兽人父系，精灵平权，母系文化女系 |
| 文化特质 | 武力、幼子、威望、财富可整表覆盖年龄序 | 全部作废，只留裂国与不裂国两种王权结局 |
| 新王朝 | `royal_clan_id` 常被清零，下次继承退回掷骰 | 每次检查结束补 `trySetRoyalClan()` |
| 绝嗣 | 单城由首都城主继位，多城诸城自立 | 女系后代 → 女系孙辈 → 本国城主，国家不碎 |
| 分宗 | 只有满员才被动分家 | 满员别支 + 五服别族（距始祖满五世）两套 |
| 氏族详情 | 只有原版统计页 | 左侧新增「世系」页：历代表 + 分叉树 |

### 族属方向

| 种族 | 族属 | 继承顺序 |
|---|---|---|
| 人类、矮人、兽人 | 父系：子女入父族，不看母亲爵位 | 男性优先 |
| 精灵 | 按法理层级：国王 3 > 城主 2 > 宗子 1 > 平民 0，层级持平按父系 | 男女平权，只看长幼 |
| 母系文化种族（狐、牛、蟹、企鹅、死灵法师等） | 母系：子女入母族 | 女性优先 |

人类女王的孩子归夫族、她的王朝可能到此为止，这是「女不承宗」的直接后果，不作为缺陷修补。

---

## 四、开关一览

全部在 `Code/Constants/LineageRules.cs`。

| 开关 | 默认 | 作用 |
|---|---|---|
| `EQUAL_SUCCESSION_SPECIES` | `{ "elf" }` | 平权继承的种族集合 |
| `ADULT_FIRST` | `true` | 同一继承档内成人优先；有合格子女时子女档优先于旁支 |
| `DISABLE_SHATTERED_CROWN` | `true` | 废除兽人「继位即裂国」 |
| `MAX_RECRUIT` | `40` | 单次收族上限 |
| `BRANCH_SPLIT_GENERATION` | `5` | 距始祖满几世分出小宗 |
| `ENABLE_BRANCH_SPLIT` | `true` | 五服别族开关 |
| `MAX_BRANCH_SPLIT_PER_CHIEF` | `1` | 每次宗子更替最多分出几支 |
| `EXTINCTION_FALLBACK` | `true` | 绝嗣立后；关闭则退回原版裂国 |
| `NORMALIZE_SURNAME_ON_CLAN_JOIN` | `true` | 入族即同姓（含读档、事件路径） |
| `CLAN_SIZE_SMALL` / `MEDIUM` / `LARGE` / `DEFAULT` | 24 / 48 / 96 / 48 | 规模档位 |

---

## 五、早期校验记录（当前结果见文末）

```
Tools/scripts/run-checks.ps1
```

| 步骤 | 本次结果 |
|---|---|
| 编译 | 0 error，0 warning |
| 继承推演 | 18 组场景 + 300 例模糊，356 断言通过 / 0 失败 |
| 资源校验 | 437 词库、42 命名文件、604 生成器、双语键对齐，OK |

推演覆盖：嫡长优先于年长庶子、无嫡立庶长、兄终弟及、幼子不敌成年弟、全族皆幼立幼、立侄、母系镜像、平权选最长子女、绝嗣立女、发妻未知退化为长子、空池返回无候选、前任不在池中仍按血缘找子、成年堂亲优先于幼子、种族决定性别方向、族属归属、立族判定、绝嗣立后、五服别族。

这些是静态校验。行为正确性仍需按 `AGENTS.md` 第九节进游戏人工验证，本轮尚未执行。

---

## 六、未做与已知残留

**未做**

| 项 | 原因 |
|---|---|
| 字辈 | `data.generation` 已可用，但需要氏族级字辈表与命名模板改造 |
| 五世别族 | 现在只有「满员」触发分宗，不按代数主动分家；需要完整亲属图 |
| 同姓不婚 | `isRelatedTo` 只认父子与同 Family，缺三代亲属图，只能拦粗粒度同姓 |
| 立嗣过继 | 绝嗣就是绝嗣 |
| 摄政托孤 | 无载体，用成人优先替代 |
| 从夫居 | 迁城会连带拆掉工作与住房，风险大于收益 |
| 地图宗族封邑 | `City.getRoyalClan()` 现算，换领袖即换色，无稳定封邑 |
| 世系树横向滚动 | 窗口只有垂直滚动，树每层最多展开 3 个节点 |
| 绝嗣过继改姓 | 皇族已灭时无处可继；强行改姓会破坏新王本族的世系 |

**已知残留**

1. 精灵女王与另一位国王结婚（层级都是 3）时，族属仍按父系。
2. 母亲曾为女王但已退位/亡故、生前未给孩子落族的，按出生时层级判定，不追溯。
3. 男系文化下的女王，子女归父族，下一代必断（N2）。
4. 绝嗣时新王带着自己的族登基，原王朝的姓与宗祧随之消失；不做过继改姓。
5. 旧档读入会按族姓批量改名，玩家可见，无提示。
6. `setClan` 后 `clan.units.Count` 不立即更新，收族与入族必须自己计数。
7. `Tools/*/bin`、`obj` 会留在模组目录，打包前必须删。

---

## 传承核查（2026-11-04 追加）

给规则做体检用的工具。不改继承逻辑，只记录「已经发生的交接」，并把关系算出来。

### 新增文件

| 文件 | 职责 |
|---|---|
| `Code/Utils/KinshipCore.cs` | 亲等判定纯逻辑：`KinNode`、`KinGraph`、`KinshipRules.Describe`。不引用游戏类型 |
| `Code/Debug/LineageLedger.cs` | 谱系节点表 + 每国继位流水 + 随存档落盘 |
| `Code/Debug/LineageReport.cs` | 把账本整理成表格行，并导出 txt |
| `Code/Patches/LineageLedgerPatch.cs` | `Kingdom.setKing` 采集；存档生命周期挂载 |
| `Code/Patches/KingdomWindowLedgerPatch.cs` | 王国面板加一行入口（反射调 `showStatRow`） |
| `Code/UI/SuccessionLogWindow.cs` | 全屏浮层：列表 + 导出 + 关闭 |
| `Tools/sim/KinshipSim.cs` | 19 条亲等用例，链接 `KinshipCore.cs` 本体 |

### 挂接点

| 挂接 | 类型 | 用途 |
|---|---|---|
| `Kingdom.setKing` | prefix | 抓即将被替换的国王（此时 `last_king_*` 还是他），活着就顺手拍谱系 |
| `Kingdom.setKing` | postfix | 算新王与前任的关系，记一笔，立即落盘 |
| `SaveManager.loadWorld(string,bool)` | prefix | 读账本 |
| `SaveManager.loadData(SavedMap,string)` | prefix | 无路径（新世界）时清空 |
| `SaveManager.saveWorldToDirectory(string,bool,bool)` | postfix | 写账本 |
| `MapBox.generateNewMap` | prefix | 清空 |
| `KingdomWindow.showStatsRows` | postfix | 统计区加「传承核查」一行 |

### 数据契约

新增两个文件级数据结构，**不占 `DataS` 的键**（不写进角色/氏族/王国 data）：

- `cn_lineage_ledger.json`（`version: 2`）→ `{ version, nodes: {id: {id,father,mother,female,birth,generation,name}}, kingdoms: [{kingdomId,name,records:[...]}] }`
- 每条 `ReignRecord`：年份、前任 id/名、继任 id/名、氏族名、是否同族、关系词、档位、是否直系、两边代距、共祖 id/名、两条血缘路径、备注；
  以及 `dynastyGeneration`（王朝内第几世）、`generationKnown`、`restored`（复辟）、
  `era` / `posthumous` / `posthumous_reason`（本轮留空）、`reignCities` / `reignPopulation`（即位时国力快照）。
- 读 v1 账本时缺的字段按空值/默认值处理，不报错。

视图列（浮层与导出同一份数据）：

| 列 | 来源 |
|---|---|
| 序号 / 年份 / 国王 | `seq` / `year` / `toName`（复辟加后缀） |
| 与前任关系 | `relation` |
| 世 | `dynastyGeneration`，缺失显示 `?` |
| 状态 | `direct` → 直系 / 断代；原版补录行显示「补录」 |
| 名号 | `era`+`posthumous`，全空时整列不渲染 |
| 纪要 | `note`（共祖与两边代距），仅断代行有内容 |

### 行为对照

| 场景 | 未装本工具 | 装后 |
|---|---|---|
| 国王死了换成侄子 | 只知道 id 变了 | 记「侄」，档位「侄辈」，附共祖与两条路径 |
| 换成了隔了三代的堂亲 | 无从判断 | 记「从堂兄」或「族亲」，标「断代」 |
| 皇族灭、城主继位 | 只看到换人 | 记「无共同祖先」，档位「无血缘」 |
| 读旧档后第一次继位 | 前任已销毁，查不到 | 用 `last_king_father/mother` 补出父母级节点，至少能判子/弟/侄 |
| 想复盘规则 | 只能看屏幕 | 王国面板 →「传承核查」→ 导出 txt，逐行核对 |

### 已知限制

1. 前任的祖辈只有在他自己加冕时被拍过才有；旧档读入后的第一次交接，最多判到「子/弟/侄」，堂亲以上会显示「共祖未知」。
2. 谱系表只增不删。长局（数百次继位）会让 `cn_lineage_ledger.json` 涨到几百 KB 量级；每国流水上限 400 条。
3. 原版 `past_rulers` 只留 30 任，更早的国王只能显示「原版补录，未记录关系」。
4. 亲等称谓基于「共同祖先最近 + 父系优先」，同一个人有多条血缘路径时只取最短的一条，不做全路径枚举。
5. 称谓表覆盖到五服（同高祖）与父辈/祖辈，更远的旁支统一给「N 世祖辈 / 五服外族亲」这类粗称谓。
6. 未在游戏内实机验证（只有静态校验与推演）。

---

## 原版建国与宗子对齐（2026-11-04 追加）

### 原版事实

| 项 | 原版行为 |
|---|---|
| 建国入口 | 全部收敛到 `City.makeOwnKingdom`（裂国/破碎王冠/叛乱/神启）；世界开局走 `makeNewCivKingdom` 直入 |
| 性别门槛 | 无。谁当城主谁就能立国 |
| 建国立族 | 不立。族由 AI 下一帧 `checkClanCreation` 补，出生当帧 `royal_clan_id` 为 -1 |
| 宗子传承 | 族内按「年龄 + 特质」排序取第一人，不看血缘；族长在世不重选 |
| 国君与宗主 | 两条独立的线，可以不是同一人 |
| 子女归族 | 按「在位者」：母亲是国王/城主 → 母族，父亲同理，双城主掷骰 |

### 本模组的调整

| 开关 | 挂接 | 行为 |
|---|---|---|
| `MALE_ONLY_FOUNDING` | `City.makeOwnKingdom` prefix | 女性城主自立时由她的成年儿子代立，无子退同族男性、同城男性；城中无成年男性才退回原版 |
| `FOUND_CLAN_ON_NEW_KINGDOM` | `KingdomManager.makeNewCivKingdom` postfix | 有城的开国者当场立族，消除 `royal_clan_id` 一帧空窗；开局第一文明不在此列 |
| `ROYAL_CHIEF_IS_KING` | `Clan.getNextChief` prefix、`Kingdom.setKing` postfix | 皇家氏族的宗子即国君；候选须过 `fitToRule`；国王一换宗子跟着换（读档不触发） |

### 技术要点

- `City.makeOwnKingdom` 是 internal，运行时只能反射调用（直接调会 MethodAccessException）；
  反射递归进入时入参已是男性，prefix 直接放行，不会死循环。
- 用「代立」而非「阻断」：阻断会让 `checkKingdomChaos` 拿到 null 后仍置 `flag=true`，
  王国凭空退盟并记一条假「裂国」。
- 子女归族的父系/母系判定由 `PatriarchyPatch` 负责（原版顺序已被它覆盖），开国补丁不重复处理。

### 已知限制

1. 世界开局的第一个文明不受性别门槛约束（那时拦住会让整个世界没有族）。
2. 女性仍可经继承临朝；她的子女按父系归夫族，王朝到她为止（D13/N0 定案，非遗漏）。
3. 城中真无成年男性时，仍会由女性开国——保命优先于规则。
4. 未实机验证，见 `BACKLOG.md` N12/N15。

---

## 君统与宗祧分立（2026-11-04 追加）

`LineageRuleCore.PickId` 新增 `SuccessionKind` 参数，王位与族长从此走两套档位：

- **共有的**：嫡出 → 庶出 → 承重孙（新增，父死代位，压过兄弟）→ 侄。
- **只有君统有的**：同父弟（兄终弟及）、同代堂亲（入继）、绝嗣立女。
- **只有宗祧有的**：下代其余（先近后远）；同辈、长辈、女子一律不承继，无人可立返回 -1，
  调用方退回原版「族内最年长」作尊长摄理。

挂接变化：`LineageRanker.Pick` 加透传参数；`ClanSuccessionPatch` 传 `ClanHeadship`；
`KingdomSuccessionPatch` 走默认 `Kingship`。皇家氏族的宗子＝国君（D21），自动走君统。

推演：`Tools/sim/ChiefHeadshipSim.cs` 新增 12 条用例（承重孙压兄弟两统一致、
宗祧拒弟/拒堂兄/拒长辈/拒女、立侄先于从侄侄孙等），总 401 通过 0 失败。


## 始祖全部后代图重构（2026-11-04，当前状态）

- KinNode / KinNodeDto 账本 v3：id、father/mother、parent1/parent2、female、birth、generation、name、alive、deathYear；未知 ID 为 -1、未知年份为 int.MinValue。
- 出生/父母写入、ClanManager.newClan、世界就绪、开图、存档前补录文明人物；ActorManager.destroyObject 前保存最终快照。不靠 getChildren(false) 的亚种/活子计数。
- loadData 统一读取对应账本并暂停采集，finishMakingWorld 恢复补录；旧世界清理不污染新世界。王位交接用 __state 隔离前任；临时文件通过 File.Replace 替换已有账本。
- ClanLineageGraph：本族始祖全部可考后代、跨族/死亡保留、四槽去重、双亲边、一人一节点；迭代去环但不改原始档案。
- ClanLineageLayout：可靠边最长路分层、父母中心稳定排序，无固定节点/深度截断。
- ClanLineageCanvas：独立视口、二维拖动、滚轮/双指缩放、全图/回始祖/所选、姓名/ID 搜索；空间索引、可视头像池、分批几何。
- ClanHistoryTab：接通新画布，删除旧宗子主干/任职串链与固定截断；历代表独立且每行有定位按钮。
- Locales 简繁体补齐列表与画布文本；validate-assets 检查实际 UI 引用键。run-checks 已纳入真实账本回归，编译警告/步骤异常视作失败。

实跑：build 0 error / 0 warning；规则与图谱 432 断言通过；账本 16 用例、253 断言、0 失败；资源 437/42/604 与双语键校验通过。

未运行游戏；真实 Harmony、手机手势、鼠标输入和最终布局待验收。旧档未记录且已销毁祖先无法恢复；死者头像、支路折叠、普通原版成员行定位按钮未做（普通成员当前可搜索/所选定位）。详见 D23 与 HANDOVER 第九节；本节取代上文早期树形限制与采集说明。

---

## 大宗小宗页（2026-11-05 追加）

同一氏族体系的两层入口，打开同一个整屏浮层：

- 氏族统计页顶部统计行「大宗小宗 / 查看」；
- 氏族「世系」页第三个切换页签「大宗小宗」。

实现：

- `Code/UI/ClanTreeModel.cs`：纯数据层，只按 `parent_clan_id` 建树。根按 Tier→Generation→Id 排，子按同级排序；选中节点所在树整组置顶；无父宗/父宗缺失作失宗根；父子成环时取首个未访问节点为根，不死循环。
- `Code/UI/ClanTreeWindow.cs`：遮罩 + 原版九宫格边框 + 标题条 + 关闭/回到本宗 + 摘要 + 自建 `ClanScrollList`。每行含缩进/连线、左缘金色选中条、「大宗/小宗」badge、族名（本宗/君统后缀）、始祖/宗子/人数、GPS 图钉定位现任宗子。
- `Code/UI/ClanHistoryTab.cs`：世系页第三页签与 `OpenClanTreeWindow` 入口。
- `Code/Patches/ClanWindowTabPatch.cs`：复用 `StatsWindow.showStatRow` 的 10 参数签名反射加统计行，行名 `cn_clan_tree_entry`，重复调用先查重。
- `Locales/ch.json`、`Locales/cz.json` 各加 16 个键。
- `Tools/sim/ClanTreeModelSim.cs`：21 条断言，覆盖大宗置顶、长支/长孙支顺序、深度、本宗标记、父宗缺失、成环、选中树优先、同辈代次、大宗先于小宗、空表。

验证：build 0 error / 0 warning；succession-sim 682 通过 / 0 失败；ledger-sim 20 用例 / 326 断言 / 0 失败；assets 437 词库 / 42 命名文件 / 604 生成器与双语键 OK。未实机验证统计行反射、页签排布、整屏滚动与图钉跳转。

---

## 宗法宪法整合（2026-11-05 追加，D36）

这一轮不改「规则该是什么」，只把规则的**实现位置**收成一处：原先继承、立族、宗祧、分宗、绝嗣各在补丁里写一遍，口径互相打架；现在全部经 `PatriarchalSystem` 门面，补丁只做转发。

### 行为变化（玩家能感知的）

| 旧行为 | 新行为 |
|---|---|
| 女性城主自立时，由她的成年儿子或同族/同城男性**代立** | 女性不新立统，不再造替身；建国五路统一走 `KingdomManager.makeNewCivKingdom` |
| 继承先按「是否有成人」分池，成年远亲可压过未成年亲子 | 成只是同档次序项；合法幼子与已故子的直系优先 |
| 宗子＝族内最年长者（`getNextChief` 的排序） | 宗祧按始祖证明选；无合格者交回原版摄理 |
| 五服世数用 `Actor.generation` / 创建时间 | 用 `GenealogyProof.DownDepth`；全局代数写乱不影响 |
| 分宗只迁「向下四代」 | 迁候选人全部合法后代，受族上限约束，满则留原族并记日志 |
| 收族按 `getChildren` 三层自行 BFS | 只收合法单线三代：父系下女儿入族、不沿女儿下收；母系镜像 |
| 补丁自行读 `LineageRules` 常量 | 统一读 `PatriarchalConfig`（启动时从 `LineageRules` 映射一次） |

### 旧档迁移

- 账本 DTO 升 v4，新增每人 `line_evidence_version`、`line_mode`、`line_descent_law`、`line_clan_law`（出生固化）。
- 旧档没有这些字段时按 `line_evidence_version = 0` 处理：所有需要证明的判定保守为 `Unknown`——不猜直系、不把断链当承重孙、不在宗祧里用全局代数补人。宁可交回原版，也不写一个可能错的祖先。
- 已存在的族仍可用 `founder_actor_id` 建证明；证明不出的族，宗祧交回原版 `getNextChief`，不阻塞游戏。
- 不提供「实时猜测式重建」；若要补证据，走一次性重建工具（尚未落地，见 BACKLOG U28 备注）。

### 工程约束（守门脚本会拦）

- `Code/Patches/*` 不得出现 `LineageRuleCore`、`LineageRules.`、`ExtinctionFinder`、`LineageRanker`；不得出现 `FindStandIn`、`getKingFromLeaders(`（调用）、`MALE_ONLY_FOUNDING`、`ADULT_FIRST`。
- `ClanBranchSplitPatch.cs` 不得出现 `IsDescendantOf`、`depth < 4`、`created_time`。
- 纯逻辑文件（`PatriarchalTypes`/`PatriarchalConfig`/`PatriarchalConstitution`/`GenealogyRepository`/`LineageCulturePolicy`/`LineageExtinctionSearch`/`ClanBranchPlanner`）不得出现 `UnityEngine`、`Actor`、`Kingdom`、`Clan`、`DataS.`。
- 新增 `DataS` 键必须先在 `Code/Constants/DataS.cs` 声明。
- 检查脚本 `Tools/scripts/check-lineage-architecture.ps1`，由 `run-checks.ps1` 最后一步调用；失败即整体失败。

### 验证

build 0 error / 0 warning（整树口径）；succession-sim **702 通过 / 0 失败**（+`ClanLineageSim` 17 条）；ledger-sim 20 用例 / 326 断言 / 0 失败；assets 437/42/604；双语 93 键；architecture 0 违例。**未实机**——须重启游戏重编 DLL。

---

## 大宗小宗页视觉回原版 + 图钉改开氏族页（2026-11-05 追加，D37）

用户 m05577：思维导图整体 UI 与原版差别大；点定位不应打开宗子人物页，应跳到对应氏族页。

- `Code/UI/ClanTreeWindow.cs`：新增 `CardSkin()`，取 `Resources.Load<KeyValueField>("ui/KeyValueFieldStats")` 的根 `Image.sprite` 作卡片九宫格底；卡片底色改按所属氏族的 `Clan.getColor()`（`ColorAsset.getColorMain()`）与深棕 Lerp，标题/明细用 `getColorText()`；无氏族色时回退漆色。
- 图钉改为每张卡都有，闭包传氏族 id；`OpenClanPage(id)` 先 `Close()`，再设 `SelectedMetas.selected_clan` 并 `ScrollWindow.showWindow("clan")`，打开原版氏族页。`Open` 不再接收开人物回调；宗子姓名点击仍走人物页。
- 标题改 15 号金色；viewport 底色减淡到 alpha 0.28；祖先/后代连线改金色与中性灰；`cn_clan_tree_hint` 简繁体改为「图钉打开氏族页」。
- 验证：build 0 error / 0 warning；succession-sim 702 通过 / 0 失败；ledger-sim 20 用例 / 326 断言 / 0 失败；assets 437/42/604；architecture 0 违例。**未实机**——须重启游戏重编 DLL。
