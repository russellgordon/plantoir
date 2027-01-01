using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// "meeting" in a club (#274, mac #267): the TEACHER's card says meeting, the
/// MODEL's copy never does. The mac's
/// <c>ClubNounTests.testTheNounNeverReachesWhatTheModelReads</c> flips
/// <c>class_noun</c> on one club and requires every plan's model copy to be
/// byte-identical; this is the same test over plantoir-mcp's tools, reading
/// the TEXT content (what the model and Claude Code read) apart from the
/// <c>_meta</c> teacher summary (what the window shows).
/// </summary>
public sealed class ClubNounTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("club-noun").FullName;

    /// <summary>The workspace the last <see cref="Club"/> made.</summary>
    private AssistWorkspace? _workspace;

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private PlantoirTools Club(string? noun)
    {
        var classes = new JsonArray(
            new JsonObject { ["title"] = "Week 1", ["date"] = "2025-09-18" },
            new JsonObject { ["title"] = "Week 2", ["date"] = "2025-09-25" },
            new JsonObject { ["title"] = "Week 3", ["date"] = "2025-10-02" });
        var dates = Enumerable.Range(0, 10).Select(week => new DateOnly(2025, 9, 18).AddDays(7 * week)).ToList();
        foreach (var entry in Directory.EnumerateFileSystemEntries(_folder))
        {
            if (Directory.Exists(entry)) Directory.Delete(entry, true); else File.Delete(entry);
        }
        var workspace = ClassPlanningContractTests.ScratchCourse(_folder, new ClassPageNaming("Week", ClassPageScheme.Numbered),
                                                                 classes, dates);
        string config = Path.Combine(_folder, "courses", "ICS3U", "course_config.json");
        string text = File.ReadAllText(config);
        text = noun is null
            ? text.Replace("\"class_noun\": \"meeting\"", "\"class_noun_unused\": \"x\"")
            : text.Replace("\"class_noun\": \"meeting\"", $"\"class_noun\": \"{noun}\"");
        File.WriteAllText(config, text);
        _workspace = workspace;
        return new PlantoirTools(workspace);
    }

    private static string ModelCopy(CallToolResult result) =>
        string.Join("\n", result.Content.OfType<TextContentBlock>().Select(block => block.Text));

    private static string TeacherCopy(CallToolResult result) =>
        result.Meta?[AssistToolAnswer.TeacherSummaryKey]?.GetValue<string>() ?? ModelCopy(result);

    /// <summary>
    /// Week 1 linking to Week 2, both hidden or both visible, written over the
    /// scratch club AFTER <see cref="Club"/> made it — kept out of
    /// <see cref="Club"/> itself so the other plans run on the plain fixture
    /// (#556). A hidden Week 2 is a linked class a publish LEAVES ALONE; a
    /// visible one is a linked class an unpublish KEEPS, "a class of its own".
    /// </summary>
    private PlantoirTools Linked(PlantoirTools tools, bool visible)
    {
        string classes = Path.Combine(_folder, "courses", "ICS3U", "section1", "All Classes");
        string publish = visible ? "true" : "false";
        File.WriteAllText(Path.Combine(classes, "Week 1.md"),
            $"---\ntitle: Week 1\npublish: {publish}\ncreated: 2025-09-18T07:00:00.000-0400\n---\n\nToday: [[Week 2]]\n");
        File.WriteAllText(Path.Combine(classes, "Week 2.md"),
            $"---\ntitle: Week 2\npublish: {publish}\ncreated: 2025-09-25T07:00:00.000-0400\n---\n\nWeek 2\n");
        return tools;
    }

    private IEnumerable<(string What, Func<PlantoirTools, CallToolResult> Call)> Plans() => new (string, Func<PlantoirTools, CallToolResult>)[]
    {
        ("make room", tools => tools.PlanMakeRoomForClasses("ICS3U", 1, 1, 2)),
        ("next page", tools => tools.PlanAddNextClass("ICS3U", 1)),
        ("duplicate", tools => tools.PlanAddNextClass("ICS3U", 1, duplicate: "Week 1")),
        ("add pages", tools => tools.PlanAddClasses("ICS3U", 1, 1, 2)),
        ("start of year", tools => tools.PlanPrepareForStartOfYear("ICS3U", 1)),
        // #556: the three publish plans, each over a linked class.
        ("publish pages", tools => Linked(tools, visible: false).PlanPublishPages("ICS3U", 1, new[] { "Week 1" })),
        ("unpublish pages", tools => Linked(tools, visible: true).PlanUnpublishPages("ICS3U", 1, new[] { "Week 1" })),
        ("publish the class on", tools => Linked(tools, visible: false).PlanPublishClassOn("ICS3U", 1, "2025-09-18")),
        ("nothing changes, a name unknown",
         tools => Linked(tools, visible: true).PlanPublishPages("ICS3U", 1, new[] { "Week 2", "Week 99" })),
        // ...and the write itself with preview=false, which answers the same way and writes nothing.
        ("publish, nothing changes, no preview",
         tools => Linked(tools, visible: true).PublishPages("ICS3U", 1, pages: new[] { "Week 2", "Week 99" }, preview: false)
                      .GetAwaiter().GetResult()),
    };

    [Fact]
    public void TheNounNeverReachesWhatTheModelReads()
    {
        foreach (var (what, call) in Plans())
        {
            string asAClass = ModelCopy(call(Club(null)));
            var meeting = call(Club("meeting"));
            Assert.Equal(asAClass, ModelCopy(meeting));
            Assert.DoesNotContain("meeting", ModelCopy(meeting), StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Two meetings on one day (ruling 222.4), the first linking to the second
    /// and to a hidden third: the card lists both, leaves only the third as it
    /// is, and never says class to the club's teacher. The answer is the
    /// club's own. MUST FAIL with the third said in the class form.
    /// </summary>
    [Fact]
    public async Task TwoMeetingsOnOneDayAreBothPlannedInTheClubsWord()
    {
        var tools = Club("meeting");
        string meetings = Path.Combine(_folder, "courses", "ICS3U", "section1", "All Classes");
        void Meeting(string title, string date, string body) => File.WriteAllText(Path.Combine(meetings, title + ".md"),
            $"---\ntitle: {title}\npublish: false\ncreated: {date}T07:00:00.000-0400\n---\n\n{body}\n");
        Meeting("Week 1", "2025-09-18", "Today: [[Week 2]] and [[Week 3]]");
        Meeting("Week 2", "2025-09-18", "Later that day");
        Meeting("Week 3", "2025-10-02", "Next");

        var plan = tools.PlanPublishClassOn("ICS3U", 1, "2025-09-18");

        Assert.True(plan.Meta?[AssistToolAnswer.IsPlanKey]?.GetValue<bool>());
        Assert.Contains("“Week 1” ", TeacherCopy(plan));
        Assert.Contains("“Week 2” ", TeacherCopy(plan));
        Assert.Contains(AssistWording.LinkedClassWasLeftAloneForAMeeting(new[] { "Week 3" }), TeacherCopy(plan));
        Assert.DoesNotMatch(SaysClass, TeacherCopy(plan));

        var published = await tools.PublishClassOn("ICS3U", 1, "2025-09-18",
            new Progress<ModelContextProtocol.ProgressNotificationValue>(_ => { }), default, preview: false);

        // How many, in the club's word (ruling 223.13).
        Assert.Equal("Published the 2 meetings on 2025-09-18.", TeacherCopy(published));
        Assert.Contains("publish: true", File.ReadAllText(Path.Combine(meetings, "Week 1.md")));
        Assert.Contains("publish: true", File.ReadAllText(Path.Combine(meetings, "Week 2.md")));
        Assert.Contains("publish: false", File.ReadAllText(Path.Combine(meetings, "Week 3.md")));
    }

    /// <summary>
    /// #1031: the dates read back and recorded, and a day with no page, in a
    /// club's own word on the teacher's copy; the model's is the ordinary
    /// course's, byte for byte.
    /// </summary>
    [Fact]
    public void AClubsDatesAreReadBackInItsOwnWord()
    {
        var calls = new (string What, Func<PlantoirTools, CallToolResult> Call)[]
        {
            ("the dates read back", tools => tools.ReadRememberedTimetable("ICS3U", 1)),
            ("the dates to change", tools => tools.ReadRememberedTimetable("ICS3U", 1, revise: "yes")),
            ("a plan to record", tools => tools.PlanRememberTimetable("ICS3U", 1, "2026-09-10; 2026-09-17")),
            ("a year that cannot be", tools => tools.PlanRememberTimetable("ICS3U", 1, "2569-09-10")),
            ("recorded", tools => tools.RememberTimetable("ICS3U", 1, "2026-09-10; 2026-09-17")),
            ("a day with no page", tools => tools.PlanPublishClassOn("ICS3U", 1, "2025-09-19")),
        };
        foreach (var (what, call) in calls)
        {
            CallToolResult asAClass = call(Club(null));
            CallToolResult inAClub = call(Club("meeting"));
            Assert.True(ModelCopy(asAClass) == ModelCopy(inAClub), what);
            Assert.True(TeacherCopy(asAClass) == ModelCopy(asAClass).Replace("\n\n" + PlantoirTools.AskBeforeGoingAhead, ""), what);
            Assert.DoesNotMatch(@"\b[Cc]lass(es)?\b", TeacherCopy(inAClub));
            Assert.Contains("meeting", TeacherCopy(inAClub));
        }
    }

    private static JsonObject Wording => ContractLoader.LoadJson("assist-wording.json")["wording"]!.AsObject();

    /// <summary>
    /// #1031: "What do students see right now?" over two visible pages only a
    /// hidden class links to. The teacher reads the contract's sentence and
    /// what to do about it, in the course's word; the model the class form.
    /// </summary>
    [Fact]
    public void TheSectionCheckSaysTheCoursesWord()
    {
        CallToolResult Checked(string? noun)
        {
            var tools = Club(noun);
            string course = Path.Combine(_folder, "courses", "ICS3U");
            File.WriteAllText(Path.Combine(course, "section1", "All Classes", "Week 1.md"),
                "---\ntitle: Week 1\npublish: false\ncreated: 2025-09-18T07:00:00.000-0400\n---\n\nToday: [[Poster]] and [[Rules]]\n");
            Directory.CreateDirectory(Path.Combine(course, "Concepts"));
            foreach (string title in new[] { "Poster", "Rules" })
                File.WriteAllText(Path.Combine(course, "Concepts", title + ".md"),
                    $"---\ntitle: {title}\npublishForSection1: true\n---\n\n{title}\n");
            return tools.CheckSection("ICS3U", 1);
        }
        string found = Wording["linkedOnlyFromHiddenClasses"]!.ToString();
        string whatToDo = Wording["linkedOnlyFromHiddenClassesWhatToDo"]!.ToString();
        CallToolResult asAClass = Checked(null);
        CallToolResult inAClub = Checked("meeting");

        Assert.Contains(found, TeacherCopy(asAClass));
        Assert.Contains(whatToDo, TeacherCopy(asAClass));
        Assert.Equal(ModelCopy(asAClass), TeacherCopy(asAClass));
        Assert.Equal(ModelCopy(asAClass), ModelCopy(inAClub));
        string foundInAClub = Wording["linkedOnlyFromHiddenClassesForAMeeting"]!.ToString();
        string whatToDoInAClub = Wording["linkedOnlyFromHiddenClassesWhatToDoForAMeeting"]!.ToString();
        Assert.Equal(ModelCopy(inAClub).Replace(found, foundInAClub).Replace(whatToDo, whatToDoInAClub), TeacherCopy(inAClub));
        Assert.Contains(foundInAClub, TeacherCopy(inAClub));
        Assert.Contains(whatToDoInAClub, TeacherCopy(inAClub));
    }

    /// <summary>#1031: a publish that names nothing. A club's teacher reads the mac's sentence; the model, and an ordinary course, what they did.</summary>
    [Fact]
    public void NamingNothingIsSaidWithoutTheOrdinaryWordInAClub()
    {
        CallToolResult asAClass = Club(null).PlanPublishPages("ICS3U", 1);
        CallToolResult inAClub = Club("meeting").PlanPublishPages("ICS3U", 1);
        Assert.Equal(ModelCopy(asAClass), ModelCopy(inAClub));
        Assert.Equal(ModelCopy(asAClass), TeacherCopy(asAClass));
        Assert.Equal("No pages and no dates were given, so there is nothing to change.", TeacherCopy(inAClub));
    }

    /// <summary>#1031: a page left visible because another page links to it is said once, naming that page, as on the mac.</summary>
    [Fact]
    public void APageStillLinkedToIsSaidByTheNameOfThePageThatLinks()
    {
        foreach (string? noun in new[] { null, "meeting" })
        {
            var tools = Club(noun);
            string course = Path.Combine(_folder, "courses", "ICS3U");
            foreach (string week in new[] { "Week 1", "Week 2" })
                File.AppendAllText(Path.Combine(course, "section1", "All Classes", week + ".md"), "\nToday: [[Poster]]\n");
            Directory.CreateDirectory(Path.Combine(course, "Concepts"));
            File.WriteAllText(Path.Combine(course, "Concepts", "Poster.md"), "---\ntitle: Poster\npublishForSection1: true\n---\n\nPoster\n");
            string card = TeacherCopy(tools.PlanUnpublishPages("ICS3U", 1, new[] { "Week 2" }));
            Assert.Contains("“Poster” stays published, because “Week 1” still links to it.", card);
            var plan = _workspace!.PlanPublish("ICS3U", 1, new[] { "Week 2" }, draft: true);
            Assert.DoesNotContain(plan.Problems, problem => SaysClass.IsMatch(problem));
        }
    }

    /// <summary>#1031: a re-date with nothing to move says the contract's sentence, which has no class word.</summary>
    [Fact]
    public void AReDateWithNothingToMoveSaysTheContractsSentence()
    {
        Club("meeting");
        var asTheyAre = new[] { new DateOnly(2025, 9, 18), new DateOnly(2025, 9, 25), new DateOnly(2025, 10, 2) };
        ReDatePlan plan = _workspace!.PlanReDate("ICS3U", 1, Timetable.FromDates(asTheyAre, "a list"), Array.Empty<string>(), Array.Empty<int>());
        Assert.True(plan.ChangesNothing);
        Assert.Equal(Wording["everyPageIsAlreadyOnItsDay"]!.ToString(), _workspace.ApplyReDate(plan).Message);
    }

    /// <summary>#1031: the re-date card, line by line the contract's, in the course's word.</summary>
    [Fact]
    public void TheReDateCardSaysTheCoursesWord()
    {
        DateOnly first = new(2026, 9, 8), last = new(2026, 12, 15), old = new(2025, 9, 4);
        var plan = new ReDatePlan
        {
            CourseCode = "ICS3U", SectionNumber = 1, Block = "F", Dates = [], Materials = [], Problems = [], NonTeachingDays = [],
            UnusedMeetings = 0, FirstDay = first, LastDay = last, ClassCount = 12, Overflowing = 2,
            Moves =
            [
                new ReDateMove("Week 12", "a.md", old, last, ReDateReason.AClass, Unpublishes: true),
                new ReDateMove("Key Links", "b.md", old, first, ReDateReason.YearRound),
            ],
        };
        string Said(string key, string page = "") => Wording[key]!.ToString()
            .Replace("{course}", "ICS3U").Replace("{section}", "1").Replace("{page}", page);
        foreach (string ending in new[] { "", "ForAMeeting" })
        {
            string card = plan.Describe(noun: ending.Length == 0 ? ClassNoun.Class : ClassNoun.Meeting);
            Assert.Contains(Said("reDatingOntoTheDatesOnFile" + ending), card);
            Assert.Contains(Said("pagesRunFrom" + ending), card);
            Assert.Contains(Said("pagesWithNoDayOfTheirOwn" + ending), card);
            Assert.Contains(Said("movesAndBecomesADraft" + ending, "Week 12"), card);
            Assert.Contains(Said("movesToTheFirstDay" + ending, "Key Links"), card);
            if (ending.Length > 0) Assert.DoesNotMatch(SaysClass, card);
        }
        Assert.Equal(plan.Describe(), plan.Describe(noun: ClassNoun.Class));
    }

    /// <summary>Ruling 350.4: a card made with a timetable that came with the call, in the course's word.</summary>
    [Fact]
    public void TheCardWithANewTimetableSaysTheCoursesWord()
    {
        DateOnly day = new(2026, 10, 13);
        ReDatePlan Plan(bool hasNoDatesOnFile) => new()
        {
            CourseCode = "ICS3U", SectionNumber = 1, Block = "F", Dates = [], Materials = [], Problems = [], NonTeachingDays = [],
            UnusedMeetings = 0, FirstDay = day, LastDay = day, ClassCount = 1, BringsATimetable = true,
            HasNoDatesOnFile = hasNoDatesOnFile,
            Moves = [new ReDateMove("Week 1", "a.md", null, day, ReDateReason.AClass)],
        };
        foreach (string ending in new[] { "", "ForAMeeting" })
        {
            ClassNoun noun = ending.Length == 0 ? ClassNoun.Class : ClassNoun.Meeting;
            foreach (bool none in new[] { false, true })
            {
                ReDatePlan plan = Plan(none);
                string dates = "\n" + Wording[(none ? "reDatingBecomesTheDatesOnFile" : "reDatingReplacesTheDatesOnFile") + ending] + "\n\n";
                Assert.Contains(dates + Wording["reDatingUndoLeavesTheDatesOnFile" + ending] + "\n\n", plan.Describe(noun: noun));
                string card = plan.Describe(noun: noun, startsANewWebsite: true);
                Assert.Contains(dates + Wording["reDatingUndoTwiceLeavesTheDatesOnFile" + ending] + "\n\n", card);
                if (ending.Length > 0) Assert.DoesNotMatch(SaysClass, card);
            }
        }
    }

    /// <summary>#1031: a section with no pages to re-date, refused in the course's word; the model reads the class form.</summary>
    [Fact]
    public void NoPagesToReDateIsRefusedInTheCoursesWord()
    {
        foreach (string? noun in new[] { null, "meeting" })
        {
            Club(noun);
            string classes = Path.Combine(_folder, "courses", "ICS3U", "section1", "All Classes");
            foreach (string page in Directory.GetFiles(classes)) File.Delete(page);
            var refusal = Assert.Throws<AssistRefusal>(() => _workspace!.PlanReDate(
                "ICS3U", 1, Timetable.FromDates(new[] { new DateOnly(2026, 9, 8) }, "a list"), Array.Empty<string>(), Array.Empty<int>()));
            Assert.Equal("ICS3U Section 1 has no class pages to re-date.", refusal.Message);
            Assert.Equal(noun is null ? refusal.Message
                                      : Wording["noNumberedClassPagesToReDateForAMeeting"]!.ToString().Replace("COMP Section 2", "ICS3U Section 1"),
                         refusal.ForTheTeacher);
        }
    }

    /// <summary>#1031: several new pages past the last date share it, said in the course's word.</summary>
    [Fact]
    public void SeveralPagesSharingTheLastDaySayTheCoursesWord()
    {
        Club("meeting");
        // Ten dates, three taken: seven of the nine have one of their own.
        NewClassesPlan plan = _workspace!.PlanAddClasses("ICS3U", 1, 1, 4, 9);
        Assert.Equal(2, plan.SharingTheLastDay);
        Assert.Contains("2 of these have no class date left, so they share the last day with the class already on it.", plan.Describe());
        string inAClub = plan.Describe(ClassNoun.Meeting);
        Assert.Contains("2 of these have no meeting date left, so they share the last day with the meeting already on it.", inAClub);
        Assert.DoesNotMatch(SaysClass, inAClub);
    }

    [Fact]
    public void AClubsTeacherReadsMeeting()
    {
        var tools = Club("meeting");
        Assert.Contains(AssistWording.WouldMakeRoomForAMeeting(1, "Week 2", "ICS3U", "1"),
                        TeacherCopy(tools.PlanMakeRoomForClasses("ICS3U", 1, 1, 2)));
        Assert.Contains(AssistWording.WouldAddPagesForAMeeting(1, "ICS3U", "1"),
                        TeacherCopy(tools.PlanAddNextClass("ICS3U", 1)));
        // Round 34 number 2 (#949 E3d): Make Room no longer says it cannot be taken back.
        Assert.DoesNotContain("will not take this back afterwards",
                              TeacherCopy(tools.PlanAddNextClass("ICS3U", 1, duplicate: "Week 1")));

        // #530: the make-room card, too, in the meeting form; the model's copy
        // keeps the class form (TheNounNeverReachesWhatTheModelReads).
        var makeRoom = tools.PlanMakeRoomForClasses("ICS3U", 1, 1, 2);
        Assert.DoesNotContain("will not take this back afterwards", TeacherCopy(makeRoom));
        Assert.DoesNotContain("will not take this back afterwards", TeacherCopy(makeRoom));
        Assert.DoesNotContain("will not take this back afterwards", ModelCopy(makeRoom));
    }

    /// <summary>
    /// #556 (the mac's #267): a club's publish and unpublish cards say
    /// "meeting" for a linked class left alone and for the reason one is kept,
    /// as the Section menu's table under them already did (#548); the model's
    /// copy keeps the class forms (<see cref="TheNounNeverReachesWhatTheModelReads"/>
    /// holds it byte for byte). The kept line is the contract's sentence with
    /// no folder because only one page in the section is called Week 2.
    /// </summary>
    [Fact]
    public void AClubsPublishCardSaysMeetingForLinkedClasses()
    {
        var leftAlone = new[] { "Week 2" };
        foreach (var publishing in new[]
                 {
                     Linked(Club("meeting"), visible: false).PlanPublishPages("ICS3U", 1, new[] { "Week 1" }),
                     Linked(Club("meeting"), visible: false).PlanPublishClassOn("ICS3U", 1, "2025-09-18"),
                 })
        {
            Assert.Contains(AssistWording.LinkedClassWasLeftAloneForAMeeting(leftAlone), TeacherCopy(publishing));
            Assert.DoesNotContain(AssistWording.LinkedClassWasLeftAlone(leftAlone), TeacherCopy(publishing));
            Assert.Contains(AssistWording.LinkedClassWasLeftAlone(leftAlone), ModelCopy(publishing));
            Assert.True(publishing.Meta?[AssistToolAnswer.IsPlanKey]?.GetValue<bool>());
        }

        var hiding = Linked(Club("meeting"), visible: true).PlanUnpublishPages("ICS3U", 1, new[] { "Week 1" });
        Assert.Contains(AssistWording.LinkedClassStaysVisibleForAMeeting("Week 2"), TeacherCopy(hiding));
        Assert.DoesNotContain(AssistWording.LinkedClassStaysVisible("Week 2"), TeacherCopy(hiding));
        Assert.Contains(AssistWording.LinkedClassStaysVisible("Week 2"), ModelCopy(hiding));

        // Nothing would change and a name fits no page: an ANSWER, not a plan,
        // with the teacher's copy beside the model's (the mac nouns this card too).
        var unknown = Linked(Club("meeting"), visible: true).PlanPublishPages("ICS3U", 1, new[] { "Week 2", "Week 99" });
        Assert.Null(unknown.Meta?[AssistToolAnswer.IsPlanKey]);
        Assert.Contains(PublishPlan.NoPageIsCalledLine(new[] { "Week 99" }), TeacherCopy(unknown));
        Assert.NotNull(unknown.Meta?[AssistToolAnswer.TeacherSummaryKey]);
        var unknownWrite = Linked(Club("meeting"), visible: true)
            .PublishPages("ICS3U", 1, pages: new[] { "Week 2", "Week 99" }, preview: false).GetAwaiter().GetResult();
        Assert.Contains(PublishPlan.NoPageIsCalledLine(new[] { "Week 99" }), TeacherCopy(unknownWrite));
        Assert.NotNull(unknownWrite.Meta?[AssistToolAnswer.TeacherSummaryKey]);

        // A course that is not a club reads the class form on its card too.
        var asAClass = Linked(Club(null), visible: false).PlanPublishPages("ICS3U", 1, new[] { "Week 1" });
        Assert.Contains(AssistWording.LinkedClassWasLeftAlone(leftAlone), TeacherCopy(asAClass));
    }

    /// <summary>
    /// A club's shelf (#274): every card is matched IN CODE in a Week club —
    /// the cancel card too since #466 (the mac's #449) — in either noun — so the shelf promises
    /// nothing a model was never measured on — and no card names a unit or a
    /// page title the model would have to route.
    /// </summary>
    [Theory]
    [InlineData(ClassNoun.Meeting)]
    [InlineData(ClassNoun.Class)]
    public void AClubsShelfOffersOnlyWhatIsMatchedInCode(ClassNoun noun)
    {
        var groups = AssistPromptShelf.GroupsFor(new ClassPageNaming("Week", ClassPageScheme.Numbered), noun);
        foreach (string card in groups.SelectMany(g => g.Phrasings))
        {
            Assert.True(AssistCardCommand.Matching(card, "Week") is not null, $"“{card}” on a club's shelf is not matched in code.");
            Assert.DoesNotContain("Unit", card);
        }
        Assert.Same(AssistPromptShelf.Groups, AssistPromptShelf.GroupsFor(ClassPageNaming.Standard, ClassNoun.Class));
    }

    /// <summary>
    /// make_room_for_classes AFTER Go (review M, ruling 1): the model's copy is
    /// identical on a class course and a club and says no "meeting"; the club's
    /// teacher reads MadeRoomForAMeeting.
    /// </summary>
    [Fact]
    public void MakingRoomAfterGoSaysMeetingOnlyToTheTeacher()
    {
        // The backup is named by when it was made, never by its file (ruling
        // 211.23), and the two are made a moment apart: that time is left out.
        static string WithoutWhenTheBackupWasMade(string said)
        {
            var when = new System.Text.RegularExpressions.Regex(@"(the backup of ICS3U made ).+?(, in Plantoir's Backups list)");
            Assert.Matches(when, said);
            return when.Replace(said, "$1$2");
        }
        var asAClass = Club(null).MakeRoomForClasses("ICS3U", 1, 1, 2);
        string classModel = WithoutWhenTheBackupWasMade(ModelCopy(asAClass));
        var meeting = Club("meeting").MakeRoomForClasses("ICS3U", 1, 1, 2);
        string meetingModel = WithoutWhenTheBackupWasMade(ModelCopy(meeting));
        Assert.Equal(classModel, meetingModel);
        Assert.DoesNotContain("meeting", meetingModel, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(AssistWording.MadeRoomForAMeeting(1, "Week 2"), TeacherCopy(meeting));
    }

    /// <summary>
    /// Rolling a club over asks about the new club's address (ruling 201):
    /// never a class or a year. The model's copy is the ordinary question. The
    /// mac's <c>testARolloverAsksAboutTheNewClub</c>: asked by the change, by
    /// the change again with the dates already right, and by its plan. MUST
    /// FAIL with any of the three asked in the ordinary noun.
    /// </summary>
    [Fact]
    public async Task ARolloverAsksAboutTheNewClub()
    {
        var tools = ClubWhoseDatesMoved();
        // A website to keep or leave, so the question is asked.
        string sites = Path.Combine(_folder, "courses", "ICS3U", ".netlify_sites");
        Directory.CreateDirectory(sites);
        File.WriteAllText(Path.Combine(sites, "section1.json"), """{"site_id": "abc", "site_name": "robotics-club"}""");
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!.AsObject();
        string aboutTheClub = wording["rolloverWebsiteQuestionForAMeeting"]!.ToString();
        string aboutAClass = wording["rolloverWebsiteQuestion"]!.ToString();

        var answers = new[]
        {
            await tools.ReDateClasses("ICS3U", 1, rollover: "yes"),
            await tools.ReDateClasses("ICS3U", 1, rollover: "yes"),
            await tools.PlanReDateClasses("ICS3U", 1, rollover: "yes"),
        };
        foreach (var answer in answers)
        {
            Assert.Contains(aboutTheClub, TeacherCopy(answer));
            Assert.DoesNotMatch(SaysClass, TeacherCopy(answer));
            Assert.Contains(aboutAClass, ModelCopy(answer));
            Assert.DoesNotContain(aboutTheClub, ModelCopy(answer));
        }
    }

    /// <summary>A refusal is one string for both audiences, in the ordinary wording.</summary>
    [Fact]
    public void ARefusalKeepsTheOrdinaryWording()
    {
        var refused = Club("meeting").PlanAddNextClass("ICS3U", 1, "next");
        Assert.Equal(NextClassPlanner.NoUnitsInANumberedCourse("ICS3U", "Week"), ModelCopy(refused));
        Assert.Null(refused.Meta?[AssistToolAnswer.TeacherSummaryKey]);
    }

    // ---- The menus' items in a club (#1027) --------------------------------------------

    private static JsonNode ItemTitles => SubjectMenusContractTests.Rule["layout"]!["itemTitles"]!;

    private static readonly System.Text.RegularExpressions.Regex SaysClass = new(@"\b[Cc]lass(es)?\b");

    /// <summary>
    /// Russell's ruling on #1027: in a club the Meetings menu's items say
    /// meeting. Every item of Section ▸ and Classes ▸ the contract lists has its
    /// <c>title</c> in a course and its <c>titleForAMeeting</c> in a club (the
    /// menu bar and a section row's menu both read <see cref="SubjectMenuLayout.TitleHere"/>);
    /// every other item says neither and has one title, so the list is
    /// complete. The mac's <c>testEveryItemTitleSaysMeetingInAClub</c>.
    /// MUST FAIL with a club title put back to its class words.
    /// </summary>
    [Fact]
    public void EveryItemTitleSaysMeetingInAClub()
    {
        var listed = ItemTitles["items"]!.AsObject();
        Assert.Equal(5, listed.Count);
        foreach (var menu in Enum.GetValues<SubjectMenuLayout.Menu>())
            foreach (var group in SubjectMenuLayout.Groups(menu))
                foreach (var entry in group)
                {
                    if (entry is not SubjectMenuLayout.Entry.OfItem(var item)) continue;
                    string? asAClass = SubjectMenuLayout.TitleHere(item, ClassNoun.Class);
                    string? asAMeeting = SubjectMenuLayout.TitleHere(item, ClassNoun.Meeting);
                    if (listed[SubjectMenuRules.ContractName(item)] is { } titles)
                    {
                        Assert.Equal(titles["title"]!.ToString(), asAClass);
                        Assert.Equal(titles["titleForAMeeting"]!.ToString(), asAMeeting);
                    }
                    else
                    {
                        Assert.Equal(asAClass, asAMeeting);
                        Assert.Null(SubjectMenuLayout.TitleSayingTheNoun(item, ClassNoun.Meeting));
                    }
                    Assert.DoesNotMatch(SaysClass, asAMeeting ?? "");
                }
        foreach (var (name, _) in listed)
            Assert.Contains(Enum.GetValues<SubjectMenuRules.Item>(), item => SubjectMenuRules.ContractName(item) == name
                                                                    && SubjectMenuLayout.MenuContaining(item) is not null);
    }

    /// <summary>The trail's "ran from a menu" path names the item as the club's menu bar draws it (<c>ranFromAMenuCases</c>). MUST FAIL with the path read in the ordinary noun.</summary>
    [Fact]
    public void TheRanFromAMenuPathSaysMeetingInAClub()
    {
        var cases = ItemTitles["ranFromAMenuCases"]!.AsArray();
        Assert.True(cases.Count >= 4);
        foreach (var c in cases)
        {
            var item = Enum.GetValues<SubjectMenuRules.Item>().Single(i => SubjectMenuRules.ContractName(i) == c!["item"]!.ToString());
            var noun = ClassPageSchemes.NounReading(c!["noun"]!.ToString());
            Assert.Equal(c["path"]!.ToString(), Plantoir.Core.Models.SubjectMenuLayout.Path(item, SubjectMenuLayout.TitleHere(item, noun)!, noun));
        }
    }

    /// <summary>
    /// Every club sentence that names one of the items names it as the club's
    /// menu bar does: where the ordinary twin says "Classes ▸ Class Dates…", the
    /// club's says "Meetings ▸ Meeting Dates…". Walks every <c>…ForAMeeting</c>
    /// and <c>…FromTheMeetingsMenu</c> key of the contract's wording.
    /// </summary>
    [Fact]
    public void EveryClubSentenceNamesTheItemAsTheClubsMenuBarDoes()
    {
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!.AsObject();
        int namesAnItem = 0;
        foreach (var (key, value) in wording)
        {
            string? ordinaryKey = key.EndsWith("ForAMeeting", StringComparison.Ordinal) ? key[..^"ForAMeeting".Length]
                : key.EndsWith("FromTheMeetingsMenu", StringComparison.Ordinal) ? key[..^"FromTheMeetingsMenu".Length] + "FromTheMenu"
                : null;
            if (ordinaryKey is null) continue;
            string club = value!.ToString();
            string ordinary = wording[ordinaryKey]!.ToString();
            foreach (var (name, _) in ItemTitles["items"]!.AsObject())
            {
                var item = Enum.GetValues<SubjectMenuRules.Item>().Single(i => SubjectMenuRules.ContractName(i) == name);
                string ordinaryPath = SubjectMenuLayout.Path(item, SubjectMenuLayout.TitleHere(item, ClassNoun.Class)!, ClassNoun.Class);
                if (!ordinary.Contains(ordinaryPath)) continue;
                namesAnItem++;
                Assert.Contains(SubjectMenuLayout.Path(item, SubjectMenuLayout.TitleHere(item, ClassNoun.Meeting)!, ClassNoun.Meeting), club);
            }
        }
        Assert.True(namesAnItem >= 2, $"{namesAnItem} club sentences name an item");
        Assert.Equal(wording["menuNeedsClassDatesFirstForAMeeting"]!.ToString(), AddClassWords.NeedsClassDatesFirst(ClassNoun.Meeting));
    }

    /// <summary>
    /// #1027's review, low 5: the window's <c>_meta</c> keys are read as text
    /// or not at all. A number or an object under either key reads as absent
    /// (the Section menu, the class form) rather than throwing before the call
    /// begins. MUST FAIL with <c>GetValue&lt;string&gt;</c> put back.
    /// </summary>
    [Fact]
    public void AMetaValueThatIsNotTextReadsAsAbsent()
    {
        var meta = new JsonObject
        {
            [AssistWorkspace.CourseMetaKey] = 42,
            [AssistWorkspace.MenuMetaKey] = new JsonObject { ["menu"] = "Classes" },
        };
        Assert.Null(AssistWorkspace.MetaText(meta, AssistWorkspace.CourseMetaKey));
        Assert.Null(AssistWorkspace.MetaText(meta, AssistWorkspace.MenuMetaKey));
        Assert.Null(AssistWorkspace.MetaText(null, AssistWorkspace.CourseMetaKey));
        Assert.Null(AssistWorkspace.MetaText(new JsonObject(), AssistWorkspace.CourseMetaKey));
        Assert.Equal("ICS3U", AssistWorkspace.MetaText(new JsonObject { [AssistWorkspace.CourseMetaKey] = "ICS3U" }, AssistWorkspace.CourseMetaKey));
    }

    /// <summary>
    /// #1027's review, MEDIUM 1: Meetings ▸ Meeting Dates… opens the Class
    /// Dates dialog, and in a club what it says itself is the contract's
    /// <c>…ForAMeeting</c> twin: the status once the dates
    /// are read, the refusal of a date too far from today and the refusal of
    /// a half-read column. What the model reads stays the class form. MUST
    /// FAIL with any of them said in the ordinary noun.
    /// </summary>
    [Fact]
    public void TheClassDatesDialogSaysMeetingInAClub()
    {
        Club("meeting");
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!.AsObject();
        string Said(string key) => wording[key]!.ToString().Replace("{course}", "ICS3U").Replace("{section}", "1");
        string folder = Path.Combine(_folder, "courses", "ICS3U");
        var club = new Course("ICS3U", folder, CourseConfiguration.Load(Path.Combine(folder, "course_config.json")));
        Assert.Equal(ClassNoun.Meeting, club.Configuration.ClassNoun);

        Assert.Equal(Said("classDatesTooFarFromTodayForAMeeting"),
                     ClassDatesDialogWords.CannotBeADate(new[] { new DateOnly(2569, 9, 8) }, club, 1));

        var tuesdays = Enumerable.Range(0, 12).Select(week => new DateOnly(2026, 9, 8).AddDays(7 * week)).ToList();
        // The dialog's rows, held to the contract by ScheduleRulesContractTests, say neither noun.
        string dialog = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SectionScheduleDialog.cs"));
        Assert.Contains("_replacing = TimetableMemory.Read(_workspacePath, _course.Code, _sectionNumber);", dialog);
        Assert.Contains("ClassDatesDialogWords.Rows(dates, WhereTheyCameFrom, _replacing);", dialog);
        // The form is the part that scrolls: the rows under it are never cut off in a small window.
        Assert.Contains("DialogScroller.KeepTheRestOnScreen(this, main, formScroller);", dialog);
        Assert.DoesNotContain("form.Children.Add(_statusBlock)", dialog);
        Assert.DoesNotContain("form.Children.Add(_orderingPanel)", dialog);
        TimetableMemory Held(IReadOnlyList<DateOnly> dates, DateOnly recorded) => new() { Dates = dates, Source = "timetable.xlsx, block H", Recorded = recorded };
        foreach (var row in ClassDatesDialogWords.Rows(tuesdays, "typed in by hand", Held(tuesdays.Take(2).ToList(), new DateOnly(2026, 9, 1))))
            Assert.DoesNotContain("class", row.Spoken, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(ClassDatesDialogWords.Rows(tuesdays, "timetable.xlsx, block H", Held(tuesdays, default)));
        Assert.Equal(AssistWording.ClassDatesAlreadyRecordedForAMeeting(12, "ICS3U", "1"),
                     ClassDatesDialogWords.AlreadyRecorded(tuesdays.Count, club, 1));

        const string Typed = "2026-09-08\nbanana\n2026-09-10";
        var asTheDialogReads = Assert.Throws<AssistRefusal>(() => SectionScheduleSource.ReadTypedText(Typed, null, club.Configuration.ClassNoun));
        Assert.Equal(Said("classDatesHalfReadForAMeeting").Replace("2026-13-01", "“banana”").Replace("the pasted dates", "what you pasted"),
                     asTheDialogReads.Message);
        var asTheModelReads = Assert.Throws<AssistRefusal>(() => SectionScheduleSource.ReadTypedText(Typed));
        Assert.Equal(Said("classDatesHalfRead").Replace("2026-13-01", "“banana”").Replace("the pasted dates", "what you pasted"),
                     asTheModelReads.Message);
    }

    /// <summary>
    /// Class Dates opens with its title and no sentence that explains, in a
    /// course and in a club, and no assistant says where the dates are kept;
    /// the line that says which command asked for them stays (ruling 225.4,
    /// #886). Read from source: the WinUI app cannot be loaded here. MUST FAIL
    /// with either sentence back, or with the reason not drawn.
    /// </summary>
    [Fact]
    public void ClassDatesHasNoSentenceThatExplains()
    {
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!.AsObject();
        Assert.False(wording.ContainsKey("classDatesPurpose"));
        Assert.False(wording.ContainsKey("classDatesPurposeForAMeeting"));

        string windowsApp = Path.Combine(ContractLoader.RepositoryRoot, "windows-app");
        var said = new List<string>();
        foreach (string project in new[] { "Plantoir", "Plantoir.Core", "Plantoir.Mcp" })
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(windowsApp, project), "*.cs", SearchOption.AllDirectories))
            {
                string source = File.ReadAllText(file);
                foreach (string sentence in new[] { "dates once, so it can date new", "They are kept inside the course folder" })
                {
                    if (source.Contains(sentence, StringComparison.Ordinal)) said.Add($"{Path.GetFileName(file)}: {sentence}");
                }
            }
        }
        Assert.Empty(said);

        string dialog = File.ReadAllText(Path.Combine(windowsApp, "Plantoir", "Views", "SectionScheduleDialog.cs"));
        Assert.DoesNotContain("DialogExplanation(", dialog);
        Assert.Contains("if (!string.IsNullOrWhiteSpace(reason))", dialog);
        Assert.Contains("Text = reason,", dialog);
        Assert.Contains("form.Children.Add(reasonBlock);", dialog);
    }

    // ---- #1027 round 3 (review 2).

    /// <summary>
    /// Every key of the contract whose words say class has a club twin
    /// (<c>…ForAMeeting</c>, or <c>…FromTheMeetingsMenu</c> for a
    /// <c>…FromTheMenu</c> key) or is on <c>staysClass</c> with its reason, and
    /// nothing stale is on that list. MUST FAIL with any twin taken out.
    /// </summary>
    [Fact]
    public void EveryClassSentenceInTheContractHasAClubFormOrAReason()
    {
        var file = ContractLoader.LoadJson("assist-wording.json");
        var wording = file["wording"]!.AsObject();
        var staysClass = file["staysClass"]!.AsObject();
        var withoutAClubForm = new List<string>();
        int saidInClass = 0;
        foreach (var (key, value) in wording)
        {
            if (key.EndsWith("ForAMeeting") || key.EndsWith("FromTheMeetingsMenu")) continue;
            if (value is not JsonValue || !SaysClass.IsMatch(value.ToString())) continue;
            saidInClass++;
            bool hasATwin = wording.ContainsKey(key + "ForAMeeting")
                || (key.EndsWith("FromTheMenu") && wording.ContainsKey(key[..^"FromTheMenu".Length] + "FromTheMeetingsMenu"));
            if (!hasATwin && !staysClass.ContainsKey(key)) withoutAClubForm.Add(key);
        }
        Assert.True(saidInClass > 50, $"only {saidInClass} class sentences read");
        Assert.True(withoutAClubForm.Count == 0, "say class with no club form and no reason: " + string.Join(", ", withoutAClubForm));
        foreach (var (key, reason) in staysClass)
        {
            Assert.True(wording.ContainsKey(key), $"staysClass names no key {key}");
            Assert.True(SaysClass.IsMatch(wording[key]!.ToString()), $"{key} no longer says class");
            Assert.False(wording.ContainsKey(key + "ForAMeeting"), $"{key} has a twin, so it is not an exception");
            Assert.False(string.IsNullOrWhiteSpace(reason!.ToString()), key);
        }
    }

    /// <summary>Review 2, MEDIUM 1: Add Meeting…'s trail counts say meeting (<c>itemTitles.countsCases</c>), and so do Deploy's hide counts.</summary>
    [Fact]
    public void TheRanFromAMenuCountsSayMeetingInAClub()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["subjectMenus"]!["layout"]!["itemTitles"]!["countsCases"]!.AsArray();
        Assert.Equal(5, cases.Count);
        foreach (var testCase in cases)
        {
            var way = Enum.Parse<SubjectMenuRules.AddClassWay>(testCase!["way"]!.ToString(), ignoreCase: true);
            var noun = testCase["noun"]!.ToString() == "meeting" ? ClassNoun.Meeting : ClassNoun.Class;
            Assert.Equal(testCase["counts"]!.ToString(), SectionVerbs.AddClassCounts(way, noun));
        }
        Assert.Equal("1 meeting dated later, unticked at Deploy", ClassesDatedLater.UntickedAtDeployCounts(1, ClassNoun.Meeting));
        Assert.Equal("3 classes dated later, unticked at Deploy", ClassesDatedLater.UntickedAtDeployCounts(3));
    }

    /// <summary>
    /// Review 2, MEDIUM 2: a make-room plan that runs out of dates says meeting
    /// days on a club's card and in the refusal the teacher reads; the model
    /// reads the class form. MUST FAIL with the problem typed in the class noun only.
    /// </summary>
    [Fact]
    public void APlanShortOfDatesSaysMeetingToAClubsTeacher()
    {
        var tools = Club("meeting");
        var plan = tools.PlanMakeRoomForClasses("ICS3U", 1, 1, 2, 40);
        string card = TeacherCopy(plan);
        Assert.Contains("meeting day", card);
        Assert.DoesNotContain("class day", card);
        Assert.DoesNotContain("class date", card);
        Assert.Contains("class day", ModelCopy(plan));

        var write = tools.MakeRoomForClasses("ICS3U", 1, 1, 2, 40);
        Assert.Contains("meeting date", TeacherCopy(write));
        Assert.False(SaysClass.IsMatch(TeacherCopy(write)), TeacherCopy(write));
        Assert.Contains("class date", ModelCopy(write));
    }

    /// <summary>Review 2, lows 3 and 5: the assistant's dates card lines say meeting in a club; the too-far refusal names every such date.</summary>
    [Fact]
    public void TheDatesCardLinesSayMeetingAndTheRefusalNamesEveryDate()
    {
        Club("meeting");
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!.AsObject();
        string folder = Path.Combine(_folder, "courses", "ICS3U");
        var club = new Course("ICS3U", folder, CourseConfiguration.Load(Path.Combine(folder, "course_config.json")));
        Assert.Equal("Could not open the meeting dates dialog.", ClassDatesDialogWords.CouldNotOpen(club));
        Assert.Equal("No meeting dates were recorded.", ClassDatesDialogWords.NoneRecorded(club));
        Assert.Equal(wording["datesNotGivenYetForAMeeting"]!.ToString(), ClassDatesDialogWords.NotGivenYet(club));
        Assert.Equal(wording["rememberedTheClassDatesForAMeeting"]!.ToString().Replace("{course}", "ICS3U").Replace("{section}", "1"),
                     ClassDatesDialogWords.Remembered(12, club, 1));

        var today = new DateOnly(2026, 11, 20);
        var typed = new[] { new DateOnly(2026, 9, 8), new DateOnly(2569, 9, 8), new DateOnly(2570, 1, 5), new DateOnly(2569, 9, 8) };
        var refused = TimetableMemory.EveryUnbelievable(typed, today);
        Assert.Equal(new[] { new DateOnly(2569, 9, 8), new DateOnly(2570, 1, 5) }, refused);
        string said = ClassDatesDialogWords.CannotBeADate(refused, club, 1);
        Assert.StartsWith("2569-09-08 and 2570-01-05 are too far from today to be meeting dates", said);
        Assert.Contains("those dates corrected", said);
    }

    /// <summary>
    /// #1027 round 4: the planners' refusals were typed in code with the class
    /// word. Each is now a contract key with its twin: the teacher reads the
    /// club's, the model the class form (#267). MUST FAIL with any of them
    /// thrown without the course's noun.
    /// </summary>
    [Fact]
    public void ThePlannersRefusalsSayMeetingToAClubsTeacher()
    {
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!.AsObject();
        var tools = Club("meeting");
        var none = tools.PlanMakeRoomForClasses("ICS3U", 1, 1, 2, 0);
        Assert.Equal(wording["askForAtLeastOneClassForAMeeting"]!.ToString(), TeacherCopy(none));
        Assert.Equal(wording["askForAtLeastOneClass"]!.ToString(), ModelCopy(none));

        File.Delete(Path.Combine(_folder, "courses", "ICS3U", ".internal", "timetable", "section1.json"));
        var noDates = tools.PlanMakeRoomForClasses("ICS3U", 1, 1, 2, 1);
        Assert.Equal(AssistWording.CannotMoveClassesWithoutDatesForAMeeting("ICS3U", 1), TeacherCopy(noDates));
        Assert.True(SaysClass.IsMatch(ModelCopy(noDates)), ModelCopy(noDates));
        Assert.DoesNotContain("meeting", ModelCopy(noDates));
    }

    /// <summary>
    /// The guard's other half: every club twin says meeting and never class, so
    /// a twin typed by copying the class form fails here. MUST FAIL with a
    /// <c>…ForAMeeting</c> key that still says class.
    /// </summary>
    [Fact]
    public void EveryClubTwinSaysMeetingAndNeverClass()
    {
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!.AsObject();
        var twinsSayingClass = new List<string>();
        int twinsRead = 0;
        foreach (var (key, value) in wording)
        {
            if (!key.EndsWith("ForAMeeting") && !key.EndsWith("FromTheMeetingsMenu")) continue;
            if (value is not JsonValue) continue;
            twinsRead++;
            if (SaysClass.IsMatch(value.ToString())) twinsSayingClass.Add(key);
        }
        Assert.True(twinsRead > 50, $"only {twinsRead} twins read");
        Assert.True(twinsSayingClass.Count == 0, "a club twin says class: " + string.Join(", ", twinsSayingClass));
    }
    // ---- The result line each Meetings item shows (#1027 review 3, M1) -------

    /// <summary>
    /// The scratch club with its meeting dates one day later than its pages, so
    /// a re-date moves all three.
    /// </summary>
    private PlantoirTools ClubWhoseDatesMoved()
    {
        var tools = Club("meeting");
        var later = Enumerable.Range(0, 10).Select(week => new DateOnly(2025, 9, 19).AddDays(7 * week)).ToList();
        TimetableMemory.Write(_folder, "ICS3U", 1, later, "contract test", new DateOnly(2026, 9, 1));
        return tools;
    }

    private Course TheClub => Workspace.DiscoverCourses(_folder).Single(found => found.Code == "ICS3U");

    /// <summary>
    /// What a club's teacher reads right after using each item, item by item:
    /// the tool's teacher copy for the items the menu's server runs, the
    /// dialog's own lines for Meeting Dates… and Get Ready for the Start of
    /// the Year….
    /// </summary>
    private Dictionary<SubjectMenuRules.Item, Func<Task<IReadOnlyList<string>>>> ResultLinesInAClub() => new()
    {
        [SubjectMenuRules.Item.AddClass] = async () =>
        {
            var tools = Club("meeting");
            var added = tools.AddNextClass("ICS3U", 1);
            var inANewUnit = tools.AddNextClass("ICS3U", 1, unit: "next");
            var copied = tools.AddNextClass("ICS3U", 1, duplicate: "Week 1");
            await Task.CompletedTask;
            return new[] { TeacherCopy(added), TeacherCopy(inANewUnit), TeacherCopy(copied) };
        },
        [SubjectMenuRules.Item.ClassDates] = () =>
        {
            Club("meeting");
            var club = TheClub;
            var dates = new[] { new DateOnly(2025, 9, 18), new DateOnly(2025, 9, 25) };
            var replaced = new TimetableMemory { Dates = new[] { dates[0] }, Source = "timetable.xlsx", Recorded = new DateOnly(2025, 9, 1) };
            IReadOnlyList<string> lines = new[]
            {
                ClassDatesDialogWords.DatesBoxName(club.Configuration.ClassNoun),
                string.Join("\n", ClassDatesDialogWords.Rows(dates, "typed in by hand", replaced).Select(row => row.Spoken)),
                ClassDatesDialogWords.AlreadyRecorded(dates.Length, club, 1),
                ClassDatesDialogWords.Remembered(dates.Length, club, 1),
                ClassDatesDialogWords.NotGivenYet(club),
                ClassDatesDialogWords.NoneRecorded(club),
                ClassDatesDialogWords.CouldNotOpen(club),
            };
            return Task.FromResult(lines);
        },
        [SubjectMenuRules.Item.ReDateClasses] = async () =>
            new[] { TeacherCopy(await ClubWhoseDatesMoved().ReDateClasses("ICS3U", 1)) },
        [SubjectMenuRules.Item.MakeRoomForClasses] = () =>
        {
            var made = Club("meeting").MakeRoomForClasses("ICS3U", 1, 1, 2, 1);
            return Task.FromResult<IReadOnlyList<string>>(new[] { TeacherCopy(made) });
        },
        [SubjectMenuRules.Item.GetReadyForTheStartOfTheYear] = () =>
        {
            Club("meeting");
            var plan = _workspace!.PlanStartOfYear("ICS3U", 1);
            var outcome = _workspace.PrepareForStartOfYear("ICS3U", 1, plan.Code, StartOfYearAskedFrom.TheApp);
            return Task.FromResult<IReadOnlyList<string>>(new[] { plan.TeacherText, outcome.Message });
        },
        [SubjectMenuRules.Item.PublishClassForADate] = async () =>
        {
            var tools = Linked(Club("meeting"), visible: false);
            var published = await tools.PublishClassOn("ICS3U", 1, "2025-09-18",
                                                       new Progress<ModelContextProtocol.ProgressNotificationValue>(_ => { }), default, preview: false);
            return new[] { TeacherCopy(published) };
        },
        // Meetings ▸ Roll Over… (#954, met #1027 on the
        // integration tree): the dialog's own lines in the club's noun, then
        // the teacher's copy of the menu's rollover for each answer, a new
        // website (from a Netlify record) and last year's.
        [SubjectMenuRules.Item.RollOverToANewYear] = async () =>
        {
            Club("meeting");
            var club = TheClub;
            var lines = new List<string>
            {
                RollOverWords.ClassDatesLabel(club.Configuration.ClassNoun),
                RollOverWords.SameAddressValue(club.Configuration.ClassNoun),
                RollOverWords.StoppedAtClassesKept(club.Configuration.ClassNoun),
                RollOverWords.DatesAreOld(club.Configuration.ClassNoun),
            };
            foreach (string website in new[] { "new", "same" })
            {
                ClubWhoseDatesMoved();
                string records = Path.Combine(_folder, "courses", "ICS3U", ".netlify_sites");
                Directory.CreateDirectory(records);
                File.WriteAllText(Path.Combine(records, "section1.json"), """{"name": "ics3u-s1-2025-club"}""");
                var fromTheMenu = new AssistWorkspace(_folder, new FakeLauncher(), undo: new UndoHistory()) { Surface = AssistSurface.Menu };
                var rolledOver = await new PlantoirTools(fromTheMenu).ReDateClasses(
                    "ICS3U", 1, timetable: "", block: "", cancellation: default, pages: null, meetings: null,
                    firstDay: "", startYear: 0, website: website, rollover: "yes");
                lines.Add(TeacherCopy(rolledOver));
            }
            return lines;
        },
    };

    /// <summary>
    /// Every item of the Meetings menu, and every Section item a club retitles,
    /// walked from the layout: none of the lines its teacher reads right after
    /// using it says class. MUST FAIL with any of the three result lines review
    /// 3 found (Publish Meeting for a Date…, Re-date Meetings…, Make Room for
    /// Meetings…) said in the class form, and with an item added to the menu
    /// and not walked here.
    /// </summary>
    [Fact]
    public async Task EveryMeetingsItemsResultLineNeverSaysClassToAClubsTeacher()
    {
        var items = new List<SubjectMenuRules.Item>();
        foreach (var group in SubjectMenuLayout.Groups(SubjectMenuLayout.Menu.Classes))
            foreach (var entry in group)
                if (entry is SubjectMenuLayout.Entry.OfItem item) items.Add(item.Item);
        foreach (var group in SubjectMenuLayout.Groups(SubjectMenuLayout.Menu.Section))
            foreach (var entry in group)
                if (entry is SubjectMenuLayout.Entry.OfItem item
                    && SubjectMenuLayout.TitleSayingTheNoun(item.Item, ClassNoun.Meeting) is not null)
                    items.Add(item.Item);
        Assert.Contains(SubjectMenuRules.Item.PublishClassForADate, items);

        var walks = ResultLinesInAClub();
        var sayingClass = new List<string>();
        foreach (var item in items)
        {
            Assert.True(walks.ContainsKey(item), $"{item} is on the club's menus and its result line is not walked");
            foreach (string line in await walks[item]())
            {
                Assert.False(string.IsNullOrWhiteSpace(line), $"{item} said nothing");
                if (SaysClass.IsMatch(line)) sayingClass.Add($"{item}: {line}");
            }
        }
        Assert.True(sayingClass.Count == 0, "a club's teacher reads class:\n" + string.Join("\n", sayingClass));
    }

    /// <summary>
    /// The three lines review 3 found, word for word the mac's in a club, and
    /// the model's copy still the class form (#267). MUST FAIL with any of the
    /// three said in the class form to the teacher, or the noun reaching the
    /// model.
    /// </summary>
    [Fact]
    public async Task TheThreeResultLinesAreTheMacsInAClub()
    {
        var published = await Linked(Club("meeting"), visible: false).PublishClassOn(
            "ICS3U", 1, "2025-09-18", new Progress<ModelContextProtocol.ProgressNotificationValue>(_ => { }), default, preview: false);
        Assert.Equal(AssistWording.PublishedThePage("Week 1"), TeacherCopy(published));
        Assert.DoesNotContain("meeting", ModelCopy(published), StringComparison.OrdinalIgnoreCase);

        var reDated = await ClubWhoseDatesMoved().ReDateClasses("ICS3U", 1);
        Assert.StartsWith("Re-dated 3 meetings and ", TeacherCopy(reDated));
        Assert.StartsWith("Re-dated 3 classes and ", ModelCopy(reDated));
        Assert.DoesNotContain("meeting", ModelCopy(reDated), StringComparison.OrdinalIgnoreCase);

        var made = Club("meeting").MakeRoomForClasses("ICS3U", 1, 1, 2, 1);
        Assert.Equal(AssistWording.MadeRoomForAMeeting(1, "Week 2"), TeacherCopy(made));
        // Round 37 number 5 dropped "Because other classes moved, “Undo that”
        // will not take this back."; the backup's sentence is what is left.
        Assert.Contains("The copy made before any of it is", ModelCopy(made));
        Assert.DoesNotContain("Because other classes moved", ModelCopy(made));
        Assert.StartsWith(AssistWording.MadeRoom(1, "Week 2"), ModelCopy(made));
    }
}
