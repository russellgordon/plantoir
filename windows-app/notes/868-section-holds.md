# #868 on Windows: one section is held, not the whole course

Branch `issue/868-section-holds-win` from `origin/issue/884-copilot-win` (81fe7db3d). Written, not built: no compiler and no test has seen it. Pieces: 4c-1 (the date lock) waits for a measurement, below; **4c-2 (the hold and its rules) is here**; 4c-3 (who asks by section, and what is said) is left, with its steps.

Until 4c-3 nothing a teacher sees changes: every caller still asks for the whole course, which is the default.

## 4c-2, the invariant
**A program's lease says, for each section it is working on, when it took that one, and that moment never moves while the section is held; another program gives way only for its own section, and for the whole course whenever the lease cannot be told.**

- `WorkLease.HeldFile`: when each section was taken, and when whole-course work began, are kept by section, not by holder. Line 3 is written once. A section held twice here has one entry, from the first; the claim of the second is that same moment (the mac's `WorkLeaseRegistry.buildClaim`).
- `Held.Claim` is what the file says. When the file could not be written (another program has it open), the claim is empty and every blocking lease counts as earlier (the mac answers nil); the writing is tried again as before, now for a first writing too.
- The first writing opens the file shut to readers, then reads the clock. A lease that is there and cannot be read holds the whole course while its owner lives. Before, both were read as no lease, so of two programs taking one section in the same instant both could go.
- `Other.Holds`, `Names`, `MomentFor`; `ReadSections` gives each entry's moment and address (`SectionEntry`). `FirstInTheWay`, `InTheWay`, `HeldBy`, `IsHeld`, `WhatAnOutsideChangeMeets` take `section`, null (or 0) for the whole course.
- Contract, one commit: `workLeases.declining.sections.howToRunACase` and the README say Windows runs the 14 cases. Words only; nothing for the Mac to copy.

## For the clerk
- Build `Plantoir.Core`, the app, `Plantoir.Mcp`, the tests, and `Plantoir.UndoHarness` (in no solution).
- Classes: `WorkLeaseContractTests`, `SectionRowMarkTests`, `LeaseReleaseTests`, `LeaseWatcherTests`, `LeaseNoticeTests`, `LauncherLeaseTests`, `UndoLeaseTakingTests`, `UndoHoldCasesTests`, `DoorCourseHoldTests`, `DeployHeldElsewhereTests`, `CourseBeingCopiedTests`, `WholeCourseRestoreInTheBackgroundTests`, `MachineWorkTests`, `UndoWriterScanTests`, `ContractTests`.
- Must-fail rows: `vm-tools/guest/868-win-mustfail.json` (11).
- Two real programs, 300 times each: `Plantoir.UndoHarness leases <empty folder> 300`. Exit 0, with `two-sections` `both=300` and `one-section` `both=0`. `neither` above 0 in `one-section` is allowed (both gave way; a second press works). `one-section-added` is measured, not judged: give its three numbers.

## 4c-1, owed: the measurement
It decides whether 4c-1 is built at all: Windows has no lock round the date pass's last look and its rename (`scripts/build_site.py`, `_HoldingTheCourseDatingLock`), and if Windows loses no date without one, nothing is built. The Mac lost 266 to 281 of 300. In a VM, natively, with the runtime's own Python, from the repository's `scripts` folder, three times:

```
python -B -c "import unittest, test_shared_writes_two_at_once as t; c = t.TwoSectionsDatingOnePageLoseNothing; c.__unittest_skip__ = False; unittest.TextTestRunner(verbosity=2).run(c('test_a_date_said_to_be_written_is_on_the_page'))"
```

Give each run's last lines. A failure reads `in 300 trials N dates were said to be written and were not there`: N is the answer. `OK` three times means none is lost: stop, 4c-1 is not built, and #868 says so. An error that is not that sentence (a `PermissionError` in the trial's own reset of the page) is not an answer: give it whole.

If any is lost, 4c-1 is: in `__enter__`, where `fcntl` cannot be imported, `msvcrt.locking(handle.fileno(), msvcrt.LK_LOCK, 1)` on the first byte of the same lock file, sought to 0 first; it raises `OSError` after about ten seconds, so ask again until it is given; a lock file that cannot be OPENED still goes ahead unlocked; closing the file gives it back. The class's skip goes on Windows, the class comment and doc 05 with it. **4c-1 comes before 4c-3**, which makes two sections building at once common.

## 4c-3, the steps
Invariant: a hold names a section only where the work touches that section's own folder and nothing of another's. The TAKES already name their section (#1089): only the asks and the words are left.

1. `SectionDetailView.xaml.cs`: `section: _sectionNumber` on each `WorkLease.InTheWay` (1605, 2063, 2116, 2913, 3299) and on the `IsHeld(…, Building)` of `ShowAnotherProgramsDeployAsAClosing` (2834). The two `CourseActivity.IsBuildingElsewhere` (867, 1510) take the section.
2. `AssistWorkspace.cs`: `section` on `InTheWay` (2717, 2831) and on `WhatAnOutsideChangeMeets` at 1676, 1988 and 2797 (a rebuild or a deploy). The write check (2683) and `OutsideChangeGate.cs` 66 stay on the whole course.
3. `ScheduledRun.cs` 333 and 338: `section: job.Section`.
4. `CourseActivity`: `IsBeingDeployedElsewhere`, `SectionIsBeingDeployed` and `IsBuildingElsewhere` gain the section; `IsBeingDeployed` (course-wide items) stays. `SectionDetailView` 870 asks for its section. `ReviewWaitsAsItsMenuItemTests` 86 to 88 take the new rule.
5. `DeployHolds.Of` and `LeaseWatcher.HoldOn` gain `int? section`, passed to `FirstInTheWay`; `SectionDetailView` 874 and 3687 pass it. The hold also says whether a lease NAMES the section (`Other.Names`), for the help.
6. `UndoStepLease.IsHeld`: `if (!other.Holds((int?)lease.Section)) continue;` (the mac's `UndoLeaseCheck.isHeld`); its comment and that of `UndoHoldCasesTests` with it. `CourseActivity.Undo.cs` 51 takes its lease with `section: (int?)lease.Section` (it is a `long?`), null for a step of the whole course: the brief says that file does not change, but the mac's names the step's section (`WorkLeaseRegistry.reconcile`, `activeUndoMoves`) and the contract does not list Undo among what stays course-wide.
7. Words, all in the contract: `SectionButtons.DeployIsHeldElsewhere` gains `heldElsewhere.helpForASection`; `AssistWording` gains `sectionIsBeingBuiltElsewhere`; `DeclinedInTheWindow` takes the section and every lease held, and says: a copy, `CourseIsBeingCopied`; a publish lease that names the section, `SectionIsBeingDeployed`; the lease in the way names it, `sectionIsBeingBuiltElsewhere`; else the course. `DeclineTrailLine` takes the section and says "Section N of the course" when `other.Names(N)`. `DeclinedAfterTaking` and `ClaimTheBuild` return the `Other`, not its kind.
8. Contract: add "windows" to `previewWhileItsSectionDeploys.leaseCasesAppliesOn` (5 cases) and run them; `layers.button` says Windows asks for the whole course; line 6 of `file-formats.json` ends "what a lease DECLINES there is still the whole course until #868". Tell the Mac's suite: it reads the `AppliesOn` key.
9. Ledger: `Reason868Sections` and its rows go (`sectionIsBeingBuiltElsewhere`, `DeployHeldElsewhereCases`, `DeployHeldElsewhereHelp`); `DeployHeldElsewhereTests` gives its leases their sections.
10. Comments that say a hold is always of the whole course: `grep -rn "#868" windows-app --include=*.cs`, and "names the course" in `AssistWording.cs`, `AssistWorkspace.cs`, `ScriptRunner.cs`; `documentation/12-windows-app.md` (the sidebar, Preview and Deploy paragraphs), `03-launcher-scripts.md` 2764, `09-mac-app.md` 1094.
11. Window test in the VM: a second program holds Section 1; Section 2's Deploy is pressable by a real click, and Section 1's is grey with its own sentence.

Whole course, and stay so (`sections.whatStaysCourseWide`): `PlanShareRunner` (every section's plans), `CourseRestorer` and `CourseActivity.Undo` 123 (the folder is replaced), `DeployedFolderOffer`, `CopyAPageDialog`, `AssistWorkspace.LinksChecklist`, `CoursePageCopy`, `StartOfYear` (every section), `PlantoirTools` 380 (what is said of a course), `SidebarPane` 2983 and 3048 (Add Section, Rename), `MachineWork`, `AnotherProgramIsWorkingIn` (update and quit).

### Exact edits owed in files others hold
On `origin/issue/811-coverage-win`, once it and 4c-3 are in one tree:
- `Plantoir/Views/SectionDetailView.Coverage.cs` 208: `if (why is null && WorkLease.InTheWay(WorkLease.Asker.ABuild, folder, _course.Code, claim: null, section: _sectionNumber) is { } other)`
- the same, 209: `why = CourseActivity.IsBeingDeployedElsewhere(folder, _course.Code, _sectionNumber) ? CourseActivity.AvailableOnceDeployCompleted`
- the same, 211: `DeclinedInTheWindow` as step 7 leaves it.
- `Plantoir.Core/Models/SectionCoverage.cs` 132 and 149 (not held): `AnotherProgramIsBuilding` gains and is given the section.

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
