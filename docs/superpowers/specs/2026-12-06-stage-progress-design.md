# Stage Progress for HD2QD Operations — Design

Date: 2026-12-06
Status: proposed; no implementation yet.

## Intent and why

Deploy, plugin deploy target (部署目标), add, remove and enable/disable can take longer than 300ms but have no byte share. Today the footer band shows only the 2400ms sweep, so the user cannot tell whether the operation is moving through stages or stuck. The user asked whether each completed business step can count as a segment of progress. It can, provided the UI calls it a stage count, not a percentage or ETA.

## Goals

- Give each of the five operations a fixed, visible stage list.
- Fill the band by completed stages; footer says "已完成 i/N · 业务内容".
- Stages may be weighted: the deploy's own file writes take 5/8 of the bar (1/8, 5/8, 1/8, 1/8), and the deploy reports its real file count inside that stage so the bar moves while files are written.
- Use real file/mod counts where they exist (add batch, delete batch); never invent a work percentage from unequal stages.
- Keep the existing band geometry, 300ms threshold, 250ms gap and 200ms fade.
- Keep downloads, update checks and move packages on their existing real-share fill.

## Non-goals / anti-goals

- No fake percentage or remaining time for stages with unequal duration.
- No new progress for automatic background work.
- No core rewrite of deploy into file-level progress in this change; that remains a later enhancement.

## Approach chosen

**A. Stage counter, stepped fill, stage text.**

- `core/StageProgress.cs` is a pure state machine: `Begin(total)`, `Complete()`, `End()`, `Active`, `Done`, `Total`, `Share`.
- `Share` is `Done / Total` (clamped); the band uses it as a stepped fill.
- Footer text comes from `Texts.F("stage_line", Done, Total, businessDetail)`; both languages get the key and the business-detail key.
- Stage names are defined in the GUI, not core:
  - general: 准备, 执行命令, 读取状态, 渲染
  - add: 准备, 添加文件, 整理库
  - deploy: 准备, 部署文件, 读取状态, 渲染
  - plugin deploy target (部署目标): 解析插件, 插件部署, 读取状态, 渲染
- A known stage count is a real count (`i/N`), never presented as `%`.

## Footer content rule

The footer never shows only `i/N`. Every stage line has both the stage count and the real business content, using `stage_line`:

- English: `Done {0}/{1} · {2}`
- Chinese: `已完成 {0}/{1} · {2}`

`{0}` is finished stages and `{1}` the total; `{2}` is the actual business detail for this step. The stage name is internal only and is not shown. Examples:

- Toggle: `已完成 1/4 · 启用 Appearance` (or `停用 Appearance`).
- Add: `已完成 1/4 · 添加 Cape 1.2 (1/2)`; the add stage includes the file name and the real file index/count.
- Remove/delete: `已完成 1/4 · 移除 Cape` (or `删除 Cape`).
- Official deploy: `已完成 1/4 · 部署到游戏目录（N 个待部署文件）`; the count is the current pending file count, not an invented percentage.
- Plugin deploy target (部署目标): `已完成 1/4 · 部署到 HellForge`; if the plugin sends a `host["progress"]` message, append that message after the target name.

Every stage line names the concrete operation, never just a number. No stage line may be only `1/4`.

Business-detail keys (both languages):

| Key | English | Chinese |
|---|---|---|
| `stage_action_on` | `Enabling {0}` | `启用 {0}` |
| `stage_action_off` | `Disabling {0}` | `停用 {0}` |
| `stage_adding` | `Adding {0} ({1}/{2})` | `添加 {0}（{1}/{2}）` |
| `stage_removing` | `Removing {0}` | `移除 {0}` |
| `stage_deleting` | `Deleting {0}` | `删除 {0}` |
| `stage_deploy_game` | `Deploying to the game folder ({0} pending files)` | `部署到游戏目录（{0} 个待部署文件）` |
| `stage_deploy_target` | `Deploying to {0}` | `部署到 {0}` |
| `stage_reading` | `Reading the library` | `读取库状态` |
| `stage_drawing` | `Drawing the list` | `更新列表` |
| `stage_preparing` | `Preparing the library` | `准备库` |
| `stage_settling` | `Settling the new library` | `整理新库` |

## Operation stage lists

### Enable / disable / option / order (`Change`)

Source: `gui/QuickDeploy/MainWindow.xaml.cs:3447`.

| Step | Stage key | What completes it |
|---|---|---|
| 1 | `stage_local` | local `st.Mods` change, `RenderList`/`RenderDetail` done |
| 2 | `stage_command` | queued `enable`/`disable`/`set` command returns |
| 3 | `stage_state` | state read parsed in `Refresh` |
| 4 | `stage_render` | `Refresh` finished drawing |

Total: 4. No per-file count.

### Remove / delete (`Gone`)

Source: `gui/QuickDeploy/ListMotion.cs:191`.

| Step | Stage key | What completes it |
|---|---|---|
| 1 | `stage_local` | strike/fade animation and local list removal done |
| 2 | `stage_command` | `remove`/`DeleteNow` call returns |
| 3 | `stage_state` | state read parsed |
| 4 | `stage_render` | render done |

Total: 4. A batch delete uses the same four stages for its single command. A confirm dialog always happens before the stage clock starts.

### Add (`DropPaths`)

Source: `gui/QuickDeploy/MainWindow.xaml.cs:10479`.

For N dropped/picked files:

| Step | Stage key | What completes it |
|---|---|---|
| 1 | `stage_prepare` | initial `Library.Load` and before-set built |
| 2..N+1 | `stage_add` | each `Act(Cli.Run("add", p))` returns; N is known |
| N+2 | `stage_settle` | post-add `Library.Load`, selection and `PlanAfterAdd`/`AdviseDrive` done |

Total: N + 2. The footer additionally says "文件 i/N" for the add stage. This is a real item count, not a percent.

### Deploy (official)

Source: `gui/QuickDeploy/MainWindow.xaml.cs:10282`, `core/Deploy.cs:462`.

| Step | Stage key | What completes it |
|---|---|---|
| 1 | `stage_prepare` | `Library.Load` and `Protected.Prepare` done |
| 2 | `stage_deploy` | `Deploy.Run` returns |
| 3 | `stage_state` | state read parsed |
| 4 | `stage_render` | render done |

Total: 4. `Deploy.Run` remains one stage in this change. Its plan already knows `Writes/Moves/Deletes` counts (`core/Deploy.cs:476`), so a later enhancement can expose file-level progress inside stage 2 without changing the stage contract.

### Plugin deploy target (部署目标)

Source: `gui/QuickDeploy/TargetView.cs:104`.

| Step | Stage key | What completes it |
|---|---|---|
| 1 | `stage_target` | plugin target resolved |
| 2 | `stage_plugin` | `PluginTargets.Deploy` returns; `host["progress"]` text stays in the footer |
| 3 | `stage_state` | state read parsed |
| 4 | `stage_render` | render done |

Total: 4. The plugin supplies text, not a count; no percent or ETA is shown. This is the feature behind the left-nav "部署目标" segment, which only appears when a plugin offers a target or the current target is non-official.

## Interaction with the existing band

- Stage share is used only when no real share exists: `bandTestShare ?? bandShare ?? (job != null ? JobShare() : null) ?? stageShare`. A real byte share (a job's `JobShare()`) and a real `bandShare` both outrank the stage share, so a stage share never masks a real download/move byte share.
- When the fill is a stage share, neither the footer nor the band shows a percent; the existing real-share `up_progress` percent rule is unchanged.
- The band still appears only after 300ms and stays through the final render plus the 250ms grace.
- `StageProgress.Share` changes only on stage boundaries; the existing 280ms fill easing animates the step.
- The footer stage line replaces the plain "Working…" line during a staged operation; the "Done" and pending lines still follow the existing rules after the operation.
- No new progress for auto update checks, watcher refreshes, Lua warm or GC.

## Constraints

- .NET Framework 4.8 / WPF; no new package.
- New text keys: `stage_line` and the business-detail keys above, in both `en.json` and `zh-CN.json`; stage names are not user-facing text.
- Do not change command semantics, deploy-button rules, band geometry or footer height.
- Full suite and Release build must pass.
- Verify at 1440×900 and 1200×600, both languages.

## Files to touch

- Create `core/StageProgress.cs`; test `tests/StageProgressTests.cs`.
- Modify `gui/QuickDeploy/MainWindow.xaml.cs`, `ListMotion.cs`, `TargetView.cs`, `Downloading.cs`, `Lang/en.json`, `Lang/zh-CN.json`.
- Add env-gated harnesses for stage progression.
- Update the `hd2qd-ui-design` skill with the stage rule.
