# #912 pm-2: the Get Ready sheet's spinning wheel has a spoken name (Mac)

## For PROGRESS

While Get Ready for the Start of the Year reads the section, and while it carries out Go, its sheet's spinning wheel speaks "Getting ready for the start of the year" to VoiceOver. Nothing new is drawn.

## For documentation 12

- New contract key `contracts/shared-rules.json` → `startOfYear.wording.wheel` = "Getting ready for the start of the year" (Russell, RULINGS round 9, letter for letter; RULINGS-pm round 1: the first wheel, while the sheet reads the section, says the same words).
- Windows D must give the sheet's progress ring, in both stages (reading the section, carrying out Go), this text as its screen-reader name (`AutomationProperties.Name`), with no visible label.
- Windows test that would turn red: `StartOfYearTests.EverySentenceIsTheContracts`. It is held by exact name in `NamedGapLedger.cs`: `Owed(StartOfYearSheetWording, 912, V200, Reason912WheelName, "wheel")`. Windows D removes the row when it adds `wheel` to `StartOfYearWording.ByKey`.

## HIG

Progress indicators, read live 2026-12-12: "Avoid labeling a spinning progress indicator. Because a spinner typically appears when people initiate a process, a label is usually unnecessary." Followed: the name is `.accessibilityLabel` only, nothing visible.

## Runs

- Tests first `4d0836b2b` (Swift copy included so it compiles), `StartOfYearTests`: 29 run, 3 failures, all expected:
  - `StartOfYearTests.swift:324: testTheWheelSpeaksTheContractsWords : XCTAssertNotNil failed - Both wheels speak StartOfYearWording.wheel`
  - `StartOfYearTests.swift:309: testTheWordingIsTheContractsWording : XCTAssertEqual failed ... The app and the contract name different sentences`
  - `StartOfYearTests.swift:311: ... ("Optional("Getting ready for the start of the year")") is not equal to ("nil") - wheel`
- Head: see "Self-check".

## Must-fail lines

`windows-app/notes/912-pm2-go-wheel-mustfail.json`, 2 rows: (1) the label removed → `testTheWheelSpeaksTheContractsWords`; (2) the Swift copy one word different → `testTheWordingIsTheContractsWording`. Every `find` checked unique by script.

## Set aside

none

## Parked

none (Q-pm2, whether the reading wheel speaks the same name, was answered by Russell in RULINGS-pm round 1 and is built).

## For the director

`contracts/` touched: both gates.

## Self-check

1. One invariant (both wheels, by ruling); changed only the brief's files, the notes, the must-fail JSON and one held ledger row.
2. Tests-first `4d0836b2b` compiles and was seen red (lines above).
3. Own classes only, once green: StartOfYearTests, AccessibilityNamesTests, SheetConventionScanTests, SheetTitleScanTests, StartOfYearNamingTests, StartOfYearPlanTableTests, StartOfYearRestoreOfferTests, FolderRenameRefusesLinksAndGetReadyTests, SharedRulesContractTests: 150 of 150 passed. No gate, no suite, no UI class.
4. Must-fail rows: 2, each `find` exactly once at head; none run by the writer.
5. House style grep empty for the added lines; no type authored.
6. No interim state; no visible change (spoken name only); no link code.
7. The new key is in the Mac's wording pin; Windows holds it by exact name under `Reason912WheelName` (checked by script).
8. Set aside: none.
