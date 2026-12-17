# #899 Mac A: the words approved on 2026-12-17 (part 1 of 4 done)

Started 17:31; hard stop 19:11. Base `origin/dev` a501f60e3. Branch `issue/899-mac-a-approved-words`.

## Done: Round 33 numbers 1 and 2

- `undo.wording` gains Windows' eight keys (same names, Windows' words): `editUndoCouldNotBeChanged`, `editRedoCouldNotBeChanged`, `editUndoDiskFull`, `editRedoDiskFull` ("your {computer}'s disk"), and the four `undo…ObsidianDidNotClose`; and two new keys, `editUndoSettingsCouldNotBeChanged`, `editRedoSettingsCouldNotBeChanged` ("this course's settings", the words approved in the dialog of 2026-12-17).
- `UndoRefusal.couldNotWrite` carries `diskIsFull` (default false); the staging write in `UndoCheck` sets it on ENOSPC or EDQUOT. Trail reason: "nothing could be written to X, because the disk is full".
- `EditUndoWording.couldNotGoAhead`: full disk says so; `course_config.json` is "this course's settings"; a teacher's page (".md") or folder (no extension, no part starting with a dot) is named; anything else, `notReadable`, and a plain "Undo" (a Settings change) say nothing. A folder deploy's failed folder is named by the same rule.
- Tests: `TheWordsApprovedOn1217Tests` (9), `UndoSweepFindingsTests.testTheUndoLinesSentencesAreTheContracts` (contract rows). Ran with `EditUndoCommandsTests`: 55 of 55.
- Must-fail: `899-mac-a-mustfail.json`, 4 rows.

## Windows side (director runs in a VM)

`NamedGapLedger.cs` (the `UndoWordingAheadOfTheContract` row goes), `TheWordsDroppedOn1217Tests` (contract comparisons in its place), a comment in `EditUndoWording.cs`. Windows says nothing for `course_config.json`; the two settings keys are the Mac's until S-line names the program (Round 37 number 7). Classes: `TheWordsDroppedOn1217Tests`, `EditUndoTheWordsOfRound33Tests`, `EditUndoSaysWhyTests`, `ContractTests`.

## Question for Russell

Round 33 approved "because this Mac's disk is full"; the contract's sentences, and Windows, say "your {computer}" ("your PC's disk"). One shared sentence: the Mac now says "your Mac's disk is full". Recommended: keep "your" on both.

## Not done

Brief items 2 (Get Ready's Undo button and sentence), 3 (the assistant's replies, Make Room's and the later classes notes, Undo Deploy's two) and 4 (Round 37 numbers 2, 3, 5, 6). A test through `UndoCheck` that a full-disk staging write gives `diskIsFull` (the kill point gives ENOSPC) is not written.

## Help pages

None changed by part 1 (Help does not quote the refusal sentences).

## Set aside

- A Settings change's Undo that cannot write its file: nothing said. Log: "Undo of the setting … from the Edit menu was refused: nothing could be written to …".
- A full disk while making a staged folder tree (`makeTree`) says "could not be changed". Log: "nothing could be written to <folder>".
- A page or folder whose name holds a dot is not named. Log: "… is in use by another program".
