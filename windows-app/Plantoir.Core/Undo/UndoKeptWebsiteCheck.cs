using System.Text.Json;

namespace Plantoir.Core.Undo;

/// <summary>
/// #669 (the mac's <c>UndoKeptWebsiteCheck</c>): whether the website a GitHub
/// Pages leg kept on this PC is still there, so an Undo or Redo that could not
/// finish is greyed and never chosen (<c>shared-rules.json</c>,
/// <c>githubPages.undoDeploy</c>). In the kept folder <c>&lt;version&gt;.json</c>
/// lists every file of that version, and <c>files/&lt;id&gt;</c> holds each one
/// the other version does not have.
/// </summary>
internal static class UndoKeptWebsiteCheck
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>Whether <paramref name="step"/>, going that way, needs a kept website that is gone. A first deploy's Undo needs none: the one page takes its place.</summary>
    internal static bool AKeptWebsiteIsGone(UndoStep step, bool backward, string root)
    {
        const string destination = UndoDeployStep.GitHubPages;
        foreach (UndoOp op in step.Ops)
        {
            if (op.Kind != UndoOp.External || op.Target is not { } target || UndoDeployStep.DestinationOf(target) != destination) continue;
            if (op.KeptIn is not { } keptIn || !UndoHeldByZip.IsInTheHeldPlace(keptIn)) continue;
            if (UndoWebsitePlace.PartsOf(backward ? op.ValueBefore : op.ValueAfter, destination) is not { } wanted) continue;
            string folder = Path.Combine(root, keptIn.Replace('/', Path.DirectorySeparatorChar));
            if (FileIdsOf(wanted.Version, folder) is not { } wantedFiles) return true;
            // Which files were kept is known only beside the other version's
            // list; with none, the launcher checks each one as it is sent.
            if (UndoWebsitePlace.PartsOf(backward ? op.ValueAfter : op.ValueBefore, destination) is not { } other
                || FileIdsOf(other.Version, folder) is not { } otherFiles) continue;
            foreach (string id in wantedFiles)
            {
                if (!otherFiles.Contains(id) && !File.Exists(Path.Combine(folder, "files", id))) return true;
            }
        }
        return false;
    }

    /// <summary>The ids of every file in a kept version's list, or null when the list is gone or cannot be read.</summary>
    internal static HashSet<string>? FileIdsOf(string version, string folder)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, version + ".json")));
            if (read.RootElement.ValueKind != JsonValueKind.Object
                || !read.RootElement.TryGetProperty("files", out JsonElement files) || files.ValueKind != JsonValueKind.Object) return null;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty file in files.EnumerateObject())
            {
                if (file.Value.ValueKind != JsonValueKind.String) return null;
                ids.Add(file.Value.GetString()!);
            }
            return ids;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
