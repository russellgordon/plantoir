using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Mcp;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// <c>read_guide</c> (#1243): an outside assistant is handed a guide's
/// text, a long one in parts. <c>assist-cases.json</c> → <c>outsideAssistantTools.guides</c>, which
/// the mac's <c>GuideToolTests</c> reads too. Every test reads the
/// repository's own guides, the ones the app is built with.
/// </summary>
public sealed class GuideToolTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "plantoir-guide-tool-" + Guid.NewGuid().ToString("N"));

    // ---- Computed properties ---------------------------------------------

    private static JsonNode Rule => ContractLoader.LoadJson("assist-cases.json")["outsideAssistantTools"]!["guides"]!;

    private static string Source =>
        Path.Combine(ContractLoader.RepositoryRoot, Rule["source"]!.ToString().Replace('/', Path.DirectorySeparatorChar));

    private static MethodInfo Tool => typeof(PlantoirTools).GetMethod(nameof(PlantoirTools.ReadGuide))!;

    // ---- Initializer -----------------------------------------------------

    public GuideToolTests()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "courses"));
        File.WriteAllText(Path.Combine(_folder, Workspace.MarkerLauncher), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // ---- Functions -------------------------------------------------------

    private PlantoirTools Tools() => new(new AssistWorkspace(_folder, new FakeLauncher()) { Surface = AssistSurface.Outside })
    {
        GuidanceFolder = Path.GetDirectoryName(Source)!,
    };

    private static string Said(CallToolResult result) => result.Content.OfType<TextContentBlock>().Single().Text;

    private static string Plain(string text) => text.Replace("\r\n", "\n");

    private static List<string> GuidesInTheRepository()
    {
        var guides = new List<string>();
        foreach (string folder in Directory.EnumerateDirectories(Source)) guides.Add(Path.GetFileName(folder));
        guides.Sort(StringComparer.Ordinal);
        Assert.NotEmpty(guides);
        return guides;
    }

    private static string Shipped(string guide) => Plain(File.ReadAllText(Path.Combine(Source, guide, "SKILL.md")));

    private static int PartCharacters => Rule["partCharacters"]!.GetValue<int>();

    private static int PartsOf(string guide) => AssistGuides.Parts(Shipped(guide), PartCharacters).Count;

    /// <summary>One of the lines added to a part, in the contract's words.</summary>
    private static string Line(string key, string guide, int part, int count) =>
        Rule["part"]![key]!.ToString()
            .Replace("{guide}", guide).Replace("{parts}", count.ToString())
            .Replace("{part}", part.ToString()).Replace("{next}", (part + 1).ToString());

    private static string WithoutTheAddedLines(string said, string guide, int part, int count)
    {
        if (count == 1) return said;
        string opening = Line("opening", guide, part, count) + "\n\n";
        string closing = "\n" + Line(part == count ? "last" : "moreToRead", guide, part, count);
        Assert.StartsWith(opening, said, StringComparison.Ordinal);
        Assert.EndsWith(closing, said, StringComparison.Ordinal);
        return said[opening.Length..^closing.Length];
    }

    private Dictionary<string, string> Contents()
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories))
            found[file] = Convert.ToHexString(File.ReadAllBytes(file));
        return found;
    }

    // ---- The list --------------------------------------------------------

    /// <summary>The names the description gives are the guides shipped, and no other.</summary>
    [Fact]
    public void TheDescriptionNamesEveryGuideShipped()
    {
        string description = Tool.GetCustomAttribute<System.ComponentModel.DescriptionAttribute>()!.Description;
        var named = new List<string>();
        foreach (string line in description.Split('\n'))
            if (line.StartsWith("- ", StringComparison.Ordinal)) named.Add(line[2..]);
        Assert.Equal(GuidesInTheRepository(), named);
    }

    /// <summary>Every guide a message tells an assistant to read is one of them.</summary>
    [Fact]
    public void EveryGuideTheMessagesNameIsServed()
    {
        var named = Rule["namedInTheMessages"]!.AsArray();
        Assert.NotEmpty(named);
        foreach (var guide in named)
            Assert.Contains($"---\nname: {guide}\n", Said(Tools().ReadGuide(guide!.ToString())), StringComparison.Ordinal);
    }

    // ---- The answer ------------------------------------------------------

    /// <summary>
    /// Each guide's parts, without their added lines, are its SKILL.md exactly;
    /// a guide in one part has nothing added.
    /// </summary>
    [Fact]
    public void EveryGuideIsHandedOverWhole()
    {
        foreach (string guide in GuidesInTheRepository())
        {
            int count = PartsOf(guide);
            string joined = "";
            for (int part = 1; part <= count; part++)
                joined += WithoutTheAddedLines(Said(Tools().ReadGuide(guide, part)), guide, part, count);
            Assert.True(string.Equals(Shipped(guide), joined, StringComparison.Ordinal), $"{guide} is not handed over as it is shipped");
        }
    }

    /// <summary>
    /// The guide the opening message asks for comes in parts: asked for with no
    /// part, the first, with what to ask for next; and the last one says so.
    /// </summary>
    [Fact]
    public void APartSaysWhichItIsAndHowToAskForTheNext()
    {
        const string guide = "plantoir-page-authoring";
        int count = PartsOf(guide);
        Assert.True(count > 1);
        string first = Said(Tools().ReadGuide(guide));
        Assert.StartsWith(Line("opening", guide, 1, count) + "\n\n", first, StringComparison.Ordinal);
        Assert.EndsWith("\n" + Line("moreToRead", guide, 1, count), first, StringComparison.Ordinal);
        string last = Said(Tools().ReadGuide(guide, count));
        Assert.StartsWith(Line("opening", guide, count, count) + "\n\n", last, StringComparison.Ordinal);
        Assert.EndsWith("\n" + Line("last", guide, count, count), last, StringComparison.Ordinal);
    }

    /// <summary>The made-up guide: cut at its <c>## </c> lines, never inside a code block.</summary>
    [Fact]
    public void AGuideIsCutOnlyWhereASectionStarts()
    {
        var example = Rule["cutExample"]!;
        var parts = new List<string>();
        foreach (var part in example["parts"]!.AsArray()) parts.Add(part!.ToString());
        Assert.Equal(parts, AssistGuides.Parts(string.Concat(parts), example["partCharacters"]!.GetValue<int>()));
    }

    /// <summary>A part there is none of is answered with the parts there are.</summary>
    [Fact]
    public void APartThatDoesNotExistIsAnsweredWithTheRightRange()
    {
        const string guide = "plantoir-handouts";
        int count = PartsOf(guide);
        string several = Rule["noSuchPart"]!["several"]!.ToString().Replace("{guide}", guide).Replace("{parts}", count.ToString());
        Assert.Equal(several, Said(Tools().ReadGuide(guide, 0)));
        Assert.Equal(several, Said(Tools().ReadGuide(guide, count + 1)));
        Assert.Equal(Rule["noSuchPart"]!["one"]!.ToString().Replace("{guide}", "plantoir-printing"),
                     Said(Tools().ReadGuide("plantoir-printing", 2)));
    }

    /// <summary>
    /// What is sent for <c>part</c> is read the same way on both computers, in
    /// front of the tool, where the SDK would answer with its own error.
    /// </summary>
    [Fact]
    public void APartThatIsNoWholeNumberIsNoPart()
    {
        var workspace = new AssistWorkspace(_folder, new FakeLauncher());
        var cases = Rule["partAsked"]!["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var each in cases)
        {
            var sent = new Dictionary<string, JsonElement>
            {
                ["guide"] = JsonSerializer.SerializeToElement("plantoir-handouts"),
                ["part"] = JsonSerializer.SerializeToElement(each!["asked"]),
            };
            var front = MissingArguments.InFrontOfTheTool("read_guide", sent, workspace);
            Assert.Null(front.Refusal);
            Assert.Equal(each["reads"]!.GetValue<int>(), front.Arguments!["part"].GetInt32());
        }
        var leftOut = new Dictionary<string, JsonElement> { ["guide"] = JsonSerializer.SerializeToElement("plantoir-handouts") };
        Assert.Same(leftOut, MissingArguments.InFrontOfTheTool("read_guide", leftOut, workspace).Arguments);
    }

    /// <summary>No shipped guide has a section too long for one part, which nothing here would cut.</summary>
    [Fact]
    public void NoPartOfAShippedGuideIsTooLong()
    {
        Assert.Equal(PartCharacters, AssistGuides.PartCharacters);
        foreach (string guide in GuidesInTheRepository())
            foreach (string part in AssistGuides.Parts(Shipped(guide), AssistGuides.PartCharacters))
                Assert.True(part.Length <= PartCharacters, $"{guide}: {part[..60]}");
    }

    /// <summary>A name that is no guide's is answered with the right ones, one a line.</summary>
    [Fact]
    public void AnotherNameIsAnsweredWithTheRightOnes()
    {
        const string asked = "page-authoring";
        var expected = new List<string> { Rule["noSuchGuide"]!["lead"]!.ToString().Replace("{guide}", asked) };
        foreach (string guide in GuidesInTheRepository())
            expected.Add(Rule["noSuchGuide"]!["line"]!.ToString().Replace("{guide}", guide));
        Assert.Equal(string.Join("\n", expected), Said(Tools().ReadGuide(asked)));
    }

    /// <summary>With no copy of its own to read, it says where the same guide is.</summary>
    [Fact]
    public void AGuideThatCannotBeReadSaysWhereItIs() =>
        Assert.Equal(Rule["couldNotRead"]!.ToString().Replace("{guide}", "plantoir-quizzes"),
                     AssistGuides.Answer("plantoir-quizzes", 1, Path.Combine(_folder, "nowhere")));

    // ---- Where it reads --------------------------------------------------

    /// <summary>
    /// The installed server reads the copy the app is built with: the folder
    /// beside the program that <c>Plantoir.csproj</c> puts <c>support</c> in.
    /// </summary>
    [Fact]
    public void TheServerReadsTheCopyBesideTheProgram()
    {
        var tools = new PlantoirTools(new AssistWorkspace(_folder, new FakeLauncher()));
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "Toolchain", "support", "agent_guidance"), tools.GuidanceFolder);
        string project = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Plantoir.csproj"));
        Assert.Contains(@"<Content Include=""..\..\support\**""", project, StringComparison.Ordinal);
        Assert.Contains(@"Link=""Toolchain\support\%(RecursiveDir)", project, StringComparison.Ordinal);
    }

    // ---- What it may do --------------------------------------------------

    /// <summary>Read-only, never shown to the built-in assistant, and nothing in the working folder is different afterwards.</summary>
    [Fact]
    public void ItOnlyReads()
    {
        Assert.True(Tool.GetCustomAttribute<McpServerToolAttribute>()!.ReadOnly);
        Assert.DoesNotContain("read_guide", AssistAgent.ForTheLocalModel);
        var before = Contents();
        Tools().ReadGuide("plantoir-printing");
        Assert.Equal(before, Contents());
    }
}
