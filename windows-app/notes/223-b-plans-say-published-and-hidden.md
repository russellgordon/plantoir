# 223-B: a plan says published and hidden, an answer counts the classes, a backup is named by when it was made (rulings 223.3, 223.12, 223.13)

Both platforms. The Mac half is built and tested; **the Windows half is written, not built**.

**What an assistant says about publishing, hiding and a backup uses the teacher's words: published, hidden, how many, and when the backup was made.**

## Premise check (tree at def7ca5f2)

- 222-E is in: `PlantoirTools.PlanForDay` plans every class of the day, so 223.13 has a count to say.
- Every old sentence was still in both apps, in the places the work file names (moved by a few lines). None was already so. Windows has no twin of the start-of-year sentence: it stays the Mac's alone.

## What changed

- Contract: eleven new sentences in `assist-wording.json` and `planNothingWouldChange` changed; two `staysClass` reasons, because a club has no units.
- 223.12: a plan's first line, a whole unit's two lines and the line for nothing to do each come from one member. The Mac's `verb` is left for its one other reader, the change's own name in the undo history ("unpublished …").
- 223.13: the count is of the day's classes this answer changed: never a page they link to, nor a class that was already published. One or none keeps today's sentence. Windows carries it as `AssistResult.NamedPagesChanged`.
- 223.3: both sentences are filled through `SharedMediaWording`, as ruling 211.23's are, so a name that holds no date reads "made at a time that could not be read".

## For the clerk

- Windows classes: `ContractTests`, `AssistTests`, `AssistPlanParityTests`, `ToolAnswerTests`, `DeclinedPagesAreNamedTests`, `ClassesDatedLaterAtDeployTests`, `ClubNounTests`, `SmallBackupSentenceTests`, `SectionRestoreTests`, `PublishTomorrowsClassTests`, `PlanTableTests`, `ClassPlanningContractTests`, `FollowingLinksContractTests`, `CurriculumPredicateTests`.
- Must-fail rows: `vm-tools/guest/223-b-mustfail.json` (1 to 11 Windows, 12 to 21 Mac).

## Left as it is

- "Worked out what unpublishing Unit 4 would do." and "Unit 4 was unpublished.": no ruling gives their words.
- "Pages only they use come down too", every phrase a teacher may type, and the names of the tools.
