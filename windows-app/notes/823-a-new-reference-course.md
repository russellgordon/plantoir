# 3c-1: New Reference Course… and the wizard's choice (#823 parts 1 to 3), Windows

Started 15:06 on 2026-12-23; hard stop 18:06. Branch `issue/823-a-new-reference-course-win` from `origin/dev` 7eb114a4c. VM A.

- Premise checked: `referenceCourses.creating` has 8, 7 and 4 cases as the brief says; nothing under `contracts/` changed.
- What was built is in `documentation/12-windows-app.md`, "A course made straight onto the shelf".
- HIG, read live: Toggles ("Use a toggle to help people choose between two opposing values"; "don't replace a checkbox with a switch"), Pop-up buttons ("Provide a useful default selection": this school year), Context menus ("Always make context menu items available in the main interface": the wizard's tick box). Microsoft, Toggle switch: "Use a checkbox when the user has to perform extra steps for changes to be effective".
- Left for later pieces: the Group picker and the placement written before the course is visible (3c-3, 3c-4); Replace beside a clash on the shelf (3c-5); zips (3c-2). A clash on the shelf is today's plain refusal.
- A course that could not be recorded as a step is not landed: the sentence is `couldNotBeMade`, as on the Mac.
- Proof, VM A. Red at 890e809f1: `ReferenceCreationTests` 16 of 16 failed. Green at 080ca7470 with its neighbours: 329 of 332, the two failures fixed in 4e7db38c9 (the writer scan's count; the lock after a Redo comes back with the window's read of the folder, as for any reference course), then 20 of 20. Window tests at 4e7db38c9: both of `NewReferenceCourseUiTests` passed; of `NewCourseWizardUiTests`, one failed at the app's launch (UI Automation timed out finding the window, before the wizard was opened). Run again on its own at 1f21148b4, it passed.
- After the review (finding 1): Cancel is greyed as soon as setup has ended (`NewCourseCreator.WhenSetupHasEnded`), and `ReferenceCreation.Finish` asks once more just before the course is put in place, so a Cancel pressed while it is being locked adds nothing. Tests: `ACancelAfterSetupHasEndedStillAddsNothing`, `CancelIsGreyedOnceSetupHasEnded`. Finding 2 (typing "chem" ticks the club box) is #1144, both platforms.
- **Written, not built:** the round after the review (2026-12-23, 16:52) has not been compiled or run; no Windows machine was free. Build it and run this branch's own classes before the gate.
