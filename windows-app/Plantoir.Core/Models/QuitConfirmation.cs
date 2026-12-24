namespace Plantoir.Core.Models;

/// <summary>
/// Whether quitting Plantoir asks first (#231, mac #220/#232;
/// <c>shared-rules.json</c> → <c>quittingWhileWorkIsUnderWay</c>).
/// </summary>
/// <remarks>
/// <para><b>Decided by Russell, 2026-09-25: match all three.</b> Quitting asks
/// when THIS app is in the middle of publishing or of BUILDING a preview; never
/// when a preview is merely open (its port is held for as long as it is open,
/// so it cannot tell a building section from one finished twenty minutes ago,
/// and asking on every quit teaches a teacher to dismiss the question unread);
/// and NEVER when Windows itself is logging off, restarting or shutting down,
/// where a question holds the whole session up until Windows names Plantoir as
/// the program that would not close. One kind of work under way is named in the
/// title; two or more each have a row, the publish first (Russell, 2026-12-23,
/// ruling 207; until then a publish hid a preview or a copy beside it).</para>
///
/// <para>Quitting on Windows is closing the LAST window. "Quit Anyway" does not
/// END the publish — the app does not set out to kill a teacher's work — but
/// its console goes with the window, so the sentence says it COULD be left
/// unfinished and promises neither outcome, as the mac's does.</para>
///
/// <para>A copy of a course being zipped (#351) is counted too. Back Up Now,
/// the one-section restore and the whole-course restore's archive all zip off
/// the window's thread, so a quit can land mid-zip: the window passes the
/// courses whose copies it is saving (<c>SidebarPane.CopiesBeingSaved</c>, the
/// mac's <c>CourseActivity.activeCopies</c>), since Core does not hold that
/// mark (873-9d1f).</para>
/// </remarks>
public static class QuitConfirmation
{
    /// <summary>Who asked for the quit.</summary>
    public enum Reason
    {
        /// <summary>The teacher closed the last window.</summary>
        TheTeacherAskedToQuit,

        /// <summary>Windows is logging off, restarting or shutting down (WM_QUERYENDSESSION).</summary>
        TheSystemIsEnding,
    }

    /// <summary>
    /// Why Plantoir closed, for the trail's <c>app closed</c> line (#565, mac
    /// #560). Finer than <see cref="Reason"/>: the question cares only whether
    /// Windows is ending the session, the trail also whether an install did it.
    /// </summary>
    public enum ClosingReason
    {
        /// <summary>The teacher closed the last window — including with an update ready, which installs as Plantoir quits: that quit is still theirs.</summary>
        ByTheTeacher,

        /// <summary>
        /// Plantoir's updater started the installer and quit for it
        /// (<c>App.QuitForUpdate</c>), or the installer closed Plantoir
        /// through Restart Manager: <c>WM_QUERYENDSESSION</c> /
        /// <c>WM_ENDSESSION</c> carrying <c>ENDSESSION_CLOSEAPP</c>
        /// (installer.iss <c>CloseApplications=yes</c>).
        /// </summary>
        ToInstallANewVersion,

        /// <summary>Windows is logging off, restarting or shutting down: the end-of-session messages WITHOUT <c>ENDSESSION_CLOSEAPP</c>.</summary>
        AskedByWindows,
    }

    /// <summary>The words on the trail, after "Plantoir closed — ".</summary>
    public static string Words(ClosingReason reason) => reason switch
    {
        ClosingReason.ToInstallANewVersion => "to install a new version",
        ClosingReason.AskedByWindows => "asked to close by Windows",
        _ => "quit by the teacher",
    };

    /// <summary><c>ENDSESSION_CLOSEAPP</c>: the lParam bit Restart Manager sets when it closes ONE application, as an installer asks it to.</summary>
    public const long EndSessionCloseApp = 0x1;

    /// <summary>Which reason a close is, from what the app knew at that moment. Installing wins: the updater's own exit, or Restart Manager closing this app for an installer.</summary>
    public static ClosingReason ClosingReasonFor(bool quittingForTheUpdater, bool sessionEnding, long endSessionFlags) =>
        quittingForTheUpdater || (sessionEnding && (endSessionFlags & EndSessionCloseApp) != 0)
            ? ClosingReason.ToInstallANewVersion
            : sessionEnding ? ClosingReason.AskedByWindows : ClosingReason.ByTheTeacher;

    /// <summary>A section at work, as the question names it.</summary>
    public sealed record SectionAtWork(string CourseCode, int SectionNumber);

    /// <summary>
    /// What this app has under way at the moment of the quit, each thing by
    /// the name a teacher reads (#992, ruling 207). Two are equal when they
    /// name the same things in the same order.
    /// </summary>
    /// <remarks>
    /// Nothing here fills <see cref="SetUps"/> until Windows sets up an
    /// assistant (#903): <c>NamedGapLedger.QuitKindsNotRecordedHere</c>. The
    /// rule and its words are whole, and every contract case runs through them.
    /// </remarks>
    public sealed record UnderWay
    {
        public IReadOnlyList<SectionAtWork> Deploys { get; init; } = Array.Empty<SectionAtWork>();

        /// <summary>The courses whose unit plans are being shared.</summary>
        public IReadOnlyList<string> Shares { get; init; } = Array.Empty<string>();
        public IReadOnlyList<string> PasswordChanges { get; init; } = Array.Empty<string>();
        public IReadOnlyList<string> Stops { get; init; } = Array.Empty<string>();

        /// <summary>
        /// Those of <see cref="Shares"/> that a quit no longer puts back
        /// (<c>unitPlanning.share.stopPutsBack.beforeFile.phases.closing</c>).
        /// Whoever fills it reads the year's <c>plans-&lt;year&gt;.before</c> as
        /// well as the run's printed step. The file counts only while the run
        /// is a putting back or has begun to send.
        /// </summary>
        public IReadOnlyList<string> SharesPastTakingBack { get; init; } = Array.Empty<string>();

        /// <summary>
        /// The courses whose stopped share Plantoir is putting back by itself
        /// (<c>laterTriesRule</c>, ruling 209.11): counted for the updater, and
        /// never a reason to ask, since the next opening finishes it.
        /// </summary>
        public IReadOnlyList<string> LaterTries { get; init; } = Array.Empty<string>();

        public IReadOnlyList<SectionAtWork> PreviewBuilds { get; init; } = Array.Empty<SectionAtWork>();
        public IReadOnlyList<string> Copies { get; init; } = Array.Empty<string>();

        /// <summary>The outside assistants being set up, by name.</summary>
        public IReadOnlyList<string> SetUps { get; init; } = Array.Empty<string>();

        /// <summary>Previews merely open: counted, and never a reason to ask.</summary>
        public int PreviewsOpen { get; init; }

        /// <summary>Deployed folders this app shows in the browser (#889): counted, and never a reason to ask, since nothing is built or written.</summary>
        public int DeployedFoldersShown { get; init; }

        /// <summary>Everything held as a deploy that somebody started: the sections, and each run of the unit plans' launcher but a later try.</summary>
        public int Publishes => Deploys.Count + Shares.Count + PasswordChanges.Count + Stops.Count;
        public int PreviewsBeingBuilt => PreviewBuilds.Count;

        public bool Equals(UnderWay? other) =>
            other is not null
            && Deploys.SequenceEqual(other.Deploys)
            && Shares.SequenceEqual(other.Shares)
            && PasswordChanges.SequenceEqual(other.PasswordChanges)
            && Stops.SequenceEqual(other.Stops)
            && SharesPastTakingBack.SequenceEqual(other.SharesPastTakingBack)
            && LaterTries.SequenceEqual(other.LaterTries)
            && PreviewBuilds.SequenceEqual(other.PreviewBuilds)
            && Copies.SequenceEqual(other.Copies)
            && SetUps.SequenceEqual(other.SetUps)
            && PreviewsOpen == other.PreviewsOpen
            && DeployedFoldersShown == other.DeployedFoldersShown;

        public override int GetHashCode() =>
            HashCode.Combine(Publishes, PreviewsBeingBuilt, Copies.Count, SetUps.Count, PreviewsOpen, DeployedFoldersShown);
    }

    /// <summary>
    /// A Close whose question had to wait for another dialog, its turn having
    /// come: whether Plantoir quits. Asked when work is still under way. With
    /// nothing left to ask about it does NOT quit: the press is old by now,
    /// and the teacher may just have agreed to something else in that dialog.
    /// They press Close again if they still mean to.
    /// </summary>
    public static async Task<bool> GoesAheadAtItsTurnAsync(UnderWay underWayNow, Reason reason, Func<Task<bool>> ask) =>
        ShouldAsk(underWayNow, reason) && await ask();

    /// <summary>The whole rule; the contract's cases run straight through it.</summary>
    public static bool ShouldAsk(UnderWay underWay, Reason reason) =>
        reason == Reason.TheTeacherAskedToQuit
        && (underWay.Publishes > 0 || underWay.PreviewsBeingBuilt > 0 || underWay.Copies.Count > 0 || underWay.SetUps.Count > 0);

    /// <summary>
    /// What the updater's trail line says was under way when Plantoir quit, a
    /// deploy before anything else. The quit question itself names every kind:
    /// <see cref="EverythingUnderWay"/>.
    /// </summary>
    public static string WhatIsUnderWay(UnderWay underWay) =>
        underWay.Publishes + underWay.LaterTries.Count > 0 ? "a deploy"
        : underWay.PreviewsBeingBuilt > 0 ? "a preview being built"
        : "a copy of a course being saved";

    // ---- The question's words: shared-rules.json -> quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words
    // (and whileAnAssistantIsSetUp.words). QuitConfirmationTests pins every one.

    public const string QuestionTemplate = "Plantoir is still {underWay}.";
    public const string DeployingOne = "deploying Section {section} of {course}";
    public const string DeployingSeveral = "deploying {n} sections";
    public const string SharingOne = "sharing the unit plans of {course}";
    public const string SharingSeveral = "sharing the unit plans of {n} courses";
    public const string ChangingPasswordOne = "changing the password for the unit plans of {course}";
    public const string ChangingPasswordSeveral = "changing the password for the unit plans of {n} courses";
    public const string StoppingOne = "stopping the sharing of the unit plans of {course}";
    public const string StoppingSeveral = "stopping the sharing of the unit plans of {n} courses";
    public const string SettingUpOne = "setting up {tool}";
    public const string SettingUpSeveral = "setting up {n} assistants";
    public const string ListSeparator = ", ";
    public const string LastSeparator = " and ";

    public const string MessageOne = "Quitting now could leave it unfinished, with {clause}.";
    public const string DeployClause = "the class website part way updated";
    public const string PasswordClause = "the new password not saved yet";
    public const string StopClause = "the plans' address still working";
    public const string ShareMessage = "If you quit now, the unit plans stay as they were before this share began.";

    /// <summary>A share past its point of no return: a quit no longer puts it back, and the next opening finishes it (ruling 209.12).</summary>
    public const string ShareMessagePastTakingBack = "If you quit now, Plantoir finishes sharing them the next time it opens.";
    public const string SettingUpMessage =
        "Quitting now stops it. The next time Plantoir opens, it finishes the set-up or takes away what it had added.";
    public const string PreviewMessage = "Quitting now could leave it unfinished. Nothing on the class website changes.";
    public const string CopyMessage = "Quitting now could leave the copy unfinished. Nothing on the class website changes.";

    /// <summary>Two or more kinds of work (ruling 207): the title, and the line above a row for each.</summary>
    public const string SeveralThingsTitle = "Plantoir is still working.";
    public const string SeveralThingsMessage = "If you quit now:";

    public const string TrailTemplate = "asked whether to quit while still {underWay}, and the teacher {answer}";

    /// <summary>
    /// One kind of work, with its words: how the title and the trail name it,
    /// its row beside other kinds, and what the one-thing sentence says it
    /// could leave (null for the kinds with a sentence of their own).
    /// </summary>
    private sealed record Kind(IReadOnlyList<string> Names, int? OnlySection, string One, string Several,
                               string RowOne, string RowSeveral, string IfYouQuit, string? Clause)
    {
        public string Phrase => Filled(One, Several);
        public string RowLabel => Filled(RowOne, RowSeveral);

        private string Filled(string one, string several) =>
            Names.Count == 1
                ? one.Replace("{course}", Names[0]).Replace("{tool}", Names[0]).Replace("{section}", OnlySection?.ToString() ?? "")
                : several.Replace("{n}", Names.Count.ToString());
    }

    /// <summary>The kinds with anything under way, in the question's order.</summary>
    private static List<Kind> KindsPresent(UnderWay underWay)
    {
        static Kind OfSections(IReadOnlyList<SectionAtWork> sections, string one, string several, string rowOne, string rowSeveral,
                               string ifYouQuit, string? clause) =>
            new(sections.Select(section => section.CourseCode).ToList(), sections.Count == 1 ? sections[0].SectionNumber : null,
                one, several, rowOne, rowSeveral, ifYouQuit, clause);

        var every = new List<Kind>
        {
            OfSections(underWay.Deploys, DeployingOne, DeployingSeveral,
                "Deploying {course} Section {section}", "Deploying {n} sections",
                "The class website could be part way updated", DeployClause),
            new(underWay.Shares, null, SharingOne, SharingSeveral,
                "Sharing the {course} unit plans", "Sharing the unit plans of {n} courses",
                underWay.SharesPastTakingBack.Count > 0 ? "Plantoir finishes it the next time it opens"
                                                        : "They stay as they were before this share began", null),
            new(underWay.PasswordChanges, null, ChangingPasswordOne, ChangingPasswordSeveral,
                "Changing the {course} password", "Changing the password for the unit plans of {n} courses",
                "The new password may not be saved yet", PasswordClause),
            new(underWay.Stops, null, StoppingOne, StoppingSeveral,
                "Stopping the sharing of the {course} unit plans", "Stopping the sharing of the unit plans of {n} courses",
                "The address may still work", StopClause),
            OfSections(underWay.PreviewBuilds, "building the preview of Section {section} of {course}", "building {n} previews",
                "Building the preview of {course} Section {section}", "Building {n} previews",
                "The preview could be left unfinished", null),
            new(underWay.Copies, null, "saving a copy of {course}", "saving {n} copies",
                "Saving a copy of {course}", "Saving {n} copies",
                "The copy could be left unfinished", null),
            new(underWay.SetUps, null, SettingUpOne, SettingUpSeveral,
                "Setting up {tool}", "Setting up {n} assistants",
                "Plantoir finishes it, or takes it away, the next time it opens", null),
        };
        return every.Where(kind => kind.Names.Count > 0).ToList();
    }

    /// <summary>The parts as a teacher reads a list: one alone, "A and B", "A, B and C".</summary>
    private static string Joined(IReadOnlyList<string> parts) =>
        parts.Count <= 1
            ? parts.FirstOrDefault() ?? ""
            : string.Join(ListSeparator, parts.Take(parts.Count - 1)) + LastSeparator + parts[^1];

    /// <summary>Every kind under way, after "Plantoir is still": the one-thing title, and the trail whichever form was shown.</summary>
    public static string EverythingUnderWay(UnderWay underWay) =>
        Joined(KindsPresent(underWay).Select(kind => kind.Phrase).ToList());

    /// <summary>
    /// A row for each kind when two or more are under way (rulings 207 and
    /// 211.2: the same question at every moment), and none for the one-thing form.
    /// </summary>
    public static IReadOnlyList<FactsQuestionRow> Rows(UnderWay underWay)
    {
        var kinds = KindsPresent(underWay);
        if (kinds.Count < 2) return Array.Empty<FactsQuestionRow>();
        return kinds.Select(kind => new FactsQuestionRow(kind.RowLabel, kind.IfYouQuit)).ToList();
    }

    /// <summary>The question's title and the sentence under it, with <see cref="Rows"/> below that when there are any.</summary>
    public static (string Title, string Message) Question(UnderWay underWay)
    {
        if (Rows(underWay).Count > 0) return (SeveralThingsTitle, SeveralThingsMessage);
        return (QuestionTemplate.Replace("{underWay}", EverythingUnderWay(underWay)), OneThingsMessage(underWay));
    }

    private static string OneThingsMessage(UnderWay underWay)
    {
        if (KindsPresent(underWay).FirstOrDefault()?.Clause is { } clause) return MessageOne.Replace("{clause}", clause);
        if (underWay.Shares.Count > 0) return underWay.SharesPastTakingBack.Count > 0 ? ShareMessagePastTakingBack : ShareMessage;
        if (underWay.PreviewsBeingBuilt > 0) return PreviewMessage;
        return underWay.Copies.Count > 0 ? CopyMessage : SettingUpMessage;
    }

    /// <summary>
    /// The button that keeps working (#987, D7): "Cancel", as the contract's
    /// <c>buttons.titles.keepWorking</c> says. It was "Keep Working". Apple's
    /// HIG, Alerts: "Always use 'Cancel' to title a button that cancels the
    /// alert's action." The choice it makes is still keepWorking.
    /// </summary>
    public const string KeepWorking = "Cancel";
    public const string QuitAnyway = "Quit Anyway";

    /// <summary>The trail's words for keeping working, the mac's (`QuitConfirmation.trailLine`): what was chosen, not the button's title.</summary>
    public const string ChoseToKeepWorking = "chose to keep working";

    /// <summary>The trail's words for quitting anyway, the mac's.</summary>
    public const string ChoseToQuitAnyway = "chose to quit anyway";

    /// <summary>The trail's line: everything under way, whichever form was shown, and what the teacher chose.</summary>
    public static string TrailLine(UnderWay underWay, bool quitAnyway) =>
        TrailTemplate.Replace("{underWay}", EverythingUnderWay(underWay))
                     .Replace("{answer}", quitAnyway ? ChoseToQuitAnyway : ChoseToKeepWorking);
}
