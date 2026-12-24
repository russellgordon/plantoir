namespace Plantoir.Core.Models;

/// <summary>One fact of a question: a few words of label, a few of value (the mac's <c>FactsQuestionRow</c>).</summary>
/// <param name="Label">As the contract writes it, with no colon.</param>
/// <param name="Value">What the label is about.</param>
public sealed record FactsQuestionRow(string Label, string Value)
{
    /// <summary>The label as drawn: the colon is added here and nowhere else (R43-92).</summary>
    public string DrawnLabel => Label + ":";

    /// <summary>What Narrator reads for the row: the label with its value, and no colon.</summary>
    public string Spoken => $"{Label}, {Value}";
}

/// <summary>
/// A question asked before something hard to take back (#1000, #1002, R43-86;
/// the mac's <c>FactsQuestion</c>): a title that asks, one short sentence
/// saying what will happen, then the facts as rows, then the buttons. Drawn
/// by <c>FactsQuestionDialog</c>.
/// </summary>
/// <param name="Title">The question.</param>
/// <param name="Message">The one sentence, or empty when the facts say it all: then no line is drawn for it.</param>
/// <param name="Rows">Only the facts there are: a missing fact is no row, never a blank one.</param>
/// <param name="Action">The button that goes ahead.</param>
/// <param name="Cancel">The button that does nothing, which Escape presses.</param>
/// <param name="OtherAction">A second way to go ahead (R43-83), or null for two buttons.</param>
public sealed record FactsQuestion(
    string Title,
    string Message,
    IReadOnlyList<FactsQuestionRow> Rows,
    string Action,
    string Cancel,
    string? OtherAction = null)
{
    /// <summary><paramref name="words"/> as a fact's value: its first letter a capital (the mac's <c>startingWithACapital</c>).</summary>
    public static string StartingWithACapital(string words) =>
        words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];
}
