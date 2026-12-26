using System.Net;
using System.Text.Json;
using Plantoir.Core.Assist;

namespace Plantoir.Core.Undo;

/// <summary>How many websites the Cloudflare account has (#723), asked with the token and account the deploy uses.</summary>
internal sealed partial class UndoWebsiteHostOverHttps : ICloudflareWebsiteCount
{
    // MARK: - Functions

    /// <summary>One GET of the account's list; null for no token, no account, no answer, a refusal, or an answer without the number.</summary>
    public async Task<int?> HowManyAsync()
    {
        if (TokenFor("cloudflare_pages") is not { } token || Account() is not { } account) return null;
        string address = "https://api.cloudflare.com/client/v4/accounts/" + Escaped(account) + "/pages/projects";
        return await SendAsync(HttpMethod.Get, address, token).ConfigureAwait(false) is { Status: HttpStatusCode.OK } answer ? CountIn(answer.Body) : null;
    }

    /// <summary>
    /// <c>result_info.total_count</c> in Cloudflare's answer, or null. The
    /// websites listed are one page of them, so they are never counted instead.
    /// </summary>
    internal static int? CountIn(string body)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            JsonElement root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("result_info", out JsonElement info) && info.ValueKind == JsonValueKind.Object
                && info.TryGetProperty("total_count", out JsonElement total) && total.ValueKind == JsonValueKind.Number
                && total.TryGetInt32(out int websites)) return websites;
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
