using System.Text;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Mcp;

/// <summary>
/// What an outside assistant (Claude Code, Codex) is told when it connects —
/// the MCP <c>instructions</c> field, which the local router never reads.
/// </summary>
/// <remarks>
/// <para><b>Why this exists (#352, 2026-10-01).</b> Until then this server's
/// tool descriptions carried procedural sentences written for Claude Code:
/// plan first, read it out, wait; look at the preview before deploying; the
/// computer must be awake for a scheduled deploy. #114 decided ONE
/// description per tool, the contract's (<c>assist-cases.json →
/// toolDescriptions</c>), and that procedure does not belong in a description:
/// a small local model reads a description as a routing signal, and the
/// contract's rule sends "procedural instructions meant only for an MCP client"
/// here instead. So when the descriptions converged, every instruction they
/// carried was gathered into this one text rather than dropped. The mac
/// serves its own (<c>AssistMCPServer.instructions</c>); only the first
/// paragraph, <see cref="EditingPagesAndBackingUp"/>, is the same on both (#1243).</para>
/// <para>Nothing here is enforced by the words: the write tools refuse what
/// they must refuse in code, whatever a client believes.</para>
/// </remarks>
public static class McpInstructions
{
    /// <summary>The tool an outside assistant backs a course up with: listed by this server (<c>PlantoirTools</c>).</summary>
    public const string BackUpToolName = "back_up_course";

    /// <summary>
    /// #949 W9 (Round 27 number 5, the mac's M9 <c>AssistWording.backUpBeforeTheFirstChange</c>,
    /// the same words): an outside assistant's change is not a step on Edit &gt; Undo,
    /// so before its first change in a conversation it backs up the course. Said once,
    /// at the opening of <see cref="EditingPagesAndBackingUp"/>.
    /// </summary>
    public const string BackUpBeforeTheFirstChange =
        "Before the first change you make to a course in this conversation, back up that course with " + BackUpToolName + ".";

    /// <summary>
    /// The instructions' first paragraph (#1243, ruling 347), the same words on
    /// the mac (<c>app-rules.json → outsideAgents.toolInstructionsOnEditingPages</c>):
    /// back up first, edit a page's file to change its words, and use the tools
    /// for the backup and everything else.
    /// </summary>
    public const string EditingPagesAndBackingUp =
        BackUpBeforeTheFirstChange +
        " To change the words on a page, edit the page's file yourself. Do not look for a plantoir tool that does it." +
        " Use the plantoir tools for the backup and for everything else to do with a course.";

    /// <summary>
    /// What a session over <paramref name="workspace"/> is told: <see cref="Text"/>,
    /// and, where the folder holds any, which courses are kept for reference
    /// (<c>shared-rules.json → referenceCourses.interface.theMCPSurface</c>).
    /// They come straight after the first paragraph, as on the mac, and not at
    /// the end of a long text, where a client may cut them off. Plantoir's own
    /// window is told nothing about them (#241), as in <c>list_courses</c>.
    /// </summary>
    public static string For(AssistWorkspace workspace, DateOnly today)
    {
        if (workspace.ServesTheLocalWindow) return Text;
        List<string> described = ReferenceCourseLines(workspace.Courses(), today);
        if (described.Count == 0) return Text;
        return Text.Insert(EditingPagesAndBackingUp.Length, "\n\n" + ReferenceCourseParagraph(described));
    }

    /// <summary>
    /// One line per course kept for reference: the name it is addressed by, its
    /// REAL course code and its school year, and for a second copy the name the
    /// teacher reads ("ICS3U 2", #1002). The mac's <c>referenceCourseBriefingLines</c>.
    /// </summary>
    public static List<string> ReferenceCourseLines(IEnumerable<Course> courses, DateOnly today)
    {
        var lines = new List<string>();
        foreach (Course course in courses)
        {
            if (!ReferenceCourse.IsKeptForReference(course)) continue;
            string realCode = ReferenceCourse.RealCode(course), shownName = ReferenceCourse.ShownCode(course);
            int? year = SchoolYear.Read(course.Configuration.StoredReferenceSchoolYear, today);
            string line = $"  {course.Code} \u2014 {realCode}, {SchoolYear.Name(year, SchoolYear.OtherGroupName)}";
            if (shownName != realCode) line += $", shown to the teacher as {shownName}";
            lines.Add(line);
        }
        return lines;
    }

    /// <summary>The mac's words (<c>AssistMCPServer.referenceCourseParagraph</c>).</summary>
    private static string ReferenceCourseParagraph(List<string> described)
    {
        var paragraph = new StringBuilder();
        paragraph.Append("Some courses in this folder are kept for reference: they are read-only sources, and Plantoir never deploys them.\n\n");
        foreach (string line in described) paragraph.Append(line).Append('\n');
        paragraph.Append("\nAddress one by the name on the left. Reading them works as it does anywhere else; " +
                         "anything that would change or deploy one is refused.");
        return paragraph.ToString();
    }

    public const string Text =
        EditingPagesAndBackingUp + "\n\n" +
        "Plantoir turns a teacher's course notes into a website per class section. These tools act on one working folder.\n\n" +
        "Plan, show, then act. Most tools that change pages have a plan_ twin: call the plan first, show the teacher " +
        "what it said in full, and wait for them to agree before calling the tool that writes. For one that has none " +
        "(roll_over_section, back_up_course), say what it will do and wait for the teacher; undo_last_change takes " +
        "back what this conversation did. Making room part-way " +
        "through a unit (plan_make_room_for_classes) moves and renames more pages than anything else: read the whole " +
        "plan, link count included, because the teacher cannot check that without opening every page.\n\n" +
        "Publishing is not deploying. Publishing a page only decides whether it is built into the section's site and " +
        "rebuilds the teacher's PREVIEW. Deploying (deploy_section) is the one step students see: before it, tell the " +
        "teacher to look the preview over in Plantoir and wait for them to say they have; if they have not, offer to " +
        "wait. A deploy takes several minutes, and so does building a preview.\n\n" +
        "Scheduled deploys. Call plan_scheduled_deploy first and read it out, especially that the computer must be ON " +
        "and AWAKE at that moment, with the lid open and the teacher signed in: Plantoir does not wake it. Pass the " +
        "class pages the teacher has in mind as `classes`, separated by semicolons, so the plan checks they are actually " +
        "published. Scheduling " +
        "replaces any deploy already scheduled for that section; cancel_scheduled_deploy calls it off and is safe when " +
        "nothing is scheduled.\n\n" +
        "Dates. Call read_remembered_timetable before asking the teacher for their class dates, and before any tool that " +
        "needs dates. When they tell you when their class meets, call remember_timetable with the WHOLE list every " +
        "time (it replaces what was recorded), dates as YYYY-MM-DD separated by semicolons, commas or spaces. For " +
        "plan_re_date_classes, give `pages` and `meetings` as matching lists to choose which lesson lands on which " +
        "meeting; leaving both empty gives the classes the dates on file, or a timetable given with the call, in order: the " +
        "first class takes the first date. Pages can be " +
        "chosen by name, or by date with onOrAfter/before.\n\n" +
        "Reading pages. list_pages takes `matching` to narrow a long list (for example \"Unit 2\"). A page under " +
        "section1/ carries `publish:`; a course-level page carries `publishForSection1:`, `publishForSection2:` and so " +
        "on. Older courses carry `draft:` / `draftSection1:`, which mean the OPPOSITE (`draft: true` is a page students " +
        "cannot see). Report what you find; do not rewrite settings yourself.\n\n" +
        "Taking things back. undo_last_change reverses the most recent change THIS conversation made and can be called " +
        "again to step further back; for anything older, Plantoir's Backups list holds a copy taken before the " +
        "conversation's first change. Undoing pages does not take down a site already deployed: the teacher deploys " +
        "again. make_room_for_classes cannot be undone this way once other classes have moved; its backup is the way " +
        "out.\n\n" +
        "After a batch of publish_pages or unpublish_pages calls made with preview=false, call rebuild_preview once.";
}
