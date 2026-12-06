# Busy Feedback Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Show a clear disabled state on the Deploy button and a bottom progress band for busy work, without changing command behaviour.

**Architecture:** Add a pure `DeployGate.BandVisible` decision in core; drive a hand-drawn `Bar` (Yellow, 6px) in the footer from `busy`/download state; add an `IsEnabled=False` trigger to the `Primary` template in `App.xaml`.

**Tech Stack:** C# / WPF / .NET Framework 4.8, xUnit for core tests, env-gated click-test harness for GUI verification.

**Spec:** `docs/superpowers/specs/2026-12-06-busy-feedback-design.md`

## Global Constraints

- No red, no stripes, no queueing of clicks; disabled button keeps full size and "deploy · N" text.
- Progress band: 6px, Yellow, 280ms cubic ease-out for measured progress, 2400ms travelling packet when unknown, no footer height change.
- All text from `Texts`; no new resources unless required; hard edges, 1px borders.
- Build with `dotnet build ... -c Release`; full test suite `dotnet test tests/Hd2Mod.Tests.csproj`.
- Leave the window rendered correctly at 1440×900 and 1200×600, both languages.

## Review Focus

- Short commands under 300ms must not flash a band. Test: `BandVisible` unit test with `busyMs < 300`.
- A download with a known share must show a filling band, not a travelling packet. Test: harness scenario `busyband` with a known share.
- Disabled Deploy must keep the pending count legible. Test: XAML static assertion + screenshot from harness.
- Band must not change footer height or push buttons. Test: harness outputs footer height before/during band.
- Reduced-motion systems must still get a static, visible band. Test: harness with `SystemParameters.ClientAreaAnimation=false` equivalent check in `Bar.Set`.

---

### Task 1: Core decision for band visibility

**Files:**
- Modify: `core/DeployGate.cs`
- Test: `tests/DeployGateTests.cs`

**Interfaces:**
- Produces: `DeployGate.BandVisible(bool busy, int busyMs, bool hasJob) -> bool`

- [ ] **Step 1: Write failing tests**

```csharp
[Fact] public void Band_hidden_before_300ms() => Assert.False(DeployGate.BandVisible(true, 299, false));
[Fact] public void Band_shown_after_300ms_busy() => Assert.True(DeployGate.BandVisible(true, 300, false));
[Fact] public void Band_shown_for_a_download_job() => Assert.True(DeployGate.BandVisible(false, 0, true));
[Fact] public void Band_hidden_when_idle() => Assert.False(DeployGate.BandVisible(false, 0, false));
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `dotnet test tests/Hd2Mod.Tests.csproj --filter FullyQualifiedName~DeployGateTests`
Expected: FAIL because `BandVisible` does not exist.

- [ ] **Step 3: Implement `DeployGate.BandVisible`**

`return hasJob || (busy && busyMs >= 300);`

- [ ] **Step 4: Run the test to verify it passes**

Run: same as Step 2. Expected: PASS.

- [ ] **Step 5: Commit**

`git commit -m "Band: a pure visibility rule for busy feedback."`

---

### Task 2: Disabled Deploy visual

**Files:**
- Modify: `gui/QuickDeploy/App.xaml:100-123` (`Primary` template)
- Test: `tests/VisualFeedbackTests.cs` (new, static XAML assertions following `tests/LanguageFilesTests.cs` precedent)

**Interfaces:**
- Consumes: none
- Produces: `Primary.IsEnabled=False` → `Ground700` ground, `Muted` text, no effect, no stripes.

- [ ] **Step 1: Write failing static test**

New `tests/VisualFeedbackTests.cs`: locate the `Primary` style in `App.xaml`; assert the template contains an `IsEnabled=False` trigger setting `Background` to `Ground700`, `Foreground` to `Muted`, and `Effect` to `{x:Null}`, and that the `Primary` style has no `stripes` element.

- [ ] **Step 2: Run it to verify it fails**

Run: `dotnet test tests/Hd2Mod.Tests.csproj --filter FullyQualifiedName~VisualFeedbackTests`
Expected: FAIL on missing trigger.

- [ ] **Step 3: Add the trigger to the `Primary` template**

Use the exact values from the approved no-stripes render; do not add a border, stripes, or red.

- [ ] **Step 4: Run the test to verify it passes**

Run: same as Step 2. Expected: PASS.

- [ ] **Step 5: Commit**

`git commit -m "Deploy: a quiet negative state for the disabled primary button."`

---

### Task 3: Footer progress band and harness

**Files:**
- Modify: `gui/QuickDeploy/MainWindow.xaml:109-126`
- Modify: `gui/QuickDeploy/MainWindow.xaml.cs` (`Exec` slow/finally, `ShowJob`, `BandHost`)
- Modify: `gui/QuickDeploy/Downloading.cs:15-58` (`Bar` reusable brush and duration)
- Test: `gui/QuickDeploy/MainWindow.xaml.cs` env-gated `HD2QD_CLICK_TEST=busyband` scenario

**Interfaces:**
- Consumes: `DeployGate.BandVisible`, `Bar.Set(double?)`, `Motion.FadeTo`
- Produces: `BandHost` in footer; `HD2QD_WHEEL_OUT` lines: `before`, `during`, `after` with fields `visible`, `enabled`, `footerHeight`, `share`.

- [ ] **Step 1: Write failing harness scenario**

Add `HD2QD_CLICK_TEST=busyband`: at 3s record `before`; start a 1.2s fake `Exec` with a known share; at 3.45s record `during`; at 5s record `after`; write to `HD2QD_WHEEL_OUT` and shut down. Assert expected values in a small script or test runbook: `before.visible=False`, `during.visible=True`, `during.enabled=False`, `after.visible=False`, `after.enabled=True`, equal footer heights.

- [ ] **Step 2: Run the harness to verify it fails**

Run: start the GUI with `HD2MOD_HOME=<sandbox>`, `HD2QD_CLICK_TEST=busyband`, `HD2QD_WHEEL_OUT=<file>`; read the file.
Expected: FAIL — no `BandHost`, no fields, band never visible.

- [ ] **Step 3: Implement the band**

Add a 6px `BandHost` overlay in the footer with negative side/bottom margins; create a `Bar` with Yellow and 2.4s sweep; drive visibility with `DeployGate.BandVisible(busy, busyMs, job != null)` from the 300ms timer, `Exec` finally, and `ShowJob`. Fade out in 200ms. `Bar` gains optional brush key and sweep duration parameters; measured shares animate over 280ms with a frozen cubic ease-out.

- [ ] **Step 4: Run the harness to verify it passes**

Run: same as Step 2.
Expected: PASS with the asserted values, footer height unchanged.

- [ ] **Step 5: Full build and tests**

Run: `dotnet build gui/QuickDeploy/QuickDeploy.csproj -c Release` and `dotnet test tests/Hd2Mod.Tests.csproj`.
Expected: 0 errors; all tests pass.

- [ ] **Step 6: Commit**

`git commit -m "Busy feedback: a progress band in the footer and a real disabled button state."`

---

### Task 4: Codify the rule in the design skill

**Files:**
- Modify: `C:/Users/madma/.agents/skills/hd2qd-ui-design/SKILL.md`
- Modify: `C:/Users/madma/.agents/skills/hd2qd-ui-design/references/components.md`
- Modify: `C:/Users/madma/.agents/skills/hd2qd-ui-design/references/layout.md`

**Interfaces:**
- Consumes: approved no-stripes render and band behaviour
- Produces: updated source skill; repackage `.skill` for Qoder

- [ ] **Step 1: Replace the stripe wording**

In `components.md`, change the busy-button rule to the approved no-stripes visual: `Ground700`, `Muted`, no glow, no stripes, keep label and size.

- [ ] **Step 2: Add the band rule**

In `layout.md`, keep the 6px Yellow band rule; add that it is driven from the 300ms busy delay and download share, and that it must not change footer height.

- [ ] **Step 3: Validate and repackage**

Run skill-creator `quick_validate.py` then `package_skill`. Expected: valid, `.skill` written.

- [ ] **Step 4: Commit repo-side spec and plan**

`git add docs/superpowers/specs docs/superpowers/plans && git commit -m "Document the busy-feedback design and implementation plan."`
