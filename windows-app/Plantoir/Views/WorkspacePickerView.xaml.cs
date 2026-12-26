using System.IO;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// The whole-window folder picker. Four states: choosing (header + button),
/// empty-folder confirmation, silent non-workspace (an unfinished choice is
/// NOT an error), and genuine problems in red.
/// </summary>
public sealed partial class WorkspacePickerView : UserControl
{
    private MainWindow _window = null!;

    public WorkspacePickerView()
    {
        InitializeComponent();
        StatusColour.PutItsMarkBefore(ProblemRow, ProblemText);
    }

    public void Attach(MainWindow window) => _window = window;

    private bool _isSettingUp;

    /// <summary>Set Up This Folder is greyed while the folder's drive is not connected (#1068, ruling 225.5), and while it runs. The window says when the drive goes or is back.</summary>
    internal void ShowWhetherTheFolderIsThere() =>
        InitializeButton.IsEnabled = !_isSettingUp && !WorkingFolderDrive.IsAway(_window.Workspace.WorkspacePath);

    public void Refresh()
    {
        var workspace = _window.Workspace;
        bool offerInitialize = workspace.State == WorkspaceState.CanBeInitialized
                               && workspace.WorkspaceProblem is null;

        Header.Visibility = offerInitialize ? Visibility.Collapsed : Visibility.Visible;
        InitializeOffer.Visibility = offerInitialize ? Visibility.Visible : Visibility.Collapsed;
        InitializeButton.Visibility = offerInitialize ? Visibility.Visible : Visibility.Collapsed;
        ShowWhetherTheFolderIsThere();
        ChooseButton.Content = offerInitialize ? "Choose a Different Folder…" : "Choose Folder…";

        if (offerInitialize && workspace.WorkspacePath is { } path)
        {
            ChosenTrail.Show(path);
        }

        NotReopenedText.Text = workspace.NotReopenedSentence ?? "";
        NotReopenedText.Visibility = workspace.NotReopenedSentence is null || offerInitialize
            ? Visibility.Collapsed : Visibility.Visible;

        ProblemText.Text = workspace.WorkspaceProblem ?? "";
        ProblemText.Visibility = workspace.WorkspaceProblem is null ? Visibility.Collapsed : Visibility.Visible;
        // WorkspaceState.Unrecognized deliberately shows the choosing state
        // with no message: the guidance above already says what to pick.
    }

    private void Choose_Click(object sender, RoutedEventArgs e) =>
        _window.OpenWorkingFolder_Click(sender, e);

    private async void Initialize_Click(object sender, RoutedEventArgs e)
    {
        if (!await _window.TheFolderIsThereAsync() || _isSettingUp) return;   // #1068, ruling 225.5; a second press while the disk was asked
        _isSettingUp = true;
        ShowWhetherTheFolderIsThere();
        ChooseButton.IsEnabled = false;
        InitializeButton.Content = "Setting up…";
        try
        {
            await _window.Workspace.InitializeWorkspaceAsync();
            _window.SyncNoticeAnsweredBySetUp();
            _window.ApplyState();
            if (_window.Workspace.State == WorkspaceState.Ready && _window.Workspace.WorkspaceProblem is null)
                _ = _window.SidebarPane.OpenNewCourseWizard();
        }
        finally
        {
            _isSettingUp = false;
            ShowWhetherTheFolderIsThere();
            ChooseButton.IsEnabled = true;
            InitializeButton.Content = "Set Up This Folder";
        }
    }
}
