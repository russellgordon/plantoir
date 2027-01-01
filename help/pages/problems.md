---
id: problems
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/Section/ProblemsTableView.swift
- mac-app/QuartzTeachers/Models/ProblemExplanation.swift
- mac-app/QuartzTeachers/Views/Section/ProblemExplanationPane.swift
- mac-app/QuartzTeachers/Views/Helpers/CopiesWhileShown.swift
- mac-app/QuartzTeachers/Models/SectionProblemsWording.swift
- mac-app/QuartzTeachers/Models/SiteHealthRepair.swift
- mac-app/QuartzTeachers/Views/Section/SectionDetailView.swift
- contracts/shared-rules.json
keywords:
- problems
- problem
- problems tab
- warning
- warning triangle
- warning symbol
- yellow triangle
- orange triangle
- red circle
- error
- broken
- repair
- fix button
- Put the Media folder back
- Add the missing page
- missing front page
- missing Media folder
- file too large
- check website
- video did not load
- missing picture
- science simulation
- PhET
description: The Problems tab lists what a section's last preview, deploy or check found wrong and names the page of each problem. Two kinds have a repair button.
---
A section's {{control:problemsTab}} tab lists what its last preview, deploy or check found wrong. It names the page of each problem and says what to do. The check is the one Plantoir makes of a deployed website: see [Deploy a section](page:deploy). The tab is in the section's window only while it has at least one problem to list.

## The warning beside a section

A section's row in the sidebar shows a triangle with an exclamation mark while its {{control:problemsTab}} tab lists at least one problem. Hold the pointer over the triangle and it says:

{{say:shared-rules#sectionProblems.words.markerHelp}}

The same triangle marks a scheduled deploy that Plantoir did not start. If the section has problems too, the help names both.

A circle with an exclamation mark means that a scheduled deploy failed. It shows in place of the triangle. The help says so, and names the problems too if there are any. See [Schedule a deploy for later](page:schedule-deploy).

A row shows one mark at a time, so another mark can take the warning's place for a while. A spinner shows while the section is being deployed or its preview is being made. A checkmark shows after a deploy, until you have looked at the section. Glasses show while its preview is open. When that mark goes, the warning comes back by itself. See [How Plantoir is organised](page:organised).

{{picture:problems-1}}
alt: The sidebar, with a triangle with an exclamation mark on the row of a section whose last preview found problems.

## The line about new problems

A preview, a deploy or a check of the website may find a problem that was not there before. A line at the top of the section's page then counts the new problems.

- {{control:newProblemsShowButton}} opens the tab.
- {{control:newProblemsDismissButton}} removes the line.

The line stays until you press one of them, or until those problems have left the {{control:problemsTab}} tab. Removing the line does not remove the warning beside the section. The section keeps its warning until its {{control:problemsTab}} tab has no rows left.

## Read the tab

1. In the sidebar, select the section.
2. Click {{control:problemsTab}}, beside {{control:websiteTab}}, at the top of the section's window.

{{picture:problems-2}}
alt: The Problems tab, a table with one row for each problem, giving its kind, its page and a few words on what is wrong. Below the table, the selected problem is explained.

Each row is one problem. The columns are:

- {{control:problemsTabColumnInclude}}: a tick box. A tick does not mark the problem as dealt with, and it repairs nothing.
- {{control:problemsTabColumnKind}}: what sort of problem it is.
- {{control:problemsTabColumnPage}}: the page it is on, or {{control:problemsTabPageWholeSection}} or {{control:problemsTabPageWholeCourse}}.
- {{control:problemsTabColumnProblem}}: what is wrong, in a few words, often with the line after it.
- {{control:problemsTabColumnFirstFound}}: when Plantoir first found it.

Click {{control:problemsTabColumnKind}}, {{control:problemsTabColumnPage}} or {{control:problemsTabColumnFirstFound}} at the top of the table to sort by it.

Click a row, and its problem is explained below the table. First comes what went wrong, and where it is. Then come the likely cause, if there is one, and what to do. The last line says when Plantoir last found the problem.

To copy what went wrong, where it is, the likely cause and what to do, choose {{menu:editCopy}} ({{key:editCopy}}).

{{assistant}}
The ticks in {{control:problemsTabColumnInclude}} choose the rows that are handed to an assistant with the Fix with buttons at the bottom of the tab. There is one button for each of Claude Code, Codex and GitHub Copilot. The button of one that is not installed on this {{machine}} is dimmed. See [Fix a problem with Claude Code, Codex or GitHub Copilot](page:fix-with).
{{/assistant}}

## Two kinds Plantoir can repair

Two kinds of row carry a repair button, in the {{control:problemsTabColumnProblem}} column beside the problem's name.

- **{{control:problemsTabKindMediaFolder}}**: the course's Media folder is not there. {{control:problemsRepairPutTheMediaFolderBackButton}} makes an empty folder named Media. It does not bring back the pictures and files that were in it. For those, restore a backup: see [Back up a course and restore it](page:backups).
- **{{control:problemsTabKindFrontPage}}**: the section has no front page. {{control:problemsRepairAddTheMissingPageButton}} writes a new front page that holds only the course's name as its title. Write the rest in Obsidian.

Neither button writes over anything. If the folder or the page is already there, nothing changes.

Afterwards an alert says what was done. Your preview still shows how things were before. The alert offers {{control:problemsRepairOutcomePreviewAgainButton}} and {{control:problemsRepairOutcomeCloseButton}}. When a deploy found the problem, the alert adds that students do not have the change until you deploy again.

## Every other kind: change the page

The other kinds have no button:

- {{control:problemsTabKindCurriculumMap}}
- {{control:problemsTabKindPageSettings}}
- {{control:problemsTabKindLinkToAHiddenPage}}
- {{control:problemsTabKindHandout}}
- {{control:problemsTabKindDiagramOrGraph}}
- {{control:problemsTabKindSwiftProgram}}
- {{control:problemsTabKindSelfCheckQuestion}}
- {{control:problemsTabKindRunnableCode}}
- {{control:problemsTabKindGeoGebraSketch}}
- {{control:problemsTabKindScienceSimulation}}
- {{control:problemsTabKindMusic}}
- {{control:problemsTabKind3DModel}}
- {{control:problemsTabKindCircuit}}
- {{control:problemsTabKindFileTooLarge}}
- {{control:problemsTabKindMathematics}}
- {{control:problemsTabKindPicture}}
- {{control:problemsTabKindVideo}}

1. Click the row and read the explanation below the table.
2. Change the page it names, usually in Obsidian.
3. Preview or deploy the section again. For a problem on the website, deploy it: see below.

A problem leaves the list when Plantoir no longer finds it. A link to a hidden page also leaves the list when you hide the page the link is on. It comes back if you undo that.

Six kinds have more to say:

- For {{control:problemsTabKindLinkToAHiddenPage}}, choose {{menu:publishPagesThatLinksLeadTo}}. See [Publish the pages a class page links to](page:links-checklist).
- For {{control:problemsTabKindScienceSimulation}}, the explanation names the page, the block and the line. A misspelt name is the usual cause, and the explanation gives the closest name PhET has, if there is one. Until the block is put right, students see its lines as you typed them. See [Science simulations](page:phet).
- For {{control:problemsTabKindMusic}}, the explanation names the page, the tune and the line, and says what is wrong. See [Music notation students can hear](page:music-notation).
- For {{control:problemsTabKind3DModel}}, the explanation says what is wrong and what to do about it. See [3D models students can turn](page:models-3d).
- For {{control:problemsTabKindCircuit}}, the explanation says what is wrong and what to do about it. See [Circuits students can change](page:circuits).
- {{control:problemsTabKindFileTooLarge}} comes from a deploy to Cloudflare Pages, which refuses any single file bigger than 25 MB. The section was not deployed there. Shorten or compress the file, or deploy the section to Netlify, which allows larger files.

## Problems on the website

After a deploy to Cloudflare Pages, Netlify, or GitHub Pages, Plantoir checks the website. These rows can come from that check:

| Kind | What the check found on the website |
|---|---|
| {{control:problemsTabKindGeoGebraSketch}} | A sketch did not open, or GeoGebra did not understand a line of it. |
| {{control:problemsTabKindScienceSimulation}} | A simulation did not start. |
| {{control:problemsTabKindRunnableCode}} | The language did not start, so its programs cannot run. |
| {{control:problemsTabKindDiagramOrGraph}} | A diagram or a graph was not drawn. |
| {{control:problemsTabKindSelfCheckQuestion}} | A question could not be answered. |
| {{control:problemsTabKindMathematics}} | Some mathematics did not show properly. |
| {{control:problemsTabKindPicture}} | A picture is missing. |
| {{control:problemsTabKindVideo}} | A YouTube or Vimeo video did not load. |
| {{control:problemsTabKind3DModel}} | A 3D model did not open. |
| {{control:problemsTabKindMusic}} | A tune did not play. |

1. Click the row and read the explanation below the table.
2. Open the page on the website, and see whether the thing works there.
3. If it does not, correct it in your notes if the explanation says to, then deploy the section again.

Part of the page may not have arrived, and then another deploy is the repair. A preview does not take these rows away, because it changes nothing on the website. They go when a check no longer finds the problem. Plantoir checks after each deploy, and whenever you choose {{menu:checkWebsite}}. If a check cannot reach a page, that page's rows stay.

## If it does not work

- **The row says the problem is fixed on the page.** It reads:
  {{say:shared-rules#sectionProblems.words.fixedInTheSource}}
  The problem was put right, and another section's preview or deploy found that. Preview or deploy this section too. Until then the row stays in the list, and the section keeps its warning.
- **You changed the page and the row is still there.** Preview or deploy the section again. Most rows are checked only then. A row about the website stays until the website is checked again.
- **There is no {{control:problemsTab}} tab.** There is nothing to list. The section's last preview, deploy and check found no problem, or the pages with the links they found are now hidden. The tab comes back when one of them finds a problem. The window shows no tabs at all when {{control:websiteTab}} would be the only one.
- **A row has no repair button.** Only the two kinds above have one, and only while the problem is current. A course kept for reference never has one.
