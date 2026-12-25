using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// Course Settings' shapes on disk: a course only opened differs in nothing
/// from its file, and each per-section control changes its own key alone. The
/// cases are the Mac's golden file <c>course-settings-shapes.json</c>. Also
/// the settings wording and the label-word scan (<c>shared-rules.json</c> →
/// <c>courseSettingsWording</c>, <c>userFacingLabelWords</c>).
/// </summary>
/// <remarks>
/// A change is made through the SAME Core setter the page's control calls
/// (<c>CourseSettingsView.BuildSectionBlock</c>).
/// </remarks>
public sealed class CourseSettingsShapesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("settings-shapes").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private static JsonNode Shapes => JsonNode.Parse(File.ReadAllText(
        Path.Combine(ContractLoader.RepositoryRoot, "mac-app", "Tests", "Goldens", "course-settings-shapes.json")))!;

    /// <summary>baseShape with `set` applied and `remove` removed, read back as a fresh window reads the file.</summary>
    private CourseConfiguration Opened(JsonNode c)
    {
        var shape = JObject.Parse(Shapes["baseShape"]!.ToJsonString());
        var set = JObject.Parse(c["set"]?.ToJsonString() ?? "{}");
        foreach (var property in set.Properties()) shape[property.Name] = property.Value;
        foreach (var key in c["remove"]?.AsArray() ?? new JsonArray()) shape.Remove(key!.ToString());
        Directory.CreateDirectory(CourseFolder);
        File.WriteAllText(Path.Combine(_folder, "wf", Workspace.MarkerLauncher), "");
        File.WriteAllText(ConfigPath, shape.ToString(Newtonsoft.Json.Formatting.Indented), new UTF8Encoding(false));
        return CourseConfiguration.Load(ConfigPath);
    }

    private string CourseFolder => Path.Combine(_folder, "wf", "courses", "ICS3U");
    private string ConfigPath => Path.Combine(CourseFolder, "course_config.json");

    /// <summary>Writes the settings as one step on this test's own list.</summary>
    private void Save(CourseConfiguration config)
    {
        var list = new UndoForThisProcess(Path.Combine(_folder, "state", "undo"), null);
        var door = new UndoDoor(list.Journal, list.Maintainers, trail: list.Trail);
        CourseConfiguration.SaveCourseSettings(new Course("ICS3U", CourseFolder, config), list, door);
    }

    /// <summary>One change, through the setter the dialog's control calls.</summary>
    private void Make(CourseConfiguration config, JsonNode change)
    {
        int section = change["section"]!.GetValue<int>();
        var v = change["value"]!;
        switch (change["key"]!.ToString())
        {
            case "emojis.sections.section<N>": config.SetEmoji(section, v.ToString()); break;
            case "color_schemes.section<N>": config.SetColourSchemeId(section, v.ToString()); break;
            case "fonts.sections.section<N>":
                config.SetFont(section, new FontChoice(v["header"]!.ToString(), v["body"]!.ToString(), v["code"]!.ToString()));
                break;
            case "show_section_marker.sections.section<N>": config.SetShowsSectionMarker(section, v.GetValue<bool>()); break;
            case "show_grade_in_title.sections.section<N>": config.SetShowsGradeInTitle(section, v.GetValue<bool>()); break;
            case "custom_domains.sections.section<N>":
                config.SetCustomDomain(section, change["destinationType"]!.ToString(), v.ToString());
                break;
            default: throw new InvalidOperationException("a per-section key this runner does not know: " + change["key"]);
        }
    }

    [Fact]
    public void AFreshlyOpenedCourseIsClean()
    {
        var cases = Shapes["freshOpenCases"]!.AsArray();
        // A FLOOR, not an exact count, as the mac's XCTAssertGreaterThanOrEqual
        // is: the loop below runs every case the contract carries, so a case
        // proposed from either side is run rather than turning this line red
        // before it is read. Ten since #537 (2026-10-16): a print_blanks of null
        // opens clean, because the getter reads null as Name and Date.
        Assert.True(cases.Count >= 10, $"freshOpenCases has {cases.Count} cases; the contract has carried at least 10 since #537");
        foreach (var c in cases)
        {
            var opened = Opened(c!);
            // Reading every printing setting, the way the form does, must
            // write nothing (#496; case 9 is an unknown blank and place, case 10 a
            // print_blanks of null, #537).
            _ = opened.PrintSchoolName;
            _ = opened.PrintBlanks;
            _ = opened.PrintSchoolNameAt;
            _ = opened.PrintCourseCodeAt;
            Assert.False(opened.HasUnsavedChanges, $"{c!["name"]}: something to write on a fresh open");
        }
    }

    [Fact]
    public void EveryPerSectionChangeIsAChangeAndWritesOnlyItsOwnKey()
    {
        var cases = Shapes["perSectionEditCases"]!.AsArray();
        Assert.Equal(7, cases.Count);
        foreach (var c in cases)
        {
            string name = c!["name"]!.ToString();
            var config = Opened(c);
            Make(config, c["change"]!);
            Assert.True(config.HasUnsavedChanges, $"{name}: nothing to write");

            Save(config);
            var written = JObject.Parse(File.ReadAllText(ConfigPath));
            foreach (var expect in c["written"]!.AsArray().Concat(c["unchanged"]!.AsArray()))
            {
                JToken? at = written;
                foreach (var step in expect!["path"]!.AsArray()) at = at?[step!.ToString()];
                Assert.True(at is not null && JToken.DeepEquals(at, JToken.Parse(expect["value"]!.ToJsonString())),
                    $"{name}: {string.Join(".", expect["path"]!.AsArray())} is {at?.ToString(Newtonsoft.Json.Formatting.None) ?? "absent"}, expected {expect["value"]!.ToJsonString()}");
            }
        }
    }

    [Fact]
    public void TheSettingsWordsAreTheContracts()
    {
        var wording = ContractLoader.LoadJson("shared-rules.json")["courseSettingsWording"]!;
        Assert.Equal(wording["localeLabel"]!.ToString(), CourseSettingsWording.LocaleLabel);
        Assert.Equal(wording["localeCaption"]!.ToString(), CourseSettingsWording.LocaleCaption);
        Assert.Equal(wording["colourSchemeNoneChosen"]!.ToString(), CourseSettingsWording.ColourSchemeNoneChosen);
        // #1070
        var connections = ContractLoader.LoadJson("shared-rules.json")["curriculumRules"]!["connectionForms"]!["courseSettings"]!;
        Assert.Equal(connections["label"]!.ToString(), CourseSettingsWording.ConnectionsLabel);
        Assert.Equal(connections["buttons"]!["listed"]!.ToString(), CourseSettingsWording.ConnectionsButton(CurriculumConnectionForm.Listed));
        Assert.Equal(connections["buttons"]!["folded"]!.ToString(), CourseSettingsWording.ConnectionsButton(CurriculumConnectionForm.Folded));
        Assert.Equal(connections["information"]!.ToString(), CourseSettingsWording.ConnectionsInformation);
        // #595
        Assert.Equal(wording["myProgressHeader"]!.ToString(), CourseSettingsWording.MyProgressHeader);
        Assert.Equal(wording["myProgressInclude"]!.ToString(), CourseSettingsWording.MyProgressInclude);
        Assert.Equal(wording["myProgressHeadingsLabel"]!.ToString(), CourseSettingsWording.MyProgressHeadingsLabel);
        Assert.Equal(wording["myProgressHeadingRepeated"]!.ToString(), CourseSettingsWording.MyProgressHeadingRepeatedTemplate);
    }

    /// <summary>
    /// <c>userFacingLabelWords</c> over this app's views: every string literal
    /// in <c>Plantoir/Views</c> and <c>Plantoir/*.cs</c> (comments skipped, an
    /// interpolation's code skipped) and every label attribute in the XAML —
    /// whole word, case-insensitive. The one exception is the contract's own:
    /// the About window's credit to Quartz, by name.
    /// </summary>
    [Fact]
    public void NoLabelNamesTheMachinery()
    {
        var rule = ContractLoader.LoadJson("shared-rules.json")["userFacingLabelWords"]!;
        var forbidden = rule["forbidden"]!.AsArray().Select(w => Regex.Escape(w!.ToString()));
        var word = new Regex(@"\b(" + string.Join("|", forbidden) + @")\b", RegexOptions.IgnoreCase);
        string app = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");
        var hits = new List<string>();

        foreach (string file in Directory.GetFiles(Path.Combine(app, "Views"), "*.cs").Concat(Directory.GetFiles(app, "*.cs")))
        {
            string[] lines = File.ReadAllLines(file);
            foreach (var (line, literal) in StringLiterals(File.ReadAllText(file)))
            {
                if (!word.IsMatch(literal)) continue;
                if (IsNotALabel(literal, lines[Math.Min(line, lines.Length) - 1])) continue;
                if (Path.GetFileName(file) == "AboutDialog.cs" && literal == "Quartz") continue;   // the credit (exceptions[0])
                hits.Add($"{Path.GetFileName(file)}:{line}: {literal}");
            }
        }
        foreach (string file in Directory.GetFiles(Path.Combine(app, "Views"), "*.xaml").Concat(Directory.GetFiles(app, "*.xaml")))
        {
            string text = Regex.Replace(File.ReadAllText(file), "<!--.*?-->", "", RegexOptions.Singleline);
            foreach (Match m in Regex.Matches(text, "(?:Content|Text|Header|Title|PlaceholderText|ToolTip)=\"([^\"]*)\""))
                if (word.IsMatch(m.Groups[1].Value)) hits.Add($"{Path.GetFileName(file)}: {m.Value}");
        }
        Assert.True(hits.Count == 0, "labels name the machinery (CLAUDE.md rule 1):\n" + string.Join("\n", hits));
    }

    /// <summary>
    /// A literal no teacher reads: a file name, path or address, or text this
    /// app MATCHES in a launcher's output rather than shows. The mac's scope is
    /// "a literal passed straight to a call that puts words on screen"; this
    /// scan reads every literal and sets these aside instead, which errs on the
    /// side of finding more.
    /// </summary>
    private static bool IsNotALabel(string literal, string line) =>
        // A path or an address has no spaces; "Language / region (…)" does, and is a label.
        (!literal.Contains(' ') && (literal.Contains('/') || literal.Contains('\\')))
        || Regex.IsMatch(literal, @"^[\w.-]+\.(json|md|ps1|py|exe|dll)$", RegexOptions.IgnoreCase)
        || Regex.IsMatch(line, @"\.(Contains|StartsWith|EndsWith|IndexOf)\(");

    /// <summary>The string literals of a C# file, comments skipped and interpolation holes removed.</summary>
    private static IEnumerable<(int Line, string Literal)> StringLiterals(string source)
    {
        int i = 0, line = 1;
        while (i < source.Length)
        {
            char ch = source[i];
            if (ch == '\n') { line++; i++; continue; }
            if (ch == '/' && i + 1 < source.Length && source[i + 1] == '/') { while (i < source.Length && source[i] != '\n') i++; continue; }
            if (ch == '/' && i + 1 < source.Length && source[i + 1] == '*')
            {
                int end = source.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? source.Length : end + 2;
                line += source[i..end].Count(c => c == '\n');
                i = end; continue;
            }
            if (ch == '\'') { i += source[i + 1] == '\\' ? 4 : 3; continue; }   // a char literal
            if (ch == '"' || ((ch == '$' || ch == '@') && i + 1 < source.Length && (source[i + 1] == '"' || source[i + 1] is '$' or '@')))
            {
                int start = i;
                bool verbatim = false, interpolated = false;
                while (source[i] is '$' or '@') { verbatim |= source[i] == '@'; interpolated |= source[i] == '$'; i++; }
                if (source[i] != '"') { i++; continue; }
                if (source.AsSpan(i).StartsWith("\"\"\""))
                {
                    int end = source.IndexOf("\"\"\"", i + 3, StringComparison.Ordinal);
                    end = end < 0 ? source.Length : end + 3;
                    string body = source[(i + 3)..Math.Max(i + 3, end - 3)];
                    yield return (line, interpolated ? Regex.Replace(body, @"\{[^{}]*\}", "") : body);
                    line += source[start..end].Count(c => c == '\n');
                    i = end; continue;
                }
                i++;
                var literal = new StringBuilder();
                while (i < source.Length)
                {
                    if (!verbatim && source[i] == '\\') { literal.Append(source, i, Math.Min(2, source.Length - i)); i += 2; continue; }
                    if (source[i] == '"')
                    {
                        if (verbatim && i + 1 < source.Length && source[i + 1] == '"') { literal.Append('"'); i += 2; continue; }
                        i++; break;
                    }
                    if (source[i] == '\n') line++;
                    literal.Append(source[i]); i++;
                }
                string text = literal.ToString();
                yield return (line, interpolated ? Regex.Replace(text, @"\{[^{}]*\}", "") : text);
                continue;
            }
            i++;
        }
    }
}
