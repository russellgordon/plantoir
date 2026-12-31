using Plantoir.Core.Models;

namespace Plantoir.Core.Scripting;

/// <summary>What the one dialog of a share, a Stop Sharing or a Change Password shows (#824).</summary>
public enum PlanShareDialogStep
{
    /// <summary>The teacher's last name, before anything starts.</summary>
    LastName,
    /// <summary>What is being done, and Cancel.</summary>
    Working,
    /// <summary>"Stop this share?"</summary>
    StopQuestion,
    /// <summary>The username and the password colleagues type, together.</summary>
    UsernameAndPassword,
    /// <summary>A token.</summary>
    Credential,
    /// <summary>A question of the launcher's that has no form of its own.</summary>
    PlainQuestion,
    /// <summary>The two tables of files.</summary>
    Files,
    /// <summary>"Share without a password?"</summary>
    WithoutPassword,
    /// <summary>The stopped share could not be put back: Try Again, Done.</summary>
    NotPutBack,
    /// <summary>An address still opens: Try Again, Done.</summary>
    StillOpen,
    /// <summary>"Share the plans again with the new password?"</summary>
    NewPassword,
    /// <summary>How it ended, and Done.</summary>
    Ended,
    /// <summary>Nothing is left to tell: the dialog closes.</summary>
    Closed,
}

/// <summary>
/// The rule of which step shows, worked out afresh each time from how the run
/// stands, so no step can outlive what it is about.
/// </summary>
/// <param name="Question">What the launcher asks now; null while it asks nothing.</param>
/// <param name="AsksToStop">Cancel was pressed, and "Stop this share?" is not answered yet.</param>
/// <param name="AsksWithoutPassword">Continue was pressed over the tables, in a share that owes the question.</param>
public sealed record PlanShareDialogFacts(
    bool IsUnderWay, bool CancelIsGrey, string? Question, bool AsksToStop, bool AsksWithoutPassword,
    PlanShareEnding? Ending = null, bool HasNothingToTell = false, bool IsStillOpen = false, bool OwesTheNewPasswordQuestion = false,
    bool AsksForTheLastName = false)
{
    public static PlanShareDialogFacts Of(PlanShareRunner share, bool asksToStop, bool asksWithoutPassword) => new(
        share.IsUnderWay, share.CancelIsGrey, share.Runner.IsAwaitingInput ? share.Runner.PendingQuestion : null, asksToStop, asksWithoutPassword,
        share.Ending, share.HasNothingToTell, share.StillOpen is not null, share.OwesTheNewPasswordQuestion,
        share.AsksForTheLastName);

    public PlanShareDialogStep Step
    {
        get
        {
            if (IsUnderWay)
            {
                // A share that can no longer be stopped takes its question down
                // with it (stopPutsBack.steps.tooLateToCancel).
                if (CancelIsGrey) return PlanShareDialogStep.Working;
                if (AsksToStop) return PlanShareDialogStep.StopQuestion;
                if (Question is not { } question) return PlanShareDialogStep.Working;
                if (PlanShareLists.IsTheListsQuestion(question))
                    return AsksWithoutPassword ? PlanShareDialogStep.WithoutPassword : PlanShareDialogStep.Files;
                return CredentialRequests.MatchPrompt(question)?.Name switch
                {
                    null => PlanShareDialogStep.PlainQuestion,
                    ScriptQuestion.UnitPlanUsername or ScriptQuestion.UnitPlanPassword => PlanShareDialogStep.UsernameAndPassword,
                    _ => PlanShareDialogStep.Credential,
                };
            }
            if (AsksForTheLastName) return PlanShareDialogStep.LastName;
            if (HasNothingToTell) return PlanShareDialogStep.Closed;
            if (Ending == PlanShareEnding.NotPutBack) return PlanShareDialogStep.NotPutBack;
            if (IsStillOpen) return PlanShareDialogStep.StillOpen;
            return OwesTheNewPasswordQuestion ? PlanShareDialogStep.NewPassword : PlanShareDialogStep.Ended;
        }
    }
}
