using Page = Plantoir.Core.Assist.AssistWorkspace.MenuPage;
using Plantoir.Core.Assist;

namespace Plantoir.Core.Models;

/// <summary>
/// What a teacher has ticked, searched for and opened in Publish Pages… or
/// Hide Pages… (#900), the mac's <c>SectionVerbSheetModel</c> for those two:
/// <see cref="PageTickTree"/>'s rules over one dialog's pages. The dialog draws
/// from it and holds no tick of its own, because a row inside a closed group or
/// out of the search has no box to hold one. Used on the window's thread alone.
/// </summary>
public sealed class PageTickChoice
{
    private readonly IReadOnlyList<Page> _pages;
    private readonly IReadOnlyList<PageTickTree.Group> _groups;
    private HashSet<string> _ticked = new(StringComparer.Ordinal);
    private HashSet<PageTickTree.RowId> _open;
    private HashSet<PageTickTree.RowId>? _openBeforeTheSearch;

    /// <summary>
    /// Pages a group's box ticked that were not ticked before it, and not
    /// touched by their own box since: counted on the trail, never named.
    /// </summary>
    private readonly HashSet<string> _tickedByAGroupsBox = new(StringComparer.Ordinal);

    /// <param name="pages">The pages offered, in the order the call carries them.</param>
    /// <param name="sectionClasses">Every class page of the section, offered or not: what the current unit is judged by.</param>
    public PageTickChoice(IReadOnlyList<Page> pages, IReadOnlyList<Page> sectionClasses, ClassPageNaming naming,
                          ClassNoun noun, string courseCode, DateOnly today)
    {
        _pages = pages;
        _groups = PageTickTree.Groups(pages, naming, courseCode, NamesIn(noun));
        _open = PageTickTree.OpenAtFirst(_groups, sectionClasses, naming, today);
        EveryRow = PageTickTree.Rows(_groups, "");
        Rows = EveryRow;
    }

    /// <summary>What the two groups of classes are called, in the course's noun.</summary>
    public static PageTickTree.GroupNames NamesIn(ClassNoun noun) => noun == ClassNoun.Meeting
        ? new(AssistWording.MenuPageGroupOtherClassesForAMeeting, AssistWording.MenuPageGroupAllClassesForAMeeting)
        : new(AssistWording.MenuPageGroupOtherClasses, AssistWording.MenuPageGroupAllClasses);

    /// <summary>The whole tree, whatever the search: every row the dialog makes, once.</summary>
    public IReadOnlyList<PageTickTree.Row> EveryRow { get; }

    /// <summary>The tree for the search as it stands.</summary>
    public IReadOnlyList<PageTickTree.Row> Rows { get; private set; }

    public string Search { get; private set; } = "";
    public IReadOnlySet<string> Ticked => _ticked;
    public IReadOnlySet<PageTickTree.RowId> Open => _open;

    /// <summary>The rows to draw now, in order.</summary>
    public IReadOnlyList<PageTickTree.RowId> Drawn => PageTickTree.Drawn(Rows, _open);

    /// <summary>What the call carries.</summary>
    public List<string> NamesToSend => PageTickTree.NamesToSend(_pages, _ticked);

    /// <summary>Ticked pages the search leaves out of view.</summary>
    public int TickedButNotShown => PageTickTree.TickedButNotShown(_pages, _ticked, Search);

    /// <summary>The trail line's counts, never a title: "3 pages ticked, 3 by a group's box".</summary>
    public string Counts
    {
        get
        {
            string line = _ticked.Count == 1 ? "1 page ticked" : $"{_ticked.Count} pages ticked";
            return _tickedByAGroupsBox.Count == 0 ? line : $"{line}, {_tickedByAGroupsBox.Count} by a group's box";
        }
    }

    /// <summary>A page's own box: that page alone. False when it already is so, and nothing changed.</summary>
    public bool TickPage(string name, bool ticked)
    {
        if (_ticked.Contains(name) == ticked) return false;
        if (ticked) _ticked.Add(name);
        else _ticked.Remove(name);
        _tickedByAGroupsBox.Remove(name);
        return true;
    }

    /// <summary>
    /// A group's box, by the pointer, by Space or by a screen reader: the shown
    /// pages under it are ticked, or cleared when every one already is
    /// (<see cref="PageTickTree.Pressing"/>). A group the search does not draw
    /// changes nothing.
    /// </summary>
    public void PressGroup(PageTickTree.RowId id)
    {
        if (!id.IsGroup || PageTickTree.RowWithId(id, Rows) is not { } row) return;
        var before = _ticked;
        _ticked = PageTickTree.Pressing(row.ShownPageNames, before);
        foreach (string name in row.ShownPageNames)
        {
            if (!_ticked.Contains(name)) _tickedByAGroupsBox.Remove(name);
            else if (!before.Contains(name)) _tickedByAGroupsBox.Add(name);
        }
    }

    /// <summary>A group's box: over every page under it, whatever the search shows.</summary>
    public PageTickTree.BoxState StateOf(PageTickTree.RowId id) =>
        PageTickTree.RowWithId(id, EveryRow) is { } row ? PageTickTree.StateOf(row, _ticked) : PageTickTree.BoxState.Off;

    /// <summary>A group's "2 of 3 ticked", over every page under it.</summary>
    public string CountLine(PageTickTree.RowId id) =>
        PageTickTree.RowWithId(id, EveryRow) is { } row
            ? AssistWording.MenuPageGroupTickedCount(PageTickTree.Count(row.EveryPageName, _ticked), row.EveryPageName.Count)
            : "";

    public void SetOpen(PageTickTree.RowId id, bool open)
    {
        if (open) _open.Add(id);
        else _open.Remove(id);
    }

    /// <summary>
    /// The search as typed. While it has text, every group it shows is opened,
    /// so a match is never inside a closed group; clearing it puts back the
    /// groups that were open before.
    /// </summary>
    public void SearchFor(string text)
    {
        Search = text;
        Rows = PageTickTree.Rows(_groups, text);
        if (text.Trim().Length == 0)
        {
            if (_openBeforeTheSearch is { } before) _open = before;
            _openBeforeTheSearch = null;
            return;
        }
        _openBeforeTheSearch ??= new HashSet<PageTickTree.RowId>(_open);
        foreach (var (row, _) in PageTickTree.InOrder(Rows))
            if (row.IsGroup) _open.Add(row.Id);
    }
}
