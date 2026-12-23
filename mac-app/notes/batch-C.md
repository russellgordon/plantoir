# Batch C: Mac small faults (#533, #721, #722, #817)

**#533.** `SectionDetailVerbs.answerAtDeploy` writes the "asked about classes
dated after the next class" line once the hide's outcome is known, through one
function, `noteLaterClassesAnswer`. A hide that leaves an unticked class
visible is recorded as `N flagged, cancelled`, as on Windows. The in-app
assistant's route reads "the in-app assistant's deploy". The issue's second
point was already done (`deployWillBeRefused` is read before the question).

**#721.** `ObsidianOpening.open` and `openPage` answer an `ObsidianHandOver`
instead of a `Bool`, because since #995 "false" already meant "Obsidian would
have to close first". `.refused` becomes `OpenInObsidianPress.didNotOpen`, at
once or after the add-ons scan. The button is as quiet as before.
Two trail lines still say "opened" when the Mac refuses the link, because the
contract has no words for it: the press's own line, written before the open,
and `ObsidianClosingTrail.opened` after "Close Obsidian and Open".

**#722.** Nothing built. `discardBuildsForMissingWorkingFolders` has done this
since 2026-09-05, at every launch, for working folders under the home folder,
reading `working-folder.txt`. It leaves other places alone on purpose: a disk
that is not plugged in looks the same as a folder that is gone. Measured
2026-12-22: 13 builds folders on this Mac name a missing folder, all under
`/private/tmp`, about 13 MB in all, all left by tests and sessions.

**#817.** A process whose state is away from the real home
(`RealHome.isRedirected`: `--state-dir`, or the unit suite) treats Obsidian as
not installed and not running, and never opens, closes or reopens it. A run
that wants the real one adds `--reach-obsidian`. In such a run the Open in
Obsidian buttons are greyed.
