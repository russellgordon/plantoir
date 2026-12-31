---
id: undo
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/App/EditUndoCommands.swift
- mac-app/QuartzTeachers/Models/UndoMenuState.swift
- mac-app/QuartzTeachers/Models/Undo/UndoDeployOffer.swift
- mac-app/QuartzTeachers/Models/Undo/UndoDeployStep.swift
- contracts/shared-rules.json
- contracts/undo-action-steps.json
keywords:
- undo
- redo
- take back
- take it back
- put back
- reverse
- revert
- mistake
- wrong section
- undo a deploy
- undo publish
- greyed
- cannot undo
description: Undo in the Edit menu takes back the last thing you did in Plantoir, and Redo does it again. Each working folder keeps its own list.
---
Undo takes back the last thing you did in Plantoir. Redo does it again. This page says how to use both, what they cover, and what happens to a website that is already deployed.

## Take back the last action

1. Bring the window of the working folder to the front.
2. Open the Edit menu. Its first item names the action it would take back. After you publish pages, for example, it reads Undo Publish Pages.

{{picture:undo-1}}
alt: The Edit menu open, with the Undo item naming the last action and the Redo item below it.

3. Choose that item, or press {{key:editUndo}}. The whole action is taken back at once.
4. To take back the action before it, choose {{menu:editUndo}} again. Actions are taken back one at a time, newest first.

## Do it again

Choose {{menu:editRedo}}, or press {{key:editRedo}}. The item names the action it would do again.

Redo is offered until you take a new action. A new action removes what could be done again.

## One list for each working folder

Each working folder keeps its own list of actions, as two documents each keep their own.

- **Undo acts on the folder whose window is in front.** With two working folders open in two windows, bring the right window forward first.
- **One list covers every course in the folder.** When the newest action was in another course, the item adds that course's code in brackets. Plantoir shows that course after the action is taken back.
- **A change in Plantoir's Settings joins the list of the folder in front.** For such a change the item reads Undo, with no action named.

## What is on the list

An action you take through Plantoir that changes a course is on the list. These are some of them:

- publishing and hiding pages, with {{menu:publishPages}}, {{menu:hidePages}} or {{menu:publishClassForDate}};
- adding classes, with {{menu:addClass}};
- adding a section, with {{menu:addSection}};
- a change saved in Course Settings;
- removing a course, with {{menu:removeCourse}};
- restoring a course, with {{menu:courseRestoreFromBackup}};
- deleting a backup, with {{menu:courseDeleteBackup}};
- setting, changing or removing a scheduled deploy;
- deploying a section, with {{menu:deploy}};
- rolling a section over, with {{menu:rollOverToANewYear}}.

The list holds your recent actions, not every action you have ever taken. For anything older, restore the course from a backup. See [Back up a course and restore it](page:backups).

## What is not on the list

- **{{menu:courseBackUpNow}}.** It changes nothing in a course. To remove a backup you no longer want, choose {{menu:courseDeleteBackup}}.
- **What you write in Obsidian.** The list holds only what Plantoir did.
- **What you type in a text field in Plantoir.** While a text field has the cursor, Undo and Redo act on the typing in that field.
- **A deploy token.** Adding or changing a token in Settings is not on the list.

{{assistant}}
- **A change made by an outside assistant.** A change you make with the local assistant is on the list. A change an outside assistant makes is not.
- **Setting up an outside assistant.** It changes no course, so Undo does not take it back.
- **Sharing unit plans, or stopping the sharing.** Undo does not take either back. To close plans you shared, press {{control:sharePlanStopSharing}}. See [Share a unit plan with a colleague](page:share-plan).
{{/assistant}}

## When Undo is greyed

- **There is nothing to take back.** The item reads Undo, with no action named.
- **A {{sheet}} or a question is open.** Answer it or close it first.
- **A page has been changed since.** If a page the action changed was then edited outside Plantoir, the item still names the action and is greyed. Undo never takes away your later work.
- **The working folder cannot be reached.** This happens when the folder is on a drive that is not connected.
- **Plantoir is still working on that course.** Wait until it has finished.

Actions are taken back in order. While the newest action cannot be undone, the actions before it cannot be undone either. To get an earlier version of a course back, restore it from a backup.

## Undo and a website that is already deployed

Publishing and hiding change your course. Taking one of them back also changes your course, and not a website that is already deployed. Take back the deploy first, or deploy the section again.

### Take back a deploy

A deploy made from Plantoir is an action on the list. So is a scheduled deploy, once it has run. Because a deploy comes after the publishing it sends, Undo reaches the deploy first.

1. Choose {{menu:editUndo}} while the item names the deploy. The section's website is set back to the version before that deploy.
2. Choose {{menu:editUndo}} again to take back the publishing or hiding that came before it.

What the first step puts back depends on where the section deploys:

- **Cloudflare Pages or Netlify.** Plantoir makes the earlier version of the website the one that is shown, at the same address. On Cloudflare Pages, a page that was taken away can still open at its own address for a time. Check the address yourself if it matters.
- **GitHub Pages.** Plantoir sends the earlier website again, from the copy it keeps on this {{machine}}. A page that a browser already had open may go on showing the deploy you took back, for up to 10 minutes.
- **A section's first deploy to Cloudflare Pages, Netlify, or GitHub Pages.** There is no earlier website to go back to. The address stays, and it shows one page that says the class website is not available right now.
- **A folder on this {{machine}}.** The files the deploy replaced are put back, and the files it added are taken away. After a first deploy, that leaves the folder without the website. If you copy the folder to another place, copy it again.

{{menu:editRedo}} brings the website back to the deploy.

### When a deploy cannot be taken back

The item is greyed, and a line under it says why:

- **No internet connection.** The line says:
  {{say:shared-rules#undo.deployStep.words.undoGreyedNoInternet}}
- **The deploy token is gone from Settings.** The line asks you to add the token again. See [See, change or remove a deploy token](page:deploy-tokens).
- **Netlify no longer has the earlier website.** The line says:
  {{say:shared-rules#undo.deployStep.words.undoGreyedTooOld}}

For GitHub Pages, the item is also greyed when files of the earlier website that Plantoir kept on this {{machine}} are gone. To change that website, deploy the section again.

Plantoir may also answer with a message after you choose the item:

- **The place the website is kept did not answer.** Nothing in your course is changed, and the message ends:
  {{say:shared-rules#undo.deployStep.words.undoNotAnsweredNext}}
- **The website was changed after this deploy.** The message says:
  {{say:shared-rules#undo.deployStep.words.undoChangedSinceMessage}}
  To change the website, deploy the section again. Earlier actions can then no longer be undone.
- **Plantoir could not tell what the website showed before.** The message says:
  {{say:shared-rules#undo.deployStep.words.undoBeforeUnknownMessage}}
  Earlier actions can then no longer be undone.

### When the deploy is not on the list

A deploy made from another computer that shares the working folder is not on this folder's list. Undo then has no deploy to take back.

If taking back an action leaves one section's website showing what you undid, Plantoir asks whether to deploy that section now.

{{picture:undo-2}}
alt: The question Plantoir asks after an Undo when a section's website still shows what was undone, with the Deploy and Cancel buttons.

- {{control:undoDeployOfferDeploy}} deploys the section, as the section's own Deploy button does.
- {{control:undoDeployOfferCancel}} changes nothing. Deploy the section later, when you want its website to match.

Plantoir does not ask after a Redo, or when more than one section's website is affected. Deploy each section when you want its website to match your course.

## A page or folder named kept by Undo

Now and then a page or a folder that Undo is putting back finds another in its place, written there by you or by another program. Undo writes over neither. It keeps one of the two beside the other, under a name that ends in (kept by Undo). A later one has a number after that.

- It is a spare copy for you to look through, and its pages may be old ones.
- It stays in your working folder only. Plantoir never puts it on a class website, with everything in it.
- A folder kept this way is not offered under {{control:foldersWhoseWorkCountsForMarks}} in the course's settings, because its pages count for nothing.

## If it does not work

- **Plantoir says a page has been changed since.** A page the action changed was edited after the action. Nothing is changed. The message then says:
  {{say:shared-rules#undo.wording.editUndoEarlierChangesGone}}
- **Plantoir asks to close Obsidian.** Some actions rename or remove a course's folder when they are taken back. If that course is open in Obsidian, Plantoir asks to close Obsidian first. Cancel leaves everything as it is.
- **Plantoir says a file could not be changed.** The message names the cause, such as a locked file or a full disk, and says what to do. Then choose {{menu:editUndo}} again.

{{mac}}
When one of your own pages is locked, the message names the page and says how to put that right:

{{say:shared-rules#undo.wording.editUndoPageLocked ; action = Roll Over ; page = Unit 1, Day 3}}
{{/mac}}

{{windows}}
When one of your own pages is read-only, the message names the page and says how to change that:

{{say:shared-rules#undo.wording.editUndoPageReadOnlyOnWindows ; action = Roll Over ; page = Unit 1, Day 3}}
{{/windows}}

Redo says the same, with redo in place of undo. Plantoir never changes this on a page of yours for you.
