# #899 u7-12b: nothing starts in this copy in a section an Undo is moving (Mac)

Started 02:42 on 2026-12-16; hard stop 04:02 (brief: 80 minutes). Branch `issue/899-u7-12b-nothing-starts-while-undoing` from u7-10b's head (72f146ffc), worktree `wt-899-u7-18`.

## HIG (read live, Menus)

"Show people when a menu item is unavailable. An unavailable menu item often appears dimmed and doesn't respond to interactions." Every item this piece holds is dimmed (`.disabled`), read from the observable `CourseActivity.store`, so it redraws as the move begins and ends. No invisible control, no new sentence.

## The question

`CourseActivity.sectionIsBeingUndone(folderPath:courseCode:section:)` (nil asks any part of the course; a course-wide move meets every section) and `courseIsBeingUndone`. `WorkspaceModel.isBeingUndone(_:section:)` asks it for the window's folder. No ruled sentence says an Undo is under way, so nothing that asks it says why: an item greys with no line, as Preview and Deploy already do while `isBusy` (their `greyedReason` is nil then). Where a way in cannot be greyed (the assistant's call, a menu drawn a moment before the move began), `CourseActivity.untilNoUndoMoveMeets` waits for the move to end (a continuation woken by `endUndoMove`, asked again after each), never a refusal with words: the move lasts a moment.

## Callers beside `courseIsBeingRestored` and `longChangeIsUnderWay`, and what each does now

- `SectionDetailView.previewButtonIsEnabled`, `deployButtonIsEnabled` (and so Section > Preview and Deploy, #457): greyed while this section is undone (section-precise; a sibling stays free).
- `SectionDetailView.startPreview`: returns, silently, as for a rename (the button is greyed).
- `SectionDetailView.deployAndWait` (button, Section > Deploy, the in-app assistant): waits, then goes on.
- `SectionDetailVerbs.verbMayRunNow`: false while the section is undone (silent, its existing form).
- `SectionDetailVerbs.deployWillBeRefused`: unchanged. It mirrors `deployAndWait`'s refusals, and an Undo is waited for, not refused, so the question is still asked.
- `AssistSiteWork.rebuildPreview`, `deploy` (assistant, MCP, scheduled deploy in this process): wait, then go on.
- `WorkspaceModel.backUp` (Back Up Now): waits for an Undo of any part of the course, then looks again for a copy under way.
- `WorkspaceModel.restoreOfABackupWaits`, `restoreFromArchivedWaits`: true while the course is undone (Restore... greyed).
- `WorkspaceModel.longChangeIsUnderWay`: unchanged (course-wide; the section views ask the section question beside it).
- `SidebarView` course row menu: Keep a Copy, Rename, Add Section, Back Up Now, Remove Course greyed while any part of the course is undone (read in the row's render, handed in as `undoing`).
- `SidebarView.menuCommands`: `structuralHold`, `busy` and `folderRenameUnderWay` also true while undoing (Course menu: Rename, Add Section, Keep a Copy, Get Ready, its Undo, Links, Copy a Page).
- `CourseActivity.busyDescription`, `courseIsBusy`, `structuralHoldReason`: unchanged. Each answer is a sentence (`busyDescription`'s says a preview or a deploy; `structuralRefusal`'s `whenBusy` too), and none is true of an Undo; the items they grey are greyed by the flags above instead. Their click-time refusals (`WorkspaceModel.structuralRefusal`, `UnitWordRenameSheet`, `ReferenceReplacer.courseIsBusy`, `ScheduledDeployCleanup`) do not ask: see Parked.
- `CopyPageSheet.whyTheDestinationWaits`, `whyTheSourceWaits`: unchanged (sentences); Copy a Page is greyed through `folderRenameUnderWay`.
- `Course.isBeingRestored` (Course Settings' Save), `AssistSectionRestore.waitsForAWholeCourseRestore`, `FolderRenameRun.swapBegins`: unchanged; see Parked.

## B LOW 1, B LOW 2, A LOW

- `UndoHoldsInThisCopy.now` counts each `CourseActivity.activeCopies` record course-wide: a course being zipped holds every Undo of it.
- `UndoLeaseTaking.afterTheJudging`: a test seam between `judge` and `beginUndoMove`. Row `a lease taken between the judging and the take is refused as another change, and let go` takes the lease there, so u7-12's must-fail row 3 is now aimed at a line a test runs.
- `UndoLaunchRecovery.startAtLaunch` builds `RecentWorkingFolders.shared` first, so `listForUndo` is full before recovery looks.

## For documentation 12

Contract: `undo.holdCases` gains two rows (18): `a section step while this copy backs up its course is not available` (thisCopy `what: backup`) and the judging row above (`heldAfterTheJudging`); `holdCasesHow` says both. Windows' copy: a copy of a course into a backup holds the whole course for its Undos; an Undo moving a section holds this copy's own deploy, preview, assistant site work and backup of it until the move ends. Held on Windows by exact name in `NamedGapLedger.UndoHoldCases` under `Reason899U7_12` (checked by script: 18 of 18).

## Runs

- Tests first (6fe916838), RED in a real build: `UndoNothingStartsWhileUndoingTests` 7 of 7 failing (11 failures: the question false, the copy not held, nothing waits, scans find no wiring, `startAtLaunch` touches no list), `UndoHoldsTheLeaseTests` 2 failing (the backup row available; the judging row ended undone).
- Head: own and related 8 classes, 90 tests, 0 failures; source-scanning classes that read a changed file, 51 classes, 678 tests, 0 failures (23 skipped). 55 distinct classes in all. `python3 scripts/test_make_undo_traces.py`: OK.
- Windows: not run; `UndoHoldCasesTests` and `NamedGapLedgerTests` owed.

## Must-fail lines

`windows-app/notes/899-u7-12b-mustfail.json`, 6 rows, each `find` exactly once (checked by script). Not run by the writer.

## Parked

- A click-time refusal for structural work during an Undo (Rename Course, Add Section, Remove, the unit-word rename, Course Settings' Save, Restore Section N...): the items are greyed while the move runs, but their click-time checks answer with sentences that name a preview or a deploy, so they do not ask; reached only by a click landing in the moment between the move beginning and the menu redrawing. Recommended: wait, as Deploy and Back Up Now do, with no words; needs no sentence, so the director may rule it in without Russell.

## Set aside

- A menu opened before an Undo begins and clicked in the same instant on a structural item: reached by a second window's menu; the change starts beside the move (the case parked above).

## Self-check

One invariant; tests first seen red; own classes only; 6 rows, finds unique, not run; house style grep empty, MARK sections kept; no new teacher's sentence; every new row held on Windows by name.

## Review fixes (2026-12-16)

- The headless deploy waited for the Undo and then for the folder's tools, so an Undo could begin before the deploy claimed the section. The tools are waited for first now; nothing is awaited between the Undo wait and `beginPublish`.
- Course Settings' Save (its buttons, Command-S, the Planning tab's) was NOT greyed while an Undo moved the course, though the Parked section above says the items are. It is now (`Course.isBeingUndone`), with no reason line. So is Back Up Now on a reference course's row.
- For Windows: the same order in the headless deploy, and the same two greys.
