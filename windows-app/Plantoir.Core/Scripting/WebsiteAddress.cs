using System.Text;

namespace Plantoir.Core.Scripting;

/// <summary>
/// What a section's Netlify website is called, and the words of the dialogs
/// that ask (#1019; <c>contracts/shared-rules.json</c> →
/// <c>websiteAddress</c>). The address here is the name alone, without
/// <c>.netlify.app</c>, as the scripts' facts are. The rules are
/// <c>deploy.py</c>'s own (<c>suggest_site_base</c>,
/// <c>sanitize_netlify_name</c>, <c>sanitize_last_name</c>), so what a teacher
/// is shown is what the script makes.
/// </summary>
public static class WebsiteAddress
{
    /// <summary>What can be said of what the box holds.</summary>
    public enum State
    {
        CanBeUsed,

        /// <summary>Empty, or with a hyphen at an end: the button waits and nothing is said.</summary>
        Unfinished,

        /// <summary>It holds a character no address can have: said at once.</summary>
        CannotBeUsed,
    }

    // MARK: - Stored properties

    public const string LastNameLabel = "Last name";
    public const string LastNameNote = "Asked once, then remembered.";
    public const string AddressLabel = "Website address";
    public const string AddressSuffix = ".netlify.app";
    public const string AddressCannotBeUsed = "Use only lowercase letters, numbers, and hyphens.";
    public const string CancelButton = "Cancel";
    public const string DeployButton = "Deploy";
    public const string StopButton = "Stop Deploying";
    public const string UseButton = "Use This Address";
    public const string TakenTitle = "Choose Another Website Address";
    public const string LastNameOnlyTitle = "Enter Your Last Name";
    public const string LastNameOnlyExplanation =
        "Plantoir puts it in the addresses of your class websites, such as ics3u-s2-2026-quillfeather.";

    // MARK: - Computed properties

    /// <summary>The three suggestions of the dialog for an address that is taken, in order.</summary>
    public static IReadOnlyList<string> TakenSteps =>
    [
        "Add a number suffix (such as -01, pre-filled below).",
        "Or add your school’s initials (e.g. jhc-mcv4u-s1-2026-quillfeather).",
        "Use only lowercase letters, numbers, and hyphens.",
    ];

    // MARK: - Functions

    public static string ChooseTitle(string section) => $"Choose a Website Address for Section {section}";

    public static string ChooseNewTitle(string section) => $"Choose a New Website Address for Section {section}";

    public static string ChooseExplanation(string course, string section) =>
        $"Students and families will open {course} Section {section} at this address. Nobody else on Netlify can have the same one.";

    public static string TakenExplanation(string address) =>
        $"Someone else on Netlify already uses {address}{AddressSuffix}. Adding your school’s initials usually makes it unique.";

    public static string AddressNote(string address) => $"Students will open https://{address}{AddressSuffix}";

    /// <summary>
    /// The last name as it stands in an address: accents folded, small
    /// letters, and only a to z kept. Empty when no letter is left.
    /// </summary>
    public static string LastNameInAddress(string typed)
    {
        var kept = new StringBuilder();
        foreach (char character in typed.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormKD))
        {
            if (character is >= 'a' and <= 'z') kept.Append(character);
        }
        return kept.ToString();
    }

    /// <summary>Whether a letter is left of a last name: until then the button that goes on is grey (<c>lastName.rule</c>).</summary>
    public static bool LastNameCanBeUsed(string typed) => LastNameInAddress(typed).Length > 0;

    /// <summary>The address offered before the teacher changes it: the course, the section, the year and the last name.</summary>
    public static string Suggested(string course, string section, int year, string lastName)
    {
        string joined = $"{course.ToLowerInvariant()}-s{section}-{year}-{LastNameInAddress(lastName)}";
        var made = new StringBuilder();
        foreach (char character in joined)
        {
            char fits = IsAllowed(character) ? character : '-';
            if (fits == '-' && made.Length > 0 && made[^1] == '-') continue;
            made.Append(fits);
        }
        return made.ToString().Trim('-');
    }

    /// <summary>
    /// What the box holds of what was typed or pasted: capitals become small
    /// letters and hyphens in a row become one. Nothing else is changed, so
    /// what is sent is what is seen.
    /// </summary>
    public static string Held(string typed)
    {
        var held = new StringBuilder();
        foreach (char character in typed.ToLowerInvariant())
        {
            if (character == '-' && held.Length > 0 && held[^1] == '-') continue;
            held.Append(character);
        }
        return held.ToString();
    }

    public static State StateOf(string held)
    {
        foreach (char character in held)
        {
            if (!IsAllowed(character)) return State.CannotBeUsed;
        }
        if (held.Length == 0 || held[0] == '-' || held[^1] == '-') return State.Unfinished;
        return State.CanBeUsed;
    }

    /// <summary>The quiet line under the box: the whole address, or null while the box is empty or its problem is said in the line's place.</summary>
    public static string? NoteUnder(string held) =>
        held.Length == 0 || StateOf(held) == State.CannotBeUsed ? null : AddressNote(held);

    /// <summary>The problem said under the box, which is marked while it is; null when there is none.</summary>
    public static string? ProblemUnder(string held) =>
        StateOf(held) == State.CannotBeUsed ? AddressCannotBeUsed : null;

    private static bool IsAllowed(char character) => character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-';
}
