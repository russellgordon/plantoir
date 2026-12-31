---
id: roll-over
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/Section/SectionVerbSheetRollOver.swift
- mac-app/QuartzTeachers/Views/Section/SectionVerbSheetLastStep.swift
- mac-app/QuartzTeachers/Views/Section/RollOverDomainStep.swift
- mac-app/QuartzTeachers/Models/RollOverFromTheMenu.swift
- mac-app/QuartzTeachers/Models/RollOverLastStep.swift
- mac-app/QuartzTeachers/Models/RollOverCustomDomain.swift
- mac-app/QuartzTeachers/Models/Undo/UndoNewWebsiteAfterRollOver.swift
- contracts/shared-rules.json
- contracts/assist-wording.json
- contracts/class-planning.json
- mac-app/QuartzTeachers/Models/FrontPageStillShows.swift
- mac-app/QuartzTeachers/Models/FrontPageLeftBehind.swift
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- roll over
- rollover
- new class
- new group of students
- new school year
- new year
- new semester
- new term
- reuse a section
- use a section again
- new website
- new address
- same address
- old website
- custom domain
- disk full
- last year's website
description: Roll Over moves a section's classes onto its new class dates and settles which website address the new class uses.
---
Roll Over gets a section ready for a new group of students. It moves the section's classes onto the class dates on file. It also settles which website address the new class uses.

Use it when you teach a section again: in a new school year, or in a new semester.

## Before you begin

Roll Over uses the class dates Plantoir has on file for the section. Give the new class dates first. See [Give Plantoir your class dates](page:class-dates).

Roll Over hides a class only when no class date is left for it. That class goes on the last class date and is hidden, and the last step lists it. To start the new class with the first class only, see [Get ready for the start of the year](page:start-of-year).

## Steps

1. In the sidebar, select the section.
2. Choose {{menu:rollOverToANewYear}} from the menu bar. A {{sheet}} opens. Its first row gives the first and last class dates on file.
3. Check those dates. When the last one has passed, the {{sheet}} says so:
   {{say:assist-wording#wording.menuRollOverDatesAreOld}}
4. Answer the question about the website, when the {{sheet}} asks it:
   {{say:assist-wording#wording.rolloverWebsiteQuestion}}
   Nothing is chosen for you.

{{picture:roll-over-1}}
alt: The Roll Over {{sheet}} with the class dates on file and the two choices of website address, neither one chosen.

5. Press {{control:continueButton}}. It is greyed until you have answered.
6. Say what happens to a custom domain, when the {{sheet}} asks. See the section below.
7. Read the last step. It shows every change before any is made.

{{picture:roll-over-2}}
alt: The last step of Roll Over, with the table of pages, the rows for the other changes, and the Roll Over button.

8. Press {{control:rollOverButton}}. Plantoir saves a copy of the course first, and then makes the changes. To change nothing, press {{control:cancel}} instead.
9. Read the answer and press {{control:ok}}.
10. Preview the section and look it over. Then deploy it. Students see no change until the section is deployed.

On every step but the first, {{control:rollOverBack}} returns you to the step before. Your choices are kept.

## The website address

The {{sheet}} asks about the address only when the section is on a website now.

- **{{control:rollOverNewAddress}}.** {{say:assist-wording#wording.menuRollOverNewWebsiteLine}} The new website is made the next time you deploy the section.
- **{{control:rollOverSameAddress}}.** {{say:assist-wording#wording.menuRollOverKeepWebsiteLine}} A link a student saved keeps working when the new class can see that page too. Last year's students see the new class's pages there.

On Cloudflare Pages or GitHub Pages, a new address may need a short word from you. This happens when the section's website was started earlier in the same calendar year. A box opens under {{control:rollOverNewAddress}}, labelled {{control:rollOverAddressWord}}. Type a word that tells the new website from the old one, such as fall. The box takes letters and digits only, at most 12, and keeps them in small letters. Under the box, the {{sheet}} shows the address students will open. A word the section has already used is marked at once, and you choose another.

The {{sheet}} does not ask in two cases, and says why:

- The section has never been deployed to a website, or is not on one now:
  {{say:assist-wording#wording.menuRollOverNotDeployedYet}}
- The section deploys to a folder:
  {{say:assist-wording#wording.menuRollOverDeploysToAFolder}}

See [Your site's address](page:site-address) for how an address is made.

## A custom domain

This step comes only when you chose {{control:rollOverNewAddress}} and the section has a custom domain. The {{sheet}}'s title asks what should happen to that domain.

Plantoir uses a custom domain only in the links it makes. Your settings at Cloudflare or Netlify decide which website the domain opens. After you roll over, the domain still opens the old website until you change that there.

Choose one:

- **{{control:rollOverDomainRemove}}.** Links to the new website use the address Cloudflare Pages or Netlify gives it. This is chosen when the step opens.
- **{{control:rollOverDomainKeep}}.** Links to the new website use the same domain. After you deploy, point the domain at the new website in Cloudflare or Netlify.
- **{{control:rollOverDomainChange}}.** A box opens. Type the new domain, which you then set up in Cloudflare or Netlify.

A domain that cannot be used is marked, and the {{sheet}} says:

{{say:assist-wording#wording.rollOverDomainNotPossible}}

{{control:continueButton}} is greyed until the domain can be used.

A section that deploys to both Cloudflare Pages and Netlify may have a custom domain at each. The {{sheet}} then asks about each in turn.

## The last step

The last step lists every change Roll Over will make.

First comes a table of the pages that would move. Its columns are {{control:pageColumn}}, {{control:dateNowColumn}}, {{control:newDateColumn}} and {{control:whyColumn}}. Click a column's heading to sort by it. The pages move as they do for Re-date Classes. See [Move classes when the schedule changes](page:redate).

When every page is already on its day, a sentence says so in place of the table.

A class with no class date left for it goes on the last class date and is hidden. The table lists it, and {{control:whyColumn}} gives the reason.

Under the table is one row for each other change:

| Row | What it tells you |
|---|---|
| {{control:rollOverWebsiteRow}} | A new address or the same address. For a section with no website to keep, it says why. |
| {{control:rollOverCustomDomainRow}} | What you chose for the custom domain. With a domain at each of two services, each row names its service. |
| {{control:rollOverScheduledDeployRow}} | {{say:assist-wording#wording.menuRollOverTurnedOff}} This row shows only when a new website turns off a deploy you scheduled. |
| {{control:rollOverPublishedPagesRow}} | Plantoir keeps a record of the pages the old class could see. It is set aside, and the new class starts a new one. |

After a new address, schedule the deploy again once you have deployed the new website for the first time. See [Schedule a deploy for later](page:schedule-deploy).

If the section's front page no longer shows the newest class students can see, Plantoir points it there again.

If the front page could not be changed and still shows another class, Plantoir says so. See the part on the front page under If it does not work, below.

## Take it back

Choose {{menu:editUndo}}. Roll Over is one change. If the new website has not been deployed, the dates, the website and the custom domain all go back. If it has, the dates go back, and the website and the custom domain depend on your answer to the question below.

- What you have written in a page since stays. If you have changed the date of one of these pages yourself since, or published or hidden it by hand, Undo changes nothing.
- A scheduled deploy that Roll Over turned off is set again, when its time is still ahead.
- Undo does not change a website that is already deployed. See [Undo and redo](page:undo).

If you have deployed the new website since, choose Undo twice. The first takes back the deploy, and needs the internet and your token. The second takes back Roll Over, and then Plantoir asks one more question:

{{say:shared-rules#undo.wording.undoRollOverNewWebsiteTitle}}

{{picture:roll-over-3}}
alt: The question asked after Undo of a Roll Over whose new website was deployed, with the Keep Website and Delete Website buttons.

- **{{control:undoRollOverKeepWebsite}}** leaves the new website online, and the section still deploys to it. The custom domain stays as it is now.
- **{{control:undoRollOverDeleteWebsite}}** deletes the new website. The section deploys to the old website again, as before Roll Over. The old custom domain comes back too, unless you have changed the domain since. Links students saved to the new website stop working, and Undo cannot bring it back.

For a new website on GitHub Pages, the question has one more paragraph:

{{say:shared-rules#undo.wording.undoRollOverNewWebsiteAlsoDeleted.github_pages}}

The old website is not changed by either answer.

The question is not asked when the section was deployed to two new websites, one at each service.

The copy saved before the change is in Plantoir's list of backups. See [Back up a course and restore it](page:backups).

## A club

In a club, the menu is named Meetings and the {{sheet}} says meeting where this page says class. Everything else is the same.

{{assistant}}
## With an assistant

An assistant can roll a section over when you ask it in words. It does not ask about a custom domain. When the section has one and you want a new address, the assistant changes nothing and sends you to {{menu:rollOverToANewYear}}.

When a new address needs a short word, the assistant asks you for it. Until it has the word, the section still deploys to the old website.
{{/assistant}}

## If it does not work

- **The class dates {{sheet}} opens first.** The section has no dates on file. Give the dates, and Roll Over carries on.

{{mac}}
- **An alert says the section was not rolled over.** Nothing was changed, and the sheet stays open behind the alert. When the disk is full, it says:
  {{say:shared-rules#undo.savesOfSeveralPages.aFullDisk.sentences.mac}}
  For any other reason, the alert names what Plantoir could not change, and says what to do. When a page is locked or read-only, it says how to change that. Otherwise, the likely cause is another program using it, such as one that syncs your files. The alert then ends:
  {{say:assist-wording#wording.rollOverWaitAndTryAgain}}
  Press {{control:rollOverTryAgain}}, or press {{control:rollOverDone}} to close the sheet and leave the section as it was.
{{/mac}}

{{windows}}
- **The dialog says the section was not rolled over.** Nothing was changed. When the disk is full, it says:
  {{say:shared-rules#undo.savesOfSeveralPages.aFullDisk.sentences.windows}}
  For any other reason, the dialog names what Plantoir could not change, and says what to do. When a page is locked or read-only, it says how to change that. Otherwise, the likely cause is another program using it, such as one that syncs your files. The dialog then ends:
  {{say:assist-wording#wording.rollOverWaitAndTryAgain}}
  Press {{control:rollOverTryAgain}}, or press {{control:rollOverDone}} to leave the section as it was.
{{/windows}}

{{mac}}
- **An alert says which class the section's front page still shows.** The section was rolled over, and it stays rolled over. Only the front page could not be changed. The alert's title names the class the front page shows.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.title ; class = Unit 3, Day 1}}
  Under the title is the reason. When the front page is locked, the alert says what to do.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.rolledOver.locked.mac ; course = ICS3U ; section = 1}}
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.steps.locked.mac}}
  When the front page is read-only, the alert says how to change that.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.rolledOver.readOnly ; course = ICS3U ; section = 1}}
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.steps.readOnly.mac}}
  For any other reason, the alert says this, and then gives the likely cause.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.rolledOver.anyOther ; course = ICS3U ; section = 1}}
  {{say:class-planning#todaysClassOnTheFrontPage.wording.couldNotSaveCause}}
  When the front page is locked or read-only, follow the alert's steps first. Otherwise, wait until the other program has finished with the page. Then press {{control:frontPageStillShowsTryAgain}}. It changes the front page only. No class is moved again, and {{menu:editUndo}} still takes the whole of Roll Over back as one. If the front page still cannot be changed, the alert comes back.
  {{control:frontPageStillShowsDone}} closes the alert and leaves the front page as it is for now. Plantoir tries again the next time you preview or deploy the section, unless you have put another class there yourself. The {{sheet}} stays open, with its answer to read.
{{/mac}}

{{windows}}
- **The dialog says which class the section's front page still shows.** The section was rolled over, and it stays rolled over. Only the front page could not be changed. The dialog's title names the class the front page shows.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.title ; class = Unit 3, Day 1}}
  Under the title is the reason. When the front page is read-only, the dialog says how to change that.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.rolledOver.readOnly ; course = ICS3U ; section = 1}}
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.steps.readOnly.windows}}
  For any other reason, the dialog says this, and then gives the likely cause.
  {{say:class-planning#sectionIndexPointer.whenItCannotFollow.sentences.rolledOver.anyOther ; course = ICS3U ; section = 1}}
  {{say:class-planning#todaysClassOnTheFrontPage.wording.couldNotSaveCause}}
  When the front page is read-only, follow the dialog's steps first. Otherwise, wait until the other program has finished with the page. Then press {{control:frontPageStillShowsTryAgain}}. It changes the front page only. No class is moved again, and {{menu:editUndo}} still takes the whole of Roll Over back as one. If the front page still cannot be changed, the dialog says so again.
  {{control:frontPageStillShowsDone}} leaves the front page as it is for now. Plantoir tries again the next time you preview or deploy the section, unless you have put another class there yourself. The dialog shows its answer to read.
{{/windows}}

- **The new website was not deleted after Undo.** Cloudflare, Netlify, or GitHub did not answer. Check your internet connection, then press {{control:undoRollOverTryAgain}} in the alert. You can also delete the website yourself at Cloudflare or Netlify. On GitHub, delete the website's repository, which the alert names.
- **{{menu:rollOverToANewYear}} is greyed.** The course is kept for reference, or the section is busy with a deploy, a backup or another command from the Section or Classes menu.
