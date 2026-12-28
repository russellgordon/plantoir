using System;
using System.Globalization;
using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// A deploy the teacher wants to happen while they are asleep.
///
/// "Deploy tomorrow's class at 6:30 AM" — so the class is live before the
/// students are, without the teacher being at their desk at half six.
///
/// The honest part of this is what it does NOT promise. It asks Windows to
/// run a task at a time; it cannot make a computer that is switched off run
/// anything, and it deliberately does not set a wake timer. A wake timer
/// depends on the hardware, the power plan, and on the machine being asleep
/// rather than shut down or hibernating, and it fails SILENTLY when any of
/// those is not true — which for a teacher means walking into class to find
/// yesterday's site still up. A plain warning they can act on beats a promise
/// that might not be kept.
/// </summary>
public sealed class ScheduledDeploy
{
    /// <summary>
    /// The form Plantoir itself WRITES a scheduled moment in — the assistant's
    /// "deploy tomorrow's class at 6:30" card, and what the model is told to
    /// send.
    /// </summary>
    public const string WrittenForm = "yyyy-MM-dd HH:mm";

    /// <summary>
    /// The moment a <c>when</c> names, or null when it names none. Every
    /// reader of a scheduled moment goes through here.
    /// </summary>
    /// <remarks>
    /// <para><b>ONE reader, because the halves of a round trip have to agree
    /// and each half looks right on its own.</b> The string is usually one
    /// Plantoir wrote a moment earlier, invariantly; a bare
    /// <c>DateTime.TryParse</c> reads its year in the machine's DEFAULT
    /// CALENDAR. Measured on a Thai-locale machine: <c>"2026-09-20 06:30"</c>
    /// comes back as <b>1483-09-20</b> — which is in the past, so
    /// <see cref="Problem"/> answers "…has already passed. Pick a time still
    /// to come." and NOTHING IS SCHEDULED, while the approval card the
    /// teacher had just read named a weekday from the fifteenth century.</para>
    ///
    /// <para>Three steps, most specific first. <b>The form the app writes</b>,
    /// exact and invariant. Then an <b>invariant lenient</b> parse, which
    /// covers what a model sends when it is close but not exact — a <c>T</c>
    /// separator, a missing leading zero, "6:30 AM". Only then the machine's
    /// own culture, for a genuinely human-written shape, where there is no
    /// fixed form to pin it to and the teacher's own conventions are the best
    /// guess available.</para>
    ///
    /// <para>Formatting is NOT symmetrical with this and should not be: a
    /// moment shown to a teacher is written in their culture, because that
    /// sentence is theirs. What must be invariant is the wire.</para>
    ///
    /// <para>Same family as the writer sites in
    /// <see href="https://github.com/russellgordon/plantoir/issues/144">issue
    /// #144</see>, met from the reading end — which is how a culture audit
    /// scoped to writers alone misses half of a round trip.</para>
    /// </remarks>
    public static DateTime? ReadTheMoment(string when)
    {
        if (DateTime.TryParseExact(when, WrittenForm, CultureInfo.InvariantCulture,
                                          DateTimeStyles.None, out var written))
        {
            return written;
        }
        if (DateTime.TryParse(when, CultureInfo.InvariantCulture, DateTimeStyles.None, out var close))
        {
            return close;
        }
        return DateTime.TryParse(when, out var human) ? human : null;
    }

    /// <summary>
    /// Why this section cannot be scheduled, in plain words, or null if it can.
    ///
    /// Shared by the assistant and by the sidebar's own "Schedule Deploy…", so
    /// the two paths cannot drift. A refusal that only one of them makes is a
    /// refusal a teacher can walk around by using the other door — and the
    /// thing being walked around here is a deploy that would sit waiting on a
    /// question at half six in the morning.
    /// </summary>
    /// <summary>
    /// "scheduled deploy could not be set" for a refusal at the ACT, before
    /// anything was written (#344 / mac #322): schedule_deploy from either
    /// assistant. Carries the moment, the destinations by KIND — never a
    /// folder's path — and the refusal's first sentence. Not written by the
    /// approval card or plan_scheduled_deploy, which are advisory and repeat;
    /// the schedule dialog cannot reach it, because its button is disabled
    /// while the same check refuses.
    /// </summary>
    /// <remarks>
    /// Since #396 the destination is the one that CAUSED the refusal — a
    /// course that also deploys to Cloudflare Pages, refused over the Account
    /// ID, is "deploying to Cloudflare Pages", where it used to name the
    /// primary whatever the cause. A refusal that is not about a destination
    /// (a time already passed, a course kept for reference) names every
    /// destination by kind, joined "A and B".
    /// </remarks>
    public static void NoteRefusedAtTheAct(AssistWorkspace workspace, string courseCode, int sectionNumber,
                                           DateTime moment, string refusal)
    {
        string kinds;
        string code = courseCode;
        try
        {
            var course = workspace.Course(courseCode);
            code = course.Code;
            kinds = CausingDestination(RefusalOf(course, sectionNumber, AssistWorkspace.CurrentCloudflareAccountId(), workspace.LastTokensRead))
                    ?? Models.DeployCommand.EveryDestinationByType(course.Configuration);
        }
        catch (Exception) { kinds = "its destination"; }
        int stop = refusal.IndexOf(". ", StringComparison.Ordinal);
        string first = stop > 0 ? refusal[..(stop + 1)] : refusal;
        Scripting.ActivityTrail.Note(Scripting.ActivityTrail.Event.ScheduledDeployCouldNotBeSet,
            $"could not set a scheduled deploy for {DateText.Stamp(moment)}, deploying to {kinds}: {first}",
            code, sectionNumber);
    }

    /// <summary>The destination, by kind, a refusal was ABOUT (#396), or null when it is about none.</summary>
    internal static string? CausingDestination(Refusal? refusal) => refusal?.Key switch
    {
        "deployFolderNeedsAttention" or "additionalDeployFolderNeedsAttention" => "a folder on this computer",
        "cloudflareAccountMissing" or "additionalCloudflareAccountMissing" => "Cloudflare Pages",
        "tokenMissing" => refusal.Destination,
        "neverDeployed" or "additionalDestinationNeverDeployed" => refusal.Destination,
        _ => null,
    };

    public static string? Problem(Models.Course course, int sectionNumber, DateTime when, DateTime now, string cloudflareAccountID = "",
                                  Models.SavedDeployTokens? tokens = null)
    {
        // FIRST, whatever time was asked for (#241, door "the Schedule
        // Deploy… sheet"): a course kept for reference is refused before
        // "that time has already passed", which would invite another time.
        if (Models.ReferenceCourse.IsKeptForReference(course))
            return Models.ReferenceCourse.RefusalSentence(Models.ReferenceCourse.ShownCode(course));

        if (TimeHasPassed(course, when, now))
            return $"{when:dddd d MMMM, h:mm tt} has already passed. Pick a time still to come.";

        return RefusalOf(course, sectionNumber, cloudflareAccountID, tokens) is { } refusal
            ? SentenceFor(refusal, course, sectionNumber)
            : null;
    }

    /// <summary>
    /// Whether <see cref="Problem"/> is that the time picked has already passed:
    /// the one reason that is about the time, and not about something still to be
    /// done (ruling 286.2). A course kept for reference is refused whatever the time.
    /// </summary>
    public static bool TimeHasPassed(Models.Course course, DateTime when, DateTime now) =>
        !Models.ReferenceCourse.IsKeptForReference(course) && when <= now;

    /// <summary>
    /// One of <c>scheduledDeployRefusals</c>' keys, and the destination it is
    /// about when it names one. <paramref name="Need"/> is what an account or
    /// token refusal says (<c>deployTokens.deployGreyed</c>, #1129).
    /// </summary>
    public sealed record Refusal(string Key, string? Destination = null, Models.DeployAccountNeed? Need = null);

    /// <summary>
    /// Every refusal <c>scheduledDeployRefusals</c> makes EXCEPT a time already
    /// passed, in its order, as a key. ONE decision for the schedule sheet (which
    /// words it as a whole sentence, <see cref="Problem"/>) and for the run that
    /// checks it all again when it fires (#347,
    /// <c>scheduledDeployCancellation.theDestination</c>), so the two cannot
    /// drift apart — a second copy of these checks is exactly the option (b)
    /// #347 rejected.
    /// </summary>
    public static Refusal? RefusalOf(Models.Course course, int sectionNumber, string cloudflareAccountID,
                                     Models.SavedDeployTokens? tokens = null)
    {
        // A course kept for reference is never deployed (#241): the MARKER,
        // read strictly, and never whether its pages are locked.
        if (Models.ReferenceCourse.IsKeptForReference(course))
            return new Refusal("keptForReference");

        // The PRIMARY destination — unchanged order from before a course could
        // have more than one.
        if (course.Configuration.DeployTarget == "local_folder"
            && Models.CourseConfiguration.DeployFolderProblem(course.Configuration.DeployFolderPath) is not null)
            return new Refusal("deployFolderNeedsAttention");

        // The one rule for every way to deploy (#1129). A run by itself gives
        // no tokens, so only the Account ID is asked about then.
        var need = Models.DeployAccountNeed.First(course.Configuration.AllDeployDestinations, cloudflareAccountID,
                                                  tokens ?? Models.SavedDeployTokens.Unknown);
        string primary = course.Configuration.AllDeployDestinations[0].Type;
        if (need is not null && need.IsAbout(primary)) return AccountRefusal(need, primary, "cloudflareAccountMissing");

        // Every ADDITIONAL destination gets the same two checks — a
        // redundancy target with no valid folder or credential would
        // otherwise sit silently broken until the scheduled moment, exactly
        // the surprise asking everything up front exists to prevent.
        foreach (var target in course.Configuration.AdditionalDeployTargets)
        {
            if (target.Type == "local_folder"
                && Models.CourseConfiguration.DeployFolderProblem(target.Path) is not null)
                return new Refusal("additionalDeployFolderNeedsAttention");
            if (need is not null && need.IsAbout(target.Type))
                return AccountRefusal(need, target.Type, "additionalCloudflareAccountMissing");
        }

        if (!Models.DeployCommand.HasDeployedBefore(sectionNumber, course))
            return new Refusal("neverDeployed", Models.DeployCommand.DestinationDescription(
                course.Configuration.AllDeployDestinations[0]));

        // Same reasoning, for any additional destination that has never
        // gone out — a brand-new Netlify or Cloudflare destination also
        // asks what to call the site, and local_folder never does
        // (HasDeployedBefore reports it as always ready).
        foreach (var target in course.Configuration.AdditionalDeployTargets)
        {
            if (!Models.DeployCommand.HasDeployedBefore(sectionNumber, course, target.Type))
                return new Refusal("additionalDestinationNeverDeployed", Models.DeployCommand.DestinationDescription(
                    new Models.CourseConfiguration.DeployDestination(target.Type, target.Path)));
        }

        return null;
    }

    private static Refusal AccountRefusal(Models.DeployAccountNeed need, string type, string accountKey) =>
        new(need.IsAboutTheToken ? "tokenMissing" : accountKey,
            Models.DeployCommand.DestinationDescription(new Models.CourseConfiguration.DeployDestination(type, "")), need);

    /// <summary>The schedule sheet's whole sentence for a refusal.</summary>
    private static string SentenceFor(Refusal refusal, Models.Course course, int sectionNumber) =>
        refusal.Key switch
        {
            "keptForReference" =>
                Models.ReferenceCourse.RefusalSentence(Models.ReferenceCourse.ShownCode(course)),
            "deployFolderNeedsAttention" =>
                $"{course.Code} deploys to a folder, and that folder needs attention first: " +
                Models.CourseConfiguration.DeployFolderProblem(course.Configuration.DeployFolderPath),
            "cloudflareAccountMissing" or "additionalCloudflareAccountMissing" or "tokenMissing" => refusal.Need!.AsText,
            "additionalDeployFolderNeedsAttention" =>
                $"{course.Code} also deploys to a folder, and that folder needs attention first: " +
                course.Configuration.AdditionalDeployTargets
                    .Where(target => target.Type == "local_folder")
                    .Select(target => Models.CourseConfiguration.DeployFolderProblem(target.Path))
                    .First(problem => problem is not null),
            "neverDeployed" =>
                // Names the destination (#344 / mac #322): a teacher who
                // expected somewhere else sees the disagreement at once.
                $"{course.Code} Section {sectionNumber} has never been deployed to {refusal.Destination}, so deploying " +
                "it there asks what to call the website. Nobody would be there to answer that at the scheduled " +
                $"time, and it would wait. Deploy it to {refusal.Destination} once from Plantoir, and after that " +
                "it can be scheduled.",
            "additionalDestinationNeverDeployed" =>
                $"{course.Code} Section {sectionNumber} has never been deployed to {refusal.Destination}, " +
                "so deploying it there asks what to call that site. Nobody would be there to answer " +
                "that at the scheduled time, and it would wait. Deploy it there once from Plantoir, " +
                "and after that it can be scheduled.",
            _ => throw new ArgumentOutOfRangeException(nameof(refusal)),
        };

    public required string CourseCode { get; init; }
    public required int SectionNumber { get; init; }
    public required DateTime When { get; init; }

    /// <summary>
    /// The classes a caller NAMED (plan_scheduled_deploy's <c>classes</c>), each
    /// with whether it is published — null when no page in the section is called
    /// that. Only named classes: the section-wide list of unpublished classes
    /// was REMOVED from scheduling on Russell's decision of 2026-09-30 (#400,
    /// mac #396, <c>scheduledDeployRefusals.alsoSaid</c>) — classes later in the
    /// year are unpublished on purpose all year, so it fired on every schedule,
    /// and its "deploying now" was wrong on a sheet that deploys later.
    /// </summary>
    public IReadOnlyList<(string Title, bool? Published)> ClassesNamed { get; init; } = [];

    /// <summary>
    /// How late this course's deploy may still run, in days
    /// (<see cref="Models.CourseConfiguration.ScheduledDeployMayRunLateDays"/>,
    /// <c>scheduledDeployCancellation.theSetting</c>). <see cref="Describe"/>
    /// names it because a missed moment is NOT a deploy that never happens
    /// (#554, #1179): the task is tried again until the teacher is signed in
    /// (<see cref="TaskScheduling.TaskXml"/>), and only this window stops a late one.
    /// </summary>
    public int MayRunLateDays { get; init; } = Models.CourseConfiguration.DefaultMayRunLateDays;

    /// <summary>
    /// A lateness window in the words the setting's choices use
    /// (<c>scheduledDeployCancellation.wording.settingChoices</c>: "1 day",
    /// "3 days", "1 week", "2 weeks"), pinned against the contract by
    /// <c>ScheduledDeployTests.TheWindowIsSaidInTheSettingsOwnWords</c>.
    /// </summary>
    public static string WindowInWords(int days) => days switch
    {
        1 => "1 day",
        7 => "1 week",
        14 => "2 weeks",
        _ => $"{days} days",
    };

    /// <summary>
    /// EVERY destination the deploy goes to, primary first and then each
    /// additional in the order saved, joined "A", "A and B", "A, B and C" — in
    /// the sheet's words (a folder by its path). Built from the same list the
    /// run deploys to, <see cref="Models.CourseConfiguration.AllDeployDestinations"/>
    /// (<c>scheduledDeployRefusals.planOpening</c>, #400). It used to name the
    /// primary alone, so MPM2D's Netlify-and-Cloudflare sheet said "to Netlify".
    /// </summary>
    public required string Destination { get; init; }

    /// <summary>Every destination, in the sheet's words, joined the way a teacher says a list.</summary>
    public static string EveryDestination(Models.CourseConfiguration configuration) =>
        Scripting.MultiDestinationDeployRunner.JoinedWithAnd(
            configuration.AllDeployDestinations.Select(Models.DeployCommand.DestinationDescription).ToList());

    /// <summary>
    /// What the in-app assistant's card and the <c>schedule_deploy</c> answer
    /// say has to be true of the computer at the moment
    /// (<c>scheduledDeployRefusals.staySignedInOnWindows.assistantAsksAndAnswers</c>):
    /// the mac's <c>AssistWording.awakeThenOnThisPlatform</c> and, on a PC,
    /// signed in (ruling 257.2), since Windows starts the task only then. Before
    /// #547 both also said "plugged in if it is a laptop", which was untrue:
    /// the task is registered to run on battery (<c>TaskScheduling</c>:
    /// <c>DisallowStartIfOnBatteries=false</c>), and a scheduled deploy needs
    /// the computer AWAKE, not on mains (the mac's #521, Russell 2026-10-13).
    /// </summary>
    public const string AwakeThenWithTheLidOpen = "on and awake then, with the lid open and you signed in.";

    /// <summary>
    /// What the clock beside a section says the PC needs, when the pointer
    /// rests on it (<c>staySignedInOnWindows.clockBesideASection</c>, ruling 257.2).
    /// </summary>
    public const string WhatTheClockSaysItNeeds = "This computer must be on and awake, with you signed in.";

    /// <summary>The plan's list of what must be true of the PC (<c>staySignedInOnWindows.assistantPlanList</c>).</summary>
    public static IReadOnlyList<string> WhatThePlanSaysItNeeds { get; } =
    [
        "switched on, and awake — not asleep, shut down, or hibernating",
        "signed in to your own account",
        "with the lid open, if closing it puts it to sleep",
    ];

    /// <summary>
    /// The one thing about a battery worth saying (#547, following the mac's
    /// #521; Russell's ruling of 2026-10-16): on battery a PC's power plan
    /// (and Modern Standby) puts it to sleep sooner than on mains, and a
    /// sleeping PC does not deploy. Windows' own words about a PC's own sleep —
    /// the mac's sentence says "a Mac", so it is not reused. Said on its own
    /// line in <see cref="Describe"/> (what <c>plan_scheduled_deploy</c>
    /// returns) — and NOT on the assistant's card or in the
    /// <c>schedule_deploy</c> answer, as on the mac, nor in the sidebar's
    /// dialog, whose row Until then says "plugged in" (ruling 222.11). No
    /// contract holds it on either platform; were it ever lifted into one it
    /// would be written once with <c>{machine}</c> ("On battery, a {machine}
    /// goes to sleep sooner…"), which "a PC" and "a Mac" fill with no rewording.
    /// </summary>
    public const string OnBatterySleepsSooner =
        "On battery, a PC goes to sleep sooner, so be sure to keep it awake until then.";

    /// <summary>What the dialog is called where no section is named: the start of its title, and Help's name for it.</summary>
    public const string DialogName = "Schedule a deploy";

    /// <summary>
    /// The dialog's title, which names the section, since none of its rows
    /// does (<c>scheduledDeployRefusals.dialogRowsOnWindows.title</c>, ruling
    /// 223.15). Narrator reads it for the part that scrolls too.
    /// </summary>
    public static string DialogTitle(string course, int section) => $"{DialogName} of {course} Section {section}";

    /// <summary>
    /// What the sidebar's Schedule a deploy dialog says under the day and the
    /// time: each fact once, as a row
    /// (<c>scheduledDeployRefusals.dialogRowsOnWindows</c>, ruling 222.11).
    /// Every destination is named (#400), and the lateness is the course's own.
    /// </summary>
    public static IReadOnlyList<FactsQuestionRow> DialogRows(CourseConfiguration configuration) =>
    [
        new("Goes to", EveryDestination(configuration)),
        new("Includes", "Everything you write before then"),
        new("Until then", "Stay signed in, and leave this PC on and awake, plugged in, with the lid open"),
        new("If it is off or asleep", "Windows deploys the next time the PC is on and you are signed in"),
        new($"If that is over {WindowInWords(configuration.ScheduledDeployMayRunLateDays)} late", "The deploy is cancelled, and the site stays as it is"),
        new("If the build fails", "Nothing is deployed, and the site stays as it is"),
    ];

    /// <summary>
    /// What becomes of the deploy when the PC is off or asleep at the time
    /// (<c>scheduledDeployRefusals.planClosing.whenAsleepThenOnWindows</c>;
    /// the words are ruling 223.16's, the same as the dialog's rows): said by
    /// <see cref="Describe()"/>, which has just said that Plantoir does not
    /// wake the computer up. It names no class, so a club's is the same.
    /// </summary>
    public static string WhenAsleepAtThatTime(int mayRunLateDays) =>
        "If it is off or asleep at that time, Windows deploys the next time the PC is on and you are signed in. " +
        $"If that is more than {WindowInWords(mayRunLateDays)} late, the deploy is cancelled, and the site stays as it is.";

    /// <summary>The sidebar dialog's label for the day and the time: the mac's.</summary>
    public const string DeployAtLabel = "Deploy at";

    /// <summary>
    /// What the teacher is agreeing to — including everything that has to be
    /// true of the computer, said plainly and up front.
    /// </summary>
    public string Describe() => Describe(ClassNoun.Class);

    /// <summary>The same in the course's own noun (#1031): the meeting form is the TEACHER's copy only.</summary>
    public string Describe(ClassNoun noun)
    {
        List<string> lines =
        [
            $"Deploy {CourseCode} Section {SectionNumber} to {Destination} at " +
            $"{When:dddd d MMMM, h:mm tt}.",
            "",
            "For this to happen, at that moment this computer must be:",
            .. WhatThePlanSaysItNeeds.Select(need => "  • " + need),
            "",
            OnBatterySleepsSooner,
            "",
            "Plantoir does not wake the computer up. " + WhenAsleepAtThatTime(MayRunLateDays),
        ];

        // The only class check left (#400): the classes the caller NAMED, each
        // said as published or not — the mac's plan_scheduled_deploy lines, so
        // the two outside assistants read the same thing.
        if (ClassesNamed.Count > 0)
        {
            lines.Add("");
            lines.Add(AssistWording.TheClassesThisDeployCarries(noun));
            foreach (var (title, published) in ClassesNamed)
            {
                lines.Add(published switch
                {
                    null => $"  {title} — no page in this section is called that.",
                    true => $"  {title} — published, so the deploy would carry it.",
                    false => $"  {title} — {AssistWording.HiddenSoTheDeployShipsWithoutIt}",
                });
            }
        }

        return string.Join("\n", lines);
    }
}
