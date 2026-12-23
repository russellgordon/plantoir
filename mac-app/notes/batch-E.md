# Batch E: Mac tests and the contract writer

Started 23:36, hard stop 00:51. Base: `origin/dev` 14e36f706.

- **#951.** The two-quick-presses half was already settled by #1013: Stop waits
  for the listener's own `.cancelled`, with no clock
  (`DeployedFolderServer.stop()`,
  `DeployedFolderOfferTests.testStopIsNotFinishedWhileTheListenerIsStillOpen`).
  `scripts/test_port_blocks.py`: the 60 s and 30 s limits are one 300 s bound
  that only catches a hang, and its failure names the run. Whole file: 94
  tests, 59 s at load 30.
- **#948.** `ContractTextShapeTests.testNoKeyIsListedAsBothGeneratedAndHandWritten`
  reads the three places that list hand-written keys by name (the note in
  `assist-cases.json`; `contracts/README.md`'s table and its paragraph on
  `app-rules.json`) and fails if a place stops naming any.
- **#977.** Premise checked: a probe assertion that `buttonKeys(in:)` was not
  empty failed. Test, both helpers and the same dead `if let`s in the set-up
  question's test are removed; the pressing tests cover each key.
- **#947.** The remarks are `ContractText.Written.remarks`. One case beyond the
  issue's list was found: a nested line indented two spaces does not send the
  whole file to the sorted encoding, it sorts that ONE hand-written key; it has
  its own line. `contracts/README.md` → "Regenerating" is untouched, since this
  batch may not change `contracts/`; the rule is written in
  `documentation/10-local-ai-assistant.md` → "How it stays true". To add there
  when `contracts/` is next open: "Under a file's 'Wrote' line, one line says
  each thing 'Wrote' alone would hide (#947): the file or a hand-written key
  sorted, and why, or a generated key rewritten only in its form." Its sentence
  that a nested line indented two spaces "still falls back to the sorted
  encoding" is also wrong, as above, and its table row leaves out `redoThat`.
- **#981.** The test was out of date, not the app: since #457 the wizard opens
  with the cursor in Course code and its list closed (Russell's ruling), so a
  click into the field changes no focus and opens nothing. The test now opens
  the list with the down arrow.
- **#982.** The Marks list is below the window. `scrollForm` moved out of
  `MarketingScreenshotTests` to `FormScrolling.swift`, with a step size and a
  top margin (a control under the sheet's heading is inside the window but a
  click there presses nothing). At four lines a step it needed all 40 steps, so
  this test uses 12.
