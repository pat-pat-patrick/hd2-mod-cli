# Stage Progress Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Show honest stage progress (step i/N + stepped fill) for operations that do not expose a byte or item share.

**Architecture:** Add a pure `StageProgress` model in core; the GUI starts a fixed stage list for each operation, completes stages at real boundaries, and gives `BandSet()` a stage share only when no real share exists. Footer text names the current stage; no percentage or ETA is invented.

**Tech Stack:** C# / WPF / .NET Framework 4.8, xUnit, env-gated `HD2QD_CLICK_TEST` harness.

**Spec:** `docs/superpowers/specs/2026-12-06-stage-progress-design.md`

## Global Constraints

- Stage text format: `已完成 {0}/{1} · {2}` / `Done {0}/{1} · {2}`; `{0}` is finished stages, `{1}` the total, `{2}` the real business content (mod name, file name/count, pending files, target name/plugin text). Never show only `i/N`.
- No `%` for stage progress; real byte/item share outranks stage share.
- Stage share is `Done / Total`, clamped; fill uses the existing 280ms ease.
- Band still appears only after 300ms, stays through final render + 250ms grace, fades 200ms; footer height unchanged.
- Stage share is used only when no real share exists: `bandTestShare ?? bandShare ?? (job != null ? JobShare() : null) ?? stageShare`; a real byte share always outranks the stage share, never the other way round.
- When the fill is a stage share, show no percent in the footer or on the band; the real-share `up_progress` percent rule is unchanged.
- No stage progress for automatic background work; no fake ETA; no new progress for a single fast toggle under 300ms.
- Both `en.json` and `zh-CN.json` updated together.
- Full suite and Release build must pass.

## Review Focus

- A single fast toggle under 300ms must not show a stage or band. Test: `stagechange` before/during; assert every visible stage line also contains the mod name and action.
- Add with N files must use a real N in its add stage and not call it a percent. Test: `stageadd` with two files; assert file names and `1/2`/`2/2`.
- Deploy and plugin deploy target (部署目标) must show completed-stage counts plus real business content, never only `i/N`. Test: `stagedeploy` and `stagetarget`; assert pending count and target/plugin text.
- A state read/render must advance the last stage once, not once per background refresh. Test: harness callback counts.
- Stage share must not override update-check or download real share. Test: `updateband`/`jobfollow` regression.

---

### Task 1: Commit terminology and new docs

**Files:**
- Modify: `docs/superpowers/specs/2026-12-06-operation-progress-band-design.md`
- Modify: `docs/superpowers/plans/2026-12-06-operation-progress-band.md`
- Create: `docs/superpowers/specs/2026-12-06-stage-progress-design.md`
- Create: `docs/superpowers/plans/2026-12-06-stage-progress.md`

**Interfaces:** Produces: all later tasks read the updated terminology and stage spec.

- [ ] **Step 1: Verify no stale Chinese label**

Run: `grep -RIn "目标部署" docs/superpowers`
Expected: no output. The user-facing term is "部署目标（插件目标）" / "plugin deploy target (部署目标)".

- [ ] **Step 2: Commit**

```bash
git add docs/superpowers/specs docs/superpowers/plans
git commit -m "Docs: stage progress design and 部署目标 terminology."
```

---

### Task 2: Pure StageProgress model

**Files:** `core/StageProgress.cs` (new), `tests/StageProgressTests.cs` (new).

**Interfaces:** Produces `StageProgress.Begin(int total)`, `Complete()`, `End()`, `Active`, `Done`, `Total`, `Current`, `Share`.

- [ ] **Step 1: Write failing tests**

```csharp
[Fact] public void Begin_starts_at_stage_one_with_zero_share();
[Fact] public void Complete_advances_stage_and_share();
[Fact] public void Completing_past_total_stays_at_total();
[Fact] public void End_clears_active_state();
```

Assertions: Begin(4) → Current=1, Share=0; Complete → Done=1, Current=2, Share=.25; three more → Share=1, Current=4; extra Complete stays Done=4; End → Active=false.

- [ ] **Step 2: Verify red** with `dotnet test tests/Hd2Mod.Tests.csproj --filter FullyQualifiedName~StageProgressTests`; expected compile failure.

- [ ] **Step 3: Implement `StageProgress`**

State is `active`, `done`, `total`; `Current = active ? Math.Min(total, done + 1) : 0`; `Share = total <= 0 ? 0 : Math.Min(1, done / (double)total)`; `Complete` clamps at total.

- [ ] **Step 4: Verify green** with the focused test; then full suite and commit.

`git commit -m "Stage: a pure counted-stage model."`

---

### Task 3: GUI stage plumbing and non-deploy flows

**Files:** `gui/QuickDeploy/MainWindow.xaml.cs`, `gui/QuickDeploy/ListMotion.cs`, `gui/QuickDeploy/Downloading.cs`, `Lang/en.json`, `Lang/zh-CN.json`.

**Interfaces:** Consumes `StageProgress`; produces `StageBegin(params string[] keys)`, `StageComplete()`, `StageEnd()`, `stageShare`; `BandSet()` precedence includes stage share.

- [ ] **Step 1: Write failing harness `stagechange` and `stageadd`**

`stagechange`: a `Change` on the first mod records `before`, each stage line, `after`; assert 4 stage lines and final hidden band. `stageadd`: two files through `DropPaths`; every stage line carries `stage_many_adding` (`添加 2 个文件`) plus ` · ` and `stage_many_item` (`1/2：Cape 1.2.zip`), then `stage_add_settle` with the library count; the run must show those exact counts and no `%` (this harness records its lines, it has no `strict` line of its own).

- [ ] **Step 2: Verify red** (expected: no stage text and no stage fill).

- [ ] **Step 3: Implement plumbing**

Add `StageProgress stages`, `double? stageShare`; `StageBegin`/`StageComplete`/`StageShow`/`StageEnd`; `BandSet` uses `bandTestShare ?? bandShare ?? (job != null ? JobShare() : null) ?? stageShare` so a real byte share outranks stage share; `PulseBand` condition includes `stages.Active`; add `stage_line`, `stage_action_on`, `stage_action_off`, `stage_many_adding`, `stage_many_item`, `stage_removing`, `stage_deleting`, `stage_deploy_game`, `stage_deploy_target`, `stage_add_settle` in both languages (the add's first stage reuses the `stage_many_adding` batch header). `StageShow` must always include the operation's real business detail, never only `i/N`, and a stage fill shows no percent.

- [ ] **Step 4: Wire `Change` and `Gone`**

`Change`: Begin 4 (`stage_local`, `stage_command`, `stage_state`, `stage_render`), complete after local render, after command, and add a one-shot `Refresh` state/render callback (do not advance on background refreshes). Every stage line carries `启用/停用 {mod name}`. `Gone`: same 4 stages, including the animation/locals stage; every stage line carries `移除/删除 {mod name}`.

- [ ] **Step 5: Wire `DropPaths`**

Begin `N + 2`: the `stage_many_adding` header, `stage_many_item` i/N for each file (footer includes the file name and its place), `stage_add_settle`; complete after the library read, each `Act(add)`, and final selection/plan; no nested stage from per-add state reads.

- [ ] **Step 6: Verify green; full build/tests; commit**

`git commit -m "Stage: counted progress for add, remove and quick changes."`

---

### Task 4: Deploy and plugin deploy target stages

**Files:** `gui/QuickDeploy/MainWindow.xaml.cs`, `gui/QuickDeploy/TargetView.cs`, `Downloading.cs`.

**Interfaces:** Consumes stage plumbing; produces `stagedeploy`, `stagetarget` harnesses.

- [ ] **Step 1: Write failing harnesses**

`stagedeploy`: fake deploy command and fake state read; assert `准备`, `部署文件`, `读取状态`, `渲染`, no `%`. `stagetarget`: fake target deploy with `host["progress"]`; assert `解析插件`, `插件部署`, `读取状态`, `渲染`, and that plugin text remains in the footer.

- [ ] **Step 2: Verify red**.

- [ ] **Step 3: Wire official deploy**

`DeployNow`: Begin 4 weighted `{1, 5, 1, 1}` with no separate per-stage keys (the same `stage_deploy_game` detail is re-said on each line, the write's own counts come from `stage_deploy_check`/`stage_deploy_match`/`stage_deploy_files`); complete the library-ready stage at `StageBoundary` before the writes, the writes after `Deploy.Run`, and the state/render stages via the same one-shot `Refresh` callbacks; stage 1 and the lines between the checks carry `部署到游戏目录（N 个待部署文件）`; the check and write lines carry their own counts; do not advance on watcher refreshes.

- [ ] **Step 4: Wire plugin deploy target (部署目标)**

`DeployToTarget`: Begin 4 (`stage_target`, `stage_plugin`, `stage_state`, `stage_render`); complete target after `PluginTargets.Of`, plugin after `PluginTargets.Deploy`, and keep `host["progress"]` text as stage detail without a share. Every stage line carries `部署到 {target title}` plus any plugin message.

- [ ] **Step 5: Run both harnesses, full suite and Release build; commit**

`git commit -m "Stage: deploy and 部署目标 progress."`

---

### Task 5: Codify and package

**Files:** source skill `C:/Users/madma/.agents/skills/hd2qd-ui-design/**`; package `.skill`.

**Interfaces:** Consumes approved stage design; produces updated skill source and package.

- [ ] **Step 1: Add the stage rule**

State that stage counts are real counts but not percentages; stage names and `i/N` go in the footer; real byte/item share outranks stage share; plugin deploy target (部署目标) uses stage text only.

- [ ] **Step 2: Validate and repackage** with `quick_validate.py` and `package_skill`.

- [ ] **Step 3: Report installed Qoder copy**; do not overwrite without explicit confirmation.
