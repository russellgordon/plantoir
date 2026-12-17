# #949 E1e (Windows): what E1b and E1c left

Writer started 03:33 on 2026-12-17; hard stop 05:13 (100 minutes). Base
`day16/win-line` ec5e5d266 (E1c). Branch `issue/949-e1e-leftovers`. Budget 100k.

## Done

- **Win-35's question from Edit (E1c item 2).** `EditUndoMenu.Choose` asks
  `UndoObsidianHold.AnswerForTheNamedStep` off the UI thread (vaults open now:
  `ObsidianFigureAddOnsOffer.VaultsOpen`), then the window's question
  (`TitleText`, `QuestionText`, `ButtonText`, Cancel), then `ClosingObsidianAsync`
  with the rename's calls; still running after the wait: nothing moves and
  "Obsidian didn’t close" with Round 28 number 4's sentence. Tests:
  `EditUndoMenuObsidianTests` (4). Must-fail rows: `949-e1e-mustfail.json` (4).
- **The four rows (E1c item 3), one of four:** the unreachable folder driven
  through a real list (`EditUndoMenuTests.AWorkingFolderThatCannotBeReachedGreysUndoPlain`)
  and let go from `Reason949E1Judge`; the replay count follows (`cases.Count - 4`).
- **Documentation 12:** "What Windows has built: the Edit menu's Undo and Redo".

## Not done

- The three other held rows (a step this version cannot read, a Settings
  change, a redo refused and dropped): each needs a real list made into that
  state; not started for budget.
- E1a's LOW 1 (caught errors in `EditUndoMenu.Refresh`/`Choose` and
  `UndoMenuReading.Judge` write no line): parked on words, below.
- L2 of `2026-12-17-review-1083-win.md` (a test per recovery catch site): not started.
- The two looks (an unsaved Course Settings edit survives an Undo; two windows
  on two folders, each its own Undo): see "The looks".
- E1d: not started (budget).

## Parked (words with no ruling)

- E1a LOW 1: `action met an error`'s contract names its actions (launch
  recovery, recording a change); none is the Edit menu. The action's words for
  an error judging or moving from the Edit menu need a ruling (contract
  `carries` of "action met an error") before the line is written.
- "Obsidian didn’t close" sentences for Undo New Course, Install Example
  Course, Import for Reference and Keep a Copy for Reference: none ruled
  (`UndoObsidianHold.DidNotCloseText` is null, pinned by
  `OnlineOnlyAskedFirstTests`). The mac fills the same sentence with the
  action's name. Today Windows moves nothing and says nothing for those.

## Set aside

None.
