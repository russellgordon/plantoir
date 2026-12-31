namespace Plantoir.Core.Models;

/// <summary>
/// The browser profiles of website checks (#1233): each try of each check has
/// one to itself, as each has a store to itself on the mac, and deletes it when
/// it ends (<c>WebsiteCheckBrowser</c>). What is left of one all the same is
/// removed here.
/// </summary>
/// <remarks>
/// <para>No name is given twice while Plantoir is open. Microsoft says of a
/// deleted profile: "The local profile's directory will be deleted at browser
/// process exit. If it fails to delete, because something else is holding the
/// files open, WebView2 will try to delete the profile at all future browser
/// process starts until successful", and that until it has gone, WebView2
/// refuses to make another of the same name (<see cref="IsStillBeingDeleted"/>;
/// https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2profile.delete).</para>
/// <para>What was seen on a real PC (2026-12-31): after 42 checks in one run, part
/// of 33 folders was still there, and 5 of those were not on WebView2's own list
/// of profiles to delete, so nothing says that it would ever remove them. Hence
/// <see cref="RemoveLeftovers"/>.</para>
/// <para>The numbers begin again with Plantoir, and a name that is refused is
/// passed over for the next.</para>
/// </remarks>
public static class WebsiteCheckProfiles
{
    public const string Beginning = "website-check-";

    /// <summary>WebView2's folder of profiles, in the folder its environment keeps its data in.</summary>
    public const string BrowsersFolder = "EBWebView";

    /// <summary>
    /// How the folder of a check's profile begins. WebView2 puts a word of its own
    /// before the name; Microsoft does not document it, and
    /// <c>WebsiteCheckPageTests</c> holds it against the real browser.
    /// </summary>
    public const string FolderBeginning = "WV2Profile_" + Beginning;

    /// <summary><c>HRESULT_FROM_WIN32(ERROR_DELETE_PENDING)</c>.</summary>
    private const int DeletePending = unchecked((int)0x8007012F);

    private static int _given;

    /// <summary>A name that no other try has had.</summary>
    public static string Take() => Beginning + Interlocked.Increment(ref _given).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>WebView2 refused the name because an earlier profile of that name has not gone yet.</summary>
    public static bool IsStillBeingDeleted(Exception refusal) => refusal.HResult == DeletePending;

    /// <summary>
    /// Removes whatever earlier checks left of their profiles, whole or in part,
    /// and nothing else in <paramref name="browserData"/>. For the moment before
    /// a session's browser is made, when no profile of this session exists. One
    /// with a file still held is left for the next session, and nothing is said.
    /// </summary>
    /// <param name="browserData">The folder the browser environment keeps its data in.</param>
    public static void RemoveLeftovers(string browserData)
    {
        string profiles = Path.GetFullPath(Path.Combine(browserData, BrowsersFolder));
        string[] folders;
        try { folders = Directory.GetDirectories(profiles); }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException) { return; }   // no browser has been made here yet
        foreach (string folder in folders)
        {
            if (!IsACheckOf(profiles, folder)) continue;
            try { Directory.Delete(folder, recursive: true); }
            catch (Exception held) when (held is IOException or UnauthorizedAccessException) { }   // the next session tries again
        }
    }

    /// <summary>Whether <paramref name="folder"/> is a website check's own profile, directly in <paramref name="profiles"/>.</summary>
    public static bool IsACheckOf(string profiles, string folder) =>
        string.Equals(Path.GetDirectoryName(folder), profiles, StringComparison.Ordinal)
        && Path.GetFileName(folder).StartsWith(FolderBeginning, StringComparison.Ordinal);
}
