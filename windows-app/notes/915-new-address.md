# Windows #915: a new address when rolling over (piece 3l-4)

Started 05:49 on 2026-12-24. From `origin/issue/915-a-new-address` e6c780c89; the Mac's changes after review (89ea5af71) merged and matched from 06:15 the same day; ruling 209.5 and the ",please" cases (689ac5e77) from 06:46. **Written, not built**: no machine, so no test here has been run or seen red.

**Invariant:** a section rolled over to a new address deploys to a new website under the name the teacher saw, and never writes to the old one again.

## Choices
- The first step is drawn afresh each time it is shown, with what was chosen and typed, because a deploy meanwhile can change what is asked.
- The word's label is a line of its own, not the box's `Header`: a header is no wider than its box, and the box is sized for twelve letters. Read live at learn.microsoft.com, "Text box": "Give the text box an appropriate width for the range of values that can be entered"; "Placeholder text is displayed inside the text input box and disappears once a value has been entered"; "MaxLength does not restrict the length of pasted text" (so the box settles its own text before it is drawn, as the club's short label does).
- `address_word` is on the plan as well (the binder drops what is not declared) and on `roll_over_section`, which only Windows has and which would otherwise have started a website on the old address.
- `deploy.ps1` needs nothing, as `deploy.sh` needs nothing: neither names a website; the shared `deploy.py` reads the file. The record scan in `batch/win-3d-5`'s `deploy.ps1` takes only `section<N>.json`, so it does not count the new file.
- `batch/win-3d-5` also changes `AssistWorkspace.cs`, `ContractTests.cs`, `RefusedEntryTests.cs`, `UndoWriterScanTests.cs` and `12-windows-app.md`; a trial merge had no conflicts.

## For the clerk
1. Build app, server and tests.
2. Unit classes: RollOverAddressWordTests, RollOverFromTheMenuTests, RollOverCustomDomainTests, RollOverLastStepTests, RollOverRecordsTests, RolloverWebsiteTests, UndoRolloverStepTests, UndoNewWebsiteAfterRollOverTests, ContractTests, AssistSurfaceContractTests, AssistCardCommandTests, OneSectionRestoreContractTests, MenuSectionRestoreTests, UndoSectionContentsTests, ReferenceCopierTests, RefusedEntryTests, UndoWriterScanTests, ClubNounTests.
3. Window class: SectionVerbsUiTests (its three Roll Over tests and the new `RollOverOntoANewAddressInTheSameYearAsksForAShortWord`).
4. Pictures from that test: `windows-roll-over-word-empty.png`, `windows-roll-over-word-used.png`, `windows-roll-over-word.png`. Look at: the box in line with the choice's words; the red mark clear of the word; the address on one line.
5. Must-fail rows: `vm-tools/guest/915-win-mustfail.json` (25; 22 to 25 are for ruling 209.5 and ",please").

## Contract and Mac
- The three faults first listed here are put right: the box is in `savingSettings.refusedEntry.boxes`, `contracts/README.md` says four facts and 9 cases, and the custom domain's choice is carried out for a section on no website.
- The Mac now takes ",please" as courtesy too, as Windows already did; two `saidCases` rows cover it on both.

## After review
- An assistant's reply once a word is taken, the example, "please", a full box, a separate accent, the name of a host not in use, the custom domain on no website and the trail are as `addressWord` now has them. Both rollover paths plan the domains and the deploys set for later through one function, `AssistWorkspace.PlanWhatGoesWithTheOldWebsite`.
- Not tested: that today's undo says "started a new website" when a word is given and only leftovers moved.
- The full box's typing is tested in the window by `RollOverOntoANewAddressInTheSameYearAsksForAShortWord`; it has no must-fail row.

## Ruling 209.5
- With no usable word, `PlantoirTools.NeedingAWord` says `rolloverNeedsAWord`, `rolloverSayTheWord` and `rolloverUntilAWordIsChosen`; `re_date_classes`, its plan and `roll_over_section` share it. Tests: `ContractTests.AssistWording_MatchesContract`, `RollOverAddressWordTests.AnAssistantAsksForTheWordAndStartsNothingWithoutIt`, `RollOverSectionAsksForTheWordToo`, `WhatIsSaidAfterTheCommaIsTheContracts`.
- The reply for a word already used (`RefusingAUsedWord`) is as built, not ruled.

## Set aside
- Another record changing under the dialog so that the word is still free but the start of the name differs: the name made is then not quite the one read. The Mac is the same.
- Two courses whose codes differ only in a space, an underscore or a hyphen get the same Cloudflare name.
- The Mac's own list (`mac-app/notes/915-new-address.md`) applies here too.
