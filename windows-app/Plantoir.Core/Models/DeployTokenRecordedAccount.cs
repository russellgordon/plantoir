using System;
using System.IO;
using System.Text.Json;

namespace Plantoir.Core.Models;

/// <summary>
/// The GitHub account a class website was made with, for the question about a
/// token of another one (<c>deployTokens.questionRows</c>, ruling 321.2).
/// </summary>
public static class DeployTokenRecordedAccount
{
    /// <summary>
    /// The owner in the record of a place the launcher named ("ICS3U/2"), or
    /// null when there is none to read.
    /// </summary>
    public static string? NameOf(string place, string workingFolder)
    {
        string[] parts = place.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2) return null;
        string record = Path.Combine(workingFolder, "courses", parts[0], DeployCommand.MarkerFolderName("github_pages"), $"section{parts[1]}.json");
        try
        {
            using JsonDocument read = JsonDocument.Parse(File.ReadAllText(record));
            if (read.RootElement.ValueKind != JsonValueKind.Object) return null;
            if (!read.RootElement.TryGetProperty("owner", out JsonElement owner) || owner.ValueKind != JsonValueKind.String) return null;
            string? name = owner.GetString();
            return string.IsNullOrEmpty(name) ? null : name;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
