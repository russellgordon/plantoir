# Windows: the question before a group's archives are deleted for good says why (#1002, rulings 272, 274.3 and 277)

Written 2026-12-27, by reading. **Written, not built: nothing here has been compiled or run.**
The words are `course-management.json` -> `deletingForGood`.

**The two reasons.** They are told apart where the size is checked, before anything is sent
(`UndoDoor.WhyNotTaken`, used by the door and by `NotTakenByTheRecycleBin`): no limit to read is
"does not use the Recycle Bin", a limit that is passed is "too big". What is sent and what is left
is decided exactly as before.

**The way to the window.** `GroupQuestion.Why`, then `GroupQuestion.Words` (null for one archive and for
archives kept online only), then `SidebarPane.TheTeacherChoseDeleteForGood`, the one dialog every
such question uses. Its buttons, order and focus are untouched.

**One archive and one backup (ruling 281.4).** They say why too: the door gives the reason with the file it did
not send (`UndoNotSent.Why`), each `Outcome` carries the question's `Words`, and their callers pass them to the
same dialog. A delete for good that Windows itself refused late counts as "does not use the Recycle Bin". Proof:
`vm-tools/guest/d27-281-one-archive-win-proof.json`; its rows 4, 8 and 12 stand for rows 3, 4 and 9 of the list below.

**Guidance, read 2026-12-27.** Apple, Alerts: "As much as possible, describe what happened, the
context in which it happened, and why."

**Owed.** The proof (`vm-tools/guest/d27-1002-why-undo-cannot-win-proof.json`, 10 must-fail rows), one look at
the dialog with each reason, a review.
