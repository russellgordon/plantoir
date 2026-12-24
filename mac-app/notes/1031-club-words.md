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

## For the owner (unchanged; on `clubWords.staysClass`)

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

After the review, the teacher's copy also uses the contract's twins the Mac already uses: the re-date plan (5 sentences), pages sharing the last day, the class dates read back (6), the two askings for dates, dates recorded, planned and too far from today (3), no meeting on that day, no numbered pages to re-date, and nothing to add (2 places). Where Windows' own class sentence differs from the contract's, an ordinary course keeps Windows' sentence, letter for letter.

### Needs contract sentences

No twin exists on the Mac, so nothing was coined. Each still says "class" to a club.

- `Plantoir.Core/Assist/AssistWorkspace.cs`
  - "No class can be on or after {day} and also before {day}."
  - "No class in {course} Section {section} falls in that date range."
  - "{N} linked pages were left published because another class students can still see links to them."
  - "{course} Section {section} has {N} classes on {day} ... Say which one you mean."
  - "No page was named, and no dates were given to choose classes by."
  - "Every class already carries that date."
  - "“{page}” isn’t a class page, so it can’t anchor anything's date."
  - "No page in this section is linked from a class that carries a date."
  - "Those classes don’t link to anything, or they have no date themselves."
  - "Every page already matches its class."
  - "Brought {N} pages into date with the class that uses them..."
  - "Created {N} class pages in {place}, dated {day} to {day}..."
  - Progress: "Renaming the classes that come after…", "Adding the new classes…"
- `Plantoir.Core/Assist/SyncPlan.cs`: "the pages {N} classes link to"; "Bring {subject} into date with the class that uses them...".
- `Plantoir.Core/Assist/PublishPlan.cs`: "The section's front page would show “{class}” ({day}) as the most recent class...".
- `Plantoir.Core/Assist/DateAudit.cs`: 5 (no date, so it will not sort with the other classes; {N} classes share a day; the classes run out of order; no class that links to it falls near; No class links to).
- `Plantoir.Core/Assist/Timetable.cs`: "has no class meetings in that sheet"; "has no class meetings on or after {day}".
- `Plantoir.Core/Assist/TimetableMemory.cs`: 3 (another program is using this section’s class dates; the class dates could not be read, with and without Windows' words).
- `Plantoir.Mcp/PlantoirTools.cs`: "The next class page already exists." (the Mac says it to a club too); "Block {block}: {N} class meetings...".

### Has a contract sentence, not done

- `Plantoir.Mcp/PlantoirTools.cs`, `CheckSection`: "{N} visible pages are used only by classes students cannot see...". The contract's `linkedOnlyFromHiddenClasses` and its what-to-do line fit, but the tool answers in one string that the model and the teacher share. It has to answer in two copies first.
