using Plantoir.Core.Models;
using Plantoir.Views;

namespace Plantoir;

// The window's title bar (#996). The rule is MainWindowTitle; this file only
// says it again whenever the folder, the courses, the selection or the
// section's " — Edited" changes. Everything here runs on the interface thread
// except the question to the shell.
public sealed partial class MainWindow
{
    private string? _titleFolderPath;
    private string? _titleFolderShown;

    /// <summary>Says the title bar's words again from what is selected now.</summary>
    internal void ShowTitle()
    {
        if (IsClosed) return;
        if (_titleFolderPath != Workspace.WorkspacePath)
        {
            _titleFolderPath = Workspace.WorkspacePath;
            // The path's own last part at once; the shell's name for it when it answers.
            _titleFolderShown = _titleFolderPath is null ? null : new FolderCrumb(_titleFolderPath).DisplayName;
            if (_titleFolderPath is not null) _ = AskForTheFoldersName(_titleFolderPath);
        }
        bool edited = Workspace.Selection is SidebarSelection.SectionItem(var code, var number)
                      && DetailHost.Content is SectionDetailView page
                      && string.Equals(page.CourseCode, code, StringComparison.OrdinalIgnoreCase)
                      && page.SectionNumber == number && page.HasUnpublishedEdits;
        string title = MainWindowTitle.For(_titleFolderShown, Workspace.Selection, Workspace.Courses, edited);
        if (Title != title) Title = title;
    }

    private async Task AskForTheFoldersName(string folder)
    {
        string shown = await Task.Run(() => ExplorerName.Of(folder));
        if (IsClosed || _titleFolderPath != folder) return;   // another folder was opened meanwhile
        _titleFolderShown = shown;
        ShowTitle();
    }
}
