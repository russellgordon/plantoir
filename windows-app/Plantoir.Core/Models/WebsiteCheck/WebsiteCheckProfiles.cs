namespace Plantoir.Core.Models;

/// <summary>
/// The names of the browser profiles of website checks (#1233): each try of
/// each check has one to itself, as each has a store to itself on the mac, and
/// deletes it when it ends (<c>WebsiteCheckBrowser</c>).
/// </summary>
/// <remarks>
/// <para>No name is given twice while Plantoir is open. A deleted profile's
/// folder goes only when the browser's own process ends, and until then WebView2
/// refuses to make another of the same name
/// (https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2profile.delete).</para>
/// <para>The numbers begin again with Plantoir, so a profile left by a check that
/// was stopped with Plantoir is used, cleared and deleted by a later one.</para>
/// </remarks>
public static class WebsiteCheckProfiles
{
    public const string Beginning = "website-check-";

    private static int _given;

    /// <summary>A name that no other try has had.</summary>
    public static string Take() => Beginning + Interlocked.Increment(ref _given).ToString(System.Globalization.CultureInfo.InvariantCulture);
}
