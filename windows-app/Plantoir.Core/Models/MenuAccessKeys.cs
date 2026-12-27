using Plantoir.Core.Assist;
using Item = Plantoir.Core.Models.SubjectMenuRules.Item;

namespace Plantoir.Core.Models;

/// <summary>
/// The access key (the letter shown when Alt is pressed) of every menu title
/// and every item of the menu bar (#1088, Russell, 2026-12-17: "Alt+F for
/// File, Alt+E for Edit, and so on"). The letters are worked out from the
/// words, never typed at an item: <see cref="Letters"/> is the rule, and
/// <see cref="Menus"/> holds, for each menu, every title each item can show.
/// The window asks <see cref="For"/> as it makes an item.
/// </summary>
/// <remarks>
/// Microsoft, "Access keys design guidelines": one character; the first
/// character of the command's name, else a distinctive consonant, else a
/// vowel; no two alike in one scope, where only the first added would answer.
/// A letter is in ALL the titles its item can show, so it stands while the
/// item's words change (Preview, Add Class… and Add Meeting…).
/// </remarks>
public static class MenuAccessKeys
{
    // ---- Types -----------------------------------------------------------------------

    /// <summary>One item: its AutomationId, and every title it can show, the ordinary one first.</summary>
    public sealed record Line(string Id, params string[] Titles);

    /// <summary>One menu or submenu: the lines whose letters are shown together.</summary>
    public sealed record Menu(string Name, IReadOnlyList<Line> Lines);

    // ---- Stored properties -------------------------------------------------------------

    /// <summary>The one letter Windows gives a command whatever its initials: Cut is T in every Edit menu.</summary>
    private static readonly IReadOnlyDictionary<string, char> WindowsOwn = new Dictionary<string, char> { ["Cut"] = 'T' };

    /// <summary>Every menu and submenu whose items have words of the app's own, top to bottom.</summary>
    public static IReadOnlyList<Menu> Menus { get; } = TheMenus();

    private static readonly IReadOnlyDictionary<string, string> LetterById = EveryLetter();

    // ---- Functions ---------------------------------------------------------------------

    /// <summary>The letter of the item with this AutomationId; an item missing from <see cref="Menus"/> fails, never goes without.</summary>
    public static string For(string id) =>
        LetterById.TryGetValue(id, out string? letter)
            ? letter
            : throw new InvalidOperationException($"the menu item {id} is not in MenuAccessKeys.Menus, so it has no access key");

    /// <summary>
    /// The menu bar's titles for the selected course's noun. The one place a
    /// letter follows the words: Classes and Meetings are two titles with no
    /// letter in common that stands for both.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ForTheBar(ClassNoun noun) => Letters(new[]
    {
        new Line("File", "File"),
        new Line("Edit", "Edit"),
        new Line("Course", "Course"),
        new Line("Section", SubjectMenuLayout.Title(SubjectMenuLayout.Menu.Section, noun)),
        new Line("Classes", SubjectMenuLayout.Title(SubjectMenuLayout.Menu.Classes, noun)),
        new Line("View", "View"),
        new Line("Help", "Help"),
    });

    /// <summary>
    /// The key of the item at <paramref name="index"/> in a list of the
    /// teacher's own names (Open Recent's folders, Move to Group's groups): 1
    /// to 9 in order, then none, since a second digit would be a second key
    /// to press. The arrow keys reach the rest.
    /// </summary>
    public static string? ForAName(int index) => index is >= 0 and < 9 ? (index + 1).ToString() : null;

    /// <summary>
    /// The rule: one letter for each line, no two alike, by the line's id. A
    /// line takes its first free choice (<see cref="Choices"/>). When all of
    /// them are taken, a line before it moves to another of its own choices,
    /// so a menu goes unfilled only when no arrangement fills it, and then
    /// this fails. The same lines always get the same letters.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Letters(IReadOnlyList<Line> lines)
    {
        var choices = new List<IReadOnlyList<char>>();
        foreach (Line line in lines) choices.Add(Choices(line.Titles));

        var holder = new Dictionary<char, int>();
        for (int index = 0; index < lines.Count; index++)
        {
            if (!Place(index, choices, holder, new HashSet<char>()))
                throw new InvalidOperationException($"no letter is left for the menu item {lines[index].Titles[0]} ({lines[index].Id})");
        }

        var letters = new Dictionary<string, string>();
        foreach (var (letter, index) in holder) letters[lines[index].Id] = letter.ToString();
        return letters;
    }

    /// <summary>
    /// The letters a line may have, best first: Windows' own, the initials of
    /// its words, its other consonants, its vowels; each in every title the
    /// line can show.
    /// </summary>
    public static IReadOnlyList<char> Choices(IReadOnlyList<string> titles)
    {
        var initials = new List<char>();
        var consonants = new List<char>();
        var vowels = new List<char>();
        bool insideAWord = false;
        foreach (char written in titles[0])
        {
            if (!char.IsAsciiLetter(written))
            {
                insideAWord = false;
                continue;
            }
            char letter = char.ToUpperInvariant(written);
            if (!insideAWord) initials.Add(letter);
            else if ("AEIOU".Contains(letter)) vowels.Add(letter);
            else consonants.Add(letter);
            insideAWord = true;
        }

        var ordered = new List<char>();
        if (WindowsOwn.TryGetValue(titles[0], out char known)) ordered.Add(known);
        ordered.AddRange(initials);
        ordered.AddRange(consonants);
        ordered.AddRange(vowels);

        var choices = new List<char>();
        foreach (char letter in ordered)
            if (!choices.Contains(letter) && IsInEvery(titles, letter)) choices.Add(letter);
        return choices;
    }

    private static bool IsInEvery(IReadOnlyList<string> titles, char letter)
    {
        foreach (string title in titles)
            if (!title.Contains(letter, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    /// <summary>
    /// Gives the line a letter: a free one, else one whose holder can move.
    /// <paramref name="asked"/> are the letters already asked for on this
    /// line's behalf, so the search ends.
    /// </summary>
    private static bool Place(int line, IReadOnlyList<IReadOnlyList<char>> choices, Dictionary<char, int> holder, HashSet<char> asked)
    {
        foreach (char letter in choices[line])
        {
            if (holder.ContainsKey(letter)) continue;
            holder[letter] = line;
            return true;
        }
        foreach (char letter in choices[line])
        {
            if (!asked.Add(letter)) continue;
            if (!Place(holder[letter], choices, holder, asked)) continue;
            holder[letter] = line;
            return true;
        }
        return false;
    }

    private static IReadOnlyDictionary<string, string> EveryLetter()
    {
        var every = new Dictionary<string, string>();
        foreach (Menu menu in Menus)
            foreach (var (id, letter) in Letters(menu.Lines)) every.Add(id, letter);
        return every;
    }

    private static IReadOnlyList<Menu> TheMenus() => new[]
    {
        new Menu("File", new[]
        {
            new Line("fileOpenWorkingFolder", "Open Working Folder…"),
            new Line("fileOpenRecent", "Open Recent"),
            new Line("fileNewWindow", "New Window"),
            new Line("fileNewCourse", "New Course…"),
            new Line("fileImportForReference", "Import Courses for Reference…"),
            new Line("fileRestoreFromArchive", "Restore from Archive"),
            new Line("fileReloadCourses", "Reload Courses"),
            new Line("fileSettings", "Settings…"),
            new Line("fileCheckForUpdates", UpdateWording.MenuItem),
        }),
        // Beside the folders' numbers.
        new Menu("File ▸ Open Recent", new[] { new Line("openRecentClearMenu", "Clear Menu") }),
        // Undo and Redo go on to name the step ("Undo Add Section"), and always begin with these words.
        new Menu("Edit", new[]
        {
            new Line("editUndo", "Undo"),
            new Line("editRedo", "Redo"),
            new Line("editCut", "Cut"),
            new Line("editCopy", "Copy"),
            new Line("editPaste", "Paste"),
        }),
        new Menu("Course", new[]
        {
            new Line("courseAddSection", "Add Section…"),
            new Line("courseCopyAPage", CopyPageWording.Templates["menuItem"]),
            new Line("courseRename", "Rename"),
            new Line("courseSetSchoolYear", ReferenceCourse.SetSchoolYearMenuItem),
            new Line("courseMoveToGroup", ReferenceGroupWording.Wording["moveToGroupMenuItem"]),
            new Line("courseKeepACopy", ReferenceCourse.KeepACopyMenuItem),
            new Line("courseRenameGroup", ReferenceGroupWording.Wording["renameGroupMenuItem"]),
            new Line("courseRemoveGroup", ReferenceGroupWording.Wording["removeGroupMenuItem"]),
            new Line("courseBackUpNow", "Back Up Now"),
            new Line("courseRestoreFromBackup", "Restore from Backup…"),
            new Line("courseReviseWith", "Revise With"),
            new Line("courseOpenInObsidian", "Open in Obsidian"),
            new Line("courseShowInFileExplorer", "Show in File Explorer"),
            new Line("courseOpenInTerminal", "Open in Terminal"),
            new Line("courseDeleteBackup", "Delete Backup"),
            new Line("courseDeleteArchive", BackupDeleteWording.DeleteArchivesCommand(1), BackupDeleteWording.DeleteArchivesCommand(2)),   // a group in Archived names its number
            new Line("courseRemoveCourse", "Remove Course"),
        }),
        // Beside the groups' numbers.
        new Menu("Course ▸ Move to Group", new[] { new Line("moveToGroupNewGroup", ReferenceGroupWording.Wording["newGroupMenuItem"]) }),
        ReviseWith("Course ▸ Revise With", "course"),
        new Menu("Section", LayoutLines(SubjectMenuLayout.Menu.Section)),
        ReviseWith("Section ▸ Revise With", "section"),
        new Menu("Classes", LayoutLines(SubjectMenuLayout.Menu.Classes)),
        new Menu("View", new[]
        {
            new Line("viewBack", "Back"),
            new Line("viewForward", "Forward"),
            new Line("viewReloadPage", "Reload Page"),
        }),
        new Menu("Help", new[]
        {
            new Line("helpPlantoirHelp", "Plantoir Help"),
            new Line("helpPublishingAndDeploying", AssistWording.PublishingAndDeployingTitle),
            new Line("helpReportAProblem", "Report a Problem…"),
            new Line("helpShowTipsAgain", "Show Tips Again"),
            new Line("helpAbout", "About Plantoir"),
        }),
    };

    private static Menu ReviseWith(string name, string prefix) => new(name, new[]
    {
        new Line(prefix + "ReviseWithClaude", ClaudeCodeLauncher.MenuItemTitle),
        new Line(prefix + "ReviseWithCodex", CodexLauncher.MenuItemTitle),
        new Line(prefix + "ReviseWithCopilot", CopilotLauncher.MenuItemTitle),
        new Line(prefix + "ReviseWithLocalAssistant", "Local AI Assistant…"),
        new Line(prefix + "ReviseWithSetUpAnAssistant", Plantoir.Core.Models.SetUp.AssistantSetUpWording.MenuItem),
    });

    /// <summary>Section ▸ or Classes ▸, from the layout that draws them, each item with a course's words and a club's.</summary>
    private static IReadOnlyList<Line> LayoutLines(SubjectMenuLayout.Menu menu)
    {
        var lines = new List<Line>();
        foreach (var group in SubjectMenuLayout.Groups(menu))
            foreach (var entry in group)
                switch (entry)
                {
                    case SubjectMenuLayout.Entry.OfSubmenu(var submenu):
                        lines.Add(new Line("sectionReviseWith", SubjectMenuLayout.Title(submenu)));
                        break;
                    case SubjectMenuLayout.Entry.OfItem(var item) when item == Item.Preview:
                        // The button's three titles, and the second item's two (#514).
                        string preview = PreviewStartPage.Words(PreviewStartPage.Title.Preview);
                        string atLastViewed = PreviewStartPage.Words(PreviewStartPage.Title.PreviewAtLastViewed);
                        lines.Add(new Line(SubjectMenuLayout.AutomationIdHere(menu, Item.Preview), preview, atLastViewed,
                                           PreviewStartPage.Words(PreviewStartPage.Title.StopPreview)));
                        lines.Add(new Line("sectionPreviewAlternate", atLastViewed, preview));
                        break;
                    case SubjectMenuLayout.Entry.OfItem(var item):
                        lines.Add(new Line(SubjectMenuLayout.AutomationIdHere(menu, item),
                                           SubjectMenuLayout.TitleHere(item, ClassNoun.Class) ?? item.ToString(),
                                           SubjectMenuLayout.TitleHere(item, ClassNoun.Meeting) ?? item.ToString()));
                        break;
                }
        return lines;
    }
}
