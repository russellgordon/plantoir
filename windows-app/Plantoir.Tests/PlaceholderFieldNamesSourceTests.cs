namespace Plantoir.Tests;

/// <summary>
/// #1020, the Windows half of the mac's #1012: every box that showed only a
/// placeholder has a name of its own, in the mac's words, and the placeholder
/// stays as the hint. A placeholder goes when the teacher types, so it is not a
/// name a screen reader can rely on (the mac's <c>PlaceholderFieldNamesTests</c>;
/// Apple's VoiceOver guidance: "Provide alternative labels for all key interface
/// elements"). A box cannot be built outside a WinUI window here, so this pins
/// the source; <c>PlaceholderFieldNamesUiTests</c> reads the names that UI
/// Automation gives for the boxes a test can reach without starting a task or
/// the assistant.
/// </summary>
public class PlaceholderFieldNamesSourceTests
{
    private static string View(string file) => File.ReadAllText(Path.Combine(
        ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file)).Replace("\r\n", "\n");

    /// <summary>The text from <paramref name="from"/> to the next blank line.</summary>
    private static string Paragraph(string source, string from)
    {
        int start = source.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, $"the source no longer holds: {from}");
        int end = source.IndexOf("\n\n", start, StringComparison.Ordinal);
        return end < 0 ? source[start..] : source[start..end];
    }

    [Fact]
    public void TheAssistantsBoxIsAskAboutThisSection()
    {
        string box = Paragraph(View("AssistWindow.xaml"), "<TextBox x:Name=\"Input\"");
        Assert.Contains("AutomationProperties.Name=\"Ask about this section\"", box);
    }

    /// <summary>The mac names the credential field by the label printed above it ("Netlify token").</summary>
    [Fact]
    public void TheCredentialFieldIsNamedByItsPrintedLabel()
    {
        string source = View("TaskProgressView.xaml.cs");
        Assert.Contains("fieldColumn.Children.Add(new TextBlock { Text = req.FieldLabel });", source);
        Assert.Contains("AutomationProperties.SetName(inputControl, req.FieldLabel);", source);
    }

    [Fact]
    public void ClassDatesBoxesAreNamedAsTheMacs()
    {
        string source = View("SectionScheduleDialog.cs");
        Assert.Contains("public const string GoogleSheetAddressName = \"Google Sheet address\";", source);
        Assert.Contains("public const string WhereTheseCameFromName = \"Where these came from\";", source);
        // The dates box in the course's noun, the mac's classDates(noun:) (#1027 review 3, M2).
        Assert.Contains("AutomationProperties.SetName(_typedBox, ClassDatesDialogWords.DatesBoxName(_course.Configuration.ClassNoun));", source);
        Assert.Equal("Class dates", Plantoir.Core.Assist.ClassDatesDialogWords.DatesBoxName(Plantoir.Core.Models.ClassNoun.Class));
        Assert.Equal("Meeting dates", Plantoir.Core.Assist.ClassDatesDialogWords.DatesBoxName(Plantoir.Core.Models.ClassNoun.Meeting));
        Assert.Contains("AutomationProperties.SetName(_sheetUrlBox, GoogleSheetAddressName);", source);
        Assert.Contains("AutomationProperties.SetName(_sourceBox, WhereTheseCameFromName);", source);
    }

    [Fact]
    public void TheSidebarsBoxesAreCourseCodeAndFilter()
    {
        Assert.Contains("AutomationProperties.SetName(codeBox, \"Course code\");", View("SidebarPane.xaml.cs"));
        string filter = Paragraph(View("SidebarPane.xaml"), "<TextBox x:Name=\"FilterBox\"");
        Assert.Contains("AutomationProperties.Name=\"Filter\"", filter);
    }

    [Fact]
    public void TheListEditorsBoxesAreNewNameAndNewFolderOrFileName()
    {
        Assert.Contains("AutomationProperties.SetName(field, hidesMarkdownExtension ? \"New file name\" : \"New folder name\");",
                        View("FormBuilders.cs"));
        Assert.Contains("AutomationProperties.SetName(field, \"New name\");", View("CourseSettingsView.xaml.cs"));
    }

    [Fact]
    public void BothFooterBoxesAreFooter()
    {
        Assert.Contains("AutomationProperties.SetName(footerBox, \"Footer\");", View("CourseSettingsView.xaml.cs"));
        Assert.Contains("AutomationProperties.SetName(footerBox, \"Footer\");", View("NewCourseDialog.cs"));
    }

    /// <summary>
    /// Not a box since #986, and still named: the trail both deploy folders are drawn by. Since #1257 the
    /// row is <c>ChosenFolderRow</c>, shared with the materials folder, which names its trail by the label
    /// it is given; both deploy folders give it "Folder".
    /// </summary>
    [Fact]
    public void BothDeployFolderTrailsAreFolder()
    {
        Assert.Contains("new FolderTrail { Identifier = trailId, SpokenName = label,", View("ChosenFolderRow.cs"));
        string publishing = View("PublishingChoiceView.cs");
        Assert.Contains("new ChosenFolderRow(_folderArea, \"Folder\", \"deployFolderTrail\",", publishing);
        Assert.Contains("new ChosenFolderRow(detailArea, \"Folder\", $\"additionalDeployFolderTrail-{type}\",", publishing);
        // No third row, and no trail of its own, goes unread here.
        Assert.Equal(3, publishing.Split("new ChosenFolderRow(").Length);
        Assert.DoesNotContain("new FolderTrail", publishing);
    }
}
