using System.Threading.Tasks;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// Revise With ▸ GitHub Copilot… (#884, the mac's #783): the third outside
/// door, beside <c>ReviseWithClaude</c> and <c>ReviseWithCodex</c>.
/// </summary>
public sealed partial class SidebarPane
{
    /// <summary>
    /// Opens it on <paramref name="course"/>: Revise With's refusal first, then
    /// the door; a door that did not open says so, and so does a Copilot that
    /// stopped as soon as it started, whose own window went with it
    /// (<c>agents[copilot].stoppedAtOnce</c>).
    /// </summary>
    internal async Task ReviseWithCopilot(Course course)
    {
        if (Workspace.WorkspacePath is not { } folder) return;
        if (RefusedWhileRevised(folder, course)) return;
        var opening = await CopilotLauncher.OpenAsync(folder, course.Code, course.Configuration.ShownCourseName, unitPlans: UnitPlansToMention(course));
        if (!opening.Opened)
            await ShowError(OutsideDoorWording.CopilotDidNotOpenTitle, OutsideDoorWording.CopilotCouldNotStart(course.Code));
        else if (await opening.StoppedAtOnce)
            await ShowError(OutsideDoorWording.CopilotDidNotOpenTitle, OutsideDoorWording.CopilotStoppedAtOnce);
        else
            NoteAnAssistantWasOpened();
    }
}
