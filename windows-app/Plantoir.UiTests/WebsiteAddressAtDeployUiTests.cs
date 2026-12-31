using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Scripting;

namespace Plantoir.UiTests;

/// <summary>
/// #1019 through the real window: a section's first deploy to Netlify asks for
/// its address and the last name; Cancel starts nothing; Deploy types both
/// answers to the script and nothing more is asked. The launcher is a stand-in
/// that asks as <c>deploy.py</c> does and keeps what was typed: nothing here
/// reaches Netlify.
/// </summary>
[Collection("drives the real app")]
public sealed class WebsiteAddressAtDeployUiTests
{
    // MARK: - Stored properties

    private const string Code = "UIADDR";

    // MARK: - Functions

    /// <summary>Says that a token is saved, asks its two questions, and writes what it was answered.</summary>
    private static void StandInForTheLaunchers(string workingFolder)
    {
        string[] deploy =
        [
            "if ($args -contains '--token') { Write-Output '{\"saved\": true, \"answer\": \"notChecked\"}'; exit 0 }",
            "Write-Host 'PLANTOIR_QUESTION: teacherSurname {}'",
            "$name = Read-Host 'First time setup... what is your last name? (letters only)'",
            "Write-Host 'PLANTOIR_QUESTION: siteName {\"suggested\": \"from-the-script\"}'",
            "$site = Read-Host 'Enter Netlify site name [from-the-script]'",
            "[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'answered.txt'), \"$name|$site\")",
            "exit 0",
        ];
        var utf8 = new UTF8Encoding(false);
        File.WriteAllText(Path.Combine(workingFolder, "preview.ps1"), "exit 0\r\n", utf8);
        File.WriteAllText(Path.Combine(workingFolder, "deploy.ps1"), string.Join("\r\n", deploy) + "\r\n", utf8);
    }

    /// <summary>The file as text, or "" while it is not there yet or the script still holds it.</summary>
    private static string TextNow(string path)
    {
        try { return File.ReadAllText(path); }
        catch (IOException) { return ""; }
    }

    private static AutomationElement TheDialog(DrivenApp app)
    {
        DrivenApp.Until(() => app.OpenDialog()?.Name == WebsiteAddress.ChooseTitle("1"), "Deploy never asked for the website's address");
        return app.OpenDialog()!;
    }

    private static AutomationElement Part(AutomationElement dialog, string automationId) =>
        dialog.FindFirstDescendant(cf => cf.ByAutomationId(automationId))
        ?? throw new Xunit.Sdk.XunitException($"the dialog has no {automationId}");

    private static void PressDeploy(DrivenApp app)
    {
        DrivenApp.Until(() => app.OpenDialog() is null && app.Find("deployButton", "the Deploy button").IsEnabled, "Deploy was never live");
        app.Find("deployButton", "the Deploy button").AsButton().Invoke();
    }

    [UiFact]
    public void TheFirstDeployAsksOnceAndTheScriptIsAnswered()
    {
        using var app = new DrivenApp(
            courses => EndToEnd.WriteCourse(courses, Code, "First Address Course", ["Concepts"],
                                            config => config["deploy_target"] = JsonValue.Create("netlify")),
            beforeLaunch: StandInForTheLaunchers);
        StandInForTheLaunchers(app.WorkspacePath);   // again, should opening the folder have put the real ones back
        string answered = Path.Combine(app.WorkspacePath, "answered.txt");
        app.SelectSection(Code, 1);

        PressDeploy(app);
        AutomationElement dialog = TheDialog(app);
        string year = DateTime.Now.Year.ToString();
        AutomationElement address = Part(dialog, "websiteAddressField"), lastName = Part(dialog, "websiteLastNameField");
        Assert.Equal($"uiaddr-s1-{year}", address.Patterns.Value.Pattern.Value.Value);
        Assert.False(Part(dialog, "PrimaryButton").IsEnabled, "Deploy is live with no last name");
        Part(dialog, "CloseButton").AsButton().Invoke();
        DrivenApp.Until(() => app.OpenDialog() is null && app.Find("deployButton", "the Deploy button").IsEnabled, "Cancel did not give Deploy back");
        Assert.DoesNotContain($"started deploy.ps1 {Code} 1", MenuBar.Trail(app));
        Assert.Contains($"{Code}/1 · asked for the website address before deploying — Cancel", MenuBar.Trail(app));

        PressDeploy(app);
        dialog = TheDialog(app);
        address = Part(dialog, "websiteAddressField");
        lastName = Part(dialog, "websiteLastNameField");
        lastName.Patterns.Value.Pattern.SetValue("Quillfeather");
        DrivenApp.Until(() => address.Patterns.Value.Pattern.Value.Value == $"uiaddr-s1-{year}-quillfeather", "the address did not follow the last name");
        address.Patterns.Value.Pattern.SetValue("maple-uiaddr");
        DrivenApp.Until(() => Part(dialog, "PrimaryButton").IsEnabled, "Deploy stayed grey");
        Part(dialog, "PrimaryButton").AsButton().Invoke();

        // The file is there before its text is: wait for the text, and say what was there if it never comes.
        string typed = "";
        bool cameWhole = Retry.WhileFalse(() => (typed = TextNow(answered)) == "Quillfeather|maple-uiaddr", DrivenApp.LongEnough).Result;
        Assert.True(cameWhole, $"the script was not answered with the last name and the address; it kept \"{typed}\"");
        Assert.Contains($"{Code}/1 · asked for the website address before deploying — Deploy", MenuBar.Trail(app));
        Assert.DoesNotContain("maple", MenuBar.Trail(app));
        Assert.DoesNotContain("Quillfeather", MenuBar.Trail(app));
    }
}
