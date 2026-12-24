# AGENTS.md — RimMind-Dialogue

情境社交对白、原生 `express_dialogue` ToolCall 台词与头顶气泡系统。统一经 `DialogueRequestCoordinator` 与 `NpcResponseHandler` 管控自动对话与玩家多轮对话。

## Upward workspace & decision gate

- **跨仓/集成/发布前先向上核销父仓规则**：目录级规则加载止步于当前 `.git` 边界。执行跨模组集成、构建、契约调整或发布前，先运行 `git rev-parse --show-superproject-working-tree` 定位父仓根目录，并读取父仓的 `AGENTS.md` 与唯一决策总账 `docs/README.md`（若独立克隆且该命令返回空，则本文件与 `Source/Core/README.md` 即权威入口，本地编译/测试需将 `RimMind-Core` 置于相邻同级目录）。

## Start here

对话生命周期先读 `Source/Core/README.md`，常用入口：

- 组合根与事件订阅：`Source/RimMindDialogueMod.cs`、`Source/Patches/DialogueGameEventHandlers.cs`、`Source/Data/DialogueLifecycleGameComponent.cs`
- 请求、节奏与清洗：`Source/Core/DialogueRequestCoordinator.cs`、`Source/Core/DialogueCadenceEvaluator.cs`、`Source/Core/DialogueToolParser.cs`、`Source/Core/DialogueTextSanitizer.cs`
- 上下文与响应：`Source/Core/DialogueContextProviderRegistrar.cs`、`Source/Core/NpcResponseHandler.cs`、`Source/Thoughts/ThoughtInjector.cs`
- 门面与 UI：`Source/Core/RimMindDialogueService.cs`、`Source/UI/DialogueOverlay.cs`、`Source/Settings/RimMindDialogueSettings.cs`

## Structure

```text
Source/
├── Core/        协调器、节奏评估器、ToolCall 定义/解析、防污染清洗、上下文注册与有界日志
├── Comps/       CompRimMindDialogue（250 tick 采样，IsEligibleColonist + Awake 守卫）
├── Data/        RimMindDialogueWorldComponent（持久化日志）与 DialogueLifecycleGameComponent
├── Patches/     DialogueGameEventHandlers（订阅 Core GameEvents）+ 专属补丁（BubblePatch/ThoughtPatch）
├── Thoughts/    ThoughtInjector（ENCOURAGED/HURT/VALUED/CONNECTED/STRESSED/IRRITATED/INSPIRED）
└── UI/          DialogueOverlay、Window_Dialogue、Window_DialogueLog
```

Target: RimWorld 1.6 (`net48`) / 1.7 (`net10.0`)，C# 10.0 / Nullable 继承根 `Directory.Build.props`。

## Local invariants

- **统一事件订阅**：`DialogueGameEventHandlers.Register(OwnerModId)` 经 `RimMindAPI.GameEvents` 注入 `CompProperties_RimMindDialogue` 并订阅 `SkillLevelUpGameEvent`、`HediffAddedGameEvent`、`FloatMenuOptionsGameEvent`；新档/读档重置由原生 `DialogueLifecycleGameComponent` 承担；仅保留 Dialogue 专属补丁（`BubblePatch`、`ThoughtPatch`）。
- 继承 `RimMindSubmodBase<RimMindDialogueSettings>`，复用基类 `CurrentSettings`、`DoSettingsWindowContents` 与自动派生的 Harmony ID `mcocdaa.RimMindDialogue`（`DialogueModuleIds.OwnerModId = "RimMindDialogue"`）。
- `DialogueCadenceEvaluator.CalculateProbability` 必须保持纯只读无副作用；随机抽取使用线程安全 RNG（不依赖 `UnityEngine.Random`），时间常量统一用 `RimMindTime.TicksPerDay`。
- `DialogueContextProviderRegistrar` 为 `Dialogue` / `CrisisDialogue` 注册场景级 L0 优先级覆盖（`priority: 1.0f`），并经 `RimMindAPI.MainThreadSnapshot.GetAsync` 读取 Verse 状态；`dialogue_task` 按 `Hints["SpeakerName"]` 与 `Hints["IsMonologue"]` 动态拼装。
- `NpcResponseHandler.Handle` 在主线程再次校验参与者存活且未倒地（`!Downed`），解析失败绝不将原始 LLM 输出展示到气泡或 UI；可选 Memory 写入仅走 `RimMindAPI.Memory`，禁止编译期引用其他功能模组。
- 翻译键前缀 `RimMind.Dialogue.*`（Thought 标签全大写，与 XML 严格一致）。

## Smallest useful verification

```bash
dotnet test Tests/RimMindDialogue.Tests.csproj -c Release -m:2 /p:BuildInParallel=false
dotnet build Source/RimMindDialogue.csproj -c Release -m:2 /p:BuildInParallel=false
```
