# Roll Over: "last year" becomes "old" (rulings 164, 165, 189; #957)

- The words are section C of prototype page six, C1 to C21, copied exactly. On the Mac most came with #957's branch; this branch adds C7, C8, C11, C13, C14 and C15 and the name in the Edit menu, "Undo Roll Over" and "Redo Roll Over".
- C7, C8, C13, C14 and C15 name no file. The kept record is still a file, and the activity trail line still names it.
- The trail line after an Undo's website question follows the menu's title: "Undo Roll Over: the new website …".
- Windows here changes only what #957's Windows branch does not: the same six sentences and the menu's name. The other sentences are on that branch. WRITTEN, NOT BUILT. `RolloverStartedANewWebsite`, its menu forms and `RolloverCouldNotStartANewWebsite` keep their parameter, now unused, so no caller changes here.
- The Help pages quote none of these sentences.
- #958's sentence (`rolloverCouldNotUpdateThePublishedPagesRecord`) says "the old record of published pages" (ruling 196). No Windows file here holds it: on the Windows branches the one literal is in `Plantoir.Core/Assist/AssistWording.RollOver.cs`; their tests read it from the contract by its key.

## The night of 2026-12-23
- Two club forms (ruling 201): `rolloverWebsiteQuestionForAMeeting` and `menuRollOverKeepWebsiteLineForAMeeting`, in the sheet and, for the question, in what an assistant shows the teacher; the model still reads the ordinary question (#267).
- The one Undo entry is "rolled the section over" (rulings 164, 189).
- The phrase a teacher SAYS, "roll this section over to a new year", and the tool descriptions that quote it are unchanged: they are matched, not shown.
- `ClubNounTests` now takes "Meetings ▸" and "club" as a club's words: `rollOverDomainNeedsTheMenuForAMeeting` was right, and the check read only a small-letter "meeting".
