# n9b (#1075): the Settings switch wins over a late "Add Them"

Ruling: `vm-tools/briefs/2026-12-12-RULINGS-pm.md` round 4, item 2: ""Add Them" answered after the add-ons switch was turned off in Settings: the switch wins."

## For PROGRESS

A Settings change to the figure add-ons switch made while an "Add Them" choice is held drops the held choice. The Settings answer stands as its own one Undo step; neither the end of the press (`releaseTheFigureAddOnsChoice`) nor an Add Figure Add-Ons pass the choice was already handed to writes the held "yes" back. Store echoes (an Undo, a Redo, another key's change) keep the hold.

## For documentation 12

- `AppSettings.obsidianFigureAddOns`'s setter, when the change is the teacher's (not following the store), calls `dropTheHeldFigureAddOnsChoice()` before making its Settings step: the held choice is set to nil, the hand-over flag cleared, and the choice's shared claim marked dropped.
- `HeldChoice` carries a `HeldChoiceClaim` (a small lock-guarded object shared by every copy of the choice). How the pass learns of the drop: a value read at the step's making, never a timer. `ObsidianFigureAddOns.install` carries the choice only if `choice.claim.takeForTheStep()` returns true; it returns false once Settings dropped it. Whichever comes first wins under one lock: if the step took it first, Settings' later change is simply the next step (from "yes" to off).
- An echo never drops: `followTheStore` sets the property with `isFollowingTheStore` true, and while a choice is held it does not touch the figure property at all.
- Windows: the same three pieces (drop on a teacher's switch change, a shared claim on the held choice, the pass taking the claim at its step's making). No contract key is added or changed. Tests to copy: the three named below.

## Runs

- Tests-first commit 680ebfdb2, `UndoSettingsStepTests`: RED as expected. `testTheSettingsSwitchWinsOverAHeldAddThem` (line 379: "the Settings change drops the held choice"; 381 store "yes" not "no"; 383 2 steps not 1); `testAPassDoesNotCarryAChoiceDroppedInSettings` (403: the add-ons refused `couldNotWrite` because the step carried the dropped choice; 412 the add-ons step carries an external op; 414 store "yes" not "no"). Guard `testAStoreEchoKeepsTheHeldAddThem` green. The no-Settings-change guard is the existing `testAddThemRidesInTheAddFigureAddOnsStep` and `testAddThemWithNothingAddedIsAStepOfItsOwn`, green.
- Head: `UndoSettingsStepTests` 16, `ObsidianFigureAddOnsTests` 41, `UndoWriterScanTests` 6 (the source-text readers of the two changed files): 63 of 63 passed.

## Must-fail lines

`windows-app/notes/n9b-mustfail.json`, 3 rows, each `find` exactly once at head (checked by script): (1) the setter keeps the hold, test 1 red; (2) the step still carries a dropped choice, test 2 red; (3) an echo drops the hold, guard red.

## Set aside

- The pass has already taken the choice for its step but not yet written it when the teacher turns the switch off in Settings: the Settings step writes off first, the add-ons step (expecting the old value) is refused and no add-ons are added. Reached only by changing Settings within the instant the add-ons are being written.

## Parked

none

## For the director

No interface change, so no HIG page applies. No `contracts/`, no Windows source: Mac gate only.

## Self-check

One invariant (yes); tests first in their own commit, compiled and seen red (yes); only own classes and source-text readers run, through `xlock.sh` (yes); no GCD, no timed waits, no map/filter/reduce/$0, MARK sections in the new type (yes); edge case parked, not built (yes); must-fail rows ASCII, each find once (yes); no wildcard rm, no stash (yes).
