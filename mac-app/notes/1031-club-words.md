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

## Windows: written, not built

Every contract sentence above has its Windows half except `linkedOnlyFromHiddenClasses` and its what-to-do line: Windows' section check says a sentence of its own (`PlantoirTools.cs`, "used only by classes students cannot see").

`SidebarPane.xaml.cs`, one hunk: the restore question is given the course's noun.

Remaining, sentences of Windows' own with no contract key, read but not changed. Whether each reaches a teacher or only the model has not been settled:

- `Plantoir.Core/Assist/AssistWorkspace.cs`: no class on or after, no class in that range, another class still links to it, several classes on a day, its classes run, no class pages in a unit or to re-date, already carries that date, the page-date sync answers, no timetable, those classes already exist, Created N class pages.
- `ReDatePlan.cs`, `SyncPlan.cs`, `PublishPlan.cs` (most recent class), `DateAudit.cs`, `Timetable.cs`, `TimetableMemory.cs` (class dates), `NewClassesPlan.cs` (several sharing the last day).
- `Plantoir.Mcp/PlantoirTools.cs`: the section check, class dates recorded or read back, a day that cannot be a class date.
