using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Catalogs;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #986 d: a typed value that cannot be kept puts itself right when its edit
/// ends, and nothing is said (<c>course-management.json</c> →
/// <c>defaultCourseName.whenEmptied</c>; <c>shared-rules.json</c> →
/// <c>savingSettings.customDomainAtTheEndOfAnEdit</c>).
/// </summary>
public sealed partial class SettingsAutosaveTests
{
    // ---- Computed properties -------------------------------------------------------

    private static CourseNameCatalog Titles { get; } = CourseNameCatalog.Load(
        ContractLoader.GetSupportPath("ontario_secondary_courses.json"),
        ContractLoader.GetSupportPath("british_columbia_secondary_courses.json"));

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
    public async Task AnEmptiedCourseNameBecomesTheTitleOfItsCodeElseItsCodeAsOneStep()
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
            if (name != one["expect"]!.ToString() || steps != (int)one["steps"]!) wrong.Add($"{one.ToJsonString()}: \"{name}\", {steps} steps");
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
        Assert.Equal("Intro to Comp Sci", (string?)Values["course_name"]);
        Assert.Equal("Intro to Comp Sci", (string?)OnDisk()["course_name"]);

        Assert.Equal(UndoOutcomeKind.Undone, Door().Undo().Kind);
        Assert.Equal("Computer Science", (string?)OnDisk()["course_name"]);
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
    public async Task TryAgainNeverWritesAHalfTypedDomainOrAnEmptyName()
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
            Assert.Equal(key == Domains ? "good.school.ca" : "Intro to Comp Sci", written);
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

    /// <summary>The page draws what was put right, looks titles up where the wizard does, and says nothing about a domain.</summary>
    [Fact]
    public void ThePageShowsWhatWasPutRightAndSaysNothing()
    {
        Assert.Contains("putRight: PutRight,", View);
        Assert.Contains("CourseNameCatalogs.Shared.DefaultName", View);
        Assert.DoesNotContain("look like a domain", View);
        Assert.DoesNotContain("domainWarning", View);
    }
}
