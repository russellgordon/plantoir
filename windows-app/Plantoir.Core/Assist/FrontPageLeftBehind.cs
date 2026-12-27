using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// <c>file-formats.json</c> → <c>frontPageLeftBehind</c> (#1175, rulings 227.5
/// and 230.1): the class a section's front page still showed when a change was
/// refused it and it was left so —
/// <c>courses/&lt;CODE&gt;/.publish_state/section&lt;N&gt;.front-page-left-behind.json</c>.
/// The section's next preview or deploy changes the front page if it still
/// shows that class (<see cref="AssistWorkspace.ChangeTheFrontPageLeftBehind"/>).
/// </summary>
/// <remarks>
/// <para><b>Why a file in the course, not a preference.</b> An outside
/// assistant, a separate process, writes it for the app to read, and a deploy
/// set for later reads it with no window. Inside <c>.publish_state</c> it is
/// hidden from the course's fingerprint and never published.</para>
/// <para>Written at Done, or by an assistant's refusal as it is said; never by
/// the build. It is Plantoir's own memory, so it is no Undo step. One that
/// cannot be written or read costs the change at the next preview, nothing
/// else, so nothing here throws for a file.</para>
/// </remarks>
public static class FrontPageLeftBehind
{
    // ---- Functions ---------------------------------------------------------------------

    /// <summary>The record's path for one section.</summary>
    public static string PathFor(string courseDirectory, int section) =>
        Path.Combine(courseDirectory, ".publish_state", $"section{section}.front-page-left-behind.json");

    /// <summary>Whether there is a record at all, for a caller that then goes on without waiting for anything.</summary>
    public static bool IsRemembered(string courseDirectory, int section) => File.Exists(PathFor(courseDirectory, section));

    /// <summary>
    /// The class the front page was refused with; null when nothing is
    /// remembered, or it cannot be read just now. A file that was read and is
    /// no such record is removed: nothing else would ever take it away.
    /// </summary>
    public static string? RefusedWith(string courseDirectory, int section)
    {
        try
        {
            string path = PathFor(courseDirectory, section);
            if (!File.Exists(path)) return null;
            if (Named(File.ReadAllText(path)) is { } shown) return shown;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
        Forget(courseDirectory, section);
        return null;
    }

    private static string? Named(string text)
    {
        try
        {
            return JsonNode.Parse(text) is JsonObject record && record["refusedWith"] is JsonValue named
                   && named.TryGetValue(out string? shown) && shown.Length > 0 ? shown : null;
        }
        // An argument is what a key written twice is refused with.
        catch (Exception error) when (error is JsonException or ArgumentException) { return null; }
    }

    /// <summary>
    /// The front page was left refused, showing <paramref name="refusedWith"/>
    /// (its file name without .md). A later refusal replaces an earlier one.
    /// </summary>
    /// <returns>Whether it was written down.</returns>
    public static bool Remember(string courseDirectory, int section, string refusedWith)
    {
        try
        {
            // A course that was moved is never made anew, empty (#1068, ruling 225.5).
            if (!Directory.Exists(courseDirectory)) return false;
            string path = PathFor(courseDirectory, section);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var record = new JsonObject { ["version"] = 1, ["refusedWith"] = refusedWith };
            AgentGuidance.WriteAtomically(path, record.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The front page has gone in, is right or shows another class, or the change it was refused after was undone.</summary>
    public static void Forget(string courseDirectory, int section)
    {
        try
        {
            string path = PathFor(courseDirectory, section);
            if (File.Exists(path)) File.Delete(path);
        }
        // Left there, it changes nothing: the front page is looked at first.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
