**The invariant: a Windows teacher who has not agreed to the Licence Agreement answers it before Plantoir opens anything, and once they agree, in the installer or in Plantoir, is never asked again on that Windows account.**

Branch `issue/1018-agree-win` from `origin/int/74-fifteenth-window` (d795897f6), 2026-12-24. Written, not built: no compiler, no Inno Setup and no test has seen it. Rulings 115, 116 and 127; prototype page four, section J, drawings 39 to 42.

## What is here
- Contract, one commit of `contracts/` alone: `toolchain.json` `windowsNodeVcRuntime.licence` says who is asked and that a notice is not an agreement; new `windowsNodeVcRuntime.agreeing` (record, terms' version, words, 11 cases, what was rejected); `shared-rules.json` `activityTrail.mustRecord` gains `licence agreement answered`, `appliesOn: ["windows"]`. By reading, the Mac's tests stay true: `ToolchainContractTests` reads other keys, and `SharedRulesContractTests` leaves out an event that is not the Mac's.
- `Plantoir.Core/Models/LicenceAgreement.cs` (rule, words, record), `Plantoir/Views/LicenceAgreementWindow.cs` (the step), `App.xaml.cs` (asks after the settings are read, before Undo's recovery; the rest of a launch is `OpenPlantoir`), `installer.iss` (writes the same record, only when its page was shown and accepted).
- A click on a deploy's notification while the step is up is kept until the windows are open.
- `DrivenApp` writes the record for every window test; `hasAgreed: false` gives a teacher who never agreed.
- The six lows of the third review of 1010b: a failed look for a choice is DRIVER PROBLEM; `--self-test-install` with no path stops; ALL of the notice's terms are held equal to the page's; the missing theory row (and one more); the status word in `win-rehearsal.py`'s docstring (in `vm-tools`). The sixth, the contract's clause, is the first line above.

## Premises that did not hold
- There is no agree step on the Mac to copy: it carries nothing of Microsoft's. The model is the installer's page and the accepted drawings.
- It is a window, not a dialog (a ContentDialog needs a window already open), so `DialogTitleScanTests`' census does not change.

## For the clerk
App build (`-p:Platform=x64`), then:
- `LicenceAgreementTests`, `InstallerLicencePageTests`, `InstallerRunningWorkTests`, `AppUpdatesContractTests`, `AppUpdaterTests`, `AppOpenedAndClosedTests`, `ContractTests`, `ActivityTrailWiringTests`, `UndoWriterScanTests`, `WindowThemeSourceTests`, `DefaultButtonScanTests`, `DialogTitleScanTests`, `ToolchainContractTests`, `NativeModuleImportsTests`; `WindowRulesTests` in `Plantoir.UiTests.FirstInstall.Tests`, and build `Plantoir.UiTests.FirstInstall`.
- Window: `LicenceAgreementUiTests` with `PLANTOIR_UI_CAPTURE_DIR` set (three pictures: `1018-as-it-opens`, `1018-not-accepted`, `1018-accepted`), once more in dark mode; then `AboutDialogLinksUiTests` (any test through `DrivenApp`: the step must not be in its way) and `ScheduledToastWithdrawalUiTests`.
- Look at the pictures for: the whole page seen without scrolling at 100% and 150%; Continue in the accent only in the third. With the keyboard: Tab reaches both choices without choosing either.
- `installer.iss` compiled with ISCC. A hand-run install leaves `licence-agreed.txt` (`2026-11-19`); a `/VERYSILENT` one does not.
- Must-fail rows: `vm-tools/guest/1018-win-mustfail.json` (16; row 13 is in the driver's own test project).
- By hand: at 150% and 200%, drag the window's edge in and snap it: Quit Plantoir and Continue stay on the screen. Enter with Quit Plantoir focused quits, "I accept" chosen or not.
- Narrator as the step opens (the review's LOW 3): write down what it says by itself. By reading, that is the window's name and "I accept the agreement"; the terms are reached in scan mode.

## Still owed before the cut
The clean-machine rehearsal with a signed candidate (issue #1018, item 3), now also: an update from 1.x that installs itself meets the step at the next opening.

## Set aside
- After a crash, a teacher who quits at the step is not offered that crash's report later (the trail still says it ended by itself).
- The record cannot be written (a full disk): Plantoir opens, and asks again next time.
- Two copies of Plantoir started together both ask.
- Going back to 1.x and forward again: the record is kept, so it is not asked again.
