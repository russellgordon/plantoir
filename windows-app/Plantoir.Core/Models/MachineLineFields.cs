using System.Text.Json;

namespace Plantoir.Core.Models;

/// <summary>
/// The JSON object a build prints after one of its <c>PLANTOIR_</c> prefixes,
/// read a field at a time. A field that is missing, or is not the kind of
/// value asked for, is null rather than an error, as the mac's readers treat
/// it: a newer website builder may say more than this app knows. Used by
/// <see cref="KeptDownloadsReport"/> and <see cref="SiteFilesReport"/>.
/// </summary>
internal sealed class MachineLineFields
{
    private readonly JsonElement _object;

    private MachineLineFields(JsonElement value) => _object = value;

    /// <summary>The object after <paramref name="marker"/> on the line, or null when the line carries none.</summary>
    internal static MachineLineFields? After(string marker, string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        int at = line.IndexOf(marker, StringComparison.Ordinal);
        if (at < 0) return null;
        try
        {
            using JsonDocument document = JsonDocument.Parse(line[(at + marker.Length)..].Trim());
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? new MachineLineFields(document.RootElement.Clone())
                : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Words, or null when there are none (an empty string is none).</summary>
    internal string? Words(string name)
    {
        if (!_object.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String) return null;
        try
        {
            string? words = value.GetString();
            return string.IsNullOrEmpty(words) ? null : words;
        }
        catch (InvalidOperationException) { return null; }   // half a character pair: no words
    }

    internal int? Whole(string name) =>
        _object.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt32(out int number) ? number : null;

    internal double? Number(string name) =>
        _object.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number
        && value.TryGetDouble(out double number) ? number : null;

    internal bool IsTrue(string name) =>
        _object.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;
}
