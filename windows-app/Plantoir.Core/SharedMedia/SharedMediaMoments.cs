using System.Globalization;

namespace Plantoir.Core.SharedMedia;

/// <summary>
/// The one spelling of a moment in the shared Media store's files (#912 W2):
/// UTC with milliseconds, <c>2026-11-13T18:38:00.000Z</c>, read without
/// milliseconds too (<c>file-formats.json</c> → <c>sharedMediaStore.moments</c>).
/// The mac's <c>SharedMediaDates</c> (<c>SharedMediaList.swift</c> 427 to 445).
/// </summary>
public static class SharedMediaMoments
{
    // ---- Stored properties ---------------------------------------------------------

    private const string WithMilliseconds = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    private const string WithoutMilliseconds = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    // ---- Functions -----------------------------------------------------------------

    /// <summary>The moment as the store writes it: in UTC, with milliseconds.</summary>
    public static string Text(DateTimeOffset moment)
    {
        return moment.UtcDateTime.ToString(WithMilliseconds, CultureInfo.InvariantCulture);
    }

    /// <summary>The moment a store file names, with or without milliseconds; null for anything else.</summary>
    public static DateTimeOffset? Read(string text)
    {
        string[] forms = [WithMilliseconds, WithoutMilliseconds];
        DateTimeStyles styles = DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal;
        if (DateTimeOffset.TryParseExact(text, forms, CultureInfo.InvariantCulture, styles, out DateTimeOffset moment))
        {
            return moment;
        }
        return null;
    }
}
