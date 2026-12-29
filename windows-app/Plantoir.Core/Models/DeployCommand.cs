using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Plantoir.Core.Models;

/// <summary>
/// What deploy.ps1 (or deploy.sh) is asked to do for one section, at one
/// destination.
///
/// One place decides this, because several now ask: the Deploy button, the
/// assistant, and a scheduled deploy task. Building the arguments separately
/// in each would let a scheduled Cloudflare deploy quietly go to Netlify —
/// the failure would appear once, overnight, on a live class site.
///
/// A course can publish to more than one destination now (redundancy against
/// one host having a bad day) — see
/// <see cref="CourseConfiguration.AllDeployDestinations"/>. The functions
/// here that take a single <c>destination</c> are the ones a multi-destination
/// deploy calls once per leg; the ones that take a whole
/// <c>CourseConfiguration</c> are thin wrappers over those, kept so every
/// existing caller and existing test — all written against "this course's
/// ONE destination" — keeps working unchanged, reading <c>DeployTarget</c> as
/// that one destination. Mirrors the mac's `DeployCommand.swift`.
/// </summary>
public static class DeployCommand
{
    /// <summary>The launcher in the teacher's working folder.</summary>
    public const string ScriptName = "deploy.ps1";

    /// <summary>
    /// The arguments for one section's deploy, to one destination.
    ///
    /// Every destination is NAMED, Netlify included (<c>--target netlify</c>),
    /// since #739 (mac #668). Before that Netlify passed no flag, as the
    /// launcher's default; but a deploy.ps1 given no destination now reads the
    /// course's SAVED destinations and deploys every one of them, a leg each,
    /// so a flagless Netlify leg of a course that also deploys elsewhere would
    /// run every leg again. Naming it keeps one call, one destination
    /// (<c>app-rules.json</c> → <c>deployArguments</c>). Anything that is not
    /// a folder, Cloudflare or GitHub Pages is Netlify, as an absent <c>deploy_target</c> is.
    /// </summary>
    /// <param name="unattended">
    /// Nobody is at the computer, so any question the publish would ask must
    /// become a refusal rather than a prompt.
    /// </param>
    /// <remarks>
    /// <para><b>Only a SCHEDULED deploy passes <paramref name="unattended"/>,
    /// and the default matters more than the flag.</b> Pressing Deploy runs
    /// the launcher through a pseudo-terminal, so a question from the
    /// publishing step comes back to the app and becomes a dialog the teacher
    /// answers — that is the feature, not a fault. The assistant is the same:
    /// somebody is plainly there. Passing the flag from either of those would
    /// turn a question a teacher is entitled to answer into a refusal.</para>
    ///
    /// <para><b>The flag goes here rather than being appended by the caller</b>,
    /// which is where this app put it until 2026-09-09. Whether anybody is
    /// there to answer is a fact about who is RUNNING, not about the course —
    /// but its POSITION in the argument list is a fact about the launcher, and
    /// a caller pasting it on the end was a second place that had to agree
    /// with <c>app-rules.json</c> → <c>deployArguments</c>. It goes straight
    /// after the course and section, before the destination, so every shape of
    /// deploy carries it in the same place.</para>
    /// </remarks>
    public static IReadOnlyList<string> Arguments(
        string courseCode,
        int sectionNumber,
        CourseConfiguration.DeployDestination destination,
        string cloudflareAccountID = "",
        bool unattended = false,
        string? keepReplacedIn = null,
        string? reportFile = null,
        bool accountsFromSettings = false)
    {
        var args = new List<string> { courseCode, sectionNumber.ToString() };
        if (unattended) args.Add("--non-interactive");
        // Somebody is watching, and a token is still never asked for part-way
        // (deployTokens.partWay, #1129). A folder has no token.
        if (accountsFromSettings && destination.Type != "local_folder") args.Add(DeployAccountWording.PartWayFlag);
        // Where a rebuild the deploy makes for itself writes what it would
        // have changed in the course, instead of writing it there, so it lands
        // in the deploy's step (#1097; the mac's DeployCommand.arguments(reportFile:)).
        // Given only by a deploy that is a step, for every kind of destination.
        if (reportFile is not null)
        {
            args.Add(Plantoir.Core.Scripting.PreflightReport.Flag);
            args.Add(reportFile);
        }
        if (destination.Type == "local_folder")
        {
            args.Add("--to-folder");
            // TRIMMED, the way DeployFolderProblem checked it (#304): a
            // trailing space names another folder.
            args.Add(destination.Path.Trim());
            // Where the copy keeps every file it replaces or removes (#1071
            // D1a), so the deploy's step can put the folder back: a folder of
            // its own in the working folder's held place, named by
            // MultiDestinationDeployRunner for this deploy (D2b; the mac's
            // DeployCommand.arguments(keepReplacedIn:)). GitHub Pages passes
            // it too, below; the other web hosts never do.
            if (keepReplacedIn is not null)
            {
                args.Add("--keep-replaced-in");
                args.Add(keepReplacedIn);
            }
            return args;
        }

        if (destination.Type == "github_pages")
        {
            args.Add("--target");
            args.Add("github");
            // GitHub keeps no earlier version of a website, so the deploy keeps
            // the one it replaces here, for Undo Deploy (#669:
            // shared-rules.json, githubPages.undoDeploy).
            if (keepReplacedIn is not null)
            {
                args.Add("--keep-replaced-in");
                args.Add(keepReplacedIn);
            }
            return args;
        }

        if (destination.Type != "cloudflare_pages")
        {
            args.Add("--target");
            args.Add("netlify");
            return args;
        }

        args.Add("--target");
        args.Add("cloudflare");

        string identifier = cloudflareAccountID.Trim();
        if (!string.IsNullOrEmpty(identifier))
        {
            args.Add("--account");
            args.Add(identifier);
        }

        return args;
    }

    /// <summary>The arguments for one section's deploy, to this course's PRIMARY destination only.</summary>
    public static IReadOnlyList<string> Arguments(
        string courseCode,
        int sectionNumber,
        CourseConfiguration configuration,
        string cloudflareAccountID = "",
        bool unattended = false) =>
        Arguments(courseCode, sectionNumber,
            new CourseConfiguration.DeployDestination(configuration.DeployTarget, configuration.DeployFolderPath),
            cloudflareAccountID, unattended);

    /// <summary>Where a destination deploys to, in the teacher's words.</summary>
    public static string DestinationDescription(CourseConfiguration.DeployDestination destination)
    {
        if (destination.Type == "local_folder")
            return destination.Path;
        if (destination.Type == "cloudflare_pages")
            return "Cloudflare Pages";
        if (destination.Type == "github_pages")
            return "GitHub Pages";
        return "Netlify";
    }

    /// <summary>
    /// A destination by TYPE, in the words an approval card and list_courses
    /// use: "Netlify", "Cloudflare Pages", "GitHub Pages", "a folder on this computer" — never a
    /// path, which is machinery on those surfaces and blank for a folder not
    /// chosen yet (<c>scheduledDeployRefusals.planOpening.cardNaming</c>).
    /// </summary>
    public static string CardWords(CourseConfiguration.DeployDestination destination) => destination.Type switch
    {
        "local_folder" => "a folder on this computer",
        "cloudflare_pages" => "Cloudflare Pages",
        "github_pages" => "GitHub Pages",
        _ => "Netlify",
    };

    /// <summary>
    /// Every destination a course deploys to, by TYPE, primary first then each
    /// additional in the order saved, joined "A", "A and B", "A, B and C" (#400,
    /// #404). Built from <see cref="CourseConfiguration.AllDeployDestinations"/>,
    /// the list every deploy walks.
    /// </summary>
    public static string EveryDestinationByType(CourseConfiguration configuration) =>
        Plantoir.Core.Scripting.MultiDestinationDeployRunner.JoinedWithAnd(
            configuration.AllDeployDestinations.Select(CardWords).ToList());

    /// <summary>
    /// <see cref="EveryDestinationByType(CourseConfiguration)"/>, read from the
    /// course's settings ON DISK at the moment of the call (#344 / mac #322).
    /// The assistant window's own copy of a course is a snapshot taken when it
    /// opened; a destination changed in Course Settings afterwards left the
    /// approval card naming the OLD one. Falls back to <paramref name="opened"/>
    /// only when the course can no longer be found.
    /// </summary>
    public static string EveryDestinationByTypeAtTheCall(string workspacePath, string courseCode, CourseConfiguration opened)
    {
        var now = Workspace.DiscoverCourses(workspacePath)
            .FirstOrDefault(course => string.Equals(course.Code, courseCode, StringComparison.OrdinalIgnoreCase));
        return EveryDestinationByType(now?.Configuration ?? opened);
    }

    /// <summary>Where this course's PRIMARY destination deploys to, in the teacher's words.</summary>
    public static string DestinationDescription(CourseConfiguration configuration) =>
        DestinationDescription(new CourseConfiguration.DeployDestination(configuration.DeployTarget, configuration.DeployFolderPath));

    /// <summary>
    /// The marker file the deployer writes the first time a section goes out
    /// to a given destination TYPE, or null for a destination that keeps
    /// none. Keyed purely by destination TYPE (never by whether that type
    /// happens to be primary or additional) — an additional Cloudflare
    /// target reuses the identical marker path a primary Cloudflare target
    /// would.
    /// </summary>
    public static string? FirstDeployMarkerPath(int sectionNumber, Course course, string destinationType)
    {
        if (destinationType == "local_folder")
            return null;

        return Path.Combine(course.DirectoryPath, MarkerFolderName(destinationType), $"section{sectionNumber}.json");
    }

    /// <summary>The folder in a course that holds its records of one web host.</summary>
    public static string MarkerFolderName(string destinationType) => destinationType switch
    {
        "cloudflare_pages" => ".cloudflare_sites",
        "github_pages" => ".github_sites",
        _ => ".netlify_sites",
    };

    /// <summary>Every folder a course holds its records of a web host in.</summary>
    public static readonly IReadOnlyList<string> MarkerFolderNames = new[] { ".netlify_sites", ".cloudflare_sites", ".github_sites" };

    /// <summary>The marker file for this course's PRIMARY destination.</summary>
    public static string? FirstDeployMarkerPath(int sectionNumber, Course course) =>
        FirstDeployMarkerPath(sectionNumber, course, course.Configuration.DeployTarget);

    /// <summary>
    /// True when this section has been deployed to the given destination TYPE
    /// at least once, so a deploy to it asks the teacher nothing.
    /// </summary>
    public static bool HasDeployedBefore(int sectionNumber, Course course, string destinationType)
    {
        string? marker = FirstDeployMarkerPath(sectionNumber, course, destinationType);
        if (marker is null) return true;
        return File.Exists(marker);
    }

    /// <summary>True when this section has been deployed to its PRIMARY destination at least once.</summary>
    public static bool HasDeployedBefore(int sectionNumber, Course course) =>
        HasDeployedBefore(sectionNumber, course, course.Configuration.DeployTarget);
}
