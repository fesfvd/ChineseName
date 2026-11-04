## Context
宗法系统已完成静态检查，发现亲属对象的空值/失效处理可能让姓名、出生入族和建族流程抛异常；母系关系在亲属缓存失效后不能恢复；单亲出生会跳过全部出生处理；继承排序在同规则同年龄时不稳定。本轮修复聚焦这些已确认问题，不扩展宗法规则本身。

## 实施方案
1. **统一亲属查询的失效处理**：在 `Code/Utils/KinUtils.cs` 为父母对象、单位表查询结果和亲属遍历项增加一致的空值与失效判断；让 `GetFather` / `GetMother` / ID 查询在对象不可用时返回明确的缺失结果，并使 `ResolveLineParent` 能安全处理父母任一方缺失。检查 `GetClanSurname`、`TitleRank` 等同文件内相同类型的解引用点，按同一规则防止空引用。
2. **修复出生时的单亲处理**：调整 `Code/Patches/PatriarchyPatch.cs`，不再要求必须存在男性父母才继续。依据继承模式从可用父母选择族属来源；存在可用一方时仍记录 `origin_clan`，并执行可适用的入族和家族归属逻辑；双方均无效时才安全退出。保留现有父系/母系/平权规则，不改变其政策定义。
3. **恢复缓存母系亲属**：在 `KinUtils.GetMother` / `GetMotherId` 中先尝试 `mother_id` 缓存恢复，再以当前父母列表作为缓存缺失时的回填来源；对无法恢复的 Actor ID 安全降级，避免使用失效对象。父系查询也采用相同的失效 ID 策略，避免仅检查缓存是否存在而返回不可用对象。
4. **使继承排序确定化**：在 `Code/Utils/LineageRuleCore.cs` 的 `Oldest`、`NearestByGeneration` 和绝嗣候选比较逻辑中加入稳定的最终 tie-break（按候选 ID），保持现有优先级不变，仅让同优先级候选结果不受输入顺序影响。
5. **补充回归推演**：扩充 `Tools/sim` 的继承推演用例，覆盖父母缺失/缓存恢复的可测规则边界、单亲族属选择，以及同档同龄候选的输入顺序置换。若模拟器无法直接引用游戏 Actor，则将可纯数据验证的部分放入共享规则核心用例，游戏对象防御逻辑由构建检查和代码路径核对覆盖。

## 关键文件
- `Code/Utils/KinUtils.cs`
- `Code/Patches/PatriarchyPatch.cs`
- `Code/Utils/LineageRuleCore.cs`
- `Code/Patches/ActorAgeNamePatch.cs`、`Code/Patches/ClanFoundingPatch.cs`：核对亲属返回值的调用方是否兼容缺失亲属
- `Tools/sim` 下的现有推演工程与用例

## 验证
- 运行 `Tools/build` 的现有构建/静态检查。
- 运行 `Tools/sim` 推演，确认原有继承场景仍通过，并验证同龄候选无论输入顺序如何均选择同一 ID。
- 代码路径核对缓存亲属 ID 指向已移除 Actor、无父亲/无母亲/双亲均不可用，以及出生回调先于亲属关系建立的情况。
- 在游戏内人工验证父系单亲与母系单亲出生、一岁结算、读档后亲属对象失效、满员氏族子女处理和继承候选平局；源码检查不能替代 Harmony 运行时验证。