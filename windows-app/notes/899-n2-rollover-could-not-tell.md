# #899 night-2: a roll-over that cannot read the website record says it could not tell (Mac)

## For PROGRESS

Mac: rolling a section over with "Start a new website" that meets a website record which exists but cannot be read now says Russell's words (`rolloverCouldNotTellFromTheMenu` from Classes ▸ Roll Over to a New Year…, `rolloverCouldNotTell` from the assistant), never "could not be moved off". A record that was read and could not be moved still says `rolloverCouldNotStartANewWebsite(FromTheMenu)`.

## For the Windows twin

- **Contract:** two new keys in `contracts/assist-wording.json`, no placeholder, two paragraphs joined by `\n\n`: `rolloverCouldNotTell` (assistant, first person) and `rolloverCouldNotTellFromTheMenu` (menu). `contracts/shared-rules.json` → `rollOverSheet.sheet.finishedInPlaceOf` gains `rolloverCouldNotTell` → `wording.rolloverCouldNotTellFromTheMenu`. Windows' wording-contract test turns red on the two new keys until `AssistWording` carries them (hold them in `NamedGapLedger.cs` by exact name until night-2w lands, if night-2w is not merged in the same window).
- **The release result gains a second list.** Mac `DeployCommand.SiteRelease` now has `couldNotRead: [String]` beside `stillPinned`. `couldNotRead` gets a record that exists and whose bytes cannot be read (a folder in its place, no read permission, not yet synced, not UTF-8). `stillPinned` keeps only records that were read and could not be moved (Mac `releaseSite`: `moveItem` failed; Mac `planSiteRelease`: `JournaledStep.move` refused). Windows `AssistWorkspace.ReleaseSite` must make the same split.
- **What is said** (`AssistToolRunner.whatTheUnreleasedRecordsSay`): unread records first, then moved-not records, separated by a blank line: unread only → the "could not tell" words; moved-not only → today's sentence naming the files; both → both, "could not tell" first. Nothing released and something unread or still pinned → that is the whole website result (never "had no website yet"). Something released → the started-a-new-website sentence, then this, as for still-pinned today.
- **No file name in the new words** (Russell's ruling, "Without the file's name"), so the sentence is the same for a Netlify, a Cloudflare or the legacy record.
- Every user of `SiteRelease` on the Mac:
  - `DeployCommand.releaseSite` (used by `ReferenceCopier` with its result discarded): read failure (current or legacy record) → `couldNotRead`; move failure → `stillPinned`.
  - `DeployCommand.planSiteRelease` (the rollover): both read failures (Netlify `Data` read, any `String` read) → `couldNotRead`; `step.move` false → `stillPinned`.
  - `AssistToolRunner.planTheWebsite` (nothing released branch) and `finishTheWebsite` (released branch): say `whatTheUnreleasedRecordsSay` when `somethingIsStillPinned || aRecordCouldNotBeRead`.
  - `AssistContract` constructs no `SiteRelease`; its `stillPinned:` labels are the wording function's argument.

## HIG

"Writing" (https://developer.apple.com/design/human-interface-guidelines/writing), read live: "When an error message is necessary, display it as close to the problem as possible, avoid blame, and be clear about what someone can do to fix it." The words are Russell's, letter for letter; the code only chooses them. No control was added.

## Runs

Classes: AssistContractTests, RollOverFromTheMenuTests, RolloverWebsiteTests, MenuVoiceTests, UndoRolloverStepTests, and the source-text readers UndoWriterScanTests, AssistSettingsFreshnessTests, DeployAsksAboutLaterClassesTests, UndoPreviewDatesStepTests, WorkingFolderReachTests.

- Tests first (46392433f), red as meant: `AssistContractTests` ("contracts/assist-wording.json disagrees about \"rolloverCouldNotTell\"" and "...FromTheMenu"; byte-for-byte test), `RollOverFromTheMenuTests.testARecordThatCannotBeReadSaysItCouldNotTellInTheMenusVoice` (lines 458, 459), `RolloverWebsiteTests.testARecordThatCannotBeReadIsNotCalledStillPinned` (530: `[]` is not `[".netlify_sites/section1.json"]`), `testARolloverThatCannotReadTheRecordSaysItCouldNotTell` (550, 551). Guard `testARecordThatCouldNotBeMovedStillSaysItCouldNotBeMovedOff` green.
- One unrelated red at tests-first: `UndoRolloverStepTests.testInShadowAListThatCannotBeWrittenChangesNothingAboutTheRollover`, two rollovers a second apart giving kept names `..._172247` and `..._172248` (a clock-second boundary in the test, not this piece). Green at head.
- Head: 158 of 158 passed.
- `Plantoir --write-contracts contracts` from the head build wrote the contract files byte for byte as committed.

## Must-fail lines

`windows-app/notes/899-n2-mustfail.json`, four rows (1: releaseSite read failure back into stillPinned; 2: the rollover's read failure back into stillPinned; 3: the menu given the assistant's words; 4: a move failure routed to could-not-tell, guard red).

## Set aside

none

## Parked

- Mixed case: when one website record could not be read and another was moved (or could not be moved), the "could not tell" paragraph still says "Nothing about its website was changed." Is that sentence acceptable there, or should the mixed case have its own words?

## For the director

- No trail line is written for a rollover whose website part was not released (today's still-pinned case wrote none either); rule 5 may want one, left for a ruling, not built.

## Self-check

1. One invariant; files: DeployCommand, AssistToolRunner, AssistWording, AssistContract, two contracts, four test files, documentation 09, notes. 2. Tests-first compiles, red lines above. 3. Own classes once green, no gate, no suite, no UI class. 4. Four must-fail rows, every `find` once (checked by script), none run. 5. House-style grep empty; no new type. 6. No interim state, no link code; the teacher-visible change is Russell's ruled words only. 7. Both keys generated byte for byte; Windows holds or implements them in night-2w. 8. Set aside: none.
