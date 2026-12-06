# Operation-Level Progress Band Implementation Plan (items 1-8)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make the footer progress band represent the full user operation across deploy, plugin deploy target (部署目标), launch, add, remove, downloads, update checks, and move packages.

**Architecture:** Add a pure `WorkScope` in core; signal every click/step with `NoteWork()`; `BandSet()` reads aggregated work time and an optional honest share. The existing 6px Yellow overlay, 2400ms sweep, 280ms known-share fill, and 200ms fade stay unchanged.

**Tech Stack:** C# / WPF / .NET Framework 4.8, xUnit, env-gated `HD2QD_CLICK_TEST` harness.

**Spec:** `docs/superpowers/specs/2026-12-06-operation-progress-band-design.md`

## Global Constraints

- Band threshold: 300ms of aggregated active work; idle grace: 250ms; pulse: 60ms.
- Band: 6px Yellow overlay; 280ms cubic ease-out for measured shares; 2400ms sweep for unknown shares; 200ms fade-out; no footer height change.
- Known share only from real counts/bytes: download/move bytes and update-check `i/n`. Show percent and remaining count; never invent ETA.
- Single fast enable/disable under 300ms must not flash the band.
- Deploy button rule and command semantics unchanged; no queueing.
- No red, no stripes, no new band text unless for update-check percent/remaining; both language files updated together.
- Full suite `dotnet test tests/Hd2Mod.Tests.csproj`; Release GUI build `dotnet build gui/QuickDeploy/QuickDeploy.csproj -c Release`.
- Verify at 1440×900 and 1200×600, both languages.

## Review Focus

- A single fast toggle must not flash the band. Test: `WorkScope` short-scope + `busyflow`.
- Deploy band must survive plugin progress callbacks and the post-command state read. Test: `deployband` and `targetband`.
- Update check must show real `i/n` percent and `n-i` remaining, not a sweep. Test: `updateband`.
- Download/move band must not hide at `EndJob` while install/deploy/refresh continues. Test: `jobfollow`.
- No layout shift or fake progress in any harness. Test: all harnesses assert `footerHeight` unchanged and `share` mode.

---

### Task 1: Land the design docs

**Files:** spec and plan above.
**Interfaces:** Produces: spec and plan for later tasks.

- [ ] **Step 1: Commit both docs** on `develop`: `git add docs/superpowers/specs/2026-12-06-operation-progress-band-design.md docs/superpowers/plans/2026-12-06-operation-progress-band.md && git commit -m "Docs: operation-level progress band design and plan for items 1-8."`
- [ ] **Step 2: Verify** `git status --short` shows no output for these files.

---

### Task 2: Core WorkScope and renamed band input

**Files:** `core/WorkScope.cs` (new), `tests/WorkScopeTests.cs` (new), `core/DeployGate.cs`, `tests/DeployGateTests.cs`.
**Interfaces:** `WorkScope.Note(long)`, `Tick(long,long)`, `Active`, `ElapsedMs(long)`, `Reset()`; `DeployGate.BandVisible(bool workActive, int workMs, bool hasJob)`.

- [ ] **Step 1: Write failing WorkScope tests**: first note starts active; repeated notes accumulate; idle after last note not counted; Tick ends after gap; Tick keeps inside gap; Reset clears.
- [ ] **Step 2: Run focused tests**; expected compile failure because `WorkScope` missing.
- [ ] **Step 3: Implement `WorkScope`** exactly with the interface above.
- [ ] **Step 4: Rename `DeployGate.BandVisible` arguments** from `busy/busyMs` to `workActive/workMs`; update the four existing tests but keep the rule `hasJob || (workActive && workMs >= 300)`.
- [ ] **Step 5: Run focused tests**; expected all green.
- [ ] **Step 6: Full suite and commit**: `git commit -m "Work: aggregate short steps into one operation."`

---

### Task 3: Wire deploy, plugin deploy target (部署目标), launch, add, remove

**Files:** `gui/QuickDeploy/MainWindow.xaml.cs`, `gui/QuickDeploy/ListMotion.cs`, `gui/QuickDeploy/TargetView.cs`, `gui/QuickDeploy/Downloading.cs`.
**Interfaces:** Consumes `WorkScope`, `DeployGate.BandVisible(workActive, workMs, hasJob)`; produces harness `busyflow`, `deployband`, `targetband`.

- [ ] **Step 1: Add failing harnesses**:
  - `busyflow`: three `Change` calls 80ms apart; before/during/after.
  - `deployband`: fake 450ms deploy command + fake 450ms state read; `click`, `during_command`, `after_refresh`, `after`.
  - `targetband`: fake target command with periodic `host["progress"]` messages; `before`, `during`, `after`.
  Assert band visible after 300ms and through final render, hidden after, footer height unchanged.
- [ ] **Step 2: Run harnesses**; expected `during.visible=False` / `after_refresh.visible=False` today.
- [ ] **Step 3: Implement wiring**: replace `busyClock` with `WorkScope`; add `NowMs()`/`NoteWork()`; call at `Exec`, `Deploy_Click`, target `host["progress"]`, after `Refresh()` in `Act`, `Refresh`, `Change`, `Gone`, `DropPaths`. `BandSet()` uses `work.Active`/`work.ElapsedMs`; add 60ms `bandPulse` calling `work.Tick(NowMs(),250)` then `BandSet()`.
- [ ] **Step 4: Run harnesses**; expected all green.
- [ ] **Step 5: Full build/tests and commit**: `git commit -m "Busy band: one continuous signal across a user operation."`

---

### Task 4: Known-share update check and job follow-through

**Files:** `gui/QuickDeploy/MainWindow.xaml.cs`, `gui/QuickDeploy/Downloading.cs`, `gui/QuickDeploy/MoveView.cs`, `gui/QuickDeploy/Lang/en.json`, `gui/QuickDeploy/Lang/zh-CN.json`.
**Interfaces:** Produces `BandSet(double? share)` through a `bandShare` field; harness `updateband`, `jobfollow`.

- [ ] **Step 1: Write failing harnesses**:
  - `updateband`: fake `i/n` progress 0/4, 1/4, 2/4, 3/4, 4/4; assert band visible with `share=known`, footer contains percent and remaining count.
  - `jobfollow`: fake download/move job ends, then a follow-up `Exec` and `Refresh`; assert band visible through `after_job` and `after_refresh`, hidden at `after`.
- [ ] **Step 2: Run harnesses**; expected fail because update check does not drive the band and jobs hide at `EndJob`.
- [ ] **Step 3: Implement known-share plumbing**: add `bandShare` field; `BandSet()` uses `bandShare ?? job share`; update check sets `bandShare=i/n` and calls `NoteWork()`/`BandSet()`; change `up_progress` in both languages to include percent and remaining count; clear `bandShare` at operation end.
- [ ] **Step 4: Extend job follow-through**: `EndJob` and `MoveView` restore call `NoteWork()` after the job and through the following plugin adds/deploy/`Refresh`; do not hide the band at the job boundary if the operation continues.
- [ ] **Step 5: Run harnesses**; expected all green.
- [ ] **Step 6: Full build/tests and commit**: `git commit -m "Progress: known update share and job follow-through."`

---

### Task 5: Codify the expanded rule

**Files:** `C:/Users/madma/.agents/skills/hd2qd-ui-design/**` (source), repackage `.skill`.
**Interfaces:** Consumes: approved 1-8 behaviour.

- [ ] **Step 1: Update skill docs**: operation-level timing, known share from update check `i/n`, job follow-through, no fake ETA, no band for auto work.
- [ ] **Step 2: Validate and repackage** with `quick_validate.py` and `package_skill`; expected valid and `.skill` written.
- [ ] **Step 3: Report installed-copy state**; do not overwrite Qoder installed copy without explicit confirmation.
