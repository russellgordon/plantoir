# #949 E9 (Windows): one press of "Add Them" is one Undo step

Second writer: started 14:29, hard stop 15:49 (80 minutes).

Started 14:12, hard stop 16:02 (110 minutes, shared with the E7 review fixes). NOT BUILT: the writer stopped at its
token budget after the E7 review fixes. What was found, so the next writer need not read it again:

- Press: `ObsidianOpenRoute.OfferAsync` (AddThem: `_world.StoreAnswerAsync(Yes)` at once), `AskReopenAsync`,
  `ReopenWithAddOnsAsync` (Obsidian did not close), `AddAsync` (calls the static `ObsidianFigureAddOnsQueue.InstallAsync`
  with no list or door). The mac's release points are `OpenInObsidianRoute.swift` 418-435 and 490-503.
- Plan: `IObsidianWorld` gets `HoldAnswer`, `HandOverAnswer` (once; a second pass carries nothing) and
  `ReleaseAnswerAsync`; the queue and `ObsidianFigureAddOns.Install` take `riding` (and a test's list and door, so the
  fake world can carry the test's `UndoAppSettingsPlaces`). In `InstallWhileCounted`, after the step is made new:
  `riding.Claim.TakeForTheStep()` then `step.SetExternal("preference:ObsidianFigureAddOns", before, after)`; mark it
  carried only after `step.Make()` succeeds.
- `AppSettings`: the hold sets the copy at once (Settings' toggle reads it); `SpelledAsStored` writes the held BEFORE
  while held, as it already does for an uncommitted Account ID, so no other member's save stores it; release makes the
  `changeSetting` step through `ChangeInOrderAsync` with the held before and after (the copy already reads "yes", so the
  usual plan's "unchanged" check must not be used), and puts the copy back if the step is refused.
- The mac's #1075 ("the switch wins": the toggle during a press drops the hold, `HeldChoiceClaim`) also touches the
  toggle's path; the brief says not to change it. Question for the director, not Russell: copy #1075 in E9 or not.
