using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// One destination's token in File ▸ Settings ▸ Deploying: what the last check
/// said, and adding, changing and removing it (#921; the mac's
/// <c>DeployTokenPanel</c>). The pane draws it and holds none of its rules.
/// Used on the interface thread only: every await comes back to it.
/// </summary>
/// <param name="destination">Whose token.</param>
/// <param name="settings">Where the Account ID is read and the end date is kept.</param>
/// <param name="states">Who keeps the last answer for the Deploy buttons.</param>
/// <param name="workingFolder">The folder whose launcher is asked, or null; asked each time.</param>
/// <param name="launcher">Folder, arguments and what goes to standard input.</param>
public sealed class DeployTokenPanel(
    DeployTokenDestination destination, AppSettings settings, DeployTokenStates states, Func<string?> workingFolder,
    Func<string, IReadOnlyList<string>, string?, Task<DeployTokenAnswer?>> launcher)
{
    public enum StatusKind { Checking, Answered, NoWorkingFolder }

    private DeployTokenAnswer? _answer;
    private bool? _savedByOwnAnswer;
    private int _turn;

    /// <summary>The pasted token, in memory only while the box or its question is up.</summary>
    private string _paste = "";
    private int _questionCount;
    private bool _questionWasUnchecked;
    private bool _hadATokenBefore;
    private bool _isRemoving;

    /// <summary>Something the pane draws has changed.</summary>
    public event Action? Changed;

    public DeployTokenDestination Destination => destination;
    public StatusKind Status { get; private set; } = StatusKind.Checking;

    /// <summary>The box is up, or its question is.</summary>
    public bool IsShowingChange { get; private set; }

    /// <summary>The box adds a first token rather than changing one: its title, settled as it opens.</summary>
    public bool IsAdding { get; private set; }

    /// <summary>
    /// A pasted token is being checked. Cancel waits while it is: the launcher
    /// cannot be stopped once it may have written to the store.
    /// </summary>
    public bool IsSaving { get; private set; }

    /// <summary>What is said under the box, or null.</summary>
    public string? SheetProblem { get; private set; }

    /// <summary>Whether <see cref="SheetProblem"/> turns away the token itself, so its box is marked.</summary>
    public bool SheetProblemIsTheToken { get; private set; }

    /// <summary>The question about the class websites the last save opened, or null.</summary>
    public FactsQuestion? Question { get; private set; }

    /// <summary>
    /// The question's go-ahead is Try Again, which changes nothing, so it takes
    /// Enter (#925). The other question's would move students' links.
    /// </summary>
    public bool TheGoAheadChangesNothing => Question is not null && _questionWasUnchecked;

    /// <summary>What was pasted, for the box when it comes back after a question.</summary>
    public string PasteForTheBox => _paste;

    /// <summary>
    /// Whether a token is saved: from this pane's last answer, or before its
    /// first one from what the token store said when the folder opened.
    /// </summary>
    public bool? KnownToBeSaved => _savedByOwnAnswer ?? states.Tokens.StateOf(destination) switch
    {
        DeployAccountNeed.TokenState.Saved or DeployAccountNeed.TokenState.Refused or DeployAccountNeed.TokenState.CannotUseAccount => (bool?)true,
        DeployAccountNeed.TokenState.NotSaved => false,
        _ => null,
    };

    public bool HasSavedToken => KnownToBeSaved == true;

    /// <summary>Known to have no token: "None yet", and Add Token… only.</summary>
    public bool HasNoToken => KnownToBeSaved == false;

    public bool CanRemove => !_isRemoving && HasSavedToken && Status != StatusKind.NoWorkingFolder;

    public bool CanAdd => !_isRemoving && Status != StatusKind.NoWorkingFolder;

    /// <summary>Not without a working folder, nor while nobody yet knows whether there is one to change.</summary>
    public bool CanChange => !_isRemoving && Status != StatusKind.NoWorkingFolder && (KnownToBeSaved is not null || Status != StatusKind.Checking);

    /// <summary>Whether the status line says anything the row above it does not.</summary>
    public bool ShowsTheStatusLine => Status switch
    {
        StatusKind.Answered => _answer!.Answer != "notSaved",
        StatusKind.Checking => !HasNoToken,
        _ => true,
    };

    /// <summary>The token works and nothing needs doing.</summary>
    public bool IsConnected(DateTimeOffset now, TimeZoneInfo timeZone) => EndState(now, timeZone) is DeployTokenEndState.None or DeployTokenEndState.Ends;

    /// <summary>The service refuses the saved token: the status line wears the red mark (ruling 278.1).</summary>
    public bool SavedTokenIsRefused => Status == StatusKind.Answered && _answer!.Answer == "refused";

    /// <summary>The saved token works but ends soon, or is past its end date: the status line wears the triangle.</summary>
    public bool SavedTokenEnds(DateTimeOffset now, TimeZoneInfo timeZone) =>
        EndState(now, timeZone) is DeployTokenEndState.EndsSoon or DeployTokenEndState.Ended;

    private DeployTokenEndState? EndState(DateTimeOffset now, TimeZoneInfo timeZone) =>
        Status == StatusKind.Answered && _answer!.Answer == "accepted"
            ? DeployTokenEndDate.Reading(_answer.EndsOn, now, timeZone).State
            : null;

    public string StatusLine(DateTimeOffset now, TimeZoneInfo timeZone) => Status switch
    {
        StatusKind.Checking => DeployTokenWording.StatusChecking,
        StatusKind.NoWorkingFolder => DeployTokenWording.StatusNoWorkingFolder,
        _ => DeployTokenWording.StatusLine(_answer!, destination, now, timeZone),
    };

    // ---- What it does -----------------------------------------------------

    /// <summary>
    /// Asks the service about the saved token; never clears it. An answer that
    /// comes after a later check, or after a token was saved or removed, is not
    /// kept. Asks nobody while a token is being removed: that says what is left.
    /// </summary>
    public async Task CheckAsync()
    {
        if (_isRemoving) return;
        int turn = ++_turn;
        if (workingFolder() is not { } folder)
        {
            HasNoFolder();
            return;
        }
        Status = StatusKind.Checking;
        Changed?.Invoke();
        var answer = await launcher(folder, DeployTokenLauncher.Arguments("status", destination, settings.CloudflareAccountId), null)
                     ?? DeployTokenAnswer.NotAnswered;
        if (turn != _turn) return;
        Answered(answer);
        Changed?.Invoke();
    }

    /// <summary>Add Token… or Change Token…: the box is about to be shown.</summary>
    public void BeginChange()
    {
        _paste = "";
        SheetProblem = null;
        SheetProblemIsTheToken = false;
        Question = null;
        IsAdding = HasNoToken;
        IsShowingChange = true;
        Changed?.Invoke();
    }

    /// <summary>Checks a pasted token; the launcher saves it only when it says so.</summary>
    public Task SaveAsync(string pasted)
    {
        _hadATokenBefore = HasSavedToken;
        _questionCount = 0;
        return SendAsync(pasted, useAnyway: false);
    }

    /// <summary>Try Again on the question: the same paste, checked again from the start.</summary>
    public Task TryAgainAsync() => SaveAsync(_paste);

    /// <summary>Use the New Token: saved without the check against the websites.</summary>
    public Task UseAnywayAsync() => SendAsync(_paste, useAnyway: true);

    private async Task SendAsync(string pasted, bool useAnyway)
    {
        if (IsSaving) return;
        Question = null;
        SheetProblem = null;
        SheetProblemIsTheToken = false;
        if (workingFolder() is not { } folder)
        {
            _turn++;
            SheetProblem = DeployTokenWording.StatusNoWorkingFolder;
            HasNoFolder();
            return;
        }
        _paste = pasted;
        IsSaving = true;
        Changed?.Invoke();
        DeployTokenAnswer answer;
        try
        {
            answer = await launcher(folder, DeployTokenLauncher.Arguments("save", destination, settings.CloudflareAccountId, useAnyway), pasted)
                     ?? DeployTokenAnswer.NotAnswered;
        }
        finally { IsSaving = false; }

        if (answer.Saved)
        {
            _turn++;
            _paste = "";
            IsShowingChange = false;
            Answered(answer);
            Note(ActivityTrail.Event.DeployTokenChangedInSettings,
                 !useAnyway || _questionCount == 0 ? "changed" : _questionWasUnchecked ? "changedUnchecked" : "changedAnyway", _questionCount);
        }
        else if (IsShowingChange && DeployTokenWording.QuestionFor(answer, destination, RecordedAccount(answer, folder)) is { } question)
        {
            _questionWasUnchecked = answer.Problem == "sitesNotChecked";
            _questionCount = (_questionWasUnchecked ? answer.Unchecked : answer.Unreachable).Count;
            Question = question;
        }
        else
        {
            SheetProblem = DeployTokenWording.SheetProblem(answer, destination);
            SheetProblemIsTheToken = DeployTokenWording.RefusesTheToken(answer);
            NoteRefused(answer.Problem ?? answer.Answer);
            // The Settings window closed while the token was being checked.
            if (!IsShowingChange) _paste = "";
        }
        Changed?.Invoke();
    }

    /// <summary>The GitHub account the first website out of reach was made with; null for any other answer or service.</summary>
    private string? RecordedAccount(DeployTokenAnswer answer, string folder) =>
        destination == DeployTokenDestination.GitHub && answer.Unreachable.Count > 0
            ? DeployTokenRecordedAccount.NameOf(answer.Unreachable[0], folder)
            : null;

    /// <summary>Cancel on a question about the websites, and closing it: nothing changes.</summary>
    public void KeepTheOldToken()
    {
        if (Question is null) return;
        Question = null;
        _paste = "";
        IsShowingChange = false;
        if (_questionWasUnchecked) NoteRefused("sitesNotChecked");
        else if (_hadATokenBefore) Note(ActivityTrail.Event.OldDeployTokenKeptInSettings, "keptOld", _questionCount);
        else NoteRefused("tokenCannotReachSites");
        Changed?.Invoke();
    }

    /// <summary>The box has closed. A save still under way is let finish, and what it says is still learned.</summary>
    public void EndChange()
    {
        IsShowingChange = false;
        SheetProblem = null;
        SheetProblemIsTheToken = false;
        if (!IsSaving) _paste = "";
        Changed?.Invoke();
    }

    /// <summary>Removes the saved token, after the teacher said yes.</summary>
    /// <remarks>Its answer always counts: no check starts while it runs, and one begun before it is dropped.</remarks>
    public async Task RemoveAsync()
    {
        if (_isRemoving) return;
        _turn++;
        if (workingFolder() is not { } folder)
        {
            HasNoFolder();
            return;
        }
        _isRemoving = true;
        Status = StatusKind.Checking;
        Changed?.Invoke();
        DeployTokenAnswer answer;
        try { answer = await launcher(folder, DeployTokenLauncher.Arguments("remove", destination, ""), null) ?? DeployTokenAnswer.NotAnswered; }
        finally { _isRemoving = false; }
        if (answer.Answer == "notSaved") Note(ActivityTrail.Event.DeployTokenRemovedInSettings, "removed", 0);
        Answered(answer);
        Changed?.Invoke();
    }

    // ---- Keeping an answer --------------------------------------------------

    private void HasNoFolder()
    {
        Status = StatusKind.NoWorkingFolder;
        Changed?.Invoke();
    }

    private void Answered(DeployTokenAnswer answer)
    {
        _answer = answer;
        Status = StatusKind.Answered;
        if (answer.Answer != DeployTokenAnswer.NotAnsweredWord)
        {
            _savedByOwnAnswer = answer.Saved;
            states.Learn(answer, destination);
        }
        if (!DeployTokenEndReport.ThatSayWhenATokenEnds.Contains(destination)) return;
        // The end date the Deploy screen warns from. No token takes it away
        // with no line of its own: the removal has one.
        if (answer.Answer == "accepted")
            DeployTokenEndReport.Keep(new DeployTokenEndReport(destination, answer.EndsOn, Cleared: false), DeployTokenEndSource.Settings, settings);
        else if (answer.Answer == "notSaved")
            DeployTokenEndReport.Keep(new DeployTokenEndReport(destination, null, Cleared: true), DeployTokenEndSource.Settings, settings);
    }

    private void NoteRefused(string problem) =>
        ActivityTrail.Note(ActivityTrail.Event.DeployTokenChangeRefusedInSettings, TrailLine("refused", problem, 0));

    private void Note(ActivityTrail.Event happened, string line, int count) => ActivityTrail.Note(happened, TrailLine(line, "", count));

    /// <summary>One trail line: the service, a problem's key and a count. Never the token, the account, a site or an address.</summary>
    private string TrailLine(string line, string problem, int count) => DeployTokenWording.Filled(
        DeployTokenWording.TrailLines[line], ("service", DeployTokenAnswer.ServiceName(destination)), ("problem", problem),
        ("count", count.ToString(CultureInfo.InvariantCulture)));
}
