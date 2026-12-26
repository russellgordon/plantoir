using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// When the deploy panel says that Cloudflare has no room (#723, rulings 103
/// and 244.1; <c>shared-rules.json</c> → <c>fullCloudflareAccount.message</c>).
/// </summary>
public static class FullCloudflareAccountMessage
{
    /// <summary>
    /// The paragraphs under the message's title, or null when the panel shows
    /// anything else. Only for a section's deploy that Cloudflare refused for
    /// want of room: not a preview or the sharing of unit plans, which have no
    /// <paramref name="deployRun"/>, nor a deploy that was stopped, nor one
    /// that reached another of its destinations.
    /// </summary>
    /// <param name="shown">The runner whose ending the panel draws.</param>
    /// <param name="deployRun">The section's whole deploy, with one destination or several.</param>
    public static string? Paragraphs(ScriptRunner? shown, MultiDestinationDeployRunner? deployRun)
    {
        if (shown is null || deployRun is null) return null;
        var several = deployRun.Legs.Count > 1 ? deployRun : null;
        if (MultiDestinationDeployRunner.ShownTaskShowsAsWorking(shown, several)) return null;
        if (shown.LastExitCode is null or 0) return null;
        if (shown.WasCancelled || shown.WasStoppedByUser || shown.WasClosedForADeploy || deployRun.WasCancelled) return null;
        if (deployRun.CurrentOutcome.AnySucceeded) return null;
        // As much of the output as the panel's own explanation reads.
        return shown.FailureExplanation is { } explanation && FailureExplainer.CloudflareAccountIsFull(shown.Transcript.RecentText(8000))
            ? explanation
            : null;
    }
}

/// <summary>What a teacher is shown on the way to deleting an old website; the tests answer for it.</summary>
public interface IOldWebsiteDialogs
{
    /// <summary>The list, with <paramref name="chosen"/> chosen in it; null for Cancel, or when it could not be shown.</summary>
    Task<OldWebsite?> WhichAsync(IReadOnlyList<OldWebsite> websites, OldWebsite? chosen);

    /// <summary>The question; true only for its Delete Website.</summary>
    Task<bool> IsToBeDeletedAsync(FactsQuestion question);

    /// <summary>The website is still there. Called once the question has closed and before the list opens again.</summary>
    Task WasNotDeletedAsync(OldWebsite website, OldWebsiteNotDeleted notDeleted);
}

/// <summary>
/// The way from "Delete an Old Website…" to a deleted website (#723, ruling
/// 244.1): the list, then the question, then the deleting. Nothing is deleted
/// without the question. Cancel in the question, and a delete that fails, lead
/// back to the list with the website still chosen; a delete that succeeds ends
/// it, and shows nothing.
/// </summary>
public static class DeletingAnOldWebsite
{
    /// <summary>Until a website is deleted or the teacher leaves the list. <paramref name="host"/> makes a new one for each deleting.</summary>
    public static async Task RunAsync(string workspacePath, IOldWebsiteDialogs dialogs, Func<IOldWebsiteHost> host)
    {
        OldWebsite? chosen = null;
        while (true)
        {
            IReadOnlyList<OldWebsite> websites = await Task.Run(() => OldWebsites.In(workspacePath));
            if (websites.Count == 0) return;
            if (chosen is not null && !websites.Contains(chosen)) chosen = null;

            chosen = await dialogs.WhichAsync(websites, chosen);
            if (chosen is null) return;
            if (!await dialogs.IsToBeDeletedAsync(OldWebsites.Question(chosen))) continue;

            OldWebsiteNotDeleted? notDeleted = await OldWebsites.DeleteAsync(chosen, workspacePath, host());
            if (notDeleted is null) return;
            await dialogs.WasNotDeletedAsync(chosen, notDeleted);
        }
    }
}
