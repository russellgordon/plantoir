# #1045: the journal's segment names are ASCII digits, and the three #1004 replay calls run (Windows; #899's #1004 half), 2026-12-07

Branch `issue/1045-journal-reading`, base `day07/integration-1` 45c54a98e. Tests first 8ab07ce97; the pattern 8e79bd761.

## For PROGRESS

- Built: `UndoJournal.SegmentName` is `^journal-([0-9]{6})\.jsonl$` (CultureInvariant kept); a test seam `UndoJournal.AfterTheSegmentsAreListed` (an instance `Action<string>?`, called in `Read()` with the list's folder once `Segments()` has listed it and before any segment is opened; nothing in the app sets it), the twin of the mac's `UndoKillPoints.afterTheSegmentsAreListed`.
- `UndoStackContractTests.Call` runs `newestSegmentGoesWhileRead`, `aSegmentNamedWithOtherDigits` and `stepWithAMadeAtThatIsNotAMoment` as the mac's replay does; `StepFromAnotherVersion` takes `segmentNamed` and `madeAtText` (and `""` for no variant); its existing variants write what they wrote.
- New fact `UndoJournalReadingTests.ASegmentNameWithDigitsThatAreNotAsciiIsNotASegment`.
- Ledger: the three `#1004` rows, their `Owed` line and `Reason1004JournalReading` are gone; no other reason named them.

## Red lines (8ab07ce97, VM A)

- `UndoJournalReadingTests.ASegmentNameWithDigitsThatAreNotAsciiIsNotASegment`: 1 of 17 failed.
- `UndoStackContractTests.EveryStackCase(name: "#1004-b: a file named journal- and six digits that ...")`: 1 of 125 failed.
- The rows `#1004: the newest segment gone after the list was listed ...` and `#1004-b: a step whose madeAt is not a moment ...` passed at once: Windows already behaved; only its replay lacked the calls.

## Runs (8e79bd761, VM A)

App, unit tests and UI tests build (1027-build.ps1: three "Build succeeded."). UndoStackContractTests 125/125, UndoJournalReadingTests 17/17, NamedGapLedgerTests 8/8, UndoPruningCarriedOutTests 4/4, UndoWriterScanTests 5/5, UndoOpKindsContractTests 78/78: 237 of 237.

## Must-fail lines

`vm-tools/guest/1045-journal-reading-mustfail.json`, four rows (the pattern back to `\d`; the newest passed over; a step with no readable time made old; the seam's call removed). Run by the clerk; not run here. Row 3 is the brief's break as given; whether it turns the madeAt row red is for the proof to show.

## For documentation 12

"What #1004 owes Windows" is paid but for the items below (left on #1045 for the director).

## Left for the next piece

#1045's other items, out of scope here: `UndoWebsite.cs` 263 (`Directory.Exists` on an unlistable published-pages folder), two stale comments, `contracts/README.md` 687 (`deployedCases` 18; there are 21), the symbolic `folder-id` note and the by-path ten-second time of an identifier file.

## For the director

No parked question. No `contracts/` change, no Mac change.

## Self-check

1. One invariant; nothing out of scope touched (product change: the pattern and the seam only).
2. The seam is an instance member, set only by the replay, fired once (the replay's `taken` flag), cleared in a `finally`, and the segment moved back after the call.
3. Every row's expectation is read from the contract by the existing walk; the three rows pass and are out of the ledger; the constant is gone; `git grep -n "1004" -- windows-app/Plantoir.Tests/NamedGapLedger.cs` is empty.
4. The non-ASCII name is built from `٠` and `٢` escapes; no non-ASCII character in any source line written here.
5. The tests-first commit compiled (it ran on VM A); its red tests are named above, and the two rows that passed at once are said so.
6. Every must-fail `old` is ASCII and occurs exactly once at the head (`git grep -cF`).
7. No run left going; VM A's lock was mine and is released; VM A parked (suspended on 02).

## Must-fail row 3, corrected (2026-12-07)

The first row 3 (`times[step.Seq] = running ?? DateTimeOffset.MinValue;`) changed nothing the `stepWithAMadeAtThatIsNotAMoment` case reaches: there the unreadable step sits on a readable one, so `running` is never null and the step takes the step before's time either way (0 of 125 failed). The row now breaks what the case judges, in the same function: a step whose `madeAt` is not a moment gets the oldest moment instead of the step before's time (`times[step.Seq] = step.Step.MadeAt is null ? DateTimeOffset.MinValue : running!.Value;`). Product and test unchanged.
