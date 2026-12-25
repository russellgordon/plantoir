---
id: quick-start
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/WorkspacePickerView.swift
- mac-app/QuartzTeachers/Views/Wizard/NewCourseWizardView.swift
- mac-app/QuartzTeachers/Views/CourseSettings/PublishingChoiceView.swift
- mac-app/QuartzTeachers/Views/Console/TaskProgressView.swift
- mac-app/QuartzTeachers/Views/Section/SectionDetailDeployedFolder.swift
- mac-app/QuartzTeachers/Models/BuilderWarmUp.swift
- contracts/shared-rules.json
- contracts/app-rules.json
keywords:
- quick start
- getting started
- get started
- start
- first website
- first site
- first course
- begin
- beginner
- new to Plantoir
- install
- download
- no account
- without an account
- empty folder
- tutorial
description: From an empty folder to a first class website, deployed to a folder on this {{machine}} and opened in your web browser, with no account.
---
This page takes you from an empty folder to a class website that you can read in your web browser. The website is deployed to a folder on this {{machine}}, so you need no account anywhere.

## What you need

- An empty folder for your courses. Plantoir calls it your working folder.
- A second empty folder, for the finished website.
- No account. You can put the website online later.

{{mac}}
Plantoir needs a Mac with Apple silicon and macOS 15.7.7 or later. Download Plantoir from [plantoir.app](https://plantoir.app), open the download, and drag Plantoir into your Applications folder.
{{/mac}}

{{windows}}
Plantoir needs a PC with Windows 10 or 11, 64-bit. Download the installer from [plantoir.app](https://plantoir.app) and run it.
{{/windows}}

{{assistant}}
An assistant is optional, and nothing on this page uses one. If you want one later, [Apply for GitHub's education benefits](page:github-education) is one place to start.
{{/assistant}}

## Choose your working folder

1. Open Plantoir. The window asks you to choose your working folder.
2. Press {{control:workingFolderPickerChooseFolder}} and choose the empty folder you made for your courses. Plantoir says the folder is empty, and asks whether to set it up.

{{picture:quick-start-1}}
alt: Plantoir's window after an empty folder is chosen, with the Set Up This Folder button.

3. Press {{control:workingFolderPickerSetUpThisFolder}}. When the folder is set up, the {{control:newCourseOrClub}} {{sheet}} opens by itself.

{{mac}}
The first time, if this Mac is connected to the internet, a line at the foot of the sidebar says:

{{say:app-rules#builderWarmUp.wording.statusLine}}

Carry on filling in the sheet while it shows.
{{/mac}}

{{picture:quick-start-2}}
alt: The New Course or Club {{sheet}}, open by itself once the folder is set up.

## Make a course

1. If you teach in British Columbia, choose it in {{control:newCourseSheetProvince}} first. It starts at {{control:newCourseSheetProvinceOntario}}.
2. In {{control:newCourseSheetCourseCode}}, type the code or the name of a subject you teach. The field suggests codes as you type. The rest of the {{sheet}} stays greyed until a code is in the field.
3. If the {{sheet}} shows {{control:newCourseSheetPrePopulateWithExampleContent}}, leave it turned on. You get working pages written for that subject, so the first website has something in it.

{{picture:quick-start-3}}
alt: The New Course or Club {{sheet}} with a code typed, and the switch that fills the new course with example content turned on.

4. Go down the {{sheet}} to the {{control:newCourseSheetDeployingPart}} part. Open {{control:deployingPartDeployTo}} and choose {{control:deployToAFolderOnThisMac}}. A window for choosing a folder opens.
5. Choose the empty folder you made for the finished website. Its location then shows in the {{sheet}}. To use a different folder, press {{control:deployingPartChooseFolderButton}}.

{{picture:quick-start-4}}
alt: The Deploying part of the New Course or Club {{sheet}}, set to a folder on this {{machine}}, with the folder's location and the Choose… button.

6. Leave everything else as it is, and press {{control:newCourseSheetCreateCourse}}. The {{sheet}} shows its progress while the new pages are made.

{{mac}}
The first time, this step can take a while. It waits until the work named at the foot of the sidebar has finished.
{{/mac}}

7. When it has finished, press {{control:wizardClose}}. Your new course is in the sidebar. It is open, and its Section 1 is selected.

## Preview the website

1. Check that Section 1 is selected in the sidebar, under your new course. If another row is selected, select Section 1.
2. Press {{control:previewButton}} in the toolbar. Plantoir says what it is doing while it makes the website.
3. Read the website when it appears in the window. Nothing has been sent anywhere yet.

{{picture:quick-start-5}}
alt: Section 1 selected in the sidebar and its website showing in the window, with the Preview and Deploy buttons in the toolbar.

The first preview on a {{machine}} takes longer than later ones. [The first preview is slow](page:slow-first-build) says why.

## Deploy to the folder

1. With Section 1 still selected, press {{control:deployButton}} in the toolbar.
2. If a {{sheet}} titled {{control:laterClassesTitle}} opens, leave every class ticked and press {{control:deployTicked}}. Ready-made pages come with classes that are published and dated through the term. Plantoir asks before it sends the later ones. [Classes dated after the next class, at Deploy](page:later-classes) says what the ticks mean.

{{picture:quick-start-6}}
alt: The {{sheet}} that asks about classes dated later, with every class ticked and the Deploy Ticked button.

3. Wait until the window says the deploy is done. The preview is stopped, and the window says that your website was deployed to a folder.

## Open the website in your browser

The finished deploy also says:

{{say:shared-rules#deployedFolderInBrowser.wording.renderNote}}

1. Press {{control:deployedFolderOpenInBrowser}}, under that sentence. The website opens in your web browser.

{{picture:quick-start-7}}
alt: The finished deploy to a folder in Section 1's window, with the Open in Browser button beside Show in Finder.

2. Click through the website as a student would. It is read from the folder you chose.

{{picture:quick-start-8}}
alt: A web browser showing the website from the folder.

3. When you have finished, go back to Plantoir and press {{control:deployedFolderStop}}, in the line at the top of Section 1's window.

[Open a section's site in your browser](page:open-in-browser) has more about this button.

## Where to go next

- **Find your way around.** [How Plantoir is organised](page:organised) explains the working folder, sections and the sidebar.
- **Write a page of your own.** See [Write a class page in Obsidian](page:write-in-obsidian).
- **Put the website where students can read it.** Upload the folder to your school's web space: see [Deploy to a folder for your school's web space](page:folder-deploy). Or deploy to an account of your own: see [Put your site online with Cloudflare Pages](page:cloudflare). You can change this choice at any time: see [Choose where a section deploys](page:destinations).

## If it does not work

- **A note about syncing shows above {{control:workingFolderPickerSetUpThisFolder}}.** The folder you chose is kept in sync by a service such as iCloud Drive, Dropbox or OneDrive. Plantoir works there, and the note says what syncing can mean. Press {{control:workingFolderPickerSetUpThisFolder}} to go on, or choose another folder. See [A working folder in iCloud Drive or Dropbox](page:synced-folder).
- **{{control:newCourseSheetCreateCourse}} is greyed.** The working folder is still being made ready. Rest the pointer on the button to read the reason, and wait a moment.
- **Red text shows beside {{control:newCourseSheetCreateCourse}}.** Something in the {{sheet}} needs attention, and the text says what.
- **{{control:deployedFolderOpenInBrowser}} is greyed in the toolbar.** Rest the pointer on it to read the reason. [Open a section's site in your browser](page:open-in-browser) lists the reasons.
