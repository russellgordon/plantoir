namespace Plantoir.Core.Scripting;

/// <summary>A label shown to the teacher and the marker searched for in output.</summary>
public sealed record TaskMilestone(string Label, string Marker);

/// <summary>
/// The ordered milestone lists for each task, with markers matched against
/// what the WINDOWS launchers really print (the .ps1 output differs from the
/// .sh output in its host-side lines; the in-container Python lines are
/// shared). Every label ends with an ellipsis — the shared invariant.
/// </summary>
public static class TaskMilestones
{
    public static readonly IReadOnlyList<TaskMilestone> CourseCreation = new[]
    {
        new TaskMilestone("Getting things ready…", "Detected host timezone offset"),
        new TaskMilestone("Getting ready…", "Welcome to the Course Setup Script"),
        new TaskMilestone("Preparing your course folder…", "'Media' folder"),
        new TaskMilestone("Choosing appearance…", "Quartz Locale"),
        new TaskMilestone("Setting up sections…", "timetable section numbers"),
        new TaskMilestone("Creating folders and files…", "Select folders/files to HIDE"),
        new TaskMilestone("Finishing up…", "set up successfully"),
    };

    public static readonly IReadOnlyList<TaskMilestone> ExampleCourse = new[]
    {
        // A THIRD marker the mac's example-course list does not have, and it
        // passes MilestoneContractTests.EveryTaskShowsTheSharedStepsTheMacShows
        // by a margin nobody designed. That test compares only the markers
        // classified in app-rules.json → markerOrigins.origins, and the key
        // there is "Host timezone offset" — not this string — so this one
        // filters out of BOTH sides before the comparison and the two lists
        // agree about what is left.
        //
        // Which means: if anyone ever "tidies" that origins key to match the
        // full text a launcher prints, this test starts failing, and the cause
        // will look nothing like the change that caused it. The fix would then
        // be a decision about whether the two example-course lists should show
        // the same steps — not a change to the readout. Flagged from the mac in
        // GitHub issue #121 and written down here, because a closed issue is
        // not where somebody editing a marker string will look.
        new TaskMilestone("Getting things ready…", "Detected host timezone offset"),
        new TaskMilestone("Copying the example course…", "Example Course installed to"),
        new TaskMilestone("Finishing up…", "EXAMPLE_COURSE_CODE="),
    };

    public static readonly IReadOnlyList<TaskMilestone> Preview = new[]
    {
        new TaskMilestone("Getting things ready…", "Running the website builder on this PC"),
        new TaskMilestone("Gathering your content…", "Copying shared folders"),
        new TaskMilestone("Applying your settings…", "Updated pageTitle"),
        new TaskMilestone("Preparing components…", "Installing dependencies"),
        new TaskMilestone("Building your site…", "Quartz v4"),
        // "Launching Quartz preview" — build_site.py's own print — fires BEFORE
        // `quartz build --serve` even starts, so it used to complete every
        // milestone at once and pin the bar on this step for the whole real
        // build (TODO.md item 1, found 2026-08-19). "Done processing" is
        // patches/build.ts's own line, printed once the fresh site is actually
        // written to disk — verified against a real `preview.ps1 --build-only`
        // transcript 2026-08-23 ("Quartz v4.5.0" then "Done processing N files
        // in Ns"). markerOrigins.origins in contracts/app-rules.json calls
        // this "elsewhere" (Quartz's own output, not shared Python).
        new TaskMilestone("Opening the preview…", "Done processing"),
    };

    public static readonly IReadOnlyList<TaskMilestone> Deploy = new[]
    {
        new TaskMilestone("Getting things ready…", "Host timezone offset"),
        new TaskMilestone("Starting up…", "from this PC"),
        new TaskMilestone("Checking your site…", "Deploying from local build"),
        new TaskMilestone("Connecting to Netlify…", "Netlify site"),
        new TaskMilestone("Comparing what changed…", "delta deploy manifest"),
        new TaskMilestone("Uploading your pages…", "Delta deploy created"),
        new TaskMilestone("Finishing up…", "Deploy complete"),
    };

    /// <summary>Rebuild + publish presented as ONE task with one bar.</summary>
    public static readonly IReadOnlyList<TaskMilestone> BuildAndDeploy = new[]
    {
        new TaskMilestone("Getting things ready…", "Running the website builder on this PC"),
        new TaskMilestone("Gathering your content…", "Copying shared folders"),
        new TaskMilestone("Building your site…", "Quartz v4"),
        new TaskMilestone("Connecting to Netlify…", "Netlify site"),
        new TaskMilestone("Uploading your pages…", "Delta deploy created"),
        new TaskMilestone("Finishing up…", "Deploy complete"),
    };

    /// <summary>
    /// Folder-mode publish: the site is already built on the host, so the
    /// launcher only mirrors changed files into the chosen folder — quick,
    /// containerless, and never mentioning Netlify (row 102d).
    /// </summary>
    public static readonly IReadOnlyList<TaskMilestone> DeployToFolder = new[]
    {
        new TaskMilestone("Checking your site…", "Host timezone offset"),
        new TaskMilestone("Copying your files…", "to a folder"),
        new TaskMilestone("Finishing up…", "PUBLISHED_FOLDER="),
    };

    /// <summary>Rebuild + folder publish presented as ONE task with one bar.</summary>
    public static readonly IReadOnlyList<TaskMilestone> BuildAndDeployToFolder = new[]
    {
        new TaskMilestone("Getting things ready…", "Running the website builder on this PC"),
        new TaskMilestone("Gathering your content…", "Copying shared folders"),
        new TaskMilestone("Building your site…", "Quartz v4"),
        new TaskMilestone("Copying your files…", "to a folder"),
        new TaskMilestone("Finishing up…", "PUBLISHED_FOLDER="),
    };

    /// <summary>
    /// Cloudflare publish. The phrases match what deploy.py prints on that
    /// path — and, like folder mode, never say Netlify.
    /// </summary>
    public static readonly IReadOnlyList<TaskMilestone> DeployToCloudflare = new[]
    {
        new TaskMilestone("Getting things ready…", "Host timezone offset"),
        new TaskMilestone("Starting up…", "from this PC"),
        new TaskMilestone("Checking your site…", "Deploying from local build"),
        new TaskMilestone("Connecting to Cloudflare…", "Cloudflare project"),
        new TaskMilestone("Uploading your pages…", "Uploading the built site"),
        new TaskMilestone("Finishing up…", "Deploy complete"),
    };

    /// <summary>Rebuild + Cloudflare publish presented as ONE task with one bar.</summary>
    public static readonly IReadOnlyList<TaskMilestone> BuildAndDeployToCloudflare = new[]
    {
        new TaskMilestone("Getting things ready…", "Running the website builder on this PC"),
        new TaskMilestone("Gathering your content…", "Copying shared folders"),
        new TaskMilestone("Building your site…", "Quartz v4"),
        new TaskMilestone("Connecting to Cloudflare…", "Cloudflare project"),
        new TaskMilestone("Uploading your pages…", "Uploading the built site"),
        new TaskMilestone("Finishing up…", "Deploy complete"),
    };

    /// <summary>
    /// Deploying to GitHub Pages (#669). The website is live only when GitHub
    /// has put it up, about a minute after the upload, so that wait is a step
    /// of its own, in ruling 304.5's words. The last four are deploy.py's own lines
    /// (<c>shared-rules.json</c>, <c>githubPages.progress</c>).
    /// </summary>
    public static readonly IReadOnlyList<TaskMilestone> DeployToGitHubPages = new[]
    {
        new TaskMilestone("Getting things ready…", "Host timezone offset"),
        new TaskMilestone("Starting up…", "from this PC"),
        new TaskMilestone("Checking your site…", "Deploying from local build"),
        new TaskMilestone("Connecting to GitHub…", "GitHub repository"),
        new TaskMilestone("Uploading your pages…", "Uploading the built site to GitHub"),
        new TaskMilestone("Waiting for GitHub to put the new version up. This takes about a minute…", "Waiting for GitHub to put the new version up"),
        new TaskMilestone("Finishing up…", "Deploy complete"),
    };

    /// <summary>Rebuild + a deploy to GitHub Pages presented as ONE task with one bar.</summary>
    public static readonly IReadOnlyList<TaskMilestone> BuildAndDeployToGitHubPages = new[]
    {
        new TaskMilestone("Getting things ready…", "Running the website builder on this PC"),
        new TaskMilestone("Gathering your content…", "Copying shared folders"),
        new TaskMilestone("Building your site…", "Quartz v4"),
        new TaskMilestone("Connecting to GitHub…", "GitHub repository"),
        new TaskMilestone("Uploading your pages…", "Uploading the built site to GitHub"),
        new TaskMilestone("Waiting for GitHub to put the new version up. This takes about a minute…", "Waiting for GitHub to put the new version up"),
        new TaskMilestone("Finishing up…", "Deploy complete"),
    };

    public static IEnumerable<IReadOnlyList<TaskMilestone>> AllLists
    {
        get
        {
            yield return CourseCreation;
            yield return ExampleCourse;
            yield return Preview;
            yield return Deploy;
            yield return BuildAndDeploy;
            yield return DeployToFolder;
            yield return BuildAndDeployToFolder;
            yield return DeployToCloudflare;
            yield return BuildAndDeployToCloudflare;
            yield return DeployToGitHubPages;
            yield return BuildAndDeployToGitHubPages;
        }
    }
}
