# #868 on Windows: one section is held, not the whole course

Branch `issue/868-section-holds-win` from `origin/issue/884-copilot-win` (81fe7db3d), with `origin/int/74-fifteenth-window` merged in. Written, not built: no compiler and no test has seen it. Pieces: 4c-1 (the date lock) waits for a measurement, below; **4c-2 (the hold and its rules) is here**; 4c-3 (who asks by section, and what is said) is left, with its steps.

Until 4c-3 every caller but the Coverage tab still asks for the whole course, which is the default. Line numbers in the steps are from before the merge: about 16 more in `SectionDetailView.xaml.cs`.

## 4c-2, the invariant
**A program's lease says, for each section it is working on, when it took that one, and that moment never moves while the section is held; another program gives way only for its own section, and for the whole course whenever the lease cannot be told.**

- `WorkLease.HeldFile`: when each section was taken, and when whole-course work began, are kept by section, not by holder. Line 3 is written once. A section held twice here has one entry, from the first; the claim of the second is that same moment (the mac's `WorkLeaseRegistry.buildClaim`).
- `Held.Claim` is what the file says. When the file could not be written (another program has it open), the claim is empty and every blocking lease counts as earlier (the mac answers nil); the writing is tried again as before, now for a first writing too.
- The first writing is put in place whole, written beside and moved as the mac's is, so it names its section from the instant it is there. Then the clock is read again and the text put in place a second time: the claim is always of a moment read with the file already there. With the earlier moment alone (the mac's way), of two programs taking one section, one that looked before the other's file was there and the other, holding an earlier moment, would both go. Between the two texts others read the earlier moment, and give way.
- A lease met shut is read again at once, up to 50 times (`LeaseFiles.MoreReads`), and never after a pause. Still shut, it holds the whole course while its owner lives.
- `Other.Holds`, `Names`, `MomentFor`; `ReadSections` gives each entry's moment and address (`SectionEntry`). `FirstInTheWay`, `InTheWay`, `HeldBy`, `IsHeld`, `WhatAnOutsideChangeMeets` take `section`, null (or 0) for the whole course.
- Contract, one commit: `workLeases.declining.sections.howToRunACase` and the README say Windows runs the 14 cases. Words only; nothing for the Mac to copy.

## For the clerk
- Build `Plantoir.Core`, the app, `Plantoir.Mcp`, the tests, and `Plantoir.UndoHarness` (in no solution).
- Classes: `WorkLeaseContractTests`, `SectionRowMarkTests`, `LeaseReleaseTests`, `LeaseWatcherTests`, `LeaseNoticeTests`, `LauncherLeaseTests`, `UndoLeaseTakingTests`, `UndoHoldCasesTests`, `DoorCourseHoldTests`, `DeployHeldElsewhereTests`, `CourseBeingCopiedTests`, `WholeCourseRestoreInTheBackgroundTests`, `MachineWorkTests`, `UndoWriterScanTests`, `ContractTests`, `SectionCoverageTests`, `SectionPageTabsTests`, `NamedGapLedgerTests`, `PreviewWhileDeployingTests`, `ReferenceGroupRowTests`.
- Must-fail rows: `vm-tools/guest/868-win-mustfail.json` (16). Row 41 of `811-win-mustfail.json` looks for a line that now also passes the section: `AnotherProgramIsBuilding(folder, courseCode, section) != …`.
- Two real programs, 300 times each: `Plantoir.UndoHarness leases <empty folder> 300`. Exit 0, with `two-sections` `both=300` and `one-section` `both=0`. `neither` above 0 in `one-section` is allowed (both gave way; a second press works). `two-sections` below 300 is a real finding: do not run it again until it passes. `one-section-added` is measured, not judged: give its three numbers.

## 4c-1, owed: the measurement
It decides whether 4c-1 is built at all: Windows has no lock round the date pass's last look and its rename (`scripts/build_site.py`, `_HoldingTheCourseDatingLock`), and if Windows loses no date without one, nothing is built. In a VM, natively, in PowerShell, from the repository's root, three times (`$runtime` is the fetched runtime's folder, the one holding `python`):

```
& "$runtime\python\python.exe" -B -X utf8 scripts\test_shared_writes_two_at_once.py --measure-dates
```

Each run prints one line, `DATES-LOST <n> of <m>`: 300 trials, in each of which two processes read one page and then both date it; m dates were said to be written, and n of those were not on the page. It needs no module but Python's own, and the file puts its own folder on the search path, so the runtime's `._pth` does not stop it. Every wait inside it ends after 60 seconds, so a fault ends the run with an error; give an error whole, it is not an answer.

- n above 0 in any run: dates are lost, and 4c-1 is built.
- `0 of <m>` three times with m at 300 or near it (at least one date is written in each trial): none is lost, 4c-1 is not built, and #868 says so.
- m far below 300: the dates were refused and little was measured. Not an answer.

The numbers are not to be set beside the mac's 266 to 281 of 300: that trial did not make both processes read the page before either wrote. The trial that stood here first stopped at its import, and would then have passed whatever was lost: it wrote the page with Windows line endings, so every date was declined. The unit test now also fails when few dates are written.

If any is lost, 4c-1 is: in `__enter__`, where `fcntl` cannot be imported, `msvcrt.locking(handle.fileno(), msvcrt.LK_LOCK, 1)` on the first byte of the same lock file, sought to 0 first; it raises `OSError` after about ten seconds, so ask again until it is given; a lock file that cannot be OPENED still goes ahead unlocked; closing the file gives it back. The class's skip goes on Windows, the class comment and doc 05 with it. **4c-1 comes before 4c-3**, which makes two sections building at once common.

## 4c-3, the steps
Invariant: a hold names a section only where the work touches that section's own folder and nothing of another's. The TAKES already name their section (#1089): only the asks and the words are left.

1. `SectionDetailView.xaml.cs`: `section: _sectionNumber` on each `WorkLease.InTheWay` (1605, 2063, 2116, 2913, 3299) and on the `IsHeld(…, Building)` of `ShowAnotherProgramsDeployAsAClosing` (2834). The two `CourseActivity.IsBuildingElsewhere` (867, 1510) take the section.
2. `AssistWorkspace.cs`: `section` on `InTheWay` (2717, 2831) and on `WhatAnOutsideChangeMeets` at 1676, 1988 and 2797 (a rebuild or a deploy). The write check (2683) and `OutsideChangeGate.cs` 66 stay on the whole course.
3. `ScheduledRun.cs` 333 and 338: `section: job.Section`.
4. `CourseActivity`: `IsBeingDeployedElsewhere` takes the section already; `SectionIsBeingDeployed` and `IsBuildingElsewhere` gain the section; `IsBeingDeployed` (course-wide items) stays. `SectionDetailView` 870 asks for its section. `ReviewWaitsAsItsMenuItemTests` 86 to 88 take the new rule.
5. `DeployHolds.Of` and `LeaseWatcher.HoldOn` gain `int? section`, passed to `FirstInTheWay`; `SectionDetailView` 874 and 3687 pass it. The hold also says whether a lease NAMES the section (`Other.Names`), for the help.
6. `UndoStepLease.IsHeld`: `if (!other.Holds((int?)lease.Section)) continue;` (the mac's `UndoLeaseCheck.isHeld`); its comment and that of `UndoHoldCasesTests` with it. `CourseActivity.Undo.cs` 51 takes its lease with `section: (int?)lease.Section` (it is a `long?`), null for a step of the whole course: the brief says that file does not change, but the mac's names the step's section (`WorkLeaseRegistry.reconcile`, `activeUndoMoves`) and the contract does not list Undo among what stays course-wide.
7. Words, all in the contract: `SectionButtons.DeployIsHeldElsewhere` gains `heldElsewhere.helpForASection`; `AssistWording` gains `sectionIsBeingBuiltElsewhere`; `DeclinedInTheWindow` takes the section and every lease held, and says: a copy, `CourseIsBeingCopied`; a publish lease that names the section, `SectionIsBeingDeployed`; the lease in the way names it, `sectionIsBeingBuiltElsewhere`; else the course. `DeclineTrailLine` takes the section and says "Section N of the course" when `other.Names(N)`. `DeclinedAfterTaking` and `ClaimTheBuild` return the `Other`, not its kind.
8. Contract: add "windows" to `previewWhileItsSectionDeploys.leaseCasesAppliesOn` (5 cases) and run them; `layers.button` says Windows asks for the whole course; line 6 of `file-formats.json` ends "what a lease DECLINES there is still the whole course until #868". Tell the Mac's suite: it reads the `AppliesOn` key.
9. Ledger: `Reason868Sections` and its rows go (`sectionIsBeingBuiltElsewhere`, `DeployHeldElsewhereCases`, `DeployHeldElsewhereHelp`); `DeployHeldElsewhereTests` gives its leases their sections.
10. Tests that read the source text or call with today's arguments: `DeployHeldElsewhereTests` 157 and 160 and `PreviewWhileDeployingTests` 176 look for the calls exactly as they are now; `CourseBeingCopiedTests` 42 to 54 call `DeclinedInTheWindow` and `DeclineTrailLine`.
11. Comments that say a hold is always of the whole course: `grep -rn "#868" windows-app --include=*.cs`, and "names the course" in `AssistWording.cs`, `AssistWorkspace.cs`, `ScriptRunner.cs`; `documentation/12-windows-app.md` (the sidebar, Preview and Deploy paragraphs), `03-launcher-scripts.md` 2764, `09-mac-app.md` 1094.
12. Window test in the VM: a second program holds Section 1; Section 2's Deploy is pressable by a real click, and Section 1's is grey with its own sentence.

Whole course, and stay so (`sections.whatStaysCourseWide`): `PlanShareRunner` (every section's plans), `CourseRestorer` and `CourseActivity.Undo` 123 (the folder is replaced), `DeployedFolderOffer`, `CopyAPageDialog`, `AssistWorkspace.LinksChecklist`, `CoursePageCopy`, `StartOfYear` (every section), `PlantoirTools` 380 (what is said of a course), `SidebarPane` 2983 and 3048 (Add Section, Rename), `MachineWork`, `AnotherProgramIsWorkingIn` (update and quit).

### The Coverage tab (#811), now in this tree
Done here, as the files came with `int/74-fifteenth-window`: `SectionDetailView.Coverage.cs` 208 and 209 ask for the page's own section (`CourseActivity.IsBeingDeployedElsewhere` takes one, by default none); `SectionCoverage.cs` 94, 132 and 149 (`AnotherProgramIsBuilding` takes the section); `SectionCoverageTests` 343 and 548.

Left for 4c-3, because they are its words:
- `SectionDetailView.Coverage.cs` 210 answers every build lease with "Available in a moment, ICS3U is being built" before 211 is reached, so 211's section sentence would never be said for a build. Decide it as Preview's own greyed help is decided (step 7).
- 211: `DeclinedInTheWindow` as step 7 leaves it.
- Until step 1, Make the Map is pressable while another program builds another section, and the press is refused by the preview's own look, which still asks for the whole course; the tab says the refusal's sentence.

Nothing in `SidebarPane.*`, `SectionVerbDialog.cs` or `CoverageTabView.cs`.

## What the brief says that the code no longer does
- The sixth line has been written and read since #1089, with a moment for each holder; `Take` had its `section`. What was missing: a section's moment when one of two holders lets go, the claim, the rule itself, and the reading's moments and addresses.
- The test to replace was already renamed `UntilAHoldIsNarrowedHere_…`.
- Callers the brief does not name: `DeployHolds`, `LeaseWatcher.HoldOn`, `CourseActivity.SectionIsBeingDeployed`, `UndoStepLease.IsHeld`, and the Coverage tab.
- The brief's "two real processes" is a run of the harness, not a unit test: a unit test's own child would be read as this program's launcher.

## Set aside
- One program already building one section starts another at the very instant a second program does: the file is swapped a moment after the clock is read, so both could go (`one-section-added` measures it).
- A virus scanner has the lease open as a section is added: for up to a second no other program sees that section.
- The computer's clock is set back between two takes: line 3 could be later than a section's entry.
- `deploy.ps1` in Terminal, and the mac, read the moment before their lease is there: against one of those, two takes of one section at one instant could still both go.
- The first writing is refused and the next try, at once, is not: the claim is then of a moment read before the file was there.
