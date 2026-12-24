using System.Text.Json;
using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// Classes ▸ Roll Over…'s second step (#957; the mac's
/// <c>RollOverCustomDomain</c>): what happens to the section's custom domain
/// when it starts a new website. The teacher's choice is the only thing that
/// changes it. In the contract as <c>shared-rules.json</c> →
/// <c>subjectMenus.rollOverSheet.customDomain</c>.
/// </summary>
public static class RollOverCustomDomain
{
    // ---- Types ------------------------------------------------------------------

    /// <summary>What a teacher can choose for one domain, in the sheet's order.</summary>
    public enum Choice { Remove, Keep, Change }

    /// <summary>One domain's step: the host that holds it, and what is chosen.</summary>
    /// <param name="Destination">The destination type that holds the domain.</param>
    /// <param name="Domain">The domain the settings hold.</param>
    public sealed record Question(string Destination, string Domain)
    {
        /// <summary>What is chosen; Remove it when the step first comes.</summary>
        public Choice Choice { get; init; } = Choice.Remove;

        /// <summary>What is in the box under Change it, exactly as typed.</summary>
        public string Typed { get; init; } = "";

        /// <summary>Whether its step was shown and gone on from.</summary>
        public bool IsAnswered { get; init; }

        /// <summary>The service as its settings are named: never the other one.</summary>
        public string Service => Destination == "cloudflare_pages" ? "Cloudflare" : "Netlify";

        /// <summary>The host's own address, as a teacher knows it.</summary>
        public string Address => Destination == "cloudflare_pages" ? "Cloudflare Pages" : "Netlify";

        /// <summary>What is typed, reduced as Course Settings reduces it.</summary>
        public string NewDomain => CourseConfiguration.NormalizedCustomDomain(Typed);

        /// <summary>Whether Continue can be pressed.</summary>
        public bool GoesOn => Choice != Choice.Change || (NewDomain.Length > 0 && CourseConfiguration.CanBeAnAddress(NewDomain));

        /// <summary>What the last step's Custom domain row says (<c>lastStep.cases</c>).</summary>
        public string LastStepValue => Choice switch
        {
            Choice.Remove => AssistWording.MenuRollOverDomainRemovedValue(Address),
            Choice.Keep => AssistWording.MenuRollOverDomainKeptValue(Domain, Service),
            _ => AssistWording.MenuRollOverDomainChangedValue(NewDomain, Service),
        };

        /// <summary>The answer as the menu's call carries it.</summary>
        public JsonObject Sent()
        {
            var sent = new JsonObject { ["choice"] = Spelled(Choice), ["was"] = Domain };
            if (Choice == Choice.Change) sent["domain"] = NewDomain;
            return sent;
        }

        /// <summary>The grey line under a choice.</summary>
        public string LineUnder(Choice choice) => choice switch
        {
            Choice.Remove => AssistWording.RollOverDomainRemoveLine(Address),
            Choice.Keep => AssistWording.RollOverDomainKeepLine(Service),
            _ => AssistWording.RollOverDomainChangeLine(Service),
        };

        /// <summary>
        /// Whether the box is marked: a space at once, anything else that
        /// cannot be a domain when the box is left. An empty box never is.
        /// </summary>
        public bool IsMarked(bool boxWasLeft)
        {
            if (string.IsNullOrWhiteSpace(Typed)) return false;
            if (NewDomain.Length == 0) return boxWasLeft;
            if (CourseConfiguration.CanBeAnAddress(NewDomain)) return false;
            return boxWasLeft || NewDomain.Contains(' ');
        }
    }

    // ---- Stored properties --------------------------------------------------------

    /// <summary>The settings member that holds every section's domains.</summary>
    public const string SettingKey = "custom_domains";

    /// <summary>
    /// The argument only the menu's dialog sends: what was chosen for each
    /// domain, by destination type. No schema shows it, so it is read from the
    /// call before the binder drops it (<see cref="AssistWorkspace.MenuDomainsOfTheCall"/>).
    /// </summary>
    public const string MenuArgument = "custom_domains";

    // ---- Functions ------------------------------------------------------------------

    /// <summary>A choice's words.</summary>
    public static string TitleOf(Choice choice) => choice switch
    {
        Choice.Remove => AssistWording.RollOverDomainRemove,
        Choice.Keep => AssistWording.RollOverDomainKeep,
        _ => AssistWording.RollOverDomainChange,
    };

    /// <summary>A choice as the call and the trail spell it.</summary>
    public static string Spelled(Choice choice) => choice switch
    {
        Choice.Remove => "remove",
        Choice.Keep => "keep",
        _ => "change",
    };

    /// <summary>One question for each host the course deploys to now that holds a domain for the section, the primary first.</summary>
    public static List<Question> Questions(int section, CourseConfiguration settings)
    {
        var questions = new List<Question>();
        foreach (var destination in settings.AllDeployDestinations)
        {
            string domain = settings.CustomDomain(section, destination.Type);
            if (domain.Length > 0) questions.Add(new Question(destination.Type, domain));
        }
        return questions;
    }

    /// <summary>The domains asked about: those the course's hosts hold, when the question was asked and the answer is a new address.</summary>
    public static IReadOnlyList<Question> AskedAbout(RollOverFromTheMenu.Website website, string? answer, IReadOnlyList<Question> domains) =>
        website == RollOverFromTheMenu.Website.Asked && answer == RollOverFromTheMenu.StartANewWebsite ? domains : [];

    /// <summary>
    /// Whether an assistant hands this rollover to the menu before anything is
    /// written (<c>customDomain.assistantsCases</c>); no answer yet is null or empty.
    /// </summary>
    public static bool AnAssistantNeedsTheMenu(RollOverFromTheMenu.Website website, string? answer, bool hasADomain)
    {
        return website == RollOverFromTheMenu.Website.Asked && hasADomain && !string.Equals(answer, RollOverFromTheMenu.KeepTheSameWebsite, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The answers a call carries put into the questions, or null when one is
    /// missing, is about another domain, or could not have been chosen in the
    /// dialog.
    /// </summary>
    public static List<Question>? Answered(IReadOnlyList<Question> questions, JsonObject? sent)
    {
        var answered = new List<Question>();
        foreach (Question question in questions)
        {
            if (sent?[question.Destination] is not JsonObject answer || TextOf(answer["was"]) != question.Domain) return null;
            Choice? chosen = null;
            foreach (Choice choice in Enum.GetValues<Choice>())
            {
                if (Spelled(choice) == TextOf(answer["choice"])) chosen = choice;
            }
            if (chosen is not { } known) return null;
            Question copy = question with { Choice = known, Typed = TextOf(answer["domain"]) ?? "" };
            if (!copy.GoesOn) return null;
            answered.Add(copy);
        }
        return answered;
    }

    private static string? TextOf(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    /// <summary>The settings with each answer carried out for this section, and nothing else touched.</summary>
    public static JObject CarryingOut(IReadOnlyList<Question> answers, int section, JObject settings)
    {
        JObject changed = (JObject)settings.DeepClone();
        foreach (Question answer in answers)
        {
            if (answer.Choice == Choice.Keep) continue;
            changed = Putting(answer.Choice == Choice.Change ? answer.NewDomain : "", section, answer.Destination, changed);
        }
        return changed;
    }

    /// <summary>The settings with one domain of one section put in, or taken out (""), leaving no empty entry behind.</summary>
    private static JObject Putting(string domain, int section, string destination, JObject settings)
    {
        var changed = (JObject)settings.DeepClone();
        CourseConfiguration.FromDictionary(changed).SetCustomDomain(section, destination, domain);
        if (domain.Length == 0 && changed[SettingKey]?["sections"] is JObject sections
            && sections["section" + section.ToString(System.Globalization.CultureInfo.InvariantCulture)] is JObject { Count: 0 } here)
            here.Parent!.Remove();
        return changed;
    }

    /// <summary>What was chosen for each domain, for the trail: never the domain itself.</summary>
    public static string ForTheTrail(IReadOnlyList<Question> answers)
    {
        string line = "";
        foreach (Question answer in answers) line += $"; the {answer.Service} custom domain: {Spelled(answer.Choice)}";
        return line;
    }

    /// <summary>
    /// After Delete Website put the old website's record back: the domain
    /// that host had goes back with it, unless it was changed since the
    /// rollover. Compared by value: no entry and an empty one are the same.
    /// </summary>
    internal static void PutBack(UndoStep step, string destination, int section, string root)
    {
        foreach (UndoOp op in step.Ops)
        {
            if (!op.GoesWithTheWebsiteRecords || op.Path is not { } path) continue;
            string file = Path.Combine(root, path);
            CourseConfiguration settings = CourseConfiguration.Load(file);
            string before = DomainIn(op.ValueBefore, settings, section, destination);
            string after = DomainIn(op.ValueAfter, settings, section, destination);
            if (before == after || settings.CustomDomain(section, destination) != after) continue;
            settings.RecordOnDisk(values => Putting(before, section, destination, values), file);
        }
    }

    /// <summary>One domain as a step's own value of the whole setting holds it.</summary>
    private static string DomainIn(UndoJson? value, CourseConfiguration settings, int section, string destination)
    {
        JObject asItWas = settings.ValuesForPuttingBack();
        asItWas.Remove(SettingKey);
        if (value?.Spelled() is { } spelled) asItWas[SettingKey] = JToken.Parse(spelled);
        return CourseConfiguration.FromDictionary(asItWas).CustomDomain(section, destination);
    }
}

/// <summary>
/// What the Roll Over dialog holds while it is open (the mac's
/// <c>RollOverFromTheMenu.Choice</c>, #957): the answer about the website, and
/// one step for each custom domain after it. A step is held by its service,
/// never by its place in the list, which can grow or shrink under the dialog.
/// </summary>
public sealed class RollOverSteps
{
    // ---- Stored properties -----------------------------------------------------------

    public RollOverSteps(RollOverFromTheMenu.Website website, IReadOnlyList<RollOverCustomDomain.Question> domains,
                         RollOverAddressWord.Question? word = null)
    {
        Website = website;
        Domains = [.. domains];
        Word = word;
    }

    /// <summary>The website rule's answer, read when the dialog opened and again at each button that goes on.</summary>
    public RollOverFromTheMenu.Website Website { get; private set; }

    /// <summary>The word for a new address (#915); null when the new website's address would be its own without one.</summary>
    public RollOverAddressWord.Question? Word { get; private set; }

    /// <summary>The answer to the website question; null while nothing is chosen.</summary>
    public string? Answer { get; set; }

    /// <summary>The section's custom domains, the primary's first, each with what is chosen for it.</summary>
    public List<RollOverCustomDomain.Question> Domains { get; private set; }

    /// <summary>The service whose domain's step is showing; null is the first step.</summary>
    public string? DomainShowing { get; private set; }

    // ---- Computed properties -----------------------------------------------------------

    /// <summary>The domains this rollover asks about.</summary>
    public IReadOnlyList<RollOverCustomDomain.Question> AskedAbout => RollOverCustomDomain.AskedAbout(Website, Answer, Domains);

    /// <summary>The question whose step is showing; null on the first step.</summary>
    public RollOverCustomDomain.Question? QuestionShowing => QuestionFor(DomainShowing);

    /// <summary>What the call's <c>website</c> carries, or null while it cannot be sent.</summary>
    public string? WebsiteSent => RollOverFromTheMenu.WebsiteSent(Website, Answer);

    /// <summary>Whether another domain's step follows the one showing.</summary>
    public bool AnotherDomainFollows => NextService() is not null;

    /// <summary>Whether Continue can be pressed on the step showing.</summary>
    public bool GoesOn => QuestionShowing is { } question ? question.GoesOn
        : WebsiteSent is not null && (!AsksForAWord || Word!.GoesOn);

    /// <summary>Whether the word's box is showing: under A new address, when that address would otherwise be used twice.</summary>
    public bool AsksForAWord => Website == RollOverFromTheMenu.Website.Asked && Answer == RollOverFromTheMenu.StartANewWebsite && Word is not null;

    /// <summary>The word as the call carries it; null when none is asked for.</summary>
    public string? WordSent => AsksForAWord ? Word!.Word : null;

    // ---- Functions ----------------------------------------------------------------------

    /// <summary>The answers as the call carries them; null when no domain is asked about.</summary>
    public JsonObject? DomainsSent()
    {
        if (AskedAbout.Count == 0) return null;
        var sent = new JsonObject();
        foreach (var question in AskedAbout) sent[question.Destination] = question.Sent();
        return sent;
    }

    /// <summary>The question about one service's domain; null when it is not asked about now.</summary>
    private RollOverCustomDomain.Question? QuestionFor(string? service)
    {
        foreach (var question in AskedAbout)
        {
            if (question.Destination == service) return question;
        }
        return null;
    }

    /// <summary>
    /// What was chosen or typed in a step. Dropped when that service's domain
    /// has gone, or is another one, since the step was drawn. Whether the step
    /// was gone on from is never a step's own to say.
    /// </summary>
    public void Take(RollOverCustomDomain.Question changed)
    {
        for (int index = 0; index < Domains.Count; index++)
        {
            if (Domains[index].Destination == changed.Destination && Domains[index].Domain == changed.Domain)
                Domains[index] = changed with { IsAnswered = Domains[index].IsAnswered };
        }
    }

    /// <summary>What was typed in the word's box.</summary>
    public void TakeTheWord(string typed)
    {
        if (Word is { } question) Word = question with { Word = RollOverAddressWord.Settled(typed) };
    }

    /// <summary>
    /// Whether the teacher must look at the first step again, because the
    /// section was deployed or its records changed under the dialog:
    /// <paramref name="website"/> and <paramref name="word"/> are what they
    /// say now. What was typed is kept.
    /// </summary>
    public bool TheAddressChanged(RollOverFromTheMenu.Website website, RollOverAddressWord.Question? word)
    {
        string typed = Word?.Word ?? "";
        bool websiteChanged = Website != website;
        Website = website;
        Word = word is null ? null : word with { Word = typed };
        if (!websiteChanged && (!AsksForAWord || Word!.GoesOn)) return false;
        DomainShowing = null;
        return true;
    }

    /// <summary>Continue, while another domain's step follows.</summary>
    public void ShowTheNextDomain()
    {
        TheStepShowingIsAnswered();
        DomainShowing = NextService();
    }

    /// <summary>Back: one step, every choice kept.</summary>
    public void GoBack()
    {
        if (DomainShowing is null) return;
        string? before = null;
        foreach (var question in AskedAbout)
        {
            if (question.Destination == DomainShowing) break;
            before = question.Destination;
        }
        DomainShowing = before;
    }

    /// <summary>
    /// Whether the teacher must look at a domain's step again, because the
    /// settings changed under the dialog (<c>customDomain.changedUnderTheSheet</c>):
    /// <paramref name="now"/> is what they hold. A domain whose step has not
    /// been shown is never passed over.
    /// </summary>
    public bool MustLookAgain(bool atThePlan, IReadOnlyList<RollOverCustomDomain.Question> now)
    {
        TheStepShowingIsAnswered();
        var askedBefore = new List<RollOverCustomDomain.Question>(AskedAbout);
        var asTheyAreNow = new List<RollOverCustomDomain.Question>();
        foreach (var question in now)
        {
            var kept = question;
            foreach (var earlier in Domains)
            {
                if (earlier.Destination == question.Destination && earlier.Domain == question.Domain) kept = earlier;
            }
            asTheyAreNow.Add(kept);
        }
        Domains = asTheyAreNow;
        var asked = AskedAbout;
        string? firstNotAnswered = null;
        foreach (var question in asked)
        {
            if (!question.IsAnswered) firstNotAnswered ??= question.Destination;
        }
        if (atThePlan)
        {
            if (asked.SequenceEqual(askedBefore)) return false;
            DomainShowing = firstNotAnswered;
            return true;
        }
        if (DomainShowing is not { } showing) return false;
        // The steps up to the one showing are past, unless one of them is new
        // or it has gone itself; then every step not answered is due.
        bool isStillThere = false;
        foreach (var question in asked)
        {
            if (question.Destination == firstNotAnswered && !isStillThere)
            {
                DomainShowing = firstNotAnswered;
                return true;
            }
            if (question.Destination == showing) isStillThere = true;
        }
        if (!isStillThere) DomainShowing = asked.Count > 0 ? asked[^1].Destination : null;
        return false;
    }

    private string? NextService()
    {
        bool isPast = DomainShowing is null;
        foreach (var question in AskedAbout)
        {
            if (isPast) return question.Destination;
            if (question.Destination == DomainShowing) isPast = true;
        }
        return null;
    }

    private void TheStepShowingIsAnswered()
    {
        for (int index = 0; index < Domains.Count; index++)
        {
            if (Domains[index].Destination == DomainShowing) Domains[index] = Domains[index] with { IsAnswered = true };
        }
    }
}
