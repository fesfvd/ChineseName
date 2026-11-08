> **已归档（2026-11-08）**：历史资料，不据此实现。现行规则见 `docs/PATRIARCHAL_CONSTITUTION.md`，当前状态见 `docs/HANDOVER.md`，工程规矩见 `AGENTS.md`。

WorldBox「一米_中文名」宗法 / 继承内核重写方案
0. 方案结论
这次不能继续在现有 getKingFromRoyalClan、getKingFromLeaders、veto_female_king 上叠加判断。当前问题不是缺一条性别条件，而是原版引擎仍然拥有最终决定权：

原版有至少一条单城国旁路，完全绕过两个选人入口；
模组的 prefix 选不出人时主动放行原版；
postfix veto 只会把结果置空，不会产生替代结果；
setKing() 会自动改皇族氏族；
宗祧、王位、法统、账本分别写入，彼此没有事务边界；
候选池依赖脏缓存；
谱系证明和子女查询重复扫描；
旧档没有“一生一次即位”和可靠王朝锚点。
因此，本方案采用：


text
事件采集
   ↓
KinIndex / GenealogyArchive
   ↓
SuccessionKernel（纯规则）
   ↓
SuccessionPlan（只读事务计划）
   ↓
SuccessionEffects（唯一写世界）
   ↓
LedgerEvent
   ↓
SuccessionViewModel
   ↓
王国、宗子、世系、家谱、本纪五窗
核心原则是：

Harmony patch 只负责截获引擎事件；
纯内核只负责决定；
Effects 只负责写世界；
Ledger 只负责记录；
UI 只负责展示。

这样做比“再补一个 veto”更好，因为它解决的是决策权、数据事实、状态迁移和写入副作用四个根问题，而不是只堵住某一条表现路径。

1. 规则优先级与冲突裁决
1.1 规则优先级
本方案采用以下优先级：

本次用户明确裁决；
PATRIARCHAL_CONSTITUTION.md 中与用户裁决不冲突的条文；
DESIGN_LINEAGE_KERNEL.md 中的架构思想；
SUCCESSION_SPEC.md、AGENTS.md 中仍然有效的工程约定；
当前生产代码只作为事实证据，不作为规则来源。
原因是宪法文档自己声明“规则唯一规范源”，而用户本次又明确修改了部分宪法语义。不能一边按新要求实现，一边继续把旧条文当第二套规则。

1.2 本次采用的规则
项目	规则
非平等种族王位	只传本法度性别；默认父系为男性
精灵	Equal，男女均可正常继承
宗子	非平等种族只传男性；精灵男女皆可
幼主	合法子女优先于旁支成年人；只记录辅政，不实现真实摄政权
嫡庶	父/母必须是前任，另一亲长必须是前任首次确立的 primary_partner_id
无嗣	不销毁王国；优先选择本国男性领主建立新朝并改国号
女性临时执政	仅在本国存活人口中完全不存在男性时允许
临时执政	不改 Founder、不改皇家氏族、不写作正常王朝继承
自动复辟	禁止
一生一次即位	同一人不得再次获得正常王位；读档恢复不算新即位
国王与宗子	两套独立选人器，可以不是同一个人
分宗	事件驱动，禁止读 Clan.units 作为成员真相
性能	每帧零继承工作，事件触发，低频只做一致性维护
1.3 必须同步修订的旧条文
以下内容与本次规则冲突，未来实现前必须在文档层标记废止或修订：

宪法 5.4.3、7.7.3、9.5.1 的“无城主时王国可以灭亡”；
宪法 4.4、9.1–9.4 中与本次女性临时执政条件不一致的异性继承规则；
SUCCESSION_SPEC.md:19 将候选池限定为 Clan.units；
AGENTS.md:98–104 中“选不出人回退原版”的不变量；
AGENTS.md:80–90 中把 ExtinctionFinder 女系后代和原版裂国当作生产路径的说明。
不先处理这些冲突，后续代码会出现“代码只允许一个结果，文档又允许另一个结果”的漂移。

2. 已确认的现状和根因
2.1 原版选人入口不是完整接管点
反编译 Assembly-CSharp-Publicized.dll 得到的 KingdomBehCheckKing.execute 逻辑为：


text
无王
  ↓
clearKingData()
  ↓
有 royal_clan_id？
  ├─ 是：findKingFromRoyalClan()
  │       ├─ 找到：setKing()
  │       └─ 找不到：
  │           ├─ 单城：capital.removeLeader(); setKing(capital.leader)
  │           └─ 多城：checkKingdomChaos() → makeOwnKingdom()
  └─ 否：getKingFromLeaders()
这直接证明：

只 patch getKingFromRoyalClan 会漏单城旁路；
只 patch getKingFromLeaders 也不够；
多城失败会引擎裂国；
单城失败会女城主直接登王。
当前 KingdomSuccessionPatch.cs:25–39 只接了两个工具方法，并在 execute 上做 postfix；这不是最终接管。

2.2 当前 veto 为什么必然空转
KingdomSuccessionPatch.cs:97–109 的行为是：


text
原版已经选出女性
  ↓
postfix 把 __result = null
  ↓
调用方重新处理 null
  ↓
单城走 capital.leader
多城走裂国或其他原版路径
它没有产生一个新的合法候选，因此日志中出现同一女性被反复否决 301 次并不奇怪。

这不是日志问题，而是控制流问题。

2.3 setKing() 不是安全的最终裁决点
反编译确认 Kingdom.setKing() 会：

写入 king；
设置王者职业；
更新王位流水；
更新幸福度；
调用 trySetRoyalClan()。
所以如果在 setKing postfix 里发现女性或错误候选，已经发生了：

原版王位记录；
皇家氏族可能变更；
王位流水可能已经追加；
后续系统可能已经看到新王。
因此 setKing 只能作为最终安全闸门和受控写入点，不能作为主要继承算法。

2.4 候选池错误
当前实现同时存在以下问题：

SuccessionTool.getKingFromRoyalClan() 只读 Clan.units；
PatriarchalSystem.CollectCandidates() 在部分路径扫描全图活人；
FindBranchCandidate() 在 PatriarchalSystem.cs:812–816 直接读 pClan.units；
宪法 8.1.4 已明确 Clan.units 是脏缓存；
日志 89 次均显示成员数 1。
因此“把分宗阈值从六世改成五世”不能解决零分宗。真正的问题是输入集合为空或不可信。

2.5 性能根因
当前谱系热路径包含：

KinshipCore.TryGetChildIds() 对全部节点线性扫描；
GenealogyRepository.Prove() 每次对根和候选各做祖先闭包；
LegalChildren() 对每个子节点再次 Prove()；
GenealogyArchive.Repository 每次访问都 new；
继承候选可能全图遍历。
N=2000 时，单次继承可达到百万级甚至千万级字典操作，并且发生在 Unity 主线程。

3. 目标数据模型
3.1 KinNode：谱系事实
现有 KinNode 已有：

id；
father；
mother；
birth；
generation；
alive；
parent1/parent2；
deathYear。
但还需要把以下事实纳入统一证据模型：

字段	作用
birth_order	全部子女统一出生序，不再只用 son/daughter index
primary_partner_at_birth	出生时首位正式伴侣
line_descent_law	父系、母系、双系
line_clan_law	随父、随母、平权族属
line_evidence_version	证明语义版本
evidence_quality	Confirmed / Estimated / Unknown / Conflicted
parent_epoch	父母关系变更版本
alive_epoch	生死变化版本
缺少证据时不能用姓氏、氏族、同城或全局 generation 补血统。

3.2 KinIndex：唯一查询事实
KinIndex 不是第二套规则，而是现有谱系事实的高效索引。

至少包含：


text
children_by_father[parentId] → child ids
children_by_mother[parentId] → child ids
legal_children[parentId, descentLaw] → child ids
living_by_kingdom[kingdomId] → actor ids
male_living_by_kingdom[kingdomId] → actor ids
leaders_by_kingdom[kingdomId] → actor ids
clan_members_by_provenance[clanId] → actor ids
descendants_by_root[rootId] → indexed nodes / epoch
重要原则：

Clan.units 只能作为引擎缓存，不作为真相；
族属依据谱系证明和族属法度；
死者节点保留，死者永不进入候选，但其后代可以承重；
所有索引由事件增量更新。
3.3 王朝锚点
不能把“上一位执行 setKing 的人”自动当作合法血统根。

定义：


text
DynasticAnchor
- DynastyId
- FounderId
- LastLawfulKingId
- LastLawfulKingFatherId
- LastLawfulKingMotherId
- LastLawfulKingPartnerId
- GenderLaw
- DescentLaw
- EvidenceVersion
- Epoch
规则：

正常 Dynastic 继承更新锚点；
Provisional 不更新锚点；
改朝时结束旧锚点，建立新锚点；
旧档无法证明合法锚点时，标记 Unknown，不得猜一个 Founder。
3.4 法统状态
法统只允许：


text
None
Provisional
Dynastic
此外可以有迁移标记，但不能增加第四种法统：


text
LegacyObservedMismatch
MigrationPartial
SuccessionPending
这些是数据质量和执行状态，不是新的礼制状态。

3.5 一生一次即位
当前 DataS 没有 reigned_ids，需要增加持久化集合。

集合内容：

正常 Dynastic 即位；
改朝新 Founder 即位；
不包括读档恢复；
不包括 Provisional 临时执政；
不包括宗子任职。
建议采用账本事件作为主来源、DataS 作为快速排除缓存：


text
reigned_ids:
  - 事务提交时追加
  - 读档时从 ledger 重建并校验
  - 选人时先排除
  - 旧档不完整时标记 Partial
为什么不能只读 past_rulers：

原版 past_rulers 有数量上限；
当前账本和 UI 记录可能只保留可见历史；
旧档可能没有完整 accession 事件。
4. 纯规则内核
4.1 SuccessionKernel 的职责
它只接受纯数据：


text
SelectKing(SuccessionRequest) → SuccessionDecision
SelectChief(ChiefshipRequest) → ChiefDecision
DecideBranchSplit(BranchSplitRequest) → BranchDecision
DecideFounding(FoundingRequest) → FoundingDecision
TransitionPolity(PolityState, SuccessionDecision) → PolityTransition
禁止依赖：

Actor；
Kingdom；
Clan；
World.world；
Unity；
随机数；
当前时间；
last_king_* 快照；
Clan.units。
理由是纯规则一旦依赖游戏对象，就无法可靠做：

属性测试；
旧档差分；
确定性验证；
性能基准；
存档迁移。
4.2 王位排序
候选排序固定为：


text
性别法度过滤
→ 真实亲疏档位
→ 嫡庶 / 房秩 / 支向
→ 统一出生序
→ Adult
→ 证明距离
→ id
非平等种族：

正常阶段只收本法度性别；
女性不进入正常男系王位档；
若本国完全没有男性，才进入女性 Provisional 逻辑。
精灵：

男女都进入正常档；
女性不是临时执政；
仍不能凭女性身份成为新朝 Founder，除非用户另行修改开国规则。
4.3 嫡庶
嫡出需要同时验证：


text
candidate.father == previous
或 candidate.mother == previous
并且另一亲长 == previous.primary_partner_id
并且出生时 primary_partner_id 证据有效
如果 primary_partner_id 缺失：

不猜嫡出；
所有合法子女进入“其余子”排序；
日志写 EVIDENCE_INCOMPLETE。
这样修正 LineageRanker.cs:20–25 当前只检查另一亲长的 bug。

4.4 幼主
幼主不进入“无嗣”分支。

排序上：


text
合法嫡子 > 合法庶子 > 直系后代 > 旁支成年人
Adult 只能是同档次级键，不能在排序开始时过滤掉幼主。

即位后只记录：


text
regent_id
regent_reason
regent_kind = ClanElder / Mother / RecordedCounsel
不改变：

王位归属；
行政权；
Kingdom.king；
战争和外交行为。
原因是游戏没有真实的辅政机制。模拟一个“摄政王”会产生 UI 说法和引擎行为不一致的问题。

5. 无嗣、改朝与女性临时执政
5.1 严格流程
第一步：正常血统候选
寻找合法本法度性别候选：


text
嫡子
→ 其余子
→ 直系承重
→ 兄弟
→ 兄弟之子
→ 同代堂亲
→ 其他同线宗亲
所有候选都必须：

活着；
在本国；
不是前任；
不在 reigned_ids；
证明不是 Unknown；
满足本法度性别。
第二步：男性领主改朝
如果没有合法男性血亲，但本国有男性城市领主：

选出确定性的男性领主；
结束旧 Dynasty；
保留王国实体、城市、外交和人口；
新领主成为新 Dynasty Founder；
更新 royal_clan_id；
改国号；
Ledger 记录“绝嗣改朝”，不是正常继承。
不使用原版 attributeDice 作为唯一规则，因为它包含随机或不可解释的属性竞争，不满足宗法确定性。

建议领主排序：


text
本国存活城市领主
→ 非当前王
→ 非已即位者
→ 资格稳定排序
→ 统一出生序
→ id
如果需要“最强领主”表现，可以把属性分数作为最后一个已封装、可测试的稳定键，但不能直接让原版骰子决定。

第三步：全国无男性时女性 Provisional
“全国无男性”定义为：

当前王国所有存活文明成员中，男性数量为零；不是“没有男性继承人”，也不是“没有男性城主”。

若存在女性城市领主：

女性可作为 Provisional；
不写新 Founder；
不改皇家氏族；
不更新 DynasticAnchor；
不进入正常王朝流水；
本纪使用“临时执政”文案。
若全国无男性且没有任何女性领主：

保留王国实体；
进入 SuccessionPending；
不让原版裂国；
在出生、迁入、城市领主变化等事件时重试。
这样才真正满足“不销毁王国”和“只有全国无男性才允许女性临时执政”。

5.2 为什么不让女性直接继承
因为在本设计中：

女性临时执政和正常王朝继承是两个不同状态；
女性不能提供父系王朝锚点；
如果将女性直接写成 Dynastic，下一代父系证明会把她的子女错误接入旧朝；
当前日志已经证明女性一旦进入锚点链，后续会形成连续女性继承。
因此女性临时执政不是“降低排序级别”，而是另一种法统状态。

6. 法统状态机

text
None
 ├─ 男性合法开国 → Dynastic
 └─ 受规则允许的临时持有人 → Provisional
Dynastic
 ├─ 合法本法度性别血亲继承 → Dynastic
 ├─ 男性领主无嗣改朝 → Dynastic（新 Founder）
 └─ 全国无男性、女性临时执政 → Provisional
Provisional
 ├─ 合法旧朝血亲出现 → Dynastic（验证与 Founder 的证明关系）
 ├─ 临时持有人更替 → Provisional
 └─ 男性领主改朝 → Dynastic（新 Founder）
任意状态
 └─ 外部引擎确认王国实体已灭亡 → None
限制：

Provisional 永远不能直接写 Founder；
Provisional 不能改 royal_clan_id；
新男性领主改朝不能被账本标记为自动复辟；
旧朝后裔只有在新规则的血缘和候选条件下重新证明，不能凭姓氏恢复；
ApplyProvisionalHeir 不能只检查性别，必须证明与旧 Founder 的合法谱系关系。
当前 PolityStateMachine.cs:133–144 只检查同性别和 Founder 是否存在，不足以恢复 Dynastic，必须重写为证据判定。

7. Effects：唯一写世界的事务层
7.1 为什么必须有 Effects
当前问题之一是：

Kingdom.setKing 写一部分；
LineageLedgerPatch 再写一部分；
KingdomSuccessionPatch.on_set_king 再写一部分；
trySetRoyalClan 继续隐式写一部分；
LineageReport 最后猜测这些字段的意义。
结果就是“游戏里是临时执政，账本里却是正常国王”。

Effects 将所有写入收成一个计划：


text
SuccessionPlan
- oldKingId
- newKingId
- decisionKind
- dynastyTransition
- royalClanPolicy
- anchorPolicy
- ledgerEvents
- kingdomNameChange
- chiefChange
- reportMetadata
只有 SuccessionEffects.Commit() 能执行。

7.2 trySetRoyalClan() 的处理
由于原版 setKing() 内部自动调用 trySetRoyalClan()，必须增加受控策略：

情况	皇家氏族处理
同一 Dynasty 的合法血亲继承	按计划保留或迁移，不能由原版自动决定
男性领主改朝	明确写新王合法氏族
女性 Provisional	保留旧 royal_clan_id
读档恢复	不产生新迁移
无氏族国王	保留无族状态，等待后续立族事务
实现上应对 Kingdom.trySetRoyalClan 加受控 Harmony 适配，或由 setKing 事务标志暂时禁止原版副作用，然后由 Effects 显式写入计划结果。

重点不是“完全禁止原版方法”，而是禁止它在不知情的情况下决定法统。

8. Harmony 接管设计
8.1 第一接管点：KingdomBehCheckKing.execute
这是最重要的 patch。

prefix 逻辑：


text
如果 kingdom 有活王：
    放行原版
如果 kingdom 无王且不是读档恢复：
    调用 LineageFacade.DecideSuccession()
    调用 SuccessionEffects.Commit()
    返回 false，阻止原版 execute
如果决策暂时无法提交：
    保留王国
    写 SuccessionPending
    返回 false，阻止原版裂国/单城旁路
为什么优先 patch 这里：

覆盖单城直接 setKing；
覆盖多城 checkKingdomChaos；
覆盖皇族和无皇族两条原版分支；
让原版不能在模组失败后继续做一次未经审查的决定。
8.2 第二接管点：两个 SuccessionTool 入口
继续 patch：

SuccessionTool.getKingFromRoyalClan
SuccessionTool.getKingFromLeaders
但它们变成适配器，而不是最终决策器：

直接调用它们的原版路径可以获得内核结果；
内核没有结果时返回受控 null，同时标记决策状态；
不再通过原版排序恢复任意候选。
8.3 第三接管点：Kingdom.setKing
用途不是选人，而是安全保护：

允许 Effects 事务内的 setKing；
允许 pFromLoad=true 的读档恢复；
阻止未经授权的女性正常继位；
阻止 reigned_ids 中的人再次正常即位；
阻止 Provisional 写入 Founder；
记录非法调用来源。
如果 setKing 被外部系统直接调用，不能简单把 __result 设空后让引擎继续；应把调用标记为 UnauthorizedSuccession，阻止本次写入，并安排下一次受控继承事件。

8.4 宗祧入口
同样接管：

Clan.getNextChief
Clan.setChief
皇家氏族同步路径
ClanBranchSplitPatch 的 setChief 后置触发
宗子选择必须调用 SelectChief()，不能把王位选择器直接复用。

非平等种族没有合法男性宗子时：

不把女性写为合法宗子；
进入 NoChief；
记录原因；
不触发分宗；
有合法男性出现后重新选。
精灵则正常允许女性宗子。

9. 分宗设计
9.1 候选池
分宗候选从：


text
KinIndex 的始祖合法后代
中取得，然后过滤：

成年；
存活；
属于原族的有效族籍；
证明是始祖合法单线后代；
满五世；
不在宗子直系；
性别符合小宗始祖规则；
新宗名额未满。
不能直接使用 pClan.units。

9.2 触发机制
事件触发：

宗子更替；
成员成年；
成员死亡；
建族；
族属变化；
谱系证据修复；
旧档迁移完成。
事件只把 clan id 放入 dirty_clans。

每个游戏年处理 dirty queue，不是每帧扫描。每族最多处理一支，避免一次宗子更替造成大量迁移。

低频兜底建议：

每 20 个游戏年做一次一致性维护；
只处理标记异常或近期活动氏族；
不在兜底中重算全世界全部证明；
超预算时分批跨多个游戏 tick 完成。
这比“每五年全扫”更高效，也比“完全没有兜底”更稳健。

10. 性能设计
设：

N：相关谱系节点数；
C：候选数；
D：平均谱系深度；
K：单族成员数。
操作	当前	新方案
找子女	O(N)	O(1)+O(k)
单次证明	两次祖先构建，近似 O(N)	缓存后 O(D)
合法后代	多次重复 Prove	O(V+E)
继承候选	全图 + 每人证明	索引候选 + O(C·D)
分宗候选	Clan.units 不可靠	O(K·D)
Repository	每次 new	graph epoch 内复用
每帧	可能触发全图工作	0
N=2000、D≈20 时：

当前最坏可能是数百万到千万级字典操作；
新方案约为 2000×20 的证明步，再加候选排序；
实际由于 KinIndex 预筛，通常只处理相关候选。
缓存键：


text
worldId
graphEpoch
rootId
candidateId
descentLaw
evidenceVersion
parentEpoch
失效条件：

父母关系改变；
证据版本改变；
新节点加入；
世界切换；
法度上下文改变；
角色死亡只使资格缓存失效，不删除谱系节点。
11. 旧档迁移
11.1 冷启动顺序
第一步：读取账本
读取：


text
cn_lineage_ledger.json
现有账本 DTO 版本为 6，包含谱系节点、法理上下文和王国账本。

第二步：合并在世角色
从 Actor 的：

father；
mother；
primary partner；
性别；
kingdom；
alive；
generation；
补入或校验 KinGraph。

活人与账本父母冲突：

不选择其中一个；
标 Conflicted；
关系降级为 Unknown；
写迁移日志。
第三步：恢复法统
来源优先级：

明确的持久化 polity 字段；
ledger accession 记录；
当前国王；
past_rulers 仅作补充。
没有 Founder：

标记“太祖不可考”；
不从现任国王或姓氏伪造 Founder。
第四步：恢复 reigned_ids
从：

ledger accession 记录；
当前王位历史；
past_rulers；
现任国王；
取并集。

由于 past_rulers 有数量上限，无法证明完整集合时写：


text
migration_quality = Partial
已知曾经即位者不再允许二次即位；未知历史人物不能声称已经恢复完整。

第五步：恢复锚点
选择最近一条有完整证据、符合法度的正常 Dynasty accession 作为 DynasticAnchor。

如果当前国王是旧档中的女性或临时状态：

不删除历史；
不把她重新解释为正常王朝 Founder；
记录 LegacyObservedMismatch；
下一次继承从最后可信锚点重新计算。
11.2 幂等性
迁移必须满足：


text
同一存档加载两次
= 相同 KinIndex
= 相同法统
= 相同 reigned_ids
= 相同 ledger
= 不新增 accession 事件
写入新 schema 前保留旧 JSON；迁移失败不得删除旧账本。

12. Ledger 与 ViewModel
12.1 Ledger 事件
至少增加：

事件	说明
LawfulAccession	正常继承
DynastyFounded	开国或改朝
ProvisionalStarted	临时执政开始
ProvisionalChanged	临时持有人变化
DynastyEnded	旧朝结束
ChiefAccession	合法宗子更替
NoChief	无合法宗子
BranchSplit	分宗
MigrationWarning	旧档证据不足或冲突
每个事件带：

前任 id；
新任 id；
法度；
档位；
嫡庶；
证明路径；
evidence quality；
是否旧档；
是否 Provisional；
transaction id。
12.2 统一 ViewModel
五个窗口不能分别读取 Actor、Clan、ledger 并自行推导。

统一输出：


text
LineageViewModel
- KingdomSummary
- DynastyRows
- ChiefRows
- SuccessionAuditRows
- GenealogyNodes
- GenealogyEdges
- ReignEvents
- EvidenceExplanations
- MigrationWarnings
UI 不再决定：

谁是合法宗子；
谁是临时执政；
哪一位是嫡出；
是否发生改朝；
是否是复辟。
UI 只展示内核已决定的状态。

13. 测试方案
13.1 纯规则属性
必须验证：

同一输入永远同一结果；
非平等法度不选违禁性别；
Equal 法度男女都能正常继承；
嫡次子压庶长子；
幼子压旁支成年人；
长房承重孙压次房后代；
Unknown 不得进入血亲档；
前任本人永不入选；
已即位者不可再次正常即位；
Provisional 不覆盖 DynasticAnchor；
Provisional 不写 Founder；
改朝必须结束旧朝并写新 Founder；
改朝不销毁王国；
女性临时执政只有在全国无男性时成立；
女性临时执政不能改变皇家氏族；
宗子和国王可以不同；
分宗不迁移宗子直系；
缺始祖证据时不得强行分宗。
13.2 旧实现差分
旧实现只用于对照，不作为正确答案。

允许差异：

旧实现选出女性，内核拒绝；
旧实现把所有异性压到第八档，内核保留真实档位；
旧实现重复选同一人，内核排除；
旧实现按脏缓存分宗，内核按谱系索引；
旧实现把临时王写成正统，内核分离。
13.3 实机日志断言
完成 P3 后必须满足：

[CN_Lineage] 否决原版人选 为 0；
原版 checkKingdomChaos 不再因本模组继承失败触发；
单城国不会直接将女性城主写成正常王；
Provisional 不更新 dynasty anchor；
Provisional 不改 royal clan；
每次继位只有一个 transaction id；
同一人第二次正常即位被拒绝；
改朝必有国号变更和 DynastyEnded + DynastyFounded；
分宗日志能显示候选来源和失败原因。
14. 分期实施与回滚
P0：规则封版
内容：

修订宪法冲突；
修订 AGENTS.md 的旧回退规则；
明确女性 Provisional 条件；
明确男性领主改朝排序；
明确没有男性也没有领主时的 SuccessionPending。
验收：文档只有一套规则。

P1：索引和证据层
内容：

KinIndex；
children adjacency；
birth order；
evidence quality；
repository epoch 缓存；
NormalizeProof 完整路径校验。
验收：旧实现仍可运行，新旧结果可对拍。

回滚：只关闭新索引读取，保留索引数据。

P2：纯规则 Kernel
内容：

七档王位；
独立宗祧；
嫡庶修复；
房秩和承重；
reigned_ids；
法统状态机；
改朝计划。
验收：Tools/sim 全绿。

回滚：不接 Harmony，只使用纯测试程序集。

P3：王位接管
内容：

接管 KingdomBehCheckKing.execute 无王分支；
两个 SuccessionTool 作为适配器；
setKing 安全闸门；
trySetRoyalClan 受控；
删除女性 veto 的最终决策职责。
验收：单城、多城、无皇族、旧皇家氏族、读档均实机通过。

这是最高风险阶段，失败时可以关闭总接管开关，但不能只回滚到“女性 veto 继续空转”的半状态。

P4：宗祧与分宗
内容：

Clan.getNextChief 接入独立 Kernel；
禁止女系非平等种族成为合法宗子；
分宗改用 KinIndex；
dirty queue；
低频一致性维护。
验收：1012 人氏族可以生成分宗树；无男性时不伪造女性宗子。

P5：Ledger 和 ViewModel
内容：

统一 accession 记录；
删除重复 setKing 记录；
统一五窗数据来源；
显示正常王、改朝、临时执政、无宗子。
验收：历史记录数量、状态、证据和 UI 一致。

P6：UI 与性能验收
内容：

原版 KeyValueField 风格；
字号按用户要求不大于原版；
家谱 viewport、裁剪、平移；
本纪设计尺度；
1080p 与手机竖屏测试；
N=2000 性能基准。
D62–D70 的 UI 改动可保留，但不能继续依赖 D62 的女性 veto、D63 的摄理混排或 D64 的 Clan.units 候选池。

15. 风险清单
风险	缓解
D1 单城旁路	接管 execute，不只接两个 picker
D2 无嗣终局冲突	P0 先修规则，再写状态机
D3 女性三路径	单一 Kernel、锚点不受 Provisional 污染
D4 旧档缺证据	Unknown、Partial、幂等迁移
D5 性能	增量索引、epoch 缓存、事件驱动
D6 幼主	只记录辅政，不伪造真实摄政机制
D7 复辟	持久化 reigned_ids，旧档标 Partial
D8 文档漂移	静态守门，禁止旧规则回流
D9 UI 耦合	ViewModel 统一输出，UI 不做礼制判断
D10 脏数据与触发	dirty queue + 低频一致性维护，永不把 Clan.units 当事实
16. 最终建议
真正可执行的顺序不是：


text
继续修 veto
→ 再修城主性别
→ 再修日志
→ 再修 UI
而是：


text
先封版规则
→ 夺回无王流程的控制权
→ 建立谱系事实索引
→ 纯函数决定继承
→ 事务统一写世界
→ 账本和 UI 只读结果
原因是当前所有症状都来自同一个架构缺陷：

模组知道自己想要什么，但没有成为世界状态的唯一写入者。

只要原版仍能在模组返回空值后自行选人，任何性别过滤、锚点修复或 UI 修正都只能是局部缓解。完成 execute 级接管、KinIndex、SuccessionKernel 和 Effects 四件事后，女性连续继承、单城漏接、脏缓存分宗、临时状态污染账本和重复即位才会同时失去产生条件。