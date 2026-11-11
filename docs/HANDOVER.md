# 交接文档

接手入口。先看完本文，再按第三节决定读哪份细节文档。
`AGENTS.md` 管「改代码要守什么规矩」，本文管「现在是什么状态、东西在哪、哪里还没做完」。

---

## 一、当前状态（2026-11-12）

**2026-11-12 账本中途写盘污染存档修复 + 三处小修（D144，T-20261112-001；静态门禁通过，待实机）**：外部代码评审（用户转来截图）指出的问题按 B 档落地四修。①**账本落盘根因修复**：`Flush`/`FlushChronicle` 原每 1.5 秒把整套账本写进 `_folder`（= 当前读档槽），导致「读 100 年档→玩到 150 年不存档→重读同槽」账本超前、`ReconcileReigned` 把弃线人物并进 `reigned_ids`、原版 ID 回退后账本挂错人/国。现正式账本唯一写入口为 `after_save_world` 的 `Save(folder)`（`WriteTo` 只写文件、返回 bool、不再改 `_folder`）；`Flush` 只写诊断快照 `Application.persistentDataPath/ChineseName/diag-ledger/cn_lineage_ledger.diag.json`（失败仅 LogWarning、读档不读）；`ExportRaw` 改为 `SnapshotJson()` 导当前内存态、不再复制存档账本，删掉失去调用方的 `ExportCenter.Copy`；DTO 与 `FILE_VERSION=14` 未动，`Load` 仍只读存档目录。②**删 `Config.isEditor = true`**（`Code/ModClass.cs` 原 :47；全仓 isEditor 引用归 0）。③**起名补丁异常保护**（`Code/Patches/ActorNamePatch.cs`）：`set_actor_name` 整段 try/catch、只记一次日志并回退原版起名；`ResolveSurname` 四个 pending 分支加单边判空（原为双 `== null` 才回退，单边 null 会 NPE）；`makeBaby` 加 finalizer 清 stale 父母引用。④**ClanSizePatch 收窄**（`Code/Patches/ClanSizePatch.cs`）：`on_get_max_members` 只保留 `__result == 0` 分支，删 5/12/1000 替换（原会二次改写外部来源）。静态验证：`run-checks.ps1` 退出码 0、`all checks passed`（11 步全绿；build 0 error / 0 warning；succession 1229/0；ledger **201 用例 / 4043 断言 / 0 失败**，新增 6 条落盘回归（含写失败不改槽、换槽保存）；naming-sim 7858/81/8/0；naming-runtime 6/52290/15259/0；assets 563/42/605；realm-suffixes 未分类 0；name-quality 0 error / 27 warnings；vanilla-contract 89 处；architecture 0；日志 `_tmp/checks-run-002740.log`）。守卫审查（code-elegance-review）结论**无必修**，采纳 4 条建议：`ClanSizePatch` 懒补丁路径首帧按新档位重映射、诊断快照写失败日志只报首次（写成功后重新武装）、`Flush` 只写诊断快照后的注释同步、`after_save_world` 的「`__result != null` 不代表地图写盘成功」边界注释。账本 7 文件已单独提交 `c3349ff`（`chore/batch-save-20261109`，**未 push**）；三处小修未提交。**未实机**：`after_save_world` 落盘时序、诊断目录在真实 persistentDataPath 下可写、读档账本不超前、删 isEditor 的实际影响、try/catch 是否吞掉真异常、finalizer 时序均待实机；按 `CHECKLIST_INGAME.md` §47 验收。

**2026-11-12 模组介绍页与设置入口（T-20261111-012；静态门禁通过，待实机）**：用户要一份随模组分发的网页介绍，并在模组设置里开跳转按钮；文案要求冷静、客观、克制，带古风肃穆，风格与游戏 UI 同源。已落地：①新增 `介绍/index.html`（单文件离线、无外部资源；深漆底 #14170f、米白正文、金色只做名号与关键操作、朱色只做标记，楷体标题 / 宋体正文 / 雅黑小字，八章「卷首·弁言·正名·宗法·王统·编年·入口·问答」+「设置与兼容」+ 规则速查折叠 + 页脚，页脚留简体/繁体位）；②新增 `Code/UI/ModGuideEntry.cs`——NML 的 `ConfigItemType` 无按钮类型，沿用 `NameStyleWindow` 的范式，Harmony 挂 `ModConfigureWindow.OnNormalEnable/OnNormalDisable`，向「命名模式」Grid 注入「模组介绍」按钮，`Application.OpenURL` 打开 `模组目录/介绍/index.html`（`new Uri(path).AbsoluteUri` 转义中文），文件缺失或打开失败写日志并开提示窗；`OnNormalDisable` 清理按钮，可重入；③`Locales/ch.json`、`cz.json` 各加 `cn_mod_guide_entry`/`cn_mod_guide_title`；④`Tools/scripts/pack-release.ps1` 的 `$copyDirs` 与 `$requiredDirs` 加 `介绍`。静态验证：`verify-build` 0 error / 0 warning；`run-checks.ps1` 退出码 0、`all checks passed`（日志 `_tmp/checks.log`；未改规则层，各项数字继承上一轮）；页面用 Edge headless 核对 1440 桌面与 430 窄屏两档（数字卡由 flex 改 grid 修掉折行，窄屏单列）。**2026-11-12 补图**：原 3 处虚线占位已换成用户提供的 4 张实机截图——图一 本纪窗（编年节，540px 居中）、图二 氏族窗「世系」页签·历代宗子、图三 世系图（整宽）、图四 原版「历史」窗·世界全史（700px 居中）；均转为 WebP q86 以 data URI 内联，页面仍为单文件（约 242 KB），`_tmp/img/*.webp` 是中间产物不入包。**未进游戏**：设置窗按钮落位、点击跳转、不同分辨率遮挡待实机；未 commit / push / pack。

**2026-11-11 世界全史窗与导出落点（D142，T-20261111-010；静态门禁通过，待实机）**：用户点名三件事——世界尺度事件要有自己的入口、「全部导出」不该挂在国史窗、导出要按存档与时间落进模组的分类文件夹。已落地：①原版「历史」窗（world_history）内注入「世界全史」按钮（`Code/Patches/WorldChronicleEntryPatch.cs`，ScrollWindow.clickShow 与 WorldLogWindow.OnEnable 双 postfix、幂等、不碰播报内容），按钮挂在窗标题「历史」二字上方（m00684/m00685 实机反馈后由窗框下缘上移，取 `ScrollWindow.titleText` 顶边反算、无标题退窗框上沿），点开自建宽窗 `Code/UI/WorldChronicleWindow.cs`（单例、按年分节、长条目不截断、空书占位、窗内「全部导出」并显示真实路径）；②国史窗删除「全部导出」与 `ExportAll()`，只留单件导出；③`Code/Debug/WorldChronicle.cs` 纯逻辑只收五类（立国 / 亡国仅 Removed / 改朝 / 分裂子国视角 / 大战开战与收场），不收改名、单城得失、备注与二档灾异，战争起年失载整条跳过；成文按 m00685 修订：改朝写「无嗣可继，异姓承统」、战事收场直写「A胜，B败」/「两国罢兵」/「胜负未分」、亡国由最后一次失城反查「X为Y所灭」；清君侧/群雄逐鹿（DynasticSchism）本轮不入史（只记 LedgerEvent 且会被裁剪，入史须另立第六类，待用户确认）；④`ExportCenter` 根改 `模组目录/导出/`，动作目录 `存档N_yyyyMMdd-HHmmss`（未存档 `未存档_`，撞名 `_2`/`_3`，永不覆盖），不可写回退 `persistentDataPath/中文名导出` 并由 `LastRoot`/`UsedFallback` 报告，索引新增「导出目录」行；分类增 `07-世界全史`（《世界全史_第N年.txt》，空书写占位句）。静态验证：`verify-build` 0 error / 0 warning；六点修订后 `scripts/verify-ledger.ps1` 195 用例 / 3983 断言 / 0 失败（新增「亡国写灭国者」「改朝国号未变」）；上一轮完整 `run-checks.ps1` 退出码 0、`all checks passed`（继承 1229/0；当时 ledger 193/3974/0；naming-sim 7858/81/0；naming-runtime 6 cases / 52290；assets 563/42/605；realm-suffixes 未分类 0；name-quality 0 error / 27 warnings；vanilla-contract 89 处一致；architecture 0），六点修订后完整 `run-checks.ps1` 退出码 0、`all checks passed`（ledger 195 用例 / 3983 断言 / 0 失败，其余同上）。**未进游戏**，按 `CHECKLIST_INGAME.md` §46 验收（按钮位置与观感、宽窗排版与滚动、导出提示真实路径、多存档切换目录名、只读回退、三句文案）。未 commit / push / pack。

**2026-11-11 史书符号隔断、女性改朝太祖禁令与群雄逐鹿可观测性（D139–D141，宪法 v1.16，T-20261111-009；静态门禁通过，待实机）**：三项用户点名修复已落地。①**符号隔断与去叠字**：正文只用「」，事件专名（战名/盟名）整段括起、国号值括起，人名/国名/城名不加；`ChronicleText` 新增 `Quoted` / `HasWarSuffix` / `WarTitle` / `HasAllianceSuffix` / `AllianceTitle`，战名自带「之役/之战/之乱/起义/革命/反正/勤王/保卫战/决战」等后缀时不再补「之役」，盟名末字为「盟/会/约/军/邦」时不再补「之盟」；死亡战殁、开战/结年、同盟成立/解散、初号/国号全部走这组函数，save12 里的 10 条「之役之役」类今后不再产生。②**女性改朝太祖**：宪法 v1.16 新增 §11.21，废止 11.9.6a 的平权例外；`SuccessionKernel.PickLord` / `PickSage` 在资格层硬拦女性，无合格男性落 `SuccessionPending`；既有王朝内女性按法度继位（`Heir`）不受影响；save12 六条旧女性太祖按既成事实保留（11.16.6）。③**群雄逐鹿可观测性**：`LedgerEvent` 增 `wars`（清君侧开战家数，旧档按 0 读），`roll` 降为旧档兼容字段、新事件不再写，`RecordSchism` 删 `pRoll`，报告改显示「开战家数=N」；删除无调用者的 `SuccessionBoundary.SchismGate`，`CanSchism` 与宪法 11.11 注释/条文改口 11.18。静态验证：build 0/0；`run-checks.ps1` 退出码 0 且 `all checks passed`（继承推演 1229/0、ledger 193 用例 / 3974 断言 / 0 失败、assets 563/42/605、realm-suffixes 未分类 0、name-quality 0 error / 27 warnings、vanilla-contract 87 处、architecture 0）。**未进游戏**，实机按 `CHECKLIST_INGAME.md` §42–§45 验收。用户要求的第④项（质量小队全面审计后端规则层、代码质量、注释与代码、文档与代码一致性）已完成：audit-docs 与 audit-rules 两份只读报告（P0 无）已逐条整改，代码/注释/文档/用例同步，整改清单附在 D141 末尾；新增遗留验收见 §45。

**2026-11-11 君主死亡叙述六体（D138，T-20261111-008；静态门禁通过，待实机）**：用户要求把死因归为 5–6 类、各用不同史书体，并点名删除「临终受…攻击」。已落地：叙述分寿终（崩）、病殁（遇疫/寝疾）、遇弑、战殁、横死（饥馑/中毒/溺水/焚火/天罚/邪祟/化异/兽害）、暴崩（失载按年龄病笃/暴崩/崩）；新增 `DeathCauseIllness="病殁"`、`DeathCauseViolent="横死"` 与 `DeathFact.detail`（原版 AttackType 只供成句选词，不落盘）；`DeathClassification` 把 Age、Plague/Infection/AshFever、Tumor、Starvation/Poison/Drowning/Water/Fire/Acid/Gravity/Explosion/Divine/Metamorphosis/Smile、Eaten、None 分别归入六体，`Other`/`Weapon` 保留旧证据链；未知死因分支删除「临终受…攻击」。`CHRONICLE_STYLE` §四/§十、D138、CHECKLIST §41 已同步；旧档 `deathNarrative` 仍永久冻结（D137）。静态验证：build 0 error / 0 warning、succession 1226/0、ledger 183 用例 / 3889 断言 / 0 失败、`run-checks.ps1` 退出码 0 且 `all checks passed`；未进游戏，实机按 `CHECKLIST_INGAME.md` §41 验收。

**2026-11-11 死因失载改写与写实国名后缀（D136/D137，T-20261111-007；静态门禁通过，待实机）**：用户要求国王死因不再写「失载」，按年龄改为「病笃，崩于X」（≥60）/「暴崩于X」（<60）/「崩于X」（年龄缺）；`ChronicleText.DeathSentence` 已改，`deathCause` 仍记「未知」，不编病因/凶手。`RealmName` 补 21 条写实国名后缀（联合酋长国、伊斯兰共和国、教区、汗庭、忽里勒台等），检查器扩扫全部 `word_libraries/**/写实素材/*国名后缀*` 并作硬门禁；`CHRONICLE_STYLE` §四已同步。旧档 `deathNarrative` 永久冻结、75 条「死因失载」保持原样，永不迁移（旧档仅测试数据，D137）。静态验证：build 0/0、succession 1213/0、ledger 183/3881/0、run-checks `all checks passed`；实机按 `CHECKLIST_INGAME.md` §40 验收。理由见 D136/D137。

**2026-11-11 世系图/家谱身份描边与悬停提示（T-20261111-006）**：用户要求按「曾任身份」而非「当前身份」给人物卡描边——国王金、宗子紫、领主银，同时为国王与宗子时按国王金；鼠标悬停给出「第 N 代宗子 / 某王 / 某地领主」多身份说明。已落地：新增 `Code/UI/LineageIdentity.cs` 统一解析身份与优先级（King > Chief > Lord），王号取自 `LineageLedger._actorReigns` 新增的 `CollectReignTitles`，宗子按 `past_chiefs` + `DataS.chief_generations` 取相对本族始祖第 N 世并排除摄理，领主取原版 `City.data.leaderID` 与 `past_rulers`；色号只加在 `UiPalette`（IdentityChief 紫 / IdentityLord 银，国王复用 Gold）；`ClanLineageCanvas` 卡面、图例与悬停接入，`KinWindow` 家谱同步，本纪宗谱因共用画布顺带覆盖；选中态不再抢身份色，改外侧亮白描边环；新增中英/简繁 6 个 Locale 键。静态验证：build 0 error / 0 warning，`run-checks.ps1` 退出码 0 且 `all checks passed`（ledger 183 用例 / 3839 断言 / 0 失败；assets OK；vanilla-contract 87 处一致；architecture 0）。**未进游戏**，悬停、金/紫/银描边、图例与选中环均待实机；旧档不迁移、不新增落盘字段。理由与上限见 DECISIONS D135；实机按 `docs/CHECKLIST_INGAME.md` §39 验收。

**当前命名修订（D131，宪法 v1.14；静态门禁通过，待实机）**：四族三档独立选择、81 种组合、显式模板/词库绑定与族内回退已落地；三族中式西幻仅改人物姓名，短名保留既定姓氏。配置迁移、NML 设置面板、生产命名上下文、质量工具和打包白名单已接通。最终 `run-checks.ps1` 输出 `all checks passed`：build 0 warning；继承推演 1202/0；ledger 183 cases / 3839 assertions / 0 failures；naming-sim 7880 assertions / 81 combinations / 0 failures；naming-runtime-sim 6 cases / 52290 assertions / 15259 production Generate calls / 0 failures；资源 563 库 / 42 文件 / 604 生成器；realm suffixes 0 未分类；name-quality 16950 名、0 error、234 warnings（errors-only）；vanilla-contract 87 处一致；architecture 0。真实 NeoModLoader.dll 反射确认 `OnNormalEnable` / `OnNormalDisable` 为公开实例零参数方法、`_config` 为 `ModConfig`；真实 NML Save/Merge/reload 定向测试 1389 assertions 通过。任务 [T-20261111-004](../.workbuddy/tasks/T-20261111-004.md)，IDC `work-20261111t051014z-e240c690`。

**命名功能待实机**：尚未启动游戏验证设置入口显示、四族点击保存与冷启动、Harmony 回调实际挂接、不同对象新名来源及旧名不回写；按 [CHECKLIST_INGAME.md](CHECKLIST_INGAME.md) §38 验收。工具模拟与真实程序集反射不能替代游戏内 UI/Harmony 验收。未提交、推送、打包发布或写玩家存档。learn-check=due，学习处置待人类决定，未修改长期指导。

**当前争立修订（D127，宪法 v1.13；静态验证通过，待实机）**：用户批准六项方案已落地，规则仅见宪法11.18，句式见CHRONICLE_STYLE十一。纯RebellionPlanner直链sim；无血亲入口尊重旧门且预览不消费；新任幼主/外姓事件只在Install完成检查，旧新族姓及在任城主提前冻结。effects先种子后附城、共用rebellion守方，新增三种DataS v1门，不升DTO；空位participant只认真实在位王任，旧文本与roll哨兵保留。最终全量日志[_tmp/rebellion-run-checks.log](../_tmp/rebellion-run-checks.log)：`all checks passed`，build warnings0，sim1165/0，ledger173用例3742断言0失败，资源563库/42文件/604生成器，name-quality errors0/warnings240（errors-only），vanilla87处一致，architecture0。红灯复现日志`_tmp/rebellion-ledger-red.log`。独立只读审查无确认缺陷，边界缺测已补。任务T-20261110-013，IDC work-20261110t065544z-6f683cb4。

**本轮未验收**：未启动真实游戏；Harmony与internal反射真实执行、种子失败/战争失败、城市归附回调、新君始终在位、新任事件真实保存重载不重复及旧在位不追触发仍待实机。自动测试只覆盖直链纯入口判据、规划与真实账本持久化，不能证明完整effects持久化。learn-check=due，学习窗口处置待人类决定，未修改durable学习指导。未提交、推送、发布或写玩家存档。后文旧版本数字均为历史证据，当前以本段为准。

**当前修复（D120，代码与静态门禁已通过，待实机）**：用户批准的审查缺陷修复已落地，逐项处置与证据见 [T-20261109-014](../.workbuddy/tasks/T-20261109-014.md)。宪法现为 v1.11，账本 DTO v13；朝与王任身份、出生证据、承重/宗祧/分宗、战争退出、任期/死亡及纪年/现场名称已按共同契约修正。2026-11-09 23:05（+08:00）全量 `run-checks` 输出 `all checks passed`，数字见§八。真实出生、皇家提交、摄理年度入口、Harmony战争/死亡时序与UI仍须按验收单§34实机验证。平权换线及多路径择房保持现状，性能索引、Legacy退役和史料在线补核另列后续。旧档歧义保留未知，已丢失或写错的历史不宣称恢复。未提交、未发布、未写真实玩家存档。

**当前规则修订（宪法 v1.12，2026-11-10；代码与静态门禁已通过，全部待实机）**：精灵平权宗祧配套。C21 的「C18 不立女」悬空引用订正到 6.2.1/6.5，精灵平权从「暂不受约束、另议」定为正式例外；C3/C10/2.1.5/7.6.1/11.9.6a/附录 B/C 写明平权女性改朝可为太祖但不得为氏族始祖（皇家族取既有氏族，无族待归宗，不得新建）；6.5.2 母系男性改「不得摄理」向 6.4.1 对齐；`NoteActingChief` 的 NoChief 原因按族法性别出文（「无合法男性宗子」/「无合法女性宗子」/「无合法宗子」）；`SuccessionKernelSim` 补两例 `Equal` 女性宗子。理由见 DECISIONS D124，条文见宪法 11.17，任务卡 T-20261110-008。平权换线、多路径择房与「六处陈旧注释」之外的实机行为不在本轮。

**当前名号修订（D125，2026-11-10；代码与静态门禁已通过，全部待实机）**：谥号/庙号 v3。保留全部恶谥字，改为原版个人层证据门——`ReignRecord` 增 `personalKills/personalLoot/personalLevel/traitMask`，`ReignEvent` 增 `tag`（`ReignTag` 位标），`PersonalChroniclePatch` 在写书/创制/改俗/战盟/仪轨/构乱完成时入账；`ReignScore` 死亡时一次统计，短祚/天灾/战败/得位不正不再自动判恶，殇/伤/冲按年龄，恶谥按 evil/psychopath/lustful/greedy/paranoid/deceitful/hotheaded/madness 与 kills/loot/内乱/灾异/绝盟等证据。庙号按第几任，草头王（朝祚<10年）/幼主/恶谥/亡国不立庙号；祖号只给开国/复国，池尽不借祖号；王号不再拼庙号。账本 DTO v14；旧档不迁移，`--dump-text`/`--audit-titles` 只作测试重算。理由见 D125，任务卡 T-20261110-010。

**当前本纪结构修订（D130，2026-11-11；代码与静态门禁已通过，待实机）**：本纪导出改为卷首 / 卷一诸王 / 卷二补编 / 附卷世系。卷一按 `record.year..EndYear` 只收任内事件；卷二只收跨任战事收场、空位年、去位后死亡，不再复制卷一（save10/save15 dump 卷一卷二完全相同行 0）。普通营建（非新城/迁都/神庙）按十年聚合成「二十三年至二十九年，起货栈三所、码头二座。」，单条保留原句；营建细类写入 `ReignEvent.tag` 第 24–27 位，迁都 bit 28，不升账本版本。新增 `Kingdom.setCapital` 钩子记迁都；附带修 D125 年龄门漏网——`ReignScore.Pick` 改为幼主先走年龄门，不再被 forcedWord 写成荒/厉。理由见 D130，任务卡 T-20261111-003；本纪 UI 逐王行本轮未动。

| 项 | 值 |
|---|---|
| 游戏 / 加载器 | WorldBox 0.51.2；NeoModLoader 1.2.1.1（BepInEx + Harmony） |
| 模组形态 | 无预编译 DLL；NML 运行时编译模组目录全部 `.cs`（含 `Tools/`，本地工具须条件编译隔离） |
| 模组名 / 署名 | **中文名宗法制**（原「全文明种族版中文名(风格切换版)」）；Inmny（一米，原作）；凸( →_→ )凸（宗法扩展），太一，康康（维护）。GUID 仍为 `一米_中文名`，配置/存档/下游依赖不变 |
| **规则版本** | `docs/PATRIARCHAL_CONSTITUTION.md` **v1.16**（v1.16：任何法度下女性不得为改朝太祖，见 11.21 / D140；v1.15 女性不进父系继承序列，见 11.20；早年 11.9–11.19 保留） |
| 已实现（代码） | 姓氏、氏族、规模、宗祧、王位继承、绝嗣立后、五服别族、三窗 UI（世系图 / 家谱 / 本纪）、传承核查与历代宗子（原版栏内）、KinIndex 索引与证据层（P1）、纯规则内核（P2）、**王位内核接管（P3，D79）**、宗祧/分宗候选池去脏缓存（D80）、**宗祧内核与分宗调度（P4，D81）**、**账本事件与幼主辅政（P5，D82）**、**UI/性能（P6，D83）**、**播报归因修复与事件扩充（D94）**、**文言播报模组设置（D95）**、**国家史账本 v9 与 C–G（D103）**、**改朝断代与本朝纪年（D104）**、**往昔之国并入原版国家列表窗（D105）**、**编年文风重写（D106）**、**逐战事实与审计修复（D107）**。全部**未实机** |
| 内核接管范围 | P3：`KingdomBehCheckKing.execute` 无王分支整体接管；两个 `SuccessionTool` 只读适配器；`setKing` 闸门；`trySetRoyalClan` 受控；`reigned_ids`。P4：`Clan.getNextChief` 走 `SelectChief`；NoChief 摄理；分宗事件脏集 + 每游戏年处理 + 每 20 年维护。P5：DTO v7 事件流 / 事务 id / 幼主辅政 / `reigned_ids` 账本重建。P6：字号 10/9/8/7、家谱裁剪与焦点钉、本纪右列夹取、空位提示、Pending 年度节流、N=2000 基准 0.043 ms。D87：账本节点补 `partner`（旧档兼容），世系图配偶卫星卡与全图排行 |
| 静态校验 | 2026-11-08 D103 C–G + D104 + D105 + D106 + D107 后全量复跑全绿：整树编译 0 error / 0 warning CS、推演 **1047 通过 / 0 失败**、账本 **114 用例 / 2077 断言 / 0 失败**（含 D103 国家史 12 条、D104 朝纪 8 条、D105 目录轻量口径 1 条、D106 国史世系/战事 1 条、D107 逐战/亡国本纪/文风 8 条）、资源 451 词库 / 42 文件 / 604 生成器、双语各 196 键、命名质量 0 error / 239 warning、架构 0 违例；内核基准 2000 候选 **0.043 ms/次** |
| 静态校验（最新） | 2026-11-12 D144（账本落盘修复 + 三处小修 + 守卫建议）全量门禁通过：build 0 error / 0 warning、继承推演 1229/0、账本 **201 用例 / 4043 断言 / 0 失败**、naming-sim 7858 断言/81 组合/8 迁移/0 失败、naming-runtime 6 用例/52290 断言/15259 次生成/0 失败、assets 563库/42文件/605生成器、realm-suffixes 未分类0、name-quality 0 error / 27 warnings（errors-only，50样本）、vanilla-contract 89处一致、architecture 0；`run-checks.ps1` 退出码 0，summary `all checks passed`（日志 `_tmp/checks-run-002740.log`）。D143 及更早结果仅作历史证据 |
| 静态校验（2026-11-11） | 2026-11-11 D139–D141 及质量审计整改（符号隔断 / 女性改朝太祖 / 群雄逐鹿观测 / 规则层整改）全量门禁通过：build 0 error / 0 warning、继承推演 1229/0、账本 193用例/3974断言/0失败、assets 563库/42文件/605生成器、realm-suffixes 未分类0、name-quality 0 error / 27 warnings（errors-only，50样本）、vanilla-contract 87处一致、architecture 0；`run-checks.ps1` 退出码 0，summary `all checks passed`。D138 及更早结果仅作历史证据 |
| 静态校验（历史） | 2026-11-10 19:19 D124（宪法 v1.12）：build 0/0、推演 1135/0、账本 168/3627/0、assets OK、name-quality 0 error、vanilla-contract 82处、architecture 0；日志 `_tmp/run_checks_20261110.log` |
| 文档 | 2026-11-08 收口：权威仅 `AGENTS.md` / 宪法 / 本文三份；DECISIONS 记理由，CHECKLIST 为临时验收单，reference/ 为参考，archive/ 为历史 |
| 内测反馈 | 收集器随包分发（D91），默认**零提问双击**；triage 接 `audit-save` / `audit-anomalies` / `audit-world`；可选深测 4 条；**首轮内测未开始** |
| 实机验证 | **大面积未验收**。D84–D87 修的是实机反馈项：本纪注文/年号、核查表收口与宽度、世系图拖动/卡片/父母入口、失宗记录、宗子摄理、配偶开关与排行称谓；D94 的播报归因/事件扩充、D95 的文言开关也全部**待实机**。**D97–D100（Q42–Q49：列表输入与滚动条、家谱平移与亡者焦点、本纪宗谱入口/语义配色/承继叙述、死亡事实冻结与 DTO v8）同样只过了静态校验，待实机**。女性继承（Q41）、分宗次数（Q1）、宗子表（Q2）仍需按清单逐项核对。台账见 `docs/archive/ISSUES_2026-11-06.md` |
| **实机（save16）** | 2026-11-08 实跑 **518 年**：女性继位 **0**、分宗 **14/148**、硬性违宪 **0**；9 条「越过在世直系」逐条复核为审计误报（7 条改朝 + 2 条只余女性），修正口径后疑点 **0**；群雄逐鹿 3 次、空位待续 3 次。发现并修复：`Kingdom.logKingDead` / `Alliance.leave` 两处 Harmony 参数编号越界、`FreezeDeath` 把已死 Actor 判成不可用、N22 一岁入族绕过上限。**需重启游戏复验修复**；报告见 `docs/audit/save16_*.md` |

当前主线：**D79–D109 统一实机验收**（P3 王位接管 → P4 宗祧与分宗 → P5 账本与视图 → P6 UI 与性能；D84–D87 实机反馈修正；D94 播报归因/事件扩充；D95 文言播报设置；D97–D100 Q42–Q49 四阶段修复；D101 本纪卷面收束；D103–D105 国家史/改朝/往昔之国；D106 编年文风；D107 逐战事实与审计修复；D108 死因分类与史书句式；D109 政体断代与国祚重启；D110 导出体系；D111 朝实体化；D112 国号定义修正；D113 国号写入顺序；D114 战事归因；D115 播报称谓与变体；D116 国史纪年合流；D117 宗祧摄理任期化；D118 群雄逐鹿分档与清君侧；D119 史书变体与清君侧纪年；D125 谥号/庙号 v3；D130 本纪结构 v2）。代码全部落地，**统一待实机验收**。
验收口径见 `docs/CHECKLIST_INGAME.md` §9–§10、§20（D94/D95）、§21（D97–D100）、§24（D106）、§25（D107）、§27（D108）、§28（D109）、§29（D110）、§30（D111）、§30.5（D112）、§36（D125）、§37（D130）。D62–D72 是旧内核上的止血，**不是**新内核。

**2026-11-07 最新反馈（Q42–Q49）已按四阶段计划改完（D97–D100）**：行内 `TipButton` 的 `EventTrigger` 阻断滚动/拖动 → 改用 `UiRowTip`；滚动条 3px/alpha .22 → 4px 三档 token + 20px 整轨命中；家谱只有 `RectMask2D` 没有输入链 → viewport/content 三层 + `KinPanInput`，焦点改账本 ID（死者可导航）；本纪无宗谱入口/无语义色/直接展示证据 → 快照宗谱 + 分档配色 + `SuccessionNarrative`（D99），D101 再把每卷「谱」按钮收成工具条「宗谱」总入口、君主格双击进谱，并分离卷次/世次、收束常规承继叙述；死亡播报无正式称谓 → `Kingdom.logKingDead` 源头冻结事实并定谥、`DeathSentence` 稳定变体、DTO v8。根因与四阶段计划见 `docs/archive/superpowers/plans/2026-11-07-chronicle-kin-window-feedback.md`，问题记录见 `docs/archive/ISSUES_2026-11-06.md` Q42–Q49。**代码已改、静态校验全绿，涉及 Unity/EventSystem/Harmony 的行为仍须按 `CHECKLIST_INGAME.md` §21 实机验收。**

**2026-11-08 国家史（D103）C–G + 改朝断代（D104）已落地，统一待实机**：D103 阶段 C 的源头钩子包括建国（`KingdomFoundingPatch`）、改名（`RealmNamer` 唯一入口，建国覆盖不记改名）、改朝（`SuccessionEffects.Install`）、裂国（`PerformSchism` 双侧）、城池转属（`ChronicleSourcePatch`）与正式移除（新增 `KingdomEndPatch` prefix 冻结终局快照）；阶段 D 新增 `CountryHistoryReport` 与 `ChronicleExport.BuildCountryHistory/TryWriteCountryHistory`；阶段 E 的 `LineageReport.BuildHistory` 与 `ChronicleWindow.OpenHistory(long)` 让亡国本纪脱离活 Kingdom；阶段 F 在 `KingdomLineageTab` 增加「国史」入口与范围切换；D105 把「往昔之国」目录从 `CountryHistoryWindow` 独立浮层迁入原版 `windows/list_kingdoms` 左侧页签（`CountryIndexTab`，复用未启用 Dead 槽位），行按原版国家列表骨架排（54×54 DeadKingdom 盾徽仅视觉，取不到退回通用死国盾徽；上排国名 + 状态、下排人口/城/年祚/末王四格），并从传承页移除旧「往昔之国」页脚入口，统一从原版国家列表窗页签进入；`CountryHistoryWindow` 只保留详情/本纪/导出。D105 质量小队修正把年祚/末王/可考性收回 `CountryHistoryReport`（建国年不可考显示 N+、已亡部分可考带「· 部分」、末王缺失写「失载」），并把触屏页签 TipButton 文案改在激活前写入。D104 新增 `DynastyEpochs`/`DynastyScope`，名号池按朝区间取用，报告/导出/本纪/传承页默认本朝并可切全史。**静态校验已全绿（2026-11-08，D105 修正后 run-checks 全过，ledger 105 用例 / 1993 断言 / 0 失败、推演 1041 / 0、build 0/0、资源 OK、架构 0）；实机未跑**：源头钩子的 Harmony 签名与时序、亡国后目录/本纪、名号池与朝界显示、原版国家列表页签注入/切页、窄屏与简繁文案均须按 `docs/CHECKLIST_INGAME.md` 验收。

**2026-11-08 编年文风（D106）已落地，统一待实机**：世界播报死亡句改用 `ChronicleText.WorldTitle`（国家名 + 谥号 + 王，不含庙号；`Regnal` 的国号取都城名时按国家名替换）；即位句改主语前置（「嬴政继位秦国国王」）；新城句改「筑新城 X」（「商国筑新城龟兹」），城名已带「城」时不重复；既有地点营建写「于 X 起 Y」；城新建/城毁/城叛播报补国家名。本纪宗法/战事/城陷模板改为王为施事（「王立某为宗子」「王命别子某出为小宗」「某城陷」）；`AddWarEvent` 接收 attacker/defender/ally，守方获胜不再写「伐 X」。国史改为八节（卷首 / 国号沿革 / 朝代 / 世系 / 战事 / 邦国关系 / 大事 / 国势），卷首叙事化、逐王世系含正常继承、战事写攻守双方，终结原因用「国除」替换「原版移除」。旧档冻结的 `deathNarrative` / `ReignEvent.text` 不重写。**静态校验全绿（run-checks all passed，推演 1047/0、账本 106/2019/0、build 0/0），实机未跑**；按 `docs/CHECKLIST_INGAME.md` §24 验收。存档级文本审查：`Tools/scripts/dump-chronicle-text.ps1 -SaveFolder <存档目录> -Year <当前年>`，输出 `_tmp/text_audit/文本审查_第N年.txt`（逐国国史/本纪 + 可疑模式）。

**2026-11-08 D107 审计修复与逐战国史已落地，统一待实机**：save17 审查（`_tmp/text_audit/文本审查_第332年.txt`）暴露四类问题并已修：①死亡播报仍退回朴素句——原版 `add()` 内先 `getFormatedText`、后由 `add` 后置补死者 `unit_id`，`ChronicleFeed.DeathSentence` 现优先取 `ChronicleDeath.Record`；②亡国本纪起讫/在位/本朝错误（如诃陵国 1–332、末王在位 331 年）——`ChronicleExport.Build` 改取 `CountryRecord.endedYear/endedKnown`，起讫/在位/`EndYear` 贯穿，最后一朝写「末朝」，在位年数含头尾；③文风残留——附卷去「｜」与重复「改朝」、`我折 N` 补空格、十至十九写「十八」、六子补「第六子」、未定谥王号回退「国名+王」；④国史战事整国平铺——新增账本 v10 `wars` / `WarRecord`，开战记战名/发动者/双方/参战者，收场补胜负/伤亡/结束年，国史「战事」逐战成段（战名、开战年在位王、起止、攻守、胜负、本战伤亡），「国势」只做总账；旧档 v9 缺 `wars` 回退旧事件平铺。save17 复跑 dump 可疑模式为「无」（`｜` / `一十` / `王号未定` / `以六子` 均 0）。**静态校验全绿（run-checks all passed，推演 1047/0、账本 114/2077/0、build 0/0），实机未跑**；Harmony 的 `startWar/wonWar/lostWar/madePeace` 与死亡作用域须重启后按 `CHECKLIST_INGAME.md` §25（及 §24）验收。

历史环境排障（NML「所有模组消失」＝目录里的 Windows 保留名 `nul`；启动崩溃＝`Tools/` 桩类型压过游戏类型）已修，细节见 `docs/archive/HANDOVER_LOG_2026-11.md`。

**2026-11-08 死因分类（D108）与政体断代（D109）已落地，统一待实机**：① 死亡播报不再二值——`DeathFacts.Collect` 在死亡前缀一次取齐死因（自然死亡 / 被弑 / 战殁 / 兵害 / 兽害 / 疫 / 未知）、施加暴力的政权名、凶手姓名、在册战名与是否死在都城之外；判据只认现场事实（凶手所属国、`war.isAttacker` 两侧比对、是否人物、`hasTrait("plague"/"infected")`）。文案改表驱动候选句 + 稳定种子选句：他杀一律「为某国兵（姓名）所杀/所弑」，战殁优先「殁于某役」，自然死在都城之外才写「行在」；缺城不写「于」、缺年不写「享年」。**未加任何落盘字段**。② 改朝即政体断代——`CountryRecord.pastPolities` 存已终政体（`endKind = DynastyFall`），本朝 `foundedYear` 重置于改朝年，国祚按政体算；「往昔之国」按政体出行（存续国的本朝不进、前朝进；已亡国两行都在），点进国史按政体切片，导出文件名带朝次；旧档 v10 读档按 `accessionKind` 补前朝（`derived` 标记，只补一遍）。`CountryEventKind.Ended` 仍只归国除，宪法新增 11.13、11.12.1 补一句「亡的是政体」。账本 DTO **v11**，版本号改由 `LineageLedger.FILE_VERSION` 单点维护。**静态校验全绿（run-checks all passed，build 0/0、推演 1058/0、账本 118 用例 / 2147 断言 / 0 失败、assets OK、name-quality 0 error、architecture 0），实机未跑**；按 `CHECKLIST_INGAME.md` §27/§28 验收。
D108当时的internal访问未决项已由D120改为反射取`attackedBy`、`as Actor`与原版`isInWarWith`语义；原版契约校验通过，运行期访问和实际死因命中率仍待实机，见§34。

**2026-11-08 国号定义修正（D112）已落地**：用户指出宪法的国号表述不自洽、史实无据，核对成立。「以族姓为国号」在史书上没有成例（刘裕封宋王故号宋、陈霸先封陈公故号陈，形制全来自封爵封地），旧实现据此造出「国号玉门、国名吴哥国」这种组合。改为**国号 = 国名剥掉政权通名，不截断**，删四参 `Derive` 与 `FromSurname`；改朝时按新国名定号并回填流水，旧档迁移按起始国名重算并 `RebaseReignRealms` 对齐帝号。真实档验证：乌秅国六朝变周/漏卧/隋/梁/元/乌秅，帝号变「东瓯昭襄王」「乌秅荒王」。

**2026-11-08 国号写入顺序修正（D113）已落地，待实机**：真实档 save22 跑 `--audit-save` 报 13 处朝国号与国名不符、9 国国号为空。根因在写路径：改朝时先按旧国名算号、后改名，新朝把上一朝号抄走；建档时又没写号。改为**国号只由国名派生**（`EnsureCountry` 建档即定号；`RecordCountryDynastyChanged` 删外部传号参数），读档起 `NormalizeDynastyRealms` 按国名幂等自愈并 `RebaseReignRealms` 把流水/帝号对齐。save22 副本审计由 13 错误降为 **0 错误 / 31 警告**（17 条读档修正 + 14 条国除提示）；ledger-sim **134 用例 / 2227 断言 / 0 失败**（新增 D113 自愈用例），`run-checks.ps1` **all checks passed**（build 0/0、推演与资源/命名/架构全绿）。落盘要到游戏内下次保存才更新。见 `CHECKLIST_INGAME.md` §30。

**2026-11-08 朝实体化（D111）已落地，待实机**：`CountryRecord.dynasties`（`DynastyRecord`）成为朝的唯一落盘事实，删 `pastPolities` 与七个顶层字段；`PolityView` / `DynastyEpoch` 降为视图，`PolityState` 只作运行时决策。修掉两处数据错误——v11 的 13 个前朝全被贴上下一朝国名（改朝时先改名后取旧名）、在位末任疆域恒为 0。DTO v11 → **v12，不向下兼容**；旧档由 `LegacyPolity` 承接后按 `nameHistory` 迁移纠正。**静态全绿（run-checks all passed、账本 120 用例 / 2175 断言 / 0 失败），真实档回归通过（save21 第 551 年六朝沿革逐项正确）**，实机未跑，按 `CHECKLIST_INGAME.md` §30 验收。

**2026-11-08 导出体系（D110）落地，待实机**：所有导出收进 `<存档目录>/中文名导出/`，按编号分类（`01-世界总览` / `02-国史` / `03-本纪` / `04-传承核查` / `05-数据表` / `06-原始账本`），格式按用途定死（文档 txt 带 BOM、数据表 csv、快照 json），命名只有一处规则（`标题_第N年.ext`，多朝带「（第K朝）」）。整档导出写 `00-索引.txt` 与 `manifest.json`（**2026-11-11 修订**：整档导出入口已移到世界全史窗，根目录改为 `模组目录/导出/存档N_时间戳/`，见 D142；本条其余分类/格式/命名/索引规则仍有效）；单件导出（国史/本纪/传承核查窗口的「导出」）走同一套路径与命名。数据表四张：政体、君主、战事、国家事件；世界总览含存续/已亡两段。**静态校验全绿（run-checks all passed，账本 120 用例 / 2172 断言 / 0 失败），实机未跑**；按 `CHECKLIST_INGAME.md` §29 验收。未决：中文文件名在手机端与同步盘的兼容性、长档整档导出耗时。

**2026-11-09 群雄逐鹿 v1.9（D118）已落地，统一待实机**：用户判断「皇族绝嗣哪有这么和平的交接，大部分时间都是要打着清君侧的名义争夺」，save14 定量证实：79 次继位中真绝嗣 13 次，群雄逐鹿只命中 1 次（1/13 ≈ 7.7%，名义 25%），且命中后仍是和平解体。三项改动——①概率按城数分档：2–3 城 `SCHISM_CHANCE_FEW = 0.70f`、≥4 城 `SCHISM_CHANCE_MANY = 0.85f`（`LineageRules.SchismChance(n)`）；②命中后最强至多 `SCHISM_WAR_REBELS = 2` 家（按 `countUnits` 降序）走 `makeOwnKingdom(pRebellion:true,pFellApart:false)` 并声明原版 `WarTypeLibrary.rebellion` 战争（旧国进攻方，经 AccessTools 调 internal `DiplomacyManager.startWar`），其余城维持和平独立；③择贤收紧——有城主（哪怕全不合格）不再抓路人改朝，返回 `Pending / LORDS_NOT_ELIGIBLE`，只有连一个城主都没有才四维择贤。宪法升 v1.9（11.11.3(c) 一次门订正、11.11.4 分档、11.11.6 清君侧四条、新增 §11.14 理由与代价），DECISIONS 记 D118。推演新增 5 用例（分档边界、清君侧命中/不命中、择贤门槛）。**静态门禁全绿**（见上「静态校验（最新）」）。**待实机**：群雄逐鹿触发率是否上升、清君侧战争是否真实开打（日志键值 `schism kingdom=… rebellion=N` 与战争面板）、旧国首都改朝顺序、单城绝嗣是否仍走领主/择贤；验收项见 `docs/CHECKLIST_INGAME.md` §32。

**2026-11-09 史书变体与清君侧纪年（D119，宪法 v1.10）已落地，统一待实机**：用户批评群雄逐鹿日志「清君侧开战 N 家」太儿戏，并要求「大部分史书与世界事件都增加几种变体（宣战、攻城、讲和等）」。三项改动——①**变体**：新增 `ChronicleText.Pick(seed, options)`，候选[0] 恒为旧句（`seed=0` 逐字等于旧输出）；宣战、受战、总力战、役罢、城陷、失城、结盟、散盟、城叛、裂国、碎国、亡国、开国、公族立/易/绝、宗子立、分宗、空位、营建、饥荒、瘟疫、人口增减与国史开战/收场/得失城，各 2–4 说，种子只取 `StableSeed` / `VariantSeed` / `Seed`（禁 `GetHashCode`、`Random`、时间）；即位与死亡定式不变体。②**账本与日志口径**：`RecordSchism` note 改「国无嗣，诸城自立（；强藩举兵，声言清君侧）」，计数只留字段；开发日志改键值 `[CN_Lineage] schism kingdom=… roll=… self=… rebellion=…`。③**清君侧纪年行**：开战成功后在旧国国史记一条 `REVOLT`（「{城}守臣举兵，声言清君侧。」3 说），史书能读出旗号。宪法升 v1.10（11.11.6.4 纪年行、新增 §11.15），文风规范新增 §十「变体」，DECISIONS 记 D119。测试新增 `Tools/ledger-sim/ChronicleVariantCases.cs` 4 用例，既有精确断言改为候选集断言。**静态门禁全绿**（见上「静态校验（最新）」）。**待实机**：变体读感、同一事件重渲染不换句、清君侧纪年行是否出现在旧国国史、日志是否只剩键值；验收项见 `docs/CHECKLIST_INGAME.md` §33。

**2026-11-09 用户四项内容诉求已落地（D114–D117），统一待实机**：① **战功归因（D114）**——战事记在开战年在位的那一任名下，`WarManager.endWar` postfix 按 `WarRecord.attackerIds/defenderIds` 逐国补记，`ReignRecord.warIds` 去重；reign score 公式不变（战=净胜率，和局不折算）。② **国史纪年（D116）**——删「世系/战事/大事」三节，改为卷首/国号沿革/朝代/纪年/邦国关系/国势六节；即位、开战、城池转属、原版事件、收场、去位落到同一时间轴，同年按 rank（即位 0 < 开战 1 < 城 2 < 事件 3 < 收场 4 < 去位 5）排。③ **播报称谓与变体（D115）**——无谥号回退「国号+王」（秦王，不是秦国王），出奔/去位给 3–4 种稳定变体（同一事件读档不换句），死法不变体，年龄统一「享年」。④ **宗祧摄理（D117）**——皇家空位期改由内核按 6.4.1 出摄理（无摄理人才 `ChiefBlocked` 拦原版）；补王即位时同人转正；`acting_chiefs` 改 `id@起始年` 任期编码，UI 按任期标「摄理」。旧档战功不回溯，只对载入后新收场的战事补记。**静态门禁全绿**（`run-checks.ps1` all checks passed：build 0 error / 0 warning、推演全 PASS、账本 141 用例 / 2290 断言 / 0 失败、assets OK、name-quality 0 error / 239 warning、architecture 0）；对应验收项见 `docs/CHECKLIST_INGAME.md` §31。

**2026-11-09 字体与 UI 规范重整**：随包思源宋体正文／霞鹜文楷标题已在隔离的真实游戏副本验证，缺 bundle 回退 SimSun／KaiTi 通过。NML 流式加载会提前关闭流，已改为 UiFont 直接 LoadFromFile 并持有 bundle；产物及 OFL 位于 AssetBundles。规范 v2 与 ui-design Skill 已重写为秦汉取向、原版组件复用、三种窗口／三种版式；数值归源码，明确现状与目标。证据、构建哈希及限制见 [字体任务](../.workbuddy/tasks/T-20261109-003.md)，规范审查见 [设计任务](../.workbuddy/tasks/T-20261109-004.md)。本轮没有批量迁移页面；公共层后续稳定结果见下段，业务窗口在不同分辨率与语言切换后的观感仍待页面验收。

**2026-11-09 公共 UI 基础设施稳定**：定尺模式在构建前确定，框根统一缩放一次，内容宽高保持逻辑单位；画布尺寸变化时保留逻辑布局并整体适配，重新打开再按新比例构建。字体改为显式 Body/Title 角色，克隆保留角色，本地化回调只恢复已绑定模组文本；原生未绑定 Text 不改。清列表同步停用旧行；拖动提升宿主层级并保留标题把手；UiWindow 返回接入原版导航边界，只关顶层并防同帧连关，Close 幂等。原生页签提示缓存集中刷新，增补字符截断不拆代理对。独立审查未见阻断回归；重复补丁注册另加防重并验证。验证与范围见 [公共层任务](../.workbuddy/tasks/T-20261109-005.md)。**限制**：本轮公共层自动探针不等于所有业务页观感验收；真实键鼠/触屏、整页语言切换与复杂跨 Canvas 排序待验。`ClanTreeWindow` 仍是既有独立 Esc/右键实现，未接入 UiWindow 返回栈。本纪基准页随后已实施，见下段。

**2026-11-09 本纪第一张实机基准页**：阅读窗收为 800×880 设计上限，阅读专用字号与行距独立于原版表格；页首及工具按测量换行，卷次/世次侧栏、君主全称、承继/任期和编年正文分层，长事迹与谥法注完整测高，竖屏纪年改为正文上方。旧 UGUI 的闭标点行首问题按实际 TextGenerator 断行纠正，仅改展示换行，不改账本/导出原文。附带修正本纪标题的嵌套按下/点击归属，单击/双击不再被外层 Button 吞掉，拖动仍交 ScrollRect。**已在隔离真实游戏中调用生产 OpenHistory**，以三朝十八任长文内存样本留取横屏 1280×900、竖屏 720×1280 的收起/展开/标注/全史/卷末/空态截图；每种分辨率探针均 1819 通过/0 失败，公共层与标题路由回归 53/0。最终 run-checks 通过（build 0 error/0 warning CS，继承 1086/0，账本 145 用例/2302 断言/0 失败；命名质量仍有 239 条既存 warning）。证据及重跑方式见 [本纪任务](../.workbuddy/tasks/T-20261109-006.md)。**覆盖边界**：程序化控件回调/滚轮/拖动不是人工键鼠或手机触屏证明；活王入口、宗谱跨窗导航、整页简繁切换、真实玩家存档与磁盘导出仍待玩家世界验收。本轮未迁移其他页面，未提交或打包。

**2026-11-10 三族写实词库落地（T-20261110-011 / 012，静态门禁通过、待实机）**：按用户口述映射，从借来的 1.5.0 改版只搬 `word_libraries` 现实词条——矮人=阿拉伯、兽人=游牧、精灵=法兰西+西方。新增 `word_libraries/default/写实素材/` 83 个库 / 11870 词条（保留原名，5 个同名库不覆盖），三族 `@写实` 变体 29 个 / 5721 词条；复现脚本 `_tmp/import_realistic.py` 幂等。随后按用户要求修国名/地名隔离：删掉 `default` 与 `W_西幻` 两份 `cities.json` 里三族 city 的 `<城市根词><城市后缀>` 东方写实通用分支（各 3 处），变体生成加东方专名黑名单（剔除精灵国名的「苍灵」、兽人国名的「渤海」等，并去掉精灵城名的「西方城名上」单字词）。国名后缀位受 `check-realm-suffixes.py` 硬门禁，只纳入 `RealmName.cs` 通名表已有的 16 条。验证：`run-checks` `all checks passed`；写实层 default 200 样本 61200 名称 0 error / 0 空名，`W_西幻` / `中式西幻` 各 50 样本 PASS，`style=none` 基线同样 PASS；三族城名/国名样本东方写实词 0 条，反向东方写实词库混入三族词 0 条。**未做**：三族 语言/书、兽人名字中缀、氏族无对应现实词库，写实层回退基础库；文化变体是「现实地名 + 文化」派生。实机出词未验。

**2026-11-10 史书文本落地（D123，句层）**：前几轮把文风规范与修补计划写到纸面（`docs/CHRONICLE_VOICE.md`、`docs/CHRONICLE_STYLE.md`、`docs/TEXT_REPAIR_PLAN.md`），本轮把它接到代码：纪年三入口合一为 `ChronicleText.Year`／`Count`（汉字全范围）、国名剥通名统一走 `RealmName`（修「魏王朝国国除」式双通名）、死亡按身份定词（在位君主死因失载仍写「崩」）、攻守分「克／却敌」与「我折／彼折」、攻城「某军破某城」守方「陷／失／没」、17 种灾异东方化并成对（冰煞／火煞）、未识别灾异打 `asset_id`、卷首八行标签改叙述句并并入末王与量词、胜负总账零不记（`WarTallyText` 三处共用）、疆域不变的量只报终值、国史纪年改「年＋任序＋相位」双键排序、城池句补主语「王」。**静态门禁全绿**（`verify-build` 0 error / 0 warning；`run-checks` 168 用例 / 3627 断言 / 0 failures，assets OK、name-quality 0 error、vanilla-contract 82 处一致、architecture 0）；save15 第 319 年 dump 6199 行复核，重算路径的阿拉伯纪年、零项总账、「城由 0 至 0」、悬空「末王 X。」均 0 命中。**口径**：已落盘 `reignEvent.text`／`deathNarrative` 不重算，旧档仍见「王朝国」「，地在」「王师」，不得据此判回归；`docs/TEXT_REPAIR_PLAN.md` §六之一 有分类计数表。**未做**：卷二编年去留、年号附注、`Locales`、B3 即位补关系、A5 谥号互斥、E3 余下长句、F 门禁化、实机目视。

---

## 二、路径

| 用途 | 路径 |
|---|---|
| 模组根目录 | `E:/Game/WorldBox.God.Simulator/Mods/ChineseName/` |
| 游戏根目录 | `E:/Game/WorldBox.God.Simulator/` |
| 游戏源码（反编译） | `E:/Game/源码/Assembly-CSharp/` |
| 源码工程 / 说明 | `E:/Game/源码/Assembly-CSharp.sln`、`E:/Game/源码/CLAUDE.md` |
| 编译引用程序集 | `E:/Game/WorldBox.God.Simulator/worldbox_Data/StreamingAssets/mods/NML/Assembly-CSharp-Publicized.dll` |
| 加载器程序集 | 同目录 `NeoModLoader.dll` |

源码是反编译产物，命名与真实签名一致，可按行号定位。
改补丁前先确认参数名：对不上时 Harmony 静默注入失败，表现只是「行为没变化」，不会报错到屏幕。

---

## 三、读什么

| 顺序 | 文件 | 用途 |
|---|---|---|
| 1 | 本文 | 当前状态、未决项、下一步 |
| 2 | `AGENTS.md` | 工程规矩、代码纪律、构建校验、架构与陷阱 |
| 3 | `docs/PATRIARCHAL_CONSTITUTION.md` | **游戏规则唯一源**（v1.16）：继承、改朝、择贤、群雄逐鹿、宗祧、开国、立族、分宗 |
| 4 | `docs/DECISIONS.md` | 取舍与理由（只查，不改规则） |
| 5 | `docs/CHECKLIST_INGAME.md` | 当前实机验收单（临时，验收完归档） |
| 6 | `docs/reference/` | 编年数据、UI 设计、原版 UI 逆向、内测流程；以代码为准 |
| 7 | `docs/archive/` | 历史资料（**不要据此实现**） |

继承与宗法条文以宪法为准；任何规格稿、计划稿与宪法冲突时，宪法优先。

---



## 四、变更索引

D50–D104 的取舍与理由全部记在 `docs/DECISIONS.md`；本文只记当前状态，不再维护第二份变更索引。历史日志在 `docs/archive/HANDOVER_LOG_2026-11.md`。

## 五、代码地图

结构与挂接点见 **`docs/CODE_MAP.md`**：分层与依赖方向、四条主链路（命名 / 出生入族 / 继承 / 账本接口面）、游戏方法→补丁挂接点总表、目录职责、纯逻辑可推演白名单、常改路径速查。本文不再复制。

改代码时最常落到这几处：`Constants/DataS.cs`（键）、`Lineage/PatriarchalSystem.cs`（宗法门面）、`Lineage/PatriarchalConstitution.cs`（继承档位）、`Lineage/SuccessionKernel.cs`（王位决策）、`Patches/KingdomSuccessionPatch.cs`（王位接线）、`Debug/LineageLedger.cs`（账本 DTO）。

### 工具

| 路径 | 用途 |
|---|---|
| `Tools/build/ModBuildCheck.csproj` | 引用 Publicized 程序集编译模组整树 `.cs`，排除 `bin/obj`；不要恢复为只编 `Code/` |
| `Tools/sim/SuccessionSim.csproj` + `Program.cs` | 规则推演，链接 `LineageRuleCore.cs` 本体 |
| `Tools/ledger-sim/LedgerSim.csproj` | 链接真实账本代码；`LEDGER_SIM` 隔离游戏类型替身 |
| `scripts/verify-ledger.ps1` | 独立账本回归入口 |
| `Tools/scripts/run-checks.ps1` | 整树编译 + 规则/图谱 + 账本 + 资源，退出码可接 CI |
| `dotnet run --project Tools/sim -- --bench` | P6 内核性能基准（N=2000，当前 0.043 ms/次） |
| `Tools/scripts/audit-save.py` | 只读审计存档继承：死因匹配、谱系重算、违宪/待核/疑点分类 |
| `Tools/scripts/verify-build.ps1` | 只编译 |
| `Tools/scripts/watch-log.ps1` | 实时盯 `Player.log`：过滤 `[CN_Lineage]` / `[CN_Chronicle]` / 异常；`-Once` 看快照，`-Path` 可指 `logs` 目录 |
| `Tools/Test-NameQuality.ps1` | 命名质量权威入口；`run-checks` 以 50 样本挂接（errors-only，输出 `_tmp/name_quality`），全量与 `-Strict` 手动跑 |
| `Tools/scripts/validate-assets.ps1` | 只校验资源与本地化 |
| `Tools/scripts/cache-hit-rate.ps1` | 统计当前 Claude Code 会话的 prompt cache 命中率；`-SessionFile` / `-Last` / `-Json` |
| `dotnet run --project Tools/ledger-sim -- --audit-save <存档目录>` | 新版账本（`LineageLedger.FILE_VERSION`）只读审计：朝表/事件/流水/战争自洽；报告 `_tmp/audit_save/*.md`，退出码 0/1/2 |
| `dotnet run --project Tools/ledger-sim -- --dump-text <存档目录> [年份]` | 本纪全文导出 + 7 类可疑文本模式审查（`_tmp/text_audit`） |
| `Tools/scripts/audit-world.py` / `audit-anomalies.py` | 地图实际状态审计 / 五类异象（旧 v4 口径，v12 档以 `--audit-save` 为准） |
| `DevFeedback.cmd` / `反馈收集器/Feedback.cmd` / `triage-feedback.ps1` | 开发自测一条龙 / 测试者一键反馈包 / 维护者分诊 |
| `Tools/scripts/pack-release.ps1` | 白名单打包 + sha256；输出不得进 `Mods/`（D46） |

**工具总目录（分类、完整参数、输出位置、已知盲区）见 `docs/TOOLS.md`**；本表只列常用入口。

---

## 六、规则

规则唯一源是 `docs/PATRIARCHAL_CONSTITUTION.md`（当前 v1.16；v1.16 女性改朝太祖禁令见 11.21，群雄逐鹿按 11.18 确定性规划；既有王位、族属、分宗规则仍在）。本文不重抄条文；代码与推演用例必须服从宪法，冲突时以宪法为准。

## 七、数据契约

键名以 `Code/Constants/DataS.cs` 为准（当前 61 个 `public const string`），禁止别处硬编码；本表只记分组与落盘兼容。

| 组 | 键 |
|---|---|
| 血缘 | `father_id`、`mother_id`、`primary_partner_id`、`primary_partner_evidence_version`、`son_index`、`daughter_index` |
| 族与宗支 | `family_name`、`clan_surname`、`origin_clan`、`ever_clan`、`branch_clan`、`parent_clan_id`、`parent_clan_name`、`founder_generation`、`clan_tier`、`spouse_clan_id` |
| 宗子快照 | `last_chief_{id,father,mother,partner,generation}`、`chief_generations`、`chief_relations`、`acting_chiefs`、`acting_chief_id` |
| 法理证据 | `line_mode`、`line_descent_law`、`line_clan_law`、`line_parent_id`、`line_evidence_version` |
| 法统 | `polity_authority`、`provisional_holder_id`、`dynasty_founder_id` |
| 国王快照 | `last_king_{id,father,mother,partner,generation}`、`last_dynastic_{king,father,mother,partner,generation}` |
| 即位与裂国（P3） | `reigned_ids`（`"id;id;..."`，一生一次）、`schism_rolled_for`（旧版群雄逐鹿一次门，只读兼容；新一次门由 `RebellionPlanner` 版本化键持久化） |
| 幼主辅政（P5） | `regent_id`、`regent_kind`（Mother / ClanElder / RecordedCounsel）、`regent_reason` |

快照存在的原因：国王或宗子死亡后 `Actor` 会被销毁，届时无法再从 `getParents()` 反推亲子关系。`last_dynastic_*` 是 D62 的朝代锚点，专门防女性摄政污染父系链。
账本 DTO 当前为 **v14**（`LineageLedger.FILE_VERSION`）。稳定朝/王任身份、出生证据、逐国战争、任期/死亡与现场名称，以及旧档哨兵和加载迁移，统一见 [编年数据契约](reference/CHRONICLE_DATA.md#朝纪d120v13)。查询保持只读；旧档缺证据不推断，歧义在保存重载后仍保留未知。本文不另列字段语义。

---

## 八、校验

```powershell
Tools/scripts/run-checks.ps1            # 整树编译 + 规则/图谱 + 账本回归 + 资源
Tools/scripts/run-checks.ps1 -Verbose   # 打印每条用例
```

通过标准：编译 0 error 0 warning CS；推演 0 失败；账本 0 失败；资源 OK；架构 0 违例；双语键对齐。

最近一次：2026-11-11 22:52（+08:00）D139–D141 与质量审计整改（宪法 v1.16）全量门禁通过（见上「静态校验（最新）」）；推演逐条见 [_tmp/sim_verbose.log](../_tmp/sim_verbose.log)。前次 D120 日志见 [_tmp/d120-run-checks.log](../_tmp/d120-run-checks.log)。

| 步骤 | 结果 |
|---|---|
| mod-copies | 单一GUID副本，通过 |
| build | 整树Debug编译 0 error / 0 warning |
| succession-sim | **1229通过 / 0失败**，含模糊测试与 D139–D141 新增例（女性改朝→Pending、战殁引号等）；本轮未重跑性能基准 |
| ledger-sim | **193用例 / 3974断言 / 0失败**，含旧档歧义/重载、出生证据、退休死亡、多国离战、史书引号/战名与导出目录隔离 |
| assets | 563词库、42命名文件、605生成器，ch/cz资源通过 |
| name-quality | 50样本 × 339生成器 = 16950名，0 error / 27条既存warning（errors-only通过；未跑Strict） |
| vanilla-contract | 87处AccessTools目标全部与反编译源码一致 |
| architecture | 0违例 |
| summary | `all checks passed` |

这些证明编译、所测规则/账本与资源门禁通过。D124（及 D120）未进游戏：精灵平权的 NoChief 三态文案、既有精灵氏族的女性合法宗子流水、女性太祖的皇家氏族归属仍按 `docs/CHECKLIST_INGAME.md` §10 待实机；真实出生与婚姻、宗祧/摄理/皇家提交、嵌套战争回调与真实死亡、运行期访问权限、UI纪年和导出仍按清单§34待实机；对象替身不证明Harmony时序。
存档审计脚本（只读，不进 `run-checks`）：`python Tools/scripts/audit-save.py save10 --out docs/audit/save10_audit.md`，口径见 `docs/archive/SAVE_AUDIT.md`。

---

## 九、实机验证

完整逐项清单在 `docs/CHECKLIST_INGAME.md`（临时验收单，本轮验收完成后归档）。当前优先：

1. §9 P3 王位接管：无王继位、改朝、群雄逐鹿、一生一次、读档。
2. §10 P4 宗祧与分宗：零分宗（Q1）、宗子摄理、幼主。
3. §20 D94/D95：播报归因与事件扩充、文言开关。
4. §21 D97–D101：Q42–Q49 列表输入/滚动条、家谱平移/亡者焦点、本纪入口与配色、死亡播报。
5. §22 D103/D104：国家史采集、本朝/全史、亡国本纪；§23 D105：往昔之国并入原版国家列表窗页签；§24 D106：播报/本纪/国史文风。

验收发现回归按 Q 编号回查 `docs/archive/ISSUES_2026-11-06.md`；静态校验不能代替 Harmony / EventSystem / UI 行为。

## 十、已知缺陷

### 继承

| 级别 | 问题 | 状态 |
|---|---|---|
| 待实机 | 父系王国连续传女（Q41） | P3 已改：内核在 `MaleOnly` 下不产生女性候选，`setKing` 闸门拦住未审查写入，单城旁路被 execute prefix 覆盖。**代码已接管，行为待实机复验** |
| 待实机 | 四入口各自为政、`setKing` 无闸门 | P3 已改：`execute` 整体接管、两个 picker 退化为适配器、`setKing` 加闸门、`trySetRoyalClan` 事务期受控。**待实机** |
| 待实机 | 分宗 0 次（Q1） | D80 候选池去脏缓存；P4（D81）再把分宗改成「事件脏集 + 每游戏年处理 + 每 20 年维护 + 每族每年最多 1 支」。**待实机按 §10 复验** |
| 待实机 | 宗子连续摄理（世族 83 年 10+ 摄理） | D120已按宪法v1.11收紧旁支为恰低一代，第五档距离优先；摄理不改合法宗子锚点，合法后继出现后刷新。旧摄理事实不回溯；年度入口与受控转正待§34实机。 |
| 已改 | `SuccessionPending` 无节流 | D81/D83：同游戏年只判一次；出生/死亡/城主变化事件提前解除；每游戏年兜底 |
| 已改 | 改朝 / 裂国缺账本事件 | D82：DTO v7 事件流（`LawfulAccession` / `DynastyEnded` / `DynastyFounded` / `DynasticSchism` / `SuccessionPending` / `RegencyRecorded` / `ChiefAccession` / `NoChief` / `BranchSplit`），带事务 id、roll、城/新国清单 |
| 已改 | 幼主无辅政记录 | D82：`regent_id / regent_kind / regent_reason`，只记录不改法统；核查详情与导出可见 |
| 待实机 | 旧档 `reigned_ids` 不完整 | D82：世界就绪时从账本 `AccessionIds` 合并重建（只增不减）；账本只存近 2000 条（D143，2026-11-11 由 400 提到 2000），更早的仍需实机确认 |

### 族与命名

| 级别 | 问题 | 状态 |
|---|---|---|
| 已改（待实机） | 一岁入族绕过氏族上限（N22） | `ActorAgeNamePatch.SettleFirstYear` 已按出生路径补 `clan.isFull()`（宗子子女放行），与 `PatriarchyPatch` 同口径；旧档已超限成员不回溯，新档复验。 |
| 待修 | 精灵名中间段空串（N21） | 父名段可能拼成空串，出现「奥斯瑞安··月雾」；父名段需回退到首段或两段式。 |

### 播报与 Harmony

| 级别 | 问题 | 状态 |
|---|---|---|
| 待实机 | `Kingdom.logKingDead` / `Alliance.leave` 参数编号越界 | 2026-11-08 save16 日志实锤：补丁方法把 `__0` 当实例、`__1/__2` 当首参，Harmony 报 `No parameter found at index 1/2`。已改为 `__instance` + `__0/__1`；`ChronicleSourcePatch` 汇总日志现在会报失败数。**需重启复验**。 |
| 已修（待实机） | 死亡播报仍退回朴素句 | 根因：`FreezeDeath` 用 `KinUtils.IsAvailable`（内部 `isRekt()`）判活，而 `Kingdom.logKingDead` 调用时 Actor 已 `setAlive(false)`，冻结永远返回 null。已改为只校验 `data`；并加「冻结未命中」「退回朴素句」两条日志。**需重启复验**。 |

### UI（P6 代码已改，待实机）

| 级别 | 问题 | 状态 |
|---|---|---|
| P0 | 家谱/世系图拖不动（Q37/Q48） | D83/D84：世系图左键拖动画布（不再拖窗口）；家谱内容裁剪、卡片缩到 0.78；框面拖动已撤，只留标题牌。**D98**：家谱补 viewport/content 两层与 `KinPanInput`（中键/左键拖过阈值），卡片上经 `KinPanRelay` 转发。**D129**：补 `IScrollHandler`（滚轮缩放 0.6–2.2、指针锚定）。**D132**：`ClampAxis` 旧规则「内容短于视口就锁死」是「拖不动」的真因（家谱谱面永远比视口窄），改为自由平移 + 两端各留 56；世次竖栏由窗左沿改为贴树左缘。**待实机** |
| P0 | 君主纪略列表停在行上滚不动、中部拖不动（Q42） | **D97**：行内 `TipButton` 的 `EventTrigger` 阻断冒泡，改用 `UiRowTip`。**待实机** |
| P1 | 滚动条太淡、只能最右缘命中（Q43） | **D97**：4px 暖金手柄 + 淡轨道 + 20px 整轨命中，点/拖任意位置定位。**待实机** |
| P1 | 本纪无直达宗谱、文字同色、详情给证据串（Q44/Q45/Q46） | **D99**：快照宗谱、称谓拆段分色 + 语义档位、`SuccessionNarrative` 与证据分层；**D101**：废止每卷「谱」按钮，改工具条「宗谱」总入口 + 双击君主名，卷次/世次分离，常规承继叙述不再占行。**待实机** |
| P1 | 死亡播报无正式称谓、缺死亡城/享年（Q47） | **D100**：`Kingdom.logKingDead` 源头冻结并定谥，`DeathSentence` 稳定变体，DTO v8。**待实机** |
| P0 | 家谱不能定位亡者（Q49） | **D98**：焦点改账本 ID，死者可切换、可看亲属；「地图定位」仍要求活 Actor。**待实机** |
| P0 | 换人后家谱不跟随焦点（Q38） | D83：`_pinnedId` 钉住卡片点击的焦点，面板真换人才解除 |
| P1 | 本纪右列被裁（Q39） | D83：`UiWindow` 框面最终夹进画布并按宽高比回算 `designScale`；D84：本纪直系注文删「共祖/继任一线」，旁支路径正向 |
| P1 | 字号大于原版（Q40） | D83/D84：`UiPalette` 降至 10/8/7/6；传承核查帝系 7 号；世系图默认缩放 0.8–0.85 |
| P1 | 传承核查列宽在 268 栏内仍偶发压列 | 仍待实机量 prefab 列宽 |
| P1 | 往昔之国目录仍是独立浮层，不像原版列表窗（用户 2026-11-08 要求原版 UI） | **D105**：并入原版 `windows/list_kingdoms` 左侧页签（复用未启用 `Dead` 槽位），`CountryIndexTab` + `ClanScrollList` + 原版 `title_list` 克隆；国史详情保留浮层。**待实机** |

### 结构债

- `KinIndex` 已建（D75）：children 邻接与出生序改查表，`Prove` 走上溯闭包（每候选一次，仍不是距离表）。剩下：`living_by_kingdom` / `male_living_by_kingdom` / `leaders_by_kingdom` / `clan_members_by_provenance` / `descendants_by_root` 未建；当前王位候选仍是「全图活人 + Prove」，Pending 已按年节流，基准见 D83。
- `GenealogyArchive.Repository` 每次访问都 new；`Clan.units` 已不再作为宗祧/分宗候选池（D80/D81）。
- P5 的「五窗统一 ViewModel」以 `LineageReport` + 账本事件实现；没有另造一层 `LineageViewModel` 空壳。族谱/家谱仍读 `ClanHistoryTab` 的 DataS 快照，后续若出现数据不一致再收口。
- 文档已于 2026-11-08 收口：规则=宪法、现状=HANDOVER、理由=DECISIONS、工程规矩=AGENTS；其余在 `docs/reference/` 与 `docs/archive/`，不再维护第二份规则摘要或变更索引。

---

历史问题明细与 2026-11-06 台账见 `docs/archive/ISSUES_2026-11-06.md`。

## 十一、下一步

**D120修复续接**：代码与静态门禁已收口，下一步按`CHECKLIST_INGAME.md` §34验证真实出生/婚姻、摄理年度与皇家提交、战争/死亡回调以及UI。平权换线与多路径择房须后续裁决；性能索引、Legacy全面退役、史料在线补核未实施。学习检查为due，已有策展候选待人工处置，未改长期指导、未重置窗口。下方UI续接属于并行工作，保持其原有范围。

**2026-11-09 UI 续接入口**：先审 HTML，再迁游戏；最终确认为“暖墨绿底、米白正文、克制旧金、深褐控件、原版像素边框、紧凑史册排版”。

- **九页离线样稿（已审）**：审阅 [完整九页离线样稿](../.workbuddy/demo/all-ui-native-standalone.html)，含国史、本纪、往昔之国、氏族宗谱、国家传承核查、人物世系、大宗小宗、个人亲属与总览。已按用户纠正取消虚构三合一“历代表”，保留氏族/国家实际上下文；画布独立采用 8px 原版薄边框，说明收进抽屉，1280×900 预览中人物世系实际画布高 701px（约 82%）。两子代理交付后主线程整合与最终纠正，22:06–22:10（+08:00）九页/四视口检查 169 项、实际单文件 229 项、阅读与列表 99 项、另六组画布场景均通过；未变化的国史沿用 21:55 的 85 项结果，详情见 [T-011](../.workbuddy/tasks/T-20261109-011.md)。旧 [T-008](../.workbuddy/tasks/T-20261109-008.md)/[T-009](../.workbuddy/tasks/T-20261109-009.md) 保留作对照，不再优先审卷轴版。
- **国史阅读窗（已迁入，第一扇）**：2026-11-09 23:13 起 [CountryHistoryWindow](../Code/UI/CountryHistoryWindow.cs) 直接借原版 `windowBig` 精灵做九宫格窗框（不再 `Sprite.Create`——图集 `rect` 与运行期取样区不同源，会取到空白区），新增限定使用的 [UiNativeReader](../Code/UI/Kit/UiNativeReader.cs) 与 `UiPalette` 阅读语义令牌；正文改连续测高 + 章节导航 + 单滚动视口，空国不再重复「国史」主标题。隔离 Unity 探针横屏 1280×900、竖屏 720×1280 各 1047 项通过 / 0 失败，`verify-build` 0 error / 0 warning、架构 0 违例；证据 `.workbuddy/shots/country-history-probe-verify2-20261109-231338-409-f3f5f059` 与 `.workbuddy/shots/country-history-probe-fix1-portrait-20261109-230957-967-3bddd375`，卡片 [T-015](../.workbuddy/tasks/T-20261109-015.md)。真实鼠标/触控、真实存档与手机端未实机。
- **国家传承核查宽窗（形态 B，已实现）**：2026-11-09 23:35 起表格渲染抽到 [KingdomLineageTable](../Code/UI/KingdomLineageTable.cs)（[KingdomLineageTab](../Code/UI/KingdomLineageTab.cs) 页签不变，仅改用共享 `Writer` 并在页脚加「宽窗」入口），新增 [KingdomLineageWindow](../Code/UI/KingdomLineageWindow.cs) 按 `kingdomId` 打开；活国走 `LineageReport.Build`、亡国/无活体退 `BuildHistory`，工具行含范围/本纪/国史/导出；空国与失载仍走同一表体，亡国导出只读。隔离 Unity 探针横屏 1280×900、竖屏 720×1280 各 102 项通过 / 0 失败（含 24 行长表滚动到底、同 id 重开单例、`TryCloseTopmost`、空国「尚无继位记录」），`verify-build` 0 error / 0 warning、架构 0 违例；证据 `.workbuddy/shots/kingdom-lineage-probe-long-1280-20261109-233411-810-56ac77e8` 与 `.workbuddy/shots/kingdom-lineage-probe-long-720-20261109-233500-443-3474a787`，卡片 [T-016](../.workbuddy/tasks/T-20261109-016.md)。页签内嵌表的真实点击、活 Kingdom 场景与真实鼠标/触控仍待实机。
- **氏族宗谱宽窗（形态 B，已实现）**：2026-11-09 23:52 起宗子表抽到共享 [ClanChiefTable](../Code/UI/ClanChiefTable.cs)（[ClanHistoryTab](../Code/UI/ClanHistoryTab.cs) 页签不变，页脚加「宽窗」入口），新增 [ClanHistoryWindow](../Code/UI/ClanHistoryWindow.cs)，按氏族打开，含世系图/大宗小宗两个既有全屏入口；空族「尚无宗子记录」、摄理不占序号、始祖与第 N 世沿用原口径。隔离 Unity 探针横屏 1280×900、竖屏 720×1280 各 48 项通过 / 0 失败（含 24 行长表滚动、同族重开单例、换族自动关窗、`TryCloseTopmost`、空族页脚），`verify-build` 0 error / 0 warning、架构 0 违例；证据 `.workbuddy/shots/clan-history-probe-clan-wide-1280-20261109-235119-106-c12a276a` 与 `.workbuddy/shots/clan-history-probe-clan-wide-720-20261109-235204-699-8f3ae76e`，卡片 [T-017](../.workbuddy/tasks/T-20261109-017.md)。页签内嵌表的真实点击、真实氏族、真实鼠标/触控仍待实机。
- **宽窗字号分层（2026-11-10，已验）**：两扇宽窗表格行改用 `UiPalette.ReaderDetailSize` 16、表头/页脚 `ReaderNoteSize` 14，行高 38（传承核查）/52（宗谱）；窄页签仍为 `DetailSize` 8 与 26/28 行高，调用方不传宽档。隔离 Unity 探针横屏 1280×900、竖屏 720×1280：传承核查各 108 项通过 / 0 失败，宗谱各 50 项通过 / 0 失败；断言按表头 32/28 与数据行 38/52 分开取，并接受窄屏长名按既有 `UiTextFit` 截断。证据 `.workbuddy/shots/kingdom-lineage-probe-wide-font-1280-clean-20261110-001734-704-25b07f30`、`.workbuddy/shots/kingdom-lineage-probe-wide-font-720-20261110-001330-647-a639867b`、`.workbuddy/shots/clan-history-probe-wide-font-clan-1280-20261110-001543-406-786717c3`、`.workbuddy/shots/clan-history-probe-wide-font-clan-720-20261110-001620-219-be20cb63`；`verify-build` exit0、0 error / 0 warning，架构 0 违例。复盘 A/B/C 已落：[D121](DECISIONS.md)、[UI 规范 v2.1](reference/UI_DESIGN_SYSTEM.md) 与本节拆分，卡片 [T-001](../.workbuddy/tasks/T-20261110-001.md)。
- **往昔之国双入口（形态 B，已实现）**：2026-11-10 起目录数据与文本口径（国名 / 末君 / 国祚 / 终局 / 状态 / 起讫 / 盾徽）抽到新 [CountryIndexData](../Code/UI/CountryIndexData.cs)，原版 `list_kingdoms` 页签 [CountryIndexTab](../Code/UI/CountryIndexTab.cs) 不删骨架、只统一视觉（`Reader*` 暖色、像素死国徽章、标题栏下说明、页脚国祚下限注 + 「宽窗」入口），另开独立宽窗 [CountryIndexWindow](../Code/UI/CountryIndexWindow.cs)（`windowBig` 九宫格 + 阅读档分号 + 比页签多一列「起讫」）。隔离 Unity 探针横屏 1280×900、竖屏 720×1280 各 50 项通过 / 0 失败（含四列同表头行、值不出行、每格文本框至少一行高、点行进国史、滚动到底、空态）；证据 `.workbuddy/shots/country-index-probe-linefix-final-20261110-122421-650-b5d91b5a` 与 `.workbuddy/shots/country-index-probe-linefix-portrait3-20261110-122336-867-2657d2b2`，卡片 [T-002](../.workbuddy/tasks/T-20261110-002.md)，取舍 [D122](DECISIONS.md)。
  - **本轮真 bug（已修）**：宽窗行内「国祚 / 末君 / 终局」三列值整片不渲染，而同一份数据在原版页签里正常。根因不在数据、层级、遮罩或字体绑定：单元格矩形高 16（标签 / 14 号）与 20（值 / 16 号）小于一行高，`UiKit.Label` 的 `verticalOverflow=Truncate` 下 UGUI `TextGenerator` 连一行都放不下时生成 **0 个顶点**——对象在、bounds 在、`alpha=1`、`cull=false`，画面上什么都没有。修法：行高 70→80，行内三格按字号给足（国号 29 / 标签 21 / 值 24），并把「每格文本框至少一行高」做成探针断言；同类约束已进 `AGENTS.md` 陷阱表。
  - **顺带两处竖屏修正**：起讫列按 19% 分在竖屏只够 77 像素，`1220—1280` 被截成 `1220—1…`，改为 96 宽下限；状态字原先按起讫列左缘收边，把国号挤成「梁氏山河一统长…」，改为上下两行各占横向区间。
- **共同边界与保护**：上述四扇窗（国史阅读窗、传承核查、氏族宗谱、往昔之国）的真实鼠标/触控、真实存档与手机端均未实机；宽窗字号与往昔之国排版已由隔离探针与截图验证，但游戏需重启才会加载新代码。字体/公共层/本纪基准沿用 [本次交接单](reference/2026-11-09-handoff-ui.md)，继续保护全部旧 WIP。下列 D 系列为既有全项目待办，不代替本次 UI 接续目标。

1. **实机验收**（当前唯一主线）：重启游戏重编 DLL，按 `docs/CHECKLIST_INGAME.md` §1–§25 走；D79–D107 全部只过了静态校验。D106 重点看世界播报去庙号/即位语序、本纪宗法/战事、国史八节与「筑新城 X」；D107 重点看死亡播报不再回退、亡国本纪起讫/在位/末朝、国史逐战与附卷史笔。
2. **D106/D107 存档级文本审查**：对真实存档跑 `Tools/scripts/dump-chronicle-text.ps1 -SaveFolder <存档目录> -Year <当前年>`，输出 `_tmp/text_audit/文本审查_第N年.txt`；逐国看国史/本纪，末尾「可疑模式」应为无（旧档冻结文本命中时逐条确认，不自动改写）。save17 已复跑为「无」；逐战国史要等 D107 代码加载后的新存档才有 `wars`（旧档回退旧事件平铺）。
3. **D107 逐战国史实机**：新开局或读档后打一场普通战/总体战，确认 `wars` 落账（战名、发动者、双方、参战者），国史「战事」一场一段、含开战年在位王与本战伤亡；同一场不因宣战/收场各写一遍；后加入的盟友写「与 X 战」不冒领发动者。
4. **N22复验**：一岁入族上限检查已于save16修正，见§十；此项保留实机回归，不再列为待实现。
5. **修 N21**：精灵名中间段空串（`奥斯瑞安··月雾`），父名段要有回退，不得让空段进入最终名字。
6. **首轮内测**（D91）：只发一句「遇到问题双击反馈收集器，把 zip 拖群里」，流程见 `docs/reference/BETA.md`。
7. **命名线残留**（非宗法主线）：见 `docs/archive/PLAN_WORD_STYLE.md` 的 M1–M3；当前不排期。

未排期想法（只登记，不排期）：字辈、同姓不婚、家族名跟随家长、规则偏差告警、先同母弟、人物面板入口、死者头像快照/支路折叠。

## 十二、交接检查表

1. 规则变了 → 先改 `docs/PATRIARCHAL_CONSTITUTION.md`（写条文 + 11.x 修订段），再改代码，再在 `Tools/sim/Program.cs` 加用例。
2. 新取舍 → `docs/DECISIONS.md`，附理由与被放弃的方案。
3. 新数据键 / 新挂接点 → `Code/Constants/DataS.cs` + 本文第七节。
4. 修了本文第十节的缺陷 → 从表里删掉，并在本文 §十一 或日期日志记一笔。
5. 跑 `Tools/scripts/run-checks.ps1`，结果写进 `.workbuddy/memory/YYYY-MM-DD.md`。
6. 更新本文 §一 状态表与 §八 校验数字。
7. 打包分发前删 `Tools/{build,sim,ledger-sim}/{bin,obj}`。
8. 改模组名/署名 → 同步 `mod.json`、工坊页与 README/CREDITS；GUID 不变时配置、存档、下游依赖都不动；取舍记 `docs/DECISIONS.md`（D96）。
9. 新增文档前先问「是否必须」：规则、现状、理由、工程规矩各只允许一份；能并入现有文档的不新建，同一件事不复制第二份。