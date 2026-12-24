# Windows #915: a new address when rolling over (piece 3l-4)

Started 05:49 on 2026-12-24. From `origin/issue/915-a-new-address` e6c780c89. **Written, not built**: no machine, so no test here has been run or seen red.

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
5. Must-fail rows: `vm-tools/guest/915-win-mustfail.json` (13).

## Contract and Mac
- `savingSettings.refusedEntry.boxes` does not name this box. `RefusedEntryTests` pins it apart until it does.
- `contracts/README.md` line 704 still says three facts and 8 cases: four and 9 now.
- When the section has no current record but the question is asked (its only Cloudflare record was set aside, and no name waits), the custom domain's step is shown and its choice is then not carried out, on the Mac and here: both act on the domain only when a record was set aside.

## Set aside
- Another record changing under the dialog so that the word is still free but the start of the name differs: the name made is then not quite the one read. The Mac is the same.
- Two courses whose codes differ only in a space, an underscore or a hyphen get the same Cloudflare name.
- The Mac's own list (`mac-app/notes/915-new-address.md`) applies here too.
