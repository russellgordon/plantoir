using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// How a program that takes or gives back a lease tells every open Plantoir
/// (#1152): it touches one file in Plantoir's own folder,
/// <c>%LOCALAPPDATA%\Plantoir\lease-notice\changed</c>, which
/// <see cref="LeaseWatcher"/> watches. The leases themselves are in the
/// teacher's folder, and watching them there would keep that folder open:
/// Windows then refuses to rename or move it, or any folder above it.
/// </summary>
/// <remarks>
/// <para>The file says only "look again", never what changed, so it holds
/// nothing and is one for every working folder.</para>
///
/// <para>The one who LISTENS makes the file; a writer only touches it, and one
/// that finds none has nobody to tell. That is not tidiness. Under a packaged
/// program (an assistant installed from the Store) Windows keeps a file NEWLY
/// MADE in <c>AppData</c> private to that package, where no Plantoir would hear
/// of it, and then reads that private one ever after; a change to a file that
/// is already there reaches the real one. For the same reason there is one
/// file, and never one made for each notice.</para>
///
/// <para>A launcher that takes leases of its own touches the same file, under
/// <c>$env:LOCALAPPDATA</c> (<c>LeaseNoticeTests</c> holds it to that).</para>
/// </remarks>
internal static class LeaseNotice
{
    // ---- Stored properties -----------------------------------------------------------

    internal const string FolderName = "lease-notice";
    internal const string FileName = "changed";

    // ---- Computed properties ---------------------------------------------------------

    internal static string Folder => AppDataRoot.Combine(FolderName);
    internal static string FilePath => AppDataRoot.Combine(FolderName, FileName);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// Said once a lease is written or gone, never before, so whoever hears it
    /// finds the change. The file's time is set rather than its content
    /// written: Windows tells of that at once, and two programs may do it
    /// together. A notice that cannot be given never stops the work.
    /// </summary>
    internal static void Say()
    {
        try { File.SetLastWriteTimeUtc(FilePath, DateTime.UtcNow); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The listener's half: the file is there to be touched. Throws where it cannot be made.</summary>
    internal static void MakeItsFile()
    {
        if (File.Exists(FilePath)) return;
        Directory.CreateDirectory(Folder);
        using var made = new FileStream(FilePath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
    }
}
