using System.Globalization;
using Plantoir.Core.Assist;

namespace Plantoir.Core.Models;

/// <summary>
/// Every sentence of the website check (#1233): page thirty-eight's and page
/// forty-one's words (rulings 296 and 304), retyped from
/// <c>contracts/shared-rules.json</c> → <c>websiteCheck.words</c> and
/// <c>websiteCheck.rows</c> and pinned against them key by key by
/// <c>WebsiteCheckContractTests</c>, one constant per word, its name the key
/// with a capital, as <see cref="SectionProblemsWording"/> does.
/// </summary>
public static class WebsiteCheckWording
{
    /// <summary>A Problems row's words, as templates.</summary>
    /// <param name="Prompt">What an outside assistant is handed, for a row whose item names neither the thing nor its page; null hands on the item.</param>
    public sealed record RowTemplate(string Kind, string Item, string Sentence, string Detail,
                                     string Name, string Place, string WhatWentWrong, string? LikelyCause, string WhatToDo,
                                     string? Prompt = null);

    /// <summary>The same, filled in for one row.</summary>
    /// <param name="Item">What the row says, the section's front page by its name.</param>
    /// <param name="HandedOn">The row's <c>prompt</c>: every page by its place.</param>
    /// <param name="Name">The few words of the Problem column, with the line when it is known (<c>sectionProblems.problemParts</c>, #1235).</param>
    /// <param name="Place">The explanation's grey line, the page as the Page column says it.</param>
    /// <param name="LikelyCause">Null when there is nothing to say.</param>
    public sealed record RowWords(string Kind, string Item, string HandedOn, string Sentence, string Detail,
                                  string Name, string Place, string WhatWentWrong, string? LikelyCause, string WhatToDo);

    // ---- Words ------------------------------------------------------------------------

    public const string MenuItem = "Check Website";
    public const string Title = "Checking {course}-S{section}";
    public const string Progress = "Checking the website: page {page} of {count}";
    public const string Done = "Done";
    public const string Cancel = "Cancel";
    public const string PagesChecked = "{count} pages checked.";
    public const string PagesCheckedOne = "1 page checked.";
    public const string NoProblems = "No problems found.";
    public const string Problems = "{count} problems found.";
    public const string ProblemsOne = "1 problem found.";
    public const string CouldNotBeChecked = "{count} pages could not be checked. The website may have been slow to answer. To try again, choose Section ▸ Check Website.";
    public const string CouldNotBeCheckedOne = "1 page could not be checked. The website may have been slow to answer. To try again, choose Section ▸ Check Website.";
    public const string NothingToCheck = "This website has no pages that need checking.";
    public const string WebsiteNotReached = "The website could not be checked. Make sure that you are connected to the internet, then choose Section ▸ Check Website.";

    /// <summary>The names of the languages and hosts a row says, by the word the page gives.</summary>
    public static readonly IReadOnlyDictionary<string, string> LanguageNames =
        new Dictionary<string, string>(StringComparer.Ordinal) { ["python"] = "Python", ["swift"] = "Swift" };
    public static readonly IReadOnlyDictionary<string, string> HostNames =
        new Dictionary<string, string>(StringComparer.Ordinal) { ["youtube"] = "YouTube", ["vimeo"] = "Vimeo" };

    /// <summary><c>websiteCheck.rows</c>, by what was judged.</summary>
    public static readonly IReadOnlyDictionary<string, RowTemplate> Rows = new Dictionary<string, RowTemplate>(StringComparer.Ordinal)
    {
        ["sketch"] = new("sketchNotOpenOnTheWebsite",
            "“{page}”, sketch {number}: it did not open on the website.",
            "A GeoGebra sketch on “{page}” in {course} Section {section} did not open on the website.",
            "Part of the page may not have arrived. Open the page on the website. If the sketch is missing there too, deploy the section again.",
            Name: "Did not open on the website", Place: "{page}, sketch {number}",
            WhatWentWrong: "A GeoGebra sketch did not open on the website.",
            LikelyCause: "Part of the page may not have arrived.",
            WhatToDo: "Open the page on the website. If the sketch is missing there too, deploy the section again."),
        ["sketchLine"] = new("sketchLineNotUnderstood",
            "“{page}”, sketch {number}, line {line}: GeoGebra did not understand “{text}”.",
            "GeoGebra did not understand a line of a sketch on “{page}” in {course} Section {section}.",
            "Correct the line in your notes, then deploy the section again.",
            Name: "Command not understood", Place: "{page}, sketch {number}, line {line}",
            WhatWentWrong: "GeoGebra did not understand “{text}”.",
            LikelyCause: null,
            WhatToDo: "Correct the line in your notes, then deploy the section again."),
        ["simulation"] = new("simulationNotStartedOnTheWebsite",
            "“{page}”, simulation {number}: it did not start on the website.",
            "A science simulation on “{page}” in {course} Section {section} did not start on the website.",
            "Part of the page may not have arrived. Open the page on the website. If the simulation does not start there either, deploy the section again.",
            Name: "Did not start on the website", Place: "{page}, simulation {number}",
            WhatWentWrong: "A science simulation did not start on the website.",
            LikelyCause: "Part of the page may not have arrived.",
            WhatToDo: "Open the page on the website. If the simulation does not start there either, deploy the section again."),
        ["code"] = new("codeNotStartedOnTheWebsite",
            "“{page}”: {language} did not start on the website, so its programs cannot run.",
            "{language} did not start on “{page}” in {course} Section {section}.",
            "Part of the page may not have arrived. Open the page on the website and press Run. If nothing happens there either, deploy the section again.",
            Name: "{language} did not start on the website", Place: "{page}",
            WhatWentWrong: "{language} did not start on the website, so its programs cannot run.",
            LikelyCause: "Part of the page may not have arrived.",
            WhatToDo: "Open the page on the website and press Run. If nothing happens there either, deploy the section again."),
        ["diagram"] = new("diagramNotDrawnOnTheWebsite",
            "“{page}”, diagram {number}: it was not drawn on the website.",
            "A diagram on “{page}” in {course} Section {section} was not drawn on the website.",
            "Part of the page may not have arrived, or the diagram may have a typing mistake. Open the page on the website. If the diagram is missing there too, check it in your notes, then deploy the section again.",
            Name: "Not drawn on the website", Place: "{page}, diagram {number}",
            WhatWentWrong: "A diagram was not drawn on the website.",
            LikelyCause: "Part of the page may not have arrived, or the diagram may have a typing mistake.",
            WhatToDo: "Open the page on the website. If the diagram is missing there too, check it in your notes, then deploy the section again."),
        ["graph"] = new("graphNotDrawnOnTheWebsite",
            "“{page}”, graph {number}: it was not drawn on the website.",
            "A graph on “{page}” in {course} Section {section} was not drawn on the website.",
            "Part of the page may not have arrived. Open the page on the website. If the graph is missing there too, deploy the section again.",
            Name: "Not drawn on the website", Place: "{page}, graph {number}",
            WhatWentWrong: "A graph was not drawn on the website.",
            LikelyCause: "Part of the page may not have arrived.",
            WhatToDo: "Open the page on the website. If the graph is missing there too, deploy the section again."),
        ["question"] = new("questionNotAnsweredOnTheWebsite",
            "“{page}”, question {number}: it could not be answered on the website.",
            "A self-check question on “{page}” in {course} Section {section} could not be answered on the website.",
            "Part of the page may not have arrived. Open the page on the website. If the question does not work there either, deploy the section again.",
            Name: "Could not be answered on the website", Place: "{page}, question {number}",
            WhatWentWrong: "A self-check question could not be answered on the website.",
            LikelyCause: "Part of the page may not have arrived.",
            WhatToDo: "Open the page on the website. If the question does not work there either, deploy the section again."),
        ["mathematics"] = new("mathematicsNotShownOnTheWebsite",
            "“{page}”: some mathematics did not show properly on the website.",
            "Some mathematics on “{page}” in {course} Section {section} did not show properly on the website.",
            "The mathematics may have a typing mistake, or use a command the website does not know. Open the page on the website and look for words in red. Change them in your notes, then deploy the section again.",
            Name: "Did not show properly on the website", Place: "{page}",
            WhatWentWrong: "Some mathematics did not show properly on the website.",
            LikelyCause: "The mathematics may have a typing mistake, or use a command the website does not know.",
            WhatToDo: "Open the page on the website and look for words in red. Change them in your notes, then deploy the section again."),
        ["picture"] = new("pictureMissingOnTheWebsite",
            "“{page}”, picture {number}: it is missing from the website.",
            "A picture on “{page}” in {course} Section {section} is missing from the website.",
            "The picture may have been moved or renamed. Check that it shows in your notes, then deploy the section again.",
            Name: "Missing from the website", Place: "{page}, picture {number}",
            WhatWentWrong: "A picture is missing from the website.",
            LikelyCause: "The picture may have been moved or renamed.",
            WhatToDo: "Check that it shows in your notes, then deploy the section again."),
        ["video"] = new("videoNotLoadedOnTheWebsite",
            "“{page}”: the {host} video did not load.",
            "A {host} video on “{page}” in {course} Section {section} did not load.",
            "The video’s owner may have removed it. Open the page on the website. If the video does not play there either, choose another one in your notes, then deploy the section again.",
            Name: "Did not load on the website", Place: "{page}, video {number}",
            WhatWentWrong: "A {host} video did not load.",
            LikelyCause: "The video’s owner may have removed it.",
            WhatToDo: "Open the page on the website. If the video does not play there either, choose another one in your notes, then deploy the section again."),
        ["model"] = new("modelNotOpenOnTheWebsite",
            "Did not open on the website",
            "A 3D model did not open on the website.",
            "{page}, model {number}\n\nPart of the page may not have arrived. Until it is fixed, students may not be able to open the model.\n\nOpen the page on the website. If the model does not open there either, deploy the section again.",
            Name: "Did not open on the website", Place: "{page}, model {number}",
            WhatWentWrong: "A 3D model did not open on the website.",
            LikelyCause: "Part of the page may not have arrived. Until it is fixed, students may not be able to open the model.",
            WhatToDo: "Open the page on the website. If the model does not open there either, deploy the section again.",
            Prompt: "{page}, model {number}: A 3D model did not open on the website."),
        ["tune"] = new("tuneNotPlayedOnTheWebsite",
            "Did not play on the website",
            "A tune did not play on the website.",
            "{page}, tune {number}\n\nPart of the page may not have arrived. Until it is fixed, students may not be able to play the tune.\n\nOpen the page on the website. If the tune does not play there either, deploy the section again.",
            Name: "Did not play on the website", Place: "{page}, tune {number}",
            WhatWentWrong: "A tune did not play on the website.",
            LikelyCause: "Part of the page may not have arrived. Until it is fixed, students may not be able to play the tune.",
            WhatToDo: "Open the page on the website. If the tune does not play there either, deploy the section again.",
            Prompt: "{page}, tune {number}: A tune did not play on the website."),
    };

    // ---- Functions ----------------------------------------------------------------------

    public static string TitleFor(string course, int section) => Fill(Title, ("course", course), ("section", Number(section)));

    public static string ProgressFor(int page, int count) => Fill(Progress, ("page", Number(page)), ("count", Number(count)));

    /// <summary>What a finished check says, a line at a time (<c>words.summaryCases</c>).</summary>
    public static IReadOnlyList<string> Summary(int pagesChecked, int problems, int notChecked)
    {
        if (pagesChecked == 0 && notChecked == 0) return new[] { NothingToCheck };
        string Counted(int count, string one, string several) => count == 1 ? one : Fill(several, ("count", Number(count)));
        var lines = new List<string>();
        if (pagesChecked > 0)
            lines.Add(Counted(pagesChecked, PagesCheckedOne, PagesChecked) + " "
                      + (problems == 0 ? NoProblems : Counted(problems, ProblemsOne, Problems)));
        if (notChecked > 0) lines.Add(Counted(notChecked, CouldNotBeCheckedOne, CouldNotBeChecked));
        return lines;
    }

    /// <summary>The Problems row for a broken <paramref name="item"/>, or null for a kind that has none.</summary>
    public static RowWords? RowFor(WebsiteCheckItem item, string page, string courseShown, int section)
    {
        if (!Rows.TryGetValue(item.Kind, out var template)) return null;
        // The section's own front page by its name, without quotation marks (sectionProblems.theFrontPage).
        string pageNamed = page == $"section{Number(section)}/index" ? SaveThatStopped.FrontPage : $"“{page}”";
        string Filled(string words, string named) => Fill(words.Replace("“{page}”", "{pageNamed}"),
            ("pageNamed", named), ("page", page), ("number", Number(item.Number)), ("line", Number(item.Line ?? 0)), ("course", courseShown),
            ("section", Number(section)), ("language", LanguageNames.GetValueOrDefault(item.Language ?? "", "")),
            ("host", HostNames.GetValueOrDefault(item.Host ?? "", "")), ("text", item.Text ?? ""));
        // Where the template has the bare {page}, it is the page as the Page column says it.
        string FilledAsShown(string words) =>
            Filled(pageNamed == SaveThatStopped.FrontPage ? words.Replace("{page}", pageNamed) : words, pageNamed);
        string name = Filled(template.Name, pageNamed);
        if (item.Line is { } line) name = Fill(SectionProblemsWording.NameWithItsLine, ("name", name), ("line", Number(line)));
        return new RowWords(template.Kind, Filled(template.Item, pageNamed), Filled(template.Prompt ?? template.Item, $"“{page}”"),
                            Filled(template.Sentence, pageNamed), FilledAsShown(template.Detail),
                            name, FilledAsShown(template.Place), Filled(template.WhatWentWrong, pageNamed),
                            template.LikelyCause is { } cause ? Filled(cause, pageNamed) : null, Filled(template.WhatToDo, pageNamed));
    }

    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>In one pass, so a brace a teacher typed is never filled (<see cref="SectionProblemsWording.Fill"/>).</summary>
    private static string Fill(string template, params (string Name, string Value)[] values) =>
        SectionProblemsWording.Fill(template, values.ToDictionary(value => value.Name, value => value.Value));
}
