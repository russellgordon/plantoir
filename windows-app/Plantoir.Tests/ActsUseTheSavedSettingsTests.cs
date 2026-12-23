using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #357 (mac #335): every act that sends a site somewhere or sets a deploy
/// reads the SAVED settings — <c>shared-rules.json → actsUseTheSavedSettings</c>
/// (8 cases) — and #272's saved-settings sentences are the contract's.
/// The window's in-memory copy is the case's <c>saved</c> plus
/// <c>unsavedInWindow</c>; the act reads through <see cref="SavedSettings.Read"/>.
/// </summary>
public class ActsUseTheSavedSettingsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("saved-settings-").FullName;
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    [Fact]
    public void EveryCaseActsOnTheSavedSettings()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["actsUseTheSavedSettings"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 7);
        foreach (var c in cases)
        {
            string name = c!["name"]!.ToString();
            string courseDir = Path.Combine(_root, Guid.NewGuid().ToString("N"), "ICS3U");
            Directory.CreateDirectory(Path.Combine(courseDir, "section1"));
            string folder = Path.Combine(_root, "site-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string Filled(string json) => json.Replace("{folder}", folder.Replace("\\", "\\\\"));

            var saved = JObject.Parse(Filled(c["saved"]!.ToJsonString()));
            saved["course_code"] = "ICS3U"; saved["section_numbers"] = new JArray(1);
            string configPath = Path.Combine(courseDir, "course_config.json");
            File.WriteAllText(configPath, saved.ToString());
            var window = new Course("ICS3U", courseDir, CourseConfiguration.Load(configPath));
            foreach (var pair in JObject.Parse(Filled(c["unsavedInWindow"]!.ToJsonString())))
                window.Configuration.Values[pair.Key] = pair.Value!.DeepClone();
            if (c["savedFileIsNotJSON"]?.GetValue<bool>() == true) File.WriteAllText(configPath, "not { json");

            var readAtTheAct = SavedSettings.Read(window);
            var expect = c["expect"]!;
            if (expect["refusal"]?.ToString() == "settingsCouldNotBeReadToDeploy")
            {
                Assert.True(readAtTheAct is null, name);   // refused; the window's copy is never used instead
                continue;
            }
            Assert.True(readAtTheAct is not null, name);
            foreach (var type in (c["savedDeployedBefore"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray()).Select(t => t!.ToString()))
                if (DeployCommand.FirstDeployMarkerPath(1, readAtTheAct!, type) is { } marker)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
                    File.WriteAllText(marker, "site");
                }

            if (expect["destinations"] is { } destinations)
                Assert.True(destinations.AsArray().Select(d => d!.ToString())
                    .SequenceEqual(readAtTheAct!.Configuration.AllDeployDestinations.Select(d => d.Type)), name);
            if (expect["schedulable"] is { } schedulable)
                Assert.True((ScheduledDeploy.Problem(readAtTheAct!, 1, DateTime.Now.AddDays(1), DateTime.Now) is null) ==
                            schedulable.GetValue<bool>(), name);
        }
    }

    [Fact]
    public void TheSentencesAreTheContracts()
    {
        var names = ContractLoader.LoadJson("shared-rules.json")["specialNames"]!;
        string Message(string key) => names[key]!["message"]!.ToString();
        Assert.Equal(Message("settingsCouldNotBeReadToDeploy").Replace("{course}", "ICS3U"), SavedSettings.CouldNotBeReadToDeploy("ICS3U"));
        Assert.Equal(Message("settingsSavedWhilePreviewing"), SavedSettings.SavedWhilePreviewing);
        Assert.Equal(Message("settingsSavedWhilePublishing"), SavedSettings.SavedWhilePublishing);
        Assert.Equal(Message("settingsPreviewAgainNothingOpen"), SavedSettings.PreviewAgainNothingOpen);
    }

    /// <summary>#986: no act speaks of settings not saved, and none of the retired trail lines is left.</summary>
    [Fact]
    public void NoActSpeaksOfUnsavedSettings()
    {
        foreach (string project in new[] { "Plantoir", "Plantoir.Core" })
        {
            foreach (string file in Directory.GetFiles(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", project), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)) continue;
                string source = File.ReadAllText(file);
                foreach (string gone in new[] { "Course Settings has changes you have not saved", "settings save held back", "exclusions reverted",
                                                "preview started with unsaved settings", "deploy used the saved settings", "AnyCopyHasUnsavedChanges" })
                    Assert.False(source.Contains(gone, StringComparison.Ordinal), $"{Path.GetFileName(file)}: {gone}");
            }
        }
    }
}
