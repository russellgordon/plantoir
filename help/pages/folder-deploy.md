---
id: folder-deploy
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/CourseSettings/PublishingChoiceView.swift
- mac-app/QuartzTeachers/Models/CourseConfiguration.swift
- mac-app/QuartzTeachers/Models/DeployFolder.swift
- mac-app/QuartzTeachers/Views/Console/TaskProgressView.swift
- contracts/shared-rules.json
- contracts/app-rules.json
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
- no account
description: Deploy a course's sections into a folder on this {{machine}}, then upload that folder to your school's web space yourself.
---
If your school gives you web space, a course can deploy into a folder on this {{machine}}. You then upload the folder to that web space in whatever way you normally do. Plantoir does not upload it, and you need no account with Cloudflare or Netlify.

## Choose the folder

1. In the sidebar, select the course. Its settings show.
2. In the {{control:deployingPart}} part, open {{control:deployingPartDeployTo}} and choose {{control:deployToAFolderOnThisMac}}. The first time, a window for choosing a folder opens.
3. Choose the folder. You can make a new folder there.

The folder's location then shows beside {{control:deployingPartFolderField}}. To use a different folder later, press {{control:deployingPartChooseFolderButton}}.

{{picture:folder-deploy-1}}
alt: The Deploying part of a course's settings set to a folder on this {{machine}}, with the folder's location and the Choose… button.


## Deploy, then upload

1. Select the section and press {{control:deployButton}}. A deploy to a folder asks no questions: no token, no surname and no name for the website.
2. Wait until the window says the deploy is done. It says that the website was deployed to a folder, and can be uploaded to a web host when you are ready.
3. Press {{control:showInFinder}} to see the folder.

{{picture:folder-deploy-2}}
alt: The chosen folder open in Finder after a deploy, with a folder named section1 inside it.

4. Upload the folder to your school's web space, for example over SFTP. Students see the website once it is there.

## What is in the folder

Each section deploys into a folder of its own inside the one you chose, named `section1`, `section2` and so on. Each of those is one whole website.

A later deploy copies only the files that have changed. Upload again after each deploy, or students keep seeing the website as it was.

## Things to know

- **The pages do not look right when opened straight from the folder.** The finished deploy says so. They display properly only once they are on a web host, and pages that run code need a web address. To look a section's website over on this {{machine}}, use [Preview a section](page:preview).
- **A folder has no domain setting.** The address is whatever your school's web space gives it.
- **A deploy to a folder can be scheduled without a first deploy by hand.** See [Schedule a deploy for later](page:schedule-deploy).
- **A folder can be a second place.** A course that deploys to Cloudflare Pages or Netlify can also deploy to a folder. See [Choose where a section deploys](page:destinations).

## If it does not work

- **{{control:deployButton}} is greyed, and the course's settings ask for a new folder.** They say: {{say:shared-rules#courseSettingsWording.deployFolderGone}} The folder was moved or deleted, it is on a drive that is not connected, or it cannot be written to. Connect the drive, or press {{control:deployingPartChooseFolderButton}} and choose a folder.
- **{{control:deployButton}} is greyed, and no folder shows in the course's settings.** No folder is chosen. Press {{control:deployingPartChooseFolderButton}} and choose one.
- **The copy into the folder did not finish.** Plantoir counts that as a failure, even if part of the website was copied, and does not say the section was deployed. Deploy again. See [A deploy did not work](page:deploy-failed).
