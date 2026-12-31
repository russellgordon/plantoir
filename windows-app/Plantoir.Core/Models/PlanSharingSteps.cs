using System.Text.RegularExpressions;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// The step of a share's dialog that asks for the username and the password
/// together (#1019; <c>shared-rules.json</c> →
/// <c>unitPlanning.share.usernameAndPassword</c>): its words, and when Continue
/// can be pressed. What is wrong with a password is <see cref="PlanPasswordCheck"/>'s.
/// </summary>
public static class PlanUsernameAndPassword
{
    // MARK: - Stored properties

    public const string Heading = "Choose a Username and Password for These Plans";
    public const string Explanation = "Colleagues will be asked for these before the unit plans open. Do not use a password from one of your own accounts.";
    public const string UsernameLabel = "Username";
    public const string UsernameNote = "Type a username of 1 to 32 letters, digits, dots, dashes or underscores.";
    public const string PasswordLabel = "Password";
    public const string PasswordNote = "Use 8 to 64 letters, digits, spaces or symbols.";
    public const string CancelButton = "Cancel";
    public const string ContinueButton = "Continue";

    /// <summary><c>credential.usernamePattern</c>, whose end is the text's own: in .NET a <c>$</c> also matches before a last line break.</summary>
    private static readonly Regex UsernameRule = new(@"^[A-Za-z0-9._-]{1,32}\z", RegexOptions.CultureInvariant);

    // MARK: - Functions

    /// <summary>The username that is sent: spaces picked up at either end of a paste are not part of it.</summary>
    public static string UsernameToSend(string typed) => typed.Trim();

    public static bool UsernameCanBeUsed(string typed) => UsernameRule.IsMatch(UsernameToSend(typed));

    public static bool CanContinue(string username, string password) =>
        UsernameCanBeUsed(username) && PlanPasswordCheck.CanBeUsed(password);
}

/// <summary>
/// The step that asks for the teacher's last name before a share starts
/// (ruling 318.2; <c>unitPlanning.share.lastNameStep</c>): its words, and when
/// it is owed. Continue waits for <see cref="WebsiteAddress.LastNameCanBeUsed"/>.
/// </summary>
public static class PlanLastNameStep
{
    // MARK: - Stored properties

    public const string Heading = "Enter Your Last Name";
    public const string Explanation = "Plantoir puts it in the address of your unit plans.";
    public const string LastNameLabel = "Last name";
    public const string LastNameNote = "Asked once, then remembered.";
    public const string CancelButton = "Cancel";
    public const string ContinueButton = "Continue";

    // MARK: - Functions

    /// <summary>
    /// Whether the last name is asked for before this starts: it is a share,
    /// none is saved, and the year's marker names no project, so
    /// <c>share_plan.py</c> will make one and put the name in its address.
    /// </summary>
    public static bool IsOwed(PlanShareWork work, PlanShareChoice choice) =>
        PlanSharing.WorkOf(choice) == PlanWork.Sharing
        && !NamesAProject(work.CourseFolder, work.Year)
        && !WebsiteAddress.LastNameCanBeUsed(WebsiteAddressAtDeploy.LastNameOnRecord(work.WorkingFolder));

    private static bool NamesAProject(string courseFolder, int year) =>
        PlanSharing.BytesOrNull(PlanSharing.MarkerPath(courseFolder, year)) is { } contents
        && PlanSharing.ObjectIn(contents) is { } data
        && new PlanShareMarker(year, data).Text("name").Length > 0;
}
