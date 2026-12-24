**The piece (3f-1): a `copilot` that is not GitHub's is never offered, and GitHub's own can be opened from every place Codex can.**

Branch `issue/884-copilot-win` from `origin/int/73-fourteenth-window` (a3d8ac20e). Written, not built: no compiler and no test has seen it. Measurements: `3f-measured.md` on `issue/884-a-copilot-door-win` (ca26f3914), whose first four parts this rests on.

## What is here
- `Core/Assist/CopilotLauncher.cs`, `CopilotIdentity.cs` (new); `OutsideDoor.StartAndTell` and `Opening`; the third flag in `OutsideAssistantPresence`; the third button in Fix with… and Plan a Unit; `Item.CourseReviseWithCopilot` and `SectionReviseWithCopilot` in the menu bar; `Views/SidebarPane.Copilot.cs` (a new file, so nothing of the pane's held files is touched).
- Contract, two commits of `contracts/` alone: `identity.onWindows` is Windows' check (it was a sentence saying Windows owes one), and the window note of the Copilot `reviseCases` case quotes its sentence as the two before it do. By reading: the Mac's `AppRulesContractTests` reads `identity`'s other keys one by one, and its `DoorCourseHoldTests` asks only that the note is there. Nothing for the Mac to copy.
- Ledger: `Reason884` and `Reason884Door` are gone with their entries. `Reason884Naming` stays.

## Left for whoever holds `SidebarPane.xaml.cs`: the row menu
In `ReviseItems`, after the Codex item:

```csharp
        if (OutsideAssistantPresence.CopilotIsInstalled)
            items.Add(Ruled(ruled, section is null ? SubjectMenuRules.Item.CourseReviseWithCopilot : SubjectMenuRules.Item.SectionReviseWithCopilot,
                MenuItem(CopilotLauncher.MenuItemTitle, Glyphs.Star, Selecting(row, () => _ = ReviseWithCopilot(course)))));
```

`CopilotIsInstalled` and not `CopilotLauncher.IsAvailable`: the launcher reads a signature, which a menu being built must not wait for. `ReviseWithPresenceTests.TheMenuBarDrawsEveryDoor_AndTheContextMenuStillAsks` gains `Assert.Contains("if (OutsideAssistantPresence.CopilotIsInstalled)", items);`. Until this is in, a right-click offers Claude and Codex only.

## Pieces left
- 3f-2, naming (`WorkLease.cs`, `plantoir-mcp`): must land before the release. Until it does, a course held by a Copilot session is said to be held by "Claude or Codex".
- 3f-3, the set-up engine; 3f-4, its pane and menu item (#903).

## What the brief says that the code no longer does
- The brief starts from `origin/dev`; the Planning tab (#801) is built, so Plan a Unit's third button is built here, not only its rule.
- `doorCourseHold`'s Copilot case no longer waits: the menu's hold is one hold for every item.
- The quit list, deploy accounts and selectable groups change nothing in this piece.

## For the clerk
App build first (`Plantoir.csproj`, x64), then:
- Unit: `CopilotLauncherTests`, `CodexLauncherTests`, `OutsideDoorTests`, `OutsideDoorRefusalTests`, `OutsideGreetingContractTests`, `OutsideGreetingOpenTests`, `UnitPlansGreetingTests`, `FixWithAssistantContractTests`, `PlanAUnitTests`, `PlanningTabTests`, `CoursePageTabsTests`, `SectionProblemsSourceTests`, `ReviseWithPresenceTests`, `SubjectMenusContractTests`, `SubjectMenuLayoutContractTests`, `SubjectMenuLayoutTests`, `DoorCourseHoldTests`, `UndoNothingStartsWhileUndoingTests`, `NamedGapLedgerTests`, `ContractTests`, `RealStateTripwireTests`, `UndoWriterScanTests`, `PlanInTheBrowserPressTests`.
- Window: `FixWithButtonsUiTests`, `PlanningTabUiTests` (`PlanAUnitAndReviseWithHandOverTheContractsWords`, `WithNoAssistantThePageIsItsSettingsAlone`), `MenuBarUiTests`.
- Must-fail: `vm-tools/guest/884-win-mustfail.json`.
- Worth a look: `ASignatureCountsOnlyWhenItIsValidAndItsMakersOwn` is the first use of `WinVerifyTrust` here. With winget's Copilot in the VM, `CopilotLauncher.FindCopilot()` should give the Links path; no test asks, since no VM has it.

## Set aside
- npm's shim: a Copilot that stops at once leaves its own message in the window and Plantoir adds no sentence.
- A `copilot.cmd` made by another tool than npm (pnpm, Volta) may name no package, and is then not offered.
- At the largest text sizes in the narrowest window, three Fix with… buttons in one line may be cut; not looked at.
- A course whose code ends in `-copilot` would share its Claude file's name with another course's Copilot file.
