---
id: open-in-browser
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/Section/SectionDetailDeployedFolder.swift
- mac-app/QuartzTeachers/Views/Section/DeployedFolderNoticeView.swift
- mac-app/QuartzTeachers/Views/Console/TaskProgressView.swift
- mac-app/QuartzTeachers/Models/DeployedFolder/DeployedFolderWording.swift
- mac-app/QuartzTeachers/Models/SubjectMenuRules.swift
- contracts/shared-rules.json
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- open in browser
- browser
- web browser
- Safari
- Chrome
- Edge
- Firefox
- deployed folder
- folder
- look at the site
- full window
- stop showing
- Stop Showing Deployed Folder
- links do not work
description: Open in Browser shows a section's preview in your web browser, or the website it has deployed to a folder on this {{machine}}.
---
{{control:openInBrowser}} shows a section's website in your web browser, outside Plantoir's window. It opens one of two things. While a preview is showing, it opens the preview. With no preview showing, it opens the website the section has deployed to a folder on this {{machine}}.

## Open a preview in your browser

1. In the sidebar, select the section.
2. Start a preview, if one is not showing. See [Preview a section](page:preview).
3. Press {{control:openInBrowser}} in the toolbar, or choose {{menu:sectionOpenInBrowser}}. Your web browser opens on the page the preview is showing.

The page in the browser is the preview, so it lasts only as long as the preview does.

## Open a website deployed to a folder

This is for a section that deploys to a folder on this {{machine}}. [Deploy to a folder for your school's web space](page:folder-deploy) says how to set that up.

1. In the sidebar, select the section.
2. Deploy the section, if it has not been deployed to the folder yet. See [Deploy a section](page:deploy).
3. Press {{control:deployedFolderOpenInBrowser}} in the finished deploy, beside {{control:showInFinder}}. Your web browser opens on the section's website.

{{picture:open-in-browser-2}}
alt: A section's website open in a web browser.

Later, with no preview showing, {{control:openInBrowser}} in the toolbar and {{menu:sectionOpenInBrowser}} open the same website. So does the menu that opens when you right-click the section in the sidebar.

Use this button to look the deployed website over, and do not open its files straight from the folder. The finished deploy says why:

{{say:shared-rules#deployedFolderInBrowser.wording.renderNote}}

## While the website is open

A line at the top of the section's window says that the section's deployed folder is open in your web browser. It has a {{control:deployedFolderStop}} button.

{{picture:open-in-browser-1}}
alt: The line at the top of a section's window that says its deployed folder is open in the web browser, with the Stop button.

- **It stays open until you stop it.** Closing the browser's window does not end it. Press {{control:deployedFolderStop}}, choose {{menu:stopShowingDeployedFolder}}, or quit Plantoir.
- **The address is the same each time.** What the website remembers in your browser, such as ticked tasks and quiz answers, is still there the next time.
- **A new deploy shows when you reload.** Deploy the section again, then reload the page in your browser.
- **The address works only on this {{machine}}.** Students cannot open it, and neither can another computer. Someone signed in to another account on this {{machine}} can open it while it is showing.

Opening a website in your browser changes nothing in your pages, so it is not a step that {{menu:editUndo}} takes back.

## If it does not work

- **{{control:openInBrowser}} is greyed.** There are four reasons. For the last three, rest the pointer on the button to read the reason.
  - No preview is showing, and the section does not deploy to a folder. Start a preview first.
  - The section has not been deployed to its folder:
    {{say:shared-rules#deployedFolderInBrowser.wording.notDeployedYet}}
  - The folder is not where it was:
    {{say:shared-rules#deployedFolderInBrowser.wording.folderNotFound}}
  - A deploy is running. Wait for it to finish.
- **{{menu:stopShowingDeployedFolder}} is greyed.** No deployed folder of that section is open in your browser.
- **The line at the top of the window changes while the website is open.** The folder was moved, renamed or deleted, or its drive was disconnected. The line then says:
  {{say:shared-rules#deployedFolderInBrowser.wording.stoppedFolderGone}}
  Press {{control:deployedFolderDismiss}}. Put the folder back or deploy again, then press {{control:openInBrowser}}.
- **An alert says your deployed folder could not be opened.** It says:
  {{say:shared-rules#deployedFolderInBrowser.wording.couldNotOpen}}
