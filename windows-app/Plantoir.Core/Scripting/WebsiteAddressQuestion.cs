namespace Plantoir.Core.Scripting;

/// <summary>
/// What the dialog says when a deploy stops to ask for a Netlify address
/// (#1019; <c>shared-rules.json</c> → <c>websiteAddress.sheets</c>, moments
/// <c>websiteDeleted</c> and <c>addressTaken</c>): chosen by the question's
/// name and filled from its facts.
/// </summary>
/// <param name="Steps">The suggestions between the sentence and the box; empty when it has none.</param>
/// <param name="Holds">What the box holds as the dialog opens.</param>
public sealed record WebsiteAddressQuestion(
    string QuestionId, string Title, string Explanation, IReadOnlyList<string> Steps, string Holds)
{
    /// <summary>
    /// The dialog for a named question of <paramref name="course"/>'s section;
    /// null for a question that has none of its own.
    /// </summary>
    public static WebsiteAddressQuestion? For(ScriptQuestion question, string course, string section) => question.Id switch
    {
        ScriptQuestion.SiteName => new(question.Id, WebsiteAddress.ChooseNewTitle(section),
                                       WebsiteAddress.ChooseExplanation(course, section), [], question.Fact("suggested")),
        ScriptQuestion.SiteNameConflict => new(question.Id, WebsiteAddress.TakenTitle,
                                               WebsiteAddress.TakenExplanation(question.Fact("taken")),
                                               WebsiteAddress.TakenSteps, question.Fact("suggested")),
        _ => null,
    };
}
