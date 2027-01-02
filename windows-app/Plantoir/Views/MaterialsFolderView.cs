using System;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// The Materials row: the folder where an assistant puts the materials it
/// makes for this course (#1257; <c>app-rules.json</c> →
/// <c>configurationRules.materialsFolderRow</c>; the mac's
/// <c>MaterialsFolderView</c>). At the end of Course Settings' Printing, and on
/// the page of a course kept for reference (ruling 383).
/// </summary>
internal sealed class MaterialsFolderView
{
    /// <summary>A folder was chosen for a course, here or in another window: every row on screen reads its course again.</summary>
    private static event Action? Chosen;

    /// <summary>What a page puts in itself. Collapsed while the course has no such row.</summary>
    public StackPanel Root { get; } = new() { Spacing = 4 };

    private readonly MainWindow _window;
    private readonly Course _course;
    private readonly Action<string?> _sayNotWritten;
    private readonly ChosenFolderRow _row;
    private readonly string _workingFolder;
    private MaterialsFolder.Location _location;
    private bool _asksOrWrites;
    private bool _listening;

    /// <param name="sayNotWritten">Shows, on the page, why a folder chosen was not taken; null takes what it said away.</param>
    public MaterialsFolderView(MainWindow window, Course course, Action<string?> sayNotWritten)
    {
        _window = window;
        _course = course;
        _sayNotWritten = sayNotWritten;
        _workingFolder = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(course.DirectoryPath)) ?? course.DirectoryPath;
        _location = MaterialsFolder.DefaultLocation(course.DirectoryPath);
        _row = new ChosenFolderRow(Root, CourseSettingsWording.MaterialsFolderLabel, "materialsFolderTrail",
                                   "materialsFolderChooseButton", "materialsFolderProblem",
                                   () => _ = ChooseAsync(), CourseSettingsWording.MaterialsFolderCaption);
        ReadAgain();
        Root.Loaded += (_, _) => { Listen(true); ReadAgain(); };
        // One that finds the row still loaded is WinUI's late one (see PublishingChoiceView).
        Root.Unloaded += (_, _) => { if (!Root.IsLoaded) Listen(false); };
    }

    /// <summary>
    /// Static events, so the row lets go of them when it leaves the screen, and
    /// when its window closes: WinUI does not always raise Unloaded then, and
    /// they would keep the closed window. Safe twice.
    /// </summary>
    private void Listen(bool listen)
    {
        if (listen == _listening) return;
        _listening = listen;
        if (listen)
        {
            _window.Activated += OnWindowActivated;
            _window.Closed += OnWindowClosed;
            Services.DriveChanges.Changed += ReadAgain;
            Chosen += OnNews;
            DeployFolders.Looks.Changed += OnLookedAt;
            MaterialsHolds.Looks.Changed += OnLookedAt;
            WorkingFolderDrive.Looks.Changed += OnLookedAt;
            OutsideAssistantPresence.Changed += OnNews;
            CourseActivity.FolderRenameChanged += OnLookedAt;
            CourseActivity.UndoHoldsChanged += OnLookedAt;
        }
        else
        {
            _window.Activated -= OnWindowActivated;
            _window.Closed -= OnWindowClosed;
            Services.DriveChanges.Changed -= ReadAgain;
            Chosen -= OnNews;
            DeployFolders.Looks.Changed -= OnLookedAt;
            MaterialsHolds.Looks.Changed -= OnLookedAt;
            WorkingFolderDrive.Looks.Changed -= OnLookedAt;
            OutsideAssistantPresence.Changed -= OnNews;
            CourseActivity.FolderRenameChanged -= OnLookedAt;
            CourseActivity.UndoHoldsChanged -= OnLookedAt;
        }
    }

    private void OnWindowClosed(object sender, WindowEventArgs args) => Listen(false);

    private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated) return;
        ReadAgain();
        _row.LookAgain();
    }

    /// <summary>On a thread of its own: the course's file may have changed.</summary>
    private void OnNews() => Root.DispatcherQueue?.TryEnqueue(ReadAgain);

    /// <summary>On a thread of its own: an answer, or something that greys Choose…, has changed.</summary>
    private void OnLookedAt() => Root.DispatcherQueue?.TryEnqueue(Show);

    /// <summary>
    /// An assistant writes the same file, so it is read again whenever the
    /// teacher may be coming back from one, and after every Undo, which draws
    /// the page again. Never on a timer.
    /// </summary>
    private void ReadAgain()
    {
        _location = MaterialsFolder.LocationOf(_course.DirectoryPath);
        DeployFolders.LookAt(_location.Path);
        MaterialsHolds.LookAt(_course.DirectoryPath);
        Show();
    }

    private void Show()
    {
        bool anAssistantIsInstalled = OutsideAssistantPresence.ClaudeIsInstalled || OutsideAssistantPresence.CodexIsInstalled
                                      || OutsideAssistantPresence.CopilotIsInstalled;
        Root.Visibility = MaterialsFolder.RowIsShown(_location, anAssistantIsInstalled) ? Visibility.Visible : Visibility.Collapsed;
        _row.Show(MaterialsFolder.Row(_location, DeployFolders.Row(_location.Path).Shown,
                                      MaterialsHolds.Of(_course.DirectoryPath), ReferenceCourse.ShownCode(_course)));
        // While something else changes the whole course, or a folder is being written, another cannot be.
        _row.CanChoose = !_asksOrWrites && !WorkingFolderDrive.IsAway(_workingFolder)
                         && !CourseActivity.LongChangeIsUnderWay(_workingFolder, _course.Code)
                         && !CourseActivity.CourseIsBeingUndone(_workingFolder, _course.Code);
    }

    private async Task ChooseAsync()
    {
        if (_asksOrWrites) return;
        _asksOrWrites = true;
        Show();
        try
        {
            string directory = _course.DirectoryPath;
            string workingFolder = _workingFolder;
            string? chosen = await Services.DeployFolderPicker.Ask(
                WinRT.Interop.WindowNative.GetWindowHandle(_window),
                path => MaterialsFolder.ChoiceProblem(path, workingFolder),
                () => MaterialsFolder.StartingFolder(directory));
            if (chosen is null) return;
            // Written to the course it was asked for, whatever page is on screen by now.
            await SayWhatCameOfIt(await MaterialsFolder.ChooseAsync(chosen, _course, DateOnly.FromDateTime(DateTime.Now)));
        }
        finally
        {
            _asksOrWrites = false;
            ReadAgain();
            Chosen?.Invoke();
        }
    }

    /// <summary>What kept a folder from being taken is said as the page's other settings say it (<c>savingSettings.whenAChangeIsWritten</c>).</summary>
    private async Task SayWhatCameOfIt(SettingWriteResult result)
    {
        switch (result)
        {
            case SettingWriteResult.Saved:
                _sayNotWritten(null);
                break;
            case SettingWriteResult.Refused refused:
                _sayNotWritten(refused.Sentence);
                break;
            case SettingWriteResult.CouldNotFinish couldNotFinish:
                SettingPutBackAnswer answer = await SettingPutBackAlert.AskAsync(couldNotFinish.Offer, ShowInTurn);
                _sayNotWritten(SettingPutBack.AnswerForTheMaterialsFolder(answer, couldNotFinish.Offer, _course));
                break;
            case SettingWriteResult.NotWritten:
                await ShowInTurn(new ContentDialog
                {
                    Title = CourseSettingsWording.CouldNotBeSavedTitle(ReferenceCourse.ShownCode(_course)),
                    Content = new TextBlock { Text = CourseSettingsWording.CouldNotBeSavedMessage, TextWrapping = TextWrapping.Wrap },
                    CloseButtonText = "OK",
                });
                break;
        }
    }

    private Task<ContentDialogResult?> ShowInTurn(ContentDialog dialog) =>
        DialogGate.ShowInTurnAsync(() => dialog, () => _window.IsClosed ? null : _window.Content.XamlRoot, () => !_window.IsClosed);
}
