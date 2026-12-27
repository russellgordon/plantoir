using System.Globalization;
using System.Net;
using System.Text.Json;
using Plantoir.Core.Models;

namespace Plantoir.Core.Undo;

/// <summary>
/// The real web host as the list of old websites uses it (#723): the same
/// DELETE as after an Undo of Roll Over, with Cloudflare's own reasons kept
/// when it refuses.
/// </summary>
internal sealed partial class UndoWebsiteHostOverHttps : IOldWebsiteHost
{
    // MARK: - Stored properties

    private const string CloudflareDestination = "cloudflare_pages";

    // MARK: - Functions

    public async Task<OldWebsiteNotDeleted?> WhyTheOldWebsiteWasNotDeletedAsync(string name)
    {
        (string? why, (HttpStatusCode Status, string Body)? answer) = await DeletedAsync(CloudflareDestination, name).ConfigureAwait(false);
        // Cloudflare can report a failure inside a 200 (whenItFails.rule).
        if (why is null && answer is { } given && given.Status != HttpStatusCode.NotFound && SaysItFailed(given.Body))
            why = "the host answered " + ((int)given.Status).ToString(CultureInfo.InvariantCulture);
        return why is null ? null : new OldWebsiteNotDeleted(why, MessagesIn(answer?.Body));
    }

    /// <summary>Whether a Cloudflare answer's body says <c>success</c> is false; an answer with no such body does not.</summary>
    private static bool SaysItFailed(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return false;
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object
                   && document.RootElement.TryGetProperty("success", out JsonElement success) && success.ValueKind == JsonValueKind.False;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Each <c>errors[].message</c> of a Cloudflare answer, in its order; none when there is no answer or it holds none.</summary>
    internal static IReadOnlyList<string> MessagesIn(string? body)
    {
        var messages = new List<string>();
        if (string.IsNullOrWhiteSpace(body)) return messages;
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("errors", out JsonElement errors) || errors.ValueKind != JsonValueKind.Array) return messages;
            foreach (JsonElement error in errors.EnumerateArray())
            {
                if (error.ValueKind != JsonValueKind.Object
                    || !error.TryGetProperty("message", out JsonElement message) || message.ValueKind != JsonValueKind.String) continue;
                string said = message.GetString()!.Trim();
                if (said.Length > 0) messages.Add(said);
            }
        }
        catch (JsonException)
        {
            messages.Clear();
        }
        return messages;
    }
}
