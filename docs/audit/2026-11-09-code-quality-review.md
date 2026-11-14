# 宗法与历史系统代码质量审查

审查日期：2026-11-09。范围经用户确认：当前完整宗法与历史系统的架构、代码优雅性、规则实现、历史写实及代码文档一致性。基线提交 `c5e9d2c`，包含会前未提交 WIP；结论针对审查时磁盘源码，不仅针对 diff。任务 `T-20261109-013`；IDC `IDC-CHINESENAME-20261109-015`。

## 结论

**项目有值得保留的分层和纯内核，但生产接线与历史数据边界已出现多处实质缺陷，维护成本正在上升。当前最需要处理的是事实输入、事务顺序、入口守卫、历史身份和规范效力。没有证据支持推倒重写，也不能用现有全绿测试认定生产规则正确。**

代码约 143 个 C# 文件、38,733 行。体量仅作背景；本报告不以行数判断优雅性，不给无法客观复核的“屎山分数”。

下面按影响分级：P1 为应优先处理的规则、状态或历史数据错误；P2 为规范冲突、局部展示错误与维护债。探针复现指已编译纯逻辑/账本程序集的隔离调用；静态链确认指源码与原版反编译可以证明控制流，但未在真实玩家世界复现。

## 一、应优先处理的发现

### F01 · P1 · 裁剪王任流水后，朝代身份丢失，报告串朝，迁移可能改错帝号

证据：[LineageLedger.cs:2770](../../Code/Debug/LineageLedger.cs:2770)、[DynastyEpochs.cs:83](../../Code/Debug/DynastyEpochs.cs:83)、[CountryHistoryReport.cs:295](../../Code/Debug/CountryHistoryReport.cs:295)、[LineageLedger.cs:1686](../../Code/Debug/LineageLedger.cs:1686)、[LineageLedger.cs:1913](../../Code/Debug/LineageLedger.cs:1913)。

触发条件是前部王任流水因 400 条上限被裁剪，完整朝表仍保留。流水没有稳定的所属朝标识；若流水段数与朝表数量不等，`DynastyEpochs` 放弃朝表对应关系，从第一朝重新编号。国史又把所选朝的王任回退成全部保留流水；前朝末王查询和迁移国号回填也从朝表下标 0 开始。

隔离探针构造“陈朝流水已裁掉，仅剩齐朝两任，朝表仍有两朝”，得到：

```text
first dynasty lastKingName=齐王2
retained epochs=1, index=1, startYear=200   // 实为第2朝
前朝国史 reigns=2                        // 实为齐朝两任
RebaseReignRealms 后 retained realm=陈    // 原为齐
```

最后一项是直接调用现有迁移函数，证明该函数对裁剪状态的错误行为；实际发生写错仍以读档触发相应归一/迁移为条件。现有裁剪测试只验证数量、档案及事件保留，没有验证多朝对应。

最小建议：给王任持久化稳定朝标识，显式迁移旧数据，按标识建立视图；缺失王任标失载，不能将全史放进指定朝。先补多朝裁剪、报告、迁移及存读往返测试。

### F02 · P1 · 分宗迁移传入深度 0，实际不展开任何后代

证据：[PatriarchalSystem.cs:1937](../../Code/Lineage/PatriarchalSystem.cs:1937)、[GenealogyRepository.cs:155](../../Code/Lineage/GenealogyRepository.cs:155)。

`MigrateBranch` 用 `LegalDescendants(root, law, 0)` 收集后代；底层约定非负值是最大深度，根深度 0 已达到上限，立即停止。探针同一棵父子孙图返回 `depth0=0 / depthMinus1=2`。

新族能够成立并记成功，但已有族籍的子孙留在原族。原版 `convertFamilyToClan` 只接无族子女，模组收族也跳过已有族籍者，不能补救。宪法 8.5.6 要求迁移合法后代；[ClanLineageSim.cs:109](../../Tools/sim/ClanLineageSim.cs:109) 使用手写后代列表，未走生产收集路径。

最小建议：统一无限深度参数契约并补生产接线测试；计划生成前先筛活人和原族成员，避免无效对象占用迁移额度。

### F03 · P1 · 子、孙分档先比较，长房承重孙不能越过在世次子

证据：[SuccessionKernel.cs:237](../../Code/Lineage/SuccessionKernel.cs:237)、[同文件:260](../../Code/Lineage/SuccessionKernel.cs:260)、[同文件:487](../../Code/Lineage/SuccessionKernel.cs:487)；规范 [宪法:404](../PATRIARCHAL_CONSTITUTION.md:404)、[宪法:490](../PATRIARCHAL_CONSTITUTION.md:490)。

长子已故、留合格孙，次子尚在时，亲生子进入 1/2 档，孙进入 3 档；比较器先返回档位结果，房秩比较没有机会执行。王位和宗祧都存在此问题。

```text
承重: king=11, tier=1, expected=12
承重: chief=11, tier=1, expected=12
```

11 是在世次子，12 是长房孙。现有 [SuccessionKernelSim.cs:71](../../Tools/sim/SuccessionKernelSim.cs:71) 只比较长房孙与次房孙。

规范自身也有冲突：档位总则要求子优于孙，承重示例要求长房孙优于次子。因此修复前应明确承重例外的效力；按正文示例实现时，直系子孙须共同按房秩比较，展示档位可以保留。王位与宗祧分别补跨代代表继承测试。

### F04 · P1 · 生产请求缺少祖先、兄弟房的嫡庶与出生时证据

证据：[PatriarchalSystem.cs:773](../../Code/Lineage/PatriarchalSystem.cs:773)、[同文件:796](../../Code/Lineage/PatriarchalSystem.cs:796)、[KinshipCore.cs:24](../../Code/Utils/KinshipCore.cs:24)、[SuccessionKernelSim.cs:79](../../Tools/sim/SuccessionKernelSim.cs:79)。

`BuildPathFacts` 只在“末节点恰为前任亲生子女”时填写嫡庶。孙的父辈、兄弟、侄与堂亲的相关房序全为未知 0。庶长房与嫡次房各留后代时，生产输入无法执行嫡房优先；兄弟档也无法实现嫡兄弟先于庶兄弟。

注释仍说 KinNode 不存 partner，实际已存，但该字段明确仅作展示，没有出生时有效婚姻身份的契约。直接拿展示伴侣值参与继承，仍不能满足宪法三条嫡出证据。路径上行段还按相邻节点当 parent→child 查出生序，方向不符会得到未知。

内核未知值处理另有问题：[SuccessionKernel.cs:341](../../Code/Lineage/SuccessionKernel.cs:341)、[同文件:370](../../Code/Lineage/SuccessionKernel.cs:370) 直接比较 0/1/2，混合证据时未知 0 可领先嫡 1，与“未知不冒充长房”冲突。

最小建议：在证据层保留出生时身份，区分已知与未知；按路径真实父母方向逐节点提取。测试必须经过生产提取函数，不能只手填完整 `PathConsort` 数组。

### F05 · P1 · 缺始祖或前任证据时，宗祧回到原版，可能把未证明人选登记为合法宗子

证据：[PatriarchalSystem.cs:1369](../../Code/Lineage/PatriarchalSystem.cs:1369)、[同文件:1383](../../Code/Lineage/PatriarchalSystem.cs:1383)、[ClanSuccessionPatch.cs:224](../../Code/Patches/ClanSuccessionPatch.cs:224)、[同文件:87](../../Code/Patches/ClanSuccessionPatch.cs:87)。

缺始祖节点或前任 id 时直接 `false`，未设 `ChiefBlocked`；补丁检查不到封锁后放原版。原版 `Clan.getNextChief` 按年龄及特质排序，随后补丁可将男性候选登记为合法继任。旧档缺证据由此没有进入受控摄理/空位，违反证据裁判。

最小建议：显式区分合法、摄理、空位、缺证据和非接管结果，消除一个 `false` 同时表达“受控无人”和“请原版处理”的歧义。补门面与补丁组合测试。此项为静态及原版调用链确认，待实机。

### F06 · P1 · 皇家氏族在 setKing 之后切换，宗子同步错过提交时机

证据：[SuccessionEffects.cs:123](../../Code/Lineage/SuccessionEffects.cs:123)、[同文件:148](../../Code/Lineage/SuccessionEffects.cs:148)、[同文件:244](../../Code/Lineage/SuccessionEffects.cs:244)、[ClanSuccessionPatch.cs:264](../../Code/Patches/ClanSuccessionPatch.cs:264)。

跨族血亲入继或领主改朝时，事务抑制原版 `trySetRoyalClan`；`setKing` postfix 此刻按旧 `royal_clan_id` 判断新王氏族，提前返回。Effects 之后改皇家氏族，但没有再次同步宗子。原版 `ClanManager.update:75` 仅在无宗子时重选，活旧宗子不会自然纠正。

最小建议：皇家氏族策略和宗子处理在同一个明确提交步骤完成，并先统一皇家例外条文（见 F12）。覆盖跨族入继、改朝及摄理同人转正的真实调用次序。静态链确认，待实机。

### F07 · P1 · 摄理不得分宗的守卫只在一个补丁，年度入口可绕过

证据：[ClanBranchSplitPatch.cs:67](../../Code/Patches/ClanBranchSplitPatch.cs:67)、[PatriarchalSystem.cs:1201](../../Code/Lineage/PatriarchalSystem.cs:1201)、[同文件:1660](../../Code/Lineage/PatriarchalSystem.cs:1660)；规范宪法 6.4.3。

任命摄理时的 setChief postfix 会拦分宗，年度脏集却直接调用 `TrySplitBranches`，共同入口没有摄理守卫。摄理氏族在后续年度仍可分宗，并以摄理者计算保留直系。

最小建议：资格守卫进入所有调用者共用的领域入口；补“任命当年和下一年度均不得分宗”用例。静态链确认，待实机。

### F08 · P1 · 战争退出与整战结束混用，补战功还覆盖卸任快照

证据：[KingdomWarPatch.cs:53](../../Code/Patches/KingdomWarPatch.cs:53)、[LineageLedger.cs:2420](../../Code/Debug/LineageLedger.cs:2420)、[同文件:2665](../../Code/Debug/LineageLedger.cs:2665)、[同文件:2707](../../Code/Debug/LineageLedger.cs:2707)。

原版 `War.removeFromWar:229` 在整战继续时也会调用单国 `madePeace/lostWar`。补丁将其传给 `RecordWarOutcome → RecordWarEnd`，提前将整战标为结束；最终结算虽可更新 WarRecord，王任的 `warIds` 已阻止先前累计胜负/伤亡修订，离战结果与最终全战结果的语义混在一起。

另外，按开战年归功是现行规则，`CreditWar` 因而可能找到已经卸任或死亡的旧王，却用收场时现国家人口与城市覆盖旧任 `endCities/endPopulation`。这违反 [LineageReport.cs:507](../../Code/Debug/LineageReport.cs:507) 的冻结承诺，可能使已定谥理由与数据分离。

最小建议：区分单国离战事实和整战闭合事实，明确各自统计口径；补战功不得刷新旧任卸任快照。补多国提前退出、跨任结束、死亡后结束、重复最终结算测试。原版及静态链确认，未实机。

### F09 · P1 · 活人退位即获谥，退位后死亡缺少冻结入口

证据：[ReignTitling.cs:321](../../Code/Debug/ReignTitling.cs:321)、[同文件:325](../../Code/Debug/ReignTitling.cs:325)、[DeathCases.cs:150](../../Tools/ledger-sim/DeathCases.cs:150)、[LineageLedgerPatch.cs:43](../../Code/Patches/LineageLedgerPatch.cs:43)。

交接时只检查尚未 finalized 就给前任定谥，没有死亡条件，现有测试明确锁定“活人有谥、deathYear=-1”。原版 `Actor.isKing:2448` 仅认现任，`Actor.die:6994` 只对现任进 `logKingDead`；退休君主以后死亡不会进入当前 `KingDeathPatch → FreezeDeath`。销毁入口只保存谱系，没有补王任死亡事实。

影响是退位者提前得到身后称谓，后来又可能永久缺最终死亡年、死因及冻结叙述。最小建议：分开任期结算与死亡定谥；死亡源头按历史登记身份取证，保留旧任国家及任期快照。补完整退位→退休→死亡生命周期测试。静态链确认，待实机。

### F10 · P2 · 宗祧“下一辈”实际允许任意下代，第五档排序也未先比距离

证据：[SuccessionKernel.cs:478](../../Code/Lineage/SuccessionKernel.cs:478)、[同文件:501](../../Code/Lineage/SuccessionKernel.cs:501)、[同文件:509](../../Code/Lineage/SuccessionKernel.cs:509)；规范 [宪法:560](../PATRIARCHAL_CONSTITUTION.md:560)、[宪法:570](../PATRIARCHAL_CONSTITUTION.md:570)。

探针 `Up2/Down4 → Chief，tier5`，证明低两辈人物可合法继任；条文限定低一辈。第五档还先比房秩、出生及成人，再比距离，顺序与条文相反。最小建议：若按现条文，使用 `Down == Up + 1`，第五档距离优先；若产品要任意下代，先订正规则与名称。现测试仅测 Up2/Down3。

### F11 · P2 · 展示与导出二次改写时间和历史国名

证据：[ChronicleWindow.cs:531](../../Code/UI/ChronicleWindow.cs:531)、[ChronicleExport.cs:1106](../../Code/Debug/ChronicleExport.cs:1106)、[同文件:789](../../Code/Debug/ChronicleExport.cs:789)、[KingdomLineageTab.cs:729](../../Code/UI/KingdomLineageTab.cs:729)；规范 [CHRONICLE_STYLE.md:51](../CHRONICLE_STYLE.md:51)。

末年事件被压到结束年减一，与“不做任何减一、同年交接各记自己的年号年”冲突。传承页另用年差计算在位长度，与含首尾年数口径不一致。城池得失事件只保留对手 id，导出从对手档案读当前名；对手后来改名会改变旧战事措辞。

最小建议：纪年、任期交模型统一产出；事件保存对手当时名称，或用完整沿革按事件时点解析。补末年死亡、同年交接、对手后续改名测试。

### F12 · P2 · 权威规范仍有冲突，部分行为无法得到唯一验收答案

| 主题 | 冲突与证据 | 建议 |
|---|---|---|
| 同朝改名 | [LineageLedger.cs:1515](../../Code/Debug/LineageLedger.cs:1515) 以 `firstName == 新名` 推断首次证据。陈→齐→陈 探针变为 `firstName=齐国, realm=齐, lastName=陈国`，违反宪法11.13.4 | 仅在确实新建朝记录时初始化起始名，不用名称相等判断；补循环改名和重载 |
| 平权路径 | [宪法:205](../PATRIARCHAL_CONSTITUTION.md:205) 禁途中换线；[KinIndex.cs:545](../../Code/Lineage/KinIndex.cs:545) 每层开放双亲。探针父→母两代被判 Direct | 明确任意双亲链或纯父/纯母链，统一条文与搜索状态 |
| 过继 | 宪法142、1279、1289行承诺同宗过继与 adopted_from_clan；211、592、959行声明不实现 | 明确本版范围；普通入族不等于正式立嗣，不得改生物父母伪造承嗣 |
| 女性立统 | 宪法640、710行禁止所有女性开国/太祖；1333行与附录C允许平权女性改朝为太祖；附录B又允许母系女性改朝 | 区分新建国家与现有国家改朝，合并最新条文并标明废止范围 |
| 皇家宗子 | 宪法534行要求独立排序后国王覆盖；1320行要求不同人时不强制同步 | 先定当前规则，再修F06和相关测试 |
| 卷次 | 宪法11.12.2要求每朝重起；[CHRONICLE_STYLE.md:157](../CHRONICLE_STYLE.md:157) 要整国连续 | 统一权威口径，再核对测试；不让测试替文档裁决 |
| 朝界与迁移 | 宪法11.12.6仍称派生朝界为唯一源，11.13.6改朝表为唯一源；11.13.7要求留空未知国号，D112/113迁移又重算 | 明确后修订覆盖旧条范围和迁移可改事实边界 |

同朝循环改名是已复现功能缺陷，应与F01一起优先修。其余规范选择不宜由审查者代替产品决定。HANDOVER另有 v10/v12、已修/待修、旧验证数字并存，CODE_MAP还残留“新内核由PatriarchalConstitution排序”“国号取族姓”等旧说明。问题已经超过零星错字：阅读不同段落可能导向不同实现。

## 二、架构与优雅性评价

### 值得保留

- `SuccessionKernel` 无游戏对象和随机副作用，输入事实、输出决定，适合确定性验证。
- 性别法、证明方向、族属方向分轴，避免把三个概念压进一个布尔值。
- 谱系保存已故中间祖先，候选活人与证明图分离；`GenealogyRepository.Normalize` 已逐边校验，不能沿用文档里的旧G7描述认定当前仍只验首节点。
- `GenealogyArchive` 收口账本世界生命周期；换世界写入隔离、身份键、死亡幂等有实际测试价值。
- 账本回归链接真实生产源码，覆盖存读、迁移、去重、默认哨兵、国家与战争独立保存；不是纯粹复制逻辑的假测试。
- Pending年度节流、分宗FIFO与预算、完整比较器、UI公共组件都在控制复杂度。

### 结构债与根因

1. **事实提取缺少契约测试。** 纯内核接受手填完整事实，生产却漏填。F02/F04是直接例子。优先补生产请求构建与收集路径测试，比增加同类纯排序用例更有效。
2. **共同入口没有收住资格守卫。** F05的bool语义和F07年度绕门说明“门面存在”不等于约束集中。让决策结果可区分，入口统一验证。
3. **事务名字强于实际保证。** Effects清理了事务标记，但法统、国名、皇家氏族、宗子及账本由多个同步回调依次写；F06暴露中途状态。需要明确提交次序和提交后不变量，不能仅靠全局事务id表示原子性。
4. **历史实体缺稳定身份，派生视图反过来补事实。** 王任靠列表位置找朝，导致F01；[PolitiesOf:1637](../../Code/Debug/LineageLedger.cs:1637) 调 `EnsureDynasties`，查询也可建朝、回填流水。探针清朝表后读一次从0→1且 inferred=true。正常已迁移档的ClearLegacy通常幂等，不能说每次打开窗口都会损档；但迁移应在显式加载阶段，查询应只读。
5. **性能证明只覆盖内核。** [PatriarchalSystem.cs:1178](../../Code/Lineage/PatriarchalSystem.cs:1178) 维护每族调用全世界CountMembers，为 O(氏族数×活人数)；宗祧与摄理再次各扫成员，王位请求还无条件建择贤池。[KernelBenchSim.cs:39](../../Tools/sim/KernelBenchSim.cs:39) 的0.043ms只计预构造请求SelectKing。未证明卡顿，但不能据此声称生产继承性能已验。
6. **双轨有明确开关，仍有漂移成本。** Legacy不是全部死代码，不能机械删除；当前生产王位已走SelectKing，也不能把旧排序器所有缺陷都报成生产故障。应先界定回退用途、契约和退役条件，再决定是否保留。
7. **架构门禁范围有限。** [check-lineage-architecture.ps1:62](../../Tools/scripts/check-lineage-architecture.ps1:62) 等规则主要扫描禁用符号与入口；它不证明事务顺序、只读查询无间接副作用、历史实体对应或完整依赖图。0违例是有价值的局部守门结果，不能替代架构审查。

## 三、历史与写实比较

**适合定位为借鉴中国礼制与王朝政治的架空规则系统。** 先秦礼学的宗、服制、为人后，与秦汉以后皇位选立、地方宗族组织、战争口号之间存在时代与制度差异，不能合称一套跨时代统一制度。

本次在线核验未完成：WebSearch服务不支持，WebFetch对相关站点出现超时/TLS错误。下列短引按通行本文字列出，URL为待核查入口，未标作已读取网页。正式发布历史说明前仍需复核版本与上下文。

| 设定 | 历史比较与判断 | 最小调整 |
|---|---|---|
| 嫡庶与首位伴侣 | 《公羊传·隐公元年》“立適以長不以賢，立子以貴不以長”是经学规范解释，不能推出首位伴侣永为正妻是历代共同制度。首婚约定为用户明示简化 | 保留玩法，注明用首位正式伴侣替代复杂婚姻身份；F04仍须修 |
| 承重与王位 | 《礼记·丧服小记》“庶子不祭祖者，明其宗也”涉及祭祀宗统；承重服制、宗祧承接、皇位代表继承需分别讨论，不能据一条礼文声称历朝均如此 | 写“借鉴嫡长房代表原则”；按本项目宪法修F03 |
| 宗祧与过继 | 《礼记·大传》“别子为祖，继别为宗，继祢者为小宗”；《仪礼·丧服》传有“同宗则可为之后”。为人后具有礼法身份意义，生物父子、入族与承嗣不同 | 若本版无正式立嗣，去掉执行承诺；若以后加入，另建法律亲属关系 |
| 五服与五世迁宗 | 《礼记·大传》“有百世不迁之宗，有五世则迁之宗”；五服是斩衰、齐衰、大功、小功、缌麻等服制，不能直接等同固定始祖第五世自动分建组织 | 宪法8.5.1已承认简化，算法无需为历史而改；说明用“五世分支，本模组简化五服” |
| 母系、精灵平权、女性立统 | 母系和平权是架空法度，不能用中国父系礼制替精灵裁决；武则天改唐为周足以反驳“历史上女性绝不建新政权”的绝对表述 | 明确为世界观约束，统一女性新建国家/改朝例外；解决平权路径规范冲突 |
| 绝嗣改朝、清君侧 | 文帝由代王入继、宣帝以武帝曾孙入继，说明直系继承受阻不必改朝。七国之乱以诛晁错为名，发生时景帝与皇族仍在，清君侧非绝嗣专属流程 | 保留用户选择的概率与争位玩法，用“借用讨奸与争位旗号”解释；保留“声言”以区分宣称与认可 |

《礼记》《仪礼》主要提供先秦至汉代传承、编定的礼学规范；《汉书》是东汉编纂西汉政治史材料，不能直接推广全部后世。《旧唐书》成于十世纪，其则天本纪记七世纪武周事。

save14的1/13包含触发资格差异，也不足以单独证明25%随机实现错误；用户已选择70%/85%是玩法决定，本报告不建议借历史审查擅改概率。

待核查入口：

- [《礼记·大传》](https://ctext.org/liji/da-zhuan/zh)
- [《礼记·丧服小记》](https://ctext.org/liji/sang-fu-xiao-ji/zh)
- [《仪礼·丧服》](https://ctext.org/yili/sang-fu/zh)
- [《公羊传·隐公元年》](https://zh.wikisource.org/wiki/春秋公羊傳/隱公)
- [《汉书·文帝纪》](https://zh.wikisource.org/wiki/漢書/卷004)
- [《汉书·宣帝纪》](https://zh.wikisource.org/wiki/漢書/卷008)
- [《汉书·爰盎晁错传》](https://zh.wikisource.org/wiki/漢書/卷049)
- [《旧唐书·则天皇后本纪》](https://zh.wikisource.org/wiki/舊唐書/卷6)

## 四、验证与证据边界

本次实际执行：

```text
dotnet run --project Tools/sim/SuccessionSim.csproj -c Release --nologo -v q
结果：通过1098，失败0

powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-ledger.ps1
RESULT 149 cases, 2681 assertions, 0 failures
CLEANUP PASS owned GUID directory removed

powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scripts/check-lineage-architecture.ps1
architecture check: OK (0 violations)
```

隔离探针位于仓库外临时目录 `C:/Users/lz/AppData/Local/Temp/chinesename-review-probe-3EJmGfga/`，引用上述编译的SuccessionSim并反射LedgerSim，无真实存档读写。运行 `dotnet run --project <该目录>/ReviewProbe.csproj --nologo -v q` 得到：

```text
承重: king=11, tier=1, expected=12
承重: chief=11, tier=1, expected=12
宗祧低两代: outcome=Chief, chief=30, tier=5, expected=not legal Chief
后代遍历: depth0=0, depthMinus1=2
平权换线: Direct, path=1,2,3; constitution forbids switching
循环改名: firstName=齐国, realm=齐, lastName=陈国; expected firstName=陈国,realm=陈
查询前 dynasties=0
查询后 dynasties=1, inferred=True
裁剪旧朝流水: first dynasty lastKingName=齐王2; expected missing, not 齐王2
裁剪旧朝流水: epochs=1, index=1, startYear=200; actual dynasty index=2
前朝国史: reigns=2; expected0, got current dynasty kings
裁剪后回填: first retained realm=陈; expected齐
```

这是针对被测函数的反例，不等同整套玩家世界实机。探针手工构造裁剪后的有效保留状态，没有重演400次即位；回填探针直接调现有迁移函数，没有声称完整存读链已实测。

原版行为经 `vanilla.py show/callers` 等核对，包括setKing/trySetRoyalClan、Clan选宗子与年度更新、Actor死亡、War单国离战。主审再次直接核对了War.removeFromWar和ClanManager.update原始输出。

验证缺口：

- sim不链接生产PatriarchalSystem、SuccessionEffects、ContextResolver或Harmony。
- ledger-sim排除补丁及DeathFacts；KinUtils为替身，战争立场桩只按主攻主守，不能覆盖原版参战集合。
- 本次未跑整树构建、资源、命名质量、全量run-checks；未改运行时代码，这些检查不能证明已发现的行为反例。
- 未进入真实游戏验证Harmony顺序、分宗后的对象状态、战争效果、UI输入及真实存档迁移。
- `DeathFacts.FindWar`只比较isAttacker异或而未证明凶手参战，存在第三国凶手被误归战殁的静态风险；internal访问另需真实加载验证，未列为已复现实机异常。
- 没有穷尽所有命名代码和资源；根目录既有审查报告未作为本次结论依据。

## 五、推荐处理顺序

1. 先补历史数据反例并修F01和循环改名，避免后续保存继续固化错误。涉及旧档必须显式迁移、保留原件。
2. 统一承重效力与当前宗祧条文，再修F02/F03/F04/F10；优先测生产事实收集，不只增加手填内核用例。
3. 收口宗祧结果类型、摄理守卫、皇家策略提交步骤，处理F05/F06/F07，并验证真实Harmony顺序。
4. 分离战争退出/结束、任期结算/死亡，处理F08/F09；统一展示纪年与历史名称，处理F11。
5. 将有效修订合并进权威正文、标旧段废止范围；再处理成员分组复用与生产基准，最后评估Legacy退役。无需先大规模改目录或拆文件。

这是修复建议顺序，不表示本轮已经实施。当前业务源码和权威规则未由本轮修改；新增审查交付物及任务/IDC元数据，验证工具产生了本地bin/obj和临时目录。

学习检查返回due。本轮只提出一个待人工处置的候选：将“测试经过生产事实提取与共同入口”合并到已有证据先行规则，依据F02/F04/F07及现有门禁盲区；尚未修改长期指导、Skill或测试，也未代替用户接受该候选。
