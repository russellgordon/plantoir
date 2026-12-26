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

    internal const string CloudflareDestination = "cloudflare_pages";

    // MARK: - Functions

    public async Task<OldWebsiteNotDeleted?> WhyTheOldWebsiteWasNotDeletedAsync(string name)
    {
        (string? why, string? body) = await DeletedAsync(CloudflareDestination, name).ConfigureAwait(false);
        return why is null ? null : new OldWebsiteNotDeleted(why, MessagesIn(body));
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
