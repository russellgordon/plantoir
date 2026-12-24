using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #986 d: a typed value that cannot be kept puts itself right when its edit
/// ends, a refused domain staying in its box, marked (<c>course-management.json</c> →
/// <c>defaultCourseName.whenEmptied</c>; <c>shared-rules.json</c> →
/// <c>savingSettings.customDomainAtTheEndOfAnEdit</c>).
/// </summary>
public sealed partial class SettingsAutosaveTests
{
    // ---- Computed properties -------------------------------------------------------

    private static JsonNode DomainRule =>
        ContractLoader.LoadJson("shared-rules.json")["savingSettings"]!["customDomainAtTheEndOfAnEdit"]!;

    private const string Domains = "custom_domains";

    // ---- Functions -----------------------------------------------------------------

    /// <summary>Types in section 1's domain field, as the form does at each keystroke.</summary>
    private void TypeDomain(string typed, string destination = "netlify")
    {
        _course.Configuration.SetCustomDomain(1, destination, typed);
        _autosave.ValuesChanged();
    }

    private static JObject WithDomain(string domain) => new()
    {
        [Domains] = new JObject { ["sections"] = new JObject { ["section1"] = new JObject { ["netlify"] = domain } } },
    };

    /// <summary>The contract's <c>casesShape</c>: "" under a destination and no entry both mean no domain.</summary>
    private static JToken? WithoutEmptyDomains(JToken? domains)
    {
        if (domains is not JObject stored) return null;
        var compared = (JObject)stored.DeepClone();
        foreach (var section in ((JObject)compared["sections"]!).Properties())
        {
            if (section.Value is not JObject perDestination) continue;
            foreach (var destination in perDestination.Properties().ToList())
            {
                if ((string?)destination.Value == "") destination.Remove();
            }
        }
        return compared;
    }

    // ---- The course name -------------------------------------------------------------

    [Fact]
    public async Task AnEmptiedCourseNameStaysEmptyInTheFileAndIsShownByItsCodeAsOneStep()
    {
        var cases = ContractLoader.LoadJson("course-management.json")["defaultCourseName"]!["whenEmptied"]!["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        var wrong = new List<string>();
        foreach (JsonNode? one in cases)
        {
            Open(new JObject { ["course_code"] = one!["code"]!.ToString(), ["course_name"] = one["before"]!.ToString() });
            int before = Steps().Count;
            await InTheWindow(() =>
            {
                _autosave.EditBegan("name", "course_name");
                Set("course_name", one["typed"]!.ToString());
                _autosave.FieldWasLeft("name");
            });
            string name = (string?)OnDisk()["course_name"] ?? "absent";
            int steps = Steps().Count - before;
            string shown = CourseConfiguration.Load(ConfigPath).ShownCourseName;
            if (name != one["kept"]!.ToString() || shown != one["expect"]!.ToString() || steps != (int)one["steps"]!)
                wrong.Add($"{one.ToJsonString()}: \"{name}\", shown \"{shown}\", {steps} steps");
        }
        Assert.True(wrong.Count == 0, string.Join(" | ", wrong));
    }

    [Fact]
    public async Task AnEmptiedNameWaitsWhileItIsEditedAndUndoGivesTheEarlierNameBack()
    {
        await InTheWindow(() =>
        {
            _autosave.EditBegan("name", "course_name");
            Set("course_name", "");
            Set("show_reading_time", true);
        });
        Assert.Equal("", (string?)Values["course_name"]);
        Assert.Equal("Computer Science", (string?)OnDisk()["course_name"]);

        await InTheWindow(() => _autosave.EditEnded("name"));   // Return: the field keeps the keyboard
        Assert.Equal("", (string?)Values["course_name"]);
        Assert.Equal("", (string?)OnDisk()["course_name"]);

        Assert.Equal(UndoOutcomeKind.Undone, Door().Undo().Kind);
        Assert.Equal("Computer Science", (string?)OnDisk()["course_name"]);
    }

    /// <summary>No name in the file, however that is written there, and none in the box: nothing is written, and it is no step.</summary>
    [Theory]
    [InlineData("  \"course_name\": \"\"")]
    [InlineData("  \"course_name\": \"   \"")]
    [InlineData(null)]
    public async Task EmptyingANameThatWasAlreadyEmptyWritesNothing(string? line)
    {
        const string named = "  \"course_name\": \"Computer Science\"";
        string file = File.ReadAllText(ConfigPath);
        Assert.Contains(named, file);
        File.WriteAllText(ConfigPath, line is null ? file.Replace(named + ",\n", "") : file.Replace(named, line));
        byte[] opened = File.ReadAllBytes(ConfigPath);
        _course = new Course("ICS3U", CourseFolder, CourseConfiguration.Load(ConfigPath));
        OpenThePage();
        int before = Steps().Count;

        await InTheWindow(() =>
        {
            _autosave.EditBegan("name", "course_name");
            Set("course_name", "x");
            Set("course_name", "");
            _autosave.FieldWasLeft("name");
        });

        Assert.Equal(opened, File.ReadAllBytes(ConfigPath));
        Assert.Equal(before, Steps().Count);
        Assert.Equal("Intro to Comp Sci", _course.Configuration.ShownCourseName);
    }

    // ---- The custom domain -----------------------------------------------------------

    [Fact]
    public void WhatCanBeAnAddressIsTheContracts()
    {
        var wrong = new List<string>();
        foreach (JsonNode? one in DomainRule["canBeAnAddress"]!.AsArray())
        {
            if (CourseConfiguration.CanBeAnAddress(one!["value"]!.ToString()) != (bool)one["expect"]!) wrong.Add(one.ToJsonString());
        }
        Assert.True(wrong.Count == 0, string.Join(" | ", wrong));
    }

    /// <summary>
    /// #1154 and ruling 209.4: when the box is marked is the contract's, over a
    /// good setting or the one a case says was found. MUST FAIL with a stored
    /// address that cannot be one left unmarked.
    /// </summary>
    [Fact]
    public void WhenTheDomainBoxIsMarkedIsTheContracts()
    {
        JsonArray cases = DomainRule["markedCases"]!.AsArray();
        Assert.NotEmpty(cases);
        var wrong = new List<string>();
        foreach (JsonNode? one in cases)
        {
            string found = one!["found"]?.ToString() ?? "old.school.ca";
            string typed = one["typed"]?.ToString() ?? found;
            var box = new CustomDomainEntry();
            box.Take(typed, found);
            if ((bool)one["editHasEnded"]!) box.EditEnded();
            bool marked = (bool)one["marked"]!;
            if (box.IsMarked(found) != marked || (marked && box.Shown(found) != typed)) wrong.Add(one.ToJsonString());
        }
        Assert.True(wrong.Count == 0, string.Join(" | ", wrong));
        Assert.Equal(ContractLoader.LoadJson("shared-rules.json")["courseSettingsWording"]!["customDomainNotPossible"]!.ToString(),
                     CourseSettingsWording.CustomDomainNotPossible);
    }

    [Fact]
    public void ARefusedDomainStaysInItsBoxUntilItCanBeOne()
    {
        const string good = "old.school.ca";
        var box = new CustomDomainEntry();
        box.Take("nowhere", good);
        box.EditEnded();
        Assert.Equal("nowhere", box.Shown(good));   // the setting has gone back; the box has not
        Assert.Equal(CourseSettingsWording.CustomDomainNotPossible, box.Problem(good));
        box.Take("nowhere2", good);
        Assert.True(box.IsMarked(good));            // once marked, until it can be one
        box.Take("nowhere.ca", "nowhere2");
        Assert.False(box.IsMarked("nowhere2"));
        box.EditEnded();
        Assert.Equal("kept.ca", box.Shown("kept.ca"));

        // The setting typed back exactly takes the mark away too.
        box.Take("no where", good);
        Assert.True(box.IsMarked(good));
        box.Take(good, good);
        Assert.Null(box.Problem(good));

        // What a released version stored, changed and put back as it was found.
        var found = new CustomDomainEntry();
        found.Take("ics3", "ics3u");
        found.Take("ics3u", "ics3");
        found.EditEnded();
        Assert.True(found.IsMarked("ics3u"));
        Assert.Equal("kept.ca", found.Shown("kept.ca"));   // nothing was changed: the box shows the setting

        // Changed to another that cannot be one, the setting is emptied: what was found, typed again, is then typed.
        found.Take("my site", "ics3u");
        found.EditEnded();
        found.Take("ics3u", "");
        found.EditEnded();
        Assert.Equal("ics3u", found.Shown(""));
        Assert.True(found.IsMarked(""));

        // The same when the setting was emptied on the way to another app, the keyboard still in the box.
        var away = new CustomDomainEntry();
        away.Take("my site", "ics3u");
        away.SettingIsNow("");
        away.Take("ics3u", "");
        away.EditEnded();
        Assert.Equal("ics3u", away.Shown(""));
        Assert.True(away.IsMarked(""));

        // Advanced closed (ruling 209.24D): what was typed goes, and the box is as its setting is.
        found.Drop();
        Assert.Equal("", found.Shown(""));
        Assert.False(found.IsMarked(""));
    }

    /// <summary>
    /// Ruling 209.4: when Advanced opens by itself is the contract's. MUST FAIL
    /// with it left closed, or opened again over the teacher.
    /// </summary>
    [Fact]
    public void WhenAdvancedOpensByItselfIsTheContracts()
    {
        JsonArray cases = DomainRule["advancedOpens"]!["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        var wrong = new List<string>();
        foreach (JsonNode? one in cases)
        {
            var sections = new JObject();
            foreach (var (section, domain) in one!["domains"]!.AsObject())
                sections["section" + section] = new JObject { ["netlify"] = domain!.ToString() };
            Open(new JObject { ["deploy_target"] = "netlify", [Domains] = new JObject { ["sections"] = sections } });
            var chosen = new ChosenSection();
            bool open = false;
            foreach (JsonNode? step in one["steps"]!.AsArray())
            {
                if (step!["shows"] is not { } shows) open = false;
                else if (chosen.OpensAdvanced((int)shows, _course.Configuration)) open = true;
                if (open != (bool)step["open"]!) wrong.Add($"{one["name"]}: {step.ToJsonString()}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join(" | ", wrong));
    }

    /// <summary>
    /// Ruling 209.4: a domain a released version stored, gone through and left
    /// as it was, writes nothing. MUST FAIL with a found one put right.
    /// </summary>
    [Fact]
    public async Task AStoredImpossibleDomainLeftAsItWasFoundIsNotWritten()
    {
        Open(WithDomain("ics3u"));
        byte[] opened = File.ReadAllBytes(ConfigPath);
        int before = Steps().Count;
        await InTheWindow(() => { _autosave.EditBegan("domain", Domains); _autosave.FieldWasLeft("domain"); });
        await InTheWindow(() =>
        {
            _autosave.EditBegan("domain", Domains);
            TypeDomain("ics3");
            TypeDomain("ics3u");
            _autosave.FieldWasLeft("domain");
        });
        Assert.Equal(opened, File.ReadAllBytes(ConfigPath));
        Assert.Equal(before, Steps().Count);
        Assert.Equal("ics3u", _course.Configuration.CustomDomain(1));
    }

    [Fact]
    public async Task ADomainThatCannotBeAnAddressGoesBackToTheLastGoodOneWhenItsEditEnds()
    {
        var wrong = new List<string>();
        foreach (JsonNode? one in DomainRule["cases"]!.AsArray())
        {
            var file = new JObject
            {
                ["deploy_target"] = "netlify",
                ["additional_deploy_targets"] = new JArray(new JObject { ["type"] = "cloudflare_pages" }),
            };
            if (one!["before"] is { } stored) file[Domains] = Token(stored);
            Open(file);
            string bytes = File.ReadAllText(ConfigPath);
            int before = Steps().Count;
            string destination = one["destination"]!.ToString();
            await InTheWindow(() =>
            {
                _autosave.EditBegan("domain", Domains);
                TypeDomain("half typed", destination);
                TypeDomain(one["typed"]!.ToString(), destination);
                _autosave.FieldWasLeft("domain");
            });
            int steps = Steps().Count - before;
            JToken? expected = WithoutEmptyDomains(one["after"] is { } after ? Token(after) : null);
            bool same = JToken.DeepEquals(expected, WithoutEmptyDomains(OnDisk()[Domains]))
                        && JToken.DeepEquals(expected, WithoutEmptyDomains(Values[Domains]));
            if (!same || steps != (int)one["steps"]! || (steps == 0 && File.ReadAllText(ConfigPath) != bytes))
                wrong.Add($"{one["name"]}: {OnDisk()[Domains]?.ToString(Newtonsoft.Json.Formatting.None) ?? "absent"}, {steps} steps");
        }
        Assert.True(wrong.Count == 0, string.Join(" | ", wrong));
    }

    [Fact]
    public async Task AGoodDomainThatCouldNotBeWrittenIsStillTheLastGoodOne()
    {
        Open(WithDomain("old.school.ca"));
        _failures.Enqueue(new IOException("one"));
        _failures.Enqueue(new IOException("two"));
        await InTheWindow(() =>
        {
            _autosave.EditBegan("domain", Domains);
            TypeDomain("new.school.ca");
            _autosave.EditEnded("domain");
        });
        Assert.True(_autosave.HasSomethingToTryAgain);

        await InTheWindow(() => { TypeDomain("ne w"); _autosave.FieldWasLeft("domain"); });

        Assert.Equal("new.school.ca", _course.Configuration.CustomDomain(1));
        Assert.True(JToken.DeepEquals(WithDomain("new.school.ca")[Domains], OnDisk()[Domains]));
        Assert.False(_autosave.HasSomethingToTryAgain);
    }

    [Fact]
    public async Task TryAgainNeverWritesAHalfTypedDomainAndWritesAnEmptiedNameEmpty()
    {
        foreach (var (key, typed) in new[] { (Domains, "good.school.ca"), ("course_name", "Typed") })
        {
            Open(WithDomain("old.school.ca"));
            _failures.Enqueue(new IOException("one"));
            _failures.Enqueue(new IOException("two"));
            void Type(string text)
            {
                if (key == Domains) TypeDomain(text);
                else Set(key, text);
            }
            await InTheWindow(() => { _autosave.EditBegan("field", key); Type(typed); _autosave.EditEnded("field"); });
            await InTheWindow(() => { Type(key == Domains ? "half" : ""); _autosave.WriteWhatWasNotWritten(); });
            string written = key == Domains
                ? (string)OnDisk()[Domains]!["sections"]!["section1"]!["netlify"]!
                : (string)OnDisk()[key]!;
            Assert.Equal(key == Domains ? "good.school.ca" : "", written);
        }
    }

    [Fact]
    public async Task AfterAnUndoTheLastGoodDomainIsWhatTheUndoGaveBack()
    {
        Open(WithDomain("old.school.ca"));
        await InTheWindow(() => { _autosave.EditBegan("domain", Domains); TypeDomain("new.school.ca"); _autosave.FieldWasLeft("domain"); });
        Assert.Equal(UndoOutcomeKind.Undone, Door().Undo().Kind);
        int steps = Steps().Count;
        await InTheWindow(() =>
        {
            Assert.True(_course.Configuration.RereadIfNothingUnsaved(ConfigPath));
            _autosave.SettingsWereReadAgain();
            _autosave.EditBegan("domain", Domains);
            TypeDomain("nowhere");
            _autosave.FieldWasLeft("domain");
        });
        Assert.Equal("old.school.ca", _course.Configuration.CustomDomain(1));
        Assert.Equal(steps, Steps().Count);
    }

    // ---- A removal (#986 f) ------------------------------------------------------------

    /// <summary>
    /// Taking a folder off a list changes the list, what is excluded and the
    /// marks pool together: one step, and one Undo gives the file back byte
    /// for byte on a course read again from disk.
    /// </summary>
    [Theory]
    [InlineData("Tasks", "shared", """["Tasks","Tests"]""")]                 // counts for marks, the course asked
    [InlineData("Tasks", "shared", null)]                                    // counts for marks, never asked
    [InlineData("Ontario Curriculum", "shared", """["Tasks"]""")]            // a curriculum folder, the map off
    [InlineData("Labs", "per_section", """["Tasks","Labs"]""")]
    public async Task ARemovalIsOneStepAndUndoTakesItAllBack(string name, string scope, string? graded)
    {
        string listKey = scope == CourseConfiguration.SharedScope ? "shared_folders" : "per_section_folders";
        foreach (string folder in new[] { "Tasks", "Tests", "Ontario Curriculum", "section1/All Classes", "section1/Labs" })
            Directory.CreateDirectory(Path.Combine(CourseFolder, folder));
        var file = new JObject
        {
            ["shared_folders"] = new JArray("Tasks", "Tests", "Ontario Curriculum"),
            ["per_section_folders"] = new JArray("All Classes", "Labs"),
            ["include_curriculum_coverage"] = new JObject { ["sections"] = new JObject { ["section1"] = false } },
        };
        if (graded is not null) file["graded_folders"] = JArray.Parse(graded);
        Open(file);
        byte[] opened = File.ReadAllBytes(ConfigPath);

        await InTheWindow(() =>
        {
            // The list's own order (FormBuilders.StringListEditor): the name off the list, then what the page records.
            Values[listKey] = new JArray(Values[listKey]!.Select(one => (string)one!).Where(one => one != name));
            CourseSettingsExclusions.RecordExclusion(_course.Configuration, "ICS3U", CourseFolder, scope, "folder", name);
            _autosave.ValuesChanged();
        });

        Assert.Single(Steps());
        Assert.DoesNotContain(name, OnDisk()[listKey]!.Select(one => (string)one!));
        Assert.Contains(name, OnDisk()["excluded_items"]![scope]!.Select(one => (string)one!));
        Assert.DoesNotContain(name, (OnDisk()["graded_folders"] ?? new JArray()).Select(one => (string)one!));
        byte[] removed = File.ReadAllBytes(ConfigPath);

        Assert.Equal(UndoOutcomeKind.Undone, Door().Undo().Kind);
        Assert.Equal(opened, File.ReadAllBytes(ConfigPath));
        Assert.Contains(name, CourseConfiguration.Load(ConfigPath).Values[listKey]!.Select(one => (string)one!));
        Assert.Equal(UndoOutcomeKind.Redone, Door().Redo().Kind);
        Assert.Equal(removed, File.ReadAllBytes(ConfigPath));
    }

    /// <summary>The page draws what was put right, shows an empty name's placeholder, and marks a refused domain's box.</summary>
    [Fact]
    public void ThePageShowsWhatWasPutRightAndMarksARefusedDomain()
    {
        Assert.Contains("new DomainBox(holds, new RefusedEntry(domainBox, fieldId + \"-problem\"), () => Config.CustomDomain(section, destinationType))", View);
        // Ruling 209.24D: closing Advanced drops what is half typed.
        Assert.Contains("_showsAdvanced = false;\n            DropWhatIsHalfTypedInTheDomains();", View);
        Assert.Equal(3, Regex.Matches(View, @"EndTheDomainsEdit\(domain\);|EndTheDomainsEdit\(drawn\?\.Domain\);").Count);
        // Ruling 209.4: Advanced opens by itself, before the section is drawn, and the banner opens its own section.
        Assert.Contains("if (_chosenSection.OpensAdvanced(section, Config)) _showsAdvanced = true;\n        BuildSectionBlock(_sectionArea, section);", View);
        Assert.Contains("if (section is { } chosen) _chosenSection.Choose(chosen);", View);
        Assert.Contains("_sectionToBringIntoView = section;\n", View);
        Assert.Contains("_sectionToBringIntoView = null;\n            marked.StartBringIntoView(", View);
        Assert.Contains("domain.Holds.SettingIsNow(domain.Setting());", View);
        // The section's box goes, and what was refused in it.
        Assert.Contains("EndTheSectionsEdits();\n        _domainEntries.Clear();", View);
        Assert.Contains("putRight: PutRight", View);
        // The box as it is made: ShowTheName sets the placeholder too, but the page first runs it before there is a box.
        Assert.Contains("var nameBox = new TextBox { Text = NameInItsBox(), PlaceholderText = NameWhileThereIsNone() };", View);
        Assert.DoesNotContain("look like a domain", View);
        Assert.DoesNotContain("domainWarning", View);
    }
}
