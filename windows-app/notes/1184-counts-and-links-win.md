# 1184, piece B: counts for an assistant, and Links to Hidden Pages' table (Windows)

Started 10:38 on 2026-12-25, hard stop 13:08. From the Mac half, e5a867d89.

**Invariant.** When only some pages of a publish or a hide are done, an assistant counts them and never names them or the front page, and Links to Hidden Pages shows the teacher the same table with the same three buttons (rulings 225.8, 227.8, 225.G2).

## Premise check

- Windows still joined the pages' names for an assistant (`ChangeLeftPartWay.ListOf`). No "Front page" row anywhere: the front page is a recompute of the step, never one of its changes.
- The links checklist still said `publishStoppedPartWay` after its sheet had closed, with nothing to press.

## Guidance read live

- Microsoft, Dialog controls: "There can only be one ContentDialog open per window at a time." So the table is the same dialog's content. "The 'do it' action button(s) should appear as the leftmost buttons. The safe, nondestructive action should appear as the rightmost button." "Three button dialogs are used when you present the user with two 'do it' actions and a 'don't do it' action." "The user presses the ESC button on the keyboard" is the close button: Not Now.
- Apple, Sheets: "Display only one sheet at a time from the main interface." Alerts: "up to three buttons". Buttons: "Assign the primary role to the button people are most likely to choose": Finish. Progress indicators: "Avoid labeling a spinning progress indicator."

## What was built

- `ChangeLeftPartWay`: every row is a label and a value, the pages counted; `PageRows` comes from the standing. `ListOf` is gone, with the contract's `pageListCases`.
- `NoteOnceFinished`: what the trail is still to say, called once by `ChangesLeftPartWay.Settle` when Finish has worked, from the dialog, the one-page message or the banner, also when another program's version was kept. Never for Put Everything Back, for a Finish that did not work, or when every page had been put back from another window.
- `RefusalForAPressThatStopped` carries `LeftPartWay`; a step that cannot be found again is its title alone.
- `LinksChecklistDialog`: the table (or the one-page message) with Finish, Put Everything Back and Not Now in the same dialog; `_settling` greys the three and refuses every close while one works; Escape, Not Now and the window closing hand it to the banner once. A window closed during a press or a button: Not Now when that ends, if anything is left.
- `ShowTheChangeLeftPartWay` reads the hidden pages' line again when the banner comes and when it goes.
- `linksChecklist.wording.pagesYouTicked` left the contract, with its constant on both platforms. The Mac's edit is two deletions, parsed and not built.

## Shared files, the lines

- `SectionVerbDialog.cs`: `KeepTheButtonsInView` only; its body is now `ChangeLeftPartWayDialog.KeepTheButtonsInView`, for both dialogs. Its keys and stages are unchanged.
- `SectionDetailView.xaml.cs`: untouched. The reading is in `SectionDetailView.LeftPartWay.cs`, in `ShowTheChangeLeftPartWay`.

## What proves what

- `UndoLinksChecklistStepTests` drives the press, the two buttons, the banner's Finish and the trail for real, against an unstopped press.
- Read from source only: the dialog's state while a button works, closing as Not Now, and the line read again. The window tests in `LinksChecklistUiTests` prove all three; `NothingClosesTheTableWhileFinishWorks` holds the Undo list's own lock, so Finish is at work for as long as it looks.

## Set aside, not built

- One page alone published from this list while another program saves it: the three-button message, as on the Mac.
