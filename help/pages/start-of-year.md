---
id: start-of-year
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/Section/StartOfYearSheet.swift
- mac-app/QuartzTeachers/Models/StartOfYear/StartOfYearWording.swift
- mac-app/QuartzTeachers/Models/SubjectMenuRules.swift
- contracts/shared-rules.json
- contracts/class-planning.json
- mac-app/QuartzTeachers/Models/FrontPageStillShows.swift
- mac-app/QuartzTeachers/Models/FrontPageLeftBehind.swift
- mac-app/QuartzTeachers/Models/StartOfYear/StartOfYearPreparation.swift
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- start of the year
- start of year
- start of the school year
- new school year
- new year
- new semester
- rollover
- hide last year
- last year's classes
- draft
- hide later classes
- hidden
- reuse a course
description: Get Ready for the Start of the Year hides every class after the first, with the pages students do not need yet.
---
Get Ready for the Start of the Year takes a section back to its first class. Every later class is hidden from students, and so are the pages they will not need until later. To hide a page, Plantoir sets its publish line to `false`. See [Which classes see a page](page:page-settings).

Use it on a course you have taught before, when a new group of students should start with the first class only.

## What is hidden, and what stays

Hidden:

- every numbered class after the first;
- pages that are first used by a later class;
- pages that nothing students can still see links to.

Staying as they are:

- the first numbered class, and the pages it links to;
- Key Links, and every page it lists;
- the rest, in the {{sheet}}'s words:

{{say:shared-rules#startOfYear.wording.staysEverythingElse}}

It only hides pages. It publishes nothing, and it changes no dates. To move the classes onto the new class dates and settle the website's address, see [Roll over to a new class](page:roll-over). To move the dates only, see [Move classes when the schedule changes](page:redate).

## Steps

1. In the sidebar, select the section.
2. Choose {{menu:getReadyForStartOfYear}} from the menu bar. A {{sheet}} opens.
3. Read the lists. The first holds the classes that will be hidden. The second holds the other pages that will be hidden. The {{control:whyColumn}} column gives the reason for each page. A fold-down list shows the pages that stay as they are.

{{picture:start-of-year-1}}
alt: The {{sheet}} for getting a section ready, with the pages that will be hidden, the Why column, and the button that hides them.

4. Read any warning on the {{sheet}}. It warns you when classes dated before today will be hidden, because students lose them at the next deploy. It warns you when the section is set to deploy on its own. It also warns you when the first class is hidden itself. A fold-down list names links that will lead to pages students cannot see yet.
5. Press {{control:putTheseIntoDraft}}. Plantoir makes a new backup of the course first. If it cannot, nothing is changed. To change nothing yourself, press {{control:cancel}}.
6. Read the answer, then press {{control:done}}.
7. Preview the section and look it over. Then deploy it. Students see no change until the section is deployed.

## Publishing after this

From now on, each class you publish needs the pages it uses published with it. {{menu:publishPages}} and {{menu:publishClassForDate}} do that for you. Publishing a class by changing its page in Obsidian does not, and leaves it with links students cannot follow.

## Undo it

To take this back, choose {{menu:editUndo}}. The pages go back to how they were.

Undo does not change a website that is already deployed. See [Undo and redo](page:undo).

The backup made before the change is another way back. See [Back up a course and restore it](page:backups).

## If it does not work

- **The {{sheet}} says the section has no numbered class yet.** There is no first class to keep, and nothing is changed.
- **The {{sheet}} says there is nothing to do.** Every later class is already hidden.
- **The {{sheet}} says the course is being deployed.** Nothing is changed. Try again when the deploy has finished.
- **The list changed while you were reading it.** Nothing is changed, and the {{sheet}} shows the list as it now stands. Read it again.
- **A message says the section is only partly ready for the start of the year.** Some pages are hidden and some are not. Choose {{control:changeLeftPartWayFinish}} to hide the rest. Choose {{control:changeLeftPartWayPutBack}} to put every page back as it was. If you choose {{control:changeLeftPartWayNotNow}}, both buttons stay at the top of the section, and Plantoir keeps trying to put everything back.
{{mac}}
- **An alert says which class the section's front page still shows.** The pages were hidden, and they stay hidden. Only the front page could not be changed. The alert's title names the class the front page shows.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.title ; class = Unit 3, Day 1}}
  Under the title is the reason. When the front page is locked, the alert says what to do.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.madeReady.locked.mac ; course = ICS3U ; section = 1}}
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.steps.locked.mac}}
  When the front page is read-only, the alert says how to change that.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.madeReady.readOnly ; course = ICS3U ; section = 1}}
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.steps.readOnly.mac}}
  For any other reason, the alert says this, and then gives the likely cause.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.madeReady.anyOther ; course = ICS3U ; section = 1}}
  {{say:class-planning#todaysClassOnTheFrontPage.wording.couldNotSaveCause}}
  When the front page is locked or read-only, follow the alert's steps first. Otherwise, wait until the other program has finished with the page. Then press {{control:frontPageStillShowsTryAgain}}. It changes the front page only. No page is hidden again, and {{menu:editUndo}} still takes the whole change back as one. If the front page still cannot be changed, the alert comes back.
  {{control:frontPageStillShowsDone}} closes the alert and leaves the front page as it is for now. Plantoir tries again the next time you preview or deploy the section, unless you have put another class there yourself. The {{sheet}} stays open, with its answer to read.
{{/mac}}

{{windows}}
- **The dialog says which class the section's front page still shows.** The pages were hidden, and they stay hidden. Only the front page could not be changed. The dialog's title names the class the front page shows.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.title ; class = Unit 3, Day 1}}
  Under the title is the reason. When the front page is read-only, the dialog says how to change that.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.madeReady.readOnly ; course = ICS3U ; section = 1}}
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.steps.readOnly.windows}}
  For any other reason, the dialog says this, and then gives the likely cause.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.madeReady.anyOther ; course = ICS3U ; section = 1}}
  {{say:class-planning#todaysClassOnTheFrontPage.wording.couldNotSaveCause}}
  When the front page is read-only, follow the dialog's steps first. Otherwise, wait until the other program has finished with the page. Then press {{control:frontPageStillShowsTryAgain}}. It changes the front page only. No page is hidden again, and {{menu:editUndo}} still takes the whole change back as one. If the front page still cannot be changed, the dialog says so again.
  {{control:frontPageStillShowsDone}} closes the dialog and leaves the front page as it is for now, and Plantoir shows what was done. Plantoir tries again the next time you preview or deploy the section, unless you have put another class there yourself.
{{/windows}}

- **You are looking for Set School Year.** That command belongs to courses kept for reference. See [Set the school year of a reference course](page:school-year).
