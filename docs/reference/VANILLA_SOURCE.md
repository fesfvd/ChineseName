# 反编译源码工具链（vanilla.py）

> **本文件负责什么**：怎么查游戏原版实现、怎么重建索引、契约校验查什么、知道哪些查不出来。
> 不负责：模组自身架构（→ `docs/CODE_MAP.md`）、工具总目录（→ `docs/TOOLS.md`）、规则（→ 宪法）。
> 新建 2026-11-09。

## 一、为什么有它

游戏原版行为的**唯一事实源**是反编译源码 `E:/Game/源码/Assembly-CSharp/`（2443 个 `.cs`，ILSpy 产物）。
过去它只被当「人工 rg 的参考」：改 Harmony 挂接时靠日志、存档和记忆猜原版语义，`AccessTools` 名称写错、参数个数变了、private 成员被改名，都要等实机才炸。

现在两件事自动化：

1. **查询**：`show / find / callers / callees / impact` 直接读真实源码或 codegraph 索引，不用打开 2443 个文件。
2. **契约**：`check` 把 `Code/` 里每一处 `AccessTools.Method/Property/Field` 与源码比对，进 `run-checks`。

## 二、命令

```bash
python Tools/scripts/vanilla.py show WarManager.endWar           # 单个方法完整体（带行号）
python Tools/scripts/vanilla.py show WarManager.endWar --calls   # 实现 + callers/callees（一条命令）
python Tools/scripts/vanilla.py show Kingdom                     # 类型成员表（字段/属性/方法/参数个数）
python Tools/scripts/vanilla.py find "endForSides"       # 按正则搜源码行（--type/--max）
python Tools/scripts/vanilla.py callers setKing          # 谁调用了它（codegraph）
python Tools/scripts/vanilla.py callees endWar           # 它调用了谁（codegraph）
python Tools/scripts/vanilla.py impact logKingDead       # 改它影响谁（codegraph，传递闭包）
python Tools/scripts/vanilla.py check                    # AccessTools 契约校验
python Tools/scripts/vanilla.py status                   # 源码/镜像/索引状态
python Tools/scripts/vanilla.py sync                     # 重建索引（游戏更新后）
```

- `find` / `show` / `check` **永远读真实源码**，索引不参与，不会因为镜像陈旧而骗人。
- `callers` / `callees` / `impact` 走 codegraph，读的是镜像（模组目录之外，默认 `%LOCALAPPDATA%\ChineseName\vanilla-src`）。
- 源码根可用 `--src` 或环境变量 `VANILLA_SRC` 覆盖；默认 `E:/Game/源码/Assembly-CSharp`。

典型问题怎么查：

| 你想知道 | 命令 |
|---|---|
| 原版这个方法的完整实现 | `show Type.Method` |
| 实现 + 谁调它/它调谁，一次看全 | `show Type.Method --calls` |
| 这个类有哪些字段/方法、参数几个 | `show Type` |
| 某个字符串/常量在原版哪出现 | `find "正则"` |
| 原版谁会调它（影响面） | `callers X` / `impact X` |
| 我的 `AccessTools.Method(typeof(War), "endWar")` 还对吗 | `check` |

## 三、索引

- 镜像：**模组目录之外**，默认 `%LOCALAPPDATA%\ChineseName\vanilla-src`（可用 `--mirror` 或环境变量 `VANILLA_MIRROR` 覆盖）。
  **绝不能放回模组目录**：NML 编译模组目录下所有 `.cs`（含 `_tmp/`），2443 个反编译文件放进去会让整树编译直接失败——这是 2026-11-09 实测踩过的坑。
- 索引：镜像下的 `.codegraph`（约 70 MB，2443 文件 → 37,502 nodes / 107,339 edges，首次约 34 秒）。
- `sync` 做三件事：同步源码到镜像、`codegraph init/sync`、写 `.vanilla-source.json`（记录源目录与时间）。
- **游戏更新后必须 `sync` 一次**，否则 `callers/callees/impact` 仍是旧图的结论。
- `callers/callees/impact` 与 `show --calls` 会先比较源码最新 mtime 与索引指纹时间，源码更新更晚会打一行「索引可能过期」提示（提示不阻断，避免只读查询被卡）。

## 四、契约校验 `check`

扫描 `Code/**/*.cs`，提取 `AccessTools.Method/Property/Field(typeof(T), "name")` 与 `nameof(...)` 形式，逐条验证：

- 类型存在；
- 成员存在（区分 Method/Property/Field）；
- 方法参数个数与 `new Type[]{...}` 一致。

当前基线：**73 处引用（20 处字面量名称，其余 `nameof`），0 不一致**。
`run-checks.ps1` 的 `vanilla-contract` 步用 `check --soft`：源码树不存在时跳过（不是硬门），但改过原版挂接后必须手动跑一次。

## 五、查不出来的（必须实机或另想办法）

- **访问级别**：编译引用 `Assembly-CSharp-Publicized.dll` 时成员全 public；运行期是真实程序集。`check` 只能证明存在与参数个数，**不能证明 private/protected 可直调**——照旧走 `AccessTools`，不直调私有成员（AGENTS §七）。
- **重载歧义**：只写名字、不写参数类型时，`check` 只验个数；有重载的类型要看 `show Type` 核对签名。
- **真实时序/协程/Unity 生命周期**：源码能读顺序，但事件触发次数、帧边界仍要靠日志与实机。
- **codegraph 边质量**：模组自身索引里观察到字段名吃掉同名引用的误解析（`ClanTreeModel.Kingdom` 吸走全库 `Kingdom` 边），原版树同样可能有——`callers/callees/impact` 只当**量级与候选清单**，关键结论回源码行核对。
- **ILSpy 丢失的信息**：`async` 状态机、编译器生成类型、特性实参等的可读性有限，遇到 `<...>d__` 类型看 `CLAUDE.md` 的说明或直接读调用点。

## 六、改原版挂接的固定顺序

1. `show Type.Member` 读实现，确认语义与时序；
2. `show Type` 核对真实签名与访问级别；
3. `callers/impact` 看影响面，判断 prefix/postfix/transpiler 哪个层级；
4. 写补丁；
5. `python Tools/scripts/vanilla.py check` 必须「全部一致」；
6. `run-checks` 全绿后进游戏验（AGENTS §七：静默失败比崩溃更难查）。