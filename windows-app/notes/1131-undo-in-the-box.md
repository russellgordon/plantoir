# #1131, Windows: Undo and Redo inside a settings box

Base `454051a70`. One change to the product, at the end of this note; the rest is tests.

What a settings box shows after its own Undo or Redo is what the setting holds and what is written. Windows already held this: `FollowTypedField` follows `TextChanged`, which an Undo in the box raises too, and `FollowTheEdit` reads the box again when it is left. The window tests passed on their first run (VM B, 2026-12-23), so they are pins, not fixes.

- `CourseSettingsAutosaveUiTests`, each over Course name, School name and a section's web address: Ctrl+Z; Ctrl+Z then Ctrl+Y; Ctrl+Z back to the stored text (bytes unchanged, no step). These two over the footer as well: Ctrl+Z then quit; Ctrl+Z then close one of two windows.
- `NewCourseWizardUiTests.ANameUndoneInTheBoxIsTheNameTheCourseHas`.
- Windows has no Quit command: closing the last window quits.
- Two steps of a box's own Undo are made by moving the caret left and right between them (`TypeInTwoSteps`), not by a wait. Each test sees that one Ctrl+Z takes the second part away alone.
- The footer is also written after a pause of 2 seconds, so a quick edit there makes one step or more, by the speed of the machine. Its own two tests wait for each write in the file and count the steps from those (review, L3). That an edit in the footer undone before the pause writes nothing has no window test.
- An Undo in a box nothing was typed in takes back nothing typed in the box left before it: footer then Course name, and the reverse (review, M1, the mac's fault).
- `ClubSettingsUiTests.TheShortLabelsOwnUndoGivesTheEarlierTextBack` also presses Ctrl+Y on a label longer than 12 (review, L4).

Must-fail, on `WhatABoxShowsAfterItsOwnUndoIsWhatIsKept`:

1. `TextChanged` ignores a text no longer than the setting, and the box is not read when it is left: red ("Functionsab", not "Functionsa").
2. Only the reading when the box is left is taken out: still green. `TextChanged` alone has the text by then, so the tests do not pin that second reading.

## A box that was left (product code changed)

Before: back in a box that had been left, Ctrl+Z took the typing back although it was already a step of the working folder's Undo. Seen red for Course name, the footer and a section's web address (each box showed the stored text again, "Functions" for "Functionsab").

Now `CourseSettingsView.ForgetTheTypingOnceLeft` clears the box's own history (`ClearUndoRedoHistory`) when the keyboard goes from it to anything else on the page, and once more as it comes back from there (a box left by way of a menu, or given text by Plantoir meanwhile). A menu, anything else drawn over the page and another app in front are not the box left: `ABoxKeepsItsOwnUndoThroughTheEditMenuAndAnotherApp`.

- Every box followed by `FollowTypedField` has it, the short label's included. New Course does not use it and is unchanged.
- The emoji box of the section shown has it too (`AnEmojiBoxOnceLeftHasNoTypingToTakeBack`). New Course's emoji box, the same `FormBuilders.EmojiChoiceField`, is unchanged.
- A box already off the page (no `XamlRoot`) is not asked where the keyboard is (review, W1).

## A failure not explained

`ADomainThatCannotBeAnAddressIsNeverWrittenHoweverTheEditEnds` failed once on 2026-12-23 (VM B, `1f8faab6b`): the course's page shown again had "nowhere" in the web address. It did not come back in 19 runs. The test now looks in the file first, then waits for the box, and says what each held.
