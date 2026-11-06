# 宗法宪法顶层整合实施计划

> **REQUIRED SUB-SKILL:** Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task.

> **规则基线（2026-11-04）**：礼制条文的唯一规范源是 [`docs/PATRIARCHAL_CONSTITUTION.md`](../../PATRIARCHAL_CONSTITUTION.md)（v1.0）。本计划的契约与任务必须服从该宪法；两者冲突时以宪法为准，并回改本计划。Task 1–2 已落盘的契约是宪法 1.0 的代码投影，不是另一套规则。

**Goal:** 将王位、宗祧、开国、立族、收族、分宗、谱系证据、族属和世系展示统一为“一套宪法、两套法度、单一门面”，让 Harmony 补丁只负责事件转发与结果写回。

**Architecture:** 采用五层结构：

1. **纯宪法层**：PatriarchalTypes、PatriarchalConstitution，只含礼制条文和确定性排序。
2. **谱系证据层**：GenealogyRepository，基于持久化 KinGraph 返回 Direct、Collateral、Unrelated、Unknown 及证明路径。
3. **运行时适配层**：GenealogyArchive 与 PatriarchalContextResolver，独占 Actor、Culture、Species、Clan、Title 和存档读取。
4. **事务门面层**：PatriarchalSystem，统一承接继承、建国、立族、收族、分宗和法统状态迁移。
5. **Harmony 边界层**：补丁只调用门面、设置 __result、写回游戏对象，不再自行判断礼制。

**Tech Stack:** WorldBox 0.51.2、NeoModLoader 1.2.0.1、Harmony、C#（运行时编译）、.NET 6 推演工程、PowerShell、Newtonsoft.Json。

---

## 契约基线（Task 1–2 已落盘，后续任务以此为准）

Task 1–2 完成后，以下契约已经由编译与推演固定，后续 Task 3–10 中残留的旧写法一律按本节解释，不再具有约束力：

- **LineMode 已废止**，拆成三条独立轴：`GenderLaw`（MaleOnly / FemaleOnly / Equal，继承资格）、`DescentLaw`（Patrilineal / Matrilineal / Bilateral，证明方向）、`ClanLineLaw`（Patrilineal / Matriarchal / Ranked，族属方向）。
- `SuccessionCandidate` 与 `SuccessionRequest` 使用 `FatherId` / `MotherId` 双槽，不再使用 `SeniorParentId` / `OtherParentId`；`SuccessionRequest` 用 `Gender` + `Descent` 取代 `Mode`。
- **女性开国一律 `Rejected`**：不转 Provisional、不立新族、不产生女性太祖、不找替身。Provisional 只用于“既有法统”绝嗣后的临时持有人，不适用于建国。
- 宪法唯一事实源：`Code/Lineage/PatriarchalTypes.cs` 与 `Code/Lineage/PatriarchalConstitution.cs`。计划里若出现与这两个文件签名不一致的代码片段，以代码为准，先改计划再实施。

---

## 不可变宪法条文

这些条文是实施验收标准，不允许由任一补丁局部覆盖。

| 编号 | 条文 | 工程含义 |
|---|---|---|
| C1 | 一国一法统 | 每个王国必须明确为王朝或临时非王朝政权，不能同时存在两套继承口径。 |
| C2 | 同一宪法、两套法度 | 君统与宗祧分别使用不同档位。国王与宗子可以合法地不是同一人。 |
| C3 | 立统与继承分离 | 女性可承接既有君统，但不得成为新王国太祖、新氏族始祖或小宗始祖。 |
| C4 | 直系先于旁支 | 合法幼子、已故合法儿子的直系后代，均优先于成年兄弟和其他旁支。 |
| C5 | 成人只在同档内比较 | 禁止在继承排序前裁掉全部未成年人；成人仅在出生序无法区分的同档候选之间作次级比较。 |
| C6 | 诸子仍论长幼 | 合法子女先按出生序，不因幼者成年或年长而越过更年长的合法子女。 |
| C7 | 证据裁判 | 只有完整合法单线路径可认定为直系或旁支；Unknown 不得被猜成直系。 |
| C8 | 女性承接是绝嗣兜底 | 父系或母系模式先选尽本性别全部合法档，确无本性别继承人时才允许异性承接既有君统。宗祧是否允许女性由种族模式单独决定。 |
| C9 | 建国统一收口 | 世界首文明、普通建国、叛乱、神启、破碎王冠全部经过 KingdomManager.makeNewCivKingdom 的同一门面。 |
| C10 | 女城主不造伪朝 | 女性不得开国。既有王位绝嗣且无合格男性可立统时，可由女性作 Provisional 临时持有人维持既有国家；但不得立新氏族、不得产生女性太祖，也不得选无血缘同城男性冒充太祖。 |
| C11 | 法理线出生固化 | 父系只沿父、母系只沿母、平权才双线。出生时固化 mode 与 lineParent，出生、一岁、成年、继承、收族、分宗共用。 |
| C12 | 绝嗣遍历不截断 | 从故王女儿开始遍历全部母系后代；中间人不合资格仍继续下探；血亲始终高于城主。 |
| C13 | 礼制只在一处 | 补丁不得读取 LineageRules、last king/chief 快照或自行构造继承候选作礼制判断。 |

## 当前阻断事实

- Code/Utils/LineageRuleCore.cs:109-119 在承重孙之前把整池裁为成人，成年旁支可越过幼年直系。
- Code/Utils/LineageRuleCore.cs:220-234 父链缺失时 return true，且只追八代，断谱被判直系。
- Code/Utils/LineageRuleCore.cs:245-258 宗祧只比较全局 generation，没有共同祖先证明。
- Code/Utils/LineageRuleCore.cs:305-319 归宗、入别支路径可绕过性别立统门禁。
- Code/Utils/LineageRanker.cs:25-43 只看活着的 Clan.units，已故中间祖先不在证明图中。
- Code/Utils/ExtinctionFinder.cs:69-132 从全族女性出发，中间人不合资格会截断后代遍历。
- Code/Patches/KingdomFoundingPatch.cs:68-143 只覆盖部分入口，并允许任意同城成年男性代立。
- Code/Patches/PatriarchyPatch.cs:64-69、Code/Patches/ActorAgeNamePatch.cs:37-43、Code/Patches/ClanFoundingPatch.cs:48-58 对母系文化的读取不一致。
- Code/Debug/LineageLedger.cs 已持久化 KinGraph，但明确“只记已发生的事，不参与决策”。
- docs/SUCCESSION_SPEC.md:17-35、docs/DECISIONS.md:220-298、docs/CLAN_SPEC.md:51-81 仍保留旧共享顺序、成人跨档和断链按直系口径。

## 目标文件边界

### 新增纯逻辑文件

- Code/Lineage/PatriarchalTypes.cs
- Code/Lineage/PatriarchalConstitution.cs
- Code/Lineage/GenealogyRepository.cs

### 新增运行时文件

- Code/Lineage/GenealogyArchive.cs
- Code/Lineage/PatriarchalContextResolver.cs
- Code/Lineage/PatriarchalSystem.cs

### 最终删除或降为空壳

- Code/Utils/LineageRuleCore.cs 中的旧排序算法
- Code/Utils/LineageRanker.cs 中的礼制排序
- Code/Patches/KingdomFoundingPatch.cs 中的 FindStandIn、反射重入和代立顺序

### 兼容策略

- 继续使用 cn_lineage_ledger.json，DTO 从 v3 升到 v4。
- LineageLedger 保留为 UI/debug 兼容门面，内部委托 GenealogyArchive。
- 旧存档缺证据时必须保守返回 Unknown。
- 新纯逻辑文件全部链接进 Tools/sim/SuccessionSim.csproj。
- Tools/sim 下新增测试源使用 SUCCESSION_SIM 宏隔离，避免 NML 整目录编译把测试入口带进游戏程序集。

## 新增数据键

全部放入 Code/Constants/DataS.cs：

~~~csharp
public const string line_mode = "chinese_line_mode";                    // GenderLaw 整数值，兼容旧键名
public const string line_descent_law = "chinese_line_descent_law";    // DescentLaw 整数值
public const string line_clan_law = "chinese_line_clan_law";          // ClanLineLaw 整数值
public const string line_parent_id = "chinese_line_parent_id";
public const string line_evidence_version = "chinese_line_evidence_version";
public const string polity_authority = "chinese_polity_authority";
public const string provisional_holder_id = "chinese_provisional_holder_id";
public const string acting_chief_id = "chinese_acting_chief_id";
public const string dynasty_founder_id = "chinese_dynasty_founder_id";
~~~

语义：

- polity_authority 保存 PolityAuthority 整数值。
- provisional_holder_id 只记录临时执政者，不是王朝始祖。
- dynasty_founder_id 只在新王正式立统时写入。
- acting_chief_id 只表示尊长摄理，不得伪装为合法宗子。

## 实施策略

每个任务都必须留下可独立验证、可提交的切片。顺序不可交换：先建立类型和宪法，再建立证据仓储，之后才允许改运行时门面与补丁。测试优先的任务先加入会让旧实现失败的用例，再替换实现。每个任务结束时运行该任务指定命令并提交；最后任务运行全量校验。

### Task 1：建立宗法契约类型与可复现配置

**状态：已完成（2026-11-04）**。`Code/Lineage/PatriarchalTypes.cs`、`PatriarchalConfig.cs` 已落盘；DataS 七个键已加；`verify-build` 0 error/0 warning。

**Files:**
- Create: `Code/Lineage/PatriarchalTypes.cs`
- Create: `Code/Lineage/PatriarchalConfig.cs`
- Modify: `Code/Constants/DataS.cs`
- Modify: `Code/Constants/LineageRules.cs`
- Modify: `Tools/sim/SuccessionSim.csproj`
- Test: `Tools/sim/PatriarchalTypesSim.cs`

**Interfaces:**
- `PatriarchalTypes.cs` 提供 `GenderLaw`, `DescentLaw`, `ClanLineLaw`, `RelationKind`, `PolityAuthority`, `FoundingDecisionKind`, `SuccessionScope`, `SuccessionDecisionKind`, `ClanFoundingDecisionKind`, `ClanSplitDecisionKind`, `GenealogyProof`, `SuccessionCandidate`, `SuccessionRequest`, `SuccessionDecision`, `RankedCandidate`, `FoundingRequest/Decision`, `ClanFoundingRequest/Decision`, `ClanSplitRequest/Decision`。
- **契约修正（Task 1 实作后）**：原计划的单一 `LineMode` 已拆成三条互相独立的轴——`GenderLaw`（谁有继承资格）、`DescentLaw`（证明沿父或沿母）、`ClanLineLaw`（族属随父/随母/按法理层级）。`SuccessionCandidate` 与 `SuccessionRequest` 改用 `FatherId` / `MotherId`，不再用 `SeniorParentId` / `OtherParentId`；这样精灵女王子女可凭“前王是母”进入子女档。
- `PatriarchalConfig.cs` 把规则值封装成不可变快照，不读 Unity 或 Actor。
- 所有纯逻辑枚举使用显式整数值，便于持久化和证据版本演进。

**Steps:**

- [x] 在 `Tools/sim/PatriarchalTypesSim.cs` 写第一批测试，覆盖枚举整数值、Unknown 不等于 Direct、Provisional 不是王朝、配置字段来自规则。实际实现为 `internal static partial class Program` 的 `RunPatriarchalTypes()`，不依赖 `#if SUCCESSION_SIM`。

~~~csharp
// 实际测试要点（Tools/sim/PatriarchalTypesSim.cs）
Expect("GenderLaw.MaleOnly", (int)GenderLaw.MaleOnly, 0);
Expect("GenderLaw.FemaleOnly", (int)GenderLaw.FemaleOnly, 1);
Expect("GenderLaw.Equal", (int)GenderLaw.Equal, 2);
Expect("DescentLaw.Patrilineal", (int)DescentLaw.Patrilineal, 0);
Expect("DescentLaw.Matrilineal", (int)DescentLaw.Matrilineal, 1);
Expect("DescentLaw.Bilateral", (int)DescentLaw.Bilateral, 2);
Expect("ClanLineLaw.Ranked", (int)ClanLineLaw.Ranked, 2);
Expect("RelationKind.Unknown", (int)RelationKind.Unknown, 0);
Expect("RelationKind.Direct", (int)RelationKind.Direct, 1);
Expect("RelationKind.Collateral", (int)RelationKind.Collateral, 2);
Expect("RelationKind.Unrelated", (int)RelationKind.Unrelated, 3);
Expect("PolityAuthority.Provisional", (int)PolityAuthority.Provisional, 1);
Expect("PolityAuthority.Dynastic", (int)PolityAuthority.Dynastic, 2);
GenealogyProof unknown = GenealogyProof.Unknown(7L);
Check("Unknown 证明不是直系", unknown.Kind == RelationKind.Unknown);
Check("Unknown 不带共同祖先", unknown.CommonAncestorId == -1L);
Check("Provisional 不是王朝", provisional.Kind != FoundingDecisionKind.Dynastic);
Check("配置默认值来自规则", PatriarchalConfig.Default.MaleOnlyFounding == LineageRules.MALE_ONLY_FOUNDING);
Check("配置带证据版本", PatriarchalConfig.Default.EvidenceVersion >= 1);
~~~

- [ ] 在 `Code/Lineage/PatriarchalTypes.cs` 创建命名空间 `Chinese_Name.lineage` 的纯类型；候选只携带身份、法理父母、代数和出生序，不携带礼制档位结果。核心形状固定为：

~~~csharp
using System;
using System.Collections.Generic;

namespace Chinese_Name.lineage
{
    public enum GenderLaw { MaleOnly = 0, FemaleOnly = 1, Equal = 2 }
    public enum DescentLaw { Patrilineal = 0, Matrilineal = 1, Bilateral = 2 }
    public enum ClanLineLaw { Patrilineal = 0, Matriarchal = 1, Ranked = 2 }
    public enum RelationKind { Unknown = 0, Direct = 1, Collateral = 2, Unrelated = 3 }
    public enum PolityAuthority { None = 0, Provisional = 1, Dynastic = 2 }
    public enum FoundingDecisionKind { Rejected = 0, Provisional = 1, Dynastic = 2 }
    public enum SuccessionScope { Kingship = 0, ClanHeadship = 1 }
    public enum SuccessionDecisionKind { None = 0, Selected = 1, ActingChief = 2 }
    public enum ClanFoundingDecisionKind { Reject = 0, JoinOrigin = 1, JoinBranch = 2, FoundNew = 3, FoundSubline = 4 }
    public enum ClanSplitDecisionKind { Keep = 0, Split = 1 }

    public readonly struct GenealogyProof
    {
        public readonly RelationKind Kind;
        public readonly long RootId;
        public readonly long CommonAncestorId;
        public readonly int UpDepth;
        public readonly int DownDepth;
        public readonly long[] Path;
        public readonly long LivingIntermediaryId;

        public GenealogyProof(RelationKind pKind, long pRootId, long pCommonAncestorId,
            int pUpDepth, int pDownDepth, long[] pPath, long pLivingIntermediaryId = -1L)
        {
            Kind = pKind;
            RootId = pRootId;
            CommonAncestorId = pCommonAncestorId;
            UpDepth = pUpDepth;
            DownDepth = pDownDepth;
            Path = pPath ?? Array.Empty<long>();
            LivingIntermediaryId = pLivingIntermediaryId;
        }

        public static GenealogyProof Unknown(long pRootId)
        {
            return new GenealogyProof(RelationKind.Unknown, pRootId, -1L, 0, 0, null);
        }
    }

    public readonly struct SuccessionCandidate
    {
        public readonly long Id;
        public readonly long FatherId;
        public readonly long MotherId;
        public readonly int Generation;
        public readonly int BirthOrder;
        public readonly bool Female;
        public readonly bool Adult;
        public readonly bool Alive;
        public readonly bool Eligible;
        public readonly bool IsPrimaryConsortChild;

        public SuccessionCandidate(long pId, long pFatherId, long pMotherId,
            int pGeneration, int pBirthOrder, bool pFemale, bool pAdult, bool pAlive,
            bool pEligible, bool pIsPrimaryConsortChild)
        {
            Id = pId;
            FatherId = pFatherId;
            MotherId = pMotherId;
            Generation = pGeneration;
            BirthOrder = pBirthOrder;
            Female = pFemale;
            Adult = pAdult;
            Alive = pAlive;
            Eligible = pEligible;
            IsPrimaryConsortChild = pIsPrimaryConsortChild;
        }
    }

    public sealed class SuccessionRequest
    {
        public long PreviousId;
        public long PreviousFatherId;
        public long PreviousMotherId;
        public long PreviousPartnerId;
        public long RootId = -1L;
        public long BoundaryAncestorId = -1L;
        public int PreviousGeneration;
        public GenderLaw Gender;
        public DescentLaw Descent;
        public SuccessionScope Scope;
        public bool AllowOppositeSex;
        public IReadOnlyList<SuccessionCandidate> Candidates = Array.Empty<SuccessionCandidate>();
        public IReadOnlyList<SuccessionCandidate> ActingCandidates = Array.Empty<SuccessionCandidate>();
    }

    public readonly struct RankedCandidate
    {
        public readonly SuccessionCandidate Candidate;
        public readonly int Tier;
        public readonly string TierName;
        public readonly GenealogyProof Proof;

        public RankedCandidate(SuccessionCandidate pCandidate, int pTier,
            string pTierName, GenealogyProof pProof)
        {
            Candidate = pCandidate;
            Tier = pTier;
            TierName = pTierName ?? string.Empty;
            Proof = pProof;
        }
    }

    public sealed class SuccessionDecision
    {
        public SuccessionDecisionKind Kind;
        public long CandidateId = -1L;
        public long ActingChiefId = -1L;
        public int Tier;
        public string TierName = string.Empty;
        public GenealogyProof Proof;
    }

    public sealed class FoundingRequest
    {
        public long ActorId;
        public bool Female;
        public bool Alive;
        public bool CivilizationMember;
        public bool MaleFoundingAllowed;
    }

    public sealed class FoundingDecision
    {
        public FoundingDecisionKind Kind;
        public long FounderId = -1L;
        public long ProvisionalHolderId = -1L;
        public string Reason = string.Empty;
    }

    public sealed class ClanFoundingRequest
    {
        public long ActorId;
        public bool Female;
        public bool HasOriginClan;
        public bool OriginFull;
        public bool HasBranchClan;
        public bool BranchFull;
        public bool EligibleAsFounder;
    }

    public sealed class ClanFoundingDecision
    {
        public ClanFoundingDecisionKind Kind;
        public string Reason = string.Empty;
    }

    public sealed class ClanSplitRequest
    {
        public long ChiefId;
        public long FounderId;
        public long CandidateRootId;
        public int GenerationFromFounder;
        public int Threshold;
        public int SplitsUsed;
        public int MaxSplits;
        public bool CandidateOnChiefLine;
        public RelationKind CandidateRelation;
        public bool CandidateFemale;
    }

    public sealed class ClanSplitDecision
    {
        public ClanSplitDecisionKind Kind;
        public string Reason = string.Empty;
    }
}
~~~

- [ ] 在 `Code/Lineage/PatriarchalConfig.cs` 定义构造函数注入的规则快照，默认值只从 `LineageRules` 读取一次；至少包含 `AdultFirstWithinTier`, `MaleOnlyFounding`, `FindClanOnNewKingdom`, `ExtinctionFallback`, `BranchSplitGeneration`, `MaxRecruit`, `MaxBranchSplitPerChief`。
- [ ] 在 `Code/Constants/DataS.cs` 加入计划已列出的七个键；旧键不删除。
- [ ] 在 `Tools/sim/SuccessionSim.csproj` 的 `<Compile Include>` 列表加入 `Code/Lineage/PatriarchalTypes.cs`、`Code/Lineage/PatriarchalConfig.cs` 和 `Tools/sim/PatriarchalTypesSim.cs`；在 `Tools/sim/Program.cs` 添加 `PatriarchalTypesSim.Run();`。
- [ ] 运行 `Tools/scripts/verify-build.ps1`，预期 `Build succeeded`、`0 Error(s)`、`0 Warning(s)`；运行 `dotnet run --project Tools/sim/SuccessionSim.csproj -c Release`，预期新类型测试为 pass。
- [ ] 提交：`git add Code/Lineage/PatriarchalTypes.cs Code/Lineage/PatriarchalConfig.cs Code/Constants/DataS.cs Code/Constants/LineageRules.cs Tools/sim/SuccessionSim.csproj Tools/sim/Program.cs Tools/sim/PatriarchalTypesSim.cs && git commit -m "feat(lineage): add patriarchal contract types"`；如果同时存在用户未跟踪文件，只暂存本任务列出的路径。

---

### Task 2：实现唯一宪法与两套继承档位

**状态：已完成（2026-11-04）**。`Tools/sim/PatriarchalConstitutionSim.cs` 14 个用例全部通过；`succession-sim` 506/0；`verify-build` 0 error/0 warning。以下代码块保留为验收断言摘要，完整实现以 `Tools/sim/PatriarchalConstitutionSim.cs` 为准。

**Files:**
- Create: `Code/Lineage/PatriarchalConstitution.cs`
- Create: `Tools/sim/PatriarchalConstitutionSim.cs`
- Modify: `Code/Lineage/PatriarchalTypes.cs`（只补 `ClanSplitRequest.CandidateFemale`）
- Modify: `Tools/sim/Program.cs`
- Modify: `Tools/sim/SuccessionSim.csproj`
- Test: `Tools/sim/PatriarchalConstitutionSim.cs`

**Interfaces:**

```csharp
public static SuccessionDecision SelectSuccessor(
    SuccessionRequest pRequest,
    Func<long, GenealogyProof> pProof);

public static FoundingDecision DecideFounding(FoundingRequest pRequest);
public static ClanFoundingDecision DecideClanFounding(ClanFoundingRequest pRequest);
public static ClanSplitDecision DecideClanSplit(ClanSplitRequest pRequest);
```

`SelectSuccessor` 是君统与宗祧唯一排序入口。它不读游戏对象、不读 DataS、不读全局 `generation` 来决定亲疏。`pProof(candidate.Id)` 必须返回以 `pRequest.RootId` 为祖先根的完整证据路径；`RootId` 不匹配、路径断开的证明一律降为 `Unknown`。`DecideFounding` 只产出法统判定；Provisional 的写回属于系统门面。

**Steps:**

- [ ] 先把 `ClanSplitRequest` 增加 `bool CandidateFemale`，并更新 Task 1 的契约测试，确保字段没有默认“可立统”的歧义。

- [ ] 在 `Tools/sim/PatriarchalConstitutionSim.cs` 写下列失败用例。测试工厂只存在于 sim，生产宪法不得依赖它：

```csharp
// 实际落盘：Tools/sim/PatriarchalConstitutionSim.cs（305 行，internal static partial class Program）
// 由 Program.cs 直接调用 RunPatriarchalConstitution()，不使用 #if。
// 14 个用例：
//   SonBirthOrderOutranksAdulthood
//   YoungGrandsonBeatsAdultUncle
//   UnknownIsNeverDirect
//   EligibleAndAliveAreMandatory
//   AdultOnlyBreaksAnEqualBirthOrder
//   FemaleInheritsExistingLineButCannotFoundOne
//   ProvisionalIsNotDynastic
//   ClanHeadshipUsesProofNotGlobalGeneration
//   ClanHeadshipReturnsActingChief
//   ClanSplitNeedsProofAndMaleFounder
//   ElfQueenChildrenInherit
//   ElfPrimaryDaughterBeatsCommonerSon
//   ElfQueenBrotherDoesNotBeatChildren
//   ClanFoundingKeepsWomenOutButLetsThemJoin

// 关键断言示例：
// 1) 诸子按长幼，成年只破同出生序
var d1 = Select(new[] {
    C(2, 1, 0, 1, 1, adult: false),
    C(3, 1, 0, 1, 2, adult: true) },
    proofs, previous: 1, GenderLaw.MaleOnly, DescentLaw.Patrilineal, SuccessionScope.Kingship);
E(d1, SuccessionDecisionKind.Selected, 2, "birth order outranks adulthood");

// 2) 已故儿子的直系孙压成年旁支
var d2 = Select(new[] {
    C(2, 10, 0, 2, 1, adult: true),
    C(3, 20, 0, 3, 2, adult: false) },
    new Dictionary<long, GenealogyProof> {
        [2] = Proof(RelationKind.Collateral, 1, 10, 1, 1),
        [3] = Proof(RelationKind.Direct, 1, 1, 0, 2) },
    previous: 1, GenderLaw.MaleOnly, DescentLaw.Patrilineal, SuccessionScope.Kingship);
E(d2, SuccessionDecisionKind.Selected, 3, "grandson beats adult uncle");

// 3) Unknown 不得冒充直系
var d3 = Select(new[] { C(2, 20, 0, 1, 1) },
    new Dictionary<long, GenealogyProof> { [2] = GenealogyProof.Unknown(1) },
    previous: 1, GenderLaw.MaleOnly, DescentLaw.Patrilineal, SuccessionScope.Kingship);
E(d3, SuccessionDecisionKind.None, -1, "Unknown is never Direct");

// 4) 女性可继承既有法统，但不得开国
var f1 = PatriarchalConstitution.DecideFounding(new FoundingRequest {
    ActorId = 9, Female = true, Alive = true, CivilizationMember = true, MaleFoundingAllowed = true });
Check("female founding rejected", f1.Kind == FoundingDecisionKind.Rejected && f1.FounderId == -1);
E(Select(new[] { C(9, 1, 0, 1, 2, female: true) }, proofs, 1,
    GenderLaw.MaleOnly, DescentLaw.Patrilineal, SuccessionScope.Kingship, allowOppositeSex: true),
  SuccessionDecisionKind.Selected, 9, "female inherits existing line");

// 5) 精灵女王子女凭母系进入子女档；嫡女压庶子；女王兄弟不越其子女
Check("elf queen child", ElfQueenChildrenInherit());
Check("elf primary daughter", ElfPrimaryDaughterBeatsCommonerSon());
Check("elf queen brother", ElfQueenBrotherDoesNotBeatChildren());
```

- [x] 先运行测试并保留真实失败输出：`dotnet run --project Tools/sim/SuccessionSim.csproj -c Release`。首次运行曾出现 2 个期望错误：幼子压成年兄弟与“诸子按长幼”冲突，Unknown 用例的 FatherId 让其按亲子档入选；两条测试已按宪法条文修正，最终 506/0。

- [ ] 实现前两个与通用排序辅助，保持单一职责：
  - 最外层过滤：`Alive && Eligible && Id != PreviousId`；性别不符只在 `AllowOppositeSex` 的最后一档启用。
  - 排序键固定为 `Tier, BirthOrder, Adult descending, Id`；只有 `BirthOrder` 相同，成人才参与比较。禁止任何“先筛成人再分档”。
  - 君统档位固定为：嫡子、其余子、故子可证直系后代、同父弟、兄弟可证之子、同线同代可证堂亲、其他可证同线宗亲、异性承接。
  - 宗祧档位固定为：嫡子、其余子、可证直系孙、同父兄弟可证之子、最近可证下一辈同线宗亲；绝不使用同父兄弟本人、同代堂亲、长辈或全局代差。
  - `Direct` 只有在 `Proof.RootId == RootId`、`CommonAncestorId == RootId`、`DownDepth >= 1` 且路径首尾完整时参与；`Collateral` 必须有共同祖先和上下行深数。`Unknown` 和 `Unrelated` 永不落入血缘档。

- [ ] 实现 `SelectSuccessor` 的宗祧无嗣分支：只有提供 `ActingCandidates` 且候选有完整 `Direct/Collateral` 证据时才返回 `ActingChief`；选择顺序为代差近、出生序、成人、ID。该返回不是 `Selected`，调用方不得写 `dynasty_founder_id`。

- [ ] 实现 `DecideFounding`：死亡或非文明成员返回 `Rejected`；女性返回 `Rejected`，`FounderId` 保持 -1，不转 Provisional、不产生太祖、不找替身；男性且 `MaleFoundingAllowed` 返回 `Dynastic`，否则返回 `Provisional(holder=ActorId)`。任何分支都不以儿子、兄弟、同族男性或同城男性替换 ActorId。

- [ ] 实现 `DecideClanFounding`：归宗和入别支属于“加入既存宗族”，女性可以；`FoundNew` 与 `FoundSubline` 要求 `!Female && EligibleAsFounder`。没有本宗/可入别支且不满足立统资格时返回 `Reject`，不得悄悄找他人代立。

- [ ] 实现 `DecideClanSplit`：必须同时满足 `GenerationFromFounder >= Threshold`、`SplitsUsed < MaxSplits`、`CandidateRelation == Direct || Collateral`、`!CandidateOnChiefLine`、`!CandidateFemale`；否则返回 `Keep` 并给出稳定 Reason。

- [x] 在 `SuccessionSim.csproj` 加入 `Code/Lineage/PatriarchalConstitution.cs` 与 `Tools/sim/PatriarchalConstitutionSim.cs`；在 `Program.cs` 调用 `RunPatriarchalConstitution();`。实际为 `internal static partial class Program`，不依赖 `#if`。

- [ ] 运行 `Tools/scripts/verify-build.ps1`，预期 `0 Error(s), 0 Warning(s)`。提交时只暂存本任务文件：
  `git add Code/Lineage/PatriarchalTypes.cs Code/Lineage/PatriarchalConstitution.cs Tools/sim/PatriarchalConstitutionSim.cs Tools/sim/Program.cs Tools/sim/SuccessionSim.csproj && git commit -m "feat(lineage): codify succession and founding law"`

---

## 实施顺序与边界修正

- Task 3 → Task 4 → Task 5 → Task 6 → Task 7 → Task 8 → Task 9 → Task 10 顺序执行。Task 3 是纯证明层，Task 4 才允许接触游戏类型；Task 5 之后补丁才能改为只调门面。
- 实现时不再新增 **Code/Patches/ClanFoundingGatePatch.cs**。立族门禁统一放在 **PatriarchalSystem.DecideClanFounding**，避免同一规则出现第二个 Harmony 入口；本节以此为准。
- 运行代码正在被其他工作流更新。本计划不要求重新考古源码；实现时以现有文件的实际签名做最小适配，不因为字段名变化改动宪法条文。
- 每个 Task 结束只跑该 Task 相关校验；Task 10 才跑全量。任一步失败先修当前步，不提前改后续任务。

### Task 3: 建立可证明、可复现的谱系证据层

**状态：已完成（2026-11-04）**。`Code/Lineage/GenealogyRepository.cs` 与 `Tools/sim/GenealogyRepositorySim.cs` 已落盘；12 组证明用例 + 合法子女/后代用例通过；`succession-sim` 585/0，`verify-build` 0 error/0 warning。旧 `LineMode` 相关签名按“契约基线”改为 `DescentLaw`。

**目标：** 把“谁是直系、谁是旁支、哪里断谱”从旧布尔判断改成带路径的证明，彻底消灭“断链按直系”和“最多追八代”。

**Files:**
- Create: **Code/Lineage/GenealogyRepository.cs**
- Create: **Tools/sim/GenealogyRepositorySim.cs**
- Modify: **Tools/sim/SuccessionSim.csproj**
- Modify: **Tools/sim/Program.cs**

**依赖：** 只引用 **Chinese_Name.utils.KinGraph** 与 **KinNode**，不得引用 Actor、Kingdom、Clan、UnityEngine、Newtonsoft。

**接口：**

~~~csharp
using System.Collections.Generic;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

public sealed class GenealogyRepository
{
    public GenealogyRepository(KinGraph pGraph);

    public GenealogyProof Prove(long pRootId, long pCandidateId, DescentLaw pDescent);

    public bool IsLegalDescendant(long pAncestorId, long pDescendantId, DescentLaw pDescent);

    public IReadOnlyList<long> LegalChildren(long pParentId, DescentLaw pDescent);

    public IReadOnlyList<long> LegalDescendants(long pRootId, DescentLaw pDescent, int pMaxDepth);
}
~~~

**证明约定，必须写进类注释：**

1. **Path 的端点固定为 root → candidate。** 对直系，Path 是从 root 一路向下到 candidate；对旁支，Path 是 root 上行到共同祖先，再下行到 candidate。Path 长度必须等于 **UpDepth + DownDepth + 1**，且 **Path[UpDepth] == CommonAncestorId**。
2. **UpDepth** 是从 root 到共同祖先的代数；**DownDepth** 是从共同祖先到 candidate 的代数。直系固定 UpDepth = 0、CommonAncestorId = RootId、DownDepth >= 1。
3. 合法单线只认显式父母槽：父系只走 **father**，母系只走 **mother**，平权才同时走 father 与 mother。**parent1/parent2 只作血亲展示边，不用于合法继承线**；只靠 parent 槽能连上时返回 Unknown，不猜父/母。
4. 任何父/母 id >= 0 但图中没有该节点、路径断裂、出现环、或重复访问导致路径不连续，一律 **Unknown**。
5. 不设固定八代上限。BFS 的访问上限用 **graph.Count + 1** 防环；超过即视为损坏图，返回 Unknown。
6. **Unrelated** 只有在两边合法祖先闭包都完整耗尽、且没有共同祖先时才返回。任一侧在耗尽前遇到缺失节点，返回 Unknown。
7. candidate 是 root 的祖先时返回 **Collateral**、DownDepth = 0；它不是可继承的旁支，由宪法的 DownDepth >= 1 条件自然排除，不伪装成 Direct 或 Unrelated。
8. **LivingIntermediaryId** 取 candidate 上行到共同祖先这一段中，除两端外最近的存活节点；没有则 -1。它只用于诊断和 UI，不参与排序。

**实现步骤：**

- [x] 写一个私有 **BuildUp(long start, DescentLaw descent, out bool complete)**：返回 id → 距离与上行路径，路径含 start 与祖先；同时返回闭包是否完整。`Bilateral` 对 father、mother 去重，不把同一节点走两遍。
- [x] 先判 root 是否为 candidate 的祖先：是则构造 Direct 证明，Path 为 root 到 candidate 的完整下行路径。
- [x] 否则求两个上行闭包的交集。按 **root 距离 + candidate 距离最小** 选共同祖先；同分时取 id 较小者，保证确定性。交集为空且两侧 complete 才返回 Unrelated。
- [x] 构造 Collateral 证明：root 上行到共同祖先，拼接共同祖先下行到 candidate；路径中去重共同祖先。
- [x] **LegalChildren** 用 **KinGraph.TryGetChildIds** 取候选，再对每个子节点调用 **Prove(parent, child)**；只有 Direct 且 DownDepth == 1 才返回。
- [x] **LegalDescendants** 用 BFS 逐层调用 **LegalChildren**，深度不超过 pMaxDepth；pMaxDepth < 0 表示不设深度限制，但仍受 graph.Count + 1 防环。
- [x] 所有证明返回前校验 Path 端点、长度和 CommonAncestorId 位置；不满足则返回 Unknown，不允许“差不多算直系”。

**测试文件，至少 12 条：**

| 用例 | 构造 | 期望 |
|---|---|---|
| DirectSon | 1 父 2 | Direct，UpDepth 0，DownDepth 1 |
| DirectGrandsonThroughDead | 1→2→3，2 已死 | Direct，DownDepth 2，路径完整 |
| PatrilinealIgnoresMother | 3 的 mother 是 1，father 不是 | Unknown，不是 Direct |
| MatriarchalIgnoresFather | 3 的 father 是 1，mother 不是 | Unknown，不是 Direct |
| BilateralUsesEither | 3 的 mother 是 1 | Direct |
| MissingIntermediateIsUnknown | 2 的 father=1，但 2 不在图中 | Unknown |
| ParentSlotOnlyIsNotLegal | 2 只有 parent1=1 | Unknown，不得猜父 |
| DeepLineBeyondEight | 1 到 12 连续父链 | Direct，DownDepth 11 |
| UnrelatedWhenBothExhausted | 两棵完整无关树 | Unrelated |
| AncestorIsNotDirect | 2 是 1 的父 | Collateral，DownDepth 0，不可继承 |
| PathContiguous | 任意直系/旁支 | Path 首 root、尾 candidate、长度吻合 |
| CycleIsUnknown | 1 父 2、2 父 1 | Unknown，不挂死 |

- [x] 每个用例用独立 **Assert**，失败信息包含 case 名；不要只抛一个总异常。
- [x] 在 **SuccessionSim.csproj** 链接 **Code/Lineage/GenealogyRepository.cs**、**Code/Utils/KinshipCore.cs** 与 **Code/Lineage/PatriarchalTypes.cs**。
- [x] 在 **Program.cs** 调用 **GenealogyRepositorySim.Run();**，放在最前，避免后续测试掩盖证明层错误。

> 本阶段按用户要求**不提交**；下面提交命令仅保留为后续批次的操作示例。

**验证与提交：**

~~~powershell
dotnet run --project Tools/sim/SuccessionSim.csproj -c Release
Tools/scripts/verify-build.ps1
git add Code/Lineage/GenealogyRepository.cs Tools/sim/GenealogyRepositorySim.cs Tools/sim/SuccessionSim.csproj Tools/sim/Program.cs
git commit -m "feat(lineage): add provable genealogy repository"
~~~

预期：12 条全部通过；verify-build 0 error、0 warning。

---

### Task 4: 运行时谱系档案与出生固化上下文

**状态：已完成（2026-11-04）**。`LineageCulturePolicy`、`GenealogyArchive`、`PatriarchalContextResolver` 已落盘；`LineageLedger` 升到 v4 并支持 contexts；出生、一岁、成年立族改读固化证据；账本 v3 读取、v4 往返、context 去重三个用例已加入 `ledger-sim`（20 cases / 326 assertions / 0 failures）。出生补丁同时修正精灵两性出生序：平权法度下儿子记 `son_index`、女儿记 `daughter_index`。最终全量 `run-checks.ps1` 通过：build 0 error/0 warning、succession-sim 585/0、ledger-sim 20/326/0、assets OK。

**目标：** 让谱系证明有稳定的运行时入口，并让性别法、世系法、族属法、lineParent、证据版本在出生时一次性固化，出生、一岁、成年、继承、收族、分宗共用同一份。

**Files:**
- Create: **Code/Lineage/LineageCulturePolicy.cs**
- Create: **Code/Lineage/GenealogyArchive.cs**
- Create: **Code/Lineage/PatriarchalContextResolver.cs**
- Create: **Tools/sim/LineageCulturePolicySim.cs**
- Modify: **Code/Lineage/PatriarchalTypes.cs**
- Modify: **Code/Debug/LineageLedger.cs**
- Modify: **Code/Patches/LineageLedgerPatch.cs**
- Modify: **Tools/sim/SuccessionSim.csproj**
- Modify: **Tools/sim/Program.cs**

**新增类型：**

~~~csharp
public readonly struct LineageContext
{
    public readonly long ActorId;
    public readonly GenderLaw Gender;
    public readonly DescentLaw Descent;
    public readonly ClanLineLaw ClanLine;
    public readonly long LineParentId;
    public readonly int EvidenceVersion;
    public readonly bool Valid;

    public LineageContext(long actorId, GenderLaw gender, DescentLaw descent,
        ClanLineLaw clanLine, long lineParentId, int evidenceVersion);
    public static LineageContext Unknown(long actorId);
}
~~~

**LineageCulturePolicy 是纯逻辑，不引用游戏类型：**

~~~csharp
public static class LineageCulturePolicy
{
    public const int EVIDENCE_VERSION = 1;

    // 必须带「文化是否存在」标志：父文化存在但不是母系时，不能被母文化的母系证据翻盘。
    public static LineageLawSet Resolve(
        bool pFatherCultureKnown,
        bool pMotherCultureKnown,
        bool pChildCultureKnown,
        bool pFatherEgalitarian,
        bool pMotherEgalitarian,
        bool pFatherMatriarchal,
        bool pMotherMatriarchal,
        bool pChildMatriarchal);
}
~~~

固定优先级：

1. 父母任一方是平权种族 → GenderLaw.Equal / DescentLaw.Bilateral / ClanLineLaw.Ranked。
2. 否则父文化存在且有母系证据 → FemaleOnly / Matrilineal / Matriarchal；父文化缺失时看母文化，再缺失才看子文化。
3. 其余 → MaleOnly / Patrilineal / Patrilineal。

这条规则只决定“合法线走父还是走母”，不决定女性能不能继承。女性继承由宪法 C3/C8 单独处理。

**GenealogyArchive 是运行时唯一入口：**

~~~csharp
internal static class GenealogyArchive
{
    public static KinGraph Graph { get; }
    public static GenealogyRepository Repository { get; }

    public static void Reset();
    public static void BeginWorldChange();
    public static void FinishWorldChange();
    public static void Load();
    public static void Save();

    public static void CaptureActor(Actor pActor);
    public static void CaptureBeforeDestroy(Actor pActor);
    public static void CaptureFounderLine(Actor pFounder);
    public static void Touch(long pActorId, string pName, int pGeneration);

    public static GenealogyProof Prove(long pRootId, long pCandidateId, DescentLaw pDescent);
    public static bool TryGetContext(long pActorId, out LineageContext pContext);
    public static void StoreContext(LineageContext pContext);
}
~~~

**存档契约：**

- **LineageLedger** 的 **LedgerFileDto** 增加 **contexts**，元素字段固定为 **actorId、gender、descent、clanLine、lineParentId、evidenceVersion**；版本从 3 升到 4。
- Load 读到 version 3 时正常加载 nodes/kingdoms，contexts 置空，不报错；Save 一律写 version 4。
- 活人上下文同时写 Actor 的 DataS 键 **line_mode**（GenderLaw）、**line_descent_law**、**line_clan_law**、**line_parent_id**、**line_evidence_version**；死者上下文只落账本。读取时先读 Actor DataS，再读账本，二者不一致以证据版本高者为准。
- 旧档缺 context 时返回 **LineageContext.Unknown**。继承、收族、分宗看到 Unknown 一律按证据不足走保守分支，不得实时猜父系或母系。
- 世界切换沿用 **BeginWorldChange / FinishWorldChange** 的暂停采集语义；Reset 必须同时清空 graph 与 contexts。

**PatriarchalContextResolver：**

~~~csharp
internal static class PatriarchalContextResolver
{
    public static LineageContext ResolveForBirth(Actor pChild, Actor pFather, Actor pMother);
    public static bool TryResolveExisting(Actor pActor, out LineageContext pContext);
    public static void Bind(Actor pActor, LineageContext pContext);
}
~~~

- **ResolveForBirth** 只读一次父母种族与文化，调用 **LineageCulturePolicy.Resolve**，按三轴结果与族属法选 **LineParentId**，写 DataS 并返回。
- **TryResolveExisting** 只读已固化证据；缺证据返回 false，不重新推导。
- **Bind** 负责写五个 DataS 键（Gender/Descent/ClanLine/LineParent/EvidenceVersion）和账本 context，幂等：已有同版本同值时直接返回。
- 出生补丁、一岁补丁、成年立族、继承、收族、分宗都必须经过本类取上下文，禁止各自读文化。

**测试：**

| 用例 | 输入 | 期望 |
|---|---|---|
| EgalitarianFather | 父平权 | Equal / Bilateral / Ranked |
| EgalitarianMother | 母平权 | Equal / Bilateral / Ranked |
| FatherMatriarchal | 父母系、母父系 | FemaleOnly / Matrilineal / Matriarchal |
| MotherMatriarchalFallback | 父文化缺失、母母系 | FemaleOnly / Matrilineal / Matriarchal |
| FatherCulturePresentButPatriarchal | 父文化存在且非母系、母母系 | MaleOnly / Patrilineal / Patrilineal |
| DefaultPatrilineal | 都无证据 | MaleOnly / Patrilineal / Patrilineal |
| ChildCultureLastResort | 父母都缺失、子母系 | FemaleOnly / Matrilineal / Matriarchal |

- [x] 纯策略 8 条进 **LineageCulturePolicySim**，不依赖游戏对象。
- [x] 账本 version 3 读取、version 4 往返、context 去重读写各 1 条，已放进 ledger-sim；用最小 DTO 或临时文件，不启动游戏。
- [x] 运行 **verify-build** 与 **ledger-sim**；确认旧档 Load 不抛异常。
- [x] 出生补丁：平权法度下儿子记 `son_index`、女儿记 `daughter_index`，否则精灵的嫡庶长幼只有儿子可比。

**提交：**

> 本阶段按用户要求**不提交**；下面命令仅保留为后续批次的操作示例。

~~~powershell
git add Code/Lineage/LineageCulturePolicy.cs Code/Lineage/GenealogyArchive.cs Code/Lineage/PatriarchalContextResolver.cs Code/Lineage/PatriarchalTypes.cs Code/Debug/LineageLedger.cs Code/Patches/LineageLedgerPatch.cs Tools/sim/LineageCulturePolicySim.cs Tools/sim/Program.cs Tools/sim/SuccessionSim.csproj
git commit -m "feat(lineage): archive genealogy and freeze birth context"
~~~

---

### Task 5: 单一门面与法统状态机

**状态：已完成（2026-11-04）**

**目标：** 所有礼制决策只从 **PatriarchalSystem** 进入；王国必须明确是 Dynastic 还是 Provisional，禁止同时存在两套口径。

**Files:**
- Create: **Code/Lineage/PatriarchalSystem.cs**
- Create: **Code/Lineage/PolityStateStore.cs**
- Create: **Code/Lineage/PolityStateMachine.cs**（纯状态迁移，供推演直接链接）
- Create: **Tools/sim/PolityStateMachineSim.cs**
- Modify: **Tools/sim/SuccessionSim.csproj**
- Modify: **Tools/sim/Program.cs**（仅接入状态机纯测试）
- DataS：Task 1 已补齐三个法统键，本轮无需改动

**门面接口：**

~~~csharp
internal static class PatriarchalSystem
{
    public static bool TrySelectKing(Kingdom pKingdom, Actor pPrevious, out Actor pKing);
    public static bool TrySelectClanChief(Clan pClan, bool pRoyalClan, Actor pKing, out Actor pChief);
    public static Actor FindExtinctionHeir(Kingdom pKingdom, Actor pDeadKing);

    public static FoundingDecision EvaluateFounding(Actor pFounder);
    public static void ApplyFounding(Kingdom pKingdom, FoundingDecision pDecision);

    public static ClanFoundingDecision EvaluateClanFounding(Actor pActor, Clan pOrigin, Clan pBranch);
    public static bool TrySplitBranch(Clan pClan, Actor pNewChief, out Actor pMigrant);

    public static PolityAuthority GetAuthority(Kingdom pKingdom);
    public static bool IsProvisional(Kingdom pKingdom);
    public static void EnsureDynasticInstitutions(Kingdom pKingdom, Actor pFounder);
}
~~~

**PolityStateStore：**

- 只负责读写 **polity_authority**、**provisional_holder_id**、**dynasty_founder_id**，不判断礼制。
- 默认值：无键、无皇家氏族、无王朝始祖 → **None**；有键按枚举。
- 写入必须幂等；清空王朝时同时清 provisional_holder_id 与 dynasty_founder_id，不能留下半套状态。

**状态机：**

| 当前 | 事件 | 结果 |
|---|---|---|
| None | 男性建国且允许立统 | Dynastic，写 dynasty_founder_id，稍后 EnsureDynasticInstitutions 立皇家氏族 |
| None | 男性建国但配置禁止立统 | Provisional，写 provisional_holder_id，禁止建皇家氏族 |
| None | 女性建国 | Rejected，不产生法统、不立族、不找替身；保持 None |
| Dynastic | 合法继承人选得出 | 保持 Dynastic，更新国王；不重写 dynasty_founder_id |
| Dynastic | 无任何合法继承人 | 绝嗣搜索；有血亲 → 继续 Dynastic；只有无血缘城主 → Provisional，城主为 holder，不写 founder |
| Provisional | holder 仍在位 | 保持 Provisional；不因结婚、生子自动转正 |
| Provisional | holder 死亡且无血亲 | 返回 null，交回原版兜底；下一次建国仍经统一建国门面重新判定，不能把 holder 直接追认为太祖 |

**硬规则：**

- **TrySelectKing / TrySelectClanChief / FindExtinctionHeir** 捕获异常后返回 false 或 null，不把异常抛给 Harmony。
- 门面内部才允许读 **LineageLedger**、**DataS**、**LineageRules** 和 **GenealogyArchive**；补丁只传事件与写回结果。
- 门面不得修改 **LineageRules** 的静态配置；配置只由 **PatriarchalConfig** 读取一次。
- **EnsureDynasticInstitutions** 必须幂等：已有 royal_clan_id 就返回；没有首都或 founder 已死则只保留 dynasty_founder_id，等下次 tick 再补。
- 皇家氏族宗主 = 国王的例外保留，但只能经 **TrySelectClanChief(..., pRoyalClan: true, ...)** 返回，补丁不得自行把国王塞进宗子。

**测试：**

- [x] 状态机纯逻辑测试（用枚举和整数，不引用 Kingdom）：10 组，46 条断言；覆盖 None→Dynastic、None→Provisional、Dynastic→Provisional（异性承接/城主兜底）、Provisional 不自动转正、旧朝血亲复统、清空无残留、新朝换太祖、非法太祖不改状态、临时建国不覆盖旧朝。
- [x] **verify-build** 通过（0 error / 0 warning）；succession-sim 631/0，ledger-sim 20/326/0，assets OK。
- [x] 此 Task 不接补丁，避免状态机和补丁同时改导致无法定位。
- 说明：TrySelectKing / TrySelectClanChief / FindExtinctionHeir / TrySplitBranch 本轮只保留保守失败返回值，真实选择逻辑分别在 Task 6 与 Task 8 接通。

**提交：**

~~~powershell
git add Code/Lineage/PatriarchalSystem.cs Code/Lineage/PolityStateStore.cs Code/Lineage/PolityStateMachine.cs Tools/sim/PolityStateMachineSim.cs Tools/sim/SuccessionSim.csproj Tools/sim/Program.cs
git commit -m "feat(lineage): add patriarchal facade and polity state"
~~~

---

### Task 6: 王位继承与绝嗣收口

**目标：** 王位只经宪法排序；绝嗣遍历从故王子女出发，中间人不合格仍下探，血亲始终高于城主。

**状态：已完成（2026-11-04）**。`PatriarchalSystem.TrySelectKing` / `TrySelectFromLeaders` / `FindExtinctionHeir` 已接通宪法与 `LineageExtinctionSearch`；候选池改为“皇家氏族成员 + 本国全部存活血亲”，一律经 `GenealogyArchive.Prove` 判定，Unknown/Unrelated 不进池；`KingdomSuccessionPatch` 已收缩为安全壳，不再直接调用 `LineageRanker`/`LineageRuleCore`/`ExtinctionFinder`，也不再自行读 `last_king_*` 重排。新增 `Tools/sim/LineageExtinctionSearchSim.cs` 10 组用例。最终 `run-checks.ps1` 全绿：build 0 error/0 warning、succession-sim 649/0、ledger-sim 20/326/0、assets OK。

**Files:**
- Modify: **Code/Utils/LineageRanker.cs**
- Rewrite: **Code/Utils/ExtinctionFinder.cs**
- Create: **Code/Lineage/LineageExtinctionSearch.cs**
- Create: **Tools/sim/LineageExtinctionSearchSim.cs**
- Modify: **Code/Patches/KingdomSuccessionPatch.cs**
- Modify: **Tools/sim/SuccessionSim.csproj**
- Modify: **Tools/sim/Program.cs**

**LineageRanker 改造：**

- 输入从“当前活着的 Clan.units”改为“门面给出的 Actor 集合 + GenderLaw + DescentLaw + RootId”。
- 每个 Actor 产出 **SuccessionCandidate**：Id、FatherId、MotherId、Generation、BirthOrder、Female、Adult、Alive、Eligible、IsPrimaryConsortChild。
- 已故中间祖先不进入候选，但必须已由 **GenealogyArchive** 采集，供 Prove 使用；不得因为不在 Clan.units 就丢证明。
- 排序全部交给 **PatriarchalConstitution**；Ranker 只做适配，不再写 tier 判断。

**LineageExtinctionSearch 纯逻辑：**

~~~csharp
public sealed class LineageExtinctionSearch
{
    public LineageExtinctionSearch(KinGraph pGraph);

    public ExtinctionPlan Build(
        long pDeadKingId,
        GenderLaw pGender,
        DescentLaw pDescent,
        Func<long, bool> pIsEligible,
        Func<long, bool> pIsSpouse,
        IReadOnlyList<long> pCityCandidates);
}

public sealed class ExtinctionPlan
{
    public IReadOnlyList<long> BloodCandidates;
    public IReadOnlyList<long> CityCandidates;
}
~~~

遍历规则：

1. 种子是故王的全部子女，按出生序，女儿先入队；不要求种子本人合格。
2. BFS 只沿 **LegalChildren** 下行；平权模式双线，父系只走父，母系只走母。
3. 中间人不合格、已死亡、已婚外地、已是别国国王，都继续展开其子女；visited 防环。
4. 排除故王本人、故王配偶、last partner、重复 id。
5. 血亲候选按“距故王代数近 → 出生序 → 成人 → id”排序；血亲列表非空时，城主列表不得插到前面。
6. 城主候选只在血亲为空时使用。无血缘城主被选中时不写 dynasty_founder_id，王国转 Provisional，城主为 provisional_holder_id。
7. 遍历不设代数上限；超过 graph.Count + 1 视为损坏，停止并记录，不静默接受。

**KingdomSuccessionPatch 新流程：**

- [x] 入口只保留安全壳：取 previous、记录 __state、缓存必要 id，然后调用 **PatriarchalSystem.TrySelectKing**。
- [x] 删除补丁内对 **LineageRanker**、**LineageRuleCore**、**LineageRules** 的直接调用，删除自行读 last king 后重排的逻辑；last king 只作为参数传给门面。
- [x] 门面返回 null 时，prefix 返回 true 让原版兜底；返回非 null 时才写 __result 并修 **royal_clan_id**。
- [x] 无皇家氏族时，种族必须从 kingdom 的原始种族或 getSpecies 取，禁止以 null 调 ResolveGenderMode 导致精灵丢平权。
- [x] 绝嗣分支只调用 **PatriarchalSystem.FindExtinctionHeir**，不再在补丁里 new ExtinctionFinder 或拼候选。
- [x] 王位交接后调用 **PatriarchalSystem.EnsureDynasticInstitutions**；Provisional 时跳过。

**测试，至少 10 条：**

| 用例 | 期望 |
|---|---|
| MinorSonBeatsAdultBrother | 幼子优先 |
| MinorGrandsonBeatsAdultUncle | 幼孙优先 |
| DeadSonLineContinues | 已故儿子之孙仍属直系 |
| NoBloodThenCity | 血亲为空才用城主 |
| IneligibleDaughterStillExpands | 女儿不合格，其子仍被找到 |
| SpouseExcluded | 配偶不继位 |
| DuplicateVisited | 重复子女不产生重复候选 |
| BloodAlwaysBeforeCity | 有任一血亲时城主不入选 |
| UnrelatedCityMarksProvisional | 城主继位不写王朝始祖 |
| DeepExtinctionBeyondEight | 十二代仍可找到 |

- [x] 迁移 **Tools/sim/Program.cs:308-314** 的旧断言：成年城主压过幼年女系后代属于旧口径，改为幼年血亲优先；其他旧用例保留。
- [x] 运行 succession-sim，预期新旧用例全绿；若有失败，逐条标注对应 C 条文，不得直接删用例。

**提交：**

~~~powershell
git add Code/Utils/LineageRanker.cs Code/Utils/ExtinctionFinder.cs Code/Lineage/LineageExtinctionSearch.cs Code/Patches/KingdomSuccessionPatch.cs Tools/sim/LineageExtinctionSearchSim.cs Tools/sim/Program.cs Tools/sim/SuccessionSim.csproj
git commit -m "feat(lineage): route kingship and extinction through constitution"
~~~

---

### Task 7: 建国统一收口

**状态：代码已完成（2026-11-04）。** 静态校验全绿；实机与新档审计待补。

**目标：** 世界首文明、普通建国、叛乱、神启、破碎王冠全部在建国调用之前过同一道门禁；女性、死者、非文明成员一律 Rejected，不进入建国调用，不建城、不立族、不建 Provisional 朝、不找同城男性替身。全女世界没有文明，这是正确结果，不是故障。

**Files:**
- Rewrite: **Code/Patches/KingdomFoundingPatch.cs**
- Modify: **Code/Patches/ClanFoundingPatch.cs**
- Modify: **Code/Lineage/PatriarchalSystem.cs**

**门禁入口：**

| 入口 | 补丁函数 | 女性处理 |
|---|---|---|
| KingdomManager.makeNewCivKingdom（总闸） | before_make_new_civ_kingdom | __result=null，return false |
| Actor.buildCityAndStartCivilization（世界开局） | before_build_city | __result=false，保持游民 |
| BehJoinCity.execute（中立城入城） | before_join_city | __result=BehResult.Stop |
| KingdomBehCheckKing.checkKingdomChaos（无王多城） | before_check_kingdom_chaos | 无男性城主可立则跳过 |
| KingdomBehCheckKing.checkShatteredCrownEvent（破碎王冠） | before_shattered_crown | 宗室有女性候选则跳过 |
| City.useInspire（神启） | before_use_inspire | return false |
| DiplomacyHelpersRebellion.startRebellion（叛乱） | before_start_rebellion | return false |
| City.makeOwnKingdom（残余兜底） | before_make_own_kingdom | __result=null，return false |

- 门禁统一调用 **PatriarchalSystem.CanFoundKingdom**，其实现是 **EvaluateFounding(...).Kind == Dynastic**，不另写性别判断。
- 不在 makeNewCivKingdom 的 postfix 里“事后不写键”；那只会让女性仍然当开国国王。必须在调用前拒绝。
- 不返回 null 给会解引用的调用链：checkShatteredCrownEvent、startRebellion、useInspire 都已前置拦截；makeOwnKingdom 的 null 只作为最后兜底。
- 删除 FindStandIn、反射重入、成年儿子/同族男性/同城男性替换。儿子只能走正常王位继承，不能冒充开国太祖。
- **ClanManager.newClan** 前置门禁 **before_new_clan**：CanFoundClan 失败返回 null；女性仍可归宗、入别支，但不得成为新氏族或小宗始祖。

**法统写回：**

- **makeNewCivKingdom** postfix 调 **PatriarchalSystem.ApplyFounding(__result, EvaluateFounding(king))**，男性开国即写 polity_authority=Dynastic 与 dynasty_founder_id。
- 建国瞬间还没有城市/氏族，EnsureDynasticInstitutions 会早退；在以下 postfix 补一次：
  - **Actor.buildCityAndStartCivilization** 成功后；
  - **City.makeOwnKingdom** 成功后；
  - **BehJoinCity.execute** 建新国成功后。
- 三处都必须幂等：已有可用 royal_clan_id、无首都、太祖已死、太祖不是国王、太祖无氏族时直接返回。
- 立族仍受 **LineageRules.FOUND_CLAN_ON_NEW_KINGDOM** 控制；关闭时只写法统，不 newClan。
- ApplyFounding 的 Provisional 分支只可能出现在“男性 + 配置禁止立统”的未来路径；当前门禁只放行 Dynastic，女性永远到不了 Provisional。

**测试：**

- [x] **verify-build** 0 error、0 warning。
- [x] **run-checks** 全绿：succession-sim 649/0、ledger-sim 20 cases/326 assertions/0、assets 437/42/604。
- [x] 静态检查：**KingdomFoundingPatch.cs** 无 FindStandIn、无 getKingFromLeaders、无按性别挑儿子的循环、无直接读 MALE_ONLY_FOUNDING。
- [x] 六个建国入口 + makeNewCivKingdom 总闸 + ClanManager.newClan 门禁均已挂接；日志前缀 [CN_Founding]。
- [ ] 新存档跑 **Tools/scripts/audit-save.py**，验收“女性开国 = 0”；需要用户进游戏产生新档后执行。

**提交：**

~~~powershell
git add Code/Patches/KingdomFoundingPatch.cs Code/Patches/ClanFoundingPatch.cs Code/Lineage/PatriarchalSystem.cs
git commit -m "feat(lineage): gate kingdom and clan founding before creation"
~~~

---

### Task 8: 氏族立族、收族、分宗

**目标：** 归宗/入别支允许女性；新立族、小宗始祖只允许合格男性；收族和分宗只沿合法单线证明，不再用全局 generation 或双线 IsDescendantOf。

**进度（2026-11-04）：** 分宗命名与大宗小宗页两个子项已完成并全绿；立族门禁、收族、宗祧、分宗迁移尚未开始，Task 8 整体未完成。

**Files:**
- Modify: **Code/Patches/ClanFoundingPatch.cs**
- Modify: **Code/Patches/ClanLineagePatch.cs**
- Modify: **Code/Patches/ClanBranchSplitPatch.cs**
- Modify: **Code/Patches/ClanSuccessionPatch.cs**
- Modify: **Code/Lineage/PatriarchalSystem.cs**
- Create: **Code/Lineage/BranchNaming.cs**
- Modify: **Code/Utils/KinUtils.cs**
- Create: **Tools/sim/ClanLineageSim.cs**
- Create: **Tools/sim/BranchNamingSim.cs**
- Create: **Code/UI/ClanTreeModel.cs**
- Create: **Code/UI/ClanTreeWindow.cs**
- Create: **Tools/sim/ClanTreeModelSim.cs**
- Modify: **Code/UI/ClanHistoryTab.cs**
- Modify: **Code/Patches/ClanWindowTabPatch.cs**
- Modify: **Locales/ch.json**
- Modify: **Locales/cz.json**
- Modify: **Tools/sim/SuccessionSim.csproj**
- Modify: **Tools/sim/Program.cs**

**已完成：分宗命名（宪法 8.5.9）**

- 新增 **Code/Lineage/BranchNaming.cs** 纯字符串规则，不引用游戏类型；`Build(rootName, parentName, founderName, surname, isTaken)`。
- 基准是**根宗名**：沿 `parent_clan_id` 上溯到无父根宗，嵌套分宗不在父宗名上无限叠加。
- 根干 + 别子名 + 支后缀；根后缀「氏/家」改「氏」，家族/血脉/氏族/部族/部落原样保留。
- 中文直拼（玄月台武氏 → 玄月台武翰野氏）；含「·」/空格/连字符用「·」分隔（绿谷家族 → 绿谷·阿斯塔妮娅家族，狂战部落 → 狂战·卡扎克部落）。
- 重名先插入直接父宗别子名（玄月台武翰野朔风氏），仍重名用「二房/三房」或「·2/·3」。
- `KinUtils.RenameAsBranch(Clan, Actor, Clan pOrigin = null)` 只做游戏对象适配；旧档父宗名不带根干时从族姓回退。
- 新增 **Tools/sim/BranchNamingSim.cs** 12 条断言，覆盖中文、无地名、家改氏、精灵、兽人复名、血脉、嵌套、同名、旧档父宗、房号、空名、复名提取。
- 验证：verify-build 0 error / 0 warning；succession-sim 661/0；ledger-sim 20 cases/326 assertions/0；assets 437/42/604 OK。

**已完成：大宗小宗页（UI）**

- 入口两层：氏族统计页顶部「大宗小宗 / 查看」统计行；世系页第三个切换页签「大宗小宗」。两处打开同一整屏浮层。
- **Code/UI/ClanTreeModel.cs** 纯数据层：只按 `parent_clan_id` 建树；根按 Tier→Generation→Id，子按同级排序；选中树整组置顶；父宗缺失作失宗根；父子成环不死循环。
- **Code/UI/ClanTreeWindow.cs** 整屏浮层：遮罩 + 原版九宫格边框 + 标题条 + 关闭/回到本宗 + 摘要 + 自建 `ClanScrollList`；行内缩进/连线、左缘金色选中条、「大宗/小宗」badge、族名、始祖/宗子/人数、GPS 图钉定位现任宗子。
- **Code/UI/ClanHistoryTab.cs** 加第三页签；**Code/Patches/ClanWindowTabPatch.cs** 复用 `StatsWindow.showStatRow` 反射签名加统计行，行名 `cn_clan_tree_entry`，重复调用先查重。
- 本地化各加 16 键；`Tools/sim/ClanTreeModelSim.cs` 21 条断言。
- 验证：build 0 error / 0 warning；succession-sim 682/0（原 661，+21）；ledger-sim 20/326/0；assets 437/42/604 OK。
- 未实机验收：统计行反射、第三页签排布、整屏滚动、行线缩进、图钉跳人物均需重启游戏复验。

**立族门禁：**

- **EvaluateClanFounding** 使用出生固化上下文；不得重新读父母文化。
- 归宗 JoinOrigin、入别支 JoinBranch：允许女性，只要 origin/branch 有位置且合法。
- FoundNew、FoundSubline：必须 **!Female && EligibleAsFounder**。女性不得成为新氏族始祖或小宗始祖。
- 没有本宗、没有别支、又不满足立统资格 → Reject；不得悄悄找同城男性代立，也不得退回“最年长成员”。
- 成年无族者的“归宗 → 入别支 → 别子立族”顺序保留，但每一步都经门面。

**收族：**

- **ClanLineagePatch.CollectFounderLine** 改为调用 **GenealogyArchive.Repository.LegalDescendants(founder, mode, 3)**；保留“向下收三代”的规模边界，但只收合法单线后代。
- 女儿可作为氏族成员被收；父系模式下不沿女儿继续向下收其子女，母系模式镜像。
- 建族瞬间 original 的 convertFamilyToClan 先拉人、后写族姓的时序不变；CollectFounderLine + NormalizeOne 仍负责补改姓。
- 任何证明 Unknown 的人不强行入族；记录计数与原因，不阻塞建族事务。

**ClanSuccessionPatch：**

- 皇家氏族：宗主 = 国王，经 **TrySelectClanChief(..., pRoyalClan: true, pKing, ...)**；不得自行把 king 塞进宗子。
- 普通氏族：经 **TrySelectClanChief(..., false, null, ...)**。
- 无合格宗子：返回 null，让原版 getNextChief 兜底；不得拿全局 generation 最近的人冒充宗祧。
- 新宗子上任后调用 **PatriarchalSystem.TrySplitBranch**；分宗失败不影响宗子更替。

**分宗，严格按礼制与证据：**

1. 候选必须是成年、在族、男性、合法后代。
2. 距始祖世数用 **GenealogyProof.DownDepth**（founder→candidate 的 Direct 证明），不用 Actor.generation，也不用 creator time。
3. 条件：世数 >= BranchSplitGeneration、SplitsUsed < MaxSplitsPerChief、不在宗子直系上。
4. “不在宗子直系” 用证明判断：candidate 不是 chief 的祖先，且 chief 不是 candidate 的后代；candidate == chief 直接排除。
5. 迁移范围：candidate 及其全部合法后代，**不设 depth < 4 硬截断**；只迁当前同族成员。
6. 新族规模受 **MAX_CLAN_SIZE** 约束：按距 candidate 近→远、出生序迁移；达到上限就停止迁移，未迁者留在原族，日志记录数量。
7. 新族 parent_clan_id、clan_tier=2、founder_generation 重算沿用现有创建流程；族名必须按 8.5.9 重新生成，创建失败则不迁移任何成员。
8. 分宗候选选择顺序：世数更远 → 年龄更长 → 出生序 → id，保证确定性。
9. 命名必须与**根宗**可见关联，不能只保留族姓；不得与本宗、直接父宗或同世界其他氏族同名。中文、西幻、精灵、兽人、矮人同一套规则，不得因姓名含「·」跳过。

**测试，至少 8 条：**

| 用例 | 期望 |
|---|---|
| FemaleCanJoinOrigin | 允许 |
| FemaleCannotFoundNewClan | Reject |
| FemaleCannotFoundSubline | Reject |
| LegalLineOnlyRecruit | 女儿入族，女儿之子女不入父系族 |
| MatriarchalMirror | 母系收族镜像 |
| SplitUsesProofDepth | 全局 generation 乱写也不影响 |
| SplitMigratesDeepDescendants | 第 6 代后代仍迁走 |
| SplitRespectsSizeCap | 超上限停止迁移，原族留人 |

**命名测试（已完成）：**

| 用例 | 期望 |
|---|---|
| ChineseKeepsRootPlace | 玄月台武氏 + 武翰野 → 玄月台武翰野氏 |
| RootlessClan | 鲍氏 + 鲍乐问 → 鲍乐问氏 |
| ClanSuffix家To氏 | 灵霄阁路家 + 路子龙 → 灵霄阁路子龙氏 |
| ElfFamilySuffix | 绿谷家族 + 阿斯塔妮娅·绿谷 → 绿谷·阿斯塔妮娅家族 |
| OrcTribeCompoundName | 狂战部落 + 卡扎克·哈格尔·暴熊 → 狂战·卡扎克部落 |
| BloodlineSuffixKept | 风语血脉 + 阿斯塔妮娅·风语 → 风语·阿斯塔妮娅血脉 |
| NestedUsesRoot | 嵌套分宗仍回根宗取干 |
| CollisionInsertsParent | 与兄弟支同名时插入父宗别子名 |
| LegacyParentName | 旧档父宗名不以根干开头仍能命名 |
| RootClashOrdinal | 根宗同名时用「二房」兜底 |
| EmptyFounder | 返回 null，不写空名 |
| WesternCompoundGiven | 复名只取第一段 |

- [x] 分宗命名纯逻辑测试已接入 succession-sim，不引用游戏对象。
- [ ] 纯逻辑测试用 KinGraph 构造，不引用游戏对象。
- [ ] 运行 succession-sim 与 verify-build；确认 ClanBranchSplitPatch 不再出现 **KinUtils.IsDescendantOf** 和 **depth < 4**。

**提交：**

~~~powershell
git add Code/Patches/ClanFoundingPatch.cs Code/Patches/ClanLineagePatch.cs Code/Patches/ClanBranchSplitPatch.cs Code/Patches/ClanSuccessionPatch.cs Code/Lineage/PatriarchalSystem.cs Code/Lineage/BranchNaming.cs Code/Utils/KinUtils.cs Tools/sim/ClanLineageSim.cs Tools/sim/BranchNamingSim.cs Tools/sim/Program.cs Tools/sim/SuccessionSim.csproj
git commit -m "feat(lineage): enforce legal-line clan founding and root-linked branch names"
~~~

---

### Task 9: 补丁薄适配与旧实现退场

**目标：** 补丁只做三件事：转发事件、填 __result、写回游戏对象。任何礼制判断都不在补丁里。

**Files:**
- Modify: **Code/Patches/PatriarchyPatch.cs**
- Modify: **Code/Patches/ActorAgeNamePatch.cs**
- Modify: **Code/Patches/ClanFoundingPatch.cs**
- Modify: **Code/Patches/ClanLineagePatch.cs**
- Modify: **Code/Patches/ClanBranchSplitPatch.cs**
- Modify: **Code/Patches/KingdomSuccessionPatch.cs**
- Modify: **Code/Patches/ClanSuccessionPatch.cs**
- Modify: **Code/Patches/KingdomFoundingPatch.cs**
- Modify: **Code/Patches/LineageLedgerPatch.cs**
- Modify: **Code/Utils/ExtinctionFinder.cs**

**逐文件责任：**

| 文件 | 只保留 | 删除 |
|---|---|---|
| PatriarchyPatch | 出生时调 ResolveForBirth、CaptureActor、写 origin/排行 | 自行 ResolveLineParent、读文化、直接决定入族 |
| ActorAgeNamePatch | 一岁读已固化 context，重试入族 | 父文化优先判断 |
| ClanFoundingPatch | 转发成年无族事件、调 EvaluateClanFounding | 读父母文化、自行归宗/入支判断 |
| ClanLineagePatch | newClan/setClan 后调 CaptureFounderLine、NormalizeOne | CollectFounderLine 内直接 getChildren 三层、双线 IsDescendantOf |
| ClanBranchSplitPatch | 转发新宗子事件、调 TrySplitBranch、执行迁移 | depth < 4、全局 generation、KinUtils.IsDescendantOf |
| KingdomSuccessionPatch | 取 previous、调 TrySelectKing、填 __result、修 royal_clan_id | LineageRanker/LineageRuleCore/LineageRules 直接调用、自行绝嗣 |
| ClanSuccessionPatch | 转发、调 TrySelectClanChief、填 __result | 自行判断皇家宗主/最年长、直接读 last chief |
| KingdomFoundingPatch | 统一建国门面、ApplyFounding | FindStandIn、反射重入、性别替换、直接 newClan |
| LineageLedgerPatch | 生命周期转发 GenealogyArchive | 自行 Load/Save/Reset 图 |
| ExtinctionFinder | 适配为 LineageExtinctionSearch 的 Actor 包装 | 自行 BFS、全族女性起点、成功后只展开 |

**统一约束：**

- prefix 返回 false 时必须填好 __result；填不出就返回 true 交回原版。
- 补丁不得读 **LineageRules** 做礼制判断；配置只由 PatriarchalConfig 在启动时读取。
- 补丁不得用 **Actor.generation**、**created_time**、**Clan.units 顺序** 推继承。
- 补丁不得保存继承候选列表；候选由门面现算。
- 补丁初始化幂等：重复 Initialize 不得重复注册事件或叠加缓存。
- 失败一律 catch + 日志 + 返回原版，不得让游戏崩溃。

**旧实现退场：**

- [ ] 把 **Code/Utils/LineageRuleCore.cs** 的旧 PickId 标为 obsolete，并从所有生产路径移除引用；Task 10 再决定删除或改成转发壳。
- [ ] 把 **Code/Utils/LineageRanker.cs** 改成纯适配器；不再有 tier/成人过滤。
- [ ] 把 **Code/Utils/ExtinctionFinder.cs** 改成薄包装；旧遍历算法删除。
- [ ] 确认 **Code/Patches/ClanFoundingGatePatch.cs** 未创建；门禁在 PatriarchalSystem。
- [ ] 运行 **grep** 静态检查（在仓库根执行）：

~~~powershell
rg -n "LineageRuleCore|LineageRules|ExtinctionFinder|LineageRanker" Code/Patches
rg -n "FindStandIn|MALE_ONLY_FOUNDING|ADULT_FIRST" Code/Patches
rg -n "IsDescendantOf|depth < 4|created_time" Code/Patches/ClanBranchSplitPatch.cs
~~~

预期：前两条只允许出现在注释或 using 之外的 0 处；第三条 0 处。若确有需要，先改门面接口，不在补丁里开口子。

- [ ] 运行 **verify-build**，0 error、0 warning；逐个补丁确认没有静默异常日志。

**提交：**

~~~powershell
git add Code/Patches Code/Utils/LineageRanker.cs Code/Utils/ExtinctionFinder.cs Code/Utils/LineageRuleCore.cs
git commit -m "refactor(lineage): reduce harmony patches to adapters"
~~~

---

### Task 10: 文档、架构守门与全量验证

**目标：** 让文档与新宪法一致，让后续改动无法再把礼制塞回补丁，并留下可复现的验证记录。

**Files:**
- Modify: **docs/SUCCESSION_SPEC.md**
- Modify: **docs/CLAN_SPEC.md**
- Modify: **docs/DECISIONS.md**
- Modify: **docs/HANDOVER.md**
- Modify: **docs/BACKLOG.md**
- Create/Modify: **docs/LINEAGE_CHANGES.md**
- Create: **Tools/scripts/check-lineage-architecture.ps1**
- Modify: **Tools/scripts/run-checks.ps1**

**文档改写要点：**

- **SUCCESSION_SPEC.md:17-35**：删除旧共享顺序和全池成人优先；改为君统/宗祧两套档位、Direct 证明、幼子与承重孙优先、Unknown 不直系。
- **SUCCESSION_SPEC.md:69-86**：绝嗣改为故王子女起 BFS、中间人不合格仍下探、血亲高于城主、无血亲城主只作 Provisional。
- **CLAN_SPEC.md:6-9、27-33**：明确女性可作既有氏族成员、可归宗/入别支，但不得 FoundNew/FoundSubline；收族只收合法单线三代。
- **CLAN_SPEC.md:51-66**：五服分宗改用 founder→candidate 的证明深度，不按全局 generation；迁移不设四层硬截断，受新族规模上限。
- **DECISIONS.md**：新增 **D26 宗法宪法整合**，逐条声明 D20-D22 中“成人跨档、断链按直系、女性建国找替身、宗祧看全局代差”已被废止；旧条目保留并加“已被 D26 取代”标记，不删除历史。
- **HANDOVER.md**：更新当前状态、已实现入口、未实机验证项、回滚点。
- **BACKLOG.md**：关闭或改写 N12/N13/N16 等与新规则冲突的条目；保留未做的立嗣、过继、族产。
- **LINEAGE_CHANGES.md**：写本轮行为变化、旧档迁移、玩家可见差异。

**架构守门脚本：**

~~~powershell
# Tools/scripts/check-lineage-architecture.ps1
# 失败即 throw，run-checks 捕获后整体失败
~~~

检查项：

1. **Code/Patches/*.cs** 不得包含 **LineageRuleCore**、**LineageRules.**、**ExtinctionFinder**、**LineageRanker**（注释除外）。
2. **Code/Patches/*.cs** 不得包含 **FindStandIn**、**getKingFromLeaders**、**MALE_ONLY_FOUNDING**、**ADULT_FIRST**。
3. **Code/Patches/ClanBranchSplitPatch.cs** 不得包含 **IsDescendantOf**、**depth < 4**、**created_time**。
4. 纯逻辑文件 **PatriarchalTypes/PatriarchalConfig/PatriarchalConstitution/GenealogyRepository/LineageCulturePolicy/LineageExtinctionSearch** 不得出现 **UnityEngine**、**Actor**、**Kingdom**、**Clan**。
5. 运行时唯一入口检查：**Code/Patches** 中对 **GenealogyArchive**、**PatriarchalSystem**、**PatriarchalContextResolver** 的调用必须存在；缺失说明又绕回旧实现。
6. 允许清单：**LineageLedger** 只在 **GenealogyArchive** 与 UI 中使用；**DataS** 键只在 **DataS.cs** 定义。

- [ ] 脚本用 **Get-ChildItem + Select-String**，不依赖 rg；Windows PowerShell 5.1 可运行。
- [ ] **run-checks.ps1** 在 assets 之后调用 architecture 检查；失败时打印违反文件与行号。
- [ ] 故意改一行测试脚本能失败，再改回；确认守门不是空跑。

**全量验证：**

~~~powershell
Tools/scripts/run-checks.ps1
git diff --check
git status --short
~~~

通过标准：

- verify-build：**0 Error(s), 0 Warning(s)**。
- succession-sim：旧场景 + 新宪法 + 谱系 + 绝嗣 + 氏族分宗全部通过；输出带总数。
- ledger-sim：version 3 读取、version 4 往返、context 持久化通过。
- assets：OK。
- architecture：0 违反。
- git status 只有预期文件；**.workbuddy/**、**.zcode/** 仍为未跟踪，未删除、未提交。

**验收矩阵：**

| 条文 | 验收用例或证据 |
|---|---|
| C1 一国一法统 | 状态机 5 条 + PolityStateStore 无残留测试 |
| C2 两套法度 | 君统/宗祧 10 条宪法测试 |
| C3 立统与继承分离 | FemaleFoundingIsProvisional、FemaleCannotFoundNewClan、FemaleCanJoinOrigin |
| C4 直系先于旁支 | MinorSonBeatsAdultBrother、MinorGrandsonBeatsAdultUncle |
| C5 成人只同档比较 | 排序键测试、无全池成人过滤 |
| C6 诸子论长幼 | 同档 BirthOrder 测试 |
| C7 证据裁判 | 12 条 GenealogyRepository 测试，Unknown 全拒 |
| C8 女性承接是兜底 | 异性承接只在最后一档；宗祧女性按模式拒绝 |
| C9 建国统一收口 | 5 条路径静态检查都指向 makeNewCivKingdom |
| C10 女城主不造伪朝 | 无 FindStandIn；Provisional 不立族、不写 founder |
| C11 法理线出生固化 | LineageCulturePolicy 6 条 + 出生/一岁同 context |
| C12 绝嗣遍历不截断 | IneligibleDaughterStillExpands、DeepExtinctionBeyondEight |
| C13 礼制只在一处 | architecture 脚本 0 违反 |

**未实机验证，必须写进 HANDOVER：**

- 真实 Harmony 签名是否与计划假设一致；若不一致，只改适配器。
- 世界首文明没有城市时 EnsureDynasticInstitutions 的补建时机。
- 女性 Provisional 统治者死亡后的原版兜底行为。
- 皇家氏族宗主=国王与普通宗祧切换时的 UI 显示。
- 旧存档 v3 升级 v4 后的世系页、传承核查页。

**最终提交：**

~~~powershell
git add docs Tools/scripts/check-lineage-architecture.ps1 Tools/scripts/run-checks.ps1
git commit -m "docs(lineage): codify patriarchal constitution and verification"
~~~

---

## 计划完成定义

- [ ] Task 3-10 全部勾选；提交按用户批次要求执行，不强制每个 Task 独立提交。
- [ ] 宪法 C1-C16 在验收矩阵中都有可执行证据，不靠口头说明。
- [ ] 运行代码中不存在第二套继承顺序；补丁不再读文化、全局 generation 或 last king 做礼制判断。
- [ ] 女性只能承接既有法统，不能成为新王国太祖、新氏族始祖或小宗始祖。
- [ ] 合法幼子、已故合法儿子的直系后代优先于成年旁支；诸子仍按长幼。
- [ ] 五种建国路径同规；女性无男性立统资格时进入 Provisional，不立族、不找替身。
- [ ] 旧档缺证据保守 Unknown，不猜直系；v3 账本可读，v4 可往返。
- [ ] 全量 run-checks 全绿；未实机项已列明，不把静态通过说成实机通过。

## 风险与回滚

| 风险 | 处置 |
|---|---|
| 补丁签名与假设不符 | 只改适配器，宪法和纯逻辑不动 |
| 旧档 context 缺失导致继承变保守 | 记录 Unknown 计数；提供一次性重建工具，但不实时猜 |
| 绝嗣 BFS 在大世界上变慢 | visited + 只沿合法子女；先测 3000 节点，超过预算记录并分批 |
| 分宗迁移过多成员 | 受 MAX_CLAN_SIZE 限制，超限停止并记录 |
| Provisional 长期无法转正 | 保持非王朝，不追认太祖；后续另开“新朝建立”设计，不在本轮硬塞 |
| 需要回滚 | 按用户批次 commit；按 Task 10 → 3 逆序 revert，不重置未跟踪目录 |

---

<!-- PLAN_COMPLETE -->

