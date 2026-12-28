using System.Diagnostics;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;

namespace Plantoir.UiTests;

/// <summary>
/// #870 through the real window and the real build: a course with a folder
/// this account may not open. A preview, then a deploy to a folder on this PC,
/// each stops and says which folder in the contract's words
/// (<c>folderNotOpened</c>); Show in File Explorer is given the folder and
/// leaves the dialog open; Done closes it, and it does not come back; nothing
/// reaches the deploy folder. No deploy host is ever reached.
/// </summary>
[Collection("drives the real app")]
public class CourseFolderNotOpenedUiTests
{
    private const string Code = "UICLOSEDFLD";
    private const string ClosedFolder = "Concepts";
    private static readonly TimeSpan ABuild = TimeSpan.FromMinutes(8);

    private static JsonNode Words => EndToEnd.Contract()["folderNotOpened"]!["words"]!;

    private static string Say(JsonNode template) =>
        EndToEnd.Say(template, ("course", Code), ("section", "1"), ("folder", ClosedFolder));

    /// <summary>Waits for the dialog titled as <paramref name="words"/> says, and checks its words and its buttons.</summary>
    private static AutomationElement TheDialog(DrivenApp app, JsonNode words)
    {
        string title = Say(words["title"]!);
        AutomationElement? Shown() => app.OpenDialog() is { } open && open.Name == title ? open : null;
        Assert.True(app.WaitAnsweringDialogs(() => Shown() is not null, ABuild, except: title),
                    $"no \"{title}\" came up{app.AnsweredSoFar}");
        AutomationElement dialog = Shown()!;
        List<string> said = DrivenApp.TextsUnder(dialog);
        int reasonAt = said.IndexOf(Say(words["reason"]!));
        Assert.True(reasonAt >= 0, "the reason is not said: " + string.Join(" | ", said));
        Assert.True(said.IndexOf(words["advice"]!["windows"]!.ToString()) > reasonAt, "the advice does not follow the reason");
        Assert.Equal(Words["showInFileManager"]!["windows"]!.ToString(),
                     dialog.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))?.Name);
        Assert.Equal(Words["done"]!.ToString(), dialog.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))?.Name);
        return dialog;
    }

    [UiFact]
    public void APreviewAndADeployEachSayWhichFolderCouldNotBeOpened()
    {
        string records = Path.Combine(Path.GetTempPath(), "plantoir-870-" + Guid.NewGuid().ToString("N") + ".txt");
        string published = "";
        string closed = "";
        using var app = new DrivenApp(courses =>
        {
            published = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(courses)!)!, "published");
            Directory.CreateDirectory(published);
            closed = Path.Combine(EndToEnd.WriteCourse(courses, Code, "Closed Folder", new[] { ClosedFolder },
                                                       EndToEnd.PublishesTo(published)), ClosedFolder);
        }, extraArguments: new[] { "--file-explorer-records-to-for-tests", records });
        app.SelectSection(Code, 1);
        app.WillServe(Code, 1);
        Icacls(closed, "/deny", Environment.UserName + ":(RD)");
        try
        {
            app.Find("previewButton", "the Preview button").AsButton().Invoke();
            AutomationElement previews = TheDialog(app, Words["preview"]!);
            previews.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();
            Assert.True(app.WaitAnsweringDialogs(() => File.Exists(records) && new FileInfo(records).Length > 0, TimeSpan.FromSeconds(15), except: previews.Name),
                        "Show in File Explorer opened nothing");
            Assert.Equal("reveal\t" + closed + "\n", File.ReadAllText(records));
            Assert.NotNull(app.OpenDialog());   // left open: its second paragraph is what to do there
            DialogHelpUiTests.OpensItsPage(app, previews, "deploy-failed");
            MenuBar.CloseDialog(app);

            app.Find("deployButton", "the Deploy button").AsButton().Invoke();
            TheDialog(app, Words);
            MenuBar.CloseDialog(app);

            // Once each: leaving the section and coming back says neither again.
            app.SelectCourse(Code);
            app.SelectSection(Code, 1);
            Assert.False(app.WaitAnsweringDialogs(() => app.OpenDialog() is not null, TimeSpan.FromSeconds(5),
                                                  except: Say(Words["title"]!)), "the dialog came back");
            Assert.Empty(Directory.GetFileSystemEntries(published));
            string trail = MenuBar.Trail(app);
            Assert.Contains($"{Code}/1 · {EndToEnd.Contract()["folderNotOpened"]!["marker"]!["trailLine"]}", trail);
        }
        finally
        {
            Icacls(closed, "/remove:d", Environment.UserName);
            if (File.Exists(records)) File.Delete(records);
        }
    }

    private static void Icacls(string folder, params string[] rule)
    {
        var start = new ProcessStartInfo("icacls")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
        };
        start.ArgumentList.Add(folder);
        foreach (string part in rule) start.ArgumentList.Add(part);
        using var process = Process.Start(start)!;
        string said = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, "icacls " + string.Join(" ", rule) + " failed: " + said);
    }
}
