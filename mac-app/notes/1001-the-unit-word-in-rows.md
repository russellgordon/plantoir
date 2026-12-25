# The Rename dialog for the word for a unit, in rows (ruling 225.1; packet 225-B, #1001)

**Invariant: the Rename dialog for the word for a unit says its facts in rows that follow what is typed, and in no paragraph.**

| Pages with the old word | Rows |
|---|---|
| Some | Class pages, New names, Links, Not changed |
| None | Class pages (None), New class pages, Not changed |

Words and seven cases: `shared-rules.json`, `specialNames.renameUnitWord.rows`. Not drawn, but following from the rows that were: one page reads "1, in Section 1", one link "1, changed to match", no link "None".

Base: `issue/1182-the-unit-word-says-why-win` c5c6f091b (packets 225-A and 225-C).

## Premise check

- Nothing of it was built. The paragraphs were in `UnitWordRenameSheet.swift` (`previewLines`, `explanation`, `proseIsLeftAlone`) and in `CourseSettingsView.xaml.cs`, `OpenRenameUnitWordDialog`.
- The drawing of rows existed on both, and is used as it was: `FactsQuestionFacts`, `FactsQuestionDialog.TheFacts`.
- An empty box: Windows read the course's present word; the Mac read "Unit", whatever the course's word was. Both now read the present word.

## Not a table of names

The packet's drawing has three or four facts, each a label and a value, and no list of names, so the table of `PicturesMissingSheet` and `PicturesMissingDialog` is not used and nothing scrolls. There is nothing here to share with the table of pages on `issue/1068-a-row-for-each-page`.

## The code

- `UnitWordRenameWording.rows(for:currentWord:typed:)` and Windows' `Rows` make the rows. The pages found decide which there are; what is typed changes only a value.
- Windows: `FactsQuestionDialog.SayAgain` puts new values in rows already drawn, so none is made again at a key press. The look over the pages ends before that dialog opens, so its "Looking over…" line could never show there and is gone from that place; it is still said while Rename runs.
- `renameUnitWord.explanation` is out of `platformWording.keys`: no word here names the computer.
- Help: `unit-word.md` no longer quotes the two sentences that went.
- Not touched: everything after the press, the interrupted rename's line, "Looking over the course’s pages…" on the Mac.

## Guidance, read live 2026-12-24

- Apple, Writing: "Check each word to be sure it needs to be there. If you can use fewer words, do so." and "Format your text to make it easy to read."
- Apple, Layout: "Align elements to make them easier to scan, and use indentation to convey hierarchy."
- Apple, Text fields: "it can also be useful to include a separate label describing the field to remind people of its purpose." The question beside the box stays.
- Microsoft, Writing style, Short and sweet: "Users scan text, and will often skip over larger blocks of words entirely."
- Microsoft, Dialog controls: "The "do it" action button(s) should appear as the leftmost buttons. The safe, nondestructive action should appear as the rightmost button." Windows' order is as it was.

## Tests

- Mac: `UnitWordRenameRowsTests` (new): the contract's words and cases; the real sheet, typed in, its rows read as VoiceOver reads them, each where it was, and nothing else to read; the sheet's height with three rows, four, and the most it can say, within 620 points. The tests were written with the code; the must-fail rows, `vm-tools/guest/225-b-mustfail.json`, are where they are seen red. Run 2026-12-24 on the main Mac: 12 classes, 176 tests, none failed or skipped; all 7 rows red. Heights: three rows 227 points, four 249, the most 321. Pictures (three rows and four, light and dark): `vm-tools/runs/225-b-rows/`.
- Windows, **written, not built, not run**: `UnitWordRenameContractTests.TheRowsAreTheContractsInEveryCase`, `QuestionDialogScanTests.TheRenameDialogForTheWordForAUnitSaysItsFactsInRows`, and a check of the row Narrator reads in `ClubSettingsUiTests`. List: `vm-tools/guest/225-b-win-proof.json`. Also owed to a clerk: a picture of the dialog at the smallest window.

## Set aside for the owner, not built

- On Windows the sentence that refuses a word stands under the box (ruling 206), so the rows move down by its height while it shows, as the paragraphs did. On the Mac it is under the rows, and they stay.
- A very long word makes its row two lines, and the rows under it move down by one.
