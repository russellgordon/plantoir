---
id: folder-deploy
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/CourseSettings/PublishingChoiceView.swift
- mac-app/QuartzTeachers/Models/CourseConfiguration.swift
- mac-app/QuartzTeachers/Models/DeployFolder.swift
- mac-app/QuartzTeachers/Models/DeployedFolder/DeployedFolderOffer.swift
- mac-app/QuartzTeachers/Views/Console/TaskProgressView.swift
- contracts/shared-rules.json
- contracts/app-rules.json
- scripts/folder_site.py
keywords:
- folder
- deploy to a folder
- school web space
- school website
- web host
- SFTP
- FTP
- upload
- section1
- Show in Finder
- Open in Browser
- look at the folder
- no account
description: Deploy a course's sections into a folder on this {{machine}}, then upload that folder to your school's web space yourself.
---
If your school gives you web space, a course can deploy into a folder on this {{machine}}. You then upload the folder to that web space in whatever way you normally do. Plantoir does not upload it, and you need no account with Cloudflare, Netlify, or GitHub.

## Choose the folder

1. In the sidebar, select the course. Its settings show.
2. In the {{control:deployingPart}} part, open {{control:deployingPartDeployTo}} and choose {{control:deployToAFolderOnThisMac}}. The first time, a window for choosing a folder opens.
3. Choose the folder. You can make a new folder there.

The folder's location then shows beside {{control:deployingPartFolderField}}. To use a different folder later, press {{control:deployingPartChooseFolderButton}}.

{{picture:folder-deploy-1}}
alt: The Deploying part of a course's settings set to a folder on this {{machine}}, with the folder's location and the Choose… button.


## Deploy, then upload

1. Select the section and press {{control:deployButton}}. A deploy to a folder asks no questions: no token, no last name and no name for the website.
2. Wait until the window says the deploy is done. It says that the website was deployed to a folder, and can be uploaded to a web host when you are ready.
3. Press {{control:deployedFolderOpenInBrowser}} to look the website over in your web browser, with its links working. A line in the section's window says the folder is open in your browser, until you press {{control:deployedFolderStop}}.
4. Press {{control:showInFinder}} to see the folder.

{{picture:folder-deploy-2}}
alt: The chosen folder open in Finder after a deploy, with a folder named section1 inside it.

5. Upload the folder to your school's web space, for example over SFTP. Students see the website once it is there.

## What is in the folder

Each section deploys into a folder of its own inside the one you chose, named `section1`, `section2` and so on. Each of those is one whole website.

A later deploy copies only the files that have changed. It also takes a page you have hidden out of the folder on this {{machine}}. Upload again after each deploy, or students keep seeing the website as it was.

Uploading does not remove a page you have hidden. Delete that page's folder from the web space too, or replace the whole folder there.

If you uploaded the website with a version of Plantoir before 2.0.0, do this once: deploy the section again, delete the website's old files from the web space, then upload the folder. Until you do, a page you hide later can still be read at its old address.

## Things to know

- **The pages do not work when opened straight from the folder.** The finished deploy says so:
  {{say:shared-rules#deployedFolderInBrowser.wording.renderNote}}
  The same command is {{menu:sectionOpenInBrowser}}, when no preview is showing. To stop, choose {{menu:stopShowingDeployedFolder}}. [Open a section's site in your browser](page:open-in-browser) says more.
- **A folder has no domain setting.** The address is whatever your school's web space gives it.
- **A deploy to a folder can be scheduled without a first deploy by hand.** See [Schedule a deploy for later](page:schedule-deploy).
- **A folder can be a second place.** A course that deploys to Cloudflare Pages, Netlify, or GitHub Pages can also deploy to a folder. See [Choose where a section deploys](page:destinations).

## If it does not work

- **{{control:deployButton}} is greyed, and the course's settings ask for a new folder.** They say: {{say:shared-rules#courseSettingsWording.deployFolderGone}} The folder was moved or deleted, it is on a drive that is not connected, or it cannot be written to. Connect the drive, or press {{control:deployingPartChooseFolderButton}} and choose a folder.
- **{{control:deployButton}} is greyed, and no folder shows in the course's settings.** No folder is chosen. Press {{control:deployingPartChooseFolderButton}} and choose one.
- **{{control:openInBrowser}} is greyed.** Hold the pointer over the button to read why. Nothing may have been deployed to this section's folder yet, or Plantoir cannot find the folder. Connect its drive, or deploy again.
- **The copy into the folder did not finish.** Plantoir counts that as a failure, even if part of the website was copied, and does not say the section was deployed. Deploy again. See [A deploy did not work](page:deploy-failed).
