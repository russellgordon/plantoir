# Roll Over's last step, the re-date table and the failure sheet (#957, #1118, #958; ruling 200)

Started 22:30 on 2026-12-23; hard stop 03:30. Base `origin/int/64-fifth-window` cbc515e6e. Page nine, choices 1a, 2a, 4a, 5a, 10a.

## The two points the facts file left open

- **Which held files stop a roll over** (each one locked in turn, `RollOverLastStepTests`): the old website's record, the record of published pages (a file or its folder), the answers to the links checklist, the list of classes kept published, and any class page being re-dated. Nothing was changed in any of them, and the same call went through once the file was let go. The first four have accepted sentences. A class page has none, so it keeps today's sentence ("Nothing was changed: The file … couldn't be saved.") with OK. By reading, not run: the course's settings (when a custom domain is removed or changed) and a busy Undo list stop it the same way.
- **Heights** at 560 wide, limit 620: a re-date of 30 pages with 12 rows showing is 570; the last step with 5 rows of other changes and 6 table rows is 595.

## Choices made here

- A website that would reuse its address: its row is "The same address. …", since step 1 has given the reason.
- Two custom domains: two rows, both "Custom domain"; each value names its service. The suggested labels ("Custom domain on Cloudflare") were not accepted words.
- A page with no date yet says "no date", Make Room's words.
- A club reads "its list of meetings kept published".
- The stop sign, not a triangle (page eight, 20); the title in the ordinary text colour, as drawn.
- Try Again plans first. The plan already read is carried out; a different one is shown.
- HIG, Sheets, read live: "Avoid showing all three buttons — Cancel, Done, and Back — together." Cancel, Back and Roll Over stand together, as accepted in 4a.

## For Windows (nothing built)

The contract and this change merge as one tree with Windows' half: seven wording keys are gone. These use the retired words (line numbers of cbc515e6e): `Plantoir.Core/Assist/AssistWording.RollOver.cs` 22 to 30, 73 to 78, 155, 188; `Plantoir.Core/Assist/RollOverCustomDomain.cs` 54; `Plantoir.Mcp/PlantoirTools.cs` 1843 to 1859; `Plantoir/Views/SectionVerbDialog.cs` 524 to 532; `Plantoir.Tests/ContractTests.cs` 433 to 446, `RollOverCustomDomainTests.cs` 277, `ClubNounTests.cs` 620 to 623, `RollOverFromTheMenuTests.cs` 132 to 158; `Plantoir.UiTests/SectionVerbsUiTests.cs` 255, 256; `windows-app/PROGRESS.md` 553 to 555 (text).

1. Take out `menuRollOverIntro`, `menuRollOverDates` (both with their meeting forms), `rollOverDomainPlan`, `menuRollOverPlanKeepsTheWebsite`, `menuRollOverPlanSetsTheRecordAside`: words, uses and tests.
2. Add the new keys of `assist-wording.json`: the `menuDateNowColumn` to `menuClassDatesValue` group, the `menuRollOver…Label` and `…Value` keys, `menuRollOverTurnedOff`, `menuRollOverRecordSetAside`, and every `rollOverStopped…`, `rollOverMayBeUsing…`, `rollOverWaitAndTryAgain`, `rollOverTryAgainButton`, `rollOverDoneButton`.
3. The re-date table: built from the plan beside its text in `plantoir-mcp`, carried in `_meta` as the page plan is; order and Why as `rollOverSheet.lastStep.reDateTable`. For Re-date Classes… and Roll Over…, from the menu only.
4. The rows: `rollOverSheet.lastStep.cases`, carried in `_meta` too. Published pages only when the record is there; Scheduled deploy only when a new website turns one off (also a section not on a website now, whose deploy was set before the course moved web hosts; a section with no record of any web host has no row, since nothing turns its deploy off).
5. `SectionVerbDialog`: step 1 opens with the Class dates row; the plan stage shows table, note, rows and Back, which keeps the choices and drops the pending call.
6. The failure sheet: `rollOverSheet.whenItCannotFinish`; the refusal says which record as data, never read out of the sentence. Try Again as above. Windows' own order of buttons. On Windows a file another program holds open stops it too.
7. Measure the dialog's heights again.
