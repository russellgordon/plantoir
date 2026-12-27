# No change without its backup: the Windows follow-up (rulings 223.1, 223.2 and 224.G4; packet 223-A)

**On a PC every place the contract's `places` lists says the ruled message when the backup saved first could not be made, an assistant's Roll Over included, and nothing is changed.** Written 2026-12-24 on the tree's 66308f2fe. No machine: written, not built.

## Premise check, by reading

Windows already stopped at every one of them. In each, the backup comes before the step, the pages and the records, and its failure throws:

| Place | Method |
|---|---|
| Publish Pages, Hide Pages, Publish Class for a Date | `AssistWorkspace.Apply` |
| The same for a whole unit | `ApplyWholeUnit` |
| Re-date Classes, Roll Over (menu and assistant) | `ApplyReDate` |
| Roll Over from the menu, dates already right | `BackUpBeforeARolloverFromTheMenu` |
| Make Room | `ApplyInsertClasses` |
| Add Class | `ApplyAddClasses` |
| Duplicate, from the menu | `ApplyMenuDuplicate` |
| Curriculum mentions | `ApplyCurriculumMentions` |

Only the words of an assistant's Roll Over were wrong: "no dates were changed".

## What changed

- `ApplyReDate`: a rollover ends with "nothing was changed", whoever asked. Both of an assistant's ways in (`roll_over_section`, and `re_date_classes` with a website) go through it. An ordinary re-date keeps "no dates were changed". A held record or page keeps its own words.
- `BackupStoppedTests.EachPlaceSaysTheRuledMessage` honours `appliesOn` and replays the eleven rows that apply here, from the menu and from an assistant where both can ask. It asserts that the one row left out is `duplicateAClassFromAnAssistant`.
- `RollOverFromTheMenuTests.WithNoCopyAnAssistantRollsNothingOver`: both tools, the exact words, the class page and the website's record untouched.

No new words. Nothing for the Mac to copy.

## Not touched

An assistant's Duplicate on a PC says "nothing was moved" until follow-up 6 of ruling 224 is answered.

## Set aside

- No longer set aside: at Deploy's question about later classes, the ticked classes are recorded as kept (`LaterClassesKept.KeepAtDeploy`) only once the deploy goes ahead, after the unticked ones are hidden. If that hide's backup fails, nothing is recorded, and the message has Try Again and Cancel. The Mac does the same.
- An assistant's Roll Over with every date already right makes no backup, so there is none to fail. The same on the Mac; before the owner.

## Owed

`vm-tools/guest/223-a-win-proof.json`: 9 classes and 4 must-fail rows (`223-a-win-mustfail.json`), none run.
