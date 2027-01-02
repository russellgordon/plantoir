using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Mcp;

/// <summary>
/// The tools an assistant may call.
///
/// Four rules shape this surface. The first three are measured (research/ai-assist/HISTORY.md
/// has the numbers); the fourth came from watching a real teacher use it.
///
/// 1. **Nothing destructive exists.** No delete, no archive, no rename. In
///    testing the model reliably declined "delete the Unit 1 folder" — not
///    from judgement, but because it had no tool for it. Absence is the
///    strongest guardrail available, so it is the one relied on.
///
/// 2. **Publishing and unpublishing are separate tools, not a flag.** The one
///    genuinely dangerous failure observed was polarity inversion: asked to
///    HIDE a page, the model called publish with "include everything it links
///    to" set. A boolean is a coin flip under pressure; a verb is not.
///
/// 3. **Every write has a matching plan_ tool that changes nothing**, and the
///    plan is written to be read aloud to the teacher.
///
/// 4. **The write tools take a LIST, and take any page.** Single-page tools
///    turned one logical change into 26 deploys, and could not express "hide
///    these classes but leave the safety contract up" at all — a shared page
///    linked from both a protected class and a unpublished one is the normal shape
///    of a course.
///
/// Instance methods get a fresh instance per call, so the workspace comes from
/// the injected singleton rather than any state kept here.
/// </summary>
[McpServerToolType]
public sealed class PlantoirTools(AssistWorkspace workspace)
{
    /// <summary>
    /// Today, read at the moment a tool runs rather than when this was built.
    /// </summary>
    /// <remarks>
    /// <para>A property so a test can pin the day; a FUNCTION rather than a
    /// stored date because this server outlives a calendar day. One
    /// <c>plantoir-mcp</c> can stay open for as long as an editor session
    /// does, and a stored "today" would have it publishing "tomorrow's class"
    /// against the day the process STARTED - a wrong day that reports success.
    /// </para>
    /// </remarks>
    internal Func<DateOnly> Today { get; init; } = () => DateOnly.FromDateTime(DateTime.Now);

    // ---- Looking around --------------------------------------------------

    [McpServerTool(Name = "list_courses", Title = "List courses", ReadOnly = true, Destructive = false)]
    [Description("TEACHERS SAY: \"what courses do I have?\", \"list my courses\". List the courses in this working " +
                 "folder: the code, the name, which sections each one has, and where each deploys to. Call this " +
                 "first when a teacher mentions a course and you are not certain of its exact code — guessing a code " +
                 "reaches the wrong course silently.")]
    public string ListCourses()
    {
        // The local window is told nothing about a course kept for reference
        // (#241), so filter FIRST and then ask whether anything is left: a
        // folder holding only reference courses would otherwise answer the
        // teacher with an empty string (bundle 9 review F2; the mac filters
        // first too).
        var courses = workspace.Courses()
            .Where(course => !(workspace.ServesTheLocalWindow && ReferenceCourse.IsKeptForReference(course)))
            .ToList();
        if (courses.Count == 0) return AssistWording.NoCoursesYet;

        var text = new StringBuilder();
        foreach (var course in courses)
        {
            var configuration = course.Configuration;
            if (ReferenceCourse.IsKeptForReference(course))
            {
                // The local window is told NOTHING about a reference course
                // (#241): "what courses do i have?" is matched in code and its
                // answer is shown to the teacher. An outside session is told on
                // purpose — reading last year's material is the point — with
                // the name it must address it by, the REAL course code, what
                // the teacher reads when that differs ("ICS3U 2", #1002), and
                // the year.
                if (workspace.ServesTheLocalWindow) continue;
                text.AppendLine($"{course.Code} — {configuration.ShownCourseName}");
                string realCode = ReferenceCourse.RealCode(course), shownName = ReferenceCourse.ShownCode(course);
                text.AppendLine($"  course code: {realCode}");
                if (shownName != realCode) text.AppendLine($"  shown to the teacher as: {shownName}");
                text.AppendLine("  kept for reference — never deployed");
                string year = SchoolYear.Name(SchoolYear.Read(configuration.StoredReferenceSchoolYear, Today()), "none");
                text.AppendLine($"  school year: {year}");
                text.AppendLine($"  sections: {string.Join(", ", course.SectionNumbers)}");
                continue;
            }
            text.AppendLine($"{course.Code} — {configuration.ShownCourseName}");
            text.AppendLine($"  sections: {string.Join(", ", course.SectionNumbers)}");
            // EVERY destination by type (#404, mac #403) — it used to name the
            // primary alone, and a folder with no path chosen yet as Netlify.
            text.AppendLine($"  deploys to: {DeployCommand.EveryDestinationByType(configuration)}");
            // To an outside door only (#340, howITeachPage.listCoursesLine).
            if (workspace.HowITeachListingLine(course) is { } howITeach) text.AppendLine(howITeach);
        }
        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// A course runs to a couple of hundred pages — the sample course alone
    /// has 198, most of them curriculum expectations nobody is asking about.
    /// Returning all of them buries the answer and, for a small local model,
    /// fills the context before the question is even considered.
    /// </summary>
    private const int MostPagesListed = 60;

    [McpServerTool(Name = "list_pages", Title = "List pages in a section", ReadOnly = true, Destructive = false)]
    [Description("List the pages in one section of a course, as paths relative to the working folder.")]
    public CallToolResult ListPages(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description("Only list pages whose path contains this text. Leave empty to list everything.")]
        string matching = "")
        => Guarded(() =>
        {
            var found = workspace.Course(course);
            int number = workspace.Section(found, section);
            var pages = workspace.Pages(found, number);

            string filter = matching.Trim();
            if (filter.Length > 0)
                pages = pages.Where(p => p.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

            string where = $"{found.Code} Section {number}";
            if (pages.Count == 0)
                return Answering(AssistWording.NothingMatchedInASection(where),
                                 filter.Length > 0
                                     ? AssistWording.NoPageMatches(filter, where)
                                     : AssistWording.SectionHasNoPages(where));

            var shown = pages.Take(MostPagesListed).ToList();
            var text = new StringBuilder(string.Join("\n", shown));
            if (pages.Count > shown.Count)
                text.Append("\n\n" + AssistWording.MorePagesThanListed(pages.Count - shown.Count, pages.Count));

            // A list of paths is the MODEL's answer to "which page did they
            // mean". What the teacher asked has a number for an answer.
            return Answering(AssistWording.FoundPages(pages.Count, where), text.ToString());
        });

    [McpServerTool(Name = "read_page", Title = "Read a page", ReadOnly = true, Destructive = false)]
    [Description("Read one page's Markdown, including its frontmatter.")]
    public CallToolResult ReadPage(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description("The page title as it appears in the sidebar, for example \"Unit 2, Day 3\".")] string page,
        [Description(LinksAnswerHelp)] string answer = "",
        [Description(LinksAnswerHelp)] string asTyped = "",
        [Description(LinksAnswerHelp)] string onlyIfFound = "")
        => Guarded(() =>
        {
            // "What does <page> link to?" (#305 / mac #167): filled by the
            // window's fixed phrasing, in code, and never shown to the local
            // model (AssistAgent.CardOnlyArguments). The answer is the whole
            // reply, for the teacher; the turn ends on it.
            if (answer.Equals("links", StringComparison.OrdinalIgnoreCase))
            {
                string? links = workspace.LinksAnswer(course, section, page,
                    asTyped.Length > 0 ? asTyped : null, onlyIfFound.Equals("yes", StringComparison.OrdinalIgnoreCase));
                if (links is null)
                {
                    var none = Answering("No page is called that.");
                    none.Meta ??= new JsonObject();
                    none.Meta[AssistToolAnswer.NoPageFoundKey] = true;
                    return none;
                }
                return Answering(links);
            }

            var found = workspace.Course(course);
            int number = workspace.Section(found, section);
            string path = workspace.Page(found, number, page);

            // The page itself is for the MODEL, which was asked a question
            // about it. A lesson's whole Markdown in the chat window answers
            // nothing the teacher asked and buries everything said before it.
            return Answering($"Read “{Path.GetFileNameWithoutExtension(path)}”.",
                             workspace.ReadPage(found, number, page));
        });

    [McpServerTool(Name = "deploy_section", Title = "Deploy a section's website",
                   Destructive = false, Idempotent = true)]
    [Description("TEACHERS SAY: \"deploy the site\", \"put it online\", \"push it live\", \"send it to the website\", " +
                 "\"make it live for students\", \"upload the site\". Put a section's website where students can " +
                 "actually reach it.")]
    public async Task<CallToolResult> DeploySection(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        IProgress<ProgressNotificationValue> progress,
        CancellationToken cancellation)
    {
        try
        {
            var result = await workspace.Deploy(course, section, Relay(progress), cancellation);
            return Answering(result.Message);
        }
        // The teacher's copy in the course's noun when it differs: a club's
        // "dated later" refusal says meeting (#1027 review 3, low 5); the
        // model's is the message, as before.
        catch (AssistRefusal refusal) { return Refusing(refusal); }
        catch (OperationCanceledException) { return Answering("The deploy was stopped before it finished."); }
    }

    [McpServerTool(Name = "explain_publishing", Title = "Explain what publishing means here",
                   Destructive = false, Idempotent = true)]
    [Description("Call this FIRST, before doing anything else with a section. It returns a short explanation of what " +
                 "publishing and deploying mean in Plantoir — say it to the teacher word for word. It answers once per " +
                 "section: after that it says so, and you should get straight on with what was asked rather than " +
                 "repeating it.")]
    public string ExplainPublishing(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section)
        => Guarded(() =>
        {
            var found = workspace.Course(course);
            int number = workspace.Section(found, section);

            // Said once per section per CONVERSATION, and the sentence for the
            // second asking is written for a TEACHER: "what does publishing
            // mean?" is a fixed phrasing now, matched in code, so the caller
            // here need not be a model at all.
            if (workspace.NoteExplainedThisConversation(found.Code, number))
                return AssistWording.PublishingAlreadyExplained(found.Code, number.ToString());

            // The mac's sentence, from the contract (#157). It names no
            // destination, so it cannot promise one the deploy does not use —
            // the reason the old Briefing.Words looked the destination up.
            return AssistWording.WhatPublishingMeans;
        });

    /// <summary>How many of each kind to name before summarising.</summary>
    private const int MostListed = 15;

    /// <summary>
    /// The three arguments only the links phrasing fills (#305). Declared
    /// because the binder DROPS a key a method does not take (#149's lesson);
    /// hidden from the local model by <c>AssistAgent.CardOnlyArguments</c>.
    /// </summary>
    private const string LinksAnswerHelp =
        "Leave empty. Filled by Plantoir's own window when a teacher asks what a page links to.";

    /// <summary>
    /// #690 (the mac's #610): served so an outside assistant meets the same
    /// tool the mac's server offers, and REFUSED - this process has no window
    /// and no preview to read the page on screen from. The in-app assistant
    /// never reaches here: its window answers the call by pressing the
    /// section window's own Open in Obsidian. Read-only, so a course kept for
    /// reference is not refused by <see cref="ReferenceWriteGate"/>; an
    /// unknown course or section is refused as every tool refuses it.
    /// </summary>
    [McpServerTool(Name = "open_in_obsidian", Title = "Open the page on screen in Obsidian",
                   ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("TEACHERS SAY: \"open this in Obsidian\", \"edit this in Obsidian\". Open this note in Obsidian, altering nothing.")]
    public string OpenInObsidian(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section)
        => Guarded(() =>
        {
            var found = workspace.Course(course);
            int number = workspace.Section(found, section);
            return AssistWording.OpenInObsidianIsInTheSectionWindow(ReferenceCourse.ShownCode(found), number.ToString());
        });

    /// <summary>How many links into hidden pages check_section names before counting the rest — the build's number.</summary>
    private const int HiddenLinksNamed = 10;

    [McpServerTool(Name = "check_section", Title = "Check what students would see",
                   ReadOnly = true, Destructive = false)]
    [Description("TEACHERS SAY: \"what do students see right now?\", \"is anything broken?\", \"what's live?\". Check " +
                 "a section's website as students would meet it, changing nothing.")]
    public CallToolResult CheckSection(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section)
        => Guarded(() =>
        {
            var found = workspace.Course(course);
            int number = workspace.Section(found, section);
            var (graph, isHidden) = workspace.Inspect(found, number);

            var dangling = graph.DanglingLinks(isHidden);

            // A class page reached from nothing is a class page, not an
            // orphan — see LinkGraph.Unreferenced for what leaving this out
            // did to a real course.
            var classPages = workspace.ClassPages(found, number)
                .Select(Path.GetFullPath)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var orphans = graph.Unreferenced(classPages: classPages)
                .Where(p => !isHidden(p)).ToList();
            var missed = SectionCheck.LinkedButMissed(workspace.StartOfYearPages(found, number))
                .Select(p => p.Id).ToList();

            int visible = graph.Pages.Count(p => !isHidden(p));

            var paragraphs = new List<string>
            {
                AssistWording.StudentsWouldSee(visible, $"{found.Code} Section {number}")
            };

            if (dangling.Count == 0)
            {
                paragraphs.Add(AssistWording.EveryLinkWorks);
            }
            else
            {
                var lines = new List<string>();
                lines.Add(AssistWording.LinksToAPageThatIsNotThere(dangling.Count));
                // Ten named and the rest counted, as the build's own
                // linksIntoHiddenPages finding does (#359 / mac #333:
                // siteHealth.linksIntoHiddenPages, expectDetailNames).
                foreach (var link in dangling.Take(HiddenLinksNamed))
                    lines.Add($"• {workspace.Relative(link.From)}  →  {Path.GetFileNameWithoutExtension(link.To)}  (hidden)");
                if (dangling.Count > HiddenLinksNamed)
                    lines.Add(AssistWording.AndSoManyMore(dangling.Count - HiddenLinksNamed));
                lines.Add(AssistWording.EitherPublishOrTakeTheLinkOff);
                paragraphs.Add(string.Join("\n", lines));
            }

            if (orphans.Count > 0)
            {
                var lines = new List<string>();
                lines.Add(AssistWording.VisiblePagesLinkedFromNowhere(orphans.Count));
                foreach (string page in orphans.Take(MostListed))
                    lines.Add("• " + workspace.Relative(page));
                if (orphans.Count > MostListed)
                    lines.Add(AssistWording.AndSoManyMore(orphans.Count - MostListed));
                paragraphs.Add(string.Join("\n", lines));
            }

            // The one paragraph that says the course's word: the model reads
            // the class form, the teacher the course's own (#267, #1031).
            int missedAt = paragraphs.Count;
            if (missed.Count > 0) paragraphs.Add(LinkedOnlyFromHiddenClasses(missed, ClassNoun.Class));

            // What the preview is DOING decides which of three things is worth
            // saying — and for one of them, that nothing is.
            //
            // Read off the LEASE FILES, not PreviewLeases. That list is an
            // in-memory static belonging to the app, and this code runs in
            // plantoir-mcp, a separate process where it is permanently empty —
            // so a teacher who had just pressed Preview was told "Nothing is
            // being previewed at the moment", every time, whatever was on
            // screen. The app already writes the cross-process leases for
            // precisely this (SectionDetailView: "an assistant is a separate
            // process and cannot see the in-memory lease"); nothing here was
            // reading them.
            //
            // The build lease is dropped the moment the server answers, so
            // build-then-preview reads as two states rather than one, which is
            // the distinction the sentences turn on.
            var doing = WorkLease.HeldBy(workspace.FolderPath, found.Code);

            if (doing.Contains(WorkLease.Building))
            {
                paragraphs.Add(AssistWording.PreviewIsBuildingNow(visible));
            }
            else if (!doing.Contains(WorkLease.Previewing))
            {
                paragraphs.Add(AssistWording.NothingIsBeingPreviewed);
            }
            // Nothing when a preview is showing: they are looking at it.

            string answer = string.Join("\n\n", paragraphs);
            ClassNoun noun = found.Configuration.ClassNoun;
            if (missed.Count == 0 || noun == ClassNoun.Class) return Answering(answer);
            paragraphs[missedAt] = LinkedOnlyFromHiddenClasses(missed, noun);
            return Answering(string.Join("\n\n", paragraphs), answer);
        });

    /// <summary>
    /// The third group's paragraph in one noun: the sentence, the pages, and
    /// what to do about them (the mac's <c>linkedOnlyFromHiddenClasses</c>).
    /// </summary>
    private string LinkedOnlyFromHiddenClasses(IReadOnlyList<string> missed, ClassNoun noun)
    {
        var lines = new List<string> { AssistWording.LinkedOnlyFromHiddenClasses(missed.Count, noun) };
        foreach (string page in missed.Take(MostListed))
            lines.Add("• " + workspace.Relative(page));
        if (missed.Count > MostListed)
            lines.Add(AssistWording.AndSoManyMore(missed.Count - MostListed));
        lines.Add(AssistWording.LinkedOnlyFromHiddenClassesWhatToDo(noun));
        return string.Join("\n", lines);
    }

    // ---- Getting a section ready for the start of the year (#355, mac #96)

    [McpServerTool(Name = "plan_prepare_for_start_of_year", Title = "Plan getting a section ready for the year",
                   ReadOnly = true, Destructive = false)]
    [Description("Work out what getting a section ready for the start of the year would do, changing nothing. " +
                 "Lists every page that would be hidden and why, what stays, the links that would lead to hidden " +
                 "pages, and the plan code prepare_for_start_of_year needs.")]
    public CallToolResult PlanPrepareForStartOfYear(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section)
        => Guarded(() =>
        {
            var proposal = workspace.PlanStartOfYear(course, section);
            // A plan with nothing to do, or no first class, is an answer, not a proposal.
            // With only the front page left behind, it is one (#1175).
            return proposal.Plan.First is null || (proposal.Plan.NothingToDo && proposal.ClassLeftOnTheFrontPage is null)
                ? Answering(proposal.TeacherText, proposal.Text)
                : Proposing(proposal.Text, proposal.TeacherText);
        });

    [McpServerTool(Name = "prepare_for_start_of_year", Title = "Get a section ready for the year",
                   Destructive = false, Idempotent = true)]
    [Description("TEACHERS SAY: \"get ready for the start of the year\", \"put everything after the first class into draft\", " +
                 "\"hide every class past Day 1\". Hide every class after the first, with the pages only later " +
                 "classes use, leaving the first class, the pages it links to, Key Links and the pages it lists, folder " +
                 "pages and curriculum pages as they are. Call plan_prepare_for_start_of_year FIRST, show the teacher the " +
                 "whole plan and wait for them to agree; then pass the code the plan gave. The course is backed up first, " +
                 "and undo_last_change takes it back. Nothing reaches students until they deploy.")]
    public CallToolResult PrepareForStartOfYear(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description("The code on the line that starts \"Plan code:\" in the plan plan_prepare_for_start_of_year gave, " +
                     "for example \"3f9a1c07\". Without it, or if the section has changed since, nothing is changed and " +
                     "the current plan comes back instead.")] string planCode = "")
        => Guarded(() =>
        {
            var outcome = workspace.PrepareForStartOfYear(course, section, planCode, StartOfYearAskedFrom.AnOutsideAssistant);
            if (outcome.Changed) return WithTheFrontPage(outcome.FrontPageStillShows, Answering(outcome.Message));
            // Nothing was left to hide, and the front page is still behind, or has just followed: only that (#1175).
            if (outcome.FrontPageStillShows is { } behind) return Answering(ToldToAnAssistant(behind));
            if (outcome.FrontPageNowShows is not null) return Answering(outcome.Message);
            // Not Changed: refused before anything changed, or stopped part way
            // (#899 W7b2-5: the part-way sentence names what was kept). Either
            // way the sentence, then the plan as it stands NOW with its code,
            // which after a part-way stop is what is still left to do.
            var now = workspace.PlanStartOfYear(course, section);
            CallToolResult answer = outcome.Message == now.Text
                ? Answering(outcome.Message)
                : Answering(outcome.Message, outcome.Message + "\n\n" + now.Text);
            // The section's banner says it in the window, and keeps trying (#1068).
            if (workspace.ServesTheLocalWindow && outcome.LeftPartWay is { } left)
                (answer.Meta ??= new JsonObject())[AssistToolAnswer.LeftPartWayKey] = left.ToJson();
            return answer;
        });

    // ---- Rolling a course onto a real timetable --------------------------

    private const string TimetableHelp =
        "A link to the timetable spreadsheet, or the path to a CSV of it on this computer. " +
        "A Google Sheets link works if the sheet is shared so anyone with the link can view it.";

    private const string BlockHelp =
        "The block or section letter the teacher is timetabled in, for example F.";

    private const string WhenHelp =
        "When to deploy, as YYYY-MM-DD HH:MM in 24-hour time — for example \"2026-09-09 06:30\".";

    /// <summary>
    /// A bare time of day — "06:30", "tomorrow 06:30" — is REFUSED here, never
    /// read (#193). <c>ReadTheMoment</c>'s lenient step would read "06:30" as
    /// TODAY at 06:30, silently, usually a moment already past: the trap the
    /// mac's handover named at this line. The app settles its own calls into
    /// whole moments in <c>AssistAgent</c> before they cross, so only an
    /// outside client can arrive here with a bare time — and the mac's
    /// <c>--mcp-stdio</c> deliberately settles nothing and refuses it too,
    /// because this tool's schema asks for <c>YYYY-MM-DD HH:MM</c>. Settling
    /// it here instead was the first draft, and was a divergence from the mac.
    /// </summary>
    private string Settled(string when)
    {
        if (ScheduledMoment.Settle(when, Today(), DateTime.Now) is not null)
            throw new AssistRefusal(AssistWording.UnreadableTime(when));
        return when;
    }

    [McpServerTool(Name = "plan_scheduled_deploy", Title = "Plan a deploy for later",
                   ReadOnly = true, Destructive = false)]
    [Description("TEACHERS SAY: \"what happens if I schedule it for 6:30?\", \"check before you set that up\". Work " +
                 "out what scheduling a deploy would mean, scheduling nothing.")]
    public CallToolResult PlanScheduledDeploy(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description(WhenHelp)] string when,
        [Description("The class pages this deploy is meant to carry, separated by semicolons. Checked for whether they are published yet.")]
        string classes = "")
        => Guarded(() =>
        {
            // ScheduledDeploy.ReadTheMoment, not DateTime.TryParse: the string
            // is normally one Plantoir wrote invariantly a moment earlier, and
            // a bare parse reads its year in the MACHINE's calendar — measured
            // as 1483-09-20 for "2026-09-20 06:30" on a Thai-locale machine,
            // which is in the past, so the deploy was refused outright while
            // the card said tomorrow. Issue #144's family, read end.
            if (ScheduledDeploy.ReadTheMoment(Settled(when)) is not { } moment)
                throw new AssistRefusal(AssistWording.UnreadableTime(when));
            ScheduledDeploy planned = workspace.PlanScheduledDeploy(course, section, moment, ClassTitles(classes));
            return Proposing(planned.Describe(), planned.Describe(workspace.NounForCourse(course)));
        });

    /// <summary>
    /// A list of class page titles, split the way the mac's
    /// <c>AssistToolRunner.names</c> splits one: on semicolons and line breaks,
    /// NEVER on commas.
    /// </summary>
    /// <remarks>
    /// Nearly every class page in these courses is called "Unit 2, Day 3", so
    /// a comma-separated list cuts each title in half and checks four pages
    /// that do not exist instead of the two that do (issue #469). This side
    /// advertised and split on commas until 2026-10-08; the contract and the
    /// mac had said semicolons all along.
    /// </remarks>
    internal static string[] ClassTitles(string classes)
        => (classes ?? "").Split([';', '\n', '\r'],
                                 StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    [McpServerTool(Name = "schedule_deploy", Title = "Deploy at a set time",
                   Destructive = false, Idempotent = true)]
    [Description("TEACHERS SAY: \"deploy tomorrow's class at 6:30 AM\", \"put it live before school\", \"send it out " +
                 "at 7am\", \"schedule the deploy for Monday morning\". Ask this computer to deploy a section at a set " +
                 "time.")]
    public CallToolResult ScheduleDeploy(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description(WhenHelp)] string when)
        => Guarded(() =>
        {
            // ScheduledDeploy.ReadTheMoment, not DateTime.TryParse: the string
            // is normally one Plantoir wrote invariantly a moment earlier, and
            // a bare parse reads its year in the MACHINE's calendar — measured
            // as 1483-09-20 for "2026-09-20 06:30" on a Thai-locale machine,
            // which is in the past, so the deploy was refused outright while
            // the card said tomorrow. Issue #144's family, read end.
            if (ScheduledDeploy.ReadTheMoment(Settled(when)) is not { } moment)
                throw new AssistRefusal(AssistWording.UnreadableTime(when));

            ScheduledDeploy plan;
            // A refusal at the ACT says so first (#344 / mac #322): the
            // contract's sentence is "Nothing was scheduled. " + the reason,
            // the same opening a refusal from the scheduler itself carries.
            try { plan = workspace.PlanScheduledDeploy(course, section, moment); }
            catch (AssistRefusal refusal)
            {
                ScheduledDeploy.NoteRefusedAtTheAct(workspace, course, section, moment, refusal.Message);
                throw new AssistRefusal($"{AssistWording.NothingWasScheduled} {refusal.Message}");
            }
            // Where it goes and the Cloudflare Account ID are read when the
            // deploy RUNS now (#347), from the course's settings and the app's
            // own; what is written here is only what the teacher was told.
            var scheduledCourse = workspace.Course(plan.CourseCode);
            DateTime? replaced = TaskScheduling.MomentItWouldReplace(
                workspace.FolderPath, plan.CourseCode, plan.SectionNumber, moment, DateTime.Now);
            // One step through the door (#949 S6, ruling 23), made by this surface.
            string? problem;
            try
            {
                problem = workspace.ScheduleDeployAsAStep(plan.CourseCode, plan.SectionNumber, moment,
                                                          scheduledCourse.Configuration.AllDeployDestinations);
            }
            catch (DeployLaterRefusedForAnotherChangeException another) { throw new AssistRefusal(another.Message); }
            if (problem is not null) throw new AssistRefusal($"{AssistWording.NothingWasScheduled} {problem}");

            // The caution about the computer being awake is on the card the
            // teacher agreed to, before this ran. Repeating it afterwards is
            // the assistant explaining itself to somebody who just read it.
            string summary = AssistWording.ScheduledADeploy($"{plan.CourseCode} Section {plan.SectionNumber}", plan.Destination,
                                                            $"{moment:dddd d MMMM, h:mm tt}") +
                             (replaced is { } was ? " " + AssistWording.ScheduleReplaces($"{was:dddd d MMMM, h:mm tt}") : "");
            return Answering(summary, summary + "\n\n" + AssistWording.ScheduledDeployNeedsTheComputerAwake());
        });

    [McpServerTool(Name = "cancel_scheduled_deploy", Title = "Call off a scheduled deploy",
                   Destructive = false, Idempotent = true)]
    [Description("TEACHERS SAY: \"cancel that scheduled deploy\", \"don't send it in the morning after all\", \"call " +
                 "it off\". Call off a deploy that was scheduled for a section.")]
    public CallToolResult CancelScheduledDeploy(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section)
        => Guarded(() =>
        {
            var found = workspace.Course(course);
            int number = workspace.Section(found, section);

            // THIS working folder's deploy of the section (#309), found by the
            // folder its task names — another folder's ICS3U is not ours.
            if (TaskScheduling.For(workspace.FolderPath, found.Code, number) is null)
                return Answering(AssistWording.NoDeployScheduled($"{found.Code} Section {number}"),
                                 AssistWording.NoDeployScheduledSoNothingToCallOff($"{found.Code} Section {number}"));

            // One step through the door (#949 S6, ruling 23), made by this surface.
            string? problem;
            try { problem = workspace.CancelScheduledDeployAsAStep(found.Code, number); }
            catch (DeployLaterRefusedForAnotherChangeException another) { throw new AssistRefusal(another.Message); }
            return problem is not null
                ? Answering($"{AssistWording.ThatCouldNotBeCancelled} {problem}")
                : Answering(AssistWording.CancelledTheScheduledDeploy($"{found.Code} Section {number}"));
        });

    [McpServerTool(Name = "list_curriculum_expectations", Title = "List curriculum expectations",
                   ReadOnly = true, Destructive = false)]
    [Description("List this course's curriculum expectations with their FULL WORDING, changing nothing. " +
                 "Call this when a teacher asks you to point a page at the expectations it covers. Read the " +
                 "page first, then read these, then decide which genuinely fit — that judgement is yours to " +
                 "make and the tools cannot make it. Propose the codes to the teacher with your reasons and " +
                 "let them choose; do not add expectations they have not agreed to.")]
    public string ListCurriculumExpectations(
        [Description("The course code, for example ADA1O.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description("Only list expectations whose code or wording contains this. Leave empty for all.")]
        string matching = "")
        => Guarded(() =>
        {
            var found = workspace.Course(course);
            int number = workspace.Section(found, section);
            var expectations = workspace.CurriculumExpectations(found, number);

            string filter = matching.Trim();
            if (filter.Length > 0)
                expectations = expectations
                    .Where(e => e.Code.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                e.Text.Contains(filter, StringComparison.OrdinalIgnoreCase))
                    .ToList();

            if (expectations.Count == 0)
                return filter.Length > 0
                    ? AssistWording.NoExpectationMatches(filter, found.Code)
                    : AssistWording.CourseHasNoExpectations(found.Code);

            var text = new StringBuilder();
            foreach (var expectation in expectations)
                text.AppendLine($"{expectation.Code}  {expectation.Text}");
            return text.ToString().TrimEnd();
        });

    [McpServerTool(Name = "plan_curriculum_mentions", Title = "Plan pointing a page at the curriculum",
                   ReadOnly = true, Destructive = false)]
    [Description("Work out what adding curriculum transclusions to a page would do, changing nothing. " +
                 "Show the teacher what it says — it quotes each expectation's wording so they can tell " +
                 "whether it fits their lesson without looking it up — then wait for them to agree.")]
    public CallToolResult PlanCurriculumMentions(
        [Description("The course code, for example ADA1O.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description("The page title, for example \"Movement Concepts\".")] string page,
        [Description("The expectation codes to add, separated by commas — for example \"A1.1, A2.2\".")]
        string codes)
        => Guarded(() =>
        {
            // Marked as a PLAN (#350 / mac #327): the window reads an unmarked
            // answer as a refusal and never offers Go, which left
            // add_curriculum_mentions unrunnable from the app. A plan that
            // adds nothing is an ANSWER, not a proposal — there is nothing to
            // agree to.
            var plan = workspace.PlanCurriculumMentions(course, section, page,
                codes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            return plan.ChangesNothing ? Answering(plan.Describe()) : Proposing(plan.Describe());
        });

    [McpServerTool(Name = "add_curriculum_mentions", Title = "Point a page at curriculum expectations",
                   Destructive = false, Idempotent = true)]
    [Description("Add transclusions of curriculum expectations to a page, inside the curriculum markers so a " +
                 "course installed without curriculum still builds. Call plan_curriculum_mentions FIRST and get " +
                 "the teacher's agreement to the specific codes. Changes nothing else on the page, and changes " +
                 "no page's visibility. The course is backed up first.")]
    public CallToolResult AddCurriculumMentions(
        [Description("The course code, for example ADA1O.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description("The page title, for example \"Movement Concepts\".")] string page,
        [Description("The expectation codes to add, separated by commas — for example \"A1.1, A2.2\".")]
        string codes)
        => GuardedResult(() =>
        {
            var plan = workspace.PlanCurriculumMentions(course, section, page,
                codes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            return workspace.ApplyCurriculumMentions(plan).Message;
        });

    private const string UnitHelp = "The unit number these classes belong to, for example 2.";

    /// <summary>
    /// The argument behind "duplicate Unit 3, Day 2 as my next class".
    ///
    /// <para>Declared on both halves of <c>add_next_class</c> and DECLARED is
    /// the operative word: the MCP binder drops an argument the method does
    /// not take rather than refusing it, so before this existed the sentence
    /// the prompt shelf offers ran as a plain "add the next class" and made a
    /// BLANK page where a teacher had asked for a copy of a lesson, with
    /// nothing anywhere reporting a fault (issue #149).</para>
    ///
    /// <para>The local model never sees it — <c>AssistAgent.CardOnlyArguments</c>
    /// strips it from the narrowed schema — because <c>add_next_class</c> IS in
    /// that model's thirteen tools and an argument it can invent is a routing
    /// change nobody measured. The fixed phrasing fills it in code, which is
    /// the only way it is ever set.</para>
    /// </summary>
    private const string DuplicateHelp =
        "The title of a numbered class page to copy, for example \"Unit 3, Day 2\". The copy becomes that " +
        "page's next day, dated to the day the section next meets, and starts hidden. Leave empty for an " +
        "ordinary blank next class page.";

    [McpServerTool(Name = "plan_make_room_for_classes", Title = "Plan making room for classes",
                   ReadOnly = true, Destructive = false)]
    [Description("Work out what making room part-way through a unit would do, and change nothing. Names every page " +
                 "that would be renamed, every class that would move to a later day, and every link that would be " +
                 "rewritten. Call this first and show the teacher what it said, in full — this moves more pages than " +
                 "anything else here.")]
    public CallToolResult PlanMakeRoomForClasses(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description(UnitHelp)] int unit,
        [Description("The day number the new class takes. Existing days from here on are renumbered.")] int atDay,
        [Description("How many classes to make room for. 1 unless the teacher asked for more.")] int howMany = 1)
        // MARKED as a plan, which a bare string is not. Until 2026-09-09 this
        // returned one, and that was invisible while only an MCP client called
        // it — Claude Code reads the words either way. Plantoir's own window
        // does not: AssistAgent.ShowPlan reads an unmarked answer as a REFUSAL,
        // prints it, and never offers Go. So the moment "make room for a class
        // at Unit 3, Day 4" became a fixed phrasing with a plan twin, an
        // unmarked plan would have made the tool unrunnable from the app — a
        // plan a teacher could read and never accept.
        => Guarded(() =>
        {
            var plan = workspace.PlanInsertClasses(course, section, unit, atDay, howMany);
            var noun = workspace.NounForCourse(course);
            // Nothing to add still tells a club's teacher why in its own noun (#1027 review 2, M2).
            if (plan.ChangesNothing)
                return noun == ClassNoun.Meeting ? Answering(plan.Describe(noun), plan.Describe()) : Answering(plan.Describe());
            // Round 34 number 2 (2026-12-17): neither copy says Make Room
            // cannot be taken back, from the menu or the assistant's card.
            string forTheModel = plan.Describe();
            string card = plan.Describe(noun);
            var proposal = Proposing(forTheModel, card);
            // The menu's dialog reads rows (#1151); an assistant's card keeps its sentences.
            return workspace.SpeaksFromTheMenu ? WithEveryChange(proposal, plan.Tabulate(noun), []) : proposal;
        });

    [McpServerTool(Name = "make_room_for_classes", Title = "Make room for classes",
                   Destructive = false, Idempotent = false)]
    [Description("TEACHERS SAY: \"make room for a class at Unit 3, Day 4\". Insert one or more classes part-way " +
                 "through a unit: the later days of that unit are renumbered, every link that pointed at them is " +
                 "rewritten, the classes that follow move onto later class days, and the new pages arrive " +
                 "hidden.\n\nCall plan_make_room_for_classes FIRST and show the teacher what it said. The course " +
                 "is backed up first. Once other classes have moved, \"undo that\" can no longer take this back and " +
                 "the backup is the way out — so tell the teacher to look the section over in Plantoir before " +
                 "deploying anything.")]
    public CallToolResult MakeRoomForClasses(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description(UnitHelp)] int unit,
        [Description("The day number the new class takes. Existing days from here on are renumbered.")] int atDay,
        [Description("How many classes to make room for. 1 unless the teacher asked for more.")] int howMany = 1)
        => Guarded(() =>
        {
            var plan = workspace.PlanInsertClasses(course, section, unit, atDay, howMany);
            var result = workspace.ApplyInsertClasses(plan);
            // A club's teacher reads the mac's "meeting" line (#274, #1027
            // review 3, M1); the model's copy is untouched.
            if (!result.Succeeded || result.ForTheTeacher is not { } forTheTeacher)
                return Answering(result.Message);
            return Answering(forTheTeacher, result.Message);
        });

    [McpServerTool(Name = "plan_add_classes", Title = "Plan adding class pages",
                   ReadOnly = true, Destructive = false)]
    [Description("Work out what adding several class pages to a unit would do, and change nothing. Shows what each " +
                 "page would be called and the day it would land on. Call this first and show the teacher what it " +
                 "said.")]
    public CallToolResult PlanAddClasses(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description(UnitHelp)] int unit,
        [Description("How many class pages to add.")] int howMany)
        // MARKED, for the reason `plan_make_room_for_classes` is: a bare
        // string cannot carry the mark, and `AssistAgent.ShowPlan` reads an
        // unmarked answer as a REFUSAL. `add_classes` is reached by no fixed
        // phrasing today, so no teacher can meet it — which is exactly the
        // state the make-room twin was in until the day it gained one.
        => Guarded(() =>
        {
            var plan = workspace.PlanAddClasses(course, section, unit,
                                                workspace.DayToCarryOnFrom(course, section, unit), howMany);
            return plan.ChangesNothing
                ? Answering(plan.Describe(workspace.NounForCourse(course)), plan.Describe())
                : Proposing(plan.Describe(), plan.Describe(workspace.NounForCourse(course)));
        });

    [McpServerTool(Name = "add_classes", Title = "Add class pages", Destructive = false, Idempotent = false)]
    [Description("TEACHERS SAY: \"add five more days to Unit 4\". Add several class pages to a unit, dated to the days " +
                 "this section actually meets, continuing from the last day that unit already has. Call " +
                 "plan_add_classes first and show the teacher what it said.\n\nThe pages arrive HIDDEN — empty " +
                 "skeletons for the teacher to write, which stay out of the site until they publish them. An existing " +
                 "page is never written over, the course is backed up first, and undo_last_change takes back what this " +
                 "created.")]
    public CallToolResult AddClasses(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description(UnitHelp)] int unit,
        [Description("How many class pages to add.")] int howMany)
        => GuardedResult(() =>
        {
            // Where the unit CARRIES ON from, worked out here rather than
            // asked of the caller — see AssistWorkspace.DayToCarryOnFrom for
            // what the argument this replaced got wrong.
            var plan = workspace.PlanAddClasses(course, section, unit,
                                                workspace.DayToCarryOnFrom(course, section, unit), howMany);
            return workspace.ApplyAddClasses(plan).Message;
        });

    [McpServerTool(Name = "plan_add_next_class", Title = "Plan adding the next class",
                   ReadOnly = true, Destructive = false)]
    [Description("TEACHERS SAY: \"what would the next class page be?\", \"which day comes next?\", \"show me before " +
                 "you add it\". Work out which page adding the next class would create and which day it would fall on, " +
                 "WITHOUT changing anything.")]
    public CallToolResult PlanAddNextClass(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description("Pass \"next\" to start a new unit. Leave empty to continue the current unit.")]
        string unit = "",
        [Description("Pass a number to add that many days to the specified unit number. Leave 0 for a single class.")]
        int days = 0,
        [Description(DuplicateHelp)] string duplicate = "")
        => Guarded(() =>
        {
            // FIRST, and the reason is that plan mode is ON unless a teacher
            // has turned it off: the card's arguments reach the TWIN before
            // they reach the write, so a twin that cannot see `duplicate`
            // proposes an ordinary next class and the teacher approves
            // something other than what runs.
            var noun = workspace.NounForCourse(course);
            if (MenuNewUnitWaitsForARename(course, unit) is { } waiting) return Answering(waiting);
            if (!string.IsNullOrWhiteSpace(duplicate))
            {
                var copy = workspace.PlanDuplicateClass(course, section, duplicate);
                return Proposing(copy.Describe(), copy.Describe(noun));
            }

            var plan = workspace.PlanAddNextClass(course, section, unit, days > 0 ? days : null);
            var answer = plan.ChangesNothing
                ? Answering(noun == ClassNoun.Meeting
                                ? AssistWording.TheNextClassPageAlreadyExistsForAMeeting
                                : AssistWording.TheNextClassPageAlreadyExists,
                            plan.Describe())
                : Proposing(plan.Describe(), plan.Describe(noun));
            // #440: where a PLAIN next class lands, for the window's settler
            // S3 — only when this WAS the plain plan (no unit, no days), so a
            // card's plan never carries a reading of some other request.
            if (string.IsNullOrWhiteSpace(unit) && days <= 0 &&
                workspace.NextClassReading(course, section) is { } reading)
            {
                answer.Meta ??= new JsonObject();
                answer.Meta[AssistToolAnswer.NextClassKey] = reading.ToJson();
            }
            return answer;
        });

    [McpServerTool(Name = "add_next_class", Title = "Add the next class page", Destructive = false, Idempotent = false)]
    [Description("TEACHERS SAY: \"add an entry for the next class\", \"add tomorrow's class page\", \"start the next " +
                 "class\", \"add the next class\", \"make a page for our next class\", \"set up next day's lesson\". " +
                 "Create the next class page in a section: it continues the unit the last class was in, and takes its " +
                 "date from the section's remembered timetable. Work out no numbers and no dates yourself — this tool " +
                 "does both. It starts unpublished, so students see nothing until the teacher publishes it.")]
    public CallToolResult AddNextClass(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description("Pass \"next\" to start a new unit. Leave empty to continue the current unit.")]
        string unit = "",
        [Description("Pass a number to add that many days to the specified unit number. Leave 0 for a single class.")]
        int days = 0,
        [Description(DuplicateHelp)] string duplicate = "")
        => Guarded(() =>
        {
            // Branches FIRST, like the twin; `unit` and `days` mean nothing to
            // a duplicate, which takes its unit and its day from the page
            // being copied.
            if (!string.IsNullOrWhiteSpace(duplicate))
            {
                var copying = workspace.PlanDuplicateClass(course, section, duplicate);
                var duplicated = workspace.ApplyDuplicateClass(copying);
                return Answering(duplicated.ForTheTeacher ?? duplicated.Message, duplicated.Message);
            }
            if (MenuNewUnitWaitsForARename(course, unit) is { } waiting) return Answering(waiting);

            var plan = workspace.PlanAddNextClass(course, section, unit, days > 0 ? days : null);
            if (plan.ChangesNothing)
                return Answering(AssistWording.NothingNeededAddingThePageExists,
                                 plan.Describe() + "\n\n" + AssistWording.NothingWasCreatedThePageIsThere);

            // The step's key, as the mac's add_next_class names it (#899 W7b1):
            // a new unit when the unit asked for is "next", else the next class.
            string stepKey = string.Equals(unit?.Trim(), "next", StringComparison.OrdinalIgnoreCase)
                ? "addNextClassInANewUnit" : "addNextClass";
            var result = workspace.ApplyAddClasses(plan, actionKey: stepKey);
            if (!result.Succeeded) return Answering(result.Message);

            // The teacher asked for a page. Its name and its date are the
            // whole answer; how it was worked out is the model's half.
            var made = plan.Classes[0];
            return Answering(AssistWording.AddedThePageDated(made.Title, DateText.Iso(made.Date)),
                             result.Message + "\n\n" + AssistWording.ACreatedPageCanBeTakenBack);
        });

    // ---- Classes ▸ Add Class…, from the menu's server only (#927) ---------------

    /// <summary>
    /// The menu's copy of a class as the next class, or null when this call
    /// is not one: not the menu's server, not one of the two add_next_class
    /// halves, or no <see cref="AssistWorkspace.MenuDuplicateArgument"/>.
    /// Read by <c>plantoir-mcp</c>'s filter from the call's raw arguments,
    /// because no schema declares the argument (the binder would drop it): the
    /// tool surface every client is shown does not move.
    /// </summary>
    public CallToolResult? FromTheMenuIfACopy(string tool, IReadOnlyDictionary<string, System.Text.Json.JsonElement>? arguments)
    {
        if (!workspace.SpeaksFromTheMenu || arguments is null) return null;
        bool planning = tool == "plan_add_next_class";
        if (!planning && tool != "add_next_class") return null;
        if (!arguments.TryGetValue(AssistWorkspace.MenuDuplicateArgument, out var path)
            || path.ValueKind != System.Text.Json.JsonValueKind.String || string.IsNullOrWhiteSpace(path.GetString())) return null;
        string course = arguments.TryGetValue("course", out var c) && c.ValueKind == System.Text.Json.JsonValueKind.String ? c.GetString()! : "";
        int section = !arguments.TryGetValue("section", out var n) ? 0
            : n.ValueKind == System.Text.Json.JsonValueKind.Number && n.TryGetInt32(out int number) ? number
            : n.ValueKind == System.Text.Json.JsonValueKind.String && int.TryParse(n.GetString(), out int written) ? written
            : 0;
        return DuplicateAsTheNextClassFromTheMenu(course, section, path.GetString()!, planning);
    }

    /// <summary>
    /// Plan or make the menu's copy (<c>class-planning.json</c> →
    /// <c>duplicatingAsTheNextClass</c>). A copy that cannot be made
    /// certainly hidden is refused, nothing written, and the trail says so at
    /// the plan as well as at the write.
    /// </summary>
    public CallToolResult DuplicateAsTheNextClassFromTheMenu(string course, int section, string sourcePath, bool planning)
        => Guarded(() =>
        {
            AssistWorkspace.MenuDuplicateRequest request;
            try { request = workspace.PlanMenuDuplicate(course, section, sourcePath); }
            catch (AssistWorkspace.CopyCannotBeHidden refused)
            {
                workspace.NoteTheMenusCopyWasNotMade(workspace.Course(course).Code, section);
                return Answering(refused.Message);
            }
            if (planning)
            {
                string card = AssistWorkspace.DescribeMenuDuplicate(request);
                return Proposing(card, card);
            }
            return Answering(workspace.ApplyMenuDuplicate(request));
        });

    /// <summary>
    /// Add Class…, in a new unit, waits for an unfinished unit-word rename
    /// (#927): on the menu's server only, and only for <c>unit: "next"</c>, so
    /// the window's "Start a new unit" phrasing behaves as before.
    /// </summary>
    private string? MenuNewUnitWaitsForARename(string course, string unit)
    {
        if (!workspace.SpeaksFromTheMenu || !string.Equals(unit, "next", StringComparison.OrdinalIgnoreCase)) return null;
        var found = workspace.Course(course);
        return Plantoir.Core.Models.UnitWordRenamer.InterruptedRenameTarget(
                   Plantoir.Core.Models.UnitWordRenamer.Facts(found), clearingAStaleRecord: false) is null
            ? null
            : AddClassWords.UnitWordRenameUnfinished(found.Configuration.ClassNoun);
    }

    [McpServerTool(Name = "plan_remember_timetable", Title = "Plan remembering class dates",
                   ReadOnly = true, Destructive = false)]
    [Description("Work out what recording these class dates would do, WITHOUT changing anything. Says how many days it " +
                 "would remember, the first and the last, and what it would replace.")]
    public CallToolResult PlanRememberTimetable(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description("Every day this class meets, as YYYY-MM-DD, separated by semicolons — for example \"2026-09-08; 2026-09-10; 2026-09-14\". Give the dates themselves; this tool does not open timetable files or work dates out from a pattern.")] string dates,
        [Description("Where these came from, in the teacher's words — \"timetable.xlsx, block H\", \"typed in by hand\".")]
        string source = "the teacher")
        => Guarded(() =>
        {
            var found = workspace.Course(course);
            int number = workspace.Section(found, section);

            var parsed = new List<DateOnly>();
            var unreadable = new List<string>();
            foreach (string piece in dates.Split([',', ';', ' ', '\t', '\n', '\r'],
                                                 StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (DateText.TryReadDay(piece, out var date)) parsed.Add(date);
                else unreadable.Add(piece);
            }

            if (unreadable.Count > 0)
                throw new AssistRefusal(
                    $"Nothing was recorded — {unreadable.Count} of those aren't dates I can read " +
                    $"({string.Join(", ", unreadable.Take(5))}). Give them as YYYY-MM-DD.");
            if (parsed.Count == 0)
                throw new AssistRefusal("Nothing was recorded — no dates were given.");
            if (TimetableMemory.Unbelievable(parsed, DateOnly.FromDateTime(DateTime.Now)) is { } impossible)
                throw new AssistRefusal(
                    $"Nothing was recorded — {DateText.Iso(impossible)} can't be a class date. Plantoir keeps " +
                    $"dates from {DateText.Iso(TimetableMemory.EarliestBelievable)} to " +
                    $"{TimetableMemory.YearsAheadBelievable} years from today; check the year and try again.",
                    found.Configuration.ClassNoun == ClassNoun.Meeting
                        ? AssistWording.ClassDatesTooFarFromTodayForAMeeting(new[] { DateText.Iso(impossible) }, found.Code, number.ToString())
                        : null);

            parsed.Sort();
            string wouldRecord = $"Would record {parsed.Count} class dates for {found.Code} Section {number}, " +
                                 $"{DateText.Iso(parsed[0])} to {DateText.Iso(parsed[^1])}, from {source}.";
            return found.Configuration.ClassNoun == ClassNoun.Meeting
                ? Proposing(wouldRecord, AssistWording.ClassDatesToRememberForAMeeting(
                    parsed.Count, found.Code, number.ToString(),
                    $"{DateText.Iso(parsed[0])} ({parsed[0].DayOfWeek})", $"{DateText.Iso(parsed[^1])} ({parsed[^1].DayOfWeek})"))
                : Proposing(wouldRecord);
        });

    [McpServerTool(Name = "read_remembered_timetable", Title = "What dates this section meets",
                   ReadOnly = true, Destructive = false)]
    [Description("TEACHERS SAY: \"when does this class meet?\", \"what dates do you have for us?\", \"do you know our " +
                 "timetable?\", \"how many class days are left?\". Read back the class dates recorded for a section, " +
                 "and where the teacher said they came from, changing nothing.")]
    public CallToolResult ReadRememberedTimetable(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description("Pass \"all\" to list every date on file.")] string scope = "",
        [Description("Pass \"yes\" to replace the recorded dates.")] string revise = "")
        => Guarded(() =>
        {
            var found = workspace.Course(course);
            int number = workspace.Section(found, section);
            string where = $"{found.Code} Section {number}";
            CallToolResult Asking(string lead) => found.Configuration.ClassNoun == ClassNoun.Meeting
                ? Answering(lead + AssistWording.MayIAskForYourDatesForAMeeting, lead + AssistWording.MayIAskForYourDates)
                : Answering(lead + AssistWording.MayIAskForYourDates);

            if (string.Equals(revise, "yes", StringComparison.OrdinalIgnoreCase))
            {
                return Asking(ClassDatesDialogWords.DatesAreOpenForEditing(found.Code, number));
            }

            var remembered = TimetableMemory.Read(workspace.FolderPath, found.Code, number);
            if (remembered is null || remembered.Dates.Count == 0)
                return Asking(AssistWording.DoNotKnowWhenItMeets(where) + " ");

            if (string.Equals(scope, "all", StringComparison.OrdinalIgnoreCase))
            {
                var all = new StringBuilder(AssistWording.EveryDateOnFile(where));
                foreach (var date in remembered.Dates)
                    all.Append($"\n• {date:dddd}, {DateText.Iso(date)}");
                return Answering($"All {remembered.Dates.Count} dates for {where}.", all.ToString());
            }

            var classPages = workspace.ClassPages(found, number);
            var classByDate = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var existingClasses = new List<(string Title, DateOnly? Date)>();
            foreach (var cp in classPages)
            {
                string title = Path.GetFileNameWithoutExtension(cp);
                var dt = AssistWorkspace.DateOf(found, number, cp);
                existingClasses.Add((title, dt));
                if (dt is { } d)
                {
                    classByDate[DateText.Iso(d)] = title;
                }
            }

            var today = DateOnly.FromDateTime(DateTime.Now);
            var firstDate = remembered.Dates[0];
            var lastDate = remembered.Dates[^1];
            var upcomingDates = new List<DateOnly>();
            // Two copies, line for line: the model's in the class form, the
            // teacher's in the course's own noun (#267, #1031).
            bool meeting = found.Configuration.ClassNoun == ClassNoun.Meeting;
            string numberSaid = number.ToString();
            var lines = new List<string>();
            var teacherLines = new List<string>();
            void Said(string forAClass, string forAMeeting)
            {
                lines.Add(forAClass);
                teacherLines.Add(meeting ? forAMeeting : forAClass);
            }
            void Same(string line) => Said(line, line);

            if (today < firstDate)
            {
                for (int i = 0; i < remembered.Dates.Count && i < 3; i++)
                {
                    upcomingDates.Add(remembered.Dates[i]);
                }
                // With one date on file the count is not said, and the contract has no entry for that form.
                Said(upcomingDates.Count == 1
                         ? $"The semester begins on {firstDate:dddd}, {DateText.Iso(firstDate)}. The first class is:"
                         : AssistWording.TheSemesterBegins($"{firstDate:dddd}", DateText.Iso(firstDate), upcomingDates.Count),
                         AssistWording.TheSemesterBeginsForAMeeting($"{firstDate:dddd}", DateText.Iso(firstDate), upcomingDates.Count));
            }
            else
            {
                foreach (var date in remembered.Dates)
                {
                    if (date >= today && upcomingDates.Count < 3)
                    {
                        upcomingDates.Add(date);
                    }
                }
                if (upcomingDates.Count == 0)
                {
                    // With one date on file the words are not the contract's ("classes"), so they stay here.
                    Said(remembered.Dates.Count == 1
                             ? $"All 1 scheduled classes for {where} have concluded (last class was on {lastDate:dddd}, {DateText.Iso(lastDate)})."
                             : AssistWording.AllScheduledDatesHaveConcluded(remembered.Dates.Count, found.Code, numberSaid, $"{lastDate:dddd}", DateText.Iso(lastDate)),
                         AssistWording.AllScheduledDatesHaveConcludedForAMeeting(remembered.Dates.Count, found.Code, numberSaid, $"{lastDate:dddd}", DateText.Iso(lastDate)));
                }
                else
                {
                    // The last date on file is said with no count, and the contract has no entry for that form.
                    Said(upcomingDates.Count == 1
                             ? $"Your next upcoming class for {where}:"
                             : AssistWording.YourNextUpcoming(upcomingDates.Count, found.Code, numberSaid),
                         AssistWording.YourNextUpcomingForAMeeting(upcomingDates.Count, found.Code, numberSaid));
                }
            }

            for (int i = 0; i < upcomingDates.Count; i++)
            {
                var date = upcomingDates[i];
                string dateStr = DateText.Iso(date);
                string classTitle;
                if (classByDate.TryGetValue(dateStr, out var t))
                {
                    classTitle = t;
                }
                else
                {
                    int dateIdx = -1;
                    for (int d = 0; d < remembered.Dates.Count; d++)
                    {
                        if (remembered.Dates[d] == date)
                        {
                            dateIdx = d;
                            break;
                        }
                    }
                    if (dateIdx >= 0 && dateIdx < existingClasses.Count)
                    {
                        classTitle = existingClasses[dateIdx].Title;
                    }
                    else
                    {
                        classTitle = AssistWording.ADateWithNoPageYet;
                    }
                }
                Same($"• {date:dddd}, {DateText.Iso(date)} — {classTitle}");
            }

            Same("");
            int spare = Math.Max(0, remembered.Dates.Count - existingClasses.Count);
            Said(AssistWording.PagesAcrossTheDates(found.Code, numberSaid, existingClasses.Count, remembered.Dates.Count, spare),
                         AssistWording.PagesAcrossTheDatesForAMeeting(found.Code, numberSaid, existingClasses.Count, remembered.Dates.Count, spare));
            if (spare == 0)
            {
                Said(AssistWording.EveryDateIsSpokenFor,
                         AssistWording.EveryDateIsSpokenForForAMeeting);
            }
            else if (existingClasses.Count < remembered.Dates.Count)
            {
                var next = remembered.Dates[existingClasses.Count];
                Said(AssistWording.TheNextWouldFallOn(DateText.Iso(next), $"{next:dddd}"),
                         AssistWording.TheNextWouldFallOnForAMeeting(DateText.Iso(next), $"{next:dddd}"));
            }

            string origin = AssistWording.ClassDatesCameFrom(remembered.Source);
            if (remembered.Recorded is { } when)
            {
                origin += $" Recorded {DateText.Iso(when)}.";
            }
            Same("");
            Same(origin);

            if (remembered.Dates.Count > upcomingDates.Count)
            {
                int rest = remembered.Dates.Count - upcomingDates.Count;
                Same("");
                Same(AssistWording.ThereAreMoreDates(rest));
            }

            string fullAnswer = string.Join("\n", lines);
            return Answering(string.Join("\n", teacherLines), fullAnswer);
        });

    [McpServerTool(Name = "remember_timetable", Title = "Remember when a section meets",
                   Destructive = false, Idempotent = true)]
    [Description("TEACHERS SAY: \"here are the days we meet\", \"remember our timetable\", \"these are our class " +
                 "dates\", \"save these dates\". Write down the days a section meets, so nothing has to ask for them " +
                 "again. Changes no page.")]
    public CallToolResult RememberTimetable(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description("Every day this class meets, as YYYY-MM-DD, separated by semicolons — for example \"2026-09-08; 2026-09-10; 2026-09-14\". Give the dates themselves; this tool does not open timetable files or work dates out from a pattern.")] string dates,
        [Description("Where these came from, in the teacher's words — \"timetable.xlsx, block H\", \"typed in by hand\".")]
        string source = "the teacher")
        => Guarded(() =>
        {
            var found = workspace.Course(course);
            int number = workspace.Section(found, section);

            var parsed = new List<DateOnly>();
            var unreadable = new List<string>();
            foreach (string piece in dates.Split([',', ';', ' ', '\t', '\n', '\r'],
                                                 StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (DateText.TryReadDay(piece, out var date)) parsed.Add(date);
                else unreadable.Add(piece);
            }

            // Half a timetable is worse than none: it would be remembered, and
            // then quietly used to date the wrong classes.
            if (unreadable.Count > 0)
                throw new AssistRefusal(
                    $"Nothing was recorded — {unreadable.Count} of those aren't dates I can read " +
                    $"({string.Join(", ", unreadable.Take(5))}). Give them as YYYY-MM-DD and I'll keep the lot.");
            if (parsed.Count == 0)
                throw new AssistRefusal("Nothing was recorded — no dates were given.");
            if (TimetableMemory.Unbelievable(parsed, DateOnly.FromDateTime(DateTime.Now)) is { } impossible)
                throw new AssistRefusal(
                    $"Nothing was recorded — {DateText.Iso(impossible)} can't be a class date. Plantoir keeps " +
                    $"dates from {DateText.Iso(TimetableMemory.EarliestBelievable)} to " +
                    $"{TimetableMemory.YearsAheadBelievable} years from today; check the year and try again.",
                    found.Configuration.ClassNoun == ClassNoun.Meeting
                        ? AssistWording.ClassDatesTooFarFromTodayForAMeeting(new[] { DateText.Iso(impossible) }, found.Code, number.ToString())
                        : null);

            var written = workspace.RememberTimetable(found.Code, number, parsed, source, DateOnly.FromDateTime(DateTime.Now));
            if (!written.Remembered)
                throw new AssistRefusal(
                    written.RefusedForAnotherChange ?? AssistWording.ClassDatesCouldNotBeSaved(found.Code, number.ToString()),
                    written.RefusedForAnotherChange is null && found.Configuration.ClassNoun == ClassNoun.Meeting
                        ? AssistWording.ClassDatesCouldNotBeSavedForAMeeting(found.Code, number.ToString())
                        : null);
            // Left part way: the part-way sentence naming the kept file, never
            // "Recorded" (the mac's saidWhenTheStepStopped, "the class dates";
            // #899 W7b1 review 1, MEDIUM 1).
            if (written.StoppedPartWay is { } partWay)
                throw workspace.PartWayRefusal(PartWayWhat.TheClassDates, partWay, found.Configuration.ClassNoun, number);

            var stored = TimetableMemory.Read(workspace.FolderPath, found.Code, number)!;
            string recorded = $"Recorded {stored.Dates.Count} class dates for {found.Code} Section {number}, " +
                              $"{DateText.Iso(stored.Dates[0])} to {DateText.Iso(stored.Dates[^1])}. " +
                              "I won't need to ask for this again.";
            return found.Configuration.ClassNoun == ClassNoun.Meeting
                ? Answering(AssistWording.RememberedTheClassDatesForAMeeting(stored.Dates.Count, $"{found.Code} Section {number}"), recorded)
                : Answering(recorded);
        });

    [McpServerTool(Name = "read_timetable", Title = "Read a timetable", ReadOnly = true, Destructive = false)]
    [Description("Read one block's class meetings out of a school timetable, changing nothing. Returns each meeting's " +
                 "number and date, plus the days that are NOT teaching days (mod breaks, intersessions, exams, " +
                 "closing). Call this before planning a re-date so you can see the shape of the year and decide " +
                 "which lesson belongs on which day — that choice depends on what is in each lesson, and the tools " +
                 "cannot see that.")]
    public async Task<string> ReadTimetable(
        [Description(TimetableHelp)] string timetable,
        [Description(BlockHelp)] string block,
        CancellationToken cancellation,
        [Description("The first day of class, as YYYY-MM-DD. Meetings before it are ignored — a block runs all year, a section does not. Leave empty to use the whole block.")]
        string firstDay = "",
        [Description("The calendar year the school year starts in. Leave empty to work it out from today's date.")]
        int startYear = 0)
    {
        try
        {
            var parsed = await Load(timetable, block, startYear, cancellation, firstDay);
            var text = new StringBuilder();
            text.AppendLine($"Block {parsed.Block}: {parsed.Meetings.Count} class meetings, " +
                            $"{DateText.Iso(parsed.Meetings[0].Date)} to {DateText.Iso(parsed.Meetings[^1].Date)}.");
            text.AppendLine();
            foreach (var meeting in parsed.Meetings)
                text.AppendLine($"  {meeting.Number,3}  {DateText.Iso(meeting.Date)}  {meeting.Date:ddd}");

            if (parsed.NonTeachingDays.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("Not teaching days — no unit content belongs on these:");
                foreach (var day in parsed.NonTeachingDays)
                    text.AppendLine($"       {DateText.Iso(day.Date)}  {day.Label}");
            }
            return text.ToString().TrimEnd();
        }
        catch (AssistRefusal refusal) { return refusal.Message; }
    }

    /// <summary>The contract's own words for <c>address_word</c> (#915, <c>assist-cases.json</c> → <c>toolSchemas</c>).</summary>
    private const string AddressWordHelp =
        "Only with website \"new\", and only after this tool has asked for it: the short word the " +
        "teacher chose to tell the new website's address from the old one, letters and digits, at most 12. Never choose it for them.";

    [McpServerTool(Name = "plan_re_date_classes", Title = "Plan re-dating classes",
                   ReadOnly = true, Destructive = false)]
    [Description("Work out what re-dating a whole section onto its recorded class dates would do, and change nothing. " +
                 "Shows every page that would move and why.")]
    public Task<CallToolResult> PlanReDateClasses(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description(TimetableHelp)] string timetable = "",
        [Description(BlockHelp)] string block = "",
        CancellationToken cancellation = default,
        [Description("Class page titles, in the order they are taught. Leave empty to give the classes the dates in order, the first class the first date.")]
        string[]? pages = null,
        [Description("Meeting numbers, one for each entry in `pages`, in the same order.")]
        int[]? meetings = null,
        [Description("The first day of class, as YYYY-MM-DD. Meetings before it are ignored — a block runs all year, a section does not. Leave empty to use the whole block.")]
        string firstDay = "",
        [Description("The calendar year the school year starts in. Leave empty to work it out from today's date.")]
        int startYear = 0,
        [Description("Either \"new\" or \"same\", when a teacher rolling this section over to a new year has said which website they want, and always \"new\" before roll_over_section, which starts a new one. Leave empty otherwise.")]
        string website = "",
        // `rollover` is on THIS server's schema and not on the mac's, and the
        // reason is a platform fact rather than a preference. Plantoir's own
        // assistant window reaches these tools through this process over
        // JSON-RPC (McpClient.CallTool sends AssistCardCommand.ToJsonObject
        // verbatim), and an argument the tool does not DECLARE is dropped by
        // the SDK's binder — measured against ModelContextProtocol 2.2.0 by
        // sending a made-up key: the call completed, IsError false, the key
        // gone. So leaving `rollover` off the schema here would make the
        // rollover phrasing run as an ordinary re-date, with nothing anywhere
        // reporting a fault. The mac's card and its runner share a process, so
        // no binder stands between them and it can keep the key off.
        //
        // Not avoidable by folding it into `website` either: cardPhrasings in
        // contracts/assist-cases.json pins {"rollover":"yes"} on all three
        // phrasings and AssistCardCommandTests asserts every key and value.
        //
        // Costs no routing accuracy — re_date_classes and its twin are not in
        // AssistAgent.ForTheLocalModel, so no local model reads either schema.
        // Recorded in AssistSurfaceContractTests' agreed departures.
        [Description("Pass \"yes\" when this is a rollover to a new year rather than an ordinary re-dating, so the teacher is asked which website it should deploy to.")]
        string rollover = "",
        // Declared on the plan too, for the binder reason above: undeclared it
        // is dropped, and the plan would ask again for a word just given.
        [Description(AddressWordHelp)]
        string address_word = "")
        => ReDate(course, section, timetable, block, pages, meetings, startYear, apply: false, firstDay,
                  cancellation, website, rollover, address_word);

    [McpServerTool(Name = "roll_over_section", Title = "Roll a section over",
                   Destructive = false, Idempotent = false)]
    [Description("Start a section again for a new year, after the teacher has copied the course from a prior one. " +
                 "Re-dates every class onto the new timetable, moves each lesson's materials with it, and moves the " +
                 "year-round pages — what Key Links points at — to the first day of class. Curriculum pages are left " +
                 "alone, because Plantoir dates those itself on every build. " +
                 "Also cuts the section loose from last year's website so the next deploy makes a new one rather " +
                 "than overwriting it. The course is backed up first, automatically. " +
                 "\n\nAsk the teacher two things before calling this: what the first day of class is, and where their " +
                 "timetable spreadsheet is. Call plan_re_date_classes first, with the same timetable and with " +
                 "website \"new\", and show them the dates. " +
                 "\n\nThis deliberately does NOT hide anything: the teacher should preview the site and check the " +
                 "dates and structure before deciding what students see. Afterwards the section has to be deployed " +
                 "once from Plantoir, where the teacher chooses what the new site is called.")]
    public async Task<string> RollOverSection(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description(TimetableHelp)] string timetable,
        [Description(BlockHelp)] string block,
        CancellationToken cancellation,
        [Description("Class page titles, in the order they are taught. Leave empty to give the classes the meetings in order, the first class the first meeting.")]
        string[]? pages = null,
        [Description("Meeting numbers, one for each entry in `pages`, in the same order.")]
        int[]? meetings = null,
        [Description("The first day of class, as YYYY-MM-DD. Meetings before it are ignored — a block runs all year, a section does not. Leave empty to use the whole block.")]
        string firstDay = "",
        [Description("The calendar year the school year starts in. Leave empty to work it out from today's date.")]
        int startYear = 0,
        [Description("Only after this tool has asked for it: the short word the teacher chose to tell the new website's address from the old one, letters and digits, at most 12. Never choose it for them.")]
        string address_word = "")
    {
        try
        {
            var parsed = await Load(timetable, block, startYear, cancellation, firstDay);
            var plan = workspace.PlanReDate(course, section, parsed,
                pages ?? Array.Empty<string>(), meetings ?? Array.Empty<int>());
            var found = workspace.Course(course);
            // Before a copy is saved or anything is written (#957).
            if (RefusedForAMissingAnswer(found, workspace.Section(found, section), "new", "yes", address_word) is { } refused) throw refused;
            // The website is decided BEFORE the step, so its records are
            // released inside it (#949 S7b2a).
            var newWebsite = TheWebsiteReleased(found, section, "new", "yes", address_word);
            var result = workspace.ApplyReDate(plan, isARollover: true, newWebsite: newWebsite);


            // ONE code path with re_date_classes, not a second one saying the
            // same things in the same order. The first draft of this had its
            // own copy and got it wrong in the way a copy does: a marker that
            // existed and could NOT be moved produced "this section had not
            // been published anywhere yet" and "I could not move this section
            // off ..." one after the other - two sentences contradicting each
            // other about the one fact the feature turns on - and then wrote a
            // trail line saying the section had been rolled onto a new website
            // while it was still pinned to last year's. Found by review, not by
            // testing, because no test drove that branch of THIS tool.
            //
            // `website: "new"` because that is what this tool IS: its own
            // description promises it cuts the section loose, and a Claude Code
            // session calling it has chosen already. The QUESTION belongs to
            // the card phrasing, which reaches re_date_classes instead.
            var (aboutTheWebsite, frontPage) = plan.ChangesNothing
                ? RollOverWithTheDatesAlreadyRight(found, section, "new", "yes", address_word, newWebsite)
                : (SettleTheWebsiteAfterARollover(found, section, "new", "yes", address_word, newWebsite), new FrontPageTry(result.FrontPageStillShows, null, Written: false));
            // "Already" is not said while the front page is behind, nor once it has just followed (#1175).
            string? ofTheFrontPage = frontPage.AsSentences;
            frontPage.StillBehind?.NoteThatItIsSaid();
            var text = new StringBuilder(plan.ChangesNothing && ofTheFrontPage is not null ? "" : result.Message + "\n");
            text.Append(aboutTheWebsite);
            text.Append("\n\nNothing was hidden. Preview the section and check the dates and structure look right, " +
                        "then decide what students should see.");
            if (plan.Problems.Count > 0)
            {
                text.AppendLine().AppendLine();
                text.AppendLine("Worth looking at:");
                foreach (string problem in plan.Problems) text.AppendLine("  • " + problem);
            }
            // Under what became of the website, never in its place (ruling 223.4).
            return ofTheFrontPage is null ? text.ToString() : text.ToString().TrimEnd() + "\n\n" + ofTheFrontPage;
        }
        catch (AssistRefusal refusal) { return refusal.Message; }
    }

    [McpServerTool(Name = "re_date_classes", Title = "Re-date classes", Destructive = false, Idempotent = true)]
    [Description("TEACHERS SAY: \"re-date my classes\", \"roll this section over to a new year\", " +
                 "\"put my classes on this year's dates\". Re-date every class in a section onto the " +
                 "class dates on file, by POSITION — the first class takes the first date — and move " +
                 "the pages each class uses onto that class's day with it. Pages this section's Key " +
                 "Links points at move to the first day of class. Curriculum pages are left alone, " +
                 "because Plantoir dates those itself on every build. " +
                 "Set `website` when the teacher is rolling a section over to a NEW YEAR and has said " +
                 "which website they want: \"new\" starts a fresh one, so deploying no longer replaces " +
                 "the old site, and \"same\" keeps the old address. Ask them first — never choose " +
                 "for them, and leave it out for an ordinary re-dating.")]
    public Task<CallToolResult> ReDateClasses(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description(TimetableHelp)] string timetable = "",
        [Description(BlockHelp)] string block = "",
        CancellationToken cancellation = default,
        [Description("Class page titles, in the order they are taught. Leave empty to give the classes the dates in order, the first class the first date.")]
        string[]? pages = null,
        [Description("Meeting numbers, one for each entry in `pages`, in the same order.")]
        int[]? meetings = null,
        [Description("The first day of class, as YYYY-MM-DD. Meetings before it are ignored — a block runs all year, a section does not. Leave empty to use the whole block.")]
        string firstDay = "",
        [Description("The calendar year the school year starts in. Leave empty to work it out from today's date.")]
        int startYear = 0,
        [Description("Either \"new\" or \"same\", when a teacher rolling this section over to a new year has said which website they want. Leave empty otherwise.")]
        string website = "",
        // `rollover` is on THIS server's schema and not on the mac's, and the
        // reason is a platform fact rather than a preference. Plantoir's own
        // assistant window reaches these tools through this process over
        // JSON-RPC (McpClient.CallTool sends AssistCardCommand.ToJsonObject
        // verbatim), and an argument the tool does not DECLARE is dropped by
        // the SDK's binder — measured against ModelContextProtocol 2.2.0 by
        // sending a made-up key: the call completed, IsError false, the key
        // gone. So leaving `rollover` off the schema here would make the
        // rollover phrasing run as an ordinary re-date, with nothing anywhere
        // reporting a fault. The mac's card and its runner share a process, so
        // no binder stands between them and it can keep the key off.
        //
        // Not avoidable by folding it into `website` either: cardPhrasings in
        // contracts/assist-cases.json pins {"rollover":"yes"} on all three
        // phrasings and AssistCardCommandTests asserts every key and value.
        //
        // Costs no routing accuracy — re_date_classes and its twin are not in
        // AssistAgent.ForTheLocalModel, so no local model reads either schema.
        // Recorded in AssistSurfaceContractTests' agreed departures.
        [Description("Pass \"yes\" when this is a rollover to a new year rather than an ordinary re-dating, so the teacher is asked which website it should deploy to.")]
        string rollover = "",
        // Declared on the plan too, for the binder reason above: undeclared it
        // is dropped, and the plan would ask again for a word just given.
        [Description(AddressWordHelp)]
        string address_word = "")
        => ReDate(course, section, timetable, block, pages, meetings, startYear, apply: true, firstDay,
                  cancellation, website, rollover, address_word);

    private async Task<CallToolResult> ReDate(string course, int section, string timetable, string block,
                                              string[]? pages, int[]? meetings, int startYear, bool apply,
                                              string firstDay, CancellationToken cancellation,
                                              string website = "", string rollover = "", string addressWord = "")
    {
        try
        {
            var found = workspace.Course(course);
            int number = workspace.Section(found, section);

            Timetable parsed;
            if (string.IsNullOrWhiteSpace(timetable))
            {
                var remembered = TimetableMemory.Read(workspace.FolderPath, found.Code, number);
                if (remembered is null || remembered.Dates.Count == 0)
                {
                    return Answering(
                        AssistWording.CannotReDateWithoutDates(found.Code, number, found.Configuration.ClassNoun),
                        AssistWording.CannotReDateWithoutDates(found.Code, number));
                }
                parsed = Timetable.FromDates(remembered.Dates, remembered.Source);
            }
            else
            {
                parsed = await Load(timetable, block, startYear, cancellation, firstDay);
            }

            var plan = workspace.PlanReDate(course, section, parsed,
                pages ?? Array.Empty<string>(), meetings ?? Array.Empty<int>());

            // A rollover whose custom domain has no answer changes nothing, in
            // the plan and in the change alike, and before a copy is saved (#957).
            if (RefusedForAMissingAnswer(found, number, website, rollover, addressWord) is { } refused) throw refused;

            bool isRollover = IsARollover(website, rollover);
            if (isRollover) website = TheWebsiteAnswer(found, number, website);
            string already = AssistWording.EveryPageIsAlreadyOnItsDay(found.Code, number.ToString());

            if (!apply)
            {
                // A ROLLOVER carrying an answer is still a PLAN even when the
                // dates are already right, and this is what makes the answer
                // turn work at all under plan mode — which is ON unless a
                // teacher has turned it off. AssistAgent.ShowPlan returns early
                // whenever the twin hands back something that is not a plan, so
                // answering "already on the day it should be" here means the
                // real call never runs and the website is never settled. In the
                // default configuration that makes the release unreachable.
                if (plan.ChangesNothing)
                {
                    if (!isRollover) return PlanWithNothingToDo(already, found.Code, number);
                    // What the front page this conversation left behind would show
                    // is said in place of "already", and first (#1175, ruling 227.4).
                    if (!workspace.SpeaksFromTheMenu && workspace.PlanForTheFrontPageOnly(found.Code, number) is { } wouldShow)
                        already = wouldShow;
                    // A ROLLOVER with no answer yet, on a section whose dates
                    // are already right. Found by review, and it is the mirror
                    // of the trap above: with confirmation ON - the default -
                    // the plan twin is where the request STOPS, so a plan that
                    // says nothing about the website means the question is
                    // never asked at all. The teacher reads "everything is
                    // already on the right day" and the section stays pinned to
                    // last year's site. It is exactly the state a teacher
                    // reaches on their SECOND attempt: roll over, ignore the
                    // question, come back and ask again.
                    //
                    // Answered rather than proposed, because there is nothing
                    // to say yes to: the dates need no change, and the website
                    // is settled by saying one of the two sentences rather than
                    // by pressing Go. The mac had this hole too and closed it
                    // on 2026-09-09 (issue #120); its shape matches this one.
                    if (!AnAnswerWasGiven(website))
                        // The teacher's copy first, in the course's noun; the model's is the class form.
                        return Answering(already + "\n\n" + AskingWhichWebsite(found.Configuration.ClassNoun),
                                         already + "\n\n" + AskingWhichWebsite());
                    // A new address that needs a word it was not given (#915):
                    // asked, as the question above is.
                    if (AskingForAWord(found, number, website, rollover, addressWord) is { } asking)
                        return Answering(already + "\n\n" + asking);
                    // Classes ▸ Roll Over… (#957): that the dates need
                    // nothing, then a row for each other change.
                    string settling = already + "\n\n" + WhatSettlingTheWebsiteWouldDo(found, number, website);
                    return workspace.SpeaksFromTheMenu
                        ? WithEveryChange(Proposing(settling, already), null, OtherChangesOfTheRollover(found, number, website))
                        : Proposing(settling);
                }
                // The menu shows the plan as a table (#957), and a rollover's
                // other changes as rows under it.
                if (workspace.SpeaksFromTheMenu)
                    return WithEveryChange(Proposing(plan.Describe(), plan.Describe(noun: found.Configuration.ClassNoun)), plan.Tabulate(found.Configuration.ClassNoun),
                                           isRollover && AnAnswerWasGiven(website) ? OtherChangesOfTheRollover(found, number, website) : []);
                // Dates DO change, so Go is a real decision and the question
                // arrives with the result afterwards - which is what the mac
                // does, and why nothing is added here for the bare phrasing.
                if (!isRollover || !WouldStartANewWebsite(website))
                    return Proposing(plan.Describe(), plan.Describe(noun: found.Configuration.ClassNoun));
                // With no website to move away from, none is started now and
                // "undo that" is said once.
                string? noWebsite = TheWebsiteRule(found, number) switch
                {
                    RollOverFromTheMenu.Website.NotDeployedYet => AssistWording.MenuRollOverNotDeployedYet,
                    RollOverFromTheMenu.Website.DeploysToAFolder => AssistWording.MenuRollOverDeploysToAFolder,
                    _ => null,
                };
                bool startsANewWebsite = noWebsite is null;
                string after = "\n\n" + (AskingForAWord(found, number, website, rollover, addressWord)
                                        ?? noWebsite ?? AssistWording.RollOverPlanWouldAlsoStartANewWebsite);
                return Proposing(plan.Describe(startsANewWebsite: startsANewWebsite) + after,
                                 plan.Describe(noun: found.Configuration.ClassNoun, startsANewWebsite: startsANewWebsite) + after);
            }

            if (plan.ChangesNothing && isRollover && workspace.SpeaksFromTheMenu)
            {
                // Classes ▸ Roll Over… on a section whose dates
                // are already right (#954, the mac's
                // menuRolloverWithTheDatesAlreadyRight): a copy of the course
                // first, refused before anything is written when it cannot be
                // made; then the record and the website.
                workspace.BackUpBeforeARolloverFromTheMenu(course, section);
                // A front page an earlier command of this window left behind is
                // tried too, and said over this answer (#1175).
                var (settledFromTheMenu, triedFromTheMenu) = RollOverWithTheDatesAlreadyRight(
                    found, number, website, rollover, addressWord,
                    TheWebsiteReleased(found, number, website, rollover, addressWord));
                string saidFromTheMenu = settledFromTheMenu.Length == 0 ? already : already + "\n\n" + settledFromTheMenu;
                return WithTheFrontPage(triedFromTheMenu.StillBehind, Answering(saidFromTheMenu, saidFromTheMenu));
            }

            if (plan.ChangesNothing)
            {
                // The website is settled HERE TOO, and this is the SECOND TURN
                // of the conversation. A teacher answers the website question by
                // saying one of the two sentences, which comes back through this
                // same tool — and by then the pages are already on their dates,
                // so the plan changes nothing. Returning early made the answer a
                // no-op: the reply talked about dates, never mentioned the
                // website, and left the section pinned to last year's. An offer
                // that looks like it worked is worse than no offer at all.
                //
                // So is a front page an earlier change of this conversation left
                // behind (#1175): "already" is not said while it still is, nor
                // once it has just followed (ruling 227.3).
                var (aboutTheWebsiteOnly, frontPage) = isRollover
                    ? RollOverWithTheDatesAlreadyRight(found, number, website, rollover, addressWord,
                                                       TheWebsiteReleased(found, number, website, rollover, addressWord))
                    : ("", workspace.TryTheFrontPageWhenAskedAgain(found.Code, number, AssistWorkspace.AReDateOf(found, isARollover: false)));
                if (workspace.SpeaksFromTheMenu && frontPage.StillBehind is { } left) return WithTheFrontPage(left, Answering(already));
                // What became of the website first, then the front page.
                frontPage.StillBehind?.NoteThatItIsSaid();
                if (frontPage.AsSentences is { } ofTheFrontPage)
                    return aboutTheWebsiteOnly.Length == 0 ? Answering(ofTheFrontPage)
                        : Answering(ForTheTeacher(aboutTheWebsiteOnly, found) + "\n\n" + ofTheFrontPage,
                                    aboutTheWebsiteOnly + "\n\n" + ofTheFrontPage);
                if (aboutTheWebsiteOnly.Length == 0) return Answering(already);
                return Answering(already + "\n\n" + ForTheTeacher(aboutTheWebsiteOnly, found),
                                 already + "\n\n" + aboutTheWebsiteOnly);
            }

            var newWebsite = TheWebsiteReleased(found, number, website, rollover, addressWord);
            var result = workspace.ApplyReDate(plan, isARollover: isRollover, newWebsite: newWebsite);
            // The counts ApplyReDate made from what it WROTE (#357 / mac #343):
            // its first paragraph. Never recomputed here from the plan.
            string summary = result.Message.Split("\n\n")[0];
            string detail = summary +
                            $"\n\n{AssistWorkspace.BackedUpNote}" +
                            "\n\n" + AssistWording.ReDatingPublishedNothing;
            // A club's teacher reads the counts in "meeting" (#1027 review 3, M1).
            if (result.ForTheTeacher is { } forTheTeacher) summary = forTheTeacher;

            // The website goes in the SUMMARY as well as the detail: the
            // summary is the one line the teacher reads in the chat window, and
            // this is the part they have to answer. Put only in `detail` it
            // would work over MCP and be invisible in the app.
            string aboutTheWebsite = SettleTheWebsiteAfterARollover(found, number, website, rollover, addressWord, newWebsite);
            if (aboutTheWebsite.Length > 0)
            {
                summary += "\n\n" + ForTheTeacher(aboutTheWebsite, found);
                detail += "\n\n" + aboutTheWebsite;
            }

            // Last, over or under what became of the website, never in its place (ruling 223.4).
            return WithTheFrontPage(result.FrontPageStillShows, Answering(summary, detail));
        }
        catch (AssistRefusal refusal)
        {
            // The teacher's copy in the course's noun when it differs (#1027); the model's is the message.
            var answer = Refusing(refusal);
            if (workspace.SpeaksFromTheMenu && refusal.RollOverStoppedAt is { } stop)
                (answer.Meta ??= new JsonObject())[AssistToolAnswer.RollOverStoppedAtKey] = RollOverLastStep.ToJson(stop);
            return answer;
        }
        catch (Plantoir.Core.Models.OutsideWorkspaceException refusal) { return Answering(refusal.Message); }
    }

    /// <summary>A plan for the menu with every change it would make (#957): the pages' table, and a row for each other change.</summary>
    private static CallToolResult WithEveryChange(CallToolResult proposal, ReDateTable? table, IReadOnlyList<RollOverLastStep.Row> otherChanges)
    {
        if (table is not null) proposal.Meta![AssistToolAnswer.ReDateTableKey] = table.ToJson();
        if (otherChanges.Count > 0) proposal.Meta![AssistToolAnswer.OtherChangesKey] = RollOverLastStep.ToJson(otherChanges);
        return proposal;
    }

    // ---- The one question a rollover asks --------------------------------

    /// <summary>
    /// Whether this call is a rollover at all.
    /// </summary>
    /// <remarks>
    /// Either the app's card phrasing said so, or a caller answered the
    /// question outright. Over MCP there is no card, so <c>website</c> alone
    /// has to be enough — otherwise the one surface that cannot show a sheet
    /// also cannot roll a section over, which is the hole this design closes.
    /// An ordinary re-date sets neither and is untouched: three of the four
    /// phrasings reaching this tool are a snow day or a shifted timetable, and
    /// asking THOSE about websites would let a teacher answer "a new website"
    /// mid-semester and abandon the address students are reading right now.
    /// </remarks>
    private static bool IsARollover(string website, string rollover) =>
        string.Equals(rollover, "yes", StringComparison.OrdinalIgnoreCase)
        || !string.IsNullOrWhiteSpace(website);

    private static bool AnAnswerWasGiven(string website) =>
        string.Equals(website, "new", StringComparison.OrdinalIgnoreCase)
        || string.Equals(website, "same", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The custom domains a rollover onto a new website asks about, with the
    /// answers the menu's dialog sent (#957, the mac's
    /// <c>domainsOfTheRollover</c>); null when one has none. An assistant has
    /// no way to ask, so from there a section with a domain is never settled
    /// unless it keeps its address, and not before its first answer either:
    /// the dates would move ahead of a choice it then refuses.
    /// </summary>
    private IReadOnlyList<RollOverCustomDomain.Question>? DomainsOfTheRollover(Course course, int sectionNumber, string website, string rollover)
    {
        if (!IsARollover(website, rollover)) return [];
        var questions = RollOverCustomDomain.Questions(sectionNumber, course.Configuration);
        if (questions.Count == 0) return [];
        RollOverFromTheMenu.Website rule = TheWebsiteRule(course, sectionNumber);
        if (!workspace.SpeaksFromTheMenu)
            return RollOverCustomDomain.AnAssistantNeedsTheMenu(rule, website, hasADomain: true) ? null : [];
        if (!WouldStartANewWebsite(website)) return [];
        var asked = RollOverCustomDomain.AskedAbout(rule, RollOverFromTheMenu.StartANewWebsite, questions);
        return RollOverCustomDomain.Answered(asked, workspace.MenuDomainsOfTheCall);
    }

    /// <summary>The refusal of a rollover whose custom domain has no answer; null when there is nothing in the way.</summary>
    private AssistRefusal? RefusedForItsCustomDomain(Course course, int sectionNumber, string website, string rollover) =>
        DomainsOfTheRollover(course, sectionNumber, website, rollover) is not null ? null
            : new AssistRefusal(AssistWording.RollOverDomainNeedsTheMenu, RollOverWords.DomainNeedsTheMenu(course.Configuration.ClassNoun));

    /// <summary>
    /// The refusal of a rollover one of whose answers is missing, before
    /// anything is planned or written; null when there is nothing in the way.
    /// The dialog never sends a new address without its word (#915), but a
    /// deploy between its last look and this call can still have used it.
    /// </summary>
    private AssistRefusal? RefusedForAMissingAnswer(Course course, int sectionNumber, string website, string rollover, string addressWord)
    {
        if (workspace.SpeaksFromTheMenu && TheWordOf(course, sectionNumber, website, rollover, addressWord).AskedWith is not null)
            return new AssistRefusal(AssistWording.MenuRollOverWordUsed);
        return RefusedForItsCustomDomain(course, sectionNumber, website, rollover);
    }

    /// <summary>
    /// The word this rollover's new website is told apart by (#915, the mac's
    /// <c>wordOfTheRollover</c>): the word when one is needed and the one given
    /// can be used, or the reply that asks for one. Neither when none is
    /// needed. Plantoir never makes one up.
    /// </summary>
    private (RollOverAddressWord.Question? Word, string? AskedWith) TheWordOf(
        Course course, int sectionNumber, string website, string rollover, string addressWord)
    {
        if (!IsARollover(website, rollover) || !WouldStartANewWebsite(website)) return (null, null);
        if (TheWebsiteRule(course, sectionNumber) != RollOverFromTheMenu.Website.Asked) return (null, null);
        if (RollOverFromTheMenu.WordQuestion(course, sectionNumber, DateTime.Now.Year) is not { } question) return (null, null);
        string given = addressWord.Trim().ToLowerInvariant();
        string word = RollOverAddressWord.Settled(given);
        if (word.Length == 0 || word != given) return (null, NeedingAWord(question));
        question = question with { Word = word };
        return question.IsUsed ? (null, RefusingAUsedWord(question)) : (question, null);
    }

    /// <summary>
    /// What an assistant says when a new address needs a word it was not
    /// given, or one that is used (<c>addressWord.assistants</c>, three
    /// paragraphs); null when nothing is asked.
    /// </summary>
    private string? AskingForAWord(Course course, int sectionNumber, string website, string rollover, string addressWord) =>
        TheWordOf(course, sectionNumber, website, rollover, addressWord).AskedWith;

    /// <summary>No word that can be used was given (ruling 209.5). The example is never a used word.</summary>
    private static string NeedingAWord(RollOverAddressWord.Question question)
    {
        string example = RollOverAddressWord.Example(question.Records, question.Stem);
        return AssistWording.RolloverNeedsAWord(example) + "\n\n"
               + AssistWording.RolloverSayTheWord(example) + "\n\n"
               + AssistWording.RolloverUntilAWordIsChosen;
    }

    /// <summary>The word given is one an earlier website of the section has (ruling 211.6).</summary>
    private static string RefusingAUsedWord(RollOverAddressWord.Question question)
    {
        string example = RollOverAddressWord.Example(question.Records, question.Stem);
        return AssistWording.MenuRollOverWordUsed + "\n\n"
               + AssistWording.RolloverSayTheWord(example) + "\n\n"
               + AssistWording.RolloverUntilAWordIsChosen;
    }

    private static bool WouldStartANewWebsite(string website) =>
        string.Equals(website, "new", StringComparison.OrdinalIgnoreCase);

    /// <summary>What a plan says the website half would do.</summary>
    private string WhatSettlingTheWebsiteWouldDo(Course course, int sectionNumber, string website)
    {
        if (WouldStartANewWebsite(website))
            return AssistWording.RollOverPlanStartsANewWebsite;
        return TheWebsiteRule(course, sectionNumber) switch
        {
            RollOverFromTheMenu.Website.NotDeployedYet => AssistWording.MenuRollOverNotDeployedYet,
            RollOverFromTheMenu.Website.DeploysToAFolder => AssistWording.MenuRollOverDeploysToAFolder,
            _ => AssistWording.RollOverPlanKeepsTheOldWebsite,
        };
    }

    /// <summary>The Roll Over sheet's website rule, read now.</summary>
    private RollOverFromTheMenu.Website TheWebsiteRule(Course course, int sectionNumber) =>
        RollOverFromTheMenu.WebsiteFor(workspace.FolderPath, course, sectionNumber, DateTime.Now.Year);

    /// <summary>
    /// The website answer a rollover goes by (the mac's <c>websiteAnswer</c>):
    /// what the call says, or "same" from the assistant's window or an outside
    /// assistant when the section has no website to keep, since there is then
    /// nothing to ask (#960; <c>rollOverSheet.theAssistantsWindow</c>).
    /// </summary>
    private string TheWebsiteAnswer(Course course, int sectionNumber, string website)
    {
        if (AnAnswerWasGiven(website) || workspace.SpeaksFromTheMenu) return website;
        return TheWebsiteRule(course, sectionNumber) is RollOverFromTheMenu.Website.NotDeployedYet
                                                     or RollOverFromTheMenu.Website.DeploysToAFolder
            ? RollOverFromTheMenu.KeepTheSameWebsite : website;
    }

    /// <summary>
    /// What a roll-over says about the records it could not release (#899
    /// night-2w, the mac's <c>whatTheUnreleasedRecordsSay</c>): a record that
    /// exists and could not be READ says it could not tell
    /// (<c>rolloverCouldNotTell</c>, Russell's words of 2026-12-12); a record
    /// that was read and could not be moved says today's sentence. Both, the
    /// unread one first.
    /// </summary>
    internal static string WhatTheUnreleasedRecordsSay(AssistWorkspace.SiteRelease released, bool fromTheMenu)
    {
        var paragraphs = new List<string>();
        if (released.ARecordCouldNotBeRead)
            paragraphs.Add(fromTheMenu ? AssistWording.RolloverCouldNotTellFromTheMenu
                                       : AssistWording.RolloverCouldNotTell);
        if (released.SomethingIsStillPinned)
        {
            string stillPinned = string.Join(", ", released.StillPinned);
            paragraphs.Add(fromTheMenu ? AssistWording.RolloverCouldNotStartANewWebsiteFromTheMenu(stillPinned)
                                       : AssistWording.RolloverCouldNotStartANewWebsite(stillPinned));
        }
        return string.Join("\n\n", paragraphs);
    }

    /// <summary>
    /// The question, the two sentences that answer it, and the plain statement
    /// that nothing about the website has changed.
    /// </summary>
    /// <remarks>
    /// One home, because it is said from TWO places: the plan twin, when the
    /// dates are already right and the twin is where the request stops, and the
    /// write itself. A second copy is the one that keeps saying the old words
    /// after the product changes them.
    /// </remarks>
    private static string AskingWhichWebsite(ClassNoun noun = ClassNoun.Class) =>
        RollOverWords.WebsiteQuestion(noun) + "\n\n"
        + $"Say \u201c{AssistWording.RolloverSayToStartANewWebsite}\u201d or "
        + $"\u201c{AssistWording.RolloverSayToKeepTheSameWebsite}\u201d.\n\n"
        + AssistWording.RolloverWebsiteNotDecided;

    /// <summary>
    /// What a rollover says about the website, as the teacher reads it. Only
    /// the question takes the course's noun (ruling 201); every other sentence
    /// is the model's too.
    /// </summary>
    private static string ForTheTeacher(string aboutTheWebsite, Course course) =>
        aboutTheWebsite == AskingWhichWebsite() ? AskingWhichWebsite(course.Configuration.ClassNoun) : aboutTheWebsite;

    /// <summary>
    /// What this rollover does with the section's website records, decided
    /// BEFORE its one step (#949 S7b2a), which changes what is on disk: a
    /// holder for the release, which the step fills, or null while the question
    /// is unanswered, while a new address still needs its word (#915), and for
    /// an ordinary re-date. Kept: only the records of hosts no longer used go
    /// (#960). <see cref="SettleTheWebsiteAfterARollover"/>
    /// says it from this holder.
    /// </summary>
    private AssistWorkspace.WebsiteRelease? TheWebsiteReleased(Course course, int sectionNumber, string website, string rollover, string addressWord)
    {
        if (!IsARollover(website, rollover) || !AnAnswerWasGiven(website)) return null;
        var (word, askedWith) = TheWordOf(course, sectionNumber, website, rollover, addressWord);
        if (askedWith is not null) return null;
        // Worked out before the records are set aside: afterwards the section is
        // on no website, and nothing would be asked about (#957).
        return new AssistWorkspace.WebsiteRelease
        {
            KeepsTheWebsite = !WouldStartANewWebsite(website), Rule = TheWebsiteRule(course, sectionNumber), Word = word,
            Domains = DomainsOfTheRollover(course, sectionNumber, website, rollover) ?? [],
        };
    }

    /// <summary>What the step released, or nothing when none was planned.</summary>
    private static AssistWorkspace.SiteRelease ReleasedBy(AssistWorkspace.WebsiteRelease? newWebsite) =>
        newWebsite?.Released ?? new AssistWorkspace.SiteRelease([], [], []);

    /// <summary>
    /// A rollover whose dates are right already: the published-pages record and
    /// the website in a step of their own, since there is no re-date write for
    /// them to join, then a front page left behind earlier. What to say of the
    /// website, and what became of the front page (#1175).
    /// </summary>
    private (string AboutTheWebsite, FrontPageTry FrontPage) RollOverWithTheDatesAlreadyRight(
        Course course, int sectionNumber, string website, string rollover, string addressWord, AssistWorkspace.WebsiteRelease? newWebsite)
    {
        FrontPageTry frontPage = workspace.ReleasePublishedPagesForARollover(course, sectionNumber, newWebsite);
        return (SettleTheWebsiteAfterARollover(course, sectionNumber, website, rollover, addressWord, newWebsite), frontPage);
    }

    /// <summary>
    /// What a rollover says about the website, and what it does about it.
    /// Returns the empty string for an ORDINARY re-date, which must never be
    /// asked.
    /// </summary>
    /// <remarks>
    /// <para><b>The question is answered by SAYING one of two things, not by a
    /// dialog, and that is the whole design.</b> A dialog cannot appear for a
    /// request arriving over MCP — and this server advertises the rollover
    /// phrasing to Claude Code — so a dialog would leave that path silently
    /// pinned to last year's site with the write already done. Answering in
    /// words works identically in both clients, and the reply always states
    /// which of the two happened, so a question nobody answers is visible
    /// rather than silent.</para>
    /// </remarks>
    private string SettleTheWebsiteAfterARollover(
        Course course, int sectionNumber, string website, string rollover, string addressWord,
        AssistWorkspace.WebsiteRelease? newWebsite)
    {
        if (!IsARollover(website, rollover)) return "";

        // EVERY rollover, same website or new (#392): the published-pages
        // record and the checklist's answers belong to last year's classes.
        // Released already: INSIDE the re-date's own undo entry (ApplyReDate),
        // or by RollOverWithTheDatesAlreadyRight.

        if (workspace.SpeaksFromTheMenu) return SettleTheWebsiteFromTheMenu(course, sectionNumber, website, newWebsite);

        if (string.Equals(website, "same", StringComparison.OrdinalIgnoreCase))
        {
            // No website to keep: the menu's own sentences, true here too (#960).
            if (newWebsite?.Rule == RollOverFromTheMenu.Website.NotDeployedYet)
            {
                ActivityTrail.Note(ActivityTrail.Event.SectionStartedANewWebsite,
                    "rolled the section over onto a new website — it was not on a website at the moment",
                    course.Code, sectionNumber);
                return AssistWording.MenuRollOverNotDeployedYet;
            }
            if (newWebsite?.Rule == RollOverFromTheMenu.Website.DeploysToAFolder)
            {
                ActivityTrail.Note(ActivityTrail.Event.SectionKeptItsWebsite,
                    "kept deploying the section to its folder when rolling it over", course.Code, sectionNumber);
                return AssistWording.RolloverDeploysToAFolderFromTheMenu;
            }
            ActivityTrail.Note(
                ActivityTrail.Event.SectionKeptItsWebsite,
                RollOverLastStep.TrailWords.KeptTheWebsite,
                course.Code, sectionNumber);
            return AssistWording.RolloverKeptTheSameWebsite;
        }

        if (!WouldStartANewWebsite(website))
        {
            // Asked, and NOT acted on. The sentence says both halves: what was
            // not changed, and how to change it.
            //
            // Reached by a bare rollover AND by a `website` value that is
            // neither "new" nor "same" - a caller sending "a new one", which is
            // an ordinary thing for a model to do, gets the question back
            // rather than an ordinary re-date with the website silently
            // untouched. That is the same silent-drop failure the schema
            // argument above is about, one layer up. Shared with the mac.
            return AskingWhichWebsite();
        }

        // A new address without a usable word (#915): asked, and NOT acted on.
        if (newWebsite is null)
            return AskingForAWord(course, sectionNumber, website, rollover, addressWord) ?? AskingWhichWebsite();

        // A word has named the next website, so nothing will ask what to call
        // it: the menu's sentences, true here too (#915).
        bool isNamedByAWord = newWebsite.Word is not null;
        var released = ReleasedBy(newWebsite);
        if (!released.ReleasedAnything)
        {
            // Still pinned is NOT the same as never published, and telling a
            // teacher the wrong one of those is telling them the opposite of
            // the truth about the only fact this feature turns on.
            if (released.SomethingIsStillPinned || released.ARecordCouldNotBeRead)
                return WhatTheUnreleasedRecordsSay(released, fromTheMenu: false);

            NoteTheWebsiteOnTheTrail(released, course.Code, sectionNumber, newWebsite, saysTheMenusWords: isNamedByAWord);
            return isNamedByAWord ? AssistWording.MenuRollOverNotDeployedYet : AssistWording.RolloverHadNoWebsiteYet;
        }

        string keptAs = string.Join(", ", released.KeptFiles);
        string said = isNamedByAWord
            ? RollOverWords.StartedANewWebsite(keptAs, RollOverFromTheMenu.DeploysOnlyToAFolder(course))
            : AssistWording.RolloverStartedANewWebsite(keptAs);
        // Some destinations released and others not: say so, rather than
        // letting the success sentence stand for the whole section.
        if (released.SomethingIsStillPinned || released.ARecordCouldNotBeRead)
            said += "\n\n" + WhatTheUnreleasedRecordsSay(released, fromTheMenu: false);

        // Turned off INSIDE the rollover's step (#949 S7b2b), said from it.
        switch (newWebsite.Schedule)
        {
            case AssistWorkspace.RolloverScheduleOutcome.NoneWasSet: break;
            case AssistWorkspace.RolloverScheduleOutcome.TurnedOff:
                said += "\n\n" + AssistWording.RolloverTurnedOffTheScheduledPublish; break;
            case AssistWorkspace.RolloverScheduleOutcome.CouldNotTurnOff:
                said += "\n\n" + AssistWording.RolloverCouldNotTurnOffTheScheduledPublish; break;
        }

        NoteTheWebsiteOnTheTrail(released, course.Code, sectionNumber, newWebsite, saysTheMenusWords: isNamedByAWord);
        return said;
    }

    // ---- Classes ▸ Roll Over… (#954, the mac's #897 piece B) ----

    /// <summary>
    /// Every change a rollover from the menu would make besides the pages'
    /// dates, as the last step's rows (<c>rollOverSheet.lastStep</c>, #957).
    /// </summary>
    private IReadOnlyList<RollOverLastStep.Row> OtherChangesOfTheRollover(Course course, int sectionNumber, string website)
    {
        var facts = workspace.FactsOfTheLastStep(
            course, sectionNumber, TheWebsiteRule(course, sectionNumber), WouldStartANewWebsite(website),
            DomainsOfTheRollover(course, sectionNumber, website, "yes") ?? []);
        return RollOverLastStep.Rows(facts, course.Configuration.ClassNoun);
    }

    /// <summary>
    /// The website half of a rollover from the menu, in the menu's words
    /// (<c>rollOverSheet.sheet.finishedInPlaceOf</c>): a folder is a folder,
    /// and the new-website line ends on a sentence
    /// true on Cloudflare. Settled before the tool returns, so before the
    /// window rebuilds the preview. The records moved inside the rollover's
    /// one step (<see cref="AssistWorkspace.PlanSiteRelease"/>, #949 S7b2a);
    /// this only says what that step released (<paramref name="newWebsite"/>).
    /// </summary>
    private string SettleTheWebsiteFromTheMenu(Course course, int sectionNumber, string website,
                                               AssistWorkspace.WebsiteRelease? newWebsite)
    {
        if (string.Equals(website, "same", StringComparison.OrdinalIgnoreCase))
        {
            string said = AssistWording.RolloverKeptTheSameWebsite;
            string line = RollOverLastStep.TrailWords.KeptTheWebsite;
            if (RollOverFromTheMenu.DeploysOnlyToAFolder(course))
            {
                said = AssistWording.RolloverDeploysToAFolderFromTheMenu;
                line = "kept deploying the section to its folder when rolling it over";
            }
            ActivityTrail.Note(ActivityTrail.Event.SectionKeptItsWebsite, line, course.Code, sectionNumber);
            return said;
        }
        // The dialog never sends anything but "new" or "same"; a call that
        // did is asked, as the window asks.
        if (!WouldStartANewWebsite(website)) return AskingWhichWebsite();
        // Refused before the step (RefusedForAMissingAnswer) unless a deploy came in between.
        if (newWebsite is null) return AssistWording.MenuRollOverWordUsed;

        var released = ReleasedBy(newWebsite);
        if (!released.ReleasedAnything)
        {
            if (released.SomethingIsStillPinned || released.ARecordCouldNotBeRead)
                return WhatTheUnreleasedRecordsSay(released, fromTheMenu: true);
            NoteTheWebsiteOnTheTrail(released, course.Code, sectionNumber, newWebsite, saysTheMenusWords: true);
            return AssistWording.MenuRollOverNotDeployedYet;
        }

        string started = RollOverWords.StartedANewWebsite(string.Join(", ", released.KeptFiles),
                                                          RollOverFromTheMenu.DeploysOnlyToAFolder(course));
        if (released.SomethingIsStillPinned || released.ARecordCouldNotBeRead)
            started += "\n\n" + WhatTheUnreleasedRecordsSay(released, fromTheMenu: true);
        // Turned off INSIDE the rollover's step (#949 S7b2b), said from it.
        switch (newWebsite.Schedule)
        {
            case AssistWorkspace.RolloverScheduleOutcome.NoneWasSet: break;
            case AssistWorkspace.RolloverScheduleOutcome.TurnedOff:
                started += "\n\n" + AssistWording.RolloverTurnedOffTheScheduledPublish; break;
            case AssistWorkspace.RolloverScheduleOutcome.CouldNotTurnOff:
                started += "\n\n" + AssistWording.RolloverCouldNotTurnOffTheScheduledPublish; break;
        }
        NoteTheWebsiteOnTheTrail(released, course.Code, sectionNumber, newWebsite, saysTheMenusWords: true);
        return started;
    }

    /// <summary>
    /// One trail line per rollover that started a new website, saying where
    /// last year's details went — or that there were none — then that a short
    /// word is in its address, never the word (#915, <c>addressWord.trail</c>),
    /// then what was chosen for each custom domain.
    /// </summary>
    /// <remarks>
    /// Recorded HERE rather than in the app, because this server is the single
    /// place both Windows surfaces reach: Plantoir's own assistant window
    /// drives it over stdio exactly as Claude Code does, so a line written in
    /// the app would miss every request arriving from a terminal. (The mac
    /// records the same two events from its own runner, which on that platform
    /// IS the app.) This server already wrote the trail before these two
    /// events — <c>LauncherRunner</c> does. <c>AppDataRoot</c> is
    /// per-process, so a window started with <c>--state-dir</c> passes it on
    /// to this server (<c>McpClient</c>, #641), and these lines land in that
    /// run's trail rather than this PC's real one.
    /// </remarks>
    private static void NoteTheWebsiteOnTheTrail(
        AssistWorkspace.SiteRelease released, string courseCode, int sectionNumber,
        AssistWorkspace.WebsiteRelease newWebsite, bool saysTheMenusWords)
    {
        string line = "rolled the section over onto a new website — it had not been deployed anywhere yet";
        if (released.ReleasedAnything)
            line = RollOverLastStep.TrailWords.StartedANewWebsite(released.KeptFiles);
        else if (saysTheMenusWords)
            line = "rolled the section over onto a new website — it was not on a website at the moment";
        if (newWebsite.Word is not null) line += "; a short word in its address";
        ActivityTrail.Note(
            ActivityTrail.Event.SectionStartedANewWebsite,
            line + RollOverCustomDomain.ForTheTrail(newWebsite.Domains),
            courseCode, sectionNumber);
    }

    private static async Task<Timetable> Load(string timetable, string block, int startYear,
                                              CancellationToken cancellation, string firstDay = "")
    {
        string csv = await TimetableSource.Read(timetable, cancellation);
        int year = startYear > 0
            ? startYear
            : Timetable.AcademicYearStarting(DateOnly.FromDateTime(DateTime.Now));
        var parsed = Timetable.Parse(csv, block, year);
        // The teacher's first day of class, when they gave one: a block runs
        // all year but a section does not span semesters.
        return ParseDate(firstDay, "firstDay") is { } from ? parsed.From(from) : parsed;
    }

    [McpServerTool(Name = "plan_sync_page_dates", Title = "Plan bringing materials into date",
                   ReadOnly = true, Destructive = false)]
    [Description("Work out what bringing a lesson's materials into date with the lesson would do, WITHOUT changing " +
                 "anything. This is the fix for the date problems the other tools report — when a class is dated in " +
                 "June but the concept page it links to is dated in November, this brings the concept to the class. " +
                 "Name classes to fix just those; name none to bring every page into line with the earliest class " +
                 "that links to it. Always show the teacher the result before using sync_page_dates.")]
    public CallToolResult PlanSyncPageDates(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description("Class page titles whose linked pages should be brought into date. Leave empty for all.")]
        string[]? classes = null)
        => Guarded(() => Proposing(workspace.PlanSyncDates(course, section, classes ?? Array.Empty<string>()).Describe()));

    [McpServerTool(Name = "sync_page_dates", Title = "Bring materials into date",
                   Destructive = false, Idempotent = true)]
    [Description("Set the date of the pages a class links to, to match that class. The course is backed up first, " +
                 "automatically. Only call this after plan_sync_page_dates and after the teacher has agreed. " +
                 "This changes dates only — nothing is published, and no page's visibility changes.")]
    public CallToolResult SyncPageDates(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description("Class page titles whose linked pages should be brought into date. Leave empty for all.")]
        string[]? classes = null)
        => GuardedResult(() =>
        {
            var plan = workspace.PlanSyncDates(course, section, classes ?? Array.Empty<string>());
            var result = workspace.ApplySyncDates(plan);
            return result.Message;
        });

    // ---- Planning (changes nothing) --------------------------------------

    /// <summary>
    /// Dates arrive as plain strings and are parsed here, once, so a bad date
    /// is a sentence rather than a schema error — and so the comparison itself
    /// is never something the assistant does.
    /// </summary>
    private const string DateHelp =
        "A date as YYYY-MM-DD, for example 2026-09-15. Leave empty for no limit.";

    [McpServerTool(Name = "plan_publish_pages", Title = "Plan publishing pages", ReadOnly = true, Destructive = false)]
    [Description("Work out exactly what publishing pages would do, WITHOUT changing anything.")]
    public CallToolResult PlanPublishPages(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description("The page titles, for example [\"Unit 2, Day 3\"]. May be empty if you give dates instead.")]
        string[]? pages = null,
        [Description("Only classes on or after this date. " + DateHelp)] string onOrAfter = "",
        [Description("Only classes strictly before this date. " + DateHelp)] string before = "")
        => Plan(course, section, pages, draft: false, onOrAfter, before);

    [McpServerTool(Name = "plan_unpublish_pages", Title = "Plan hiding pages", ReadOnly = true, Destructive = false)]
    [Description("TEACHERS SAY: \"what happens if I take that down?\", \"check before you hide Unit 3, Day 2\". Work " +
                 "out exactly what unpublishing pages from students would do, WITHOUT changing anything.")]
    public CallToolResult PlanUnpublishPages(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description("The page titles, for example [\"Unit 2, Day 3\"]. May be empty if you give dates instead.")]
        string[]? pages = null,
        [Description("Only classes on or after this date. " + DateHelp)] string onOrAfter = "",
        [Description("Only classes strictly before this date. " + DateHelp)] string before = "")
        => Plan(course, section, pages, draft: true, onOrAfter, before);

    // No `includeLinked` on any of the four (#420): links are always followed,
    // as the contract says (followingLinks) and as the mac's schema has it
    // (toolSchemas.departures.absentHere). An old client that still sends the
    // key is harmless: the SDK's binder drops an argument a tool does not
    // declare.
    private CallToolResult Plan(string course, int section, string[]? pages,
                                bool draft, string onOrAfter, string before)
    {
        if (WholeUnitPlan(course, section, pages, publishing: !draft) is { } whole)
            return whole;

        return Guarded(() => Proposing(workspace.PlanPublish(
            course, section, pages ?? Array.Empty<string>(), draft,
            publishes: !draft, onOrAfter: ParseDate(onOrAfter, "onOrAfter"), before: ParseDate(before, "before"))));
    }

    private CallToolResult? WholeUnitPlan(string course, int section, string[]? pages, bool publishing)
    {
        if (pages == null || pages.Length != 1) return null;
        int? unit = PublishPlan.UnitNamed(pages[0], workspace.NamingForCourse(course));
        if (unit == null) return null;

        var result = workspace.PlanWholeUnit(course, section, unit.Value, publishing);
        if (result.ErrorMessage != null)
            return Answering(result.ErrorMessage);
        if (result.AlreadyDoneSentence != null)
            return result.EverythingIsAsAsked ? PlanWithNothingToDo(result.AlreadyDoneSentence, course, section)
                                              : Answering(result.AlreadyDoneSentence);
        if (result.PlanText != null)
            return Proposing(result.PlanText);
        return null;
    }


    private static DateOnly? ParseDate(string raw, string which)
    {
        string value = raw.Trim();
        if (value.Length == 0) return null;
        if (DateOnly.TryParse(value, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var date))
            return date;
        throw new AssistRefusal(AssistWording.UnreadableDate(raw, which));
    }

    // ---- Taking it back --------------------------------------------------

    [McpServerTool(Name = "list_recent_changes", Title = "What this conversation changed",
                   ReadOnly = true, Destructive = false)]
    [Description("List what this conversation has changed, newest first, so the teacher can see what could be " +
                 "taken back. This history is only kept while this conversation is open. Anything older lives in " +
                 "Plantoir's Backups list, which is made before a conversation's first change.")]
    public string ListRecentChanges()
    {
        var entries = workspace.History?.Entries;
        if (entries is null || entries.Count == 0)
            return "This conversation hasn’t changed anything yet.";

        var text = new StringBuilder();
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            var entry = entries[i];
            text.AppendLine($"{(i == entries.Count - 1 ? "most recent: " : "             ")}" +
                            $"{entry.When:HH:mm} — {entry.DescriptionInAList} " +
                            $"({entry.Files.Count} file{(entry.Files.Count == 1 ? "" : "s")})");
        }
        // Never a tool's name: this sentence is read by a teacher, and
        // "undo_last_change" is a thing in the code, not a thing they can say.
        text.Append("\nThe most recent one can be taken back — say “undo that”.");
        return text.ToString();
    }

    [McpServerTool(Name = "undo_last_change", Title = "Undo the last change",
                   Destructive = false, Idempotent = false)]
    [Description("TEACHERS SAY: \"undo that\", \"put it back\", \"that was wrong, revert it\", \"never mind, undo\". " +
                 "Take back the most recent change this conversation made — the fix for publishing the wrong class in " +
                 "a hurry.")]
    public CallToolResult UndoLastChange()
    {
        // The outside assistants' undo alone (#949 E10): the Section menu has
        // no Undo of its own, Edit ▸ Undo is the app's.
        string nothingToUndo = AssistWording.NothingToUndo;
        string stillAvailable = AssistWording.UndoIsStillAvailable;
        if (workspace.History is not { } history)
            return Answering(nothingToUndo);

        var result = history.Undo();
        if (result.Answer == UndoAnswer.NothingToUndo)
            return Answering(nothingToUndo);
        // #355: an undo of getting a section ready leaves its own line.
        AssistWorkspace.NoteIfItUndidAStartOfYear(result);
        // #1175: what the change left on the front page is forgotten with it.
        workspace.TheFrontPageAfterAnUndo(result);

        // Some files went back and the rest were kept, so the entry STAYS on
        // the list: a write with no new undo entry, which the menu's trail
        // reads as "took part of the last change back" (#550, the mac's #531).
        // Files an earlier press already put back are neither (#564).
        // An old website record left as it is does not hold the entry (#959).
        if (result.Answer == UndoAnswer.UndidPartly && result.Skipped.Count > 0) workspace.NoteAChangeWithNoUndoEntry();

        // What this undo left as it is: files holding the change on the list,
        // and website records that do not (#959).
        var leftAsTheyAre = new List<string>(result.Skipped);
        leftAsTheyAre.AddRange(result.LeftApart);

        // Nothing went back, because a file has been edited since. This must
        // not read like a success, and a count of files put back reads
        // exactly like one when the count is zero.
        if (result.Answer == UndoAnswer.CouldNotUndo)
        {
            string rest = "\n\n" + Listing(leftAsTheyAre);
            if (result.Skipped.Count > 0) rest += "\n\n" + stillAvailable;
            string forTheModel = AssistWording.CouldNotUndo(result.Description, leftAsTheyAre.Count) + rest;
            string forTheTeacher = AssistWording.CouldNotUndo(result.DescriptionForTheTeacher, leftAsTheyAre.Count) + rest;
            return forTheTeacher == forTheModel ? Answering(forTheModel) : Answering(forTheTeacher, forTheModel);
        }

        // The new website has been deployed since (#959, Round 42 number 13):
        // it is given up and said so, and the change came off the list, so
        // the next undo reaches the dates.
        if (result.Answer == UndoAnswer.GaveUpOnTheWebsite && result.Restored.Count == 0)
            return Answering(UndoNewWebsiteAfterRollOver.StillOnline);

        // The wordings are the contract's, not this file's. What a teacher is
        // told about an undo is one of the sentences both apps must say
        // identically — see contracts/assist-wording.json. Every file back,
        // even when this press found them all already back, is "undid".
        string Said(string description) => result.Answer switch
        {
            UndoAnswer.Undid => AssistWording.Undid(description),
            UndoAnswer.GaveUpOnTheWebsite => UndoNewWebsiteAfterRollOver.StillOnline,
            _ => AssistWording.UndidPartly(description, leftAsTheyAre.Count),
        };

        // The teacher's in the course's own noun, the model's the class form (#1031).
        string summary = Said(result.DescriptionForTheTeacher);
        var detail = new StringBuilder(Said(result.Description));
        if (result.Answer == UndoAnswer.UndidPartly)
            detail.Append("\n\n" + AssistWording.TheOnesILeftAlone + "\n").Append(Listing(leftAsTheyAre));
        if (result.Skipped.Count > 0) detail.Append("\n\n").Append(stillAvailable);
        detail.Append("\n\n").Append(AssistWording.UndoDoesNotReachTheLiveSite);
        return Answering(summary, detail.ToString());
    }

    /// <summary>The files an undo could not put back, named so they can be dealt with.</summary>
    private string Listing(IReadOnlyList<string> paths)
    {
        var lines = new List<string>();
        foreach (string path in paths.Take(MostListed)) lines.Add("  " + workspace.Relative(path));
        if (paths.Count > MostListed) lines.Add("  " + AssistWording.AndSoManyMore(paths.Count - MostListed));
        return string.Join("\n", lines);
    }

    // ---- The commonest request of all ------------------------------------

    private const string ClassDateHelp =
        "The day the class is taught, as YYYY-MM-DD. For \"tomorrow\" or \"today\", work out the date first — " +
        "the tool matches it exactly against each class's own date.";

    [McpServerTool(Name = "plan_publish_class_on", Title = "Plan publishing a day's class",
                   ReadOnly = true, Destructive = false)]
    [Description("TEACHERS SAY: \"what would publishing tomorrow's class do?\", \"show me before you put Monday up\". " +
                 "Work out what publishing the class taught on a given day would do, WITHOUT changing anything.")]
    public CallToolResult PlanPublishClassOn(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description(ClassDateHelp)] string date)
        => Guarded(() => Proposing(PlanForDay(course, section, DayFor(date), publishes: true), byItsDate: true));

    [McpServerTool(Name = "publish_class_on", Title = "Publish a day's class",
                   Destructive = false, Idempotent = true)]
    [Description("TEACHERS SAY: \"publish tomorrow's class\", \"put up Monday's lesson\", \"put Unit 2, Day 3 up\", " +
                 "\"make Friday's class visible\", \"post next class\", \"put the class live for students\". Publish " +
                 "the class taught on a given day, along with the pages it links to, then rebuild the section's " +
                 "preview.")]
    public async Task<CallToolResult> PublishClassOn(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        [Description(ClassDateHelp)] string date,
        IProgress<ProgressNotificationValue> progress,
        CancellationToken cancellation,
        [Description("False to change the pages without rebuilding the preview.")] bool preview = true)
    {
        try
        {
            var day = DayFor(date);
            var plan = PlanForDay(course, section, day, preview);
            // The teacher NAMED the day, so a class this publishes that the
            // question at Deploy would ask about is kept at that date (#475):
            // inside the publish's own step, so the record goes in only with
            // the pages (#899 W7a), or on a step of its own when they needed
            // no change.
            if (plan.NothingToDoSentence is { } already)
            {
                workspace.KeepWhatIsRightAlready(plan);
                workspace.KeepTheClassesPublishedByTheirDateOnAStepOfTheirOwn(plan);
                return await EverythingIsAsAsked(already, AskedOf(plan), course, section, preview, progress, cancellation);
            }

            var result = await workspace.Apply(plan, preview, Relay(progress), cancellation, keepingTheClassByItsDate: true);

            var text = new StringBuilder(result.Message);
            // From the page as written, never from the plan (#1175).
            if (plan.Index is { WillChange: true } index
                && string.Equals(result.FrontPageShows, index.ToClass, StringComparison.OrdinalIgnoreCase))
                text.Append($"\nThe section's front page now shows “{index.ToClass}”.");

            // The teacher named a DAY, so the day is what they are told about.
            // Which pages that turned out to mean, and what happened to the
            // section's front page, are the model's business.
            // The DAY that was settled on, never the word that was sent. A
            // caller saying "tomorrow" would otherwise be told "Published the
            // class on tomorrow", which is not a date anybody can check
            // against their timetable a week later. In the course's noun (#1027
            // review 3, M1), counting the day's classes this published (ruling
            // 223.13): the mac's publishedTheClassesOn(count:noun:).
            string ofTheDay = workspace.NounForCourse(course) == ClassNoun.Meeting
                ? AssistWording.PublishedTheClassesOnForAMeeting(result.NamedPagesChanged, DateText.Iso(day))
                : AssistWording.PublishedTheClassesOn(result.NamedPagesChanged, DateText.Iso(day));
            // An assistant that published one page names it instead (ruling
            // 321.1); the menu, where the day was chosen, still gives the day.
            if (!workspace.SpeaksFromTheMenu && result.PagesChanged is { } written)
                ofTheDay = written.Sentence(publishing: true, whenSeveral: ofTheDay);
            return WithThePagesChanged(result.PagesChanged, WithTheFrontPage(result.FrontPageStillShows, Saying(result.AnotherProgramChangedAPage, result.Succeeded
                ? Answering(ofTheDay, text.ToString())
                : Answering(text.ToString()))));
        }
        // The teacher's copy in the course's noun when it differs (#1027); the model's is the message.
        catch (AssistRefusal refusal) { return Refusing(refusal); }
        catch (OperationCanceledException) { return Answering("The publish was stopped before it finished."); }
        // A page Obsidian moved between the plan and the write, a file
        // another program holds, a permission changed (#165): every other
        // changing tool answers these through Guarded, and this one let them
        // leave the tool altogether -- a protocol error, a half-published
        // section, and no word of the copy that puts it back.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Answering(OnlyPartlyDone(course, section, null, publishing: true, error));
        }
    }

    /// <summary>
    /// Every class taught on a day, planned together (ruling 222.4).
    /// </summary>
    /// <remarks>
    /// <para><b>A relative day is understood here too.</b> Plantoir's own
    /// window settles "tomorrow" into a date before it ever reaches this
    /// server (<c>AssistCardCommand.ToJsonObject</c>), so the words arrive
    /// only from an MCP client - Claude Code, say - where nothing renames or
    /// resolves anything. The mac's runner has always forgiven whatever
    /// arrives; without this the two MCP surfaces would answer the same
    /// sentence differently. It is the same shared reader the window uses, so
    /// "monday" means one thing in this product.</para>
    ///
    /// <para>Tried BEFORE <see cref="ParseDate"/> and harmless: the reader is
    /// strict, and hands back null for anything that is not one of its words
    /// or a <c>yyyy-MM-dd</c> date.</para>
    /// </remarks>
    private DateOnly DayFor(string date) =>
        SectionScheduleSource.ReadRelativeDay(date, Today())
            ?? ParseDate(date, "date")
            ?? throw new AssistRefusal("No date was given for the class to publish.");

    private PublishPlan PlanForDay(string course, int section, DateOnly when, bool publishes)
    {
        var found = workspace.Course(course);
        int number = workspace.Section(found, section);
        // By FILE, so a title one of them shares with another page is not asked about.
        var classes = new List<string>();
        foreach (string page in workspace.ClassesOn(found, number, when))
            classes.Add(workspace.Relative(Path.GetFullPath(page)));

        return workspace.PlanPublish(course, number, classes,
            draft: false, publishes: publishes);
    }

    // ---- Acting ----------------------------------------------------------

    [McpServerTool(Name = "publish_pages", Title = "Publish pages", Destructive = false, Idempotent = true)]
    [Description("Make pages visible to students, optionally along with every page they link to, then rebuild the section preview. " +
                 "section's website. The course is backed up first, automatically. " +
                 "Only call this after plan_publish_pages and after the teacher has agreed to what it said. " +
                 "Pass every page you intend to change in ONE call: each call with preview=true rebuilds the preview again. " +
                 "This takes several minutes.")]
    public Task<CallToolResult> PublishPages(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        IProgress<ProgressNotificationValue> progress = null!,
        CancellationToken cancellation = default,
        [Description("The page titles to publish. May be empty if you give dates instead.")]
        string[]? pages = null,
        [Description("Only classes on or after this date. " + DateHelp)] string onOrAfter = "",
        [Description("Only classes strictly before this date. " + DateHelp)] string before = "",
        [Description("False to change the pages without rebuilding the preview.")] bool preview = true)
        => Act(course, section, pages, draft: false, preview, onOrAfter, before,
               progress, cancellation);

    [McpServerTool(Name = "unpublish_pages", Title = "Hide pages", Destructive = false, Idempotent = true)]
    [Description("TEACHERS SAY: \"take Unit 4, Day 5 back down\", \"students shouldn't see it yet\", \"hide that page\", " +
                 "\"I posted it by mistake\", \"make it a draft again\", \"pull that lesson\", \"un-publish it\". " +
                 "Unpublish pages, so students no longer see them, optionally along with every page they link to, then rebuild the section preview. " +
                 "section's website so they disappear from the live site. The course is backed up first, automatically. " +
                 "Only call this after plan_unpublish_pages and after the teacher has agreed to what it said. " +
                 "Pass every page you intend to change in ONE call: each call with preview=true rebuilds the preview again. " +
                 "This takes several minutes.")]
    public Task<CallToolResult> UnpublishPages(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        IProgress<ProgressNotificationValue> progress = null!,
        CancellationToken cancellation = default,
        [Description("The page titles to unpublish. May be empty if you give dates instead.")]
        string[]? pages = null,
        [Description("Only classes on or after this date. " + DateHelp)] string onOrAfter = "",
        [Description("Only classes strictly before this date. " + DateHelp)] string before = "",
        [Description("False to change the pages without rebuilding the preview.")] bool preview = true)
        => Act(course, section, pages, draft: true, preview, onOrAfter, before,
               progress, cancellation);

    // The cues cover STARTING a preview as well as refreshing one. The first
    // live request to the local assistant was "Preview the site", and with
    // every cue here assuming a preview already existed, the model matched
    // nothing — and wrote a paragraph describing a rebuild it never did.
    [McpServerTool(Name = "rebuild_preview", Title = "Rebuild the preview", Destructive = false, Idempotent = true)]
    [Description("TEACHERS SAY: \"preview the site\", \"show me the preview\", \"start the preview\", \"open the " +
                 "preview\", \"rebuild the preview\", \"refresh what I'm looking at\", \"update the preview\", \"build " +
                 "it again\". Build a section's preview and put it on screen, without changing any page.")]
    public async Task<string> RebuildPreview(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section,
        IProgress<ProgressNotificationValue> progress,
        CancellationToken cancellation)
    {
        try
        {
            var result = await workspace.RebuildPreview(course, section, Relay(progress), cancellation);
            return result.Message;
        }
        catch (AssistRefusal refusal) { return refusal.Message; }
        catch (OperationCanceledException) { return "The preview build was stopped before it finished."; }
    }

    [McpServerTool(Name = "back_up_course", Title = "Back up a course", Destructive = false, Idempotent = false)]
    [Description("Make a full copy of one course, which the teacher can restore from inside Plantoir. Do this before " +
                 "any bulk editing of a course's files — INCLUDING edits you make directly rather than through these " +
                 "tools, which nothing else backs up. Course folders are not in version control, so a copy is the only " +
                 "way back.")]
    public CallToolResult BackUpCourse(
        [Description("The course code, for example ICS3U.")] string course,
        [Description("The section number, for example 1.")] int section)
        => GuardedResult(() => AssistWording.BackedUpCourse(
            workspace.Course(course).Code,
            System.IO.Path.GetFileName(workspace.BackUp(course, section))));

    // ---- Plantoir's guides (#1243), MCP only ------------------------------

    /// <summary>The app's own copy of the guides, beside this program, where <c>AgentGuidance.Write</c> reads them too.</summary>
    internal string GuidanceFolder { get; init; } =
        System.IO.Path.Combine(AppContext.BaseDirectory, "Toolchain", "support", "agent_guidance");

    // The names are the folders under support\agent_guidance\skills, which
    // GuideToolTests holds this list equal to.
    [McpServerTool(Name = "read_guide", Title = "Read one of Plantoir's guides", ReadOnly = true, Destructive = false)]
    [Description("Read one of Plantoir's guides by its exact name. A long guide comes in parts: read every " +
                 "part before you write. The guides say how to write what a " +
                 "class website can show and what a teacher prints. Whenever you are told to read or follow a " +
                 "plantoir guide or skill, read it with this tool: you do not need to open its file. Changes " +
                 "nothing. The guides:" +
                 "\n- plantoir-app-recordings" +
                 "\n- plantoir-handouts" +
                 "\n- plantoir-math-graphs" +
                 "\n- plantoir-page-authoring" +
                 "\n- plantoir-printing" +
                 "\n- plantoir-quizzes" +
                 "\n- plantoir-runnable-code" +
                 "\n- plantoir-test-authoring" +
                 "\n- plantoir-unit-planning")]
    public CallToolResult ReadGuide(
        [Description("The guide's exact name, for example plantoir-page-authoring.")] string guide,
        [Description("Which part of a long guide, counting from 1. Leave it out for the first.")] int part = 1)
        => Answering(AssistGuides.Answer(guide, part, GuidanceFolder));

    // ---- Handouts and vocabulary sets (#1254), MCP only --------------------
    //
    // Neither touches a course, so neither backs one up or makes a step to undo.

    /// <summary>What makes a PDF, or a picture of its page: a test's own, or the real one.</summary>
    internal AssistMaterialsMaker Materials { get; init; } = new(new AssistMaterialsProgram());

    private const string MaterialsFolderHelp =
        "The folder the file is in, outside every course: the course's folder for materials, by its name " +
        "when it is in the working folder, or by its whole path.";

    [McpServerTool(Name = "typeset_pdf", Title = "Make a PDF from a .tex file", Destructive = false, Idempotent = true)]
    [Description("Make a .tex file into a PDF, put beside it with the same name; a PDF already there is replaced. " +
                 "For handouts, quizzes and vocabulary sets the teacher prints, never for a page of a website. " +
                 "Everything needed is in Plantoir, so install nothing: Tectonic (LaTeX with XeTeX), Pygments for " +
                 "the minted package, Latin Modern, and the fonts Noto Sans, Noto Sans SC, Noto Sans TC, Noto " +
                 "Sans JP and Noto Sans KR. The folder must be outside every course. A file the .tex file reads " +
                 "must be in the same folder or a folder inside it. Says " +
                 "how many pages it made, and what Tectonic warned about or stopped at. The first time can take " +
                 "several minutes.")]
    public async Task<CallToolResult> TypesetPdf(
        [Description(MaterialsFolderHelp)] string folder,
        [Description("The .tex file's name in that folder, or its path inside it.")] string file,
        CancellationToken cancellation)
    {
        if (AssistMaterials.ReasonNotToWrite(folder, file, workspace.FolderPath) is { } reason) return Answering(reason);
        return Answering(await Materials.MakePdf(
            AssistMaterials.WholePath(folder, workspace.FolderPath), file, cancellation));
    }

    // `page` arrives a whole number whatever was sent: MissingArguments.
    [McpServerTool(Name = "picture_of_pdf_page", Title = "Look at a page of a PDF", ReadOnly = true, Destructive = false)]
    [Description("Make a picture of one page of a PDF and say where the picture is, so you can open it and look " +
                 "at the page. Look at every page you made with typeset_pdf before you say it is done. Changes " +
                 "nothing in the folder.")]
    public async Task<CallToolResult> PictureOfPdfPage(
        [Description(MaterialsFolderHelp)] string folder,
        [Description("The PDF's name in that folder, or its path inside it.")] string file,
        [Description("Which page, counting from 1.")] int page,
        CancellationToken cancellation)
        => Answering(await Materials.MakePicture(
            AssistMaterials.WholePath(folder, workspace.FolderPath), file, page, cancellation));

    // ---- The How I Teach page (#340, mac #209), MCP only -----------------
    //
    // The local model is never shown these: a small router drafting a
    // teacher's pedagogy is the wrong job for it, and a prompt change would
    // owe a routing re-measurement (howITeachPage.tools.surface).

    [McpServerTool(Name = "read_how_i_teach", Title = "Read the How I Teach page", ReadOnly = true, Destructive = false)]
    [Description("Read the teacher's How I Teach page for a course: their own account of how the course is taught. " +
                 "Read it before drafting or revising any page in the course, and keep to it. If there is none yet, " +
                 "it says how to offer to draft one. Changes nothing.")]
    public CallToolResult ReadHowITeach(
        [Description("The course code, for example ICS3U.")] string course)
        => GuardedResult(() => workspace.ReadHowITeach(course));

    [McpServerTool(Name = "plan_write_how_i_teach", Title = "Plan saving the How I Teach page",
                   ReadOnly = true, Destructive = false)]
    [Description("Shows where the teacher's How I Teach page would be saved and whether it replaces one they " +
                 "already have, changing nothing. Use it before write_how_i_teach, and show the teacher the whole text.")]
    public CallToolResult PlanWriteHowITeach(
        [Description("The course code, for example ICS3U.")] string course,
        [Description(HowITeachTextHelp)] string text,
        [Description(HowITeachReplacingHelp)] string replacing = "")
        // MARKED, so the window would offer Go if anything ever gated on it.
        => Guarded(() => Proposing(workspace.PlanWriteHowITeach(course, text, replacing)));

    [McpServerTool(Name = "write_how_i_teach", Title = "Save the How I Teach page", Destructive = false, Idempotent = false)]
    [Description("Save the teacher's How I Teach page for a course, once they have read the whole text and agreed. " +
                 "Call plan_write_how_i_teach FIRST. The course is backed up first, and the page is never put on the website.")]
    public CallToolResult WriteHowITeach(
        [Description("The course code, for example ICS3U.")] string course,
        [Description(HowITeachTextHelp)] string text,
        [Description(HowITeachReplacingHelp)] string replacing = "")
        => Guarded(() =>
        {
            var result = workspace.WriteHowITeach(course, text, replacing);
            return Answering(result.Message,
                result.BackupPath is null ? result.Message : result.Message + "\n\n" + AssistWorkspace.BackedUpNote);
        });

    private const string HowITeachTextHelp =
        "The whole page, in Markdown, as the teacher agreed to it — words only, with no --- settings block at the top.";

    private const string HowITeachReplacingHelp =
        "Only when replacing a page the teacher already has: the mark plan_write_how_i_teach gave for it, passed " +
        "only after the teacher agreed to replace their page. Leave empty for a new page.";

    // ---- Shared ----------------------------------------------------------

    /// <summary>
    /// After every call, in the request filter every client meets: on the
    /// Section menu's server only (#489), sent in <c>_meta</c> as
    /// <see cref="AssistWorkspace.ChangesToUndoKey"/>, how many changes the
    /// server's list holds, and <see cref="AssistWorkspace.ChangedKey"/>,
    /// whether this call changed anything at all, for the window's trail line.
    /// </summary>
    /// <param name="isAChange">False for a call that takes no turn (<see cref="ChangesInTurn.WaitsItsTurn"/>): it changed nothing, and leaves alone what a change beside it has noted (#1096).</param>
    public static CallToolResult AfterCall(AssistWorkspace workspace, UndoHistory.Entry? topBefore, CallToolResult result,
                                           bool isAChange = true)
    {
        // Read for every client, so the no-undo-entry note never outlives its
        // call; already taken when the change gave its turn back before a build.
        bool changed = isAChange
            && (workspace.TurnOfTheCall?.ChangedAnything ?? workspace.TakeWhetherTheCallChangedAnything(topBefore));
        if (!workspace.SpeaksFromTheMenu) return result;
        result.Meta ??= new JsonObject();
        result.Meta[AssistWorkspace.ChangesToUndoKey] = workspace.History?.Entries.Count ?? 0;
        result.Meta[AssistWorkspace.ChangedKey] = changed;
        if (workspace.TakeTheCopyTheAppIsToRemove() is { } replaced) result.Meta[AssistToolAnswer.ReplacedCopyKey] = replaced;
        return result;
    }

    private async Task<CallToolResult> Act(string course, int section, string[]? pages,
                                           bool draft, bool preview, string onOrAfter, string before,
                                           IProgress<ProgressNotificationValue> progress,
                                           CancellationToken cancellation)
    {
        try
        {
            if (await WholeUnitRequested(course, section, pages, publishing: !draft, preview, progress, cancellation) is { } whole)
                return whole;

            var plan = workspace.PlanPublish(
                course, section, pages ?? Array.Empty<string>(), draft, publishes: !draft,
                ParseDate(onOrAfter, "onOrAfter"), ParseDate(before, "before"));

            // Four words, when four words are the whole answer.
            if (plan.NothingToDoSentence is { } already)
            {
                workspace.KeepWhatIsRightAlready(plan);
                return await EverythingIsAsAsked(already, AskedOf(plan), course, section, preview, progress, cancellation);
            }
            // The teacher's copy in the course's noun, as every publish plan's (#556).
            if (plan.ChangesNothing && !preview)
            {
                workspace.KeepWhatIsRightAlready(plan);
                return Answering(plan.Describe(workspace.NounForCourse(plan.CourseCode)), plan.Describe());
            }

            var result = await workspace.Apply(plan, preview, Relay(progress), cancellation);
            return WithTheStepMade(result.StepMade, result.PagesMoved, WithThePagesChanged(result.PagesChanged, WithTheFrontPage(result.FrontPageStillShows, Saying(result.AnotherProgramChangedAPage, result.Succeeded
                ? Answering(WhatWasDone(plan, result), result.Message)
                : Answering(result.Message)))));
        }
        // The teacher's copy in the course's noun when it differs (#1027); the model's is the message.
        catch (AssistRefusal refusal) { return Refusing(refusal); }
        catch (OperationCanceledException) { return Answering("The publish was stopped before it finished."); }
        // A page Obsidian moved between the plan and the write, a file
        // another program holds, a permission changed (#165): every other
        // changing tool answers these through Guarded, and this one let them
        // leave the tool altogether -- a protocol error, a half-published
        // section, and no word of the copy that puts it back.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Answering(OnlyPartlyDone(course, section, pages, publishing: !draft, error));
        }
    }

    /// <summary>
    /// The teacher's answer to a publish or a hide. The menu, whose table came
    /// before Go, counts what the plan listed, which is the number just agreed
    /// to. An assistant names the one page written, or counts them over the
    /// table (ruling 304.11), and then names the ones left as they were, as
    /// the Mac does.
    /// </summary>
    private string WhatWasDone(PublishPlan plan, AssistResult result)
    {
        if (workspace.SpeaksFromTheMenu)
        {
            int changing = plan.Changing.Count();
            return plan.Hiding ? AssistWording.PagesAreNowHidden(changing) : AssistWording.PagesArePublished(changing);
        }
        if (result.PagesChanged is not { Rows.Count: > 0 } pages) return result.LeftAsTheyWere ?? result.Message;
        string done = pages.Sentence(publishing: !plan.Hiding);
        return result.LeftAsTheyWere is { } leftAsTheyWere ? $"{done} {leftAsTheyWere}" : done;
    }

    /// <summary>The answer with the pages it changed (<see cref="AssistToolAnswer.ChangedPagesKey"/>), when more than one, for an assistant only.</summary>
    private CallToolResult WithThePagesChanged(AssistChangedPages? pages, CallToolResult answer)
    {
        if (pages is not { RowsToShow.Count: > 0 } || workspace.SpeaksFromTheMenu) return answer;
        JsonObject meta = answer.Meta ??= new JsonObject();
        meta[AssistToolAnswer.ChangedPagesKey] = pages.ToJson();
        return answer;
    }

    /// <summary>
    /// What a publish (marking pages) that stopped part way says (#165; the
    /// contract's words since #436, mac #412: <c>wording.publishStoppedPartWay</c>).
    /// <c>{what}</c> is "Unit 4" when one unit was asked for, else "the pages
    /// you named".
    /// </summary>
    /// <remarks>
    /// The pointer to the conversation's copy (<c>wording.restoreSectionPutsItBack</c>)
    /// is said ONLY to Plantoir's own assistant window, which has the Restore
    /// Section button — never to an outside assistant, which has no such
    /// button to point at (director's ruling, as the mac does). The undo entry
    /// is abandoned on a throw, so in the window that copy is what puts it back.
    /// </remarks>
    private string OnlyPartlyDone(string course, int section, string[]? pages, bool publishing, Exception error)
    {
        string? unitWord = null;
        int? unit = null;
        if (pages is { Length: 1 })
        {
            try
            {
                unitWord = workspace.UnitWordForCourse(course);
            }
            catch { /* the unit word is a nicety; the sentence stands without it */ }
            if (unitWord is not null) unit = PublishPlan.UnitNamed(pages[0], workspace.NamingForCourse(course));
        }
        string what = unit is { } number ? $"{unitWord} {number}" : "the pages you named";
        // One composition for every change that stopped part way, the re-date
        // included since #550 (the way back per surface is decided there).
        return workspace.StoppedPartWay(what, error, section);
    }

    private async Task<CallToolResult?> WholeUnitRequested(
        string course, int section, string[]? pages, bool publishing, bool preview,
        IProgress<ProgressNotificationValue> progress, CancellationToken cancellation)
    {
        if (pages == null || pages.Length != 1) return null;
        int? unit = PublishPlan.UnitNamed(pages[0], workspace.NamingForCourse(course));
        if (unit == null) return null;

        var result = await workspace.ApplyWholeUnit(course, section, unit.Value, publishing, preview,
                                                    Relay(progress), cancellation);
        if (result.EverythingWasAsAsked is { } asked)
            return await EverythingIsAsAsked(result.Message, asked, course, section, preview, progress, cancellation);
        return WithThePagesChanged(result.PagesChanged, WithTheFrontPage(result.FrontPageStillShows, Saying(result.AnotherProgramChangedAPage, result.Succeeded
            ? Answering(result.Message, result.Message)
            : Answering(result.Message))));
    }

    /// <summary>The answer with the number of the step made (<see cref="AssistToolAnswer.StepMadeKey"/>) and how many pages it moved, for the menu only.</summary>
    private CallToolResult WithTheStepMade(long? seq, int pagesMoved, CallToolResult answer)
    {
        if (seq is { } made && workspace.SpeaksFromTheMenu)
        {
            JsonObject meta = answer.Meta ??= new JsonObject();
            meta[AssistToolAnswer.StepMadeKey] = made;
            meta[AssistToolAnswer.PagesMovedKey] = pagesMoved;
        }
        return answer;
    }

    // ---- A front page that could not follow (#1175) -----------------------

    /// <summary>
    /// The answer with the front page that could not follow the change: to
    /// the menu as facts, for the dialog; to an assistant as sentences under
    /// everything the answer says of the pages, what
    /// <see cref="Saying"/> adds included, to the model and the teacher alike.
    /// </summary>
    private CallToolResult WithTheFrontPage(FrontPageStillShows? behind, CallToolResult answer)
    {
        if (behind is null) return answer;
        JsonObject meta = answer.Meta ??= new JsonObject();
        if (workspace.SpeaksFromTheMenu)
        {
            meta[AssistToolAnswer.FrontPageStillShowsKey] = behind.ToJson();
            return answer;
        }
        behind.NoteThatItIsSaid();
        if (meta[AssistToolAnswer.TeacherSummaryKey]?.GetValue<string>() is { } summary)
            meta[AssistToolAnswer.TeacherSummaryKey] = FrontPageStillShows.Under(summary, behind);
        if (answer.Content.Count > 0 && answer.Content[0] is TextContentBlock said)
            answer.Content[0] = new TextContentBlock { Text = FrontPageStillShows.Under(said.Text, behind) };
        return answer;
    }

    /// <summary>What an assistant says of a front page left behind, with its line on the activity record.</summary>
    private static string ToldToAnAssistant(FrontPageStillShows behind)
    {
        behind.NoteThatItIsSaid();
        return behind.AsSentences;
    }

    /// <summary>What a plan with nothing to do was asked for.</summary>
    private static FrontPageStillShows.After AskedOf(PublishPlan plan) =>
        FrontPageStillShows.After.PublishedOrHid(hidden: !plan.Publishes, plan.Named.Select(page => page.Title).ToList());

    /// <summary>
    /// The answer when every page is as asked: <paramref name="already"/>,
    /// unless this conversation's front page was refused earlier and still
    /// cannot be written. When it can, it is written and nothing else is, and
    /// the class it now shows is the whole answer (ruling 227.3). A
    /// front page that was never refused is not touched, whatever class it shows.
    /// </summary>
    private async Task<CallToolResult> EverythingIsAsAsked(string already, FrontPageStillShows.After asked, string course, int section,
                                                           bool preview, IProgress<ProgressNotificationValue> progress,
                                                           CancellationToken cancellation)
    {
        FrontPageTry tried = workspace.TryTheFrontPageWhenAskedAgain(course, section, asked);
        if (tried.StillBehind is { } behind)
            return workspace.SpeaksFromTheMenu ? WithTheFrontPage(behind, Answering(already)) : Answering(ToldToAnAssistant(behind));
        string said = tried.AsSentences ?? already;
        if (tried.Written && preview
            && await workspace.BuildThePreviewAfterTheFrontPage(course, section, Relay(progress), cancellation) is { } note)
            return Answering(said, $"{said} {note}");
        return Answering(said);
    }

    /// <summary>
    /// A plan for pages that are all as asked. A plan changes nothing, so
    /// after a front page was refused in this conversation it says what the
    /// front page would show, with no table (ruling 227.4), and is agreed to
    /// like any other; the change then writes the front page alone. From
    /// the menu only Publish Class for a Date does so, which the contract
    /// names. Any other says "already", and the section's next preview or
    /// deploy puts the front page right (ruling 227.5).
    /// </summary>
    private CallToolResult PlanWithNothingToDo(string already, string course, int section, bool byItsDate = false) =>
        (byItsDate || !workspace.SpeaksFromTheMenu) && workspace.PlanForTheFrontPageOnly(course, section) is { } wouldShow
            ? Proposing(wouldShow)
            : Answering(already);

    /// <summary>
    /// Forwards the launchers' own milestone lines as MCP progress. The
    /// toolchain already narrates in plain words, so the assistant reports the
    /// toolchain's wording rather than a paraphrase of it.
    /// </summary>
    private static IProgress<string> Relay(IProgress<ProgressNotificationValue> progress)
    {
        int step = 0;
        return new Progress<string>(message =>
            progress.Report(new ProgressNotificationValue
            {
                Progress = Math.Min(++step, 99),
                Total = 100,
                Message = message,
            }));
    }

    /// <summary>
    /// A refusal is an answer, not a crash: it comes back as ordinary text so
    /// the assistant reads the reason to the teacher and can correct itself.
    /// </summary>
    private static string Guarded(Func<string> work)
    {
        try { return work(); }
        catch (AssistRefusal refusal) { return refusal.Message; }
        catch (Plantoir.Core.Models.OutsideWorkspaceException refusal) { return refusal.Message; }
        catch (IOException error) { return $"That couldn’t be read: {error.Message}"; }
        catch (UnauthorizedAccessException) { return "Plantoir doesn’t have permission to read that."; }
    }

    // ---- Two audiences ---------------------------------------------------

    /// <summary>
    /// An answer whose two audiences want different lengths.
    ///
    /// <paramref name="summary"/> is the ONE LINE the teacher reads in the
    /// chat; <paramref name="detail"/> is what the model is handed, at
    /// whatever length the question needs. The text content of the result is
    /// the detail and only the detail, so Claude Code — which reads it and
    /// writes its own summary — sees exactly what it saw before any of this
    /// existed. The teacher's line rides in <c>_meta</c>, which every other
    /// client ignores.
    ///
    /// This is <c>AssistToolOutcome</c> from the mac, ported. Its absence is
    /// why "read Unit 2, Day 3" used to put a whole page of Markdown in a
    /// teacher's chat window: one string cannot be short for a person and
    /// complete for a model at the same time.
    /// </summary>
    private CallToolResult Answering(string summary, string detail) => CarryingTheConversationBackup(new()
    {
        Content = [new TextContentBlock { Text = detail }],
        Meta = new JsonObject { [AssistToolAnswer.TeacherSummaryKey] = summary },
    });

    /// <summary>
    /// An answer that is the same words to both — every refusal, and every
    /// tool whose whole reply is already one sentence. No <c>_meta</c> is
    /// sent, and the client reads that absence as "show what you were given".
    /// </summary>
    private CallToolResult Answering(string both) => CarryingTheConversationBackup(new()
    {
        Content = [new TextContentBlock { Text = both }],
    });

    /// <summary>
    /// The answer with what it owes about another program that saved the same
    /// page (ruling 223.7): to the menu as facts, for a message of its own;
    /// to an assistant, which has none, as sentences after its own
    /// (<c>whenAnotherProgramChangedAPage.asSentences</c>).
    /// </summary>
    private CallToolResult Saying(AnotherProgramChangedAPage? raced, CallToolResult answer)
    {
        if (raced is null) return answer;
        JsonObject meta = answer.Meta ??= new JsonObject();
        if (workspace.SpeaksFromTheMenu)
        {
            meta[AssistToolAnswer.AnotherProgramChangedAPageKey] = raced.ToJson();
            return answer;
        }
        if (meta[AssistToolAnswer.TeacherSummaryKey]?.GetValue<string>() is { } summary)
            meta[AssistToolAnswer.TeacherSummaryKey] = summary + " " + raced.AsSentences;
        if (answer.Content.Count > 0 && answer.Content[0] is TextContentBlock said)
            answer.Content[0] = new TextContentBlock { Text = said.Text + " " + raced.AsSentences };
        return answer;
    }

    /// <summary>
    /// A refusal as an answer: the teacher's copy in the course's noun when it
    /// differs (#1027), the model's the message; and, from the menu's server,
    /// the facts of a copy that could not be saved first (#1043).
    /// </summary>
    private CallToolResult Refusing(AssistRefusal refusal)
    {
        CallToolResult answer = refusal.ForTheTeacher != refusal.Message
            ? Answering(refusal.ForTheTeacher, refusal.Message) : Answering(refusal.Message);
        if (workspace.SpeaksFromTheMenu && refusal.BackupStopped is { } stopped)
            (answer.Meta ??= new JsonObject())[AssistToolAnswer.BackupStoppedKey] = stopped.ToJson();
        if (workspace.SpeaksFromTheMenu && refusal.SaveStopped is { } save)
            (answer.Meta ??= new JsonObject())[AssistToolAnswer.SaveStoppedKey] = save.ToJson();
        if (workspace.ServesTheLocalWindow && refusal.LeftPartWay is { } left)
            (answer.Meta ??= new JsonObject())[AssistToolAnswer.LeftPartWayKey] = left.ToJson();
        return answer;
    }

    /// <summary>
    /// Every answer after this conversation's first change names the copy
    /// saved before it, under <see cref="AssistToolAnswer.ConversationBackupKey"/>.
    /// Stamped by the two <c>Answering</c> builders and both <c>Proposing</c>
    /// ones — the ONLY ways an answer is made here — rather than by
    /// <c>Guarded</c>, because five tools (publish, whole-unit, publish-on,
    /// re-date, roll-over's helpers) build their answers from their own
    /// try/catch and never pass through it; a first draft stamped in
    /// <c>Guarded</c> and the banner never appeared for a publish. The window
    /// reads it to offer "Restore Section N…"; a refusal carries it too,
    /// because the copy exists whether or not this call changed anything, and
    /// Claude Code ignores <c>_meta</c> it does not know.
    /// </summary>
    private CallToolResult CarryingTheConversationBackup(CallToolResult result)
    {
        if (workspace.ConversationBackupPath is not { } backup) return result;
        result.Meta ??= new JsonObject();
        result.Meta[AssistToolAnswer.ConversationBackupKey] = backup;
        return result;
    }

    /// <summary>
    /// A WRITE tool that answers in one string. Wrapped into a result here
    /// rather than left to the SDK, so the conversation's backup can ride in
    /// <c>_meta</c> on its answer -- a string return has no <c>_meta</c>.
    /// </summary>
    private CallToolResult GuardedResult(Func<string> work) => Guarded(() => Answering(work()));

    /// <summary><see cref="Guarded(Func{string})"/>, for a tool that answers in two halves.</summary>
    private CallToolResult Guarded(Func<CallToolResult> work)
    {
        try { return work(); }
        // The teacher's copy in the course's noun when it differs (#1027); the model's is the message.
        catch (AssistRefusal refusal) { return Refusing(refusal); }
        catch (Plantoir.Core.Models.OutsideWorkspaceException refusal) { return Answering(refusal.Message); }
        // A copy the store refused (#912 W13b): its own sentence, which names no file and no system words.
        catch (Plantoir.Core.SharedMedia.SharedMediaProblem refused) { return Answering(refused.Message); }
        catch (IOException error) { return Answering($"That couldn’t be read: {error.Message}"); }
        catch (UnauthorizedAccessException) { return Answering("Plantoir doesn’t have permission to read that."); }
    }

    /// <summary>
    /// The plan itself lists every page it would touch, with the key and the
    /// transition; this only adds the standing instruction. Rendering the list
    /// here as well is how two counts drifted apart in the first place — one
    /// description of the plan, in one place.
    ///
    /// The instruction is addressed to whatever is reading a plan on a surface
    /// with NO Go and Cancel of its own — which means Claude Code, and never
    /// the teacher. Plantoir's own window puts the two buttons under the plan,
    /// so a teacher who read "Show this to the teacher and ask before going
    /// ahead" was being addressed as though they were the model, about
    /// machinery, directly above the asking it described.
    ///
    /// <para>From the Section menu's server only, a plan also carries its
    /// table in <c>_meta</c> (#548, <see cref="AssistToolAnswer.PlanTableKey"/>)
    /// — beside the card, never instead of it, and never in the text content,
    /// so the model's bytes do not move. The two answers above are not plans
    /// and carry none.</para>
    /// </summary>
    private CallToolResult Proposing(PublishPlan plan, bool byItsDate = false)
    {
        if (plan.NothingToDoSentence is { } already)
        {
            workspace.KeepWhatIsRightAlready(plan);
            return PlanWithNothingToDo(already, plan.CourseCode, plan.SectionNumber, byItsDate);
        }
        // The teacher's copy in the course's noun (#556, the mac's
        // AssistToolRunner.swift 1007-1010, 1132-1135 and 1173-1176): a club's
        // card says "meeting" for a linked class left alone or kept, while the
        // text content — what the model and Claude Code read — stays the class
        // form byte for byte (ClubNounTests). The answer below can carry the
        // left-alone line too, so it has both copies as well.
        string card = plan.Describe(workspace.NounForCourse(plan.CourseCode));
        if (plan.ChangesNothing && plan.UnknownNames.Count > 0) return Answering(card, plan.Describe());
        var proposal = Proposing(plan.Describe(), card);
        if (workspace.SpeaksFromTheMenu)
            proposal.Meta![AssistToolAnswer.PlanTableKey] = workspace.Tabulate(plan).ToJson();
        return proposal;
    }


    /// <summary>
    /// A PLAN: what WOULD happen, and nothing done yet.
    ///
    /// The plan itself is written for the teacher, because the teacher is who
    /// decides — so it is the summary as well as the body of the detail. Only
    /// the instruction to ask is added on the way out, and the answer is
    /// MARKED as a plan so the window knows to put Go and Cancel under it.
    ///
    /// A <c>plan_</c> tool that REFUSED does not come through here, and that
    /// is exactly what the mark is for: a refusal is an answer, not a
    /// proposal, and "Shall I go ahead?" under an explanation of why nothing
    /// can be done invites a teacher to approve a dead end. The mac transcript
    /// that produced this rule shows them declining one four times in a row.
    /// </summary>
    private CallToolResult Proposing(string plan) => CarryingTheConversationBackup(new()
    {
        Content = [new TextContentBlock { Text = plan + "\n\n" + AskBeforeGoingAhead }],
        Meta = new JsonObject
        {
            [AssistToolAnswer.TeacherSummaryKey] = plan,
            [AssistToolAnswer.IsPlanKey] = true,
        },
    });

    /// <summary>
    /// A PLAN whose teacher's card differs from the model's copy — a club's
    /// "meeting" card (#274). The text content, which the model and Claude Code
    /// read, is the class form byte for byte; the teacher's card travels only in
    /// <c>_meta</c>, which the window shows and never forwards to the model.
    /// </summary>
    private CallToolResult Proposing(string forModel, string forTeacher) => CarryingTheConversationBackup(new()
    {
        Content = [new TextContentBlock { Text = forModel + "\n\n" + AskBeforeGoingAhead }],
        Meta = new JsonObject
        {
            [AssistToolAnswer.TeacherSummaryKey] = forTeacher,
            [AssistToolAnswer.IsPlanKey] = true,
        },
    });

    /// <summary>Said to a caller that has no Go and Cancel of its own. Never to a teacher.</summary>
    internal const string AskBeforeGoingAhead = AssistWording.AskBeforeGoingAhead;
}
