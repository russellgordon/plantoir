using Plantoir.Core.Models;
using Plantoir.Views;

namespace Plantoir;

// The window's title bar (#996). The rule is MainWindowTitle; this file only
// says it again whenever the folder, the courses, the selection or the
// section's " — Edited" changes. Everything here runs on the interface thread
// except the question to the shell.
public sealed partial class MainWindow
{
    private readonly TitleFolderName _titleFolder = new();

    /// <summary>Says the title bar's words again from what is selected now.</summary>
    internal void ShowTitle()
    {
        if (IsClosed) return;
        // Over "Choose Your Working Folder" no folder is named, chosen or not.
        string? folder = HasAWorkingFolderOpen ? Workspace.WorkspacePath : null;
        if (_titleFolder.Show(folder) && folder is not null) _ = AskForTheFoldersName(folder);
        bool edited = Workspace.Selection is SidebarSelection.SectionItem(var code, var number)
                      && DetailHost.Content is SectionDetailView page
                      && string.Equals(page.CourseCode, code, StringComparison.OrdinalIgnoreCase)
                      && page.SectionNumber == number && page.HasUnpublishedEdits;
        string title = MainWindowTitle.For(_titleFolder.Shown, Workspace.Selection, Workspace.Courses, edited);
        if (Title != title) Title = title;
    }

    private async Task AskForTheFoldersName(string folder)
    {
        string shown = await Task.Run(() => ExplorerName.Of(folder));
        if (IsClosed) return;
        if (_titleFolder.Answer(folder, shown)) ShowTitle();
    }
}
