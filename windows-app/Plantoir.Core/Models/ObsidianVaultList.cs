using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Plantoir.Core.Models;

/// <summary>
/// Obsidian's own list of the courses it knows (<c>obsidian.json</c>), and
/// adding one to it. The list's place is handed in, so a test works on a file
/// of its own and never on the teacher's.
/// </summary>
/// <remarks>
/// <b>Plantoir never writes over a list it could not read whole (#1008).</b>
/// The list holds every course the teacher has in Obsidian. Until #1008 one
/// that was cut short, or kept its courses in a shape Plantoir does not know,
/// was replaced by a new one holding the course just added, and the rest were
/// gone. Now it is left exactly as it is and <see cref="Add"/> says no.
/// </remarks>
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

    /// <summary>
    /// The list with one more course in it, everything else kept, or a new one
    /// when Obsidian has never made one (null). Null when the text is there
    /// but is not a whole list, or keeps its courses in a shape Plantoir does
    /// not know: a new list would lose them all.
    /// </summary>
    public static string? JsonAfterAdding(string? existingJson, string vaultPath, string identifier, long timestampMs)
    {
        JObject registry = new();
        if (existingJson is not null)
        {
            if (Parsed(existingJson) is not { } existing) return null;
            registry = existing;
        }
        if (registry.TryGetValue("vaults", out JToken? known) && known is not JObject) return null;
        if (known is not JObject vaults) { vaults = new JObject(); registry["vaults"] = vaults; }
        vaults[identifier] = new JObject { ["path"] = vaultPath, ["ts"] = timestampMs };
        return registry.ToString(Formatting.None);
    }

    /// <summary>The whole text as one object, or null. A date stays the text it was, so nothing of Obsidian's is rewritten.</summary>
    private static JObject? Parsed(string json)
    {
        try
        {
            using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None };
            var list = JObject.Load(reader);
            // Anything after the list means it is not the list alone.
            return reader.Read() ? null : list;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// Adds the course to the list on disk, unless it or a folder that holds
    /// it is in it already. Answers whether it is in the list now. False
    /// leaves the list exactly as it was: it could not be read whole, or could
    /// not be written (another program was using it, or the disk is full). The
    /// write is a file beside the list swapped in, so a full disk or a crash
    /// part way never cuts the list short. One try, with no wait: whoever
    /// presses again, or tries again, decides that.
    /// </summary>
    public static bool Add(string listPath, string vaultPath, Action<string>? log = null)
    {
        string temporary = HeldFiles.TemporaryBeside(listPath);
        try
        {
            string? existing = File.Exists(listPath) ? ReadWhole(listPath) : null;
            string identifier = string.Concat(Enumerable.Range(0, 16)
                .Select(_ => "0123456789abcdef"[Random.Shared.Next(16)]));
            string? updated = JsonAfterAdding(existing, vaultPath, identifier, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (updated is null)
            {
                log?.Invoke("Obsidian's list is there but could not be read whole, so it was left as it is and the course was not added (#1008).");
                return false;
            }
            if (ObsidianFigureAddOnsOffer.VaultThatOpens(vaultPath, existing) is not null) return true;
            Directory.CreateDirectory(Path.GetDirectoryName(listPath)!);
            RemoveOwnLeftovers(listPath);
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(updated));
                // On the disk before it takes the list's place, so a power cut
                // cannot leave a list of the right length with nothing in it.
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, listPath, overwrite: true);
            return true;
        }
        catch (Exception problem)
        {
            log?.Invoke($"The course could not be added to Obsidian's list, which was left as it is: {problem.Message} (#1008).");
            return false;
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
        }
    }

    /// <summary>
    /// Removes what an earlier <see cref="Add"/> left beside the list when
    /// Plantoir was ended part way: files of exactly the name
    /// <see cref="HeldFiles.TemporaryBeside"/> gives this list, never anything
    /// else. One still being written by another Plantoir is held, and stays.
    /// </summary>
    private static void RemoveOwnLeftovers(string listPath)
    {
        var ownName = new Regex("^\\." + Regex.Escape(Path.GetFileName(listPath)) + "\\.plantoir-[0-9a-f]{8}\\.tmp\\z", RegexOptions.CultureInvariant);
        foreach (string file in Directory.GetFiles(Path.GetDirectoryName(listPath)!))
        {
            if (!ownName.IsMatch(Path.GetFileName(file))) continue;
            try { File.Delete(file); }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Every byte of the list as text; throws when it cannot be read or is not text.</summary>
    private static string ReadWhole(string listPath)
    {
        using var stream = new FileStream(listPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true));
        return reader.ReadToEnd();
    }
}
