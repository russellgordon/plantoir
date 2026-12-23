namespace Plantoir.Core.Models;

/// <summary>Which of a course's deploy folders is being chosen.</summary>
public enum DeployFolderSlot { Primary, Additional }

/// <summary>
/// Asks for a deploy folder with the system's folder picker, the only way one
/// is ever set (#986; the mac's <c>DeployFolderChoice</c>).
/// </summary>
/// <remarks>
/// The answer goes to whatever is on screen THEN, so a course read again
/// while the picker was open gets it, and a page that has gone gets nothing.
/// Every member is called on the window's thread.
/// </remarks>
/// <param name="ask">Shows the picker; the folder's path, or null for Cancel.</param>
public sealed class DeployFolderChoice(Func<Task<string?>> ask)
{
    /// <summary>The folder being chosen now, or null with no picker open.</summary>
    public DeployFolderSlot? Asking { get; private set; }

    /// <summary>
    /// Opens the picker for <paramref name="slot"/>, unless one is open.
    /// <paramref name="take"/> gets the folder chosen, once;
    /// <paramref name="putBack"/> runs when there is none.
    /// </summary>
    public async Task Choose(DeployFolderSlot slot, Action<DeployFolderSlot, string> take, Action putBack)
    {
        if (Asking is not null)
        {
            putBack();
            return;
        }
        Asking = slot;
        string? path;
        try { path = await ask(); }
        finally { Asking = null; }
        if (path is null) putBack();
        else take(slot, path);
    }

    /// <summary>Whether choosing the folder destination has to ask for a folder first.</summary>
    public static bool NeedsAFolder(string type, string rawPath) => type == "local_folder" && rawPath.Trim().Length == 0;

    /// <summary>The additional destinations with the folder one going to <paramref name="path"/>, switched on when it was off.</summary>
    public static List<CourseConfiguration.AdditionalDeployTarget> WithFolder(
        IReadOnlyList<CourseConfiguration.AdditionalDeployTarget> targets, string path)
    {
        var result = targets.Select(target => target.Type == "local_folder" ? target with { Path = path } : target).ToList();
        if (!CourseConfiguration.HasAdditionalDeployTarget(targets, "local_folder"))
            result.Add(new CourseConfiguration.AdditionalDeployTarget("local_folder", path));
        return result;
    }
}
