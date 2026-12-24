# #1172 on Windows: the Mac's words for shared controls, and how late a scheduled deploy may still run

Branch `issue/1172-win-words-and-late-deploy`, from `origin/int/74-fifteenth-window` 6c54036da, 2026-12-24. Written, not built: no machine. No contract change.

## Piece 1: the same control, the same words

| Control | Was | Is | File in `windows-app/Plantoir` |
|---|---|---|---|
| Preview toolbar, Back | Go back a page | Back | `Views/SectionDetailView.xaml` |
| Forward | Go forward a page | Forward | same |
| Reload | Reload this page | Reload | same |
| Surname and website address questions | Save and Continue | Continue | `Views/TaskProgressView.xaml.cs`, and a share's in `Views/PlanShareDialog.cs` |
| Settings, Deploying | Cloudflare Account ID | Account ID | `Views/DeployingSettingsPane.cs` |
| New Course, a club | Short label beside emoji (≤ 12 characters) | Short label | `Views/NewCourseDialog.cs` |
| The map's second switch | Include explanations on Curriculum Coverage page | Explain the map on the page | `Views/CourseSettingsView.xaml.cs`, `Views/NewCourseDialog.cs` |
| Report not saved, title | Could not save report | The report could not be saved | `MainWindow.xaml.cs` |
| Report not saved, its sentence | Plantoir could not gather the report files to save. | Nothing was written. Try saving it somewhere else — your Desktop is usually a safe choice. | `MainWindow.xaml.cs` |
| All Backups, one chosen | Delete 1 Backup | no change: it was the contract's already | |
| Set School Year's button | Save | **owed, below** | `Views/SidebarPane.Reference.cs` |

- The three toolbar buttons keep their tooltips ("Go back a page" and so on): the Mac's tooltips say the same.
- The limit of 12 left the Short label's name, so the Mac's caption is under the box: "Shown beside the emoji — 12 characters at most".
- `help/controls.json` recorded the All Backups button by its right-click menu's words; it now has the button's on the Mac too.
- `SameWordsAsTheMacTests` holds each to `help/controls.json`, whose `label` every Help build holds to the Swift source.

### Owed: Set School Year (`SidebarPane.Reference.cs` was not this piece's to edit)

All four in ONE commit, or the Help build fails:

1. `windows-app/Plantoir/Views/SidebarPane.Reference.cs`, in `SetSchoolYear`: `PrimaryButtonText = "Save",` becomes `PrimaryButtonText = "Set School Year",`
2. `help/controls.json`, `setSchoolYearSheetSetSchoolYearButton`, `windows`: `"label": "Save"` becomes `"label": "Set School Year"`.
3. `SameWordsAsTheMacTests`, one more row:
   `[InlineData("setSchoolYearSheetSetSchoolYearButton", "Views/SidebarPane.Reference.cs", @"PrimaryButtonText = ""WORDS"",\s+CloseButtonText = ""Cancel"",")]`
4. The same method in `SidebarPane.Reference.cs`: `Title = $"File {shown} under a school year",` becomes `Title = $"Which school year was {shown} taught in?",` and `SameWordsAsTheMacTests` gains:

```csharp
    /// <summary>The Set School Year sheet's title, the course's code filled in on each.</summary>
    [Fact]
    public void TheSetSchoolYearSheetAsksTheMacsQuestion()
    {
        string mac = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "mac-app", "QuartzTeachers", "Views", "Wizard", "SetSchoolYearSheet.swift"));
        string windows = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.Reference.cs"));
        Match asked = Regex.Match(mac, @"\.sheetTitle\(""([^""]*)""\)");
        Assert.True(asked.Success, "the Mac's title is not where it was");
        Assert.Contains("Title = $\"" + asked.Groups[1].Value.Replace(@"\(course.displayCode)", "{shown}") + "\",", windows);
    }
```

## Piece 2: how late a scheduled deploy may still run

- **Where:** Course Settings, last under Deploying, after the destinations; not in New Course. A combo box, 1 day, 3 days, 1 week, 2 weeks, the contract's caption under it with "this PC". Nothing greys it, as on the Mac.
- **Writes** `scheduled_deploy_may_run_late_days`, at once, through the page's autosave. Absent or unknown shows 1 week and writes nothing.
- **Undo:** one Save Course Settings step holding that one key.
- **Files:** `CourseConfiguration.cs`, `CourseSettingsWording.cs`, `CourseSettingsView.xaml.cs`.
- **HIG, Pop-up buttons** (read 2026-12-24): "Use a pop-up button to present a flat list of mutually exclusive options or states", "Provide a useful default selection", and "use an introductory label". WinUI's control for that is the combo box.

## A report that cannot be saved (the review's M1)

- `ProblemReportBuilder.SaveAt` answers Saved, NothingToReport or CouldNotBeSaved and throws neither an `IOException` nor an `UnauthorizedAccessException`; the window saves through it alone, off its own thread. Before, a failed save threw out of Help > Report a Problem.
- The zip is written beside the place chosen and moved in whole. On a failure that file goes, and so does the empty file the save panel made; an earlier report stays as it was.
- Nothing to put in it says "Nothing to report yet"; the last alerts take their turn through `DialogGate.ShowInTurnAsync`.

## For a clerk

1. Build the app project.
2. `SameWordsAsTheMacTests`, `ProblemReportSaveTests`, `ProblemReportTests`, `ReportOfferTests`, `InstallerLogForReportTests`, `ScheduledDeployLatenessSettingTests`, `ScheduledRunTests`, `ScheduledDeployTests`, `CourseSettingsShapesTests`, `SettingsAutosaveTests`, `ClubShortLabelTests`, `FileFormatContractTests`, `HelpMenuWordsTests`, and the class that runs Help's own tests.
3. Must-fail rows: `vm-tools/guest/1172-win-mustfail.json`, 20.
4. Window tests: `ScheduledDeployLatenessUiTests` (never run), `SidebarNamesUiTests`, `CourseSettingsAutosaveUiTests`.
