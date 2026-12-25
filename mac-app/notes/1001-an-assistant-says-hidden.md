# 1001: after a hide an assistant says "hidden" and "hid" (packet 225-M, ruling 225.G1)

Both platforms; the contract commit is f1f0e2e3d. Windows is WRITTEN, NOT BUILT. Base: `issue/1151-hidden-said-once` 37a76e94a.

**Invariant: after a hide, and after undoing one, an assistant says "hidden" and "hid", and a class that could not be duplicated "copied".**

## Premise check

222-I changed the plan, the note and the answers about NEW pages ("a hidden page"). It left these three, on both platforms. A Mac already said "nothing was copied" (`duplicateAClassFromAnAssistant`, 224.G4).

## What changed

| Sentence | Mac | Windows |
|---|---|---|
| "Unit 4 was hidden." | `AssistToolRunner.swift`, the whole unit | `AssistWorkspace.ApplyWholeUnit` |
| "Earlier, you hid Unit 4. ..." | `AssistWording.whatYouDid(publishing:)`, used for a whole unit and by `AssistPublishPlanner.change` for pages | `PublishPlan.WhatYouDid`, used by `Apply` and `ApplyWholeUnit`; the label still names the course and section |
| "ICS3U could not be backed up, so nothing was copied." | already said | `ApplyDuplicateClass`; Make Room keeps "nothing was moved" |

The other two answers to an undo (part way, and not at all) take the same clause, so they say "hid" too. Contract: `assist-wording.json` `placeholders.change`; `course-management.json` `duplicateAClassFromAnAssistant` loses `appliesOn`.

`AssistPublishPlan.verb` is gone: making "unpublished" was its only use, and "hide" + "ed" is no word. On Windows the word is on `PublishPlan`, since every public member of `AssistWording` must be a key of the contract.

Not touched: tool names and descriptions, words a teacher may type, `%%` text in a new class page.

## Guidance

- Apple, Writing: "Create a list of common terms, and reference that list to keep your language consistent."
- Microsoft Writing Style Guide, Use simple words, concise sentences: "Use one term consistently to represent one concept."

## Joining 224-E

`BackupStoppedTests.cs` will conflict: 224-E's `TheMacsPlaces` keeps only `"classDatesFromAnAssistant"`, and the last line stays `Assert.Equal(TheMacsPlaces, notOnWindows)`. In `course-management.json` keep 224-E's two new rows and this branch's `duplicateAClassFromAnAssistant` without `appliesOn`.

## Runs (this Mac)

- Red, the new tests on the old code: the four sentences and the contract example (5 tests). `testUndoingAPublishStillSaysPublished` passed there, as it should: it guards the word that does not change.
- Green, 7 classes: 183 tests, 0 failures.
- Must-fail rows 1 to 6: all red.

## Must-fail rows

Mac: `vm-tools/guest/225-m-mustfail.json`, 6 rows. Windows: `vm-tools/guest/225-m-win-mustfail.json`, 6 rows, run by `225-m-win-proof.json` (10 classes). Broken: "was unpublished", "you hidden", "you unpublished", "hideed", a publish said to be a hide, and the old contract example (Mac) or "nothing was moved" for Duplicate (Windows).

## Set aside

None.
