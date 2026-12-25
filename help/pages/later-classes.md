---
id: later-classes
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/Section/SectionVerbSheet.swift
- mac-app/QuartzTeachers/Views/Section/SectionDetailVerbs.swift
- mac-app/QuartzTeachers/Views/Section/LaterClassesAtDeployAnswer.swift
- mac-app/QuartzTeachers/Views/Section/ChangeLeftPartWayStep.swift
- mac-app/QuartzTeachers/Models/Undo/ChangeLeftPartWay.swift
- mac-app/QuartzTeachers/Models/FrontPageStillShows.swift
- contracts/shared-rules.json
- contracts/class-planning.json
- contracts/assist-wording.json
keywords:
- classes dated later
- future classes
- posted early
- published early
- deploy asks
- ticks
- ticked
- untick
- deploy ticked
- later classes
- next week's class
- undo
- take back
- try again
- front page
- only some hidden
description: When published classes are dated after the next class, Deploy asks about them. A ticked class goes to students, and an unticked class is hidden.
---
When you deploy a section, Plantoir may first show a {{sheet}} titled {{control:laterClassesTitle}}. This page says why it appears and what each answer does.

## Why Deploy asks

A deploy sends every published page. That includes a class page you published ahead of its day. Plantoir asks when a class page is published and is dated after the section's next class day.

It does not ask about the next class itself. Tomorrow's class, published the evening before, goes out without a question.

## What the {{sheet}} shows

The {{sheet}} names the next class day, and lists each published class that is dated after it. The table has a {{control:pageColumn}} column, with a tick box for each class, and a {{control:dateColumn}} column. Every class starts ticked.

{{picture:later-classes-1}}
alt: The {{sheet}} that asks about classes dated later, listing published classes with their dates, every one ticked, and the Deploy Ticked button.

For a club, the title speaks of meetings in place of classes.

## What the ticks mean

- **A ticked class goes to students** with this deploy, at the date it has.
- **An unticked class is hidden before the deploy runs**, together with any page that only it links to. It is not held back for this one deploy. It stays hidden until you publish it again.

Unticking makes the same change that {{menu:hidePages}} makes. Plantoir saves a copy of the course first. Because the class is hidden in your course, a preview shows what students see.

Under the table, the {{sheet}} says:

{{say:assist-wording#wording.laterClassesKeptNote}}

## Answer the {{sheet}}

1. Untick any class that should not go to students yet.
2. Press {{control:deployTicked}}. Plantoir hides the unticked classes, and then deploys the section.

To deploy nothing, press {{control:cancel}} or the Escape key. Nothing is hidden and nothing is deployed.

If the unticked classes cannot be hidden, Plantoir says why, and the deploy waits. Choose {{control:hideStoppedTryAgain}} to hide the same classes and go on with the deploy. Choose {{control:cancel}}, and nothing is hidden and nothing is deployed.

When another change to the course is still being made, that is the reason Plantoir gives:

{{say:shared-rules#undo.savesOfSeveralPages.anotherChange.cases[7].expect ~ The classes you unticked could not be hidden}}

When you unticked one class, or every class of one unit, the reason names the class or the unit instead.

If you untick every class, all of them are hidden and the section is still deployed.

## If only some of the unticked classes were hidden

Now and then Plantoir can neither hide a page nor put back the pages it has already hidden. The deploy then waits for your answer. Plantoir says:

{{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.onlySomeUntickedHidden ; nouns = classes}}

When the classes you unticked are every class of one unit, it names the unit:

{{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.onlySomeHidden ; what = Unit 3}}

When you unticked one class, it names the class:

{{say:shared-rules#undo.savesOfSeveralPages.whenPuttingBackFails.wording.couldNotFinishHiding ; page = Unit 3, Day 1}}

When more than one page was to be hidden, a table lists each page, with three buttons under it. For the table and the likely cause, see the part on pages that were only partly changed in [Publish or hide pages for a section](page:publish-pages).

When one class alone was to be hidden, there is no table. Plantoir gives the likely cause, with the same three buttons under it.

Deal with the likely cause first, if you can. Then choose one of the three buttons:

- {{control:changeLeftPartWayFinish}} hides the pages that are still to do, and then the deploy goes on. If they still cannot all be hidden, Plantoir says so again, and the deploy still waits.
- {{control:changeLeftPartWayPutBack}} publishes the hidden pages again. Nothing is deployed.
- {{control:changeLeftPartWayNotNow}} leaves the pages as they are for now. Nothing is deployed.

After {{control:changeLeftPartWayNotNow}}, {{control:changeLeftPartWayPutBack}} and {{control:changeLeftPartWayFinish}} are at the top of the section. {{control:changeLeftPartWayFinish}} there hides the pages that are still to do, and does not deploy the section. Deploy the section again when the classes are hidden.

Another Plantoir window may put the classes back while the table or the message is open. {{control:changeLeftPartWayFinish}} then has nothing to finish, and Plantoir says the classes were not hidden. Choose {{control:hideStoppedTryAgain}} to hide the same classes again and go on with the deploy.

## If the front page could not be changed

When the unticked classes are hidden, the section's front page may have to change as well. If it cannot be changed, it still shows the class it showed before. Plantoir says so before anything is deployed, and the deploy waits for your answer.

{{mac}}
An alert names the class the front page shows.

{{say:class-planning#sectionIndexPointer.whenItCannotFollow.title ; class = Unit 3, Day 1}}

Under the title is the reason. It speaks of the page when one page alone was hidden. When the front page is locked, the alert says what to do.

{{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.severalHidden.locked.mac}}

{{say:class-planning#sectionIndexPointer.whenItCannotFollow.steps.locked.mac}}

When the front page is read-only, the alert says how to change that.

{{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.severalHidden.readOnly}}

{{say:class-planning#sectionIndexPointer.whenItCannotFollow.steps.readOnly.mac}}

For any other reason, the alert says this, and then gives the likely cause.

{{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.severalHidden.anyOther}}

{{say:class-planning#todaysClassOnTheFrontPage.wording.couldNotSaveCause}}

When the front page is locked or read-only, follow the alert's steps first. Otherwise, wait until the other program has finished with the page. Then choose one of the two buttons:

- {{control:frontPageStillShowsTryAgain}} changes the front page, and then the deploy goes on. If the front page still cannot be changed, the alert comes back, and the deploy still waits.
- {{control:cancel}} deploys nothing. The classes you unticked are published again, as they were before you pressed Deploy.
{{/mac}}

{{windows}}
A dialog names the class the front page shows.

{{say:class-planning#sectionIndexPointer.whenItCannotFollow.title ; class = Unit 3, Day 1}}

Under the title is the reason. It speaks of the page when one page alone was hidden. When the front page is read-only, the dialog says how to change that.

{{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.severalHidden.readOnly}}

{{say:class-planning#sectionIndexPointer.whenItCannotFollow.steps.readOnly.windows}}

For any other reason, the dialog says this, and then gives the likely cause.

{{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.severalHidden.anyOther}}

{{say:class-planning#todaysClassOnTheFrontPage.wording.couldNotSaveCause}}

When the front page is read-only, follow the dialog's steps first. Otherwise, wait until the other program has finished with the page. Then choose one of the two buttons:

- {{control:frontPageStillShowsTryAgain}} changes the front page, and then the deploy goes on. If the front page still cannot be changed, the dialog says so again, and the deploy still waits.
- {{control:cancel}} deploys nothing. The classes you unticked are published again, as they were before you pressed Deploy.
{{/windows}}

## Put an unticked class back

- **To put back that class alone:** when the deploy has finished, publish the class with {{menu:publishPages}} or {{menu:publishClassForDate}}. Then deploy the section again. Nothing else on the website changes.
- **To take back the whole deploy as well:** choose {{menu:editUndo}}. The whole website is set back to the version before the deploy, not that class alone. After a section's first deploy, it shows one page saying the website is not available. Choose {{menu:editUndo}} again, and the classes you unticked are published again in your course. The front page follows them. If you left other classes ticked, Undo takes that answer back first ({{say:shared-rules#undo.menuTitleCases[58].undo ~ Undo Keep Later Classes}}), so choose it once more.

[Undo and redo](page:undo) says more about what taking back a deploy does to the website.

## When Plantoir does not ask

- **A class you left ticked before.** Plantoir does not ask about it again unless its date changes. A class you published from the list of links to hidden pages counts as answered in the same way. Leaving classes ticked is an action that {{menu:editUndo}} can take back, and Plantoir then asks about them again.
- **A class published with {{menu:publishClassForDate}}.** You named its date yourself.
- **A scheduled deploy.** Nobody is there to answer, so it goes out as it is. See [Schedule a deploy for later](page:schedule-deploy).
- **{{menu:publishPages}} and {{menu:publishClassForDate}}.** Publishing never asks this question. Only a deploy does.
- **A course kept for reference.** It is never deployed.

## Related pages

- [Deploy a section](page:deploy)
- [Publish or hide pages for a section](page:publish-pages)
- [Undo and redo](page:undo)
- [Publishing and deploying](page:publish-and-deploy)
