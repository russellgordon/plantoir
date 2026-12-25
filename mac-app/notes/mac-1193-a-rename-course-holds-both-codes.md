# #1193, Mac half: a Rename Course holds both its codes

Branch `issue/1193-redo-of-rename-course-greyed`, from 920f54b6e. Contract: eleven `undo.holdCases` rows with `renamedFrom`.

- The step's course is the NEW code. Once the rename is undone the course is under the OLD one, so Redo stayed live while the old code was built or deployed, and was then refused.
- `UndoStepLease.of` adds the whole course under each code of the step's own folder move (`BuildOutputLocation.codesOfARename`). Nothing new is written in a step.
- The menu's answer, the move (all or none), launch recovery and a website's recovery all read that one list, so none of them changed.
