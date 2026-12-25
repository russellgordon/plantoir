# #1068, packet 225-K: Deploy offers Try Again (rulings 225.10 and 226.1)

Started 00:05, 2026-12-25, hard stop 02:05. Branch from `origin/issue/1068-another-programs-version-is-said` a203f1618 (223-F with 224-A).

**Invariant: when a class unticked at Deploy could not be hidden, the deploy waits: Try Again hides the same classes and goes on with the deploy, and Cancel ends both with nothing hidden and nothing deployed.** And: nothing said at Deploy says "ticked" of a class the teacher unticked.

## What Windows builds (225-L), from this branch's contract commit

`contracts/shared-rules.json`:

| Key | To do on Windows |
|---|---|
| `classesDatedLater.answers` | The stop's own message (backup, page, another change) with Try Again and Cancel in place of the dialog with Done, in a loop round the hide. The same classes each time. The ticked ones are recorded as kept only after the hide has worked, and never after Cancel. One activity line, at the last answer |
| `classesDatedLater.theDayAsked` | Whether the classes are hidden afterwards is judged by the day the question was put |
| `undo.savesOfSeveralPages.wording.classesYouUnticked` | "The {nouns} you unticked", which `severalHidden` makes "The classes you unticked were not hidden." |
| `undo.savesOfSeveralPages.whatCases` (5 new, `from` is `deploy`, `noun` when a club) | What the title names at Deploy. A whole unit and one class are named as before |
| `undo.savesOfSeveralPages.anotherChange.cases` (1 new) | "The classes you unticked could not be hidden because …" |
| `undo.savesOfSeveralPages.whenPuttingBackFails.wording.onlySomeUntickedHidden` | "Only some of the {nouns} you unticked were hidden." |
| `….whenPuttingBackFails.titleCases` (5 new, `untickedAtDeploy`) | The table's title at Deploy; the banner's too |

Red on Windows until 225-L: `SaveThatStoppedTests` (the wording's keys, `whatCases`) and `ChangeLeftPartWayTests` (the wording's keys, `titleCases`). Hide Pages keeps "ticked" on both.
