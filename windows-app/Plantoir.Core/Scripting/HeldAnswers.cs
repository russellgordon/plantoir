namespace Plantoir.Core.Scripting;

/// <summary>
/// The answers a teacher gave before a run started, by the name of the
/// question each is for (#1019; <c>app-rules.json</c> →
/// <c>scriptQuestions.alreadyHeld</c>). The run types one when its question
/// comes, and shows nothing. Each is given out ONCE: asked again, the script
/// has refused it, and the teacher is asked. Each place a deploy goes to is a
/// run of its own, so each has its own copy (<see cref="Copy"/>): an answer
/// typed at the first is still held for the second. What it holds is never
/// written anywhere.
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

    /// <summary>Whether an answer is held for a question; it stays held.</summary>
    public bool Holds(string questionId)
    {
        lock (_gate) return _answers.ContainsKey(questionId);
    }

    /// <summary>The answer held for a question, which is then held no longer; null when there is none.</summary>
    public string? Take(string questionId)
    {
        lock (_gate) return _answers.Remove(questionId, out string? answer) ? answer : null;
    }

    /// <summary>The same answers for another run: what one gives out, the other still holds.</summary>
    public HeldAnswers Copy()
    {
        var copy = new HeldAnswers();
        lock (_gate)
        {
            foreach (KeyValuePair<string, string> held in _answers) copy._answers[held.Key] = held.Value;
        }
        return copy;
    }
}
