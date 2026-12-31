namespace Plantoir.Core.Models;

/// <summary>
/// The names of the browser profiles of website checks (#1233): each try of
/// each check has one to itself, as each has a store to itself on the mac, and
/// deletes it when it ends (<c>WebsiteCheckBrowser</c>).
/// </summary>
/// <remarks>
/// <para>No name is given twice while Plantoir is open. A deleted profile's
/// folder goes only when the browser's own process ends, and what cannot be
/// removed then (its files are still open: seen on a real PC, 2026-12-31) goes as
/// the browser next starts. Until it has gone, WebView2 refuses to make another
/// of the same name (<see cref="IsStillBeingDeleted"/>;
/// https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2profile.delete).</para>
/// <para>The numbers begin again with Plantoir, so a profile left by a check that
/// was stopped with Plantoir is used, cleared and deleted by a later one; and a
/// name that is refused is passed over for the next.</para>
/// </remarks>
public static class WebsiteCheckProfiles
{
    public const string Beginning = "website-check-";

    /// <summary><c>HRESULT_FROM_WIN32(ERROR_DELETE_PENDING)</c>.</summary>
    private const int DeletePending = unchecked((int)0x8007012F);

    private static int _given;

    /// <summary>A name that no other try has had.</summary>
    public static string Take() => Beginning + Interlocked.Increment(ref _given).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>WebView2 refused the name because an earlier profile of that name has not gone yet.</summary>
    public static bool IsStillBeingDeleted(Exception refusal) => refusal.HResult == DeletePending;
}
