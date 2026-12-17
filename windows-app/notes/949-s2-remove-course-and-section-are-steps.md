# #949 S2 (Windows): Remove Course and Remove Section are one step each

Started 15:21; hard stop 17:41 (120 minutes, plus 20 for S1's review). Branch `issue/949-s2-remove-is-a-step` from S1 6cf24ff13.

## Done in this branch

- d84634d9f "#949 Round 37": number 5 (`otherClassesMoved` loses "“Undo that” will not take this back.", held in the ledger as said differently, `Reason949Round37`) and number 6 (`UndoObsidianAnswer`: go ahead, Cancel, another message open; the assistant's reply letter for letter). Tests: `DuplicateClassTests.AfterOtherClassesMoveTheReplyDoesNotSayUndoWillNotTakeItBack`, `AssistUndoIsEditUndoTests.AQuestionThatCouldNotBeShownSaysAnotherMessageIsOpen`. Edit > Undo itself stays silent when the question cannot be shown. VM A: 2065 of 2065.
- b21a80071 "#949 S1 review": M1 and L1 to L4 (see S1's notes). VM A: 267 passed, 1 skipped, 268.

## Not done

S2 itself: no tests, no code, no must-fail rows. The writer's token budget went on the two pieces above. Read for the next writer: Windows has no `TakeOutTree` on `UndoActionStep` (only `MakeTree`, `TakeInTree`, `MoveFolder`, `SetExternal`); `RecordableTrees` emits `createTree` only; Remove Section's settings edit (`SetSectionNumbers` then `Write`) must join the step as `EditJson`.

## Set aside (very unlikely; nothing built)

- The Obsidian question's window is closed or has no XamlRoot: answered as Cancel, so the assistant says "because you chose Cancel." Trail: none beyond the step's.
