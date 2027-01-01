using System.Text;

namespace Plantoir.Core.Models;

/// <summary>
/// A page's text when the page is to be written back with something in it
/// changed (#1187). A page that is not UTF-8 has letters this app cannot read;
/// <c>File.ReadAllText</c> puts a placeholder for each, and writing the page
/// back would lose them. So it has no text here, and its page is left alone,
/// as the mac's <c>String(data:encoding: .utf8)</c> gives nil. A byte-order
/// mark is taken as the encoding and dropped, as <c>File.ReadAllText</c> does:
/// so a UTF-16 page that has its mark is read whole, and written back as UTF-8
/// with every letter (the mac leaves one alone).
///
/// <para>A page only looked at is read the ordinary way: a placeholder in
/// what is never written loses nothing.</para>
/// </summary>
internal static class PageToRewrite
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>With its byte-order mark, so that a page that begins with one is held to the same rule.</summary>
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The page's text, or null when it holds letters that cannot be read.</summary>
    internal static string? TextOf(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), StrictUtf8, detectEncodingFromByteOrderMarks: true);
        try { return reader.ReadToEnd(); }
        catch (DecoderFallbackException) { return null; }
    }

    /// <summary>
    /// The page's bytes without the byte-order mark they may begin with, which
    /// is not part of its text (#1247, <c>file-formats.json</c> → <c>pageText</c>).
    /// For a reader that decodes the bytes itself: <c>GetString</c> keeps the
    /// mark, where <c>File.ReadAllText</c> drops it.
    /// </summary>
    internal static ReadOnlySpan<byte> WithoutAByteOrderMark(ReadOnlySpan<byte> page) =>
        page.StartsWith("\uFEFF"u8) ? page[3..] : page;

    /// <summary>The text of the page at <paramref name="path"/>, or null when it holds letters that cannot be read; a page the system will not give throws, as <c>File.ReadAllText</c> does.</summary>
    internal static string? TextAt(string path) => TextOf(File.ReadAllBytes(path));
}
