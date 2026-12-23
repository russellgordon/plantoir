using System.Text.Json.Nodes;
using System.Text;
using Plantoir.Core.Catalogs;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.Tests;

public class WorkspaceClassifyTests
{
    [Fact]
    public void ReadyWhenLauncherPresent()
    {
        string root = Temp();
        try
        {
            File.WriteAllText(Path.Combine(root, "preview.ps1"), "x");
            Assert.Equal(WorkspaceState.Ready, Workspace.Classify(root));
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public void EmptyFolderCanBeInitializedIgnoringShellDroppings()
    {
        string root = Temp();
        try
        {
            File.WriteAllText(Path.Combine(root, "desktop.ini"), "x");
            File.WriteAllText(Path.Combine(root, "Thumbs.db"), "x");
            Assert.Equal(WorkspaceState.CanBeInitialized, Workspace.Classify(root));
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public void NonEmptyNonWorkspaceIsUnrecognized()
    {
        string root = Temp();
        try
        {
            File.WriteAllText(Path.Combine(root, "my-thesis.docx"), "x");
            Assert.Equal(WorkspaceState.Unrecognized, Workspace.Classify(root));
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public void NoMatchesMessageOnlyWhenSomethingWasHidden()
    {
        Assert.True(Workspace.ShowsNoFilterMatches("MPM2D", courseCount: 3, matchCount: 0));
        Assert.False(Workspace.ShowsNoFilterMatches("MPM2D", courseCount: 0, matchCount: 0));   // empty workspace
        Assert.False(Workspace.ShowsNoFilterMatches("  ", courseCount: 3, matchCount: 0));       // blank filter
        Assert.False(Workspace.ShowsNoFilterMatches("ICS", courseCount: 3, matchCount: 2));      // has matches
    }

    [Fact]
    public void NewWindowFolderRule()
    {
        Assert.Null(Workspace.FolderForNewWindow(System.Array.Empty<string>(), null));
        Assert.Equal(@"C:\b", Workspace.FolderForNewWindow(new[] { @"C:\a", @"C:\b" }, @"C:\b"));
        Assert.Equal(@"C:\a", Workspace.FolderForNewWindow(new[] { @"C:\a", @"C:\b" }, @"C:\gone"));
    }

    private static string Temp()
    {
        string path = Path.Combine(Path.GetTempPath(), "ws-" + System.Guid.NewGuid());
        Directory.CreateDirectory(path);
        return path;
    }
}

public class ToolchainMirrorTests
{
    [Fact]
    public void SyncDirectoryRemovesExtraneousFiles()
    {
        string root = Path.Combine(Path.GetTempPath(), "mirror-" + System.Guid.NewGuid());
        try
        {
            string source = Path.Combine(root, "src");
            string dest = Path.Combine(root, "dest");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(dest);
            File.WriteAllText(Path.Combine(source, "keep.txt"), "new");
            File.WriteAllText(Path.Combine(dest, "keep.txt"), "old");
            File.SetLastWriteTimeUtc(Path.Combine(dest, "keep.txt"), DateTime.UtcNow.AddMinutes(-10));
            File.WriteAllText(Path.Combine(dest, "stale.txt"), "remove me");   // changes the hash for nothing

            var result = ToolchainMirror.SyncDirectory(source, dest);

            Assert.Equal("new", File.ReadAllText(Path.Combine(dest, "keep.txt")));
            Assert.False(File.Exists(Path.Combine(dest, "stale.txt")));   // extraneous file gone
            Assert.Equal(2, result.Changed);   // one copy, one delete
            Assert.Equal(0, result.Failed);
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }


    [Fact]
    public void RefreshLaunchersOnlyTouchesExistingDifferingFiles()
    {
        string root = Path.Combine(Path.GetTempPath(), "mirror-" + System.Guid.NewGuid());
        try
        {
            string bundled = Path.Combine(root, "bundled");
            string workspace = Path.Combine(root, "ws");
            Directory.CreateDirectory(bundled);
            Directory.CreateDirectory(workspace);
            File.WriteAllText(Path.Combine(bundled, "preview.ps1"), "new version");
            File.WriteAllText(Path.Combine(bundled, "setup.ps1"), "new setup");
            // Only preview.ps1 exists in the workspace — setup.ps1 must NOT be created.
            File.WriteAllText(Path.Combine(workspace, "preview.ps1"), "old version");

            var refreshed = ToolchainMirror.RefreshLaunchers(workspace, bundled);

            Assert.Contains("preview.ps1", refreshed);
            Assert.DoesNotContain("setup.ps1", refreshed);
            Assert.False(File.Exists(Path.Combine(workspace, "setup.ps1")));
            Assert.Equal("new version", File.ReadAllText(Path.Combine(workspace, "preview.ps1")));
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }
}

public class CatalogTests
{
    [Fact]
    public void TwelvePresetEmojis() => Assert.Equal(12, EmojiCatalog.Presets.Count);

    [Fact]
    public void EighteenBundledFonts() => Assert.Equal(18, FontCatalog.BundledFontFiles.Count);

    [Fact]
    public void LocaleDisplayNames()
    {
        Assert.Equal(27, LocaleCatalog.Codes.Count);
        Assert.Equal("nb-NO", LocaleCatalog.Codes[0]);   // deliberately first
        Assert.Equal("en-US — English (United States)", LocaleCatalog.DisplayName("en-US"));
    }

    /// <summary>
    /// The settings preview hands WinUI only the font files the social card may
    /// open (<c>shared-rules.json</c>, <c>socialCardFonts</c>; #809): a name in a
    /// course's settings is never joined into a path unless Plantoir offers it.
    /// A value that is not text never reaches here (the settings hold text).
    /// </summary>
    [Fact]
    public void OnlyTheContractsFontsHaveAFileToPreview()
    {
        JsonNode rules = ContractLoader.LoadJson("shared-rules.json")["socialCardFonts"]!;
        JsonObject fonts = rules["fonts"]!.AsObject();
        foreach (var (name, file) in fonts) Assert.Equal((string)file!, FontCatalog.BundledFile(name));

        int ran = 0;
        foreach (JsonNode? one in rules["cases"]!.AsArray())
            foreach (string part in new[] { "header", "body" })
            {
                JsonNode? value = one![part];
                if (value is not null && value.GetValueKind() != System.Text.Json.JsonValueKind.String) continue;
                string? name = (string?)value;
                // The card falls back to Inter; the preview to the system font (no file).
                string? expected = fonts.ContainsKey((name ?? "").Trim()) ? (string)one[part + "File"]! : null;
                Assert.True(FontCatalog.BundledFile(name) == expected, $"{one["name"]}: {part} “{name}”");
                ran++;
            }
        Assert.True(ran >= 25, $"only {ran} names were tried");
    }

    /// <summary>The preview asks that rule and builds no file name of its own.</summary>
    [Fact]
    public void TheFontPreviewAsksTheRule()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "FormBuilders.cs"));
        int start = source.IndexOf("public static FontFamily BundledFontFamily(", StringComparison.Ordinal);
        string body = source[start..source.IndexOf("/// <summary>", start, StringComparison.Ordinal)];
        Assert.Contains("if (FontCatalog.BundledFile(familyName) is not { } file) return new FontFamily(\"Segoe UI\");", body);
        Assert.DoesNotContain("FileBaseName", body);
    }

    [Fact]
    public void FontFileNameStripsSpaces() => Assert.Equal("SourceSans3", FontCatalog.FileBaseName("Source Sans 3"));

    /// <summary>
    /// #648 (mac #629, <c>BundledFontTests.testTheSystemPairingIsNotLabelledOrPreviewedAsHelvetica</c>):
    /// the system choice is still stored as "Helvetica, Arial", but its label
    /// names neither, because the site shows each device's own font.
    /// </summary>
    [Fact]
    public void SystemPairingLabel()
    {
        string label = FontCatalog.PairingLabel("Helvetica, Arial", "Helvetica, Arial");
        Assert.Equal("System fonts (each device's own)", label);
        Assert.StartsWith("System fonts", label);
        Assert.DoesNotContain("Helvetica", label);
        Assert.DoesNotContain("Arial", label);
        Assert.Contains(FontCatalog.Pairings, pairing => pairing.Header == "Helvetica, Arial" && pairing.Body == "Helvetica, Arial");
    }

    [Fact]
    public void ColourSchemeParsesArrayOrWrappedAndSwatches()
    {
        string json = """
            [{"id":"quartz-standard","name":"Quartz","colors":{"lightMode":{
              "secondary":"#284b63","tertiary":"#84a59d","dark":"#2b2b2b","light":"#faf8f8"}}}]
            """;
        var schemes = ColourSchemeCatalog.Parse(Encoding.UTF8.GetBytes(json));
        Assert.Single(schemes);
        Assert.Equal(new[] { "#284b63", "#84a59d", "#2b2b2b", "#faf8f8" }, schemes[0].SwatchValues);
    }
}
