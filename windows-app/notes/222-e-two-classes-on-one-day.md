# 222-E: two classes on one day are both published (ruling 222.4)

Written, not built: nothing here, the Mac's test included, has been compiled or run.

**Publish Class for a Date plans every class that has the date, on both computers.**

## Premise check

- `AssistWorkspace.ClassOn` refused two classes with "Say which one you mean."; its one caller was `PlantoirTools.PlanForDay`. Holds, at d44ede6c8.
- The Mac plans them all already (`AssistPublishPlanner.planPublishingClass`). No Mac code changes; its test reads the new cases.
- The record of classes kept at their date (#475) is made from `plan.NamedPages`, so it holds both as soon as both are named. No change was needed; a test now holds it, for a publish and for a day already published.

## What changed

- Contract: `class-planning.json`, `publishingAClassByItsDate`, five cases.
- `ClassOn` is `ClassesOn` and answers a list, in the section's order. A day with none is refused as before.
- `PlanForDay` hands them all to one `PlanPublish`, by file. A page both link to is listed once.
- The answer's words are not changed: "Published the class on 2026-09-14." is question 8 of the work file, with the owner.

## For the clerk

- Windows: `ClassPlanningContractTests`, `AssistTests`, `ClassFolderMembershipTests`, `ClassesDatedLaterAtDeployTests`, `ClubNounTests`, `ContractTests`, `SectionMenuServerTests`, `PublishTomorrowsClassTests`, `SameNamedClassPageTests`, `UndoWholeUnitAndByDateStepTests`.
- Mac: `ClassPlanningContractTests`.
- Must-fail rows: `vm-tools/guest/222-e-mustfail.json` (1 to 5 Windows, 6 Mac).
