using System.Text.Json;

namespace Plantoir.Core.Scripting;

/// <summary>
/// A question a script asks, by its name (#1019; <c>contracts/app-rules.json</c>
/// → <c>scriptQuestions</c>): the <c>PLANTOIR_QUESTION: &lt;id&gt; &lt;json&gt;</c>
/// line it prints directly before it asks. The words of the question are never
/// read to find out which one it is.
/// </summary>
public sealed class ScriptQuestion
{
    // MARK: - Stored properties

    public const string Marker = "PLANTOIR_QUESTION:";

    /// <summary>The website a section had was deleted at Netlify, or it never had one: what is its address to be?</summary>
    public const string SiteName = "siteName";

    /// <summary>Netlify says the address is somebody else's.</summary>
    public const string SiteNameConflict = "siteNameConflict";

    /// <summary>The teacher's GitHub account has a repository of that name.</summary>
    public const string RepositoryNameConflict = "repositoryNameConflict";

    /// <summary>The last name, for a new website's address; asked for once, then saved by the script.</summary>
    public const string TeacherSurname = "teacherSurname";

    /// <summary>The username colleagues type before a share of unit plans opens.</summary>
    public const string UnitPlanUsername = "unitPlanUsername";

    /// <summary>The password that goes with it.</summary>
    public const string UnitPlanPassword = "unitPlanPassword";

    public const string NetlifyToken = "netlifyToken";
    public const string CloudflareToken = "cloudflareToken";
    public const string GitHubToken = "githubToken";
    public const string CloudflareAccountID = "cloudflareAccountID";

    /// <summary>Whether to share the files in the two tables of a share of unit plans.</summary>
    public const string UnitPlanLists = "unitPlanLists";

    /// <summary>Any of the settings of a new course. New Course reads its script's prompts and answers them itself (<see cref="NewCourseCreator"/>).</summary>
    public const string NewCourseSettings = "newCourseSettings";

    /// <summary>What a deploy says that ended at a question with no dialog (<c>scriptQuestions.deployWithNoSheet.says</c>), under "Something went wrong".</summary>
    public const string DeployWithNoDialog =
        "The deploy stopped at a question that Plantoir could not show you.\n\n" +
        "This is most likely a fault in Plantoir, not something you did.\n\n" +
        "Choose Deploy again. If it happens again, choose Report a Problem… from the Help menu.";

    public string Id { get; }

    private readonly Dictionary<string, string> _facts;

    // MARK: - Computed properties

    /// <summary>Whether the task panel, which shows a deploy or a preview, has a dialog for it. The last name has none: it is asked for before a run starts.</summary>
    public bool HasADialogInATask => Id is SiteName or SiteNameConflict or RepositoryNameConflict || IsOfAnAccount;

    /// <summary>Whether the one dialog of a share of unit plans has a step for it.</summary>
    public bool HasADialogInAShare => Id is UnitPlanUsername or UnitPlanPassword or UnitPlanLists || IsOfAnAccount;

    /// <summary>Answered by New Course, and by nobody the runner could ask: naming it neither opens a dialog nor ends the run.</summary>
    public bool IsAnsweredByNewCourse => Id is NewCourseSettings;

    private bool IsOfAnAccount => Id is NetlifyToken or CloudflareToken or GitHubToken or CloudflareAccountID;

    /// <summary>Read without echo. An answer held for one is typed at its prompt, not at the line that names it: a program may throw away what was typed before it began to read a password.</summary>
    public bool IsReadWithoutEcho => Id is UnitPlanPassword;

    // MARK: - Initializer

    public ScriptQuestion(string id, IReadOnlyDictionary<string, string> facts)
    {
        Id = id;
        _facts = new Dictionary<string, string>(facts, StringComparer.Ordinal);
    }

    // MARK: - Functions

    /// <summary>One of the line's facts; empty when it has none of that name.</summary>
    public string Fact(string name) => _facts.GetValueOrDefault(name, "");

    /// <summary>The question a whole line names; null for any other line.</summary>
    public static ScriptQuestion? Parse(string line)
    {
        int marker = line.IndexOf(Marker, StringComparison.Ordinal);
        if (marker < 0) return null;
        string said = line[(marker + Marker.Length)..].Trim();
        int space = said.IndexOf(' ');
        string id = space < 0 ? said : said[..space];
        if (id.Length == 0) return null;

        var facts = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using JsonDocument read = JsonDocument.Parse(space < 0 ? "{}" : said[space..]);
            if (read.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty fact in read.RootElement.EnumerateObject())
                {
                    facts[fact.Name] = fact.Value.ValueKind == JsonValueKind.String
                        ? fact.Value.GetString() ?? ""
                        : fact.Value.GetRawText();
                }
            }
        }
        catch (JsonException)
        {
            // The script waits whatever its facts look like: it is asked with none.
            facts.Clear();
        }
        return new ScriptQuestion(id, facts);
    }

    /// <summary>
    /// What a question takes as "stop"
    /// (<c>shared-rules.json</c> → <c>websiteAddress.duringADeploy.stopDeploying</c>).
    /// Null for one with no way out: at <see cref="SiteName"/> a <c>q</c>
    /// would become the website's address.
    /// </summary>
    public static string? WayOutOf(string id) => id is SiteNameConflict or RepositoryNameConflict ? "q" : null;
}
