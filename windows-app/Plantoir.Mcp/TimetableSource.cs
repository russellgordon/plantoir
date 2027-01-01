using System.Net;
using Plantoir.Core.Assist;

namespace Plantoir.Mcp;

/// <summary>
/// Getting a timetable's CSV, from a file on this computer or from a shared
/// spreadsheet the teacher names.
///
/// **This is the only place the server reaches the network**, and it does so
/// only when a teacher pastes a link. Everything else about AI Assist works
/// offline by design, because course material can name students. A timetable
/// is the exception worth making: it is a school-wide document with no student
/// data in it, and asking a teacher to export a CSV by hand every time the
/// schedule shifts is the kind of friction that means the feature goes unused.
/// </summary>
public static class TimetableSource
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    /// <summary>What an address sent back.</summary>
    internal sealed record Sent(HttpStatusCode Status, string Body);

    public static Task<string> Read(string source, CancellationToken cancellation) =>
        Read(source, OverTheNetwork, cancellation);

    /// <summary><see cref="Read(string, CancellationToken)"/>, with the fetch given: a test asks nobody.</summary>
    internal static async Task<string> Read(
        string source, Func<Uri, CancellationToken, Task<Sent>> fetch, CancellationToken cancellation)
    {
        string value = source.Trim();
        if (value.Length == 0) throw new AssistRefusal("No timetable was given.");

        if (!value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (!File.Exists(value))
                throw new AssistRefusal($"There’s no file at “{value}”, and it isn’t a web address either.");
            return await File.ReadAllTextAsync(value, cancellation);
        }

        // A Sheets "edit" link is a web page, not data. Its own CSV export is,
        // and the tab the link names is the one read (#1244): the class dates
        // sheet's own rule.
        bool isGoogleSheet = value.Contains("docs.google.com/spreadsheets/", StringComparison.OrdinalIgnoreCase);
        Uri? address;
        if (isGoogleSheet)
            address = SectionScheduleSource.CsvUrlForGoogleSheetLink(value);
        else if (!Uri.TryCreate(value, UriKind.Absolute, out address))
            throw new AssistRefusal($"There’s no file at “{value}”, and it isn’t a web address either.");

        try
        {
            var sent = await fetch(address, cancellation);
            // Whatever the status: a sheet that is not shared may come back as
            // a refusal with Google's sign-in page in it.
            if (isGoogleSheet && SectionScheduleSource.LooksLikeAWebPage(sent.Body))
                throw new AssistRefusal(SectionScheduleSource.SheetIsNotShared);
            if ((int)sent.Status is < 200 or > 299)
                throw new AssistRefusal(Explain(sent.Status));
            if (SectionScheduleSource.LooksLikeAWebPage(sent.Body))
                throw new AssistRefusal(
                    "That link returned a web page rather than a spreadsheet. If it is a Google Sheet, " +
                    "share it so that anyone with the link can view it.");
            return sent.Body;
        }
        catch (AssistRefusal) { throw; }
        catch (TaskCanceledException) { throw new AssistRefusal("That timetable took too long to fetch."); }
        catch (HttpRequestException error)
        {
            throw new AssistRefusal($"That timetable couldn’t be fetched: {error.Message}");
        }
    }

    private static async Task<Sent> OverTheNetwork(Uri address, CancellationToken cancellation)
    {
        using var response = await Http.GetAsync(address, cancellation);
        return new Sent(response.StatusCode, await response.Content.ReadAsStringAsync(cancellation));
    }

    private static string Explain(HttpStatusCode status) =>
        status is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized
            ? "That address refused the request. If it needs a sign-in, download the CSV and give its path."
            : $"That address returned {(int)status}.";
}
