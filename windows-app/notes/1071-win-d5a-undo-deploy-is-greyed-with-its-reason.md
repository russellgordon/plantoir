# #1071 D5a (Windows): Undo Deploy and Redo Deploy are greyed, with one line saying why

Started 21:40 (2026-12-18); hard stop 23:30 (110 minutes). Base 9ed5934a8 (D4a2's head: dev plus the two folder pieces of Undo Deploy).

## What landed

- `Plantoir.Core/Undo/UndoDeployGreying.cs` (new): `UndoDeployFacts` (the one facts seam: connected, token present, now; each null when it cannot be told; `KnowsNothing` never greys; `Live` knows nothing under the test host, xUnit loaded), `UndoDeployGreying.Reason(step, backward, facts, root)` (the mac's `UndoDeployGreying.reason`, 75-127: connected asked once per step, the token only when connected, the time once; `ChangedAfterTheUndo` false, D5b's), `MadeAt` (ISO 8601 with or without fractions), `UndoDeployNetwork` (`NetworkInterface.GetIsNetworkAvailable()`; only "no connection" reads offline), `UndoDeployTokens.IsSaved` (presence only).
- `UndoCredentialManager.IsSaved(target)` (`UndoWebsiteHostOverHttps.cs`): `CredRead`, then the blob's size only; the blob is never copied; `CredFree` at once. Not found (1168) is false; any other error is null (cannot tell, never greys). A Netlify token also reads present while the folder has deploy.ps1's legacy `courses\.internal\tokens.json` (deploy.ps1 still reads it and moves it into Credential Manager at the next deploy, 1626-1660), so it never greys wrongly.
- `UndoDoor.JudgeForTheMenu(backward, deployFacts)`: after the round-4 changed-since grey, a deploy that would be enabled is greyed, titled, with the reason. `UndoMenuJudged.Reason`, `UndoMenuItem.Reason`, `EditMenuItemShown.Reason` carry it; nothing else sets it, so ruling 10's plain grey and round 4's titled grey keep none.
- Held elsewhere wins, with no line (the mac's `answer`, `UndoMenuAnswer.swift` 626: `.heldElsewhere` before `.step`'s greying): `UndoMenuReading.WithHolds`.
- `EditUndoMenu` takes the facts (`deployFacts`, the app's `UndoDeployFacts.Live` from `ForTheApp`, passed on by `ForFolder`, so the assistant window's "undo that" is greyed the same). Every fact is read inside `JudgeOffTheUiThread`'s `Task.Run`.
- New refresh point: `NetworkChange.NetworkAvailabilityChanged` raises `EditMenuUndo.ListGivenBack` (the window already moves it to its own thread). Never a timer, never when the menu opens. Not proven live in the app (it is unpackaged, installed by Inno Setup, so the packaged-app question does not arise; switching the VM's network off was not tried tonight).
- `NamedGapLedger.cs` 957: `undo.websiteReachCases` replayed by `UndoDeployGreyedTests.TheWebsiteReachCasesReplay` (its one changed-after-the-Undo row through `UndoDeployStep.GreyedReason`, the step-level reason checked to give nothing for it yet: D5b's).
- Rider (D3a2's re-review): `UndoWebsiteHostOverHttpsTests.OneUndoDeployMakesExactlyOneHostAndUsesItForTheReadAndTheSwap`, through `EditUndoMenu.Choose`: a counting factory sees exactly one host, which got both the read-ahead and the roll-back.

## The drawing: left undrawn

The Windows menus draw no reason under any menu-bar item today. The "Available once ..." reasons (`SpecialNames.RenameCourseUnderWayMenuReason` and the rest, `CourseActivity.LongChangeMenuReason`) are shown beside buttons (`CourseSettingsView.xaml.cs` 839 to 848, `SaveStatus.Text`), never in a `MenuFlyoutItem`; `MainWindow.Menus.cs`, `MainWindow.Verbs.cs` and `MainWindow.xaml` have none. So, as the brief says, nothing new is drawn: `MainWindow.EditMenu.cs` is unchanged, the item is greyed with its title, and the reason is in the menu answer (`EditMenuItemShown.Reason`) for when Russell rules how it is drawn. No tooltip. No picture taken (there is nothing new to show).

Later the same evening Russell ruled the drawing (Round 40 number 3: a separate greyed line directly under the item, as `SidebarPane.xaml.cs` 1132-1134 and 1183-1184 do). It arrived after this piece was past its budget, so it is NOT built here: it is the next piece, in `MainWindow.EditMenu.cs` / `MainWindow.xaml` only, reading `EditMenuItemShown.Reason`.

## Proof (vmb, at 967abd020)

Red at the tests-first commit 9b42c1fd8: `UndoDeployGreyedTests` 13 of 15 failed. Green at 967abd020: UndoDeployGreyedTests 15/15, UndoWebsiteHostOverHttpsTests 19/19, UndoDeployStepTests 12/12, UndoDeployWebHostTests 16/16, EditUndoMenuTests 10/10, EditUndoCommandsTests 8/8, AssistUndoIsEditUndoTests 10/10, UndoWriterScanTests 4 passed 1 skipped, NamedGapLedgerTests 8/8. Must-fail rows: `vm-tools/guest/1071-wd5a-mustfail.json` (9), not run by the writer.

## Interface rules relied on

Apple HIG, Menus (read live 2026-12-18): "Show people when a menu item is unavailable." "An unavailable menu item often appears dimmed and doesn't respond to interactions." The greyed item keeps the step's title; Ctrl+Z on it does nothing (the window's existing `IsEnabled` path).

## Set aside (very unlikely; with the line that would show each)

- A credential whose blob is only spaces reads present here, while the host's own reader trims it to none: Undo Deploy offered, and the move is refused (the trail's `undo or redo refused` line).
- The credential store locked or not answering, or the network reading failing: offered; the move finds the truth (`undo or redo refused`, or D3a1's host alert).
- Connected but the host cannot be reached (a captive portal): offered; D3a1's "did not answer" alert.

## D5a2: the reason is a separate greyed line under the item (Round 40 number 3)

Started 21:57, hard stop 22:57. Branch `issue/949-d5a2-the-reason-is-a-line-under-it` from D5a's 137bb4a73.

- HIG Menus, read live 2026-12-18: "Show people when a menu item is unavailable." "An unavailable menu item often appears dimmed and doesn't respond to interactions." The greyed item keeps its title; the line is a second dimmed item that responds to nothing.
- Precedent copied: `SidebarPane.xaml.cs` 1132-1134 and 1183-1184, the note under Add Section: `new MenuFlyoutItem { IsEnabled = false, Visibility = Visibility.Collapsed }`, its `Text` set and `Visibility` switched at the same place the item's enabled state is set. It works as is in a menu-bar menu (`MenuBarItem.Items` takes the same `MenuFlyoutItem`).
- `MainWindow.EditMenu.cs`: `_editUndoLine` directly under Undo, `_editRedoLine` directly under Redo; `ApplyTheEditMenu` (the one place the titles and enabled states are set) calls `ShowTheLineUnder` for each from its own answer. No timer. `MainWindow.xaml` needed no change: the Edit menu's items are built in code.
- `EditMenuItemShown.LineUnder` (Core): the reason when greyed, else null, so the app's test project can reach it. The drawing itself is for the director to look at on screen; no screenshot was taken here.
- Screen reader: the precedent gives its note nothing; a disabled menu item is not reached by the keyboard, so the greyed item carries the reason as its `AutomationProperties.FullDescription`, cleared when there is none.
- Tests (`UndoDeployGreyedTests`, five new): seen red at 13f40b0cb (CS1061, `LineUnder` missing), green at add3308a9. Must-fail rows: `vm-tools/guest/1071-wd5a2-mustfail.json` (4).
- Rider (network refresh, `EditMenuUndo.cs` 106): subscribed once in the static constructor like the other app-wide refresh events; it only raises `ListGivenBack`, which the window takes off on `Closed` and moves to its own thread through `DispatcherQueue.TryEnqueue` then the async judge, as the lock-given-back point does. No timer, no new changeable static. Nothing changed.
- Found: D5a's `TheFactsAreReadOffTheUiThread` is flaky in VM B (1 of 3 runs red on add3308a9 and the code it tests is unchanged): under xUnit there is no UI thread, so the thread pool may run the judge on the test's own thread. Not fixed here (not this piece).
