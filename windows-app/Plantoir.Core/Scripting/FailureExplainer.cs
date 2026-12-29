namespace Plantoir.Core.Scripting;

/// <summary>
/// Turns a failed task's raw output into one actionable sentence — or null
/// when nothing is recognized, because an honest fallback (showing the
/// output) beats a confident guess.
/// </summary>
public static class FailureExplainer
{
    public static string? Explanation(string output) =>
        PlansPutBackExplanation(output)
        ?? ReferenceCourseExplanation(output)
        ?? Plantoir.Core.Models.CourseFolderNotOpened.ExplanationIn(output)
        ?? KeptDownloadsStopExplanation(output)
        ?? FollowLimitStopExplanation(output)
        ?? SectionIsBeingDeployedExplanation(output)
        ?? AddressIsAnotherPreviewsExplanation(output)
        ?? SectionDeployRefusalOf(output)?.Sentence
        ?? FolderCopyExplanation(output)
        ?? SetupExplanation(output)
        ?? CloudflareAccountFullExplanation(output)
        ?? GitHubPagesFailures.Explanation(output)
        ?? RateLimitExplanation(output)
        ?? AccountExplanation(output)
        ?? ConnectionExplanation(output)
        ?? AccountNeededPartWayExplanation(output)
        ?? TokenRefusedExplanation(output)
        ?? SavedTokenUnheardExplanation(output)
        ?? TokenNotSavedExplanation(output)
        ?? FolderAccessExplanation(output)
        ?? UnreadableFrontPageExplanation(output)
        ?? MissingFrontPageExplanation(output)
        ?? MissingBuildExplanation(output)
        ?? WorkspaceNotCreatedExplanation(output);

    /// <summary>
    /// The one-time Windows setup (the launchers' Install-WindowsSubsystem)
    /// has three ways to stop that are not faults: Windows wants a restart,
    /// the teacher declined the permission prompt, or the download failed.
    /// Checked FIRST because that setup's own log is echoed into the output
    /// and could contain lines the broader matchers below would misread.
    /// </summary>
    /// <summary>
    /// A launcher refused a course kept for reference (#241,
    /// <c>app-rules.json → failureExplanations</c> cases 0–2): the refusal is
    /// LIFTED with its cross taken off, and the "cannot tell" refusal, which
    /// the launchers print over two lines, is joined into the teacher's one.
    /// deploy.sh ends its first line with an em dash; deploy.ps1 with a plain
    /// hyphen, because Windows PowerShell 5.1 reads a script without a
    /// byte-order mark in the machine's code page — both read the same here.
    /// Matters most for a deploy set to happen on its own, which runs with the
    /// app closed: without it the teacher meets "did not finish".
    /// </summary>
    private static string? ReferenceCourseExplanation(string output)
    {
        const string refusalTail = "is kept for reference, so it is never deployed. Deploy the course you are teaching instead.";
        string[] lines = output.Replace("\r", "").Split('\n');
        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index].Trim().TrimStart('❌', ' ');
            if (line.EndsWith(refusalTail, StringComparison.Ordinal)) return line;
            // Settings that could not be read: one line that says what to do (ruling 211.25D).
            if (line.StartsWith("Plantoir could not read ", StringComparison.Ordinal)
                && line.Contains("so it could not tell whether the course is kept for reference", StringComparison.Ordinal)) return line;
            if (line.StartsWith("Plantoir cannot tell whether ", StringComparison.Ordinal)
                && line.TrimEnd('-', '—', ' ').EndsWith("is kept for reference", StringComparison.Ordinal)
                && index + 1 < lines.Length)
            {
                return line.TrimEnd('-', '—', ' ') + " — " + lines[index + 1].Trim();
            }
        }
        return null;
    }

    /// <summary>
    /// The words every first line of a build's stop for a file its pages use
    /// and that could not be downloaded carries, whatever the reason (#936,
    /// the mac's #674): <c>shared-rules.json</c> →
    /// <c>keptDownloads.stop.markerWords</c> and <c>markerWordsAlso</c>.
    /// </summary>
    public static readonly IReadOnlyList<string> KeptDownloadsStopMarkers = new[] { "was not built: ", "that its pages use" };

    /// <summary>
    /// Such a stop explained (<c>keptDownloads.stop.explained</c>): the build's
    /// first line LIFTED, then which page uses what, from the lines indented
    /// under it. Asked early, because a warning printed above the stop can
    /// carry words a broader matcher below would read.
    /// </summary>
    private static string? KeptDownloadsStopExplanation(string output)
    {
        string[] lines = output.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index];
            if (!KeptDownloadsStopMarkers.All(marker => line.Contains(marker, StringComparison.Ordinal))) continue;
            var items = new List<string>();
            for (int next = index + 1; next < lines.Length && lines[next].StartsWith("   ", StringComparison.Ordinal); next++)
            {
                string item = lines[next].Trim();
                if (item.Length == 0) break;
                items.Add(item);
            }
            string first = LiftedLine(line);
            return items.Count == 0 ? first : $"{first} Not downloaded yet: {string.Join("; ", items)}.";
        }
        return null;
    }

    /// <summary>
    /// The words both forms of the build's stop at the follow limit carry (the
    /// mac's #901): <c>siteFiles.words</c> → <c>followLimitStopped</c> and
    /// <c>followLimitStoppedPreview</c>. The website builder's own error line
    /// above them does not carry them.
    /// </summary>
    public const string FollowLimitStopMarker =
        "of the course's own web pages and stylesheets, which is more than the website builder reads";

    /// <summary>That stop, the build's own sentence LIFTED from between the builder's error and the exit status.</summary>
    private static string? FollowLimitStopExplanation(string output)
    {
        foreach (string line in output.Replace("\r", "").Split('\n'))
            if (line.Contains(FollowLimitStopMarker, StringComparison.Ordinal)) return LiftedLine(line);
        return null;
    }

    /// <summary>A printed line as a sentence: everything before its first ASCII letter or digit taken off (the mac's <c>liftedSentence</c>).</summary>
    internal static string LiftedLine(string line)
    {
        int start = 0;
        while (start < line.Length && !char.IsAsciiLetterOrDigit(line[start])) start++;
        return line[start..].Trim();
    }

    /// <summary>
    /// preview.ps1 refused because this very section is being deployed (#386,
    /// shared-rules.json -> previewWhileItsSectionDeploys.failureExplanationCases):
    /// the launcher's first line, LIFTED with its cross taken off - never
    /// reworded, so one refusal is said one way.
    /// </summary>
    private static string? SectionIsBeingDeployedExplanation(string output)
    {
        const string sign = "is being deployed right now, so it cannot be previewed until that has finished.";
        foreach (string raw in output.Split('\n'))
        {
            string line = raw.Trim();
            if (!line.EndsWith(sign, StringComparison.Ordinal)) continue;
            return line.TrimStart('❌', ' ');
        }
        return null;
    }

    /// <summary>
    /// The mac's builder refused a preview whose address another preview's
    /// live claim holds (#835, shared-rules.json -> twoPreviewsOneAddress;
    /// Windows #868). Windows' own launchers never print it, but the window
    /// lifts it as the contract says: the first line with the cross taken off,
    /// then the second without "Nothing was changed.", which the window says
    /// in its own way.
    /// </summary>
    private static string? AddressIsAnotherPreviewsExplanation(string output)
    {
        const string sign = "is using the same address, and starting this one would stop it.";
        string[] lines = output.Replace("\r", "").Split('\n');
        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index].Trim();
            if (!line.EndsWith(sign, StringComparison.Ordinal) || !line.Contains("cannot be previewed right now: a preview of", StringComparison.Ordinal)) continue;
            int start = 0;
            while (start < line.Length && !char.IsAsciiLetterOrDigit(line[start])) start++;
            string sentence = line[start..];
            string next = index + 1 < lines.Length ? lines[index + 1].Trim().Replace("Nothing was changed.", "").Trim() : "";
            return next.Length > 0 ? sentence + " " + next : sentence;
        }
        return null;
    }

    /// <summary>
    /// What deploy.ps1, or preview.ps1 --build-only, refused with while the
    /// same section was still being deployed (#467 / mac #439,
    /// shared-rules.json -> deployWhileItsSectionDeploys).
    /// <paramref name="ByALaterDeploy"/> is true when a scheduled deploy's
    /// run was in the way; <paramref name="ByAnotherBuild"/> when another
    /// BUILD of the section was (mac #729, Windows #828: the
    /// <c>buildingDeploy</c> and <c>buildingBuild</c> lines); both false when
    /// another deploy of the section was. <paramref name="Sentence"/> is the
    /// launcher's first line with the cross taken off - the sentence the
    /// window shows.
    /// </summary>
    public sealed record SectionDeployRefusal(bool ByALaterDeploy, string Sentence, bool ByAnotherBuild = false);

    /// <summary>The words the refusal always carries, one per leg and per thing in the way (sentences.launcher; pinned by a test).</summary>
    public static readonly string[] SectionDeployRefusalMarkers =
    {
        "so it cannot be deployed again until that has finished.",
        "so it cannot be built until that has finished.",
        // #828 (mac #729): another build of the section in the way.
        "so it cannot be deployed until that has finished.",
        "so it cannot be built again until that has finished.",
    };

    /// <summary>
    /// The part of the first line that names a scheduled deploy's run, as
    /// the launchers say it since #835 (Windows #854, #868).
    /// </summary>
    public const string LaterDeployMarker = "is still being deployed by a scheduled deploy that is still running";

    /// <summary>
    /// The same part as launchers before #835 said it. Still read: a working
    /// folder whose launchers plantoir-mcp has not refreshed (it never does)
    /// prints the old line, and that refusal is still a scheduled deploy's.
    /// </summary>
    public const string OlderLaterDeployMarker = "is still being deployed by a deploy that was set for later";

    /// <summary>The part of the first line that names another build of the section (#828, mac #729).</summary>
    public const string AnotherBuildMarker = "is already being built";

    /// <summary>
    /// The refusal in a launcher's output, LIFTED as #386's is (the
    /// launcher's line already is the sentence a teacher can act on), or
    /// null. Detection reads only the ASCII markers, so a cross that reached
    /// plantoir-mcp as '?' or as mojibake (it reads the launcher without
    /// naming an encoding) cannot hide the refusal; there only
    /// <see cref="SectionDeployRefusal.ByALaterDeploy"/> was used until
    /// #471, which made the server's rebuild, publish and unpublish answers
    /// say the lifted <see cref="SectionDeployRefusal.Sentence"/> itself — so
    /// every leading character up to the course code is taken off, whatever
    /// form the cross arrived in, rather than only a real cross or '?'.
    /// </summary>
    public static SectionDeployRefusal? SectionDeployRefusalOf(string? output)
    {
        if (string.IsNullOrEmpty(output)) return null;
        foreach (string raw in output.Replace("\r", "").Split('\n'))
        {
            string line = raw.Trim();
            if (!SectionDeployRefusalMarkers.Any(marker => line.EndsWith(marker, StringComparison.Ordinal))) continue;
            // Everything before the course code goes, whatever it arrived as:
            // a real cross, '?', or the cross's UTF-8 bytes read in the
            // console's code page ("â\u009dŒ", escaped here). A course code starts
            // with an ASCII letter or digit, and nothing before it is words.
            int start = 0;
            while (start < line.Length && !char.IsAsciiLetterOrDigit(line[start])) start++;
            string sentence = line[start..];
            bool byALaterDeploy = sentence.Contains(LaterDeployMarker, StringComparison.Ordinal)
                                  || sentence.Contains(OlderLaterDeployMarker, StringComparison.Ordinal);
            return new SectionDeployRefusal(byALaterDeploy, sentence,
                ByAnotherBuild: !byALaterDeploy && sentence.Contains(AnotherBuildMarker, StringComparison.Ordinal));
        }
        return null;
    }

    /// <summary>
    /// A folder deploy whose copy did not finish (#304, mac #227): deploy.sh's
    /// cross line, and deploy.ps1's own robocopy-failure line, both mean the
    /// folder is not up to date. Matched on the launcher's words; the copy's
    /// error number means nothing to a teacher.
    /// </summary>
    private static string? FolderCopyExplanation(string output) =>
        output.Contains("Not every page could be copied into the deploy folder", StringComparison.Ordinal)
            ? "Plantoir could not copy every page into your deploy folder, so it is not up to date. Try " +
              "deploying again; if the same thing happens, one of your pages may not open or the folder may " +
              "not be taking new files."
            : null;

    private static string? SetupExplanation(string output)
    {
        if (output.Contains("needs to restart to finish getting ready"))
            return "This PC needs to restart to finish getting ready. Restart it, then try setting up again — it carries on by itself.";
        if (output.Contains("Windows permission was declined"))
            return "Plantoir needs your permission to get this PC ready. Try again, and choose Yes when Windows asks.";
        if (output.Contains("Windows could not add the feature this needs"))
            return "This PC couldn't get ready — check your internet connection, then try setting up again. It's safe to try as many times as you like.";
        return null;
    }

    private static readonly string[] FolderAccessSigns =
    {
        "FileReadError", "Get-FileHash", "Access is denied", "UnauthorizedAccess",
        "is denied", "being used by another process",
    };

    private static string? FolderAccessExplanation(string output) =>
        FolderAccessSigns.Any(output.Contains)
            ? "Plantoir couldn't read every file in this working folder. It may not have permission, or a file is open in another program. Try a folder you own — for example, one on your Desktop."
            : null;

    /// <summary>
    /// The words <c>scripts/deploy.py</c> prints when Cloudflare's own code
    /// says the account can hold no more websites (#723). The mac's
    /// <c>FailureExplainer.cloudflareAccountFullMarker</c>.
    /// </summary>
    public const string CloudflareAccountFullMarker =
        "was not deployed. Your Cloudflare account has no room for another website.";

    /// <summary>
    /// Cloudflare had no room for the section's website (<c>app-rules.json</c>
    /// → <c>failureExplanations</c>, the #723 case). LIFTED, never reworded:
    /// the marker's line from its course code on, then the next two lines that
    /// have words on them, each a paragraph of its own. Asked before the
    /// broader matchers below, because Cloudflare's own words are printed on
    /// the line above and could carry a phrase one of them reads. The mac's
    /// <c>cloudflareAccountFullExplanation(in:)</c>.
    /// </summary>
    private static string? CloudflareAccountFullExplanation(string output)
    {
        const int paragraphsLifted = 3;
        var paragraphs = new List<string>();
        foreach (string line in output.Replace("\r", "").Split('\n'))
        {
            if (paragraphs.Count == 0)
            {
                if (!line.Contains(CloudflareAccountFullMarker, StringComparison.Ordinal)) continue;
                int start = 0;
                while (start < line.Length && !char.IsAsciiLetterOrDigit(line[start])) start++;
                paragraphs.Add(line[start..].Trim());
                continue;
            }
            string advice = line.Trim();
            if (advice.Length > 0) paragraphs.Add(advice);
            if (paragraphs.Count == paragraphsLifted) break;
        }
        return paragraphs.Count == 0 ? null : string.Join("\n\n", paragraphs);
    }

    /// <summary>
    /// Whether a section's deploy failed because Cloudflare had no room for
    /// its website, and <see cref="Explanation"/> says so: when the message
    /// with its three buttons is shown (<c>shared-rules.json</c> →
    /// <c>fullCloudflareAccount.message</c>). Not for sharing unit plans,
    /// whose own line has no "was not deployed".
    /// </summary>
    public static bool CloudflareAccountIsFull(string output) =>
        CloudflareAccountFullExplanation(output) is { } full && Explanation(output) == full;

    /// <remarks>
    /// Matches "Netlify API error 429" (what deploy.py prints for Netlify's
    /// refusal) or "rate limit" — NOT a bare "429" (#482). The sentence names
    /// Netlify, so it may only be said when Netlify is the one limiting: a bare
    /// "429" also matched "Cloudflare API error 429", a "Built in 429ms" timing
    /// and the eight-digit image tag every build prints (about one in seven
    /// hundred carries the digits), and told the teacher Netlify was limiting
    /// deploys when an ordinary build had failed.
    /// <c>app-rules.json</c> → <c>failureExplanations.cases</c> carries the
    /// three that must come back null; the mac's matcher is the same
    /// (<c>FailureExplainer.swift</c>, commit 057775edb).
    /// </remarks>
    private static string? RateLimitExplanation(string output)
    {
        if (!output.Contains("Netlify API error 429", StringComparison.Ordinal)
            && !output.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
            return null;
        return $"Netlify is limiting how often websites can be deployed right now. Try deploying again {WaitDescription(output)}.";
    }

    internal static string WaitDescription(string output)
    {
        int? seconds = SecondsUntilReset(output);
        if (seconds is null) return "in a few minutes";
        if (seconds <= 90) return "in about a minute";
        int minutes = seconds.Value / 60 + (seconds.Value % 60 > 0 ? 1 : 0);
        return $"in about {minutes} minutes";
    }

    /// <summary>Digits immediately after the marker "(in ~" — from "Window resets at: … (in ~59s)."</summary>
    internal static int? SecondsUntilReset(string output)
    {
        const string marker = "(in ~";
        int index = output.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0) return null;
        int start = index + marker.Length;
        int end = start;
        while (end < output.Length && char.IsAsciiDigit(output[end])) end++;
        return end > start && int.TryParse(output[start..end], out int seconds) ? seconds : null;
    }

    private static string? AccountExplanation(string output)
    {
        if (output.Contains("Netlify token missing"))
            return "Your Netlify account isn't connected yet. Add your Netlify access token, then deploy again.";
        if (output.Contains("Netlify API error 401") || output.Contains("Netlify API error 403"))
            return "Netlify didn't accept your access token — it may have expired or been removed. Create a new one on Netlify, then deploy again.";
        return null;
    }

    private static readonly string[] ConnectionSigns =
    {
        "Could not resolve host",
        "nodename nor servname",
        "Temporary failure in name resolution",
        "Network is unreachable",
        "The Internet connection appears to be offline",
    };

    internal static bool SaysThereIsNoConnection(string output) => ConnectionSigns.Any(output.Contains);

    private static string? ConnectionExplanation(string output) =>
        SaysThereIsNoConnection(output)
            ? "Your computer couldn't reach the internet. Check your connection, then try again."
            : null;

    /// <summary>
    /// The words both launchers print when Cloudflare refuses a token that was
    /// just pasted (#725, mac #695): deploy.sh with a cross in front, deploy.ps1
    /// without. The mac's <c>FailureExplainer.tokenRefusedMarker</c>.
    /// </summary>
    public const string TokenRefusedMarker = "Cloudflare did not accept that token";

    /// <summary>
    /// The words both launchers print when a SAVED token could not be checked
    /// because the service did not answer, and the token was kept (#705, mac
    /// #716). The mac's <c>FailureExplainer.savedTokenUnheardMarker</c>.
    /// </summary>
    public const string SavedTokenUnheardMarker = "to check the saved token, so this section was not deployed there";

    /// <summary>
    /// A deploy the teacher was watching stopped for a token or the Account ID
    /// instead of asking (<c>deployTokens.partWay</c>, #1129). Lifted and
    /// joined, and before the refusal that led to it: this says what to do.
    /// </summary>
    private static string? AccountNeededPartWayExplanation(string output) =>
        Models.DeployAccountWording.PartWayNeeds
            .Select(need => LiftedAndJoinedSentence(Models.DeployAccountWording.PartWayFirstLine.Replace("{need}", need), output))
            .FirstOrDefault(sentence => sentence is not null);

    /// <summary>
    /// Cloudflare refused the token the teacher pasted (<c>app-rules.json</c> →
    /// <c>failureExplanations.cases</c> 11 and 12). LIFTED and joined: the
    /// launcher's two lines already are the sentence a teacher acts on.
    /// Asked after <see cref="ConnectionExplanation"/>, in the mac's order;
    /// nothing depends on that today, and case 11 is the whole transcript
    /// Russell met, so it pins that nothing earlier in the chain answers first.
    /// </summary>
    private static string? TokenRefusedExplanation(string output) =>
        LiftedAndJoinedSentence(TokenRefusedMarker, output);

    /// <summary>
    /// Cloudflare, Netlify or GitHub could not be asked about the saved token, so it
    /// was kept and the deploy stopped (cases 13 and 14). Lifted and joined
    /// like the refusal above.
    /// </summary>
    private static string? SavedTokenUnheardExplanation(string output) =>
        LiftedAndJoinedSentence(SavedTokenUnheardMarker, output);

    /// <summary>
    /// The end both launchers give the first line of every refusal to save a
    /// token pasted at a deploy (<c>deployTokens.deployTimeRefusals</c>, #696,
    /// #921). The mac's <c>FailureExplainer.tokenNotSavedMarker</c>.
    /// </summary>
    public const string TokenNotSavedMarker = "saved as your token";

    /// <summary>A pasted token was not saved, and why (cases 23 and 24). Lifted and joined like the two above.</summary>
    private static string? TokenNotSavedExplanation(string output) =>
        LiftedAndJoinedSentence(TokenNotSavedMarker, output);

    /// <summary>
    /// The first line carrying <paramref name="marker"/>, with everything
    /// before its first ASCII letter or digit taken off (the mac's
    /// <c>liftedSentence</c>, #471), joined after a space to the next line
    /// that has words on it — the launchers break one sentence over two lines
    /// for a console's width. Null when no line carries the marker. The mac's
    /// <c>liftedAndJoinedSentence(startingWith:in:)</c>.
    /// </summary>
    internal static string? LiftedAndJoinedSentence(string marker, string output)
    {
        string[] lines = output.Replace("\r", "").Split('\n');
        for (int index = 0; index < lines.Length; index++)
        {
            if (!lines[index].Contains(marker, StringComparison.Ordinal)) continue;
            string line = lines[index];
            int start = 0;
            while (start < line.Length && !char.IsAsciiLetterOrDigit(line[start])) start++;
            string sentence = line[start..].Trim();
            for (int next = index + 1; next < lines.Length; next++)
            {
                string reason = lines[next].Trim();
                if (reason.Length == 0) continue;
                sentence += " " + reason;
                break;
            }
            return sentence;
        }
        return null;
    }

    private static string? MissingBuildExplanation(string output) =>
        output.Contains("Built site not found")
            ? "This website hasn't been built yet. Preview it once, then deploy."
            : null;

    /// <summary>
    /// The build ran, succeeded at everything it could, and still produced no
    /// website, because the section has no front page (index.md).
    ///
    /// Asked BEFORE MissingBuildExplanation, and the order is the point: a
    /// publish runs the build and then the deploy on one transcript, so when a
    /// front page is missing the output carries both lines — and "hasn't been
    /// built yet" is the wrong thing to say to somebody who just watched it
    /// build. The build's own reason is the specific one, so it wins.
    /// </summary>
    /// <summary>
    /// The mac's builder could not be handed the working folder at all
    /// (#221, #230): the daemon refused the bind mount with
    /// "bind source path does not exist". This app builds natively and has no
    /// mount, so the output cannot appear here today; the case is implemented
    /// anyway so the two explainers stay ONE list of troubles, exactly as
    /// every other case is.
    ///
    /// <para>Matched NARROWLY and asked LAST, both copied from the mac rather
    /// than re-derived: "Error response from daemon" was the tempting
    /// substring and would tell a teacher whose disk was full to check where
    /// their folder is kept, and a matcher placed earlier could shadow the
    /// specific troubles above it. The sentence is the contract's, and it
    /// reads mac-shaped (the home-folder advice is the mac VM's limit); said
    /// so on #230 rather than forked.</para>
    /// </summary>
    private static string? WorkspaceNotCreatedExplanation(string output) =>
        output.Contains("bind source path does not exist")
            ? "Plantoir could not get this folder ready for building. Check that it is inside your home folder — on your Desktop or in Documents, for example — and not on an external drive or in a shared location, then try again."
            : null;

    private static string? MissingFrontPageExplanation(string output) =>
        output.Contains("no front page, so no website was produced")
            ? "This section has no front page, so there is no website to deploy. Put the front page back, then deploy again."
            : null;

    /// <summary>
    /// A section whose FRONT PAGE's settings cannot be read (#300, the mac's
    /// #246): the build hides such a page, so there is no website to deploy.
    /// Asked before the missing-front-page and missing-build cards — the
    /// build's line deliberately never says "no front page", and it is
    /// followed by "Built site not found" — and the line number is read only
    /// from the same line as the sign. The mac's
    /// <c>FailureExplainer.unreadableFrontPageExplanation</c>, word for word.
    /// </summary>
    private static string? UnreadableFrontPageExplanation(string output)
    {
        const string sign = "the settings at the top of its front page could not be read";
        int at = output.IndexOf(sign, StringComparison.Ordinal);
        if (at < 0) return null;
        const string headline = "The settings at the top of this section's front page could not be read, "
            + "so there is no website to deploy. ";
        return LineNumberAfter("(near line ", output[(at + sign.Length)..]) is { } line
            ? headline + $"Open the front page in Obsidian, fix its settings near line {line}, then deploy again."
            : headline + "Open the front page in Obsidian, fix its settings, then deploy again.";
    }

    /// <summary>The number after <paramref name="marker"/>, only when the marker is on the same line.</summary>
    private static int? LineNumberAfter(string marker, string text)
    {
        int at = text.IndexOf(marker, StringComparison.Ordinal);
        if (at < 0 || text[..at].Contains('\n')) return null;
        string digits = new(text[(at + marker.Length)..].TakeWhile(char.IsAsciiDigit).ToArray());
        return int.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int line) ? line : null;
    }

    /// <summary>
    /// A share of unit plans never proved, and put back by itself (#992, ruling
    /// 204): <c>share_plan.py</c> says it only once it is so, a paragraph a
    /// line, and all of it is said here (ruling 274.4).
    /// </summary>
    private static string? PlansPutBackExplanation(string output) =>
        output.Contains(Models.PlanSharingWording.AddressNotCheckedReason, StringComparison.Ordinal)
            ? Models.PlanSharingWording.AddressNotChecked : null;
}
