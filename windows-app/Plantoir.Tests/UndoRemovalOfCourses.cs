using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1127: real course folders on disk, and one step with no course that takes
/// several of them out, made through the door for ops as any step is. Nothing
/// in the app makes such a step yet.
/// </summary>
internal static class UndoRemovalOfCourses
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The key its title is read from: "Undo Remove Group".</summary>
    internal const string ActionKey = "removeReferenceGroup";

    // ---- Functions -------------------------------------------------------------------

    internal static string CourseFolder(string workingFolder, string code) => Path.Combine(workingFolder, "courses", code);

    internal static string Page(string workingFolder, string code) => Path.Combine(CourseFolder(workingFolder, code), "section1", "A.md");

    internal static string Settings(string workingFolder, string code) => Path.Combine(CourseFolder(workingFolder, code), "course_config.json");

    private static string SettingsText(string code, bool keptForReference) =>
        "{\"course_code\": \"" + code + "\", \"course_name\": \"Test " + code + "\", \"num_sections\": 1"
        + (keptForReference ? ", \"kept_for_reference\": true" : "") + "}\n";

    private static string PageText(string code) => "# A page of " + code + "\n";

    /// <summary>A course folder holding its settings and one page.</summary>
    internal static void WriteCourse(string workingFolder, string code, bool keptForReference = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Page(workingFolder, code))!);
        File.WriteAllText(Settings(workingFolder, code), SettingsText(code, keptForReference), new UTF8Encoding(false));
        File.WriteAllText(Page(workingFolder, code), PageText(code), new UTF8Encoding(false));
    }

    /// <summary>Whether the course is there exactly as <see cref="WriteCourse"/> wrote it.</summary>
    internal static bool IsWhole(string workingFolder, string code, bool keptForReference = false) =>
        File.Exists(Settings(workingFolder, code)) && File.Exists(Page(workingFolder, code))
        && File.ReadAllText(Settings(workingFolder, code)) == SettingsText(code, keptForReference)
        && File.ReadAllText(Page(workingFolder, code)) == PageText(code);

    internal static bool IsGone(string workingFolder, string code) => !Directory.Exists(CourseFolder(workingFolder, code));

    /// <summary>One step with no course: a <c>removeTree</c> of each course's folder, in this order.</summary>
    internal static UndoOpsDraft Draft(string workingFolder, params string[] codes)
    {
        var ops = new JsonArray();
        var blobs = new List<byte[]>();
        foreach (string code in codes)
        {
            string place = "courses/" + code;
            var tree = (UndoTreeReading.Tree)UndoTreeReading.Read(CourseFolder(workingFolder, code), UndoListingRules.ForPlace(place), keepingContents: true);
            (JsonObject op, List<byte[]> held) = UndoKindsForTheCases.Tree("removeTree", place, tree.Listing, tree.Contents.Values);
            ops.Add(op);
            blobs.AddRange(held);
        }
        return new UndoOpsDraft { ActionKey = ActionKey, MadeBy = "menu", WorkingFolder = workingFolder, Class = "A", Ops = ops, Blobs = blobs };
    }
}
