---
id: redate
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Models/SectionReDatePlanner.swift
- mac-app/QuartzTeachers/Views/Section/SectionVerbSheet.swift
- mac-app/QuartzTeachers/Views/Section/SectionDetailVerbs.swift
- contracts/class-planning.json
- contracts/assist-wording.json
- mac-app/QuartzTeachers/Models/FrontPageStillShows.swift
- mac-app/QuartzTeachers/Models/FrontPageLeftBehind.swift
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- snow day
- storm day
- PA day
- cancelled class
- shift classes
- move classes
- re-date
- redate
- reschedule
- new semester
- new dates
- schedule changed
description: Re-date Classes moves every numbered class in a section onto the class dates on file, in order, after showing a plan.
---
Re-date Classes moves the classes of a section onto the class dates Plantoir has on file for it. Use it when the days a section meets have changed, as they do after a snow day.

## What it does

Re-date Classes works on every numbered class in the section, such as Unit 2, Day 4. You do not choose classes or a date. The first class takes the first date on file, the second class takes the second date, and so on down the list. The numbers decide only the order. Old dates are not matched to new ones.

A page named another way, such as Field Trip, is passed over. It keeps the date it has.

Other pages follow the classes:

- **A page that a class links to** takes that class's new day. If several classes use the page, the earliest one decides.
- **The pages the section uses all year**, which are the ones its Key Links lists, take the first day of class.
- **Curriculum pages** are not moved.
- **A class left over when the dates run out** is moved onto the last class date and hidden from students. The left-over classes then sit together, where you will see them. A hidden page has its publish line set to `false` until you publish it again. See [Which classes see a page](page:page-settings).

So the list of class dates must be right before you begin.

## Steps

1. In the sidebar, select the section.
2. Choose {{menu:classDates}} and give the section's new list of class days. The new list replaces the old one, and the plan there says what it replaces. See [Give Plantoir your class dates](page:class-dates).
3. Choose {{menu:reDateClasses}} from the menu bar. A {{sheet}} opens, works for a moment, and then shows the plan.

{{picture:redate-1}}
alt: The Re-date Classes {{sheet}} showing its plan as a table of pages with their dates now and their new dates, and the Re-date button.

4. Read the plan before you agree. Above the table, the {{sheet}} says which dates the classes run from and to, and how many pages would move. The table has a row for each page that would change. When there are more dates than classes, the {{sheet}} also gives the dates left over. Its columns are {{control:pageColumn}}, {{control:dateNowColumn}}, {{control:newDateColumn}} and {{control:whyColumn}}.
5. Press {{control:reDateButton}}. Plantoir saves a copy of the course first, and then moves the pages. To change nothing, press {{control:cancel}} instead.
6. Read the answer and press {{control:ok}}. It counts the classes that were re-dated and, separately, the pages they use.
7. Preview the section and look it over. Then deploy it. Students see no change until the section is deployed.

In the table, {{control:whyColumn}} is empty for a class that takes a day of its own. Otherwise it gives the reason. A class uses the page, or Key Links lists it. The page goes on the first day of class, or no class date is left for it. A class with no date left goes on the last class date and is hidden. Click a column's heading to sort by it.

If the section's front page no longer shows the newest class students can see, Plantoir points it there again.

If the front page could not be changed and still shows another class, Plantoir says so. See the part on the front page under If it does not work, below.

## To add a class, not move the dates

Re-date Classes does not make a new class. To put a new class in front of ones that are already planned, use {{menu:makeRoomForClasses}}. See [Make room for a class](page:make-room).

## A course copied from last year

For a new group of students, use {{menu:rollOverToANewYear}}. It moves the classes the same way, and it also settles which website address the new class uses. See [Roll over to a new class](page:roll-over). [Get ready for the start of the year](page:start-of-year) hides the later classes from a new group of students.

## Take it back

Choose {{menu:editUndo}}. Re-dating is one change, and it is put back as one.

- What you have written in a page since stays. If you have changed the date of one of these pages yourself since, or published or hidden it by hand, Undo changes nothing.
- Undo does not change a website that is already deployed. Take back the deploy first, or deploy again. See [Undo and redo](page:undo).

The copy saved before the change is in Plantoir's list of backups. See [Back up a course and restore it](page:backups).

## If it does not work

- **The class dates {{sheet}} opens first.** The section has no dates on file. The {{sheet}} says:
  {{say:assist-wording#wording.datesToReDate}}
  Give the dates, and Re-date Classes carries on.
- **The answer says every page is already on its day.** Nothing needed to move. Check that you gave the new dates first.
- **Only the pages classes use were re-dated.** Every class was already on its day.
{{mac}}
- **An alert says which class the section's front page still shows.** The classes were re-dated, and they stay re-dated. Only the front page could not be changed. The alert's title names the class the front page shows.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.title ; class = Unit 3, Day 1}}
  Under the title is the reason. When the front page is locked, the alert says what to do.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.reDated.locked.mac ; nouns = classes}}
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.steps.locked.mac}}
  When the front page is read-only, the alert says how to change that.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.reDated.readOnly ; nouns = classes}}
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.steps.readOnly.mac}}
  For any other reason, the alert says this, and then gives the likely cause.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.reDated.anyOther ; nouns = classes}}
  {{say:class-planning#todaysClassOnTheFrontPage.wording.couldNotSaveCause}}
  When the front page is locked or read-only, follow the alert's steps first. Otherwise, wait until the other program has finished with the page. Then press {{control:frontPageStillShowsTryAgain}}. It changes the front page only. No class is re-dated again, and {{menu:editUndo}} still takes the whole change back as one. If the front page still cannot be changed, the alert comes back.
  {{control:frontPageStillShowsDone}} closes the alert and leaves the front page as it is for now. Plantoir tries again the next time you preview or deploy the section, unless you have put another class there yourself. The {{sheet}} stays open, with its answer to read.
{{/mac}}

{{windows}}
- **The dialog says which class the section's front page still shows.** The classes were re-dated, and they stay re-dated. Only the front page could not be changed. The dialog's title names the class the front page shows.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.title ; class = Unit 3, Day 1}}
  Under the title is the reason. When the front page is read-only, the dialog says how to change that.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.reDated.readOnly ; nouns = classes}}
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.steps.readOnly.windows}}
  For any other reason, the dialog says this, and then gives the likely cause.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.reDated.anyOther ; nouns = classes}}
  {{say:class-planning#todaysClassOnTheFrontPage.wording.couldNotSaveCause}}
  When the front page is read-only, follow the dialog's steps first. Otherwise, wait until the other program has finished with the page. Then press {{control:frontPageStillShowsTryAgain}}. It changes the front page only. No class is re-dated again, and {{menu:editUndo}} still takes the whole change back as one. If the front page still cannot be changed, the dialog says so again.
  {{control:frontPageStillShowsDone}} leaves the front page as it is for now. Plantoir tries again the next time you preview or deploy the section, unless you have put another class there yourself. The dialog shows its answer to read.
{{/windows}}

- **{{menu:reDateClasses}} is greyed.** The course is kept for reference, or the section is busy with a deploy, a backup or another command from the Section or Classes menu.
