using System.Text.RegularExpressions;
using Plantoir.Core.Assist;

namespace Plantoir.Tests;

/// <summary>
/// The sidebar's rows and the menus are drawn from the list of scheduled
/// deploys Windows gave last; Windows is asked only off the window's thread, or
/// at a click (#1164: a letter in the Filter box held the window for seconds).
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ScheduledListLastReadTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = Path.Combine(Path.GetTempPath(), "plantoir-list-" + Guid.NewGuid().ToString("N"));
    private readonly FakeScheduler _scheduler;
    private string WorkingFolder => Path.Combine(_root, "folder");

    public ScheduledListLastReadTests()
    {
        Directory.CreateDirectory(WorkingFolder);
        _scheduler = new FakeScheduler(_root);
    }

    public void Dispose()
    {
        _scheduler.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    // ---- Helpers -------------------------------------------------------------------

    private int TimesAsked => _scheduler.Calls.Count(call => call == "/Query");

    // ---- Tests ---------------------------------------------------------------------

    [Fact]
    public void DrawingNeverAsksWindows_NotEvenWithNoList()
    {
        _scheduler.AddNew(WorkingFolder, "ICS3U", 1);
        Assert.Null(TaskScheduling.NextRunAsLastRead(WorkingFolder, "ICS3U", 1));
        Assert.Equal(0, TimesAsked);

        Assert.NotNull(TaskScheduling.NextRun(WorkingFolder, "ICS3U", 1));
        Assert.Equal(1, TimesAsked);
        TaskScheduling.ForgetTheList();
        Assert.NotNull(TaskScheduling.NextRunAsLastRead(WorkingFolder, "ICS3U", 1));
        Assert.Null(TaskScheduling.NextRunAsLastRead(WorkingFolder, "ICS3U", 2));
        Assert.Equal(1, TimesAsked);
    }

    [Fact]
    public async Task ADeploySetOrRemovedIsReadInTheBackgroundAndToldOnce()
    {
        var told = new SemaphoreSlim(0);
        void Told() => told.Release();
        TaskScheduling.ListChanged += Told;
        try
        {
            string name = _scheduler.AddNew(WorkingFolder, "ICS3U", 1);
            TaskScheduling.ForgetTheList();   // what setting and removing a deploy do
            Assert.True(await told.WaitAsync(TimeSpan.FromSeconds(30)), "the new list was never told");
            Assert.NotNull(TaskScheduling.NextRunAsLastRead(WorkingFolder, "ICS3U", 1));

            Assert.Null(TaskScheduling.RemoveByName(name));
            Assert.True(await told.WaitAsync(TimeSpan.FromSeconds(30)), "the removal was never told");
            Assert.Null(TaskScheduling.NextRunAsLastRead(WorkingFolder, "ICS3U", 1));
            Assert.Equal(0, told.CurrentCount);
        }
        finally { TaskScheduling.ListChanged -= Told; }
    }

    [Fact]
    public void AnAnswerThatFailedChangesNothingAndIsNotRemembered()
    {
        _scheduler.AddNew(WorkingFolder, "ICS3U", 1);
        Assert.NotNull(TaskScheduling.NextRun(WorkingFolder, "ICS3U", 1));
        TaskScheduling.ForgetTheList();
        TaskScheduling.SchtasksApartForTests = _ => (1, "", "ERROR: The service is not available.");
        try { Assert.Null(TaskScheduling.NextRun(WorkingFolder, "ICS3U", 1)); }
        finally { TaskScheduling.SchtasksApartForTests = null; }
        Assert.NotNull(TaskScheduling.NextRunAsLastRead(WorkingFolder, "ICS3U", 1));
        Assert.NotNull(TaskScheduling.NextRun(WorkingFolder, "ICS3U", 1));   // asked again at once
    }

    /// <summary>
    /// Every place in the app's own source that ASKS Windows, by the method it
    /// is in: each a click, or a sheet the click opened. A new one is added here
    /// only if no drawing of a row or a menu reaches it. Read as source: this
    /// suite cannot open a window.
    /// </summary>
    [Fact]
    public void OnlyAClickAsksWindowsOnTheWindowsThread()
    {
        var asking = new SortedSet<string>(StringComparer.Ordinal);
        string app = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");
        foreach (string file in Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            string method = "";
            foreach (string line in File.ReadLines(file))
            {
                if (Regex.Match(line, @"^    (?:public|internal|private|protected)[^=;(]*? (\w+)\(") is { Success: true } declared) method = declared.Groups[1].Value;
                if (line.TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                if (Regex.IsMatch(line, @"\b(TaskScheduling\.(NextRun|For|InFolder|All|MomentItWouldReplace|WhatSchedulingReplaces|Exists)|ScheduledDeployRemoval\.ScheduledSections|ScheduledRun\.StillToCome)\("))
                    asking.Add(Path.GetFileName(file) + " " + method);
            }
        }
        Assert.Equal(new[]
        {
            "AssistWindow.xaml.cs Begin",                     // what a scheduled card would replace
            "CourseSettingsView.xaml.cs SayWhatThereIsToDo",   // off the window's thread, after a save
            "SidebarPane.Menus.cs Perform",                    // Change and Remove, at the click
            "SidebarPane.xaml.cs AskWhenToDeploy",             // in the sheet, as a time is chosen
            "SidebarPane.xaml.cs Remove",                      // Remove Course's own question
            "SidebarPane.xaml.cs RemoveScheduledDeploy",       // at the click
            "SidebarPane.xaml.cs SetForNow",                   // Schedule Deploy, at the click
            "StartOfYearDialog.cs OfferAsync",                 // in the sheet, as it opens
        }, asking);

        string pane = File.ReadAllText(Path.Combine(app, "Views", "SidebarPane.xaml.cs"));
        Assert.Equal(2, Regex.Matches(pane, @"TaskScheduling\.NextRunAsLastRead\(").Count);   // a row's clock, and its menu
        Assert.Contains("TaskScheduling.NextRunAsLastRead(folder, courseCode, section)", File.ReadAllText(Path.Combine(app, "Views", "SidebarPane.Menus.cs")));
    }

    /// <summary>The list is read again at each event that can have changed it, and every window draws from it when it is different.</summary>
    [Fact]
    public void TheListIsReadAgainAtItsEvents()
    {
        string app = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");
        string window = Regex.Replace(File.ReadAllText(Path.Combine(app, "MainWindow.xaml.cs")), @"\s+", " ");
        Assert.Contains("TaskScheduling.ReadInTheBackground(); if (Workspace.State == WorkspaceState.Ready) Sidebar.Refresh();", window);   // the front
        Assert.Contains("if (args.PropertyName is nameof(WorkspaceViewModel.Courses)) TaskScheduling.ReadInTheBackground();", window);       // a folder read
        Assert.Contains("TaskScheduling.ListChanged += ScheduledListChanged;", window);
        Assert.Contains("TaskScheduling.ListChanged -= ScheduledListChanged;", window);
        string start = Regex.Replace(File.ReadAllText(Path.Combine(app, "App.xaml.cs")), @"\s+", " ");
        Assert.Contains("ScheduledPublishWatcher.RecordsChanged += () => { Plantoir.Core.Assist.TaskScheduling.ReadInTheBackground();", start);   // a deploy that ran
    }
}
