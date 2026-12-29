using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// The page's Curriculum connections (#1070): it owns the choice, which
/// outlives each drawing of the form, and makes the change a press asks for.
/// </summary>
public sealed partial class CourseSettingsView
{
    /// <summary>The course's form, whether it can be chosen, and the press.</summary>
    private readonly CurriculumConnectionsChoice _connections;

    /// <summary>The row as the form last drew it.</summary>
    private CurriculumConnectionsSettingsView? _connectionsRow;

    /// <summary>The expectations in the pictures; empty until they have been read.</summary>
    private IReadOnlyList<CurriculumConnectionExample.Expectation> _connectionsExample = Array.Empty<CurriculumConnectionExample.Expectation>();

    /// <summary>Counts the readings, so that a slower earlier one never replaces a later.</summary>
    private int _exampleReadings;

    /// <summary>The form is being drawn: the row in it, and its pictures read again, since a curriculum folder may have been chosen.</summary>
    private CurriculumConnectionsSettingsView NewConnectionsRow()
    {
        _ = ReadTheConnectionsExample();
        return new CurriculumConnectionsSettingsView(_connections, _connectionsExample, form => _ = ChangeTheConnections(form));
    }

    private async Task ReadTheConnectionsExample()
    {
        int reading = ++_exampleReadings;
        try
        {
            IReadOnlyList<CurriculumConnectionExample.Expectation> read = await CurriculumConnectionExample.ShownAsync(_course);
            if (reading != _exampleReadings || read.SequenceEqual(_connectionsExample)) return;
            _connectionsExample = read;
            _connectionsRow?.Show(read);
        }
        catch (Exception error) { App.LogDiagnostic($"the expectations in Course Settings' pictures were not read: {error.Message}"); }
    }

    private void ShowTheConnections()
    {
        _connectionsRow?.Draw();
        ShowTheChangeLeftPartWay();
    }

    /// <summary>Something the choices wait for may have begun or ended, here or in another program: raised on any thread.</summary>
    private void OnWhatTheConnectionsWaitForChanged() => DispatcherQueue?.TryEnqueue(ShowTheConnections);

    private void FollowWhatTheConnectionsWaitFor(bool follow)
    {
        CourseActivity.PublishChanged -= OnWhatTheConnectionsWaitForChanged;
        CourseActivity.PreviewChanged -= OnWhatTheConnectionsWaitForChanged;
        CourseActivity.FolderRenameChanged -= OnWhatTheConnectionsWaitForChanged;
        CourseActivity.UndoHoldsChanged -= OnWhatTheConnectionsWaitForChanged;
        LeaseWatcher.Changed -= OnWhatTheConnectionsWaitForChanged;
        ChangesLeftPartWay.Current.Changed -= OnWhatTheConnectionsWaitForChanged;
        if (!follow) return;
        CourseActivity.PublishChanged += OnWhatTheConnectionsWaitForChanged;
        CourseActivity.PreviewChanged += OnWhatTheConnectionsWaitForChanged;
        CourseActivity.FolderRenameChanged += OnWhatTheConnectionsWaitForChanged;
        CourseActivity.UndoHoldsChanged += OnWhatTheConnectionsWaitForChanged;
        LeaseWatcher.Changed += OnWhatTheConnectionsWaitForChanged;
        ChangesLeftPartWay.Current.Changed += OnWhatTheConnectionsWaitForChanged;
        ShowTheConnections();
    }

    /// <summary>
    /// A press on a button: the whole course is changed at once, or nothing is
    /// and the dialog says why, whatever the window shows by then: Planning,
    /// another page, or this course read again. Try Again makes the whole
    /// change from the start. Nothing is said when it has worked.
    /// </summary>
    private async Task ChangeTheConnections(CurriculumConnectionForm chosen)
    {
        while (true)
        {
            // The course may have been read again whole while the dialog was up.
            CourseSettingsView page = PageOnScreen ?? this;
            SaveThatStopped? stopped;
            try { stopped = await page._connections.ChooseAsync(chosen); }
            catch (CurriculumConnectionsLeftPartWayException partWay)
            {
                stopped = await SayTheChangeLeftPartWay(partWay.Left);
                if (stopped is null) return;
            }
            catch (Exception error)
            {
                // One left part way that can no longer be found. The support log has its line, and the button has gone back.
                App.LogDiagnostic($"the curriculum connections were not changed: {error.Message}");
                return;
            }
            if (stopped is null)
            {
                await Plantoir.ViewModels.WorkspaceViewModel.OtherCopiesReread(page._course.ConfigFilePath, page.Config);
                return;
            }
            FactsQuestion said = stopped.AsQuestion;
            var dialog = new ContentDialog
            {
                Title = said.Title,
                Content = FactsQuestionDialog.Body(said, "curriculumConnectionsStopped", reportsAProblem: true),
                PrimaryButtonText = said.Action,
                CloseButtonText = said.Cancel,
                DefaultButton = ContentDialogButton.Primary,
            };
            dialog.Resources["ContentDialogMinWidth"] = FactsQuestionDialog.Width;
            dialog.Resources["ContentDialogMaxWidth"] = FactsQuestionDialog.Width;
            AutomationProperties.SetAutomationId(dialog, "curriculumConnectionsStoppedDialog");
            // The window's, never the form's, which is away while Planning shows.
            ContentDialogResult? answer = await DialogGate.ShowInTurnAsync(() => dialog, () => _window.IsClosed ? null : _window.Content?.XamlRoot, () => !_window.IsClosed);
            if (answer != ContentDialogResult.Primary) return;
        }
    }
}
