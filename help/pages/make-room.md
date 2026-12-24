---
id: make-room
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Models/ClassInsertionPlanner.swift
- mac-app/QuartzTeachers/Views/Section/SectionVerbSheet.swift
- mac-app/QuartzTeachers/Views/Section/SectionDetailVerbs.swift
- contracts/class-planning.json
- contracts/assist-wording.json
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- make room
- insert a class
- add a class in the middle
- extra class
- extra day
- new class before
- renumber
- push classes back
- move classes later
description: Make Room for Classes puts new, blank class pages in front of a class you choose, and moves that class and every later one along.
---
Make Room for Classes puts one or more new class pages in front of a class that is already planned. That class and every later one move along to later class days.

## Steps

1. In the sidebar, select the section.
2. Choose {{menu:makeRoomForClasses}} from the menu bar. A {{sheet}} opens and says:
   {{say:assist-wording#wording.menuMakeRoomAt}}
3. Choose the class from the pop-up menu. It lists the section's numbered classes, and starts on the first one.
4. Set how many classes to make room for, from 1 to 10.

{{picture:make-room-1}}
alt: The Make Room for Classes {{sheet}}, with the pop-up menu of classes, the number of classes to make room for, and the Continue button.

5. Press {{control:continueButton}}. The {{sheet}} shows the plan as a table, with a row for each page that changes. Its columns are {{control:pageColumn}}, {{control:dateNowColumn}}, {{control:newDateColumn}} and {{control:whatChangesColumn}}.
6. Read the plan. Click a column's heading to sort by it. A page that is renamed is listed under its old name, and {{control:whatChangesColumn}} gives its new name. A new class page is marked as new. It can have the same name as the page it goes in front of, because that page is listed under its old name. For a page that only moves to a later day, {{control:whatChangesColumn}} is empty. Under the table, a line counts the links that would be updated, when there are any.

{{picture:make-room-2}}
alt: The plan for making room, as a table of pages with their dates and what changes, and the Make Room button.

7. Press {{control:makeRoomButton}}. Plantoir saves a copy of the course first, and then makes the room. To change nothing, press {{control:cancel}} instead.
8. Read the answer and press {{control:ok}}. It says how many pages were renamed, how many were moved, and how many links were updated.
9. Open the new pages in Obsidian and write them. Preview the section and look it over before you deploy.

## What moves, and what is made

- **Later days of the same unit are renamed.** Make room for one class at Day 3, and the old Day 3 becomes Day 4. The old Day 4 becomes Day 5, and so on to the end of that unit.
- **Every class from that point on moves to a later class day.** This includes the classes of later units. They keep their names: the first day of the next unit is still its Day 1. Where pages are numbered without units, as a club's Week 8 is, a page moves only as far as it must.
- **Links follow the pages.** A link that pointed at a renamed page is changed to point at it under its new name.
- **The new class pages are blank and hidden.** Plantoir makes them in the room it opened. Publish each one when it is written.
- **A page named another way is passed over.** A page such as Field Trip keeps its name and its date.

Students see none of this until the section is next deployed.

## Take it back

Choose {{menu:editUndo}}. Making room is one change, and it is put back as one.

Undo works until you write in one of the new pages. After that it changes nothing, so that your writing is not lost.

Undo does not change a website that is already deployed. Take back the deploy first, or deploy again. See [Undo and redo](page:undo).

The copy of the course that Plantoir saves before it makes room is also in its list of backups. See [Back up a course and restore it](page:backups).

## If it does not work

- **The class dates {{sheet}} opens first.** The section has no dates on file. The {{sheet}} says:
  {{say:assist-wording#wording.datesToMakeRoom}}
  Give the dates, and Make Room for Classes carries on. See [Give Plantoir your class dates](page:class-dates).
- **{{menu:makeRoomForClasses}} is greyed.** The course is kept for reference. Or a section of the course is being deployed, the course is being backed up, renamed or restored, or another command from the Section or Classes menu is still running. Let that finish.
- **You wanted to move dates, not add a class.** Use {{menu:reDateClasses}}. See [Move classes when the schedule changes](page:redate).
- **You wanted a class at the end.** Use {{menu:addClass}}. See [Add a class](page:add-next-class).
