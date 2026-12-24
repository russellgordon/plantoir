**The piece (3f-1): a `copilot` that is not GitHub's is never offered, and GitHub's own can be opened from every place Codex can.**

Branch `issue/884-copilot-win` from `origin/int/73-fourteenth-window` (a3d8ac20e). Written, not built: no compiler and no test has seen it. Measurements: `3f-measured.md` on `issue/884-a-copilot-door-win` (ca26f3914), whose first four parts this rests on.

## What is here
- `Core/Assist/CopilotLauncher.cs`, `CopilotIdentity.cs` (new); `OutsideDoor.StartAndTell` and `Opening`; the third flag in `OutsideAssistantPresence`; the third button in Fix with… and Plan a Unit; `Item.CourseReviseWithCopilot` and `SectionReviseWithCopilot` in the menu bar; `Views/SidebarPane.Copilot.cs` (a new file, so nothing of the pane's held files is touched).
- Contract, two commits of `contracts/` alone: `identity.onWindows` is Windows' check (it was a sentence saying Windows owes one), and the window note of the Copilot `reviseCases` case quotes its sentence as the two before it do. By reading: the Mac's `AppRulesContractTests` reads `identity`'s other keys one by one, and its `DoorCourseHoldTests` asks only that the note is there. Nothing for the Mac to copy.
- Ledger: `Reason884` and `Reason884Door` are gone with their entries. `Reason884Naming` left with 3f-2, below.

## Left for whoever holds `SidebarPane.xaml.cs`: the row menu
In `ReviseItems`, after the Codex item:

```csharp
        if (OutsideAssistantPresence.CopilotIsInstalled)
            items.Add(Ruled(ruled, section is null ? SubjectMenuRules.Item.CourseReviseWithCopilot : SubjectMenuRules.Item.SectionReviseWithCopilot,
                MenuItem(CopilotLauncher.MenuItemTitle, Glyphs.Star, Selecting(row, () => _ = ReviseWithCopilot(course)))));
```

`CopilotIsInstalled` and not `CopilotLauncher.IsAvailable`: the launcher reads a signature, which a menu being built must not wait for. `ReviseWithPresenceTests.TheMenuBarDrawsEveryDoor_AndTheContextMenuStillAsks` gains `Assert.Contains("if (OutsideAssistantPresence.CopilotIsInstalled)", items);`. Until this is in, a right-click offers Claude and Codex only.

A row's menu is built with the row, and the answer about Copilot arrives after the rows are drawn, so the same commit changes `AssistantPresenceChanged` in `MainWindow.Menus.cs`; without it Copilot is missing from a right-click after launch:

```csharp
    private void AssistantPresenceChanged() =>
        DispatcherQueue.TryEnqueue(() =>
        {
            if (IsClosed) return;
            ApplyMenuEnablement();
            // A row's own menu is built with the row (#884).
            if (Workspace.State == WorkspaceState.Ready) Sidebar.Refresh();
        });
```

and the same test gains, on the text of `MainWindow.Menus.cs`:

```csharp
        var presence = Regex.Match(menus, @"private void AssistantPresenceChanged\(\)(?<body>.*?)\n        \}\);", RegexOptions.Singleline);
        Assert.True(presence.Success, "AssistantPresenceChanged was not found in MainWindow.Menus.cs.");
        Assert.Contains("if (Workspace.State == WorkspaceState.Ready) Sidebar.Refresh();", presence.Groups["body"].Value);
```

## Left in `SidebarPane.Copilot.cs`: the click, off the interface thread
`ReviseWithCopilot` still calls `CopilotLauncher.Open`. It uses the remembered answer, so it reads the program only when Copilot has updated itself since Plantoir last looked. In place of that one line:

```csharp
        var opening = await CopilotLauncher.OpenAsync(folder, course.Code, course.Configuration.ShownCourseName, unitPlans: UnitPlansToMention(course));
```

`CoursePageTabsTests` (the line that quotes this call) changes to `await CopilotLauncher.OpenAsync(` with it. The two comments in `SidebarPane.xaml.cs` that say "a Claude or Codex session" (above `SessionKeptLines` and `KeptSentence`) become "an outside session".

## Measured
2026-12-23, Windows VM A (Windows 11, 26300, ARM64), Copilot 1.0.129 from winget: `copilot.exe` is `Valid`, `CN="GitHub, Inc.", O="GitHub, Inc.", L=San Francisco, S=California, C=US`, issued by Microsoft ID Verified CS EOC CA 03, a short-lived signing service: match the organisation and `Valid`, never the issuer or a thumbprint. winget's program is reached through `%LOCALAPPDATA%\Microsoft\WinGet\Links\copilot.exe`.

Not measured: the signature read as it now is, with Windows kept off the network (`CopilotIdentity.VerifyFlags`). On a PC that has never held the root of Microsoft's signing service, GitHub's own Copilot may read as not valid and not be offered.

## Pieces left
- 3f-3, the set-up engine; 3f-4, its pane and menu item (#903).

## What the brief says that the code no longer does
- The brief starts from `origin/dev`; the Planning tab (#801) is built, so Plan a Unit's third button is built here, not only its rule.
- `doorCourseHold`'s Copilot case no longer waits: the menu's hold is one hold for every item.
- The quit list, deploy accounts and selectable groups change nothing in this piece.

## For the clerk
App build first (`Plantoir.csproj`, x64), then:
- Unit: `CopilotLauncherTests`, `CodexLauncherTests`, `OutsideDoorTests`, `OutsideDoorRefusalTests`, `OutsideGreetingContractTests`, `OutsideGreetingOpenTests`, `UnitPlansGreetingTests`, `FixWithAssistantContractTests`, `PlanAUnitTests`, `PlanningTabTests`, `CoursePageTabsTests`, `SectionProblemsSourceTests`, `ReviseWithPresenceTests`, `SubjectMenusContractTests`, `SubjectMenuLayoutContractTests`, `SubjectMenuLayoutTests`, `DoorCourseHoldTests`, `UndoNothingStartsWhileUndoingTests`, `NamedGapLedgerTests`, `ContractTests`, `RealStateTripwireTests`, `UndoWriterScanTests`, `PlanInTheBrowserPressTests`, `DialogTitleScanTests`.
- Window: `FixWithButtonsUiTests`, `PlanningTabUiTests` (`PlanAUnitAndReviseWithHandOverTheContractsWords`, `WithNoAssistantThePageIsItsSettingsAlone`), `MenuBarUiTests`.
- Must-fail: `vm-tools/guest/884-win-mustfail.json`.
- Worth a look: `ASignatureCountsOnlyWhenItIsValidAndItsMakersOwn` is the first use of `WinVerifyTrust` here. With winget's Copilot in the VM, `CopilotLauncher.FindCopilot()` should give the Links path, with Windows kept off the network too; no test asks, since no VM has it.

## Set aside
- npm's shim: a Copilot that stops at once leaves its own message in the window and Plantoir adds no sentence.
- A `copilot.cmd` made by another tool than npm (pnpm, Volta) may name no package, and is then not offered.
- At the largest text sizes in the narrowest window, three Fix with… buttons in one line may be cut; not looked at.
- A course whose code ends in `-copilot` would share its Claude file's name with another course's Copilot file.

# 3f-2, the naming

**Line 4 is written before line 5, always. An assist lease with a key on line 4 reads as gone, and then two assistants can change one course at once.**

Written, not built, on the same branch.

## What is here
- `Core/Assist/OutsideAssistantNaming.cs` (new): the names, the reading of a key, and `Named`. `WorkLease`: `Take(…, assistant:)`, `HeldFile.Body`, `ReadAssistant`, `Other.Assistant`. `AssistWorkspace.HoldForTheConversation`: what `plantoir-mcp`'s `Program.cs` did by itself, now with the key. `CourseActivity.RevisingAssistant`; `BackupsOfSessions` in `BackupDeleter.cs`; the nine sentences in `AssistWording` take the name.
- Contract, one commit: two sentences that said Windows writes no fifth line yet. No rule or case changed; nothing for the Mac to copy.
- Ledger: `Reason884Naming` and its ten entries are gone.

## Left for whoever holds `SidebarPane.xaml.cs`: two kept-backup sentences
Until this is in, the two alerts after a delete that kept a session's backup name all three assistants, which is true but does not say which. Everything else, that delete's trail line included, names the one at work.
- `FinishBackupDeletion`: `.Concat(SessionKeptLines(keptBySession, madeBySessions))`.
- `SessionKeptLines(IReadOnlyList<BackupItem> kept, BackupsOfSessions sessions)`: the first `Select` gains `Assistant: sessions.AssistantNamed(group)`, and both `AssistWording` calls gain `, entry.Assistant`.
- `KeptSentence`: `var sessions = HeldBackups.ByOtherSessions(folder);`, then `sessions.Contains(full) ? AssistWording.FinishTheClaudeSessionToDeleteItsBackup(item.CourseCode, sessions.AssistantNamed(new[] { item }))`.
- Then take the default value off the `assistant` parameter of the two `FinishTheClaudeSessionToDeleteItsBackup(s)` in `AssistWording.cs`, so no caller can leave the name out.

## For the clerk
- Build the solution (the app, `Plantoir.Mcp` and both test projects: `AssistWording` signatures changed).
- Unit, added to the list above: `WorkLeaseContractTests`, `AssistTests`, `BackupsContractTests`, `LauncherLeaseTests`, `MachineWorkTests`, `CourseRestoreGreysTests`, `WholeCourseRestoreInTheBackgroundTests`, `SectionRowMarkTests`, `StateDirHandOnTests`, `ReferenceRefusalTests`, `MissingSectionTests`, `UndoActionStepTests`, `DeployWhileItsSectionDeploysTests`. `DoorCourseHoldTests` holds the new tests.
- Window: `RestoreSectionDialogUiTests`. No new window test: the sentences stand where they stood.
- Must-fail: rows 13 to 22 of `884-win-mustfail.json`.

## Set aside
- A second hold on one course by the same server process keeps the first one's key.
- A session that ends between the look for a hold and the look for its name is refused in the assistant window's words, as before this piece.
