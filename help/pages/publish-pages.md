---
id: publish-pages
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/Section/SectionVerbSheet.swift
- mac-app/QuartzTeachers/Models/SectionVerbs.swift
- mac-app/QuartzTeachers/Views/Section/SectionDetailVerbs.swift
- mac-app/QuartzTeachers/Views/Section/ChangeLeftPartWayStep.swift
- contracts/assist-wording.json
- contracts/shared-rules.json
- contracts/class-planning.json
- mac-app/QuartzTeachers/Models/Undo/ChangeLeftPartWay.swift
- mac-app/QuartzTeachers/Models/FrontPageStillShows.swift
- mac-app/QuartzTeachers/Models/FrontPageLeftBehind.swift
- mac-app/QuartzTeachers/Models/Undo/AnotherProgramChangedAPage.swift
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- publish
- publish pages
- unpublish
- hide
- hide pages
- show
- make visible
- release
- students cannot see
- one class and not the other
- undo
- take back
description: Publish Pages and Hide Pages choose which pages a section's students may see. Each shows a plan first, and Undo in the Edit menu takes the change back.
---
To publish a page is to mark it as one a section's students may see. To hide it is the opposite. This page shows how to do both from the Section menu, for one section at a time.

Publishing and hiding change your course, not the website students read. Students see the change after the section is next deployed. [Publishing and deploying](page:publish-and-deploy) explains the two words.

## Publish pages

1. In the sidebar, select the section.
2. Choose {{menu:publishPages}} from the menu bar. A {{sheet}} lists the pages that are hidden in this section, and says:
   {{say:assist-wording#wording.menuPickPagesToPublish}}
3. Tick the pages to publish, in the {{control:pageColumn}} column. Classes come first, grouped by unit, and the other pages follow, grouped by folder. To tick a whole unit or folder, tick the box beside its name. The {{control:folderColumn}} and {{control:dateColumn}} columns say where and when each page belongs. To find a page, type part of its name in the {{control:findAPage}} field.

> [!note]
> From the keyboard, press Up and Down to move through the list. Space ticks or clears the selected row, and a unit's row does what its box does. Right opens a unit or folder, and Left closes it. The arrow before its name does the same.
>
> A class that belongs to no unit is under {{control:pageGroupOtherClasses}}. When a course numbers its classes without units, they are all under {{control:pageGroupAllClasses}}. In a club, these are {{control:pageGroupOtherMeetings}} and {{control:pageGroupAllMeetings}}.

{{picture:publish-pages-1}}
alt: The Publish Pages {{sheet}} with its list of hidden pages, two of them ticked, and the Continue button.

4. Press {{control:continueButton}}. The {{sheet}} now shows the plan: a count of the pages that would change, and a table of them. The {{control:whatChangesColumn}} column says what happens to each page. The plan can hold more pages than you ticked, because the pages a class links to are published with it. Pages that are already as they should be are folded away behind a checkbox.

{{picture:publish-pages-2}}
alt: The plan in the Publish Pages {{sheet}}, listing each page that would change and what changes, with the Publish button.

5. Read the plan, then press {{control:publishButton}}. Plantoir saves a copy of the course first, and then publishes the pages. Until it starts work, {{control:cancel}} closes the {{sheet}} and nothing is changed.
6. Read the answer and press {{control:ok}}.
7. Deploy the section when you want students to see the pages. See [Deploy a section](page:deploy).

## Hide pages

Choose {{menu:hidePages}} and follow the same steps. The list holds the pages that are published in this section, and the last button is {{control:hideButton}}. The {{sheet}} says:

{{say:assist-wording#wording.menuPickPagesToHide}}

Every page you tick is hidden, a page in the section's Key Links included.

Pages that only the ticked pages link to are hidden with them, and the plan lists each one. Five kinds of page are never hidden along with another page. The plan says why each of them stays:

- a folder's own page;
- a page in the section's Key Links;
- a curriculum page;
- another class page;
- a page that a page staying published still links to.

## One section, not the other

Each command works on the section that is selected. To let one section see a page and keep it from another, publish it in the first and leave it hidden in the second. [Two sections on different days](page:two-sections) works through an example.

## Take a change back

Choose {{menu:editUndo}} while the item names the change. The pages go back to how they were.

- **A page edited since the change.** The item is greyed, so your later work on that page is kept.
- **A website that is already deployed.** Undo changes your course, not that website. Take back the deploy first, or deploy the section again. See [Undo and redo](page:undo).

A copy of the course is also saved before each change, in Plantoir's list of backups. See [Back up a course and restore it](page:backups).

## Related commands

- {{menu:publishClassForDate}} publishes one day's class by its date. See [Publish the class for a date](page:publish-class-for-date).
- {{menu:publishPagesThatLinksLeadTo}} lists hidden pages that published pages link to. See [Publish the pages a class page links to](page:links-checklist).

## If Plantoir says nothing was changed

When one page cannot be saved, Plantoir publishes or hides none of the pages you ticked. It says that nothing was changed, then gives the reason and what to do.

{{mac}}
- A page is locked:
  {{say:assist-wording#wording.rollOverPageLocked ; page = Unit 3, Day 2}}
- The section's front page is one of the pages to publish or hide, and it is locked. Plantoir names its file as the Finder shows it:
  {{say:shared-rules#undo.savesOfSeveralPages.aPageLockedOrReadOnly.theFrontPage.locked.mac}}
- The disk is full:
  {{say:shared-rules#undo.savesOfSeveralPages.aFullDisk.sentences.mac}}
{{/mac}}

{{windows}}
- A page is read-only:
  {{say:assist-wording#wording.rollOverPageReadOnlyOnWindows ; page = Unit 3, Day 2}}
- The section's front page is one of the pages to publish or hide, and it is read-only. Plantoir names its file as File Explorer shows it:
  {{say:shared-rules#undo.savesOfSeveralPages.aPageLockedOrReadOnly.theFrontPage.readOnly.windows}}
- The disk is full:
  {{say:shared-rules#undo.savesOfSeveralPages.aFullDisk.sentences.windows}}
{{/windows}}

When another change to the course is still being made, Plantoir says that instead, and ends:

{{say:shared-rules#undo.wording.refusedForAnotherChange.waitAMoment}}

{{assistant}}
An assistant that was asked to publish or hide pages gives the same reason and the same steps. Its last sentence tells you to ask again.
{{/assistant}}

## If only some of the pages were changed

Now and then Plantoir can neither save a page nor put back the pages it has already changed. Some of the pages are then changed and some are not. The {{sheet}} says so:

{{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.onlySomeTickedPublished}}

When you ticked every class of one unit, and no other page, it names the unit instead:

{{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.onlySomePublished ; what = Unit 3}}

After {{menu:hidePages}}, the same two sentences end with the word hidden:

{{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.onlySomeTickedHidden}}

{{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.onlySomeHidden ; what = Unit 3}}

Under the sentence, Plantoir says what it can do:

{{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.canPutBackOrFinish}}

A table lists each page, and says beside it whether the page is published or hidden now.

The {{sheet}} also gives the likely cause:

{{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.driveOrAnotherProgram}}

Deal with the cause first. Check that the drive that holds your working folder is connected. If another program is changing your pages, wait until it has finished. Then choose one of the three buttons:

- {{control:changeLeftPartWayFinish}} changes the pages that are still to do. The whole change is then one step, and {{menu:editUndo}} takes it back.
- {{control:changeLeftPartWayPutBack}} puts every page back as it was before you chose the command.
- {{control:changeLeftPartWayNotNow}} leaves the pages as they are for now. The sentence stays at the top of the section, with {{control:changeLeftPartWayPutBack}} and {{control:changeLeftPartWayFinish}} beside it. It stays until one of them has worked, or until Plantoir has put everything back by itself. Both buttons are greyed while the course is being deployed.

If the button you chose could not do its work, the {{sheet}} shows the pages as they are now and offers the three buttons again.

## If it does not work

- **The {{sheet}} says every page is already published**, or that no page is published. There is nothing to tick.
- **{{control:continueButton}} is greyed.** No page is ticked yet. Space ticks the selected row.
- **The {{sheet}} says that only some of the pages were published, or hidden.** See the part on pages that were only partly changed, above.
- **At Deploy, Plantoir says which class the section's front page still shows.** You unticked classes when Deploy asked about classes dated later, and Plantoir hid them as {{menu:hidePages}} does. The front page could not be changed, so the deploy waits for your answer. See [Classes dated after the next class, at Deploy](page:later-classes).

{{mac}}
- **An alert says which class the section's front page still shows.** The pages were published, or hidden, as you asked, and they stay that way. Only the front page could not be changed. The alert's title names the class the front page shows.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.title ; class = Unit 3, Day 1}}
  Under the title is the reason. When the front page is locked, the alert says what to do.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.severalPublished.locked.mac}}
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.steps.locked.mac}}
  When the front page is read-only, the alert says how to change that.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.severalPublished.readOnly}}
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.steps.readOnly.mac}}
  For any other reason, the alert says this, and then gives the likely cause.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.severalPublished.anyOther}}
  {{say:class-planning#todaysClassOnTheFrontPage.wording.couldNotSaveCause}}
  When one page alone was published, the reason names it.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.onePublished.locked.mac ; page = Unit 3, Day 3}}
  After {{menu:hidePages}}, the reason says that the page was hidden, or the pages.
  When the front page is locked or read-only, follow the alert's steps first. Otherwise, wait until the other program has finished with the page. Then press {{control:frontPageStillShowsTryAgain}}. It changes the front page only. No page is published or hidden again, and {{menu:editUndo}} still takes the whole change back as one. If the front page still cannot be changed, the alert comes back.
  {{control:frontPageStillShowsDone}} closes the alert and leaves the front page as it is for now. Plantoir tries again the next time you preview or deploy the section, unless you have put another class there yourself. The {{sheet}} stays open, with its answer to read.
- **Plantoir says it could not finish publishing a page**, or hiding one. The change was to one page only, and Plantoir could neither finish it nor put the page back. The message names the page:
  {{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.couldNotFinishPublishing ; page = Unit 3, Day 1}}
  {{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.canPutBackOrFinish}}
  After {{menu:hidePages}}, the first sentence is about hiding:
  {{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.couldNotFinishHiding ; page = Unit 3, Day 1}}
  There is no table. The message gives the likely cause:
  {{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.driveDisconnected}}
  When another program has also saved the page, the likely cause is this instead:
  {{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.driveOrAnotherProgram}}
  Deal with the cause first. Check that the drive that holds your working folder is connected. If another program is changing the page, wait until it has finished. Then choose {{control:changeLeftPartWayFinish}}, {{control:changeLeftPartWayPutBack}} or {{control:changeLeftPartWayNotNow}}. See the part on pages that were only partly changed, above.
- **Plantoir says another change reached a page as it was published**, or hidden. Another program saved the page at the moment Plantoir did. Plantoir says this when the change was to one page only. The page is published, or hidden, as you asked. The message names the page, and says what to do.
  {{say:shared-rules#undo.savesOfSeveralPages.whenAnotherProgramChangedAPage.wording.reachedAsPublished ; page = Unit 3, Day 1}}
  {{say:shared-rules#undo.savesOfSeveralPages.whenAnotherProgramChangedAPage.wording.openItInObsidian}}
  After {{menu:hidePages}}, the first sentence ends with the word hidden.
  {{say:shared-rules#undo.savesOfSeveralPages.whenAnotherProgramChangedAPage.wording.reachedAsHidden ; page = Unit 3, Day 1}}
  The message gives the likely cause:
  {{say:class-planning#todaysClassOnTheFrontPage.wording.likelyCauseValue}}
  When the other program saved something different, Plantoir keeps that version beside your page. The message names it:
  {{say:class-planning#todaysClassOnTheFrontPage.wording.alsoKeptValue ; kept = Unit 3, Day 1 (kept by Undo)}}
  {{control:anotherProgramChangedShow}} selects the page, and the version kept with it. {{control:anotherProgramChangedOk}} closes the message, and the {{sheet}} shows its answer. For the version kept, see [Undo and redo](page:undo).
{{/mac}}

{{windows}}
- **The dialog says which class the section's front page still shows.** The pages were published, or hidden, as you asked, and they stay that way. Only the front page could not be changed. The dialog's title names the class the front page shows.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.title ; class = Unit 3, Day 1}}
  Under the title is the reason. When the front page is read-only, the dialog says how to change that.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.severalPublished.readOnly}}
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.steps.readOnly.windows}}
  For any other reason, the dialog says this, and then gives the likely cause.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.severalPublished.anyOther}}
  {{say:class-planning#todaysClassOnTheFrontPage.wording.couldNotSaveCause}}
  When one page alone was published, the reason names it.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.onePublished.readOnly ; page = Unit 3, Day 3}}
  After {{menu:hidePages}}, the reason says that the page was hidden, or the pages.
  When the front page is read-only, follow the dialog's steps first. Otherwise, wait until the other program has finished with the page. Then press {{control:frontPageStillShowsTryAgain}}. It changes the front page only. No page is published or hidden again, and {{menu:editUndo}} still takes the whole change back as one. If the front page still cannot be changed, the dialog says so again.
  {{control:frontPageStillShowsDone}} leaves the front page as it is for now. Plantoir tries again the next time you preview or deploy the section, unless you have put another class there yourself. The dialog shows its answer to read.
- **Plantoir says it could not finish publishing a page**, or hiding one. The change was to one page only, and Plantoir could neither finish it nor put the page back. The message names the page:
  {{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.couldNotFinishPublishing ; page = Unit 3, Day 1}}
  {{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.canPutBackOrFinish}}
  After {{menu:hidePages}}, the first sentence is about hiding:
  {{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.couldNotFinishHiding ; page = Unit 3, Day 1}}
  There is no table. The message gives the likely cause:
  {{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.onWindows.driveDisconnectedOrPageInUse}}
  When another program has also saved the page, the likely cause is this instead:
  {{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.driveOrAnotherProgram}}
  Deal with the cause first. Check that the drive that holds your working folder is connected. If another program is using the page, wait until it has finished. Then choose {{control:changeLeftPartWayFinish}}, {{control:changeLeftPartWayPutBack}} or {{control:changeLeftPartWayNotNow}}. See the part on pages that were only partly changed, above.
- **Plantoir says another change reached a page as it was published**, or hidden. Another program saved the page at the moment Plantoir did. Plantoir says this when the change was to one page only. The page is published, or hidden, as you asked. The message names the page, and says what to do.
  {{say:shared-rules#undo.savesOfSeveralPages.whenAnotherProgramChangedAPage.wording.reachedAsPublished ; page = Unit 3, Day 1}}
  {{say:shared-rules#undo.savesOfSeveralPages.whenAnotherProgramChangedAPage.wording.openItInObsidian}}
  After {{menu:hidePages}}, the first sentence ends with the word hidden.
  {{say:shared-rules#undo.savesOfSeveralPages.whenAnotherProgramChangedAPage.wording.reachedAsHidden ; page = Unit 3, Day 1}}
  The message gives the likely cause:
  {{say:class-planning#todaysClassOnTheFrontPage.keptOnWindows.likelyCauseValue}}
  When the other program saved something different, Plantoir keeps that version beside your page. The message names it:
  {{say:class-planning#todaysClassOnTheFrontPage.wording.alsoKeptValue ; kept = Unit 3, Day 1 (kept by Undo)}}
  {{control:anotherProgramChangedShow}} selects the page, and the version kept with it. {{control:anotherProgramChangedOk}} closes the message, and the {{sheet}} shows its answer. For the version kept, see [Undo and redo](page:undo).
{{/windows}}

- **A page stays exactly as it is.** Its settings are written in a way Plantoir cannot add to. Open the page in Obsidian and set it there: see [Which classes see a page](page:page-settings).
- **Students still cannot see the page.** The section has not been deployed since you published it.
