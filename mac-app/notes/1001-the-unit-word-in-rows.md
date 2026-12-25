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
- Windows, the rows stay where they are as she types (review M1): the dialog has one width, `FactsQuestionDialog.Width` (560), so no word widens it; and the box's third row in `RefusedEntry` keeps 20 points here, the refusal's 4-point margin and one 12-point line, said or not; 36, for two lines, while a stopped rename waits to be finished, whose refusal is always two. The dialog is centred, so either change of size moved everything in it.
- Help: `unit-word.md` no longer quotes the two sentences that went. Steps 2 and 4 have a run for each platform: the Mac's sheet opens and then looks over the pages, Windows looks before its dialog opens.
- Help, "If it does not work", three entries owed since 225-A and 225-C, quoted from the contract. What the code does for each:
  - The backup: `UnitWordRenameSheet.swift` 270 and `StoppedChangeAlert.swift` 92 to 97; `UnitWordRenamer.cs` `Rename`, the catches round `BackUpCourse`, and `BackupStopped.cs` 72 to 85. "Usually", because a shared picture that cannot be read has a sentence of its own, and on Windows a held file the teacher cannot see says only to wait. The title is described, not quoted: Help's builder does not take a fill called NOT_DONE.
  - A full disk: `UnitWordRenameWording.swift` 111, 112; `UnitWordRenameWording.cs` 51 to 59.
  - A page in use, Windows only: `UnitWordRenamer.cs` 173 to 182, `UnitWordRenameWording.cs` 57 to 65.
  - Trying again and Cancel: `UnitWordRenameSheet.swift` 153 to 160 (ruling 225.3); `CourseSettingsView.xaml.cs`, `TheSheetComesBackAfter`.
- Not touched: everything after the press, the interrupted rename's line, "Looking over the course’s pages…" on the Mac.

## Guidance, read live 2026-12-24

- Apple, Writing: "Check each word to be sure it needs to be there. If you can use fewer words, do so." and "Format your text to make it easy to read."
- Apple, Layout: "Align elements to make them easier to scan, and use indentation to convey hierarchy."
- Apple, Text fields: "it can also be useful to include a separate label describing the field to remind people of its purpose." The question beside the box stays.
- Microsoft, Writing style, Short and sweet: "Users scan text, and will often skip over larger blocks of words entirely."
- Microsoft, Dialog controls: "The "do it" action button(s) should appear as the leftmost buttons. The safe, nondestructive action should appear as the rightmost button." Windows' order is as it was.
- Microsoft, Layout (the Windows 7 guide, which says much of it "still applies in principle"): "Keep the upper-left origin of the content fixed as the window is resized. Don't move the origin to balance the content as the window size changes." and "Some windows consist of fixed content and don't benefit from being resizable". Neither the Dialog controls page nor what `ContentDialog`'s own reference says of size gives a width to use; 560 is Plantoir's other questions' width.
- Microsoft, Dialog controls: "Don't use dialogs for errors that are contextual to a specific place on the page, such as validation errors (in password fields, for example), use the app's canvas itself to show inline errors." The refusal stays under its box. Forms: "Disable the submit button until all required information is filled in." Rename is greyed meanwhile.

## Tests

- Mac: `UnitWordRenameRowsTests` (new): the contract's words and cases; the real sheet, typed in, its rows read as VoiceOver reads them, each where it was, and nothing else to read; the sheet's height with three rows, four, and the most it can say, within 620 points. The tests were written with the code; the must-fail rows, `vm-tools/guest/225-b-mustfail.json`, are where they are seen red. Run 2026-12-24 on the main Mac: 12 classes, 176 tests, none failed or skipped; all 7 rows red. Heights: three rows 227 points, four 249, the most 321. Pictures (three rows and four, light and dark): `vm-tools/runs/225-b-rows/`.
- Windows, **written, not built, not run**: `UnitWordRenameContractTests.TheRowsAreTheContractsInEveryCase`, `QuestionDialogScanTests.TheRenameDialogForTheWordForAUnitSaysItsFactsInRows`, a check of the row Narrator reads in `ClubSettingsUiTests`, and `ClubSettingsUiTests.TheUnitWordsRowsStayWhereTheyAre` (the first row's left and top on opening, after “Module”, after “Research Investigation” and with the box empty). Each place is read once two readings agree, after the row of names says the word. Must-fail rows 7 (the width), 8 and 9 (the refusal's room, one line and two) run the scan; 10 and 11 are the breaks of 7 and 8 run against the window test, in a VM only. List: `vm-tools/guest/225-b-win-proof.json`. Also owed to a clerk: a picture of the dialog at the smallest window.

## Set aside for the owner, not built

- Windows, at a larger Windows text size: the room kept does not grow with the text, so even a refusal of one line moves the rows by a few points, and the refusals of a number and of a comma take two lines from roughly 115% (estimated).
- A very long word makes its row two lines, and the rows under it move down by one.

## Owed

- Mac, review L1: whether the real sheet, which gets shorter when the refusal goes, moves its rows on the screen. It needs the real app and is not measured yet.
