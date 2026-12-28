using System;
using System.Threading.Tasks;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Assist;

/// <summary>
/// The card "There is a setting for this" (#1220, ruling 286.1;
/// <c>shared-rules.json</c> → <c>assistantConfirmation.mentionedAfter</c>):
/// when it is shown, and what its two buttons do. The mac's are
/// <c>AssistPlanMode.shouldOfferToStop</c>, <c>stopAsking</c> and
/// <c>keepAsking</c>. It exists so that the switch is found, not to ask for
/// trust: the count is app-wide, and an answer is never asked for twice.
/// </summary>
public sealed class AssistStopAskingOffer
{
    /// <summary><c>mentionedAfter.plansAccepted</c>.</summary>
    public const int PlansBeforeMentioning = 15;

    private readonly AppSettings _settings;
    private readonly Action _save;

    /// <param name="settings">The settings the app runs on, which Settings shows too.</param>
    /// <param name="save">Writes them; the app's file unless a test says otherwise.</param>
    public AssistStopAskingOffer(AppSettings settings, Action? save = null)
    {
        _settings = settings;
        _save = save ?? (() => settings.Save());
    }

    /// <summary>
    /// Whether the card stands at the end of the conversation now. It stays
    /// until a button is pressed: being shown is not an answer.
    /// </summary>
    public bool IsShown =>
        _settings.AssistantAsksBeforeChanging
        && !_settings.ConfirmationMentioned
        && _settings.PlansAcceptedCount >= PlansBeforeMentioning;

    /// <summary>
    /// "Just Do It": the switch in Settings, turned off: the same one Undo
    /// step and the same trail line. Answers whether the setting changed.
    /// </summary>
    public Task<bool> JustDoItAsync() => AnswerAsync(asks: false);

    /// <summary>"Keep Checking": the setting is left as it is, so there is no step and no line.</summary>
    public Task<bool> KeepCheckingAsync() => AnswerAsync(asks: true);

    private async Task<bool> AnswerAsync(bool asks)
    {
        _settings.ConfirmationMentioned = true;
        _save();
        if (asks) return false;   // left as it is, turned off in Settings meanwhile included
        if (!await _settings.ChangeAssistantAsksBeforeChangingAsync(asks)) return false;
        NoteTheChange(asks);
        return true;
    }

    /// <summary>The trail's line for a change of the setting, whether made here or in Settings.</summary>
    public static void NoteTheChange(bool asks) =>
        ActivityTrail.Note(
            ActivityTrail.Event.AssistantConfirmationChanged,
            asks
                ? "turned ON asking before the assistant changes anything"
                : "turned OFF asking before the assistant changes anything — it will now act straight away");
}
