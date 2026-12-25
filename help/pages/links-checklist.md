---
id: links-checklist
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/Section/LinksChecklistSheet.swift
- mac-app/QuartzTeachers/Views/Section/ChangeLeftPartWayStep.swift
- contracts/shared-rules.json
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- links
- dead links
- broken links
- hidden pages
- links to hidden pages
- linked pages
- publish linked pages
- checklist
- not now
description: When pages students can see link to pages that are still hidden, Plantoir lists the hidden pages and publishes the ones you tick.
---
A page that students can see may link to a page that is still hidden. Students cannot follow that link. Plantoir lists such hidden pages for a section, and publishes the ones you tick.

## Open the list

Plantoir looks for these links each time the section is previewed or deployed, a scheduled deploy included. When it finds some, a line at the top of the section's page counts the hidden pages.

- **Press {{control:linksReview}}** on that line to open the list. {{control:newProblemsDismissButton}} removes the line.
- **Or choose {{menu:publishPagesThatLinksLeadTo}}** from the menu bar.

The list is made each time the section is previewed or deployed. It holds only the hidden pages that a page students can see links to.

## Steps

1. Read the list. The {{sheet}} says:
   {{say:shared-rules#linksChecklist.wording.intro}}

{{picture:links-checklist-1}}
alt: The Links to Hidden Pages {{sheet}}, its pages in groups with a tick box beside each.

2. Look at each group. There may be up to three:
   - {{control:linksUsedByAClass}}
   - {{control:linksFromOtherPages}}
   - {{control:linksClassesNotYetPublished}}
3. Read the second line of a row. It says which page links to this one, or what date the page will have once it is published.
4. Tick the pages to publish, and untick the ones to leave hidden. A ticked box always means the page is included.

{{picture:links-checklist-2}}
alt: The Links to Hidden Pages {{sheet}}, with its two notes, the Not Now button and the Publish button.

5. Press the Publish button, which names the number of pages it will publish. Or press {{control:linksNotNow}} to publish nothing.
6. Deploy the section when you want students to see the pages. See [Deploy a section](page:deploy).

## How the ticks start

- **A class starts unticked.** Tick it if you want it published now.
- **A page that only a hidden class links to starts unticked.** It comes with that class.
- **Every other page starts ticked.**
- **A page that a ticked class brings with it is shown ticked.** It cannot be unticked while that class is ticked.

## What Publish does, and does not do

Publish marks the ticked pages as published for this section. Two notes on the {{sheet}} say what it leaves alone:

{{say:shared-rules#linksChecklist.wording.frontPageStaysPut}}

{{say:shared-rules#linksChecklist.wording.nothingChangesUntilYouDeploy}}

Publish removes the line at the top of the section's page. {{control:linksNotNow}} leaves it there. {{control:newProblemsDismissButton}} on the line removes it. When a new hidden page joins the list, the line comes back, with the pages you unticked before still unticked.

## When there is no line

- **For a course kept for reference.**
- **When you have dismissed it, or published from the list,** and no new hidden page has joined since.

## If it does not work

- **The {{sheet}} says pages have changed since the section was last previewed or deployed.** Preview the section, then choose the command again.
- **The Publish button is greyed.** No page is ticked.
- **The {{sheet}} says the course is being deployed.** Try again when the deploy has finished.
- **The {{sheet}} says the pages have all been published or removed.** There is nothing left to do.
- **The {{sheet}} says that only some of the pages you ticked were published.** Plantoir could neither save a page nor put back the pages it had already changed. A table lists each page, and says beside it whether the page is published or hidden now. Deal with the likely cause that the {{sheet}} gives, then choose a button. {{control:changeLeftPartWayFinish}} publishes the pages that are still to do. {{control:changeLeftPartWayPutBack}} puts every page back as it was. {{control:changeLeftPartWayNotNow}} leaves the pages as they are for now, and the same sentence stays at the top of the section with the other two buttons. When you publish one page alone, a message names the page instead, with the same three buttons. For more about them, see [Publish or hide pages for a section](page:publish-pages).
- **A page was left as it is.** It changed after the list was made. Preview the section again and look at the new list.
