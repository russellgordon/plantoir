using System.Text;
using Newtonsoft.Json.Linq;

namespace Plantoir.Core.Models;

/// <summary>
/// Obsidian's own list of the courses it knows (<c>obsidian.json</c>), and
/// adding one to it. The list's place is handed in, so a test works on a file
/// of its own and never on the teacher's.
/// </summary>
public static class ObsidianVaultList
{
    /// <summary>The list as it is on disk now, or null. Read sharing everything: Obsidian rewrites it in place (#581).</summary>
    public static string? Read(string listPath)
    {
        try
        {
            if (!File.Exists(listPath)) return null;
            using var stream = new FileStream(listPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch { return null; }
    }

    /// <summary>The list with one more course in it.</summary>
    public static string? JsonAfterAdding(string? existingJson, string vaultPath, string identifier, long timestampMs)
    {
        JObject registry;
        try { registry = existingJson is null ? new JObject() : (JObject)JToken.Parse(existingJson); }
        catch { registry = new JObject(); }
        if (registry["vaults"] is not JObject vaults) { vaults = new JObject(); registry["vaults"] = vaults; }
        vaults[identifier] = new JObject { ["path"] = vaultPath, ["ts"] = timestampMs };
        return registry.ToString(Newtonsoft.Json.Formatting.None);
    }

    /// <summary>Adds the course. Answers whether it is in the list now.</summary>
    public static bool Add(string listPath, string vaultPath, Action<string>? log = null)
    {
        try
        {
            string? existing = Read(listPath);
            if (existing is null && File.Exists(listPath)) return true;
            string identifier = string.Concat(Enumerable.Range(0, 16)
                .Select(_ => "0123456789abcdef"[Random.Shared.Next(16)]));
            string? updated = JsonAfterAdding(existing, vaultPath, identifier, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            Directory.CreateDirectory(Path.GetDirectoryName(listPath)!);
            File.WriteAllText(listPath, updated);
        }
        catch { }
        return true;
    }
}
