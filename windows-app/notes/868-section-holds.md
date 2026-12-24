# #868 on Windows: one section is held, not the whole course

Branch `issue/868-section-holds-win` from `origin/issue/884-copilot-win` (81fe7db3d), with `origin/int/74-fifteenth-window` merged in twice. **4c-2** (the hold and its rules) was built and its classes run in a VM at 2374c9c6c. **4c-1** (the date lock) and **4c-3** (who asks by section, and what is said) are here, written and not built. Nothing is left to write.

## 4c-1 and 4c-3, the invariant
**When two programs work on two sections of one course at the same moment, both go ahead, and what either writes into a file the two share is still there after the other has written.**

Two halves, and the second is what makes the first safe:

- *Both go ahead* (4c-3): each look at the leases for one section's work names that section. A look that names none, and a lease that names none, is about the whole course.
- *Nothing is lost* (4c-1): the course's files a build or a deploy changes are its pages (a date, the front page's title, the excluded-folder note), `course_config.json` and `courses/.gitignore`. The date pass's last look at a page and its rename are one step under the course's lock, on Windows too: `scripts/build_site.py`, `_HoldingTheCourseDatingLock` (`LockFileEx`, which waits for the other build as `flock` does). The second build sees the first's date, does not write, and dates the page at its next build. `course_config.json` was NOT safe, as this note once said: its own temporary file and retry (#835, #874) stop a half-written file, not a lost write. It, the excluded-folder note and `.gitignore` were put right after the review: "Every shared file" below. This is the guard for a build that writes the course itself (an outside assistant's deploy, a build in Terminal); a build that hands over a report is guarded by the C# step's compare and rename, which does not take the lock, so a few microseconds remain between its last look and its rename.

The loss measured at 2374c9c6c (59 of 359, 66 of 366, 48 of 348) was 4c-1's to close, not 4c-3's: 4c-3 alone would have made it common.

## Every shared file a section's work changes (review of 5e40fc8dd, M1 and M2)
Every `write_text`, `write_bytes`, `open` to write, `json.dump`, rename and copy in `scripts/` was read. Red is before the fix, green after, two processes at a time on this Mac (`test_shared_writes_two_at_once.py`, now 19 tests; five runs green, and one with 5,000, 500 and 5,000 trials).

| File | Verdict |
|---|---|
| A folder's `index.md`, the excluded-folder note put in or taken out (M1) | **Fixed.** 98, 88, 95 of 1,000 pages lost the teacher's words; now 0. A date written in between: 50 of 50 lost; now 0 |
| `course_config.json` and its backup, `_preflight` (M2) | **Fixed.** 79, 88, 94 (and 97 to 100) of 100 lost a folder; now 0 |
| `courses/.gitignore`, `deploy.py` (L2) | **Fixed.** 229, 173, 174 of 2,000 lost a teacher's line; now 0 |
| A shared page's date; the front page's title | Safe: compared and renamed under the lock |
| `.internal/profile.json`, `deploy.py` (L2) | Safe: one whole value, typed once, never read to be changed |
| The old tokens file, `deploy.ps1` 536 and `deploy.sh` (L2) | Safe: only ever takes out the same entry, so two write the same file; one half read is left alone |
| Links checklist, published pages, Netlify and Cloudflare markers | Safe: one file per section |
| The section's record, stamps, build id, Coverage tab, built site, everything under `quartz/` | Safe: in the section's own output folder |
| Figure, Swift, GeoGebra and PhET stores, the toolchain's id | Safe: whole files, a temporary per writer, same content for a name |
| The preview's claim on an address | Safe: its own lock (Mac); not used on Windows |
| `merged_output` moved to `.merged_output` | Safe: one rename; the second fails and goes on |
| `share_plan.py`, `setup_course.py` | Not a section's work: the whole course |

- Two functions take the lock, `_replace_the_page_safely` and `_preflight`, and neither can reach it again from inside: read, and pinned by `test_nothing_that_holds_the_lock_calls_something_that_takes_it`.
- L1: the wait now ends after 60 seconds, once in a build and not for each page (N1 of the confirmation), and the build then goes on unlocked, as when the lock's file cannot be opened. No words. Neither system's wait takes a limit, so it is made on a thread of its own; nothing is polled.
- The note now leaves a page with a second name alone, as the date pass does; until now it wrote to both names. A locked page is left alone, as before.
- L3: said above. L4: documentation 12 already says the `UntilTheSixthLineIsReadHere_` test was replaced, and by which. L5: `ScheduledRun.cs` still says "of the course" on the trail when it stands down; it is C# and only in a problem report, so it was left.
- For the Mac: all three fixes are shared Python, so they are its fixes too. It owes the scripts suite in the image, and `verify-deploy.sh`, since `deploy.py` changed.

## 4c-2, the invariant
**A program's lease says, for each section it is working on, when it took that one, and that moment never moves while the section is held; another program gives way only for its own section, and for the whole course whenever the lease cannot be told.**

- `WorkLease.HeldFile`: when each section was taken, and when whole-course work began, are kept by section, not by holder. Line 3 is written once. A section held twice here has one entry, from the first; the claim of the second is that same moment (the mac's `WorkLeaseRegistry.buildClaim`).
- `Held.Claim` is what the file says. When the file could not be written (another program has it open), the claim is empty and every blocking lease counts as earlier (the mac answers nil); the writing is tried again as before, now for a first writing too.
- The first writing is put in place whole, written beside and moved as the mac's is, so it names its section from the instant it is there. Then the clock is read again and the text put in place a second time: the claim is always of a moment read with the file already there. With the earlier moment alone (the mac's way), of two programs taking one section, one that looked before the other's file was there and the other, holding an earlier moment, would both go. Between the two texts others read the earlier moment, and give way.
- A lease met shut is read again at once, up to 50 times (`LeaseFiles.MoreReads`), and never after a pause. Still shut, it holds the whole course while its owner lives.
- `Other.Holds`, `Names`, `MomentFor`; `ReadSections` gives each entry's moment and address (`SectionEntry`). `FirstInTheWay`, `InTheWay`, `HeldBy`, `IsHeld`, `WhatAnOutsideChangeMeets` take `section`, null (or 0) for the whole course.
- Contract, one commit: `workLeases.declining.sections.howToRunACase` and the README say Windows runs the 14 cases. Words only; nothing for the Mac to copy.

## For the clerk
- Build `Plantoir.Core`, the app, `Plantoir.Mcp`, the tests, `Plantoir.UiTests`, and `Plantoir.UndoHarness` (in no solution).
- Classes new or changed in 4c-1 and 4c-3: `PreviewWhileDeployingTests`, `DeployHeldElsewhereTests`, `LauncherLeaseTests`, `CourseBeingCopiedTests`, `ReviewWaitsAsItsMenuItemTests`, `UndoHoldCasesTests`, `ScheduledRunTests`, `AssistTests`, `ContractTests`, `NamedGapLedgerTests`, and `PythonToolchainTests` for every `scripts/test_*.py`, `test_shared_writes_two_at_once.py` among them (19 tests, none skipped).
- After the merge of `int/74-fifteenth-window`: `SharedStateScanTests`, `HeldFilesEverywhereTests`, `UndoWriterScanTests`.
- Then, for what reads the same code: `WorkLeaseContractTests`, `LeaseWatcherTests`, `LeaseReleaseTests`, `LeaseNoticeTests`, `UndoLeaseTakingTests`, `DoorCourseHoldTests`, `SectionRowMarkTests`, `SectionCoverageTests`, `SectionPageTabsTests`, `ReferenceGroupRowTests`, `FolderRenameRefusalTests`, `FolderRenameButtonsTests`, `CopyGreysPreviewAndDeployTests`, `CourseRestoreGreysTests`, `UndoNothingStartsWhileUndoingTests`, `DeployFolderTests`, `DeployAccountWordingContractTests`, `OutsideAssistantWhilePreviewingTests`, `WholeCourseRestoreInTheBackgroundTests`, `MachineWorkTests`.
- `UndoWriterScanTests` was red at 2374c9c6c for four restore files (24, 10, 4 and 12 writing calls where the list allows 21, 8, 1 and 9). None is a file of #868 and the list is the same in `int/74`: not this branch's.
- Must-fail rows: `vm-tools/guest/868-win-mustfail.json` (33; 17 to 33 are new). 17 and 28 to 33 are Python and each was seen red on this Mac. Rows 41 of `811-win-mustfail.json` and 2 and 3 of `828-win-mustfail.json` have their finds brought up to date.
- **The dates**, natively in PowerShell from the repository's root, three times (`$runtime` holds `python`):

  ```
  & "$runtime\python\python.exe" -B -X utf8 scripts\test_shared_writes_two_at_once.py --measure-dates
  ```

  Each run must print **`DATES-LOST 0 of 300`**. The first number must be 0. The second is 300 because one of the two dates each page and the other sees it and declines: far below 300 means writes were refused (not an answer), above 300 means both wrote one page in a trial (the lock did not hold). An error is given whole.
- **Two real programs**, 300 times each: `Plantoir.UndoHarness leases <empty folder> 300`. Exit 0, `two-sections` `both=300`, `one-section` `both=0`: as at 2374c9c6c, since 4c-1 and 4c-3 change neither.
  - `neither=57` in `one-section`: of 300 takes of ONE section by two programs on the same tick of the clock, 57 times each saw the other's lease as the earlier and both gave way. Nothing is built, nothing is lost, and a second press works. It should stay as it is: a new lease shows its earlier moment until its second text is in place, and that is what keeps `both` at 0. Two people's presses do not land on one tick.
  - `one-section-added` is measured, not judged (`both=0`, `neither=2` then).
- **In a VM's window**: `OutsideDeployGreysUiTests`, all of it. `ADeployOfOneSectionLeavesTheOtherSectionsDeployPressable` is step 12: another program holds Section 1; Section 1's Deploy is grey with its own sentence, and a real click on Section 2's begins its deploy.

## 4c-3, what was done
1. `SectionDetailView`: every look names `_sectionNumber` (Preview, Deploy, the repair's preview, the offer of today's class, a preview closed by another program's deploy, the greyed buttons).
2. `AssistWorkspace`: a rebuild and a deploy ask for their section; a page write and `OutsideChangeGate` for the course.
3. `ScheduledRun`: a deploy set for later waits for work on its own section, or on the whole course.
4. `CourseActivity`: `SectionIsBeingDeployed` and `IsBuildingElsewhere` take the section; `IsBeingDeployed` is the course's.
5. `DeployHolds.Of` and `LeaseWatcher.HoldOn` take the section. New `DeployHold.AnotherProgramOnThisSection`: every lease of another program in the way names the section. With one that names none among them, the course is said.
6. Undo: `UndoLeaseCheck.IsHeld` looks at what a lease holds, and an Undo's own lease names its step's section.
7. Words, all in the contract: `helpForASection`, `sectionIsBeingBuiltElsewhere`, and the trail's "Section N of the course". A preview's refusal is `WorkLease.PreviewDeclinedInTheWindow`, the mac's `previewDeclinedSentence`.
8. Contract: `leaseCases` runs on Windows; the sentences that said Windows names no section are gone. For the mac's suite: `leaseCasesAppliesOn` now lists both (nothing on the mac reads it).
9. The ledger holds nothing against #868.
10. The tests that read the source text.
11. The comments, and documentation 03, 05, 09 and 12.
12. The window test is written: `OutsideDeployGreysUiTests`.

**Where the steps were not followed.** Step 7 had `DeclinedInTheWindow` say the section's sentences for a Deploy too. On the mac a refused Deploy, and an assistant, are told of the course (`builtElsewhere`, `courseIsBusy`), and `sectionIsBeingDeployed` ends "Preview it once the deploy has finished", which is wrong for a Deploy. So `DeclinedInTheWindow`, `DeclinedForTheAssistant` and `HeldBackForAnOutsideAssistant` are unchanged, and `ClaimTheBuild` still returns the kind.

Whole course, and stay so (`sections.whatStaysCourseWide`): `PlanShareRunner` (every section's plans), `CourseRestorer` and `CourseActivity.Undo` 123 (the folder is replaced), `DeployedFolderOffer`, `CopyAPageDialog`, `AssistWorkspace.LinksChecklist`, `CoursePageCopy`, `StartOfYear` (every section), `PlantoirTools` 380 (what is said of a course), `SidebarPane` 2983 and 3048 (Add Section, Rename), `MachineWork`, `AnotherProgramIsWorkingIn` (update and quit).

### The Coverage tab (#811), now in this tree
Done here, as the files came with `int/74-fifteenth-window`: `SectionDetailView.Coverage.cs` 208 and 209 ask for the page's own section (`CourseActivity.IsBeingDeployedElsewhere` takes one, by default none); `SectionCoverage.cs` 94, 132 and 149 (`AnotherProgramIsBuilding` takes the section); `SectionCoverageTests` 343 and 548.

And with 4c-3: another program's build keeps "Available in a moment, ICS3U is being built", which is what Preview's own greyed help says for it; another program's preview of the section says the preview's refusal.

Nothing in `SidebarPane.*`, `SectionVerbDialog.cs` or `CoverageTabView.cs`.

## What the brief says that the code no longer does
- The sixth line has been written and read since #1089, with a moment for each holder; `Take` had its `section`. What was missing: a section's moment when one of two holders lets go, the claim, the rule itself, and the reading's moments and addresses.
- The test to replace was already renamed `UntilAHoldIsNarrowedHere_…`.
- 4c-1 was written with `LockFileEx`, not `msvcrt.locking`: that one looks once a second and gives up after ten, so two builds that met would wait a second for a page.
- Callers the brief does not name: `DeployHolds`, `LeaseWatcher.HoldOn`, `CourseActivity.SectionIsBeingDeployed`, `UndoStepLease.IsHeld`, and the Coverage tab.
- The brief's "two real processes" is a run of the harness, not a unit test: a unit test's own child would be read as this program's launcher.

## Set aside
- The other build is frozen while it holds the course's lock for over a minute, or a cloud drive takes that long to fetch the page: this build goes on unlocked, and one of the two writes could be lost.
- `setup_course.py` typed in Terminal for a course a section of which is being built: it writes `course_config.json` whole and takes no lock.
- One program already building one section starts another at the very instant a second program does: the file is swapped a moment after the clock is read, so both could go (`one-section-added` measures it).
- A virus scanner has the lease open as a section is added: for up to a second no other program sees that section.
- The computer's clock is set back between two takes: line 3 could be later than a section's entry.
- `deploy.ps1` in Terminal, and the mac, read the moment before their lease is there: against one of those, two takes of one section at one instant could still both go.
- The first writing is refused and the next try, at once, is not: the claim is then of a moment read before the file was there.
- The page is dated by two builds in one trial and the second declines: its page keeps the old date on that section's site until its next build, as on the mac.
