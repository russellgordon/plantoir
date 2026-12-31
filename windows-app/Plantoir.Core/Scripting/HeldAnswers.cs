namespace Plantoir.Core.Scripting;

/// <summary>
/// The answers a teacher gave before a run started, by the name of the
/// question each is for (#1019; <c>app-rules.json</c> →
/// <c>scriptQuestions.alreadyHeld</c>). The run types one when its question
/// comes, and shows nothing. Each is given out ONCE: asked again, the script
/// has refused it, and the teacher is asked. One of these is shared by every
/// place a deploy goes to, so an answer used at the first is not typed at the
/// second. What it holds is never written anywhere.
/// </summary>
public sealed class HeldAnswers
{
    // MARK: - Stored properties

    private readonly object _gate = new();
    private readonly Dictionary<string, string> _answers = new(StringComparer.Ordinal);

    // MARK: - Functions

    /// <summary>Holds the answer to the question named <paramref name="questionId"/>, in place of any held for it before.</summary>
    public void Hold(string questionId, string answer)
    {
        lock (_gate) _answers[questionId] = answer;
    }

    /// <summary>The answer held for a question, which is then held no longer; null when there is none.</summary>
    public string? Take(string questionId)
    {
        lock (_gate) return _answers.Remove(questionId, out string? answer) ? answer : null;
    }
}
