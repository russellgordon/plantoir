# #1002 e: Keep Both, Stop or Replace (Mac), and what Windows writes

Invariant: bringing in a reference course whose name is taken asks one question,
when the window's own button is pressed, with three answers that each do what
they say.

Started 03:43 on 2026-12-24, hard stop 07:23. From `origin/int/68-ninth-window`
(ce280ce0d).

## Premise

- 1002-d (the name) and 1002-f (the three-button question sheet, #1000's layout)
  are in the base. Nothing of this piece was.
- Rulings: Round 42 items 6 and 25 (the behaviour, the title, the sentence, the
  buttons); 82 (H13: asked on the button, nothing beside the code); 86 and 92
  (the question sheet with these rows). Every word was ruled; none was invented.

## HIG, read live 2026-12-24: Alerts

"If you want to encourage people to read an alert and not just automatically
press Return to dismiss it, avoid making any button the default button", and
"up to three buttons". The order Keep Both, Stop, Replace is the Finder's and the
approved drawing's (it departs from "Cancel buttons are typically on the leading
side of a row").

## What the Mac does

- `ReferenceCourseRule.takenName` decides; `ReferenceReplacer.question` composes;
  `ReplaceReferenceCourseAlert` shows; `ReferenceReplacer.Answer` (`keepBoth`,
  `replace(folderName:)`) is what each act is given. No answer: the act still
  refuses the clash, for a course that took the name after the question.
- The old "Replace It…" button, its sentence and its four rows are gone.
- `replaceRefusal` / `replaceProblem` / `validationProblem` hold why a replace did
  not happen; the button stays live, and the sentence goes at the next press or
  when the year, the group or the code changes.

## What Windows writes, row by row (all in `shared-rules.json` → `referenceCourses`)

**One question for all three doors.** `replacing.question` (rule, answers, 9
cases: run them all) and `replacing.wording`:

| On the sheet | Key |
|---|---|
| Title | `title`, `{course}` the shown code of the course ALREADY THERE, `{group}` its group as the sidebar names it (a made group's name, or the no-year group's) |
| Sentence | `message` |
| Row 1 | `alreadyThereLabel`: `alreadyThereValue` (`{sections}`, `{pages}`; never a size) |
| Row 2 | `keptOnLabel`: the day the folder was made, long style; no row when it cannot be read |
| Row 3 | `backedUpLabel`: `backedUpValue`, `{folder}` the folder of the course already there |
| Row 4 | `keepBothAddsLabel`: the name Keep Both gives (`keepBothAdds` in the cases) |
| Buttons | Windows: `confirmButton` (Primary), `keepBothButton` (Secondary), `stopButton` (Close). `FactsQuestion.OtherAction` is Keep Both, and `FactsQuestionDialog` already draws them so |
| Keys | No default button. Focus on Stop. Escape, and any close without an answer, is Stop, once |

**The three answers**

| | Folder | Shelf | Undo |
|---|---|---|---|
| Keep Both | a new folder: `ProposedFolderName` (`ICS3U-2025-2`); in Keep a Copy, the name in the box. `course_code` stays `ICS3U`; `reference_copy_number` from `ReferenceCourse.CopyNumberForAnArrival` for the PLACE it lands in | "ICS3U 2" beside the first, in the group chosen; the third is "ICS3U 3" | the door's ordinary one step, unchanged. Undo takes the new one away only |
| Stop | nothing made, no trail line | unchanged | no step |
| Replace | `ReferenceReplacer.Refusal` first, then the door makes the course under the OLD folder's staging name, then `Replace` | the new course in the old one's place and group; no copy number | one `replaceReferenceCourse` step; the backup stays |

Keep Both asks none of the replace refusals: it is made while the course already
there is previewing or open in Obsidian.

**Door 1, New Course** (`NewCourseDialog.cs` 479 to 490 and 1661 to 1674)
- `creating.codeCheck`: `ReferenceCreation.CourseCodeProblem` says nothing of the
  shelf any more (`ReferenceCreation.ShelfTrouble` goes from it); two cases now
  expect null with `asks: true`, and their `folderName` is Keep Both's.
- Create Reference Course: every other check first, then the question. The place
  is the Group picker's group, or the year.
- `ReferenceCreation.Prepare` takes the answer: Keep Both gives the number to
  `Prepared`, and `Finish` passes it to `MakeIntoAReferenceCourse(…, copyNumber)`.
  Replace claims the old folder's staging name; held elsewhere, it says
  `alreadyBeingReplaced`. No answer and a clash: today's refusal.
- A replace refusal is said where the dialog shows its validation, before setup runs.

**Door 2, Keep a Copy for Reference** (`SidebarPane.Reference.cs` 336 to 408)
- The shelf sentence goes from the dialog and no longer greys Keep a Copy. A bad
  folder name still does.
- `ReferenceCopier.KeepACopy` takes the copy number. Its replacing form asks the
  rule again and says `notTheCourseInTheWay` when the course has moved.

**Door 3, Import Courses for Reference** (`SidebarPane.Reference.cs` 560 to 654,
`ReferenceImport.ImportCourses` 319 to 346)
- Only when the sheet holds ONE course (`replacing.question.severalCourses`): its
  row says nothing and Import asks. Several: unchanged, sentence and all.
- The request carries the answer. Keep Both passes the number; its summary line
  says "ICS3U 2". After a replace the summary also says `replacedNote`.

WinUI shows one `ContentDialog` at a time: the asking dialog steps aside for the
question and comes back with every choice kept on Stop, and on a refused Replace.

**Also:** take `alreadyBeingReplaced` out of `NamedGapLedger` (`ReplaceWording`,
704), and the `ReferenceShelfTests` 878 exception. Red on Windows until then:
`ReferenceCreationTests` (the two `codeCheck` cases).

## The review's fixes, for Windows too

- At each press read the shelf and the folder names from the DISK. Gone since:
  nothing to ask, go on. Arrived since: ask.
- Replace answered, and the course in the way is not that very folder any more
  (gone, renamed, re-filed, or replaced by another window): make nothing, stay in
  the window, say `notTheCourseInTheWay`. All three doors, and again in the act.
- `replacedNote`'s `{group}` is the question's own group name, a renamed no-year
  group included. The made line after a Replace names a made group.
- #826's engine is only on `issue/826-replace-reference-win`; find the
  `NamedGapLedger` and `ReferenceShelfTests` entries by name, not by line.

## Set aside (not built)

- Another window lands a course of the same code after Keep Both is pressed and
  before the arrival (minutes, in the wizard): two courses could both be "ICS3U 2".
- A course with no school year read "…already exists in Reference Courses for
  Other."; it says "…in Reference Courses, in Other." since ruling 209.24J.

## Proof

- `ReferenceNameIsTakenTests` (new, 19): every contract case; each window for real,
  its own button then each answer, Return and Escape; one Undo step.
- Changed: `ReferenceReplacerTests`, `ReferenceCreationTests`, `QuestionKeysTests`,
  `FactsQuestionTests`, `OlderLayoutImportTests`, `NoBackupShowsASizeTests`.
- Must-fail rows, written and not run: `guest/mac-1002-e-keep-both-mustfail.json`.
- NOT done: a picture of the question. The picture tool found the window and could
  not take it, tried twice ("could not create image from window"), so nobody has looked at the
  three buttons drawn. The Help picture `replace-reference-course-1` awaits capture.
