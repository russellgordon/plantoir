# #949 E3d (Windows): the words approved on 2026-12-17

Started 14:45; hard stop 17:05 (100 minutes, plus 30 for sweep 37). Base `origin/day17/tree-37` d6a693b20. Branch `issue/949-e3d-the-approved-words`.

Microsoft's guidance, read live 2026-12-17: "Error Messages" (learn.microsoft.com/windows/win32/uxguide/mess-error, updated 2025-07-24): "Effective error messages inform users that a problem occurred, explain why it happened, and provide a solution"; "Be specific ... Provide specific names, locations, and values of the objects involved." The ruled sentences do all three (problem, page or disk, what to do next).

## What each refusal says now (Edit ▸ Undo and Redo, and "undo that")

| Refusal | Said |
|---|---|
| changedSince | as before (Round 21) |
| fileIsInUse, couldNotWrite | "Plantoir could not undo {action}, because “{page}” could not be changed. Wait a moment, then choose Edit > Undo again." (Redo: "redo", "Edit > Redo") |
| couldNotWrite, disk full (Win32 112 or 39, `UndoRefusal.DiskIsFull`) | "Plantoir could not undo {action}, because your PC's disk is full. Make some room, then choose Edit > Undo again." (Redo likewise); trail: "nothing could be written to X, because the disk is full" |
| cannotTellNow, contentMissing with a path | the could-not-be-changed sentence |
| cannotTellNow, contentMissing with no path | nothing, as before (set aside) |
| notReadable | nothing, as before |
| a Settings change (plain "Undo") | nothing, as before |
| Obsidian did not close, the four steps | their own names (pinned by test; built already) |

The assistant window's reply to a refusal is now the whole sentence, title then message (it said the message alone, which for these was "Wait a moment, ..." and for a change since "Nothing was changed.").

## Old assertions changed with the ruling

`EditUndoSaysWhyTests.AReasonWithNoRuledWordsSaysNothingButHasATrailReason` (four rows out); `ClubNounTests.AClubsTeacherReadsMeeting`; `DuplicateClassTests.APlanThatMovesOtherClassesWarnsTheUndoWillNotHelp`; `InsertClassesTests` (the make-room card); `ClassPlanningContractTests` (the contract's `undoRule.planWarns` no longer followed).

## Ledger

- `UndoWordingAheadOfTheContract`: the eight keys below, each tested ABSENT from `undo.wording`.
- `AssistWordingSaidDifferently`: `laterClassesKeptNote`, `laterClassesKeptNoteForAMeeting`.
- `AssistWordingNotSaidHere`: the four `makingRoomCannotBeUndone*` (constants stay for `ContractTests`).
- `StartOfYearWordingNotSaidHere`: `undoAvailable`, `undoEndsWhenYouQuit` (Get Ready's new sentence is `StartOfYearWording.FinishedText`, not in `ByKey`).

## For the Mac

- `undo.wording`: `editUndoCouldNotBeChanged`, `editRedoCouldNotBeChanged`, `editUndoDiskFull`, `editRedoDiskFull` ("{computer}'s disk"), `undoNewCourseObsidianDidNotClose`, `undoInstallExampleCourseObsidianDidNotClose`, `undoImportForReferenceObsidianDidNotClose`, `undoKeepACopyForReferenceObsidianDidNotClose`.
- `startOfYear.wording`: the finished sentence "To take this back, choose Edit > Undo. After that, the backup “{backup}” is the way back."; drop or keep `undoAvailable`, `undoEndsWhenYouQuit`.
- `assist-wording.json`: the later classes notes as their first sentence; the `makingRoomCannotBeUndone*` keys and `duplication.undoRule.planWarns`.
- The report's list bullet (placed after the Windows-kind bullet, before the optional assistant line).

## Sweep 37

MUST FIX: both dialogs call `ComeForwardIfHidden()` first; the reply no longer awaits the offer (`OfferWithoutWaiting`, failure logged). CAN RIDE 3 (documentation 12 and 10), 4 (two ledger comments), 6 and E9 LOW 1 (SectionAdder's param lines; the runner's E5 block above the build comment), E9 LOW 2 (`Drop` checks `_released`). CAN RIDE 5: Make Room's sentences dropped (Round 34 number 2). Not done: CAN RIDE 2 (a question for Russell, below); E9 LOW 3 (`vm-tools/guest/949-e9-mustfail.json`, the director's tree).

## Questions for Russell

1. When the "close Obsidian?" question cannot be shown at all after "undo that", the assistant says "because you chose Cancel." What should it say instead?
2. After Duplicate Class moves other classes, its done line still says "“Undo that” will not take this back." (`otherClassesMoved`). Drop that sentence too?

## Set aside (very unlikely; nothing built)

- A Settings change's Undo that cannot write the settings file: nothing said. Log: "undo or redo refused … nothing could be written to <settings path>".
- A page that cannot be read now, or kept content gone, with no page to name: nothing said. Log: "… could not be read just now" / "what … held before is no longer kept".
- A full disk met while making a staged folder tree (`MakeTree`) is said as "could not be changed", not "disk is full" (the tree writer gives no error). Log: "nothing could be written to <folder>".

## Review round (2026-12-17, review-949-e3d)

- MEDIUM 1, fixed: `EditUndoSaid.TitleIsTheFirstSentence` (true only from `EditUndoWording.Parts`); the assistant's reply joins title and message only then, and says a heading's message alone ("Obsidian didn’t close"). Test `AssistUndoComesForwardTests.AHeadingIsNotPutBeforeItsSentence`, must-fail 13.
- MEDIUM 2, as recommended: "could not be changed" names only a teacher's page (".md") or folder (no extension), no part hidden by a dot; any other file (course_config.json, .obsidian, .publish_state) says nothing, its trail line kept. Test `EditUndoTheWordsOfRound33Tests.AFileThatIsNotAPageIsNeverNamed`, must-fail 14. Question for Russell: what the sentence should call Course Settings' file (recommended “Course Settings”).
- LOW 3 (stale comments) and LOW 4 (`TheGetReadySheetSaysTheFinishedText`) fixed. LOW 5 not done: a live test of the reply while the offer is up needs the app's window (UI suite). LOW 6 left for the Mac's half; LOW 7 left as the review says.
- The PC suite's three census reds on E4 to E8: the dialog census counts E6's offer (title `UndoDeployOffer.Title`, a plain string); Add Section's dialog now lets go of the change notice on its Closed, after ShowAsync and on its window's Closed (pinned in the subscriber test); `UnitWordRenameGreysTests` checks which reason, the words stay pinned in SpecialFolderRenamerTests.
- Set aside: a folder whose name holds a dot is not named either (nothing said, trail line "… is in use by another program").
