using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// The size Settings opens at (ruling 340, 8a): tall enough for Other
/// Assistants with its longest sentences, and never taller than the screen.
/// Whether the buttons really show is
/// <c>OtherAssistantsSettingsUiTests.EveryButtonShowsWhileTwoAssistantsWaitForASignIn</c>'s to say.
/// </summary>
public class SettingsWindowSizeTests
{
    [Theory]
    [InlineData(1.0, 1920, 1040, 760, 820)]
    [InlineData(1.5, 2880, 1728, 1140, 1230)]
    [InlineData(1.0, 1366, 728, 760, 728)]
    [InlineData(2.0, 1400, 1000, 1400, 1000)]
    public void ItIsTallEnoughAndNeverTallerThanTheScreen(double scale, int across, int down, int width, int height) =>
        Assert.Equal((width, height), SettingsWindowSize.Opening(scale, across, down));

    [Fact]
    public void TheWindowOpensAtIt() =>
        Assert.Contains("SettingsWindowSize.Opening(scale, workArea.Width, workArea.Height)",
            File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SettingsWindow.cs")));
}
