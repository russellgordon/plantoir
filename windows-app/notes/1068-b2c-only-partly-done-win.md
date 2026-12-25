# #1068, B2c, the Windows half: a change that stopped part way

Written, not built. No Windows machine was used: nothing here has been compiled or run.

**Invariant:** on a PC, a change that stopped part way says the section is only partly done, keeps what was asked for, and its three buttons finish it, put everything back, or leave it for now, exactly as the Mac does.

## Premise check

- The door already left a refused step whose put-back failed in flight, its contents on the list. Get Ready alone had its own outcome, which offered Restore Course from the backup; a unit said "Only part of ...", naming a hidden file.
- The contract's words, rows and cases were in the tree. `windowsUntilItsHalf` (two of them) held the old ones for Windows alone.
- Windows' plans and writes run in `plantoir-mcp`, another process than the window: the Mac's in-memory mark had to cross it (`_meta`, both ways).
- The Mac's MEDIUM (a later change taken back by a try, Put Everything Back or a relaunch) is not repeated: `UndoLaterChange` runs in the lock that writes the later step, before each recovery and before each button.

## What was built

| Contract | Here |
|---|---|
| `wording`, `saidFor`, `rows`, `pageListCases`, `asSentences` | `ChangeLeftPartWay` |
| `buttons` | `ChangesLeftPartWay`, `UndoLeftPartWay.Settle`, `UndoRecovery.MakeTheRest` |
| `banner` | `SectionDetailView.LeftPartWay.cs`, first in the notices of `SectionDetailView.xaml` |
| `aLaterChange`, `stepKeys.foundRight` | `UndoLaterChange`, `PublishPlan.PagesFoundRight`, `AssistWorkspace.WrittenAfterAll`, `KeepWhatIsRightAlready` |
| `mayPutBackSilently` | `UndoLeftPartWay.HoldsNothingElse`; `SavePatience.Make` for every change that tries again, `UndoActionStep.LeftPartWay` once for an outside assistant |
| `startOfYear.leftPartWayCases` | `StartOfYearDialog`; the section menu's dialog is `SectionVerbDialog` |

**Buttons.** Finish, Put Everything Back, Not Now, as the existing dialogs. Read live on 2026-12-24, learn.microsoft.com, Windows apps, "Dialog controls": General guidelines, "The \"do it\" action button(s) should appear as the leftmost buttons. The safe, nondestructive action should appear as the rightmost button."; The three dialog buttons, "CloseButton ... Appears as the rightmost button", and Escape presses it. The banner has Finish first too.

**Contract clean-up.** Both `windowsUntilItsHalf` objects and all they named are gone, and `changeOnlyPartlyMade` is in `messages`. Two Mac test classes read them and were changed with it: `StartOfYearTests` (one test removed, one helper shortened) and `AlertLookTests.rows()`. Not run either. `help/controls.json` names the Windows file for the three buttons.

## Left for 223-G

Ruling 223's entries 6 and 8 are NOT built: 223-E's contract commit is not in the tree. Nor are 7 and 9. A change with no title drawn (pages ticked or named, Duplicate, Make Room, Re-date, Add Class) keeps the sentence it had.

Two places 223-G must not miss, since a copy that is still there is still named in them:

- the links checklist has a branch of its own, `AssistWorkspace.LinksChecklist.cs`, `RefusalForAPressThatStopped`, the `UndoStepLeftPartWayException` case;
- one page that could not be put back because its drive went has no title drawn (223-F's follow-up 3).

## When this is joined with others

`QuestionDialogScanTests.AQuestionKeepsItsPictureAndAProblemHasNone` counts `reportsAProblem: true` in the app: 5 on this branch, the fifth in `ChangeLeftPartWayDialog.cs`. A branch joined beside it that adds one more makes it 6.

## After the review of 2026-12-24

The two MEDIUMs, the tests the Mac had and Windows did not, the proof list, doc 12, and an error that ends Plantoir's tries (now `action met an error` in the activity record). Not done: a test of the wire between the server and the window (`ToMeta` through `HearFrom`), which needs the app's own list.

## Read closely

- `UndoRecovery.Settle`, the two wishes: Put Everything Back when every file went in, Finish when some are still before.
- `UndoLeftPartWay.StandingOf`: a page that cannot be read now.
- Those old sentences name the hidden copy kept beside a page, now only when it is there: Plantoir's own tries tidy a copy whose content the list holds (`UndoStepLeftPartWayException.AfterItsTries`). Without it the words are the contract's `publishStoppedPartWay` with the reason alone; `undo.wording.keptBesideIt` is a sentence of its own, once per kept file. The Mac still names a copy that is gone.
- A copy on a drive that is not there cannot be looked for, so it is still named.
- Tests that made a put-back fail once now hold the page open too (`EverythingStaysInUse`), since Plantoir's tries would put it back.

## Classes to run

`vm-tools/guest/b2c-win-proof.json`; must-fail rows, written and never run, `vm-tools/guest/b2c-win-mustfail.json` (15 is a window row). On the Mac: `StartOfYearTests`, `AlertLookTests`.

## Set aside (not built)

The Mac's own list stands (`mac-app/notes/1068-b2c-only-partly-done.md`). None more.
