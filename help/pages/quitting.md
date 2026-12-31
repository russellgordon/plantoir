---
id: quitting
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Models/QuitConfirmation.swift
- mac-app/QuartzTeachers/App/AppDelegate.swift
- contracts/shared-rules.json
keywords:
- quit
- quitting
- close
- closing
- quit anyway
- keep working
- still deploying
- unfinished
- log out
- shut down
- restart
description: Plantoir asks before it quits when it is in the middle of work such as a deploy. What it asks about, what each answer does, and when it never asks.
---
When you quit while Plantoir is in the middle of certain work, it asks first. This page says what it asks about, and what each answer does.

## What Plantoir asks about

{{mac}}
When you choose {{menu:plantoirQuitPlantoir}} ({{key:plantoirQuitPlantoir}}), Plantoir asks only if this copy of Plantoir is in the middle of one of these:
{{/mac}}

{{windows}}
To quit Plantoir, close its last window. Plantoir asks only if this copy of Plantoir is in the middle of one of these:
{{/windows}}

- deploying a section;
- making a preview, until its first page appears;
- saving a copy of a course.

{{assistant}}
It also asks while it is sharing a course's unit plans, changing the password for the plans, or stopping the sharing. It asks while it is setting up an assistant's command-line tool as well.
{{/assistant}}

## What the question says

The question has two forms. Which one you see depends on how many kinds of work are running.

### One kind of work

The question says that Plantoir is still at work and names the work, for example deploying a section, with the section and the course named. When several sections are deploying, it gives their number.

Under that, it says what quitting now could leave unfinished.

- During a deploy:
  {{say:shared-rules#quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words.deployMessage}}
- While a preview is made or a copy of a course is saved, it says the work could be left unfinished. It adds that nothing on the class website changes.

{{picture:quitting-1}}
alt: The question Plantoir asks when you quit during a deploy, with the buttons Cancel and Quit Anyway.

{{assistant}}
For unit plans, the message names what each kind of work could leave:

- Sharing the plans: they stay as they were before the share began. Near the end of a share, the message is different:
  {{say:shared-rules#quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words.shareMessagePastTakingBack}}
- Changing the password: the new password may not be saved yet. Nothing is sent, so the shared plans do not change.
- Stopping the sharing: the plans' address could still be working. Stop the sharing again.

See [Share a unit plan with a colleague](page:share-plan).

While an assistant's tool is being set up, the message is:

{{say:shared-rules#quittingWhileWorkIsUnderWay.whileAnAssistantIsSetUp.words.message}}
{{/assistant}}

### Two or more kinds of work

When two or more kinds of work are running, such as a deploy and a preview being made, the question is a short list. Its title is:

{{say:shared-rules#quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words.severalThingsTitle}}

Under the words {{say:shared-rules#quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words.severalThingsMessage}} there is a row for each kind of work. The row names the work, and beside it says what quitting would do to that work:

- A deploy: {{say:shared-rules#quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words.rows.deploys.ifYouQuit}}
- A preview being made: {{say:shared-rules#quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words.rows.previews.ifYouQuit}}
- A copy of a course being saved: {{say:shared-rules#quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words.rows.copies.ifYouQuit}}

{{assistant}}
- Unit plans being shared: {{say:shared-rules#quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words.rows.shares.ifYouQuit}}
- Unit plans being shared, near the end: {{say:shared-rules#quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words.rows.shares.ifYouQuitPastTakingBack}}
- A password for the plans being changed: {{say:shared-rules#quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words.rows.passwordChanges.ifYouQuit}}
- The sharing being stopped: {{say:shared-rules#quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words.rows.stops.ifYouQuit}}
- An assistant's tool being set up: {{say:shared-rules#quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words.rows.setUps.ifYouQuit}}
{{/assistant}}

Several things of one kind share a row. Two sections deploying at once, with nothing else running, are one kind of work, so the first form is shown.

The buttons are the same in both forms.

## Cancel or Quit Anyway

- {{control:quitQuestionKeepWorkingButton}} keeps Plantoir open, and nothing is stopped. Pressing Escape chooses it too.
- {{control:quitQuestionQuitAnywayButton}} quits Plantoir. Plantoir does not stop a deploy on purpose, but the deploy may be left unfinished.

{{mac}}
Neither button is chosen by pressing Return, so a question you have not read is never answered by accident.
{{/mac}}

{{windows}}
The question opens with {{control:quitQuestionKeepWorkingButton}} ready, so pressing Enter or the Space bar keeps Plantoir open. A question you have not read never quits Plantoir by accident.
{{/windows}}

## When Plantoir does not ask

- **A preview that is only open.** Quitting stops Plantoir's previews, as {{control:stopPreview}} does.
- **Work that belongs to another program.** A scheduled deploy, or a command typed in Terminal, is not Plantoir's to ask about.
- **When the {{machine}} is logging out, restarting or shutting down.** Plantoir never holds the {{machine}} up with a question.
- **{{menu:getReadyForStartOfYear}}.** Plantoir finishes it, then quits.
- **An update.** An update never stops you from quitting. See [Updating Plantoir](page:updates).

{{assistant}}
An assistant working from another app is another program's work too, and Plantoir does not ask about it.

Plantoir also does not ask while it is putting a stopped share of unit plans back by itself. It quits, and finishes putting the plans back the next time it opens.
{{/assistant}}
