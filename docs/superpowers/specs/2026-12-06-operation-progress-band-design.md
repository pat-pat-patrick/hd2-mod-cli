# Operation-Level Progress Band — Design

Date: 2026-12-06
Status: proposed after real-window observation.

## Intent and why

The shipped band is driven by `Exec`'s `busy` timer and by download jobs. In real use it appears only for a short while after a deploy, and not during enable/disable or add/remove. Enable/disable and add/remove usually consist of several short steps: an optimistic UI change, a CLI command, a state read, plus rendering. Each step is often under 300ms, so `BandVisible(busy, busyMs, job)` never returns true, while the Deploy button stays disabled across the whole operation because `DeployGate.Enabled` sees `waiting > 0` or a stale state. The user sees a disabled button and no progress.

Deploy itself also outlives the `busy` timer: after `Exec` finishes, `Act` still performs a `Refresh()` state read, `Render()`, last-done/MDL3 footer work, and the folder watcher can start another read. The band currently stops at the `Exec` `finally`, so even a long deploy shows only a short sweep. The fix must cover the whole user operation, including the post-command read and render.

The goal is to show one continuous band for a user-level operation, not for one command.

## Evidence from the shipped code

- `gui/QuickDeploy/Downloading.cs:133-163` — `BandSet()` reads `busyClock` from `Exec` and the download `job`; it is never called by `Change`/`Gone`.
- `gui/QuickDeploy/MainWindow.xaml.cs:3040-3072` — `Exec` owns `busyClock`; the 300ms timer and the `finally` call `BandSet()`.
- `gui/QuickDeploy/MainWindow.xaml.cs:3147-3175` — `Change` (enable/disable/option/order) uses `waiting++`, `Queued(Cli.Run(...))`, `waiting--`, `Refresh()`. No `BandSet`.
- `gui/QuickDeploy/ListMotion.cs:191-222` — `Gone` (remove/delete) animates the row, mutates the local list, then `waiting++`, `Queued(...)`, `waiting--`, `Refresh()`. No `BandSet`.
- `gui/QuickDeploy/MainWindow.xaml.cs:10164-10198` — `DropPaths` loops `Act(Cli.Run("add", p))`; each `Exec` is short and ends with `busy=false`, so the band hides between files.
- `gui/QuickDeploy/MainWindow.xaml.cs:2669-2735` — `Refresh()` performs a queued `Cli.Run("state")`, parses, renders, and may loop while `waiting > 0`. Its duration is not part of any progress signal today.
- `gui/QuickDeploy/MainWindow.xaml.cs:9960-9973` — `Deploy_Click` → `DeployNow` → `Act` → `Exec`. The official deploy body loads the library, prepares protected/session mods, runs `Deploy.Run`, and builds the footer message; none of these stages signal the band.
- `gui/QuickDeploy/TargetView.cs:104-120` — plugin deploy target (部署目标) installs `host["progress"]` as a footer callback only; it does not signal the band or provide a share. `PluginTargets.Deploy` can be long (e.g. compiling code mods), but `BusySet` is not called from the callback.
- `gui/QuickDeploy/MainWindow.xaml.cs:3090-3109` — after `Exec` returns, `Act` handles refusals, sets `lastDone`, calls `Refresh()`, and merges the MDL3 note after the state read. `BandSet` only saw the `Exec` window.

## Fixed flow shapes

| User operation | Fixed steps | Current band |
|---|---|---|
| Enable / disable one mod | optimistic local change → `waiting++` → `enable`/`disable` command → `waiting--` → state read → render | none |
| Add one or more mods | for each file: `Act(add)` → `Exec` → `Refresh`; then `Library.Load()` → select new mod → `PlanAfterAdd`/`AdviseDrive` | only if a single `Exec` exceeds 300ms |
| Remove from library | fade row (140ms) → local list change → `waiting++` → `remove` command → `waiting--` → state read → render | none |
| Delete from disk | strike row → local list change → `waiting++` → `Cli.Call(Ops.DeleteMod)` → state read → render | none |
| Deploy (official) | `ChooseGame` only when no game; else `Act` → `Exec(Library.Load → Protected.Prepare → Deploy.Run)` → refusal/MDL3 handling → `lastDone` → `Refresh()` → state read → render | yes, but only during `Exec`; stops before `Refresh` |
| Deploy (plugin target) | `DeployToTarget` installs `host["progress"]` footer callback → `Act` → `Exec(PluginTargets.Of → PluginTargets.Deploy → refused dialog)` → `Refresh()` → state read → render | yes, but only during `Exec`; callback does not keep it alive |
| Launch with pending changes | session/protected preparation may add `Session.Begin` and a deploy; then launch | inherits the deploy gap |
| Download | `Job` stages with byte counts | yes, with known share |

These shapes are fixed in code, but nested and repeated operations occur: a batch add repeats the add cycle; `AdjoinPacks` can trigger a `move`; a refusal dialog can add another `Exec`. A per-command timer therefore cannot represent the whole operation.

## Goals

- Show the band when the aggregated user operation, not a single command, exceeds 300ms.
- Keep the band visible across short gaps between steps and through the final state read.
- Keep the disabled Deploy button rule unchanged.
- Preserve 6px Yellow geometry, 280ms cubic ease-out for measured shares, 2400ms sweep for unknown shares, 200ms fade-out, and no footer height change.

## Non-goals / anti-goals

- Do not invent progress percentages for enable/disable/add/remove/deploy. Only download `job` has a real share.
- Do not make the band a queueing mechanism or change command ordering.
- Do not add a second accent, red, stripes, or text inside the band.
- Do not flash the band for a single command under 300ms.

## Approaches considered

1. **Extend `Exec`'s `busyClock` to cover `waiting` and `Refresh` by setting `busy=true` everywhere.** Rejected: `busy` also blocks commands and controls `IsHitTestVisible`; changing it would alter interaction and risk dropping clicks.
2. **Add explicit `WorkBegin/WorkEnd` around every user action.** Possible but invasive: nested actions and multiple early returns would need precise pairing in `Change`, `Gone`, `DropPaths`, `Act`, `Exec`, and `Refresh`.
3. **Aggregate work signals with a small state machine and a short idle grace.** Chosen. Every flow step calls one `NoteWork()`; a timer ends the scope only after 250ms without a signal. Elapsed time accumulates across consecutive steps and excludes idle gaps. This matches the real flow without changing command semantics.

## Chosen design

### Core: `core/WorkScope.cs`

A pure, testable state machine:

```csharp
public sealed class WorkScope
{
    public bool Active { get; }
    public long ElapsedMs(long nowMs);
    public void Note(long nowMs);
    public void Tick(long nowMs, long gapMs);
    public void Reset();
}
```

- `Note(nowMs)` starts a scope on the first signal and refreshes `last`; repeated notes keep the same scope and accumulate elapsed time.
- `ElapsedMs(nowMs)` returns `elapsed + (last - started)` while active, so time after the last signal is not counted.
- `Tick(nowMs, gapMs)` ends the scope when `nowMs - last >= gapMs`, freezing elapsed time.
- `Reset()` clears all state for tests or shutdown.

No wall-clock dependency lives in core; the GUI supplies milliseconds.

### GUI wiring

- Replace `Stopwatch busyClock` with `readonly WorkScope work = new WorkScope();`.
- Add `static long NowMs()` and `void NoteWork()` in `MainWindow`. `NoteWork()` calls `work.Note(NowMs())` and then `BandSet()`.
- `DeployGate.BandVisible` keeps the same rule `hasJob || (workActive && workMs >= 300)` but its first two arguments are renamed to `workActive` / `workMs` to reflect the new source.
- `BandSet()` computes `active = work.Active || job != null`, `workMs = work.ElapsedMs(NowMs())`, and shows the band through the existing `Bar`.
- For a deploy, the delay before show is measured from `Deploy_Click`, not from the first `Exec` tick. A short command plus a slow state read can therefore still reach 300ms and show a band. If the user lacks a game folder and `ChooseGame()` opens a picker, that dialog is the user's own wait and is not counted as manager work.
- Plugin deploy target (部署目标)'s `host["progress"]` callback calls `NoteWork()` on each progress message, so a plugin that works for seconds keeps the same band alive. The message remains in the footer; the band keeps the 2400ms packet because the plugin supplies text, not a share.
- A 60ms `bandPulse` timer runs while the band is visible. Each tick calls `work.Tick(NowMs(), 250)` then `BandSet()`. The 250ms grace bridges gaps between steps and between `Exec` and `Refresh`; after the final step the band fades out over 200ms as today.
- Known share remains only for `job`; all other work uses the 2400ms Yellow packet.

`NoteWork()` call sites:
- `Exec`: at entry and in `finally` after `busy=false`.
- `Deploy_Click`: at entry before the target/game-folder branch, so the operation clock starts at the click.
- `DeployToTarget`'s `host["progress"]` callback: on every message from the deploy thread.
- `Act`: after `Refresh()` is started, covering the post-command read and footer work.
- `Refresh`: at entry after the duplicate-refresh guard, and after `Render()` / on failure.
- `Change`: after validation, after `waiting++`, after `waiting--`, and after the `Refresh()` call.
- `Gone`: at entry, after `waiting++`, after `waiting--`, and after `Refresh()`.
- `DropPaths`: at entry and after the final library/selection work.

The Deploy button continues to use `DeployGate.Enabled(busy, waiting, fromSaved, deploying, stateCurrent, ...)`; no change to its semantics.

## Expected behaviour

- One fast toggle with a short command and state read: no band, because total active time stays under 300ms.
- Three toggles 80ms apart, each command and state read under 300ms: band appears once total active time exceeds 300ms and stays until the last state read renders plus 250ms.
- Add five zips: band stays across all `Exec`/`Refresh` cycles and hides after the final render.
- Remove or delete: band covers the 140ms animation, command, and state read if the total exceeds 300ms.
- `Deploy`: one continuous band from click through `Exec`, target progress callbacks, refusal/MDL3 handling, `Refresh()`, state read, and `Render()`; it fades only after the final render. The footer may still say "Done: ..." for three seconds; the band can be gone while that text remains.
- Download: unchanged known-share fill.

## Approved scope: review items 1-8

The user approved the first eight items of the progress audit. In this design:

1. Official deploy: band from click through `Exec`, MDL3/refusal handling, `Refresh`, render.
2. Plugin deploy target (部署目标): same, with every plugin `host["progress"]` message keeping the operation alive.
3. Launch with pending changes: all deploy preparation and launch hand-off steps are one operation.
4. Add/import: every file in `DropPaths`, plus final `Library.Load`/`PlanAfterAdd`/`AdviseDrive`, is one operation.
5. Remove/delete: `Gone` animation, local mutation, command, `Refresh`, render; multi-remove is one operation.
6. Download/install: keep the existing known byte share and card bar; extend the band through `EndJob` and the following `Refresh` instead of hiding at the job boundary.
7. Check all updates: the existing `i/n` callback becomes a known share for the band and footer: fill `i/n`, show percent and `n-i` remaining. Never invent a time.
8. Move pack export/restore: keep the existing byte-share bar; extend the band through the post-restore plugin adds, deploy, and `Refresh`.

Items 9-18 from the audit are out of scope for this change. Automatic background work stays silent; a single fast enable/disable must not flash a band.

## Constraints

- .NET Framework 4.8 / WPF; no new package.
- New text for update-check percent/remaining goes into both `en.json` and `zh-CN.json`; no other new text or language keys.
- The harness must remain env-gated and leave normal behaviour inert.
- Full test suite and Release build must pass.
- Verify at 1440×900 and 1200×600, both languages.

## Files to touch

- Create `core/WorkScope.cs`; test `tests/WorkScopeTests.cs`.
- Modify `core/DeployGate.cs` and `tests/DeployGateTests.cs` for renamed parameters.
- Modify `gui/QuickDeploy/MainWindow.xaml.cs`, `Downloading.cs`, `TargetView.cs`, `MoveView.cs`, `Lang/en.json`, `Lang/zh-CN.json`, and test-only env hooks.
- Update `hd2qd-ui-design` skill source with the operation-level rule.
