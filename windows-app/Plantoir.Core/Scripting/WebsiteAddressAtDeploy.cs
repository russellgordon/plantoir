using System.Text.Json;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Core.Scripting;

/// <summary>
/// What a section's first deploy asks before anything is stopped or built
/// (#1019; <c>contracts/shared-rules.json</c> → <c>websiteAddress</c>,
/// <c>whenItIsAsked</c>, <c>lastName</c> and <c>lastNameOnly</c>): the Netlify
/// address, with the last name when none is saved, or the last name alone.
/// It only reads the disk.
/// </summary>
/// <param name="Address">The address is asked for; else only the last name is.</param>
/// <param name="LastName">No last name is saved, so its box is there.</param>
/// <param name="SavedLastName">The last name on record, for the address offered; empty when there is none.</param>
public sealed record WebsiteAddressAtDeploy(bool Address, bool LastName, string SavedLastName)
{
    // MARK: - Functions

    /// <summary>
    /// What to ask at a deploy of the section, or null for nothing.
    /// <paramref name="saved"/> is the course as its file says now, never a
    /// window's unsaved copy.
    /// </summary>
    public static WebsiteAddressAtDeploy? For(string workingFolder, Course saved, int section)
    {
        string lastName = LastNameOnRecord(workingFolder);
        bool asksForTheLastName = !WebsiteAddress.LastNameCanBeUsed(lastName);
        bool namesAWebsiteItself = false;
        foreach (CourseConfiguration.DeployDestination destination in saved.Configuration.AllDeployDestinations)
        {
            switch (destination.Type)
            {
                case "local_folder":
                    break;
                case "cloudflare_pages" or "github_pages":
                    if (NamesANewWebsite(saved, section, destination.Type)) namesAWebsiteItself = true;
                    break;
                default:
                    if (!IsOnNetlify(workingFolder, saved, section)) return new WebsiteAddressAtDeploy(true, asksForTheLastName, lastName);
                    break;
            }
        }
        return namesAWebsiteItself && asksForTheLastName ? new WebsiteAddressAtDeploy(false, true, "") : null;
    }

    /// <summary>The trail's one line for the dialog, answered (<c>websiteAddress.trail</c>). Nothing that was typed is in it.</summary>
    public string AnsweredLine(bool deployWasPressed) =>
        $"asked for {(Address ? "the website address" : "a last name")} before deploying — "
        + (deployWasPressed ? WebsiteAddress.DeployButton : WebsiteAddress.CancelButton);

    /// <summary>The last name <c>deploy.py</c> saved in this working folder, or empty. Never written here.</summary>
    internal static string LastNameOnRecord(string workingFolder)
    {
        string profile = Path.Combine(workingFolder, "courses", ".internal", "profile.json");
        if (NetlifyRecords.BytesOf(profile) is not { } bytes || NetlifyRecords.Parsed(bytes) is not { } read) return "";
        if (read.ValueKind != JsonValueKind.Object || !read.TryGetProperty("teacher_last_name", out JsonElement name)) return "";
        return name.ValueKind == JsonValueKind.String ? name.GetString() ?? "" : "";
    }

    /// <summary>Whether a deploy would read a Netlify record for the section, the older one in its built output included (<c>undo.netlifyRecordCases</c>).</summary>
    private static bool IsOnNetlify(string workingFolder, Course course, int section) =>
        DeployCommand.FirstDeployMarkerPath(section, course, "netlify") is { } current
        && NetlifyRecords.RecordADeployReads(current, AssistWorkspace.LegacyRecords(workingFolder, course, section)) is not null;

    /// <summary>Whether a deploy to Cloudflare Pages or GitHub Pages would make a name: it has no record, and Roll Over left no name.</summary>
    private static bool NamesANewWebsite(Course course, int section, string destinationType) =>
        DeployCommand.FirstDeployMarkerPath(section, course, destinationType) is { } record
        && !NetlifyRecords.Parses(record)
        && RollOverAddressWord.RecordAt(RollOverAddressWord.WaitingPath(course.DirectoryPath, section, destinationType)) is null;
}

/// <summary>
/// The address offered in the box: it follows the last name as it is typed,
/// until the teacher changes the address; from then on it is the teacher's
/// (<c>websiteAddress.suggested</c>). Used on the interface thread alone.
/// </summary>
public sealed class OfferedAddress
{
    // MARK: - Stored properties

    private readonly string _course;
    private readonly string _section;
    private readonly int _year;
    private bool _isTheTeachers;

    // MARK: - Computed properties

    /// <summary>What was offered last.</summary>
    public string Offered { get; private set; }

    // MARK: - Initializer

    public OfferedAddress(string course, string section, int year, string lastName)
    {
        _course = course;
        _section = section;
        _year = year;
        Offered = WebsiteAddress.Suggested(course, section, year, lastName);
    }

    // MARK: - Functions

    /// <summary>What the box holds now: anything but what was offered is the teacher's own.</summary>
    public void TheBoxHolds(string address)
    {
        if (address != Offered) _isTheTeachers = true;
    }

    /// <summary>The address to put in the box for the last name as typed; null when the address is the teacher's.</summary>
    public string? Following(string lastName)
    {
        if (_isTheTeachers) return null;
        Offered = WebsiteAddress.Suggested(_course, _section, _year, lastName);
        return Offered;
    }
}
