using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #1152 through a real window that stays in front: another program (this
/// test's process) deploys the course. Preview greys with the reason, and
/// Publish Pages… greys in a section row's menu that is already open, and
/// Deploy greys with its own reason (#828); all come back as the deploy ends, with nothing pressed. Every wait is on an
/// element's state.
/// </summary>
[Collection("drives the real app")]
public sealed class OutsideDeployGreysUiTests
{
    private const string Code = "ODG3U";
    private const string PublishPages = "Publish Pages…";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    private static DrivenApp Started(bool twoSections = false) => new(courses =>
    {
        // To a folder on this PC: a website's deploy greys for a sign-in that is not saved, which
        // Plantoir finds out a moment after it opens, in the middle of what is asked here.
        string published = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(courses)!)!, "published");
        Directory.CreateDirectory(published);
        string course = EndToEnd.WriteCourse(courses, Code, "Outside Deploy Course", new[] { "Concepts" }, config =>
        {
            EndToEnd.PublishesTo(published)(config);
            if (!twoSections) return;
            config["num_sections"] = 2;
            config["section_numbers"] = new System.Text.Json.Nodes.JsonArray(1, 2);
        });
        if (!twoSections) return;
        Directory.CreateDirectory(Path.Combine(course, "section2", "All Classes"));
        File.Copy(Path.Combine(course, "section1", "index.md"), Path.Combine(course, "section2", "index.md"));
    });

    private static bool Becomes(Func<bool> so) => Retry.WhileFalse(so, Patience).Result;

    /// <summary>What a deploy by another program holds, both let go together.</summary>
    private sealed class ADeploy(string workingFolder, int? section = null) : IDisposable
    {
        private readonly WorkLease.Held _build = WorkLease.Take(workingFolder, Code, WorkLease.Building, section);
        private readonly WorkLease.Held _publish = WorkLease.Take(workingFolder, Code, WorkLease.Publishing, section);

        public void Dispose()
        {
            _publish.Dispose();
            _build.Dispose();
        }
    }

    [UiFact]
    public void PreviewGreysWithItsReasonAndComesBack()
    {
        using var app = Started();
        app.SelectSection(Code, 1);
        AutomationElement Preview() => app.Find("previewButton", "the section's Preview button");
        Assert.True(Becomes(() => Preview().IsEnabled), "Preview was not live before the deploy");

        using (new ADeploy(app.WorkspacePath))
        {
            Assert.True(Becomes(() => !Preview().IsEnabled), "Preview stayed live while another program deployed the course");
            Assert.True(Becomes(() => Preview().Properties.HelpText.ValueOrDefault == CourseActivity.AvailableOnceDeployCompleted),
                        "Preview's help is \"" + Preview().Properties.HelpText.ValueOrDefault + "\"");
        }
        Assert.True(Becomes(() => Preview().IsEnabled), "Preview stayed greyed after the deploy ended");
    }

    /// <summary>#828: Deploy greys for another program's deploy and for its preview, says so, and comes back with nothing pressed.</summary>
    [UiFact]
    public void DeployGreysWithItsReasonAndComesBack()
    {
        using var app = Started();
        app.SelectSection(Code, 1);
        AutomationElement Deploy() => app.Find("deployButton", "the section's Deploy button");
        Assert.True(Becomes(() => Deploy().IsEnabled), "Deploy was not live before the other program began");

        void GreysDuring(Func<IDisposable> work, string what)
        {
            using (work())
            {
                Assert.True(Becomes(() => !Deploy().IsEnabled), $"Deploy stayed live during another program's {what}");
                Assert.True(Becomes(() => Deploy().Properties.HelpText.ValueOrDefault == SectionButtons.DeployIsHeldElsewhere(Code)),
                            $"during another program's {what} Deploy's help is \"" + Deploy().Properties.HelpText.ValueOrDefault + "\"");
            }
            Assert.True(Becomes(() => Deploy().IsEnabled), $"Deploy stayed greyed after another program's {what} ended: \"{Deploy().Properties.HelpText.ValueOrDefault}\"");
        }
        GreysDuring(() => new ADeploy(app.WorkspacePath), "deploy");
        GreysDuring(() => WorkLease.Take(app.WorkspacePath, Code, WorkLease.Previewing), "preview");
    }

    /// <summary>
    /// #868: another program deploys Section 1. Section 1's Deploy is grey and
    /// its help names the section; Section 2's is live, and a real click on it
    /// begins its deploy.
    /// </summary>
    [UiFact]
    public void ADeployOfOneSectionLeavesTheOtherSectionsDeployPressable()
    {
        using var app = Started(twoSections: true);
        AutomationElement Deploy() => app.Find("deployButton", "the section's Deploy button");
        app.SelectSection(Code, 1);
        Assert.True(Becomes(() => Deploy().IsEnabled), "Deploy was not live before the other program began");
        using var elsewhere = new ADeploy(app.WorkspacePath, section: 1);
        Assert.True(Becomes(() => !Deploy().IsEnabled), "Section 1's Deploy stayed live while another program deployed Section 1");
        Assert.True(Becomes(() => Deploy().Properties.HelpText.ValueOrDefault == SectionButtons.DeployIsHeldElsewhere(Code, 1)),
                    "Section 1's Deploy says \"" + Deploy().Properties.HelpText.ValueOrDefault + "\"");

        app.SelectSection(Code, 2);
        Assert.True(Becomes(() => Deploy().IsEnabled), "Section 2's Deploy is grey: \"" + Deploy().Properties.HelpText.ValueOrDefault + "\"");
        Deploy().Click();
        // Its own build lease names Section 2: the press was taken, not refused.
        Assert.True(Becomes(() =>
        {
            foreach (WorkLease.Other lease in WorkLease.LiveLeasesOfOthers(app.WorkspacePath))
            {
                if (lease.Kind == WorkLease.Publishing && lease.Names(2)) return true;
            }
            return false;
        }), "the press on Section 2's Deploy began nothing");
    }

    [UiFact]
    public void AnOpenSectionMenuGreysPublishPagesAndGivesItBack()
    {
        using var app = Started();
        app.SelectSection(Code, 1);
        app.BringToFront();
        app.RightClickMiddleOf(app.Find($"sidebar-{Code}-section1", "the section row"));
        Assert.True(Becomes(() => State(app) == "live"), $"the section menu never showed Publish Pages… live (it is {State(app)})");

        using (new ADeploy(app.WorkspacePath))
        {
            Assert.True(Becomes(() => State(app) != "live"), "Publish Pages… stayed live in the open menu while another program deployed the course");
            Assert.Equal("grey", State(app));
        }
        Assert.True(Becomes(() => State(app) != "grey"), "Publish Pages… stayed greyed in the open menu after the deploy ended");
        Assert.Equal("live", State(app));
        app.BringToFront();
        Keyboard.Type(VirtualKeyShort.ESCAPE);
    }

    /// <summary>
    /// Ruling 209.19: a course row's menu opened while another program deploys
    /// leaves out Rename and Add Section…, and offers both once it has ended.
    /// </summary>
    [UiFact]
    public void ACourseMenuOpenedDuringADeployLeavesOutRenameAndAddSection()
    {
        using var app = Started();
        AutomationElement? Item(string name)
        {
            try { return app.Desktop.FindFirstDescendant(cf => cf.ByName(name).And(cf.ByControlType(ControlType.MenuItem))); }
            catch (System.Runtime.InteropServices.COMException) { return null; }
        }
        (bool Rename, bool AddSection) Offered()
        {
            app.RightClickMiddleOf(app.Find("sidebar-" + Code, "the course row"));
            Assert.True(Becomes(() => Item("Show in File Explorer") is not null), "the course row's menu did not open");
            var offered = (Item("Rename") is not null, Item("Add Section…") is not null);
            Keyboard.Type(VirtualKeyShort.ESCAPE);
            Assert.True(Becomes(() => Item("Show in File Explorer") is null), "the course row's menu did not close");
            return offered;
        }
        Assert.Equal((true, true), Offered());
        using (new ADeploy(app.WorkspacePath)) Assert.Equal((false, false), Offered());
        Assert.Equal((true, true), Offered());
    }

    /// <summary>"live", "grey", or "closed" when no menu with it is open.</summary>
    private static string State(DrivenApp app)
    {
        AutomationElement? In(AutomationElement within)
        {
            try { return within.FindFirstDescendant(cf => cf.ByName(PublishPages).And(cf.ByControlType(ControlType.MenuItem))); }
            catch (System.Runtime.InteropServices.COMException) { return null; }
        }
        try { return (In(app.Window) ?? In(app.Desktop)) is { } item ? (item.IsEnabled ? "live" : "grey") : "closed"; }
        catch (System.Runtime.InteropServices.COMException) { return "closed"; }
    }
}
