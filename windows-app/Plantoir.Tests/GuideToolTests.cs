using System.Reflection;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Mcp;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// <c>read_guide</c> (#1243): an outside assistant is handed a guide's whole
/// text. <c>assist-cases.json</c> → <c>outsideAssistantTools.guides</c>, which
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
            Assert.StartsWith($"---\nname: {guide}\n", Said(Tools().ReadGuide(guide!.ToString())), StringComparison.Ordinal);
    }

    // ---- The answer ------------------------------------------------------

    /// <summary>Each guide's SKILL.md, whole, and nothing around it.</summary>
    [Fact]
    public void EveryGuideIsHandedOverWhole()
    {
        foreach (string guide in GuidesInTheRepository())
            Assert.True(Shipped(guide) == Said(Tools().ReadGuide(guide)), $"{guide} is not handed over as it is shipped");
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
                     AssistGuides.Answer("plantoir-quizzes", Path.Combine(_folder, "nowhere")));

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

    /// <summary>Claude Code is told to show the longest guide, and not to keep it in a file.</summary>
    [Fact]
    public void TheLongestGuideIsUnderTheLengthTheToolDeclares()
    {
        var limit = Rule["largestAnswer"]!;
        double characters = limit["characters"]!.GetValue<double>();
        var declared = Assert.Single(Tool.GetCustomAttributes<McpMetaAttribute>());
        Assert.Equal(limit["key"]!.ToString(), declared.Name);
        Assert.Equal(characters, JsonNode.Parse(declared.JsonValue)!.GetValue<double>());
        foreach (string guide in GuidesInTheRepository()) Assert.True(Shipped(guide).Length < characters, guide);
    }
}
