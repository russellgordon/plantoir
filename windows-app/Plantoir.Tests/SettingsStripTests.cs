using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #986 b: what the strip under Course Settings says, and what a later write,
/// an Undo or a press of Preview leaves of it (<c>shared-rules.json</c> →
/// <c>savingSettings.theStrip</c>).
/// </summary>
public sealed class SettingsStripTests
{
    // ---- Stored properties ---------------------------------------------------------

    private static readonly DateTime Moment = new(2027, 2, 1, 6, 30, 0);
    private static readonly string[] Netlify = { "Netlify" };
    private static readonly string[] AFolder = { "C:\\Sites" };

    // ---- Functions -----------------------------------------------------------------

    private static SettingsStrip Says(SettingsStrip.WhatIsRunning running, params SettingsStrip.ScheduledDeploy[] deploys) =>
        new(false, deploys.ToImmutableList(), running);

    private static SettingsStrip.ScheduledDeploy Goes(int section, string[] to) => new(section, Moment, to, null);

    [Fact]
    public void TheWordsAreTheContractsAndEachIsThereOnceInOrder()
    {
        JsonNode names = ContractLoader.LoadJson("shared-rules.json")["specialNames"]!;
        Assert.Equal(names["settingsSavedWhilePreviewing"]!["message"]!.ToString(), SavedSettings.SavedWhilePreviewing);
        Assert.Equal(names["settingsSavedWhilePreviewing"]!["button"]!.ToString(), SavedSettings.PreviewButton);
        SettingsStrip strip = Says(SettingsStrip.WhatIsRunning.APreview, Goes(1, AFolder)) with { ReplacedSidebarChange = true };
        strip = strip.Then(strip, [(1, Moment)], AFolder);
        Assert.Equal(new[] { CourseConfiguration.SaveReplacedSidebarChange, Goes(1, AFolder).Sentence, SavedSettings.SavedWhilePreviewing },
                     strip.Sentences);
        Assert.True(strip.OffersPreview && strip.PreviewCanBePressed);
        Assert.Empty(SettingsStrip.Nothing.Sentences);
    }

    [Fact]
    public void ALaterWriteKeepsWhatIsStillTrueAndOnlyThat()
    {
        SettingsStrip nothingNew = SettingsStrip.Nothing;
        SettingsStrip earlier = Says(SettingsStrip.WhatIsRunning.APreview, Goes(1, AFolder), Goes(2, AFolder)) with { ReplacedSidebarChange = true };

        SettingsStrip kept = earlier.Then(nothingNew, [(1, Moment), (2, Moment.AddDays(1))], AFolder);
        Assert.True(kept.ReplacedSidebarChange);
        Assert.Equal(1, Assert.Single(kept.ScheduledDeploys).Section);   // section 2's is set for another moment now
        Assert.Equal(SettingsStrip.WhatIsRunning.Nothing, kept.Running);   // always the latest write's

        Assert.Empty(earlier.Then(nothingNew, [(1, Moment), (2, Moment)], Netlify).ScheduledDeploys);

        // A new sentence for the same section takes the old one's place.
        var cannot = new SettingsStrip.ScheduledDeploy(1, Moment, AFolder, "a reason");
        SettingsStrip now = earlier.Then(Says(SettingsStrip.WhatIsRunning.Nothing, cannot), [(1, Moment), (2, Moment)], AFolder);
        Assert.Equal(new[] { 1, 2 }, now.ScheduledDeploys.Select(deploy => deploy.Section));
        Assert.Equal(cannot, now.ScheduledDeploys[0]);
        // That a deploy cannot go ahead goes at the first write that does not find it so.
        Assert.Equal(2, Assert.Single(now.Then(nothingNew, [(1, Moment), (2, Moment)], AFolder).ScheduledDeploys).Section);
    }

    [Fact]
    public void AnUndoTakesAwayWhereADeployNoLongerGoesAndPreviewOnlyItsOwnSentence()
    {
        var cannot = new SettingsStrip.ScheduledDeploy(2, Moment, AFolder, "a reason");
        SettingsStrip strip = Says(SettingsStrip.WhatIsRunning.APreview, Goes(1, AFolder), cannot);
        Assert.Equal(2, strip.KeepingDeploysTo(AFolder).ScheduledDeploys.Count);
        Assert.Equal(new[] { SavedSettings.SavedWhilePreviewing }, strip.KeepingDeploysTo(Netlify).Sentences);

        Assert.False(strip.WithoutPreview().OffersPreview);
        Assert.Equal(2, strip.WithoutPreview().ScheduledDeploys.Count);
        SettingsStrip stopped = strip.OnceThePreviewStopped();
        Assert.True(stopped.OffersPreview && !stopped.PreviewCanBePressed);
        Assert.Contains(SavedSettings.PreviewAgainNothingOpen, stopped.Sentences);
        Assert.DoesNotContain(SavedSettings.SavedWhilePreviewing, stopped.Sentences);
    }
}
