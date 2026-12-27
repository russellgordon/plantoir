**Invariant: a front page left refused, by Done or by an assistant, is changed at the section's next preview or deploy, a scheduled one included, with nothing said, and only while it still shows the class it was refused with: on Windows, as on the Mac.**

# #1175, piece F: the Windows half of rulings 227.5, 230.1 and 230.2

Written, not built. No Windows machine was used: nothing here has been compiled or run, and no must-fail row has been run.

Contract: `class-planning.json`, `whenItCannotFollow.afterDone` (nine cases); `file-formats.json`, `frontPageLeftBehind`; `course-management.json`, `filesOutsideTheSection`; the trail event `changed a front page left behind`. Nothing was changed in it.

## What was built

- **The record:** `FrontPageLeftBehind`, in the course's `.publish_state`. It is no Undo step, and it never makes a course folder that has gone.
- **Who writes it:** an assistant's refusal, as it is said (`AssistWorkspace.Remember`); a sheet at Done, Escape or its window closing (`SectionVerbDialog.LeaveTheFrontPage`, `StartOfYearDialog`). Get Ready's workspace runs as `LocalWindow`, as an assistant's does, so `AnswersASheet` tells the two apart.
- **Who changes the front page:** `AssistWorkspace.ChangeTheFrontPageLeftBehind`. The class is decided again by the rule, and nothing is written unless the class shown is the one it was refused with.

| Where | When |
|---|---|
| Preview | Before the question about today's class |
| Deploy | After the question about later classes and any hide, before anything asks what there is to build |
| A scheduled deploy | Once it is sure to deploy, before its wrapper runs; refused again, it deploys as it is |
| Rebuild Preview, or an assistant asked for a preview | Before the start takes the section |
| An assistant's own server | In `Deploy` and `RebuildPreview`, once the section is claimed |

- **Preview Again**, in Course Settings and in the folder problems dialog, is pressed by the teacher, so it looks too.
- **A preview Plantoir starts by itself** after a change does not look, nor does Make the Map. `RebuildPreviewAskedForInApp` and `ShowPreviewAskedForInApp` are the ways that do.
- **Undo:** Edit ▸ Undo of a step that moves the front page forgets the record. Cancel over a deploy does not: that hide had no Done, so what is remembered is an earlier change's. An outside assistant's "undo that" forgets it too, and re-derives a front page the window changed since.
- **From Done on, the course's record decides for the window's own menu too** (`SectionVerbs.TheFrontPageWasLeftAtDone`, sent with the next call), so it forgets the refusal whoever puts the front page right. Nothing waits for a menu command: Rebuild Preview is one, and would wait for itself.
- **Nothing here stops a preview or a deploy:** every error is caught. An assistant's rebuild that changed the front page leaves out "No content was changed."
- **An assistant's own memory** of a refusal lasts only as long as the record, so a class the teacher chooses afterwards is left alone.

## Not changed

- `RollOverLastStep.RecordAt`: the record is no part of a rollover's step, as the Not Today record is not.

## Proof

`vm-tools/guest/1175-f-win-proof.json` and its must-fail rows. The reader of the contract's cases is `FrontPageLeftBehindTests.EveryCaseEndsAsTheContractSays`.
