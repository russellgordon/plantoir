# #1011 on Windows: the preview opens when the builder says the site has landed

**Invariant.** The preview opens on the builder's line, never on a timer, a look at a file or a guess; a run that never prints it still opens.

Written 2026-12-24 (started 05:14, hard stop 08:14) on `origin/issue/1011-a-landed-line` 411f8a531. **Written, not built:** nothing here has been compiled or run.

## What waited, and what it is now
| Before | Now |
|---|---|
| `SectionDetailView.WaitForPreviewServer` asked the address once a second from the launch line on, so the server's answer opened the preview while its files were still being checked | Nothing is asked until `PLANTOIR_SITE_LANDED:` arrives and wakes the wait. The loop is `PreviewWait.UntilTheSiteAnswersAsync` (Core), so the unit suite runs it |
| Gave up after 45 quiet seconds | Asks the address once first, always: an older launcher's preview opens there |
| `Task.Delay(1000)` between askings | A wait on the run, at most a second, only when the address did not answer after the line |

Left alone: the 45 seconds of quiet; the page last viewed (#504, #514) and its asking again; the marketing capture's waits in `SectionDetailView` (its `Task.Delay`s and the 45 seconds for a page to load); every other row of #1126 (`PreviewStopper`, `MainWindow`, `TaskProgressView`, `NewCourseCreator`): none waits for a build. Windows never read a built file for this. The Mac's ten minutes have no Windows counterpart and none was added: here the run is never bounded, only its quiet.

`preview.ps1` needed no change: it runs the builder unbuffered with nothing between it and the console. A test holds that.

## Decided
- **The line counts once its JSON object is whole, line end or not.** The Mac's note says not to read half a line. Documentation 12 records that ConPTY can hold a line's end back until the next drawing, and this is the last line before a quiet server, so waiting for the end could open every preview 45 seconds late. Every contract case holds, "not finished yet" included.
- A line that names another section or course than the run's own arguments is not this run's. The Mac reads the marker only.
- `startup.log` gets one line per preview: "preview: the site answered N ms after its landed line", or that the line never came. No trail line and no new words for a teacher.

## The clerk's list
- Build `windows-app/Plantoir.sln` (app x64 Debug): 0 errors.
- Unit classes: `PreviewLandedLineTests` (18), `PreviewLandedLineStandInTests` (4, real PowerShell under the real pseudo console), `PreviewWaitWakesOnTheRunTests`, `PreviewAppearanceTests`, `PreviewStartRecordTests`, `PreviewNavigationSourceTests`, `ServedPreviewEndTests`, `ScriptRunnerLastLineTests`, `ScriptRunnerCursorJumpTests`, `LaunchProblemWordingTests`, `PythonToolchainTests` (runs `scripts/test_site_landed.py`, never run on Windows).
- `TheLineIsReadWhenItIsTheLastThingAQuietLauncherSays` is the one to watch: red with "it opened on the quiet bound" means ConPTY held back more than the line's end. Report it, do not retry it.
- Window classes: `PreviewStartPageUiTests`, `WizardToPreviewUiTests`.
- To measure: seconds from the line to the page shown. In `startup.log`, "ms after its landed line" is the line to the answer; for the page itself, from that entry's time to the page seen in the window. Three previews. "never said its site had landed" with this branch's launcher is a fault.
- Rows: `vm-tools/guest/1011-win-mustfail.json` (13).

## Set aside
- A site whose checks after "Started a Quartz server" say nothing for 45 seconds is asked for before its line, as the contract's `askWithoutTheLine` says; it may open before the checks end.
- An older launcher's site that takes longer than two seconds to answer its one asking is given up on.
