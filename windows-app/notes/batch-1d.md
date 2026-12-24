# Batch 1d: Windows matches the Mac (#1118, #910, #809, #877)

Started 13:28 on 2026-12-23; hard stop 16:48 (200 minutes). Base 7eb114a4c. VM A.

## #1118, a re-date is planned as the Mac plans it

- Classes: the numbered ones, by unit and day (`NumberedClasses`), never by the dates they carry. One with no number ("Field Trip") keeps its date, and a section with none numbered gets the Mac's sentence (`noNumberedClassPagesToReDate`, whose Windows twin existed and was never said).
- Dates on file are taken by POSITION. Not in the issue's list; found by the premise check: with more dates than classes Windows spread the classes from the first date to the last, while the tool's own description and the Mac say "the first class takes the first date". So is a timetable an outside assistant hands over with the call (fix round).
- What a class brings: followed through pages, stopping at a class, the earliest class first, each on its class's DAY; a page Key Links points at is settled before any class can claim it. The old rule (keep the page's distance from its class) and its two tests are gone: the contract's `datingPagesAClassBrings` and the Mac say the day.
- Every date declined: the sentence naming the pages is the whole reply.
- Left as it is, and different from the Mac: Windows writes the first day of class into curriculum pages (and counts them among "pages they use"), though the plan says "Curriculum pages are left alone". (Since settled by ruling 190: Windows leaves them alone too, `1118-curriculum-pages.md`.) A test pinned it; the reason it gave (the build only moves a curriculum date that is absent or older) was out of date and is corrected.

## #910, the handout checker's encoding (shared files)

- The `pdfinfo` call reads UTF-8, and the checker prints UTF-8: on Windows a file name outside cp1252 stopped it with an error. The second half was not in the issue; it is the same fault on the way out (`check_kit.py` already does it).
- The test's tool calls all go through `run_text` (UTF-8), and `pdf_text` raises when nothing was read, so two failures are never equal.

## #809, the font allowlist and Pillow's Brotli

- `FontCatalog.BundledFile` is the rule, `FormBuilders.BundledFontFamily` asks it (Course Settings, New Course and the section preview row). The contract's cases run against it, less the values that are not text, which the settings model cannot hold.
- `TheRuntimesPillowCarriesTheContractsBrotli` reads the wheel tag and the LICENSE's Brotli line in a fetched runtime.

## #877, verify-deploy.ps1

- See `documentation/07-deployment.md`, "Windows since #877". `Check-Engine` and `Check-PageLinks` moved above the self-test unchanged first, as on the Mac.
- The comments in `verify-deploy.sh` that say Windows passes two arguments are now out of date; the file was left alone because another writer has the release tools.

Must-fail rows: `vm-tools/guest/batch-1d-mustfail.json`, 13, not run by the writer.

## Proof (Windows VM A, the other two VMs busy beside it, load about 45)

- Seen red: #1118 on f7d12582b (`ReDateTests` 7, `UndoRolloverStepTests` 3, `DeclinedPagesAreNamedTests` 1); #809 on 0efb33444 (`CatalogTests` 2; the Pillow test passes from the start, it pins what is there); #877 on cfb7a8edb (9 of its 11 cases; the control and the plain run pass either way); #910 on b2b381690 (1 in the VM, 2 on the Mac).
- Green on 54d50dce3: the app builds; the 22 classes that touch these four, 647 passed. The later commits change `verify-deploy.ps1`'s self-test and documents only.
- `verify-deploy.ps1 -SelfTest`: 24 passed, 0 failed. On the starved VM one timing case failed in two of the runs, a different one each time: first the page-links case (4 s was too short a wait, now 30 s), then #743's own "never serves the file" (21 s for three requests, against its 10 s ceiling; left as it was).
- `test_handout_starters.py` with the runtime's Python: 10 pass and 9 skip in the VM, which has no tectonic or Poppler. All but one (skipped) pass on the Mac, which has them. The `pdfinfo` reading itself was not run on Windows; `-X warn_default_encoding` stands for it.
- Not run: a real first publish.

## Fix round after the review (from 16:32, on the physical PC)

- M1: the section's front page (and any `index.md` Key Links points at) is no year-round page, so it is neither planned nor counted. The contract's `reportedCounts` gains a sixth case with a `frontPage`, and the Windows runner gives every case a front page. The mac's `testReDatingReportsWhatMovedAsTheContractSays` writes it too.
- M2: every route goes by position; `EvenSpread` and `IsTheDatesOnFile` are gone, and the tool descriptions say so.
- M3: a re-date of some classes walks the whole section (`EveryClassAsTaught`), and moves only what a class it names claims. The same list gives the first day of class, so the year-round pages do not jump to the one class's day either. A class left out that is dated before the timetable's first meeting is on an earlier year's dates and is passed over; without that, a rollover naming some of the classes would leave shared pages and Key Links on last year.
- #877: the self-test's `Check-Engine` deadline cases run on time of their own, the page that never comes must show three fetches asked to the end, and the front page answering late inside `Check-Engine` is a new case (the mac has none). 25 in all.
- Seen red on c75895945: `ReDateTests` 5, the contract's cases 5 of 6 (the one whose classes sit on the first day cannot tell). `AClassLeftOnLastYearsDateHoldsNothingBack` passes from the start; it guards the fix for M3.
- `verify-deploy.ps1 -SelfTest` on 434a49869, three runs: 25 passed, 0 failed each, about 91 s.
- Green on 434a49869: the app builds; the 23 classes that touch this, 889 passed, 0 failed, 1 skipped.
- After the re-review: classes by position take a timetable's distinct days in date order (R1, `ADayListedTwiceIsOneClassDay`, seen red on d0cf5c200), and a landing page Key Links points at has a test (R3; it passes from the start, must-fail row 1118-12). On b0ff2d891: 9 classes on the PC, 344 passed; the mac's `AssistToolRunnerTests` on the second Mac, 148 passed.
