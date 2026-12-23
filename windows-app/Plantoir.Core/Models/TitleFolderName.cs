namespace Plantoir.Core.Models;

/// <summary>
/// The working folder's name for the title bar (#996): the last part of its
/// path at once, then File Explorer's name for it (<see cref="ExplorerName"/>)
/// when the shell answers. An answer for a folder no longer shown is dropped.
/// Used on the interface thread only.
/// </summary>
public sealed class TitleFolderName
{
    private string? _folder;

    /// <summary>The name to show; null with no working folder open.</summary>
    public string? Shown { get; private set; }

    /// <summary>Goes over to a folder, or to none; true when it is another one, whose name the shell is still to be asked for.</summary>
    public bool Show(string? folder)
    {
        if (_folder == folder) return false;
        _folder = folder;
        Shown = folder is null ? null : new FolderCrumb(folder).DisplayName;
        return true;
    }

    /// <summary>The shell's name for a folder; false, and nothing changed, when that folder is no longer the one shown.</summary>
    public bool Answer(string folder, string name)
    {
        if (_folder != folder) return false;
        Shown = name;
        return true;
    }
}
