namespace Plantoir.UiTests;

/// <summary>
/// How the window tests read the clipboard (#1235): the text comes back through another
/// process exactly as it was written. A plain fact: no desktop, and the clipboard is not touched.
/// </summary>
public class ClipboardReadingRuleTests
{
    /// <summary>A dash, curly quotation marks, an accent and a character outside the basic plane, named by number so the command is plain ASCII.</summary>
    [Fact]
    public void TextOutsideTheConsolesCodePageComesBackUnchanged()
    {
        int[] characters = { 0x2014, 0x2018, 0x2019, 0x201C, 0x201D, 0x2026, 0x00E9, 0x1F4C8 };
        string expected = "Lesson 2 " + string.Concat(characters.Select(char.ConvertFromUtf32)) + "\n\nend";
        string command = $"'Lesson 2 ' + (({string.Join(",", characters)} | ForEach-Object {{ [char]::ConvertFromUtf32($_) }}) -join '') + [char]13 + [char]10 + [char]13 + [char]10 + 'end'";

        Assert.Equal(expected, PicturesMissingDialogUiTests.TextFromPowerShell(command));
    }
}
