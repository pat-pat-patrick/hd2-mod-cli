# Busy feedback for the Deploy action — design

Date: 2026-12-06
Status: approved by the user after two real WPF renders (with and without stripes).

## Intent and why

After an add, remove or switch, the Deploy button is correctly disabled by `DeployGate`, but the only visible change is the loss of the hand cursor. The user could not tell why the button had stopped working, and had no expectation of when it would return. The fix is visual feedback only: no change to command ordering, no queueing, no new business rule.

## Goals

- Show a clear negative state on the disabled Deploy button, without making it look like an ordinary Ghost button.
- Show a bottom progress band for busy work lasting longer than 300 ms, with an expectation of completion.
- Keep the footer height and the primary action position fixed.

## Non-goals / anti-goals

- No red: the palette reserves red for irreversible actions.
- No queueing of clicks behind a busy command; a disabled button is not clickable.
- No change to `DeployGate.Enabled` semantics or to which flows disable the button.
- No stripes: the striped render read as a "do not use" hazard sign and covered the label.

## Constraints

- WPF on .NET Framework 4.8; resources come from `App.xaml`; motion from `Motion.cs`.
- The installed `hd2qd-ui-design` skill already specifies a 6px bottom progress band, `Yellow`, 280ms measured fill, a 2400ms travelling packet when no share is known, and no layout shift.
- The existing `Bar` in `Downloading.cs:15` is hand-drawn (no WPF `ProgressBar`), Blue fill, 1.3s sweep. It is reused for the new band; Blue is only for the download card's own bar, not the new band.

## Approach chosen

1. **Button**: add an `IsEnabled=False` trigger to the `Primary` control template in `App.xaml`. At rest the button stays the yellow primary action. When disabled: `Ground700` ground, `Muted` label, no glow, square corners, full size. This is the no-stripes render the user approved (`docs/deploy-disabled-mockup.png`). The badge "deploy · N" remains, so the pending work is still visible.
2. **Progress band**: a 6px track docked to the bottom edge of the footer, with negative side and bottom margins so it does not take layout height. Fill with `Yellow`. Use the existing `Bar` with `Yellow` and a 2400ms sweep when no share is known; use a 280ms cubic-ease-out width change when a share is available (download jobs). The band appears once a command has been busy for 300ms and fades out over 200ms when work ends. The footer text and buttons stay put.

## Other approaches considered

- **Striped disabled button**: rejected after a real render — stripes covered the label and read as prohibition rather than temporary unavailability.
- **Yellow-outline disabled button**: rejected by the user; keeping the accent on a disabled button was misleading.
- **A WPF `ProgressBar`**: rejected; it brings the system look and cannot match the Night Ops palette.

## Parts left to the implementer

- Add the trigger and the band markup.
- Drive the band from the existing `busy` timer and download `Job` share; no new command state.
- Add regression tests where a pure seam exists; verify the render at 1440×900 and 1200×600 in both languages.
- Update the `hd2qd-ui-design` skill's disabled-state rule to match the approved render.
