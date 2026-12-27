using Plantoir.Core.Assist;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// Course Settings' choice of how the course's Curriculum connections look
/// (#1070; <c>shared-rules.json</c> →
/// <c>curriculumRules.connectionForms.courseSettings</c>): the button that is
/// on, whether the two can be pressed, and the press. Its view draws this and
/// decides nothing. Used on one thread, the window's.
/// </summary>
public sealed class CurriculumConnectionsChoice
{
    // ---- Stored properties -----------------------------------------------------------

    private readonly Course _course;
    private readonly Func<Task> _whenTheSettingsAreWritten;

    /// <summary>The form pressed, while the course is being changed to it.</summary>
    private CurriculumConnectionForm? _beingMade;

    internal SavePatience Patience { get; init; } = SavePatience.AFewSeconds;

    /// <summary>A test's own lists; this process's when null.</summary>
    internal UndoLists? Lists { get; init; }

    /// <summary>Who holds a file; Windows' own answer when null.</summary>
    internal IProgramUsingAFile? Programs { get; init; }

    // ---- Computed properties ---------------------------------------------------------

    /// <summary>A press of one of the buttons is changing the course now.</summary>
    public bool IsBeingChanged => _beingMade is not null;

    /// <summary>The button that is on: the form the course has, or the one pressed while the course is being changed to it.</summary>
    public CurriculumConnectionForm Form => _beingMade ?? _course.Configuration.CurriculumConnections;

    /// <summary>
    /// False while the course is busy: a preview, a deploy, a change being
    /// made, here or in another program; always in a course kept for
    /// reference. The buttons are then greyed. Asked again on
    /// <see cref="Changed"/>, on <see cref="CourseActivity"/>'s events and on
    /// the lease watcher's (another program's work).
    /// </summary>
    public bool MayChoose => _beingMade is null
        && !ReferenceCourse.IsKeptForReference(_course)
        && HowITeachSettingsRow.WorkingFolderOf(_course.DirectoryPath) is { } workingFolder
        && !ChangeOutsideUndo.SomethingElseHasTheCourse(workingFolder, _course.Code);

    /// <summary>
    /// The one line under the buttons while they are greyed (ruling 238.5;
    /// <c>courseSettings.whyGreyed</c>); null while they are not, and for what
    /// no line is ruled for: this change itself, an Undo, a course kept for
    /// reference, and any other work of another program.
    /// </summary>
    public string? WhyGreyed
    {
        get
        {
            if (_beingMade is not null || ReferenceCourse.IsKeptForReference(_course)) return null;
            return HowITeachSettingsRow.WorkingFolderOf(_course.DirectoryPath) is { } workingFolder
                ? CourseActivity.WhyAWholeCourseChangeWaits(workingFolder, _course.Code) : null;
        }
    }

    // ---- Events ----------------------------------------------------------------------

    /// <summary>A change of the course began or ended: <see cref="Form"/> and <see cref="MayChoose"/> are read again.</summary>
    public event Action? Changed;

    // ---- Initializer -----------------------------------------------------------------

    /// <param name="whenTheSettingsAreWritten">Ends once the page's own changes are written (<see cref="SettingsAutosave.WhenEverythingIsWritten"/>):
    /// a setting being saved is another change of the course, and would refuse this one.</param>
    public CurriculumConnectionsChoice(Course course, Func<Task> whenTheSettingsAreWritten)
    {
        _course = course;
        _whenTheSettingsAreWritten = whenTheSettingsAreWritten;
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// A button was pressed: changes the whole course to <paramref name="chosen"/>.
    /// Null when it worked, about which nothing is said, or when that button is
    /// on already; otherwise the message, with <see cref="Form"/> back at the
    /// form the course still has. Its Try Again presses the same button again.
    /// </summary>
    public async Task<SaveThatStopped?> ChooseAsync(CurriculumConnectionForm chosen)
    {
        if (_beingMade is not null || chosen == Form) return null;
        _beingMade = chosen;
        try
        {
            Changed?.Invoke();
            await _whenTheSettingsAreWritten();
            return await CurriculumConnectionChange.MakeAsync(_course, chosen, Patience, Lists, Programs);
        }
        finally
        {
            _beingMade = null;
            Changed?.Invoke();
        }
    }
}
