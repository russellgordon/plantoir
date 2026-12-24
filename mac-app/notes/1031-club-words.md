# 1031: a club's word in the sentences left over

## Premise check

- There is no noun table and no noun placeholder in the contract. Since #267 and #1027 the rule is twin keys: a sentence that says class has a twin written out in full under the same key with `ForAMeeting` on the end. This piece follows it and records it in `shared-rules.json`, `clubWords`.
- The Mac picks with `ClassNoun` (`ClassPageNaming.swift`), Windows with `ClassPageSchemes.Say` (`ClassPageNaming.cs`).
- What the assistant's model reads stays the class form byte for byte. Only the teacher's copy changes.

## Rulings (2026-12-12-RULINGS-pm.md)

- Line 199: "The title follows the course's own class word ("Undo Add Meeting"); several classes added at once by the assistant: "Undo Add Classes" ("Undo Add Meetings")."
- Line 300, no. 2: "A class left ticked is not asked about again unless its date changes." (a meeting: the same pattern).
- Line 598, no. 201: "Which address should the new club use?" and "The new club's pages replace the old ones there."; never "year" for a club.

## Changed, by contract key (each has its twin beside it)

- `assist-wording.json`: the 18 keys beginning `linkedOnlyFromHiddenClasses`, `nothingToAddEveryClassExists`, `theClassesThisDeployCarries`, `couldBeWellAfterTheClass`, `partWay...` (7), `undone...` (5), `trailChoseToAddTheNextClass`.
- `shared-rules.json`: `copyingAPageBetweenCourses.wording` (4), `linksChecklist.wording` (6), `courseSettingsWording.sectionPreview...` (3), `specialNames.lastPerSectionFolderBlocked.reason`, `specialNames.renameUnitWord.rowCaptionNumbered`, `specialFoldersHelp.rows[0].why`, `wizard.clubToggle.settingsRows.pageNaming`, `siteHealth.checks[1]` (2), `activityTrail.mustRecord` (14), `previewStartPage.cases[8].trail`, `pagesDatedByTheBuild.trailLine.shape`.
- `course-management.json`: `restoreOneSection.questionRows[2].value`, `wording.namingChanged`.
- `PLANTOIR_DATED` carries `"noun": "meeting"` for a club only. A line without it is an ordinary course's.

## Keeps "class", with the reason

- Plan summaries such as "The next class page already exists.": the model's copy, held equal by #1027's test; the card is what the teacher sees.
- Whole-unit sentences: a numbered club has no units, so it never meets them.
- "class website": the product's name for any site it builds. Credential wording: the same.
- The build's own progress lines, file, folder, tool and JSON names, and the tools' descriptions (read by the model).
- The wizard's starting points for an ordinary course. Help is not in this piece.

## For the owner (ruled 2026-12-24 as 221.13 to 221.15 and built: `221-f-last-club-words.md`)

1. `specialNames.classFolderBlocked.reason`: "“All Classes” holds your class pages and lessons...". Mechanical: "“All Classes” holds your meeting pages and lessons...", but a club's folder is All Meetings.
2. `linksChecklist.wording.datedAsTheFirstClass`: "will have the date of {name}, the first class of the year". Mechanical: "...the first meeting of the year"; ruling 201 never says year for a club.
3. `courseSettingsWording.printingBlankClassNumber`: "Class #". Mechanical: "Meeting #". It is also printed on students' paper (`printablePages.words.blankClassNumber`), so both change or neither.

## Set aside

- The section preview's sample line "Start with Week 2, Day 1" has the wrong shape for a club, which has no days.

- In the New Course wizard the Mac follows the word chosen for a club; Windows always says meeting.
- A club whose class folder is named All Classes, or whose word was changed later.
- The build's console lines ("date of the class it shows", "Dated N pages from the first class") stay in the class form.

## Help

The locked part of a club's settings is Meeting Pages on the Mac, or Class Pages where the club calls a meeting a class. Both names are in `help/controls.json`; `club.md` and `course-settings.md` give both.

## Windows: written, not built

`SidebarPane.xaml.cs`, one hunk: the restore question is given the course's noun.

After the review, the teacher's copy also uses the contract's twins the Mac already uses: the re-date plan (5 sentences), pages sharing the last day, the class dates read back (6), the two askings for dates, dates recorded, planned and too far from today (3), no meeting on that day, no numbered pages to re-date, and nothing to add (the card; the write's own answer is the model's). Where Windows' own class sentence differs from the contract's, an ordinary course keeps Windows' sentence, letter for letter.

### Done, from the Mac's sentences

- `Plantoir.Mcp/PlantoirTools.cs`, `CheckSection`: `linkedOnlyFromHiddenClasses` and `linkedOnlyFromHiddenClassesWhatToDo`, in the course's word. Every course now reads the Mac's sentence and the what-to-do line, which Windows lacked. The tool answers in two copies: the model's is the class form.
- `AssistWorkspace.cs`, linked pages left visible: the card already said the Mac's line, page by page ("“X” still links to it."). The second sentence, with a count and the word class, was shown by nothing and is gone.
- `AssistWorkspace.cs`, a publish that names nothing: a club's teacher reads the Mac's "No pages and no dates were given, so there is nothing to change.". The model and an ordinary course keep Windows' sentence, letter for letter. The Mac says it inline (`AssistToolRefusal.nothingNamed`); it is in no contract.
- `AssistWorkspace.cs`, a roll over whose dates are already right: `everyPageIsAlreadyOnItsDay`, in every course. Only `roll_over_section` reaches it, so only an outside assistant reads it.

### Stays "class": no teacher reads it in Plantoir's window

The rule is #267's: what an assistant's model reads is the class form in every course; only the teacher's copy takes the course's word.

- Tools offered only to an outside assistant (15):
  - `sync_page_dates`, `AssistWorkspace.cs`: "“{page}” isn’t a class page, so it can’t anchor anything's date."; "No page in this section is linked from a class that carries a date."; "Those classes don’t link to anything, or they have no date themselves."; "Every page already matches its class."; "Brought {N} pages into date with the class that uses them...".
  - `sync_page_dates`, `SyncPlan.cs`: "the pages {N} classes link to"; "Bring {subject} into date with the class that uses them...".
  - `roll_over_section`, `DateAudit.cs`: 5 (no date, so it will not sort with the other classes; {N} classes share a day; the classes run out of order; no class that links to it falls near; No class links to).
  - `read_timetable`, `Timetable.cs`: "has no class meetings in that sheet"; "has no class meetings on or after {day}". `PlantoirTools.cs`: "Block {block}: {N} class meetings...".
- The model's half of an answer whose teacher's half has no class word (2), `AssistWorkspace.cs`: "Created {N} class pages in {place}, dated {day} to {day}..."; "Nothing to add — those classes already exist.".
- Written but shown by nothing (4): "No class in {course} Section {section} falls in that date range." (`AssistWorkspace.cs`; `PublishPlan.Problems` has no reader); "The section's front page would show “{class}” ({day}) as the most recent class..." (`PublishPlan.cs`; `IndexChange.Describe` has no caller); progress "Renaming the classes that come after…" and "Adding the new classes…" (`AssistWorkspace.cs`; no caller passes a progress reporter).

### Read in Plantoir's window, no Mac twin

Differences between the platforms, for the director. Each still says "class" to a club.

| Windows sentence | File | On the Mac |
|---|---|---|
| "No class can be on or after {day} and also before {day}." | `AssistWorkspace.cs` | Not refused: the plan says nothing would change. |
| "{course} Section {section} has {N} classes on {day} ... Say which one you mean." | `AssistWorkspace.cs`, `ClassOn` | Not asked: every class on that day is published (`planPublishingClass`). |
| "another program, such as a syncing service, is using this section’s class dates. Try again in a moment." | `TimetableMemory.cs` | Cannot happen: the Mac has no such file lock. |
| "this section’s class dates could not be read. Windows said: ..." | `TimetableMemory.cs` | None for a refused read. `classDatesOnFileUnreadable` is about contents that cannot be read as dates. |
| "this section’s class dates could not be read." | `TimetableMemory.cs` | The same. |
| "The next class page already exists." | `PlantoirTools.cs` | The Mac says the same words to a club; its card is in the course's word. |
