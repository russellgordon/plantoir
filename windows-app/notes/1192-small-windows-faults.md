# Three small Windows faults: #1192, #1187, #1189 (2026-12-25)

- **#1192.** Class Dates opened from the assistant's Add Dates… button says why it is asked for, as on the Mac (ruling 225.4). The window tells the reason from the line its card stands under (`ClassDatesDialogWords.ReasonFor`), in the contract's `datesTo…` sentences. Asked only what is on file, it says nothing: the Mac has a sentence there ("Nothing on file says when … meets.") that is in no contract.
- **#1187.** A page that is not UTF-8 is left alone, as on the Mac. `Models/PageToRewrite.cs` gives no text for one (UTF-16 included, with its mark or without).
  - A plan leaves the page out and the rest is done: `AssistWorkspace.ReadPlanned` and `LinkGraph.Build` give no page for it, as the Mac's `AssistSectionGraph.read` does. So Publish, Hide, a whole unit, Re-date, Roll Over, Bring Pages into Date, Start of the Year and the links checklist never name it, and the sheets do not list it. Asked for by name, it is a name that finds no page. A class left out of a re-date keeps its place in the count, so the classes after it get their own days.
  - Show on Front Page is not offered for an old front page. Curriculum mentions are refused at the plan, before a copy is saved.
  - Make Room names a class it would have renamed or dated, the word for a unit refuses before anything moves, and a page only followed for its links is passed over.
  - `UndoActionStep.ReadText` still refuses a page that became unreadable after the plan was made.
- Not changed, because the page itself is not rewritten: the copies. Duplicate (`AssistWorkspace.cs` `PlanDuplicateClass`, `AssistWorkspace.MenuDuplicate.cs`) and a page copied from another course (`CoursePageCopy.cs`, twice) still put a placeholder in the copy. A new section's copy keeps the page's own bytes.
- **#1189.** The two Help links open `/help/windows/`. `website/build.py` refuses a site without those two pages.
