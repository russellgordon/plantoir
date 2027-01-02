<#
.SYNOPSIS
    Every destination, and every pairing, published for real and fetched back.
    The Windows counterpart of verify-deploy.sh.

.DESCRIPTION
    WHY THIS EXISTS AND WHY IT IS SEPARATE FROM THE SUITE
    =====================================================
    `verify.sh` is bash and does not run on Windows, and `verify-deploy.sh` is
    bash too â€” so until now the PowerShell half of publishing had NO automated
    gate of any kind. That is not a theoretical gap. It is exactly how
    `deploy.ps1` came to contain a check that was true for every site with two
    or more pages, which made publishing to a folder impossible on this
    platform and was found only by publishing by hand (GUI-IMPROVEMENTS row
    410).

    Like its mac sibling this is opt-in and never wired into anything: it needs
    credentials, it needs the network, and it CREATES REAL SITES on real
    accounts. Run it when the publishing path changes.

    WHAT IT IS GUARDING AGAINST, SPECIFICALLY
    =========================================
    Both of these shipped on one platform or the other, and neither was caught
    by a unit test:

      * A preview build reaching a published site. Serve mode bakes a
        live-reload client into every page; on a published site that script
        makes a student's browser ask permission to "access other apps and
        services on this device".
      * A publish that reported success and copied the wrong thing â€” or
        nothing at all.

    Both are invisible to any check that does not publish and then LOOK at what
    came out. That is this script's whole job.

    A NOTE ON WHAT "SKIP" MEANS HERE
    ================================
    A destination with no credentials on this machine is SKIPPED, loudly, and
    the run can still pass. A destination that is configured and then fails is
    a FAILURE. The distinction matters: a script that quietly passes because it
    ran nothing is the failure mode this whole file exists to prevent.

    SHARING UNIT PLANS IS THE EXCEPTION. The last line of the Result block says
    "SHARING LEG: RAN" or "SHARING LEG: DID NOT RUN" and why, and a run whose
    sharing leg did not run exits 1, whatever else passed.

    SO IS THE RENDERED CHECK (#917, #597). After the destinations each host's
    site is opened in Edge and in Playwright's WebKit by
    browser-checks\rendered_features.mjs, on the fixture pages planted from
    browser-checks\fixtures\rendered (removed on every exit). The hosts are a
    list, and one that was not reached, for want of credentials or of an
    address, is a FAILURE by name. Edge is required; a WebKit that is not on
    this PC is a skip, by name (ruled on #893, 2026-11-14).

.PARAMETER WorkingFolder
    A Plantoir working folder. Defaults to a copy made for testing, never a
    teacher's own.

.PARAMETER FirstPublish
    Publish as a FIRST publish (#123, #623): the saved surname and the
    section's Netlify and Cloudflare site records are moved aside (renamed,
    never deleted) once the run has started,
    a random letters-only surname is given when deploy.py asks for one, and so
    each host gets a NEW site with a name nobody has. Everything moved aside is
    put back on every exit path from then on, Ctrl+C included (a run killed
    outright is put right by the next run's preflight), and the records this
    run wrote are deleted, so the
    course points at its own sites again. The sites it made are listed in the
    Result block, and deleted at the end through each host's own API, only
    when the name carries this run's random surname (#917).
    Without it, the run publishes to the
    sites the section already has and asks nothing.
    A file a brand-new site does not yet serve as its check wants is asked
    for again every 5 s for up to 60 s (#743, the mac's #740). A plain run
    asks again too, the first time after 10 s (#762, #917). The Result block
    counts the retries per site.

.PARAMETER RenderedHere
    The rendered check on this PC only (#893, verify.sh's step 6h-r): the
    course's section with the fixture pages is deployed to a folder, opened in
    Edge and in Playwright's WebKit, and then every row is proven red on a
    copy of it broken one way at a time. No publishing host is touched and no
    credentials are needed; the browsers' driver, a simulation and Google's
    fonts still come from the network. For a change to what a site renders.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File verify-deploy.ps1 `
        -WorkingFolder "C:\Users\me\Desktop\plantoir-test" -Course ICS3U -Section 1

.PARAMETER SelfTest
    Prove the wait for Cloudflare's production address (#680, the mac's
    #665) against a stub server on 127.0.0.1, and since #743 the retry of a
    brand-new site's files, and since #877 of its pages and links, against
    two more: no credentials, no network, no working folder. The same cases
    as `./verify-deploy.sh --self-test` has for them, by the same names. Run it before a
    real run whenever the wait or the retry changes.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File verify-deploy.ps1 -FirstPublish

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File verify-deploy.ps1 -SelfTest
#>
[CmdletBinding()]
param(
    [string]$WorkingFolder = "$env:USERPROFILE\Desktop\plantoir-deploy-verify",
    [string]$Course = "ICS3U",
    [int]$Section = 1,
    [switch]$FirstPublish,
    [switch]$RenderedHere,
    [switch]$SelfTest
)

$ErrorActionPreference = 'Continue'
$script:Pass = 0
$script:Fail = 0
$script:Skip = 0
$script:Failures = @()
$script:ReachedTheEnd = $false

function Hdr([string]$text) {
    Write-Host ""
    Write-Host "== $text" -ForegroundColor Cyan
}
# $script:Quiet is set only by -SelfTest, around the calls it judges: their
# own lines would read as the run's (the mac's self-test captures them in a
# subshell for the same reason).
$script:Quiet = $false
function Ok([string]$text) { $script:Pass++; if (-not $script:Quiet) { Write-Host "  [ok]   $text" -ForegroundColor DarkGray } }
function No([string]$text) { $script:Fail++; $script:Failures += $text; if (-not $script:Quiet) { Write-Host "  [FAIL] $text" -ForegroundColor Red } }
function Skipped([string]$text) { $script:Skip++; if (-not $script:Quiet) { Write-Host "  [skip] $text" -ForegroundColor Yellow } }
# Whether the unit plans were really shared, set by that leg itself: RAN only
# once it has gone through to Stop Sharing. Printed as the LAST line of the
# Result block, so that a tail of the log keeps it; $true only when it ran.
# verify-deploy.sh's print_plans_leg is its twin, word for word, and
# vm-tools' pc-verify-deploy.sh reads the line.
$script:PlansLeg = 'DID NOT RUN (the run never reached it)'
function Write-PlansLeg {
    if ($script:PlansLeg -ceq 'RAN') { Write-Host "  SHARING LEG: RAN"; return $true }
    Write-Host "  SHARING LEG: $($script:PlansLeg), so this run is not a pass" -ForegroundColor Red
    return $false
}

# ------------------------------------- Cloudflare's production address (#680)
# `wrangler pages deploy` returns when the upload is accepted, not when
# <project>.pages.dev serves it. At the 1.8.5 cut a single Cloudflare leg
# was judged while production still served the deployment before it: eight
# checks failed, and two minutes later all of them passed (#630). So each
# leg waits, for at most $CfWait seconds, for production to serve what this
# leg uploaded. Not getting there is a FAILURE that says so, after which the
# run judges what production does serve. Never a skip, never an exit.
#
# "What this leg uploaded" is the subtle half, and the reason this is not
# the front-page-only wait it was until #680. The built site holds nothing
# unique per build, so when only static files or headers moved
# (static/pyodide/*, _headers, KaTeX) the old and new deployments have the
# same index.html, and a front-page wait passed while production still
# served the old one - the shape of the 1.8.5 failures. The borrowed page of
# runnable code therefore carries a mark made fresh for every run
# ($script:RunMark, appended where the page is written), and production must
# serve BOTH the front page and that page byte for byte as uploaded. The
# previous run's deployment cannot carry this run's mark. The twin of
# verify-deploy.sh's snapshot_cloudflare_upload / wait_for_cloudflare_production
# (#665), wording included, with " - " for its " (em dash) ".
#
# The environment overrides exist for -SelfTest, which runs the wait against
# a stub in seconds; a real run leaves them alone. `if`, not `??`: this is
# Windows PowerShell 5.1.
$script:CfPoll = 5
if ($env:VERIFY_DEPLOY_CF_POLL) { $script:CfPoll = [int]$env:VERIFY_DEPLOY_CF_POLL }
$script:CfWait = 120
if ($env:VERIFY_DEPLOY_CF_WAIT) { $script:CfWait = [int]$env:VERIFY_DEPLOY_CF_WAIT }
# GitHub Pages (#669): its pages may be up to 10 minutes old, and one more.
$script:GhPoll = 5
$script:GhWait = 660
$script:RunMark = "plantoir-verify-deploy-run-$([DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ'))-$PID"
$script:CfWaited = -1
# curl.exe by full path, as the mac uses curl. Set here rather than with the
# other checks' helpers below because -SelfTest needs it before the preflight.
$script:Curl = Join-Path $env:SystemRoot "System32\curl.exe"
$script:Measured = @()
# Any line saying a deploy builds first (#749, #799): deploy.ps1's four first
# lines, and deploy.py's own rebuilds for Netlify and Cloudflare.
$script:BuiltAgainLines = 'Plantoir has been updated since this site was built|Rebuilding it before it is deployed|Something in this course has changed since its site was last built|last build is dated later than now|Rebuilding site for production|Updating Quartz baseUrl|rebuilding for production'
$script:Page799 = $null
$script:TrailDir799 = $null

# Called the moment a Cloudflare leg returns, because in a pairing the next
# leg can rebuild the section before production is judged. Keeps a copy of
# what was uploaded, and when the upload returned. Returns $true when the
# copy can be judged against.
#
# The upload is found from deploy.py's LAST "Deploying from local build:"
# line, which on Windows names %LOCALAPPDATA%\Plantoir\builds\<id>\<COURSE>\
# section<N>\public (there is no fixed $PUBLIC_DIR as on the mac, so the
# files are copied from the folder the line names). The `\s*` before `$`
# swallows the transcript's `\r`. The suffix check alone would accept
# ANOTHER working folder's build of the same course and section (same
# suffix, different <id>); the MARK check below is what rules that out,
# since no other folder's page carries this run's mark.
function Save-CloudflareUpload([string]$What, [string]$Log, [string]$Snapshot) {
    Remove-Item -LiteralPath $Snapshot -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force -Path $Snapshot | Out-Null
    [IO.File]::WriteAllText((Join-Path $Snapshot 'uploaded-at'), [string][DateTimeOffset]::UtcNow.ToUnixTimeSeconds())
    $built = [regex]::Matches([string]$Log, '(?m)Deploying from local build: (.+?)\s*$') | Select-Object -Last 1
    $suffix = "\$Course\section$Section\public"
    if (-not $built -or -not $built.Groups[1].Value.EndsWith($suffix, [StringComparison]::OrdinalIgnoreCase)) {
        No "$What - the leg did not say it uploaded this section's build, so what production should serve is unknown"
        return $false
    }
    $public = $built.Groups[1].Value
    try {
        Copy-Item -LiteralPath (Join-Path $public 'index.html') -Destination (Join-Path $Snapshot 'front.html') -ErrorAction Stop
        Copy-Item -LiteralPath (Join-Path $public 'Runner-Deploy-Check.html') -Destination (Join-Path $Snapshot 'runner.html') -ErrorAction Stop
    } catch {
        No "$What - the uploaded build has no front page or no page of runnable code to compare production with"
        return $false
    }
    $runner = [IO.File]::ReadAllText((Join-Path $Snapshot 'runner.html'))
    if ($runner.IndexOf($script:RunMark, [StringComparison]::Ordinal) -lt 0) {
        No "$What - the uploaded page of runnable code does not carry this run's mark, so this deployment could not be told from the last"
        return $false
    }
    return $true
}

# Polls production's front page and page of runnable code until both are the
# snapshot's bytes. A 404 or no answer is "not yet" (a brand-new project's
# first publish). Comparing against the deployment's own
# <hash>.<project>.pages.dev was rejected: on a project's first publish that
# subdomain resolves LATER than production (Url-FromLog's comment), and it is
# not the address a teacher hands out.
function Wait-CloudflareProduction([string]$What, [string]$Url, [string]$Snapshot) {
    $base = $Url.TrimEnd('/')
    $wantFront = (Get-FileHash -LiteralPath (Join-Path $Snapshot 'front.html')).Hash
    $wantRunner = (Get-FileHash -LiteralPath (Join-Path $Snapshot 'runner.html')).Hash
    $uploaded = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    try { $uploaded = [int64]([IO.File]::ReadAllText((Join-Path $Snapshot 'uploaded-at')).Trim()) } catch { }
    $fetchedFront = Join-Path $Snapshot 'fetched-front.html'
    $fetchedRunner = Join-Path $Snapshot 'fetched-runner.html'
    $script:CfWaited = -1
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        Remove-Item -LiteralPath $fetchedFront, $fetchedRunner -ErrorAction SilentlyContinue
        & $script:Curl -s -L --max-time 20 -H "Cache-Control: no-cache" -o $fetchedFront "$base/" 2>$null
        & $script:Curl -s -L --max-time 20 -H "Cache-Control: no-cache" -o $fetchedRunner "$base/Runner-Deploy-Check" 2>$null
        $waited = [int][Math]::Floor($clock.Elapsed.TotalSeconds)
        if ((Test-Path -LiteralPath $fetchedFront) -and (Test-Path -LiteralPath $fetchedRunner) -and
            (Get-FileHash -LiteralPath $fetchedFront).Hash -eq $wantFront -and
            (Get-FileHash -LiteralPath $fetchedRunner).Hash -eq $wantRunner) {
            $sinceUpload = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds() - $uploaded
            $script:CfWaited = $waited
            Ok "$What - production serves this deployment's front page and page of runnable code (after $waited s)"
            $script:Measured += "${What}: production matched the upload after $waited s of waiting, $sinceUpload s after its upload returned (a wait of 0 s on a later leg means the same bytes were already live, not a fast switch)"
            return $true
        }
        if ($waited -ge $script:CfWait) { break }
        Start-Sleep -Seconds $script:CfPoll
    }
    No "$What - production did not serve this deployment within $($script:CfWait) s; judging what it does serve"
    $script:Measured += "${What}: production had not switched to this deployment after $($script:CfWait) s"
    return $false
}

# ------------------------------------- GitHub Pages' ten minutes (#669, 318.5)
# The twin of verify-deploy.sh's wait_for_github_pages, whose comment says why:
# deploy.py returns once the website's version file names the new version, but
# a page at its plain address may be a copy saved up to 10 minutes earlier. Not
# getting there says the website COULD NOT BE CHECKED, and nothing else is then
# asked of it.
# A page as the build made it: on GitHub Pages a link typed from the top is
# sent with the repository's folder in front (githubPages.links).
function Get-GitHubPageAsBuilt([string]$File, [string]$Folder) {
    if (-not (Test-Path -LiteralPath $File)) { return $null }
    return [IO.File]::ReadAllText($File).Replace("=`"$Folder", '="/').Replace("='$Folder", "='/")
}
function Wait-GitHubPages([string]$What, [string]$Url, [string]$Snapshot) {
    $base = $Url.TrimEnd('/')
    $folder = "/$(($base -split '/')[-1])/"
    $wantFront = Get-GitHubPageAsBuilt (Join-Path $Snapshot 'front.html') $folder
    $wantRunner = Get-GitHubPageAsBuilt (Join-Path $Snapshot 'runner.html') $folder
    $fetchedFront = Join-Path $Snapshot 'fetched-front.html'
    $fetchedRunner = Join-Path $Snapshot 'fetched-runner.html'
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        Remove-Item -LiteralPath $fetchedFront, $fetchedRunner -ErrorAction SilentlyContinue
        & $script:Curl -s -L --max-time 20 -o $fetchedFront "$base/" 2>$null
        & $script:Curl -s -L --max-time 20 -o $fetchedRunner "$base/Runner-Deploy-Check" 2>$null
        $waited = [int][Math]::Floor($clock.Elapsed.TotalSeconds)
        if ((Get-GitHubPageAsBuilt $fetchedFront $folder) -ceq $wantFront -and (Get-GitHubPageAsBuilt $fetchedRunner $folder) -ceq $wantRunner) {
            Ok "$What - shows this deploy's front page and page of runnable code (after $waited s)"
            $script:Measured += "${What}: its pages matched the upload after $waited s of waiting"
            return $true
        }
        if ($waited -ge $script:GhWait) { break }
        Start-Sleep -Seconds $script:GhPoll
    }
    No "$What - could not be checked: GitHub Pages did not show this deploy's front page and page of runnable code within $($script:GhWait) s. It can show an earlier version for up to 10 minutes"
    $script:Measured += "${What}: still not this deploy's pages after $($script:GhWait) s"
    return $false
}
# deploy.py's own "Live URL: https://<account>.github.io/<repository>/".
function GitHubUrl-FromLog([string]$Log) {
    $found = [regex]::Matches($Log, '(?m)Live URL: (https?://\S+/)\s*$') | Select-Object -Last 1
    if (-not $found) { return '' }
    return $found.Groups[1].Value
}
# The only repositories this script may delete (the owner's ruling 302.1): a
# first publish makes one of this name, through the same file Roll Over leaves
# for a section's next new website, and nothing under another name is deleted.
$script:GhTestName = 'plantoir-pages-test-'
function Write-FirstRepositoryName([string]$File) {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $File) | Out-Null
    [IO.File]::WriteAllText($File, "{`"name`": `"$($script:GhTestName)$($script:Surname.ToLowerInvariant())`", `"word`": `"`"}", (New-Object System.Text.UTF8Encoding($false)))
}
# Whose the saved GitHub token is, or ''. Never prints the token.
function Get-GitHubLogin {
    if (-not (Import-LauncherCredentials)) { return '' }
    $token = [CredApi]::ReadSecret('containerized-quartz-github')
    if (-not $token) { return '' }
    $said = Get-PlansAnswer -Url 'https://api.github.com/user' -Bearer $token
    $token = $null
    try { return [string]($said.Body | ConvertFrom-Json).login } catch { return '' }
}
# Why the GitHub Pages leg may not run, or '' when it may: the run must NAME
# the test account, and the saved token must be that account's, because a
# repository is made there and a first publish deletes it again.
function Get-GitHubNotReady([bool]$HasToken) {
    if (-not $HasToken) { return 'no GitHub token in Credential Manager' }
    if (-not $env:VERIFY_DEPLOY_GITHUB_ACCOUNT) { return "VERIFY_DEPLOY_GITHUB_ACCOUNT does not name the test account, and the saved token may be a teacher's own" }
    $login = Get-GitHubLogin
    if (-not $login) { return 'GitHub did not say whose the saved token is' }
    if ($login -ine $env:VERIFY_DEPLOY_GITHUB_ACCOUNT) { return "the saved GitHub token is not the test account's" }
    return ''
}

# The LAST response's status and headers (after any redirects when -Follow),
# names lower-cased. Defined here, not beside Check-Engine, because
# -SelfTest runs Get-CheckedResponse before the preflight.
function Get-Response([string]$Url, [switch]$Follow, [string]$SaveTo = "NUL") {
    $arguments = @('-s', '-D', '-', '-o', $SaveTo, '--max-time', '30')
    if ($Follow) { $arguments += '-L' }
    $raw = (& $script:Curl @arguments $Url 2>$null) -join "`n"
    $blocks = @(($raw -replace "`r", "") -split "`n`n" | Where-Object { $_ -match '^HTTP/' })
    $result = @{ Code = 0; Headers = @{} }
    if ($blocks.Count -eq 0) { return $result }
    $lines = $blocks[-1] -split "`n"
    if ($lines[0] -match '^HTTP/\S+\s+(\d{3})') { $result.Code = [int]$Matches[1] }
    foreach ($line in $lines | Select-Object -Skip 1) {
        if ($line -match '^([^:]+):\s*(.*)$') { $result.Headers[$Matches[1].ToLowerInvariant()] = $Matches[2] }
    }
    return $result
}

# ------------------------------- a brand-new site's files, asked again (#743)
# The mac's #740, ported. On a site this run has just CREATED, Netlify's
# edges are not yet of one mind. Measured on the mac at the v1.9.1 gate
# (2026-11-01, M4 Pro): two consecutive --first-publish runs went red on the
# NEW Netlify site only, a different file each time (a 404 for
# static/pyodide/pyodide.mjs, no COEP on the swift worker, then a 404 for the
# swift worker), while a watcher fetching both files every 5 s got 24 of 24
# HTTP 200 with the right type and COEP in the same minute. So on a
# -FirstPublish run, a per-file fetch-back in Check-Engine that does not
# get the answer its check wants (HTTP 200, plus COEP require-corp for the
# COEP checks) is asked again every $NsPoll s until a deadline $NsWait s
# after the first ask. Each retry is written down and counted in the Result
# block, and an answer that never comes is still the check's failure, judged
# on the last answer. The local preview is asked once on any run (it is no new
# site). Since #917 (the mac's #762) a PLAIN run asks again too: its sites are
# old but its files were uploaded a moment ago. The first retry waits
# $NsPlainFirst s, the rest are every $NsPoll s, and the Result block names
# what answered on retry; an answer that stays wrong is still the failure, so
# nothing is hidden. Rejected: a fixed sleep after making the site
# (a guessed duration for a race that differs file by file).
# documentation/07-deployment.md -> "A brand-new site's files, asked
# again (#740)". The environment overrides exist for -SelfTest, as the
# Cloudflare wait's do, and are the mac's names.
$script:NsPoll = 5
if ($env:VERIFY_DEPLOY_NS_POLL) { $script:NsPoll = [int]$env:VERIFY_DEPLOY_NS_POLL }
$script:NsWait = 60
if ($env:VERIFY_DEPLOY_NS_WAIT) { $script:NsWait = [int]$env:VERIFY_DEPLOY_NS_WAIT }
$script:NsPlainFirst = 10
if ($env:VERIFY_DEPLOY_NS_PLAIN_FIRST) { $script:NsPlainFirst = [int]$env:VERIFY_DEPLOY_NS_PLAIN_FIRST }
# A variable, not the parameter itself, so -SelfTest can judge both kinds of
# run in one process.
$script:NsFirstPublish = [bool]$FirstPublish
$script:RetryLog = @()
$script:NsSaid = @()
# One deadline for a whole Check-Engine or Check-PageLinks call as well (the
# mac's #869): once it has passed, a fetch that does not settle is asked once
# and judged, so a genuinely broken new site fails in about $NsCallWait s a
# call rather than $NsWait for every fetch.
$script:NsCallWait = 180
if ($env:VERIFY_DEPLOY_NS_CALL_WAIT) { $script:NsCallWait = [int]$env:VERIFY_DEPLOY_NS_CALL_WAIT }

# When the Check-Engine call now running began, or $null outside one.
$script:NsCallClock = $null

# The clock a deadline is read from, and the wait between two asks. Functions,
# so -SelfTest can put its own time in their place: its deadline cases then do
# not depend on how fast the machine is.
function Start-NsClock { return [Diagnostics.Stopwatch]::StartNew() }
function Wait-NsPoll { Start-Sleep -Seconds $script:NsPoll }
function Wait-NsPlainFirst { Start-Sleep -Seconds $script:NsPlainFirst }

# Says one fetch that was asked again, and writes it down for the Result block.
function Add-Retry([string]$Url, [int]$Tries, [int]$Waited, [bool]$Good) {
    $line = "  [again] $(if ($script:NsFirstPublish) { 'a brand-new site' } else { 'just uploaded (#762)' }): $Url needed $Tries $(if ($Tries -eq 1) { 'retry' } else { 'retries' }) over $Waited s ($(if ($Good) { 'then answered' } else { 'never answered as wanted' }))"
    $script:NsSaid += $line
    if (-not $script:Quiet) { Write-Host $line -ForegroundColor Yellow }
    $script:RetryLog += [pscustomobject]@{ Url = $Url; Tries = $Tries; Waited = $Waited; Good = $Good }
}

# The twin of verify-deploy.sh's past_saved_copies: the same address with a
# question never asked before (#597). Cloudflare saves a copy by its whole
# address, question included, so there this deploy itself must answer; Netlify
# may leave the question out of account, but drops its saved copies at every
# deploy. Cloudflare may answer a site's main address from a copy it saved up
# to a week before: on 2026-12-31 a deploy sent without a file passed there.
# No answer, a 429 or a 5xx to that asking says nothing about the file, so it
# is asked once more at once; twice fails as "could not be judged".
function Test-SaysNothing([int]$Code) { return $Code -eq 0 -or $Code -eq 429 -or $Code -ge 500 }
function Get-AddressPastSavedCopies([string]$Url) {
    $join = if ($Url.Contains('?')) { '&' } else { '?' }
    return "$Url${join}plantoir-check=$([guid]::NewGuid())"
}

# The twin of verify-deploy.sh's fetch_headers. Wants that do not follow a
# redirect: '200' wants HTTP 200; 'coep' wants that and COEP require-corp.
# Wants that follow redirects (#877, the mac's #869): 'page' wants the final
# answer HTTP 200; 'runner' wants that and the body ($SaveTo) carrying the
# runnable block; 'isolated' wants that and COOP same-origin with COEP
# require-corp.
# Returns what Get-Response returns, for the LAST answer, so every caller
# judges exactly as it did before. The deadline is fixed once, at the first
# ask, not a count of polls: how many retries fit depends on how long each
# answer takes, so nothing may pin that number (the self-test asserts a
# range - the mac's fixed "8 retries" failed 3 runs in 9).
function Get-CheckedResponse([string]$Want, [string]$Url, [string]$SaveTo = "NUL") {
    $clock = Start-NsClock
    $tries = 0
    $follow = $Want -in 'page', 'runner', 'isolated'
    while ($true) {
        $r = Get-Response $Url -Follow:$follow -SaveTo $SaveTo
        $good = $r.Code -eq 200
        if ($good -and $Want -in 'coep', 'isolated') { $good = ([string]$r.Headers['cross-origin-embedder-policy']) -match '^require-corp' }
        if ($good -and $Want -eq 'isolated') { $good = ([string]$r.Headers['cross-origin-opener-policy']) -match '^same-origin' }
        if ($good -and $Want -eq 'runner') { $good = (Test-Path -LiteralPath $SaveTo) -and [IO.File]::ReadAllText($SaveTo).Contains('class="plantoir-runner"') }
        # Whatever answers is asked for once more past any saved copy: a file
        # this deploy lacks fails, and its own answer is what is judged (#597).
        $savedOnly = $false
        if ($good -and -not $Url.StartsWith('http://localhost:', [StringComparison]::OrdinalIgnoreCase)) {
            $fresh = Get-Response (Get-AddressPastSavedCopies $Url) -Follow:$follow
            if (Test-SaysNothing $fresh.Code) { $fresh = Get-Response (Get-AddressPastSavedCopies $Url) -Follow:$follow }
            if ($fresh.Code -ne 200) { $good = $false; $savedOnly = $true; $r = $fresh }
        }
        $waited = [int][Math]::Floor($clock.Elapsed.TotalSeconds)
        if ($good) { break }
        if ($Url.StartsWith('http://localhost:', [StringComparison]::OrdinalIgnoreCase)) { break }  # the preview is no new site
        if ($clock.Elapsed.TotalSeconds -ge $script:NsWait) { break }
        if ($script:NsCallClock -and $script:NsCallClock.Elapsed.TotalSeconds -ge $script:NsCallWait) { break }
        $tries++
        if (-not $script:NsFirstPublish -and $tries -eq 1) { Wait-NsPlainFirst } else { Wait-NsPoll }
    }
    if ($savedOnly) {
        $line = "       $Url answers from a copy saved earlier; this deploy itself answers HTTP $($r.Code) for it (#597)"
        if (Test-SaysNothing $r.Code) { $line = "       $Url could not be judged, since the host gave no useful answer twice past any copy it saved (HTTP $($r.Code), #597)" }
        $script:NsSaid += $line
        if (-not $script:Quiet) { Write-Host $line -ForegroundColor Yellow }
    }
    elseif (-not $good -and (Test-SaysNothing $r.Code) -and -not $Url.StartsWith('http://localhost:', [StringComparison]::OrdinalIgnoreCase)) {
        $line = "       $Url could not be judged, since the host's last answer says nothing about it (HTTP $($r.Code))"
        $script:NsSaid += $line
        if (-not $script:Quiet) { Write-Host $line -ForegroundColor Yellow }
    }
    if ($tries -gt 0) { Add-Retry $Url $tries $waited $good }
    return $r
}

# One line per site for the Result block: how many of its files and pages a
# brand-new site needed asking again, and the most it took. On a plain run
# (#762) the line is written only when something was asked again. Nothing for
# the preview.
function Measure-NewSiteRetries([string]$What, [string]$Base, [string]$Of = "a brand-new site's files and pages (#740, #869)",
                                [string]$Counted = 'file(s)', [string]$One = 'one file', [string]$None = 'no file') {
    if ($Base.StartsWith('http://localhost:', [StringComparison]::OrdinalIgnoreCase)) { return }
    $mine = @($script:RetryLog | Where-Object { $_.Url.StartsWith($Base, [StringComparison]::Ordinal) })
    if (-not $script:NsFirstPublish) {
        if ($mine.Count -eq 0) { return }
        $Of = "answered on retry (#762), " + $Of.Replace("a brand-new site's ", '')
    }
    if ($mine.Count -eq 0) { $line = "$None needed asking again" }
    else {
        $total = ($mine | Measure-Object -Property Tries -Sum).Sum
        $most = ($mine | Measure-Object -Property Tries -Maximum).Maximum
        $longest = ($mine | Measure-Object -Property Waited -Maximum).Maximum
        $line = "$($mine.Count) $Counted needed asking again, $total retries in all, at most $most for $One, the longest $longest s"
    }
    $script:Measured += "${What}, ${Of}: $line"
}

# wrangler 4.108 and later sends a NEW static project to Cloudflare Workers
# instead of Pages when it believes an AI agent is driving it (CLAUDECODE,
# AI_AGENT, CODEX_THREAD_ID, GEMINI_CLI and others in its environment, or an
# agent among its ancestors) - a different product at a different address.
# On the mac docker exec hands wrangler six named variables only; HERE
# deploy.py runs natively and the environment reaches wrangler, so the only
# guards are deploy.py's --branch=main (an argument the delegation refuses)
# and the project being made through the API before wrangler runs. A leg
# that prints the delegation's notice is therefore a FAILURE (#719; the
# mac's check_no_delegation, #699).
function Check-NoDelegation([string]$What, [string]$Log) {
    if ([string]$Log -match 'now part of Cloudflare Workers') { No "$What - wrangler delegated the upload to Cloudflare Workers instead of Pages" }
    else { Ok "$What - uploaded to Cloudflare Pages itself, with no delegation to Workers" }
}

# ------------------------------- what a published site is checked for
# Check-Engine and Check-PageLinks are defined here, ahead of the self-test,
# so -SelfTest runs the real checks against a stub site (#877, the mac's #869).

# ------------------------------------------- page addresses on Netlify (#628, #657)
# verify-deploy.sh's check_page_links, run here as the SAME program: it is
# read out of verify-deploy.sh at run time (the heredoc inside
# check_page_links) rather than copied, so the two platforms judge links by
# one text and cannot drift. Ported to PowerShell it would resolve links with
# .NET's Uri, whose escaping differs from urllib's exactly where this check
# looks (`%2C`). It is run by the runtime's own Python, which the preflight
# has already required. What it asks of each host is in verify-deploy.sh's
# comment above check_page_links and in contracts/shared-rules.json ->
# netlifyPageAddresses.
#
# Output goes through a FILE: Windows PowerShell 5.1 reads a child's stdout
# through $OutputEncoding, which is ASCII, and the program prints link text.
$script:PageLinksProgram = $null
function Get-PageLinksProgram {
    if ($script:PageLinksProgram) { return $script:PageLinksProgram }
    $sh = Get-Content -LiteralPath (Join-Path $PSScriptRoot "verify-deploy.sh") -Raw -Encoding UTF8
    # Anchored to the function: from its opening line, through lines that
    # are not its closing `}` at column 0, to its OWN heredoc - so a reshaped
    # function cannot make this pick up the next <<'PY' in the file.
    $found = [regex]::Match(($sh -replace "`r", ""), "(?m)^check_page_links\(\) \{[^\n]*\n(?:(?!\}\n)[^\n]*\n)*?[^\n]*<<'PY'\n((?:(?!PY\n)[^\n]*\n)*?)PY\n")
    if (-not $found.Success) { return $null }
    $path = Join-Path $work "check_page_links.py"
    [IO.File]::WriteAllText($path, $found.Groups[1].Value + "`n", (New-Object System.Text.UTF8Encoding($false)))
    $script:PageLinksProgram = $path
    return $path
}
function Check-PageLinks([string]$What, [string]$Base, [string]$Kind) {
    $program = Get-PageLinksProgram
    if (-not $program) { No "$What's page links could not be checked: check_page_links's program was not found in verify-deploy.sh"; return }
    $out = Join-Path $work ("page-links-" + [Guid]::NewGuid().ToString('N').Substring(0,6) + ".txt")
    $err = "$out.err"
    # Asked again by the program's own rule ('plain' waits longer before its
    # first retry, #762) and with its own retry log, counted in the Result block like Check-Engine's (#877).
    $log = "$out.retries.tsv"
    $script:RetryLog = @()
    $again = if ($script:NsFirstPublish) { 'true' } else { 'plain' }
    $env:PYTHONUTF8 = '1'; $env:PYTHONIOENCODING = 'utf-8'
    try {
        $p = Start-Process -FilePath $script:RuntimePython -ArgumentList @('-X', 'utf8', '-I', ('"' + $program + '"'), ('"' + $Base + '"'), $Kind,
                                                                                        $again, $script:NsPoll, $script:NsWait, ('"' + $log + '"'), $script:NsCallWait, $script:NsPlainFirst) `
                           -NoNewWindow -Wait -PassThru -RedirectStandardOutput $out -RedirectStandardError $err
    } finally { Remove-Item Env:PYTHONUTF8, Env:PYTHONIOENCODING -ErrorAction SilentlyContinue }
    if (Test-Path -LiteralPath $log) {
        foreach ($row in @(Get-Content -LiteralPath $log -Encoding UTF8)) {
            $url, $tries, $waited, $good = $row -split "`t"
            if (-not $good) { continue }
            Add-Retry $url ([int]$tries) ([int]$waited) ($good -eq 'true')
        }
    }
    Measure-NewSiteRetries $What $Base "a brand-new site's page links (#869)" 'page(s) or link(s)' 'one page or link' 'no page or link'
    $said = if (Test-Path -LiteralPath $out) { @(Get-Content -LiteralPath $out -Encoding UTF8) } else { @() }
    $summary = ($said | Where-Object { $_ -like 'SUMMARY *' } | Select-Object -First 1)
    if ($p.ExitCode -ne 0 -or -not $summary) {
        $why = if (Test-Path -LiteralPath $err) { (Get-Content -LiteralPath $err -Raw -Encoding UTF8) } else { "" }
        No "$What's page links could not be checked (exit $($p.ExitCode)) $why"
        return
    }
    $problems = @($said | Where-Object { $_ -like 'PROBLEM *' })
    if ($problems.Count -gt 0) {
        No "$What's page links: $($summary.Substring(8))"
        foreach ($problem in $problems) { if (-not $script:Quiet) { Write-Host "         $($problem.Substring(8))" -ForegroundColor Red } }
    } else { Ok "$What's page links: $($summary.Substring(8))" }
}

# ------------------------------------------- runnable code and KaTeX (#455)
# The Windows counterpart of verify-deploy.sh's check_engine and
# check_engine_folder (#568): every host must send the engine's files with
# types a browser will run - .wasm as application/wasm
# (WebAssembly.instantiateStreaming refuses anything else), .mjs and the
# workers as JavaScript - and any CSP it sends must let wasm compile
# ('unsafe-eval' or 'wasm-unsafe-eval'); KaTeX's stylesheet and a face come
# back from the site itself, and no CSP names the CDN. The page of runnable
# code is isolated (COOP + COEP), the engine folders carry COEP, and the
# front page carries neither (contracts/shared-rules.json ->
# codeRunnerBlocks.loading, .isolation). curl.exe by full path, as the mac
# uses curl: Invoke-WebRequest under 5.1 follows redirects without saying
# which headers were the last response's.
# ($script:Curl and $script:Measured are set near the top, for -SelfTest.)
$script:ContractsDir = Join-Path $PSScriptRoot "contracts"

# Get-Response, and Get-CheckedResponse, which asks a brand-new site again
# (#743), are defined near the top, because -SelfTest runs them before the
# preflight.

# GitHub Pages obeys no _headers, so there the page of runnable code is not
# isolated and keeps the input box (ruled 2026-11-13).
function Check-Engine([string]$What, [string]$Base, [string]$Kind = '') {
    # Each call keeps its own retry log, so a pairing leg that checks a site an
    # earlier leg already checked counts only its own retries (the mac's #740
    # review).
    $script:RetryLog = @()
    $script:NsCallClock = Start-NsClock
    foreach ($name in @('pyodide.asm.wasm', 'pyodide.asm.mjs', 'pyodide.mjs', 'plantoir-worker.js', 'python_stdlib.zip', 'pyodide-lock.json')) {
        $r = Get-CheckedResponse '200' "${Base}static/pyodide/$name"
        $type = ([string]$r.Headers['content-type']).ToLowerInvariant()
        $want = if ($name -like '*.wasm') { 'application/wasm' } elseif ($name -like '*.mjs' -or $name -like '*.js') { 'javascript' } else { '' }
        if ($r.Code -ne 200) { No "$What answered HTTP $($r.Code) for static/pyodide/$name" }
        elseif ($want -and -not $type.Contains($want)) { No "$What sends static/pyodide/$name as '$type', which a browser will not run as $want" }
        else { Ok "$What sends static/pyodide/$name (HTTP 200, $type)" }
    }
    $csp = [string](Get-CheckedResponse '200' "${Base}static/pyodide/plantoir-worker.js").Headers['content-security-policy']
    if (-not $csp -or $csp -match "'(unsafe-eval|wasm-unsafe-eval)'") { Ok "$What's worker may compile WebAssembly ($(if ($csp) { 'CSP allows it' } else { 'no CSP' }))" }
    else { No "$What's worker CSP allows no wasm: $csp" }

    # Hosts answer the .html address with a redirect to the pretty one
    # (Netlify 301, Cloudflare 308), so the page is fetched following it. A
    # brand-new site's page is asked again like its files (#877).
    $pageFile = Join-Path $work "runner-page.html"
    $r = Get-CheckedResponse 'runner' "${Base}Runner-Deploy-Check" -SaveTo $pageFile
    $html = if (Test-Path $pageFile) { Get-Content -LiteralPath $pageFile -Raw -Encoding UTF8 } else { "" }
    if ($r.Code -eq 200 -and $html -match 'class="plantoir-runner"') { Ok "$What's page of runnable code carries its runnable block" }
    else { No "$What's page of runnable code answered HTTP $($r.Code) or carries no runnable block" }

    # Runnable Swift (#493, #570): the thread and its WASI shim, and the
    # page's compiled program, checked as verify-deploy.sh checks them.
    foreach ($name in @('plantoir-swift-worker.js', 'plantoir-wasi.mjs')) {
        $r = Get-CheckedResponse '200' "${Base}static/swift/$name"
        $type = ([string]$r.Headers['content-type']).ToLowerInvariant()
        if ($r.Code -eq 200 -and $type.Contains('javascript')) { Ok "$What sends static/swift/$name (HTTP 200, $type)" }
        else { No "$What answered HTTP $($r.Code), '$type' for static/swift/$name (a module worker needs JavaScript)" }
    }
    $program = [regex]::Match($html, 'data-runner-wasm="(static/swift-wasm/[0-9a-f]{64}\.wasm)"')
    if (-not $program.Success) { No "$What's page of runnable code carries no Swift program" }
    else {
        $programFile = Join-Path $work "program.wasm"
        $r = Get-CheckedResponse '200' "${Base}$($program.Groups[1].Value)" -SaveTo $programFile
        $head = if (Test-Path -LiteralPath $programFile) { [IO.File]::ReadAllBytes($programFile) | Select-Object -First 4 } else { @() }
        if ($r.Code -eq 200 -and (($head | ForEach-Object { $_.ToString('x2') }) -join '') -eq '0061736d') {
            Ok "$What sends the page's Swift program (HTTP 200, $([string]$r.Headers['content-type']), $((Get-Item -LiteralPath $programFile).Length) bytes)"
        } else { No "$What answered HTTP $($r.Code) for $($program.Groups[1].Value), or not a WebAssembly program" }
    }

    # Live input (#583), following the host's redirect (Netlify answers an
    # address with capitals with a 301 to its lower-case form).
    if ($Kind -ceq 'github') {
        $r = Get-CheckedResponse 'page' "${Base}Runner-Deploy-Check"
        if ($r.Code -ne 200) { No "$What's page of runnable code answered HTTP $($r.Code), so whether it is isolated could not be judged" }
        elseif ($r.Headers.ContainsKey('cross-origin-opener-policy') -or $r.Headers.ContainsKey('cross-origin-embedder-policy')) { No "$What sends COOP or COEP on the page of runnable code, which GitHub Pages never did, so this check's premise has moved" }
        else { Ok "$What sends no COOP or COEP on the page of runnable code, so it keeps the input box" }
    } else {
    $r = Get-CheckedResponse 'isolated' "${Base}Runner-Deploy-Check"
    if ($r.Headers['cross-origin-opener-policy'] -match '^same-origin' -and $r.Headers['cross-origin-embedder-policy'] -match '^require-corp') {
        Ok "$What isolates the page of runnable code (COOP same-origin, COEP require-corp), so it asks for input as it runs"
    } else { No "$What does not send COOP and COEP on the page of runnable code, so it keeps the input box" }
    foreach ($name in @('pyodide/pyodide.mjs', 'pyodide/plantoir-worker.js', 'swift/plantoir-wasi.mjs', 'swift/plantoir-swift-worker.js')) {
        $r = Get-CheckedResponse 'coep' "${Base}static/$name"
        if ($r.Headers['cross-origin-embedder-policy'] -match '^require-corp') { Ok "$What sends COEP on static/$name" }
        else { No "$What sends no COEP on static/$name, which an isolated page's worker needs" }
    }
    }
    # The two checks for an ABSENT header pass only on a real answer: a page
    # that never came is a failure, not a pass, on every run.
    $r = Get-CheckedResponse 'page' $Base
    if ($r.Code -ne 200) { No "$What's front page answered HTTP $($r.Code), so whether it sends COEP could not be judged" }
    elseif ($r.Headers.ContainsKey('cross-origin-embedder-policy')) { No "$What sends COEP on the front page, which has no runnable code - its frames would break" }
    else { Ok "$What sends no COEP on the front page, which has no runnable code" }

    $r = Get-CheckedResponse '200' "${Base}static/katex/katex.min.css"
    if ($r.Code -eq 200 -and ([string]$r.Headers['content-type']) -match '^text/css') { Ok "$What serves KaTeX's stylesheet itself (text/css)" }
    else { No "$What does not serve static/katex/katex.min.css as text/css" }
    $r = Get-CheckedResponse '200' "${Base}static/katex/fonts/KaTeX_Main-Regular.woff2"
    if ($r.Code -eq 200) { Ok "$What serves KaTeX's faces itself" } else { No "$What answered HTTP $($r.Code) for a KaTeX face" }
    $r = Get-CheckedResponse 'page' "${Base}Runner-Deploy-Check"
    if ($r.Code -ne 200) { No "$What's page of runnable code answered HTTP $($r.Code), so whether its CSP names a CDN could not be judged" }
    elseif ($r.Headers['content-security-policy'] -match 'jsdelivr') { No "$What's CSP still names cdn.jsdelivr.net" }
    else { Ok "$What's CSP names no CDN for the maths" }
    $script:NsCallClock = $null
    Measure-NewSiteRetries $What $Base
}

# ------------------------------- a preview's live-reload client (#291, #917)
# The product's own rule, contracts/app-rules.json -> buildFreshness.
# previewBuild.signature, read and never retyped: the client's script tag, then
# its first statement, with only the contract's `between` bytes in between, in
# a page read whole. Never the bare text ws://localhost, which GeoGebra's
# engine carries and any page may mention. The working folder's copy of the
# contract first, the one its launchers were given, then this checkout's.
function Read-AppRules {
    $file = Join-Path $WorkingFolder '.toolchain\contracts\app-rules.json'
    if (-not (Test-Path -LiteralPath $file)) { $file = Join-Path $PSScriptRoot 'contracts\app-rules.json' }
    try { return ([IO.File]::ReadAllText($file) | ConvertFrom-Json -ErrorAction Stop) } catch { return $null }
}
function Get-LiveReloadRule {
    $rules = Read-AppRules
    if (-not $rules) { return '' }
    $signature = $rules.buildFreshness.previewBuild.signature
    if (-not $signature.scriptTag -or -not $signature.client -or @($signature.between).Count -eq 0) { return '' }
    $between = ''
    foreach ($character in $signature.between) { $between += '\u' + ([int][char]$character).ToString('x4') }
    return [regex]::Escape($signature.scriptTag) + "[$between]*" + [regex]::Escape($signature.client)
}
# 'yes', 'no', or 'unknown' when the rule could not be read.
function Test-LiveReloadText([string]$Text) {
    $rule = Get-LiveReloadRule
    if (-not $rule) { return 'unknown' }
    if ([regex]::IsMatch($Text, $rule)) { return 'yes' }
    return 'no'
}
# Every page of a folder: .html and .htm, whatever the case of the name.
function Test-LiveReloadFolder([string]$Folder) {
    $rule = Get-LiveReloadRule
    if (-not $rule) { return 'unknown' }
    $bytes = [Text.Encoding]::GetEncoding(28591)
    foreach ($file in @(Get-ChildItem -LiteralPath $Folder -Recurse -File -Force -ErrorAction SilentlyContinue)) {
        if ($file.Extension -notin '.html', '.htm') { continue }
        if ([regex]::IsMatch([IO.File]::ReadAllText($file.FullName, $bytes), $rule)) { return 'yes' }
    }
    return 'no'
}
function Judge-LiveReload([string]$What, [string]$Found, [string]$Means) {
    if ($Found -ceq 'yes') { No "$What $Means" }
    elseif ($Found -ceq 'no') { Ok "$What carries no live-reload client" }
    else { No "${What}: the rule for a preview's page could not be read from contracts/app-rules.json -> buildFreshness.previewBuild.signature, so whether it carries the live-reload client is not known" }
}

function Check-Folder {
    param([string]$What, [string]$Path)
    if (-not (Test-Path (Join-Path $Path "index.html"))) { No "$What - no front page was written"; return }
    $pages = @(Get-ChildItem -LiteralPath $Path -Recurse -File -Filter *.html -ErrorAction SilentlyContinue)
    if ($pages.Count -eq 0) { No "$What - nothing was published"; return }
    Ok "$What - $($pages.Count) pages written, front page present"
    Judge-LiveReload $What (Test-LiveReloadFolder $Path) "CONTAINS THE LIVE-RELOAD CLIENT - a preview build was published"
}

# ------------------------------ the launcher's questions, by question (#917)
# The twin of verify-deploy.sh's launcher_answers: each rule is one whole
# question of contracts/app-rules.json -> credentialPrompts, its prompt() default
# in brackets allowed, anchored at both ends. The surname questions are given
# the surname, the site-name questions Enter (the suggested name), and no other
# question is answered. Fewer than five rules means the contract could not be
# read, and Run-Launcher then runs nothing.
function Get-PromptRules([string]$Surname) {
    $replies = @{ teacherSurname = $Surname; siteName = '{ENTER}'; siteNameConflict = '{ENTER}'; repositoryNameConflict = '{ENTER}' }
    $rules = Read-AppRules
    if (-not $rules) { return }
    foreach ($case in $rules.credentialPrompts.cases) {
        if (-not $case.expectRequest -or -not $replies.ContainsKey($case.expectRequest)) { continue }
        $question = ([string]$case.prompt).TrimEnd()
        if (-not $question.EndsWith(':')) { continue }
        @{ Pattern = '^' + [regex]::Escape($question.Substring(0, $question.Length - 1)) + '( \[[^\]\r\n]*\])?:$'; Reply = $replies[$case.expectRequest] }
    }
}
# What PtyDriver would type at a line, by its own rule (the first pattern that
# matches the trimmed line, case set aside); '' for nothing. For -SelfTest.
function Get-PromptReply([object[]]$Rules, [string]$Line) {
    foreach ($rule in $Rules) {
        if ([regex]::IsMatch($Line.Trim(), $rule.Pattern, [Text.RegularExpressions.RegexOptions]::IgnoreCase)) { return $rule.Reply }
    }
    return ''
}

# ------------------------- the sharing card names this site (#799, #892, #917)
# verify-deploy.sh's leg_custom_domain and judge_og_image. The live front
# page's og:image must be an absolute address on the site's own host, or on the
# leg's custom domain when course_config.json records one for that destination
# (contracts/file-formats.json -> custom_domains; the older bare string is the
# primary destination's only), and then the service's own host FAILS. Host names
# compare without case.
function Get-LegCustomDomain([string]$ConfigFile, [int]$SectionNumber, [string]$Type) {
    try { $saved = [IO.File]::ReadAllText($ConfigFile) | ConvertFrom-Json -ErrorAction Stop } catch { return '' }
    $entry = $saved.custom_domains.sections."section$SectionNumber"
    $primary = if ($saved.deploy_target) { [string]$saved.deploy_target } else { 'netlify' }
    $value = $null
    if ($entry -is [string]) { if ($primary -ceq $Type) { $value = $entry } }
    elseif ($entry) { $value = $entry.$Type }
    if ($value -isnot [string]) { return '' }
    return (($value.Trim() -replace '^https?://', '').TrimEnd('/') -split '/')[0]
}
function Judge-OgImage([string]$What, [string]$Url, [string]$PageFile, [string]$Type, [string]$ConfigFile, [int]$SectionNumber) {
    $own = (($Url -replace '^[a-z]+://', '') -split '/')[0]
    $custom = if ($Type) { Get-LegCustomDomain $ConfigFile $SectionNumber $Type } else { '' }
    $html = if (Test-Path -LiteralPath $PageFile) { [IO.File]::ReadAllText($PageFile) } else { '' }
    $tag = [regex]::Match($html, '<meta[^>]*property="og:image"[^>]*>').Value
    $image = [regex]::Match($tag, 'content="([^"]*)"').Groups[1].Value
    if (-not $image) { No "$What's front page carries no og:image, so a shared link shows no picture"; return }
    if ($image -notmatch '^https?://') { No "$What's og:image is not an absolute address ($image), so a sharing card cannot find it"; return }
    $found = (($image -replace '^https?://', '') -split '/')[0]
    if ($custom) {
        if ($found -ieq $custom) { Ok "$What's og:image is on the custom domain course_config.json records for this destination ($found)" }
        elseif ($found -ieq $own) { No "$What's og:image names the service's own host ($found), not the custom domain course_config.json records for this destination ($custom)" }
        else { No "$What's og:image is on another host ($found), not the custom domain course_config.json records for this destination ($custom)" }
    }
    # Every website of one GitHub account shares its host.
    elseif ($found -ieq $own -and $Type -ceq 'github_pages' -and -not $image.StartsWith("$($Url.TrimEnd('/'))/", [StringComparison]::Ordinal)) { No "$What's og:image is not this website's own ($image, not under $Url)" }
    elseif ($found -ieq $own) { Ok "$What's og:image is on its own host ($found)" }
    elseif ($found -like '*.netlify.app' -and $own -like '*.pages.dev') { No "$What's og:image names the Netlify site ($found), not its own ($own): #892's shape, fixed by #799: a Cloudflare course that also has a Netlify record builds for its own address" }
    else { No "$What's og:image is on another host ($found), not its own ($own)" }
}
function Check-SharingCard([string]$What, [string]$Url, [string]$Type, [string]$ConfigFile = $config) {
    $page = Join-Path $work ("front-" + [Guid]::NewGuid().ToString('N').Substring(0, 6) + ".html")
    $r = Get-CheckedResponse 'page' "$($Url.TrimEnd('/'))/" -SaveTo $page
    if ($r.Code -ne 200) { No "$What's front page answered HTTP $($r.Code), so its og:image could not be judged"; return }
    Judge-OgImage $What $Url $page $Type $ConfigFile $Section
}

# ------------------------------------- the rendered check, per host (#597, #917)
# verify-deploy.sh's rendered section, host by host and in its words. One entry
# per host a release must see rendered: the section runs over THIS list, not
# over what the legs produced, so a host that gave nothing fails by name.
$script:RenderHosts = @('netlify', 'cloudflare', 'github')
$script:RenderTargets = @{}    # host -> Base (ending in /) and LegFails (failures in its leg)
$script:RenderWhy = @{}        # host -> why it has no address
$script:RenderResults = @()
$script:RenderExpected = @()   # thirdPartyHostsToday, empty since #566
$script:RenderByDesign = @()   # refusedByDesign, counted apart
$script:RenderAllowed = @()    # allowedByRuling: what the owner let the check leave out
$script:SecondDeployResults = @()
$script:RenderedChecker = @()  # set in the preflight; the self-test puts a stub there
$script:RenderedNode = ''
$script:RenderedEdge = ''
$script:RenderedTimeout = 1800 # the mac's takes about 72 s a host
$script:RenderedRowsFile = Join-Path $PSScriptRoot 'browser-checks\rendered_rows.json'

function Get-RenderLabel([string]$Name) {
    $labels = @{ netlify = 'Netlify'; cloudflare = 'Cloudflare Pages'; github = 'GitHub Pages' }
    if ($labels[$Name]) { return $labels[$Name] }
    return $Name
}
function Add-RenderTarget([string]$Name, [string]$Address, [int]$FailsBefore, [string]$Why = 'its publish printed no address') {
    if (-not $Address) { $script:RenderWhy[$Name] = $Why; return }
    $script:RenderTargets[$Name] = @{ Base = "$($Address.TrimEnd('/'))/"; LegFails = $script:Fail - $FailsBefore }
}
# Edge, or the Chromium PLANTOIR_CHROME names; '' when there is none.
function Find-Edge {
    $places = @($env:PLANTOIR_CHROME)
    foreach ($root in ${env:ProgramFiles(x86)}, $env:ProgramFiles, $env:LOCALAPPDATA) {
        if ($root) { $places += Join-Path $root 'Microsoft\Edge\Application\msedge.exe' }
    }
    foreach ($place in $places) { if ($place -and (Test-Path -LiteralPath $place)) { return $place } }
    return ''
}
# One program, its output in a file (a child's stdout read through Windows
# PowerShell 5.1 loses what is not ASCII), stopped with everything it started
# if it outlives $Seconds. The exit code; 124 for a timeout, 127 for a program
# that could not be started.
function Invoke-ToFile([string]$Program, [string[]]$Arguments, [string]$Log, [int]$Seconds) {
    $quoted = @($Arguments | ForEach-Object { '"' + $_ + '"' }) -join ' '
    try {
        $process = Start-Process -FilePath $Program -ArgumentList $quoted -NoNewWindow -PassThru -RedirectStandardOutput $Log -RedirectStandardError "$Log.err" -ErrorAction Stop
    } catch { [IO.File]::WriteAllText($Log, "could not be started: $($_.Exception.Message)`n"); return 127 }
    [void]$process.Handle   # without it, ExitCode is empty in Windows PowerShell 5.1
    if (-not $process.WaitForExit($Seconds * 1000)) {
        & taskkill.exe /PID $process.Id /T /F 2>&1 | Out-Null
        return 124
    }
    return $process.ExitCode
}
function Get-LogLines([string]$Log, [string]$Pattern) {
    foreach ($file in $Log, "$Log.err") {
        if (Test-Path -LiteralPath $file) { Get-Content -LiteralPath $file -Encoding UTF8 | Where-Object { $_ -cmatch $Pattern } }
    }
}
# The checker once. Edge is required of it and WebKit is not (ruled on #893,
# 2026-11-14): a run whose only skip is a WebKit that is not on this PC passes,
# with WebKitMissing saying why. Any other skip stays exit 3, and a run that
# does not say it ran in Edge is never a pass.
function Invoke-RenderedCheck([string[]]$Arguments, [string]$Log) {
    $names = 'PLANTOIR_REQUIRE_ENGINES', 'PLANTOIR_BROWSERS_CACHE', 'PLANTOIR_PYTHON'
    $before = @{}
    foreach ($name in $names) { $before[$name] = [Environment]::GetEnvironmentVariable($name) }
    try {
        $env:PLANTOIR_REQUIRE_ENGINES = 'chromium'
        if (-not $env:PLANTOIR_BROWSERS_CACHE) { $env:PLANTOIR_BROWSERS_CACHE = Join-Path $env:LOCALAPPDATA 'Plantoir-dev\browsers' }
        $env:PLANTOIR_PYTHON = $script:RuntimePython
        $rest = @($script:RenderedChecker | Select-Object -Skip 1) + $Arguments + @('--chrome', $script:RenderedEdge)
        $status = Invoke-ToFile $script:RenderedChecker[0] $rest $Log $script:RenderedTimeout
    } finally {
        foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $before[$name]) }
    }
    $missing = ''
    $skips = @(Get-LogLines $Log '^SKIPPED: ')
    $noWebKit = @($skips | Where-Object { $_ -cmatch '^SKIPPED: engine \[webkit\]: ' })
    if ($status -eq 3 -and $noWebKit.Count -gt 0 -and $noWebKit.Count -eq $skips.Count) {
        $status = 0
        $missing = $noWebKit[0] -replace '^SKIPPED: engine \[webkit\]: ', ''
    }
    $ran = @((@(Get-LogLines $Log '^ENGINES: ') | Select-Object -Last 1) -replace '^ENGINES: ', '' -split ',' | Where-Object { $_ })
    if ($status -eq 0 -and $ran -cnotcontains 'chromium') { $status = 2 }
    return @{ Status = $status; WebKitMissing = $missing; Engines = $ran.Count; Ran = $ran; Log = $Log
              Done = [string](@(Get-LogLines $Log '^DONE: ') | Select-Object -Last 1) -replace '^DONE: ', '' }
}
# What the owner let the check leave out (rendered_rows.json -> allowedByRuling,
# ruling 288): every ALLOWED line in a log, held against that list. Returns
# what is wrong, or ''. The skips must be exactly the list's own for the
# browsers that ran, no more and no fewer, and each sabotage left to another
# browser must have been SEEN there: one left to nobody proves nothing.
# $Kind is 'rows' or 'sabotages'.
function Get-AllowedProblem([string]$Log, [string]$Kind, [string[]]$Ran) {
    $list = ([IO.File]::ReadAllText($script:RenderedRowsFile) | ConvertFrom-Json).allowedByRuling
    $before = if ($Kind -ceq 'sabotages') { 'sabotage ' } else { '' }
    $wanted = @(); $unseen = @()
    foreach ($entry in $list.skips) {
        if ($entry.platform -cne 'win32' -or $Ran -cnotcontains $entry.engine -or $Ran -cnotcontains $entry.leftTo) { continue }
        foreach ($name in $entry.$Kind) {
            $wanted += "$before$name [$($entry.engine)]: skipped, allowed by ruling $($entry.ruling)"
            if ($Kind -ceq 'sabotages' -and @(Get-LogLines $Log ('^OK: ' + [regex]::Escape("sabotage $name [$($entry.leftTo)]: "))).Count -ne 1) { $unseen += "$name [$($entry.leftTo)]" }
        }
    }
    $skipped = @(); $other = @()
    foreach ($line in @(Get-LogLines $Log '^ALLOWED: ')) {
        if ($line -cmatch '^ALLOWED: ([^\[]+\[\w+\]: skipped, allowed by ruling [\d.]+): ') { $skipped += $Matches[1]; continue }
        $known = $false
        foreach ($entry in $list.consoleLines) {
            if ($line -cmatch "^ALLOWED: (sabotage [^\[]+, )?clean page \[$($entry.engine)\]: " -and $line.Contains("`"$($entry.line)`"") -and $line.EndsWith("allowed by ruling $($entry.ruling)")) { $known = $true }
        }
        if (-not $known) { $other += $line }
    }
    $extra = @($skipped | Where-Object { $wanted -cnotcontains $_ }) + $other
    $absent = @($wanted | Where-Object { $skipped -cnotcontains $_ })
    if ($extra.Count -gt 0) { return "left out what no ruling allows: $($extra -join '; ')" }
    if ($absent.Count -gt 0) { return "did not say it left out what rendered_rows.json -> allowedByRuling lists: $($absent -join '; ')" }
    if ($skipped.Count -ne $wanted.Count) { return "left out $($skipped.Count) thing(s) by ruling, where rendered_rows.json -> allowedByRuling lists $($wanted.Count)" }
    if ($unseen.Count -gt 0) { return "left a sabotage to a browser that did not see it: $($unseen -join '; ')" }
    return ''
}
# Each of them by name, on every run: a skip as a skip, a set-aside line said.
function Write-Allowed([string]$What, [string]$Log) {
    foreach ($line in @(Get-LogLines $Log '^ALLOWED: ')) {
        $said = "${What}: $($line.Substring(9))"
        $script:RenderAllowed += $said
        if ($line -cmatch ': skipped, allowed by ruling ') { Skipped $said }
        elseif (-not $script:Quiet) { Write-Host "  [allowed] $said" -ForegroundColor Yellow }
    }
}
# The rows a log says failed or were skipped, each once.
function Get-RowsNotPassed([string]$Log) {
    Get-LogLines $Log '^(FAIL|SKIPPED): ' | ForEach-Object { if ($_ -cmatch '^(?:FAIL|SKIPPED): ([^:]*):') { $Matches[1] } } | Sort-Object -Unique
}
function Write-LogLines([string]$Log, [string]$Pattern, [string]$Prefix = '') {
    if ($script:Quiet) { return }
    foreach ($line in @(Get-LogLines $Log $Pattern)) { Write-Host "         $Prefix$($line.Substring(0, [Math]::Min(600, $line.Length)))" -ForegroundColor Red }
}
function Test-RenderedNode {
    if (-not $script:RenderedNode) { return $false }
    try { $said = [string](& $script:RenderedNode --version 2>$null) } catch { return $false }
    return ($said -match '^v(\d+)\.' -and [int]$Matches[1] -ge 22)
}

function Check-RenderedHost([string]$Name, [string]$Label, [string]$Base, [int]$LegFails) {
    $rows = [IO.File]::ReadAllText($script:RenderedRowsFile) | ConvertFrom-Json
    # Before the browsers: every fixture page answers, asked again the bounded
    # way the files are, and the host serves THIS run's deployment.
    $script:RetryLog = @()
    $script:NsCallClock = Start-NsClock
    $count = 0; $missing = 0
    foreach ($page in $rows.pages.PSObject.Properties) {
        $count++
        $r = Get-CheckedResponse 'page' "$Base$($page.Value)"
        if ($r.Code -ne 200) {
            $missing++
            if (-not $script:Quiet) { Write-Host "         $Base$($page.Value) answered HTTP $($r.Code)" -ForegroundColor Red }
        }
    }
    $markFile = Join-Path $work "rendered-$Name-mark.html"
    Remove-Item -LiteralPath $markFile -ErrorAction SilentlyContinue
    [void](Get-CheckedResponse 'page' "${Base}Runner-Deploy-Check" -SaveTo $markFile)
    $thisDeploy = (Test-Path -LiteralPath $markFile) -and [IO.File]::ReadAllText($markFile).Contains($script:RunMark)
    $script:NsCallClock = $null
    Measure-NewSiteRetries $Label $Base "the rendered check's pages" 'page(s)' 'one page' 'no page'
    if ($thisDeploy) { Ok "$Label serves this run's deployment (its page of runnable code carries this run's mark)" }
    else { No "$Label does not serve this run's deployment: its page of runnable code lacks this run's mark, so the browsers would judge an earlier one" }
    if ($missing -eq 0 -and $count -gt 0) { Ok "$Label serves the rendered check's $count pages (HTTP 200)" }
    else { No "${Label}: $missing of the rendered check's $count pages did not answer 200" }
    if (-not (Test-RenderedNode)) {
        No "${Label}: the rendered check needs Node 22 or later, and the runtime's is not"
        $script:RenderResults += "${Label}: FAILED - the rendered check could not run (no Node 22)"
        return
    }

    # One counted re-run (#762's rule): a check that did not pass is run once
    # more, whole, and judged on that run; the rows that cleared are named.
    $log = Join-Path $work "rendered-$Name.log"
    $run = Invoke-RenderedCheck @('--base', $Base, '--host', $Name, '--json', "$log.json") $log
    $retried = ''
    if ($run.Status -ne 0) {
        if (-not $script:Quiet) { Write-Host "  [again] ${Label}: the rendered check did not pass at first (exit $($run.Status)), so it is run once more and judged on that run:" -ForegroundColor Yellow }
        Write-LogLines $log '^(FAIL|SKIPPED): ' 'first: '
        $first = @(Get-RowsNotPassed $log)
        $log = Join-Path $work "rendered-$Name-again.log"
        $run = Invoke-RenderedCheck @('--base', $Base, '--host', $Name, '--json', "$log.json") $log
        $second = @(Get-RowsNotPassed $log)
        $retried = @($first | Where-Object { $second -cnotcontains $_ }) -join '; '
        if ($retried) { $script:Measured += "$Label, the rendered check (#597): answered on retry (#762), the whole check run twice: $retried" }
    }
    $status = $run.Status
    $summary = if ($run.Done) { $run.Done } else { 'no summary' }

    # The expected failures (one a listed host in each engine) are compared
    # with the pinned number, and what the policy refuses by design (Netlify's
    # badge) is counted apart: at most one line an engine for each entry of
    # refusedByDesign that names this host.
    $byDesign = @(Get-LogLines $log '^EXPECTED: clean page ')
    $expected = @(Get-LogLines $log '^EXPECTED: (?!clean page )')
    foreach ($line in $byDesign) { $script:RenderByDesign += "$Label $($line.Substring(10))" }
    foreach ($line in $expected) { $script:RenderExpected += "$Label $($line.Substring(10))" }
    foreach ($line in @(Get-LogLines $log '^NOTE: index wait ')) { $script:Measured += "$Label, the rendered check (#597): $($line.Substring(6))" }
    $pinned = [int]$rows.thirdPartyHostsToday.expectedLinesPerEngine * $run.Engines
    $allowed = @($rows.refusedByDesign | Where-Object { $_.hosts -ccontains $Name }).Count * $run.Engines
    if ($status -eq 0 -and $expected.Count -ne $pinned) {
        No "$Label, rendered: $($expected.Count) expected failure(s), where rendered_rows.json -> thirdPartyHostsToday pins $pinned (one a listed host in each engine)"
        $status = 1
    }
    if ($status -eq 0 -and $byDesign.Count -gt $allowed) {
        No "$Label, rendered: $($byDesign.Count) refusal line(s) set aside as by design, where rendered_rows.json -> refusedByDesign allows $allowed on this host"
        $status = 1
    }
    Write-Allowed "$Label, rendered" $log
    $wrong = Get-AllowedProblem $log 'rows' $run.Ran
    if ($status -eq 0 -and $wrong) { No "$Label, rendered: the check $wrong"; $status = 1 }
    $where = if ($run.WebKitMissing) { "in Edge; WebKit did not run" } else { "in Edge and in Playwright's WebKit" }
    if ($status -eq 0) {
        Ok "$Label, rendered ${where}: $summary$(if ($retried) { " (answered on retry: $retried)" })"
        if ($run.WebKitMissing) { Skipped "$Label, rendered in Playwright's WebKit: $($run.WebKitMissing)" }
    } else {
        if ($status -eq 3) { No "$Label, rendered: a row was SKIPPED, and a release run skips nothing but a missing WebKit and what a ruling names ($summary)" }
        elseif ($status -eq 1) { No "$Label, rendered: a row FAILED ($summary)" }
        else { No "$Label, rendered: the check could not run (exit $status; $summary)" }
        Write-LogLines $log '^(FAIL|SKIPPED): '
    }
    $cold = [string](@(Get-LogLines $log '^(OK|FAIL): cold visit ') | Select-Object -Last 1) -replace '^(OK|FAIL): cold visit \[webkit\]: ', ''
    if ($cold) { $script:Measured += "$Label, cold visits in Playwright's WebKit (#625): $cold" }

    if (-not $thisDeploy) { $script:RenderResults += "${Label}: FAILED - it did not serve this run's deployment, so what the browsers saw was an earlier one ($summary)" }
    elseif ($LegFails -gt 0) { $script:RenderResults += "${Label}: FAILED before the browser check ($LegFails failure(s) in its publish leg, above); the rendered check then $(if ($status -eq 0) { 'passed' } else { 'did not pass' }) ($summary)" }
    elseif ($status -ne 0) { $script:RenderResults += "${Label}: FAILED - $summary" }
    elseif ($missing -gt 0) { $script:RenderResults += "${Label}: FAILED - $missing of its pages did not answer ($summary)" }
    else { $script:RenderResults += "${Label}: checked $where - $summary$(if ($retried) { "; answered on retry: $retried" })" }
}
function Invoke-RenderedSection {
    foreach ($name in $script:RenderHosts) {
        $label = Get-RenderLabel $name
        $target = $script:RenderTargets[$name]
        if (-not $target) {
            $why = if ($script:RenderWhy[$name]) { $script:RenderWhy[$name] } else { 'its leg never ran' }
            No "${label}: NOT REACHED, so the rendered check did not run on it ($why)"
            $script:RenderResults += "${label}: NOT REACHED - $why"
            continue
        }
        Check-RenderedHost $name $label $target.Base $target.LegFails
    }
}
function Write-RenderedResult {
    Write-Host "  Rendered in Edge and in Playwright's WebKit, per host (#597):"
    foreach ($line in $script:RenderResults) { Write-Host "    $line" }
    Write-Host "  Expected failures (browser-checks/rendered_rows.json -> thirdPartyHostsToday): $($script:RenderExpected.Count)"
    foreach ($line in $script:RenderExpected) { Write-Host "    $line" }
    if ($script:RenderByDesign.Count -gt 0) {
        Write-Host "  Refused by the site's own policy by design, set aside and counted (browser-checks/rendered_rows.json -> refusedByDesign): $($script:RenderByDesign.Count)"
        foreach ($line in $script:RenderByDesign) { Write-Host "    $line" }
    }
    Write-Host "  Left out because the owner allowed it, each by name (browser-checks/rendered_rows.json -> allowedByRuling): $($script:RenderAllowed.Count)"
    foreach ($line in $script:RenderAllowed) { Write-Host "    $line" }
    if ($script:SecondDeployResults.Count -gt 0) {
        Write-Host "  A second deploy with nothing changed, per host (#892):"
        foreach ($line in $script:SecondDeployResults) { Write-Host "    $line" }
    }
}

# The fixture pages, planted into the course and taken out again by the shared
# planter, which removes only a folder carrying its own marker.
function Invoke-RenderedPlanter([string]$What) {
    $log = Join-Path $work "plant-rendered-$What.log"
    $code = Invoke-ToFile $script:RuntimePython @('-B', '-X', 'utf8', (Join-Path $PSScriptRoot 'browser-checks\lib\plant_rendered.py'), $What, (Split-Path -Parent $config)) $log 120
    return @{ Code = $code; Said = (@(Get-LogLines $log '.') -join ' ') -replace '^plant_rendered: ', '' }
}
function Add-RenderedPages {
    $planted = Invoke-RenderedPlanter 'plant'
    if ($planted.Code -eq 0) { Ok "the rendered check's pages planted in $Course (removed on any exit): $($planted.Said)" }
    else { No "the rendered check's pages could not be planted, so the rendered check will find nothing: $($planted.Said)" }
}
function Remove-RenderedPages {
    if (-not (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $config) 'Rendered Check\.plantoir-rendered-check'))) { return }
    $removed = Invoke-RenderedPlanter 'remove'
    if ($removed.Code -eq 0) { Write-Host "  took the rendered check's pages away" -ForegroundColor DarkGray }
    else { Write-Host "  [warn] the rendered check's pages could not be taken away: $($removed.Said)" -ForegroundColor Yellow }
}

# -------------------------- a second deploy with nothing changed (#892, #917)
# Per host, after the rendered section: one deploy to settle (it may build: the
# destination changed, and a first publish makes the site records at the
# course's top), then a second with nothing changed, which must build nothing
# and upload nothing. Judged from the launcher's own words and its exit code,
# as verify-deploy.sh's judge_second_deploy; no upload line at all is a failure.
function Judge-SecondDeploy([string]$What, [string]$Name, [string]$Log, [int]$ExitCode) {
    if ($ExitCode -ne 0) {
        No "${What}: a second deploy with nothing changed EXITED $ExitCode, so it is not judged a pass whatever its log said"
        $script:SecondDeployResults += "${What}: EXITED $ExitCode - the second deploy failed"
        return
    }
    $built = [regex]::Match($Log, $script:BuiltAgainLines).Value
    $none = if ($Name -ceq 'netlify') { 'No file uploads needed|Netlify requires 0 file' } else { 'Uploaded 0 files' }
    $some = if ($Name -ceq 'netlify') { 'Netlify requires \d+ file' } else { 'Uploaded \d+ files' }
    # GitHub's log counts no files: only the build is judged, once the log says
    # the upload began.
    $uploaded = if ($Name -ceq 'github') { if ($Log.Contains('Uploading the built site to GitHub')) { 'uncounted' } else { '' } } elseif ($Log -cmatch $none) { 'none' } else { [string](@([regex]::Matches($Log, $some)) | Select-Object -Last 1) }
    if ($Log.Contains('Updating Quartz baseUrl to')) {
        No "${What}: a second deploy with nothing changed BUILT AGAIN for its own address, so the build had been made for another host's (#892's shape, fixed by #799: a Cloudflare course that also has a Netlify record builds for its own address)"
        $script:SecondDeployResults += "${What}: BUILT AGAIN - the #892 shape (the build carried another host's address)"
    } elseif ($built) {
        No "${What}: a second deploy with nothing changed built again ($built)"
        $script:SecondDeployResults += "${What}: BUILT AGAIN - $built"
    } elseif (-not $uploaded) {
        No "${What}: a second deploy with nothing changed said nothing about its upload, so whether it uploaded nothing could not be judged"
        $script:SecondDeployResults += "${What}: NOT JUDGED - no upload line in its log"
    } elseif ($uploaded -ceq 'uncounted') {
        Ok "${What}: a second deploy with nothing changed built nothing (GitHub is sent one fresh copy each deploy, and counts no files)"
        $script:SecondDeployResults += "${What}: built nothing (the upload is not counted)"
    } elseif ($uploaded -cne 'none') {
        No "${What}: a second deploy with nothing changed uploaded something ($uploaded)"
        $script:SecondDeployResults += "${What}: UPLOADED - $uploaded"
    } else {
        Ok "${What}: a second deploy with nothing changed built nothing and uploaded nothing"
        $script:SecondDeployResults += "${What}: built nothing, uploaded nothing"
    }
}
function Invoke-SecondDeploys {
    $primaries = @{ netlify = 'netlify'; cloudflare = 'cloudflare_pages'; github = 'github_pages' }
    foreach ($name in $script:RenderHosts) {
        $label = Get-RenderLabel $name
        if (-not $script:RenderTargets[$name]) {
            Skipped "${label}: no second deploy, since the host was not reached (a failure above)"
            $script:SecondDeployResults += "${label}: not run - not reached"
            continue
        }
        if (-not $primaries[$name]) { Skipped "${label}: no second-deploy check for this host yet"; continue }
        Set-Destination -Primary $primaries[$name]
        $arguments = @($Course, "$Section", '--target', $name)
        $settled = Measure-Deploy "$label, settling before the second deploy" 'deploy.bat' $arguments (Join-Path $work "again-$name-settle.log")
        if ($settled.ExitCode -ne 0) {
            No "${label}: the deploy that settles the site before the second one EXITED $($settled.ExitCode), so the second deploy was not run"
            $script:SecondDeployResults += "${label}: NOT JUDGED - the settling deploy exited $($settled.ExitCode)"
            continue
        }
        $again = Measure-Deploy "$label, a second deploy with nothing changed" 'deploy.bat' $arguments (Join-Path $work "again-$name.log")
        Judge-SecondDeploy $label $name ([string]$again.Log) $again.ExitCode
    }
}

# ---------------------------------- the rendered check on this PC (#893, 6h-r)
# verify.sh's step 6h-r with a folder deploy for its build: the site under the
# headers a Netlify publish writes, every row in Edge and in WebKit, then every
# row proven red on a copy broken one way at a time.
function Invoke-RenderedHere {
    Hdr "The rendered check on this PC, no publishing host (#893)"
    foreach ($test in 'test_site_server.mjs', 'test_expected_failures.mjs', 'test_frame_refusals.mjs', 'test_refused_by_design.mjs', 'test_index_wait.mjs', 'test_allowed_by_ruling.mjs', 'test_this_deploy.mjs', 'test_kept_drawing.mjs', 'test_must_red.mjs', 'test_site_path.mjs', 'test_time_limit.mjs', 'test_website_check_models_and_tunes.mjs', 'test_sketch_lines.mjs', 'test_why_it_failed.mjs') {
        $log = Join-Path $work "$test.log"
        $code = Invoke-ToFile $script:RenderedNode @((Join-Path $PSScriptRoot "browser-checks\lib\$test")) $log 300
        if ($code -eq 0) { Ok "browser-checks/lib/${test}: $(@(Get-LogLines $log '^OK: ').Count) cases" } else { No "browser-checks/lib/$test exited $code"; Write-LogLines $log '^FAIL' }
    }
    New-Item -ItemType Directory -Force -Path $folderTarget | Out-Null
    Set-Destination -Primary 'local_folder' -FolderPath $folderTarget
    # A changed recipe: from scratch first (#630). Some of build_site's edits
    # are made only when the scaffold is first copied, and the full run after
    # this one will find nothing left to mirror.
    if ($script:MirrorChanged.Count -gt 0) {
        $scratch = Run-Launcher -Script 'preview.bat' -LauncherArgs @($Course, "$Section", '--full-rebuild', '--build-only') -LogFile (Join-Path $work 'rendered-here-rebuild.log') -TimeoutSeconds 1800
        if ($scratch.ExitCode -ne 0) { No "the rendered check's site did not build from scratch with this checkout's recipe (exit $($scratch.ExitCode))"; return }
        Ok "the recipe changed, so the section was rebuilt from scratch with it"
    }
    $built = Run-Launcher -Script 'deploy.bat' -LauncherArgs @($Course, "$Section", '--to-folder', $folderTarget) -LogFile (Join-Path $work 'rendered-here-deploy.log') -TimeoutSeconds 1800
    $site = Join-Path $folderTarget "section$Section"
    # A build that failed is a failure, never a skip: the rows never ran. In a
    # folder deploy each page is its folder's index page (#849).
    if ($built.ExitCode -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $site 'Rendered-Check\Diagrams\index.html'))) {
        No "the rendered check's site did not build (exit $($built.ExitCode))"
        return
    }
    Ok "the course was deployed to a folder with the rendered check's pages"
    # The rows name pages as a host serves the site AS BUILT, and a folder
    # deploy moves each page into a folder of its own (#849), so the check runs
    # on a copy of the build that deploy was made from: the one whose folder
    # form holds the very page the deploy left.
    $deployedPage = [IO.File]::ReadAllText((Join-Path $site 'Rendered-Check\Diagrams\index.html'))
    $builtPublic = $null
    foreach ($folderBuilds in @(Get-ChildItem -LiteralPath (Join-Path $env:LOCALAPPDATA 'Plantoir\builds') -Directory -ErrorAction SilentlyContinue)) {
        $sectionBuild = Join-Path $folderBuilds.FullName "$Course\section$Section"
        $formPage = Join-Path $sectionBuild 'folder-site\Rendered-Check\Diagrams\index.html'
        if ((Test-Path -LiteralPath $formPage) -and [IO.File]::ReadAllText($formPage) -ceq $deployedPage) { $builtPublic = Join-Path $sectionBuild 'public' }
    }
    if (-not $builtPublic -or -not (Test-Path -LiteralPath (Join-Path $builtPublic 'Rendered-Check\Diagrams.html'))) { No "the build that folder deploy was made from could not be found, so the rendered check has no site"; return }
    $site = Join-Path $work 'rendered-here-site'
    if (Test-Path -LiteralPath $site) { Remove-Item -LiteralPath $site -Recurse -Force }
    Copy-Item -LiteralPath $builtPublic -Destination $site -Recurse
    # The publish's own two writers, in deploy.py's order, with their contract.
    $writer = Join-Path $work 'write_headers.py'
    [IO.File]::WriteAllText($writer, (@(
        'import sys', 'from pathlib import Path', 'sys.path.insert(0, sys.argv[1])', 'import isolation_headers, netlify_badge', 'site = Path(sys.argv[2])',
        '(site / "_headers").unlink(missing_ok=True)', 'isolation_headers.publish_headers(site, "netlify", printer=lambda line: None)',
        'netlify_badge.write_netlify_headers_file(site)') -join "`n") + "`n")
    $contractsBefore = $env:PLANTOIR_CONTRACTS_DIR
    $env:PLANTOIR_CONTRACTS_DIR = $script:ContractsDir
    $log = Join-Path $work 'write-headers.log'
    try { $code = Invoke-ToFile $script:RuntimePython @('-B', '-X', 'utf8', $writer, (Join-Path $PSScriptRoot 'scripts'), $site) $log 120 }
    finally { $env:PLANTOIR_CONTRACTS_DIR = $contractsBefore }
    if ($code -ne 0) { No "the Netlify _headers could not be written for the rendered check's site: $(@(Get-LogLines $log '.') | Select-Object -Last 1)"; return }

    $log = Join-Path $work 'rendered-here.log'
    $run = Invoke-RenderedCheck @('--site', $site) $log
    Write-Allowed 'the rendered check on this PC' $log
    if ($run.Status -ne 0) { No "the rendered check on this PC did not pass (exit $($run.Status); $($run.Done))"; Write-LogLines $log '^(FAIL|SKIPPED): '; return }
    $wrong = Get-AllowedProblem $log 'rows' $run.Ran
    if ($wrong) { No "the rendered check on this PC $wrong"; return }
    Ok "the rendered check on this PC: $($run.Done)"
    if ($run.WebKitMissing) { Skipped "the rendered check in Playwright's WebKit: $($run.WebKitMissing)" }
    # Proven red only once the rows ran green: a row already red proves nothing.
    $script:RenderedTimeout = 10800
    $log = Join-Path $work 'rendered-here-red.log'
    $red = Invoke-RenderedCheck @('--site', $site, '--expect-red', 'all') $log
    $seen = @(Get-LogLines $log '^OK: sabotage ').Count
    Write-Allowed 'the sabotages' $log
    $wrong = Get-AllowedProblem $log 'sabotages' $red.Ran
    # In every engine the rows ran in: a WebKit that is here must see them too,
    # but for the ones a ruling leaves to Edge, which Edge must have seen.
    if ($red.Status -eq 0 -and $wrong) { No "the rendered check's sabotages: the check $wrong" }
    elseif ($red.Status -eq 0 -and $seen -gt 0 -and $red.Engines -eq $run.Engines) { Ok "the rendered check sees every sabotage: $seen runs, each red for its own reason ($($red.Done))" }
    else { No "the rendered check did not see a sabotage, or saw it for the wrong reason (exit $($red.Status); $($red.Done))"; Write-LogLines $log '^(FAIL|SKIPPED): ' }
    if ($red.WebKitMissing) { Skipped "the sabotages in Playwright's WebKit: $($red.WebKitMissing)" }
    $script:Measured += "the rendered check on this PC: $($run.Done)"
    $script:Measured += "its sabotages: $($red.Done)"
}

# ------------------------------------------- sharing unit plans (#709, #824)
# verify-deploy.sh's leg of the same name, check by check, in its order and in
# its words, so the two logs can be read side by side: the course's unit plans
# shared through deploy.bat --plans, for real, then fetched back: open,
# protected, sticky, a new password, open again, stopped. School year 2099,
# which no teacher shares, so no real year's marker or site is touched, and
# the project's name carries "plans-2099", without which nothing is deleted.
# The username and password are made for the run, kept in Credential Manager
# under this folder's own target the way deploy.ps1 keeps them, and removed on
# every exit. They and the Cloudflare token are put on a request INSIDE this
# process: never on a command line, in a file, in a log or on the screen.
# Defined ahead of the self-test, which runs them against a stub.
$script:PlansYear = 2099
$script:PlansUser = 'colleague709'
$script:PlansPass = [Guid]::NewGuid().ToString('N').Substring(0, 16)
$script:PlansPass2 = [Guid]::NewGuid().ToString('N').Substring(0, 16)
$script:PlansDir = ''; $script:PlansMarker = ''; $script:PlansSentinel = ''; $script:PlansTarget = ''
$script:PlansAccount = ''; $script:PlansName = ''; $script:PlansUrl = ''; $script:PlansShareOpen = ''; $script:PlansSeen = ''
$script:PlansAddresses = @()
$script:PlansWatcher = $null
$script:PlansState = $null           # what the leg borrowed; $null when nothing is
$script:PlansAsks = 15               # a check waits for its fact: this many asks,
$script:PlansPauseMs = 2000          # this far apart (28 s of waiting, and the asking itself)
$script:PlansTryAgains = 3           # each one watches for 60 to 90 s itself
$script:PlansSeenOpenWithin = 30     # seconds before the launcher gave up
$script:PlansWatchOn = 60            # after "stopped": the mac saw the plans again at 18 s and 33 s

function Wait-PlansPause { Start-Sleep -Milliseconds $script:PlansPauseMs }
function Get-PlansClock { return [DateTimeOffset]::UtcNow.ToUnixTimeSeconds() }

# One request on a connection of its own, following no redirect. Code is 0 when
# nothing answered, and Why then says what .NET called it
# (NameResolutionFailure, SecureChannelFailure, Timeout ...), where the mac's
# log has curl's exit code. Not curl.exe, as the checks above use: a password
# would have to reach it on standard input, and Windows PowerShell 5.1 can put
# a byte-order mark in front of what it pipes. It uses nothing of this
# script's, because the watch below runs its text in a runspace of its own.
function Get-PlansAnswer {
    param([string]$Url, [string]$Credential = '', [string]$Bearer = '', [string]$Method = 'GET')
    $answer = @{ Code = 0; Headers = @{}; Body = ''; Why = '' }
    $response = $null
    # Each request looks the name up again, as each curl does on the mac.
    [Net.ServicePointManager]::DnsRefreshTimeout = 0
    try {
        $request = [Net.WebRequest]::Create($Url)
        $request.Method = $Method
        $request.AllowAutoRedirect = $false
        $request.KeepAlive = $false
        $request.Proxy = $null
        $request.Timeout = 20000
        $request.ReadWriteTimeout = 20000
        $request.UserAgent = 'plantoir-verify-deploy'
        if ($Credential) { $request.Headers['Authorization'] = 'Basic ' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($Credential)) }
        if ($Bearer) { $request.Headers['Authorization'] = 'Bearer ' + $Bearer }
        $response = $request.GetResponse()
    } catch {
        # Any answer but a 2xx or 3xx arrives here too, with its response.
        $web = $_.Exception
        while ($web -and $web -isnot [Net.WebException]) { $web = $web.InnerException }
        if ($web -and $web.Response) { $response = $web.Response }
        elseif ($web) { $answer.Why = [string]$web.Status }
        else { $answer.Why = 'NoAnswer' }
    }
    if (-not $response) { return $answer }
    try {
        $answer.Code = [int]$response.StatusCode
        foreach ($key in $response.Headers.AllKeys) { $answer.Headers[$key.ToLowerInvariant()] = [string]$response.Headers[$key] }
        $reader = New-Object IO.StreamReader($response.GetResponseStream(), [Text.Encoding]::UTF8)
        try { $answer.Body = $reader.ReadToEnd() } finally { $reader.Dispose() }
    } catch { } finally { $response.Close() }
    return $answer
}
function Get-PlansStatus([string]$Url, [string]$Credential = '') { return (Get-PlansAnswer -Url $Url -Credential $Credential).Code }

# The Cloudflare API's answer about this account's project, or $null.
function Get-PlansApi([string]$Path, [string]$Method = 'GET') {
    $token = [CredApi]::ReadSecret('containerized-quartz-cloudflare')
    $said = Get-PlansAnswer -Url "https://api.cloudflare.com/client/v4/accounts/$($script:PlansAccount)/pages/projects/$Path" -Bearer $token -Method $Method
    $token = $null
    if (-not $said.Body) { return $null }
    try { return ($said.Body | ConvertFrom-Json) } catch { return $null }
}

function Expect-Plans([string]$Label, [int]$Want, [string]$Url, [string]$Credential = '') {
    $got = 0
    foreach ($ask in 1..$script:PlansAsks) {
        $got = Get-PlansStatus $Url $Credential
        if ($got -eq $Want) { break }
        if ($ask -lt $script:PlansAsks) { Wait-PlansPause }
    }
    if ($got -eq $Want) { Ok "$Label answers $Want" } else { No "$Label answered $('{0:000}' -f $got), not $Want" }
}

# verify-deploy.sh's plans_expect_header, which says why (#1173): a header of a
# just-published site, asked for until it is as wanted, as long as Expect-Plans
# asks, with each answer that was not written into the Result block with its
# status, or .NET's word when nothing answered. $Want is the value itself; ''
# for any value, the same from every address; or '!<value>' for any but that
# one. The value is left in $script:PlansSeen.
function Expect-PlansHeader([string]$PassText, [string]$FailText, [string]$Header, [string]$Want, [string[]]$Urls) {
    $missed = ''
    foreach ($look in 1..$script:PlansAsks) {
        if ($look -gt 1) { Wait-PlansPause }
        $script:PlansSeen = ''
        $good = $true
        foreach ($url in $Urls) {
            $answer = Get-PlansAnswer -Url $url
            $value = [string]$answer.Headers[$Header]
            if (-not $script:PlansSeen) { $script:PlansSeen = $value }
            if (-not $value -or $value -cne $script:PlansSeen) { $good = $false }
            if ($Want -clike '!*') { if ($value -ceq $Want.Substring(1)) { $good = $false } }
            elseif ($Want -and $value -cne $Want) { $good = $false }
            if (-not $good) {
                $status = if ($answer.Code) { [string]$answer.Code } else { $answer.Why }
                $shown = if ($value) { $value } else { 'none' }
                $missed = "$url answered $status with $Header '$shown'"
                $script:Measured += "$PassText, look $look (#1173): $missed"
                break
            }
        }
        if ($good) { Ok $PassText; return }
    }
    No "${FailText}: $missed"
}

# What a just-published share says other than in a header (robots.txt, a
# setting, how many deployments are left): asked until it is so, within the
# bound above, and one that is never so is still the failure.
# verify-deploy.sh's plans_fact.
function Test-PlansFact([string]$Label, [scriptblock]$Fact) {
    foreach ($ask in 1..$script:PlansAsks) {
        if (& $Fact) {
            if ($ask -gt 1) { $script:Measured += "unit plans, ${Label}: so at ask $ask, not the first" }
            return $true
        }
        if ($ask -lt $script:PlansAsks) { Wait-PlansPause }
    }
    return $false
}
function Test-PlansRobotsTwoLines {
    $body = (Get-PlansAnswer -Url "$($script:PlansUrl)robots.txt").Body
    return ($body -replace "`r", '').TrimEnd("`n") -ceq "User-agent: *`nDisallow: /"
}
function Test-PlansFailClosed {
    $said = Get-PlansApi $script:PlansName
    if (-not $said -or -not $said.result -or -not $said.result.deployment_configs) { return $false }
    foreach ($environment in 'production', 'preview') {
        $value = $said.result.deployment_configs.$environment.fail_open
        if ($value -isnot [bool] -or $value) { return $false }
    }
    return $true
}
function Test-PlansOneDeployment {
    $said = Get-PlansApi "$($script:PlansName)/deployments"
    return [bool]($said -and $null -ne $said.result -and @($said.result).Count -eq 1)
}

# The launcher, as the app starts it: deploy.bat <course> --plans ... Its
# questions are never answered here: --non-interactive, and what a protected
# share needs is already in Credential Manager.
function Invoke-PlansShare([string]$Log, [string[]]$Flags = @()) {
    $arguments = @($Course, '--plans', '--year', "$($script:PlansYear)", '--non-interactive') + $Flags
    return Run-Launcher -Script "deploy.bat" -LauncherArgs $arguments -LogFile $Log
}

# ---- Stop Sharing, held to what it says (#709 M5, #1087): plans_stop_leg.
# The launcher watches the main address and every copy's own for 60 to 90 s and
# says one of two things, and both are right when they are true: stopped (every
# address closed, the year's marker gone), or unconfirmed (one still opened: the
# marker stays, says "stopping" and names it, and the same command finishes it).
# So this watches the same addresses itself, beside the launcher.
function Get-PlansMarkerValue([string]$Key, [string]$File = $script:PlansMarker) {
    try { $said = [IO.File]::ReadAllText($File) | ConvertFrom-Json } catch { return }
    foreach ($one in @($said.$Key)) { if ($one) { [string]$one } }
}
function Get-PlansCopies {  # every copy's own address, as Cloudflare lists them now
    $said = Get-PlansApi "$($script:PlansName)/deployments"
    if (-not $said) { return }
    foreach ($deployment in @($said.result)) { if ($deployment -and $deployment.url) { ([string]$deployment.url).TrimEnd('/') + '/' } }
}
function Get-PlansLook([string]$Url) {
    $said = Get-PlansAnswer -Url $Url
    if ($said.Code) { return [string]$said.Code }
    return $said.Why
}
# <time> <answer> <url>, every 2 s, until stopped. In a runspace of its own,
# because Run-Launcher holds this one. It asks without the password always.
function Start-PlansWatch([string]$File, [string[]]$Urls) {
    $flag = [hashtable]::Synchronized(@{ Stop = $false })
    $shell = [PowerShell]::Create()
    [void]$shell.AddScript({
        param($File, $Urls, $Flag, $AskText, $PauseMs)
        $ask = [scriptblock]::Create($AskText)
        while (-not $Flag.Stop) {
            foreach ($url in $Urls) {
                if ($Flag.Stop) { break }
                $said = & $ask -Url $url
                $look = if ($said.Code) { $said.Code } else { $said.Why }
                [IO.File]::AppendAllText($File, "$([DateTimeOffset]::UtcNow.ToUnixTimeSeconds()) $look $url`n")
            }
            Start-Sleep -Milliseconds $PauseMs
        }
    }.ToString())
    [void]$shell.AddArgument($File).AddArgument($Urls).AddArgument($flag).AddArgument(${function:Get-PlansAnswer}.ToString()).AddArgument($script:PlansPauseMs)
    $script:PlansWatcher = @{ Shell = $shell; Flag = $flag; Running = $shell.BeginInvoke() }
}
function Stop-PlansWatch {
    if (-not $script:PlansWatcher) { return }
    $watcher = $script:PlansWatcher
    $script:PlansWatcher = $null
    $watcher.Flag.Stop = $true
    # The look it is in the middle of ends first (20 s at most).
    try { [void]$watcher.Shell.EndInvoke($watcher.Running) } catch { No "the watch on the plans' addresses ended early: $($_.Exception.Message)" }
    $watcher.Shell.Dispose()
}
function Get-PlansWatched([string]$File, [string]$Url) {  # the lines about one address
    if (-not (Test-Path -LiteralPath $File)) { return }
    foreach ($line in [IO.File]::ReadAllLines($File)) {
        $at, $look, $of = $line -split ' ', 3
        if ($of -ceq $Url) { [pscustomobject]@{ At = [int64]$at; Look = $look } }
    }
}
function Get-PlansLastOpen([string]$File, [string]$Url) {  # when it last answered with the plans, or 0
    $last = [int64]0
    foreach ($seen in @(Get-PlansWatched $File $Url)) { if ($seen.Look -in '200', '401') { $last = $seen.At } }
    return $last
}
function Test-PlansStayClosed([string]$File, [string]$Name) {
    $opened = @()
    [IO.File]::WriteAllText($File, '')
    foreach ($turn in 1..[int]($script:PlansWatchOn / 2)) {
        foreach ($url in $script:PlansAddresses) {
            $look = Get-PlansLook $url
            [IO.File]::AppendAllText($File, "$(Get-PlansClock) $look $url`n")
            if ($look -in '200', '401' -and $opened -notcontains $url) { $opened += $url }
        }
        Wait-PlansPause
    }
    if ($opened.Count -eq 0) { Ok "every address stayed closed for $($script:PlansWatchOn) s after $Name said stopped"; return $true }
    foreach ($url in $opened) { No "$Name said stopped and $url answered with the plans again (see $File)" }
    return $false
}
# 'stopped', 'unconfirmed' (and that was true), or 'wrong'.
function Invoke-PlansStopOnce([string]$Log, [string]$Name) {
    $watch = $Log -replace '\.log$', '-watch.txt'
    [IO.File]::WriteAllText($watch, '')
    $began = Get-PlansClock
    Start-PlansWatch $watch $script:PlansAddresses
    try { $run = Invoke-PlansShare $Log @('--stop-sharing'); $ended = Get-PlansClock } finally { Stop-PlansWatch }
    foreach ($url in $script:PlansAddresses) {
        $last = Get-PlansLastOpen $watch $url
        $lastSaid = if ($last -eq 0) { 'never answered with the plans' } else { "last answered with the plans at $($last - $began) s" }
        $order = @(); $before = ''
        foreach ($seen in @(Get-PlansWatched $watch $url)) { if ($seen.Look -cne $before) { $order += $seen.Look; $before = $seen.Look } }
        $script:Measured += "$Name, $($ended - $began) s (#1087): $url $lastSaid; its answers, in order: $($order -join ', ')"
    }
    if ($run.ExitCode -eq 0) {
        if (-not (Test-Path -LiteralPath $script:PlansMarker)) { Ok "$Name removed the year's marker" } else { No "$Name said stopped and left the year's marker" }
        $open = @()
        foreach ($url in $script:PlansAddresses) { $code = Get-PlansStatus $url; if ($code -in 200, 401) { $open += "$url ($code)" } }
        if ($open.Count -eq 0) { Ok "$Name said stopped only once every address had stopped answering" }
        else { No "$Name said stopped while an address still answered with the plans: $($open -join ' ')" }
        if (Test-PlansStayClosed ($Log -replace '\.log$', '-after-watch.txt') $Name) { return 'stopped' }
        return 'wrong'
    }
    if ([string]$run.Log -cnotmatch '(?m)^PLANTOIR_PLAN_STOPPED: .* unconfirmed') { No "$Name failed (see $Log)"; return 'wrong' }
    if ([string](Get-PlansMarkerValue 'state') -cne 'stopping') { No "$Name could not confirm the stop and did not keep the year's marker as stopping"; return 'wrong' }
    $open = @(Get-PlansMarkerValue 'stillOpen')
    if ($open.Count -eq 0) {
        No "$Name could not check an address this PC was watching: $(@(Get-PlansMarkerValue 'notSeenClosed') -join ' ') (see $watch)"
        return 'wrong'
    }
    foreach ($url in $open) {
        if ((Get-PlansLastOpen $watch $url) -lt ($ended - $script:PlansSeenOpenWithin)) {
            No "$Name said $url still opens, and this check had not seen it open for $($script:PlansSeenOpenWithin) s (see $watch)"
            return 'wrong'
        }
    }
    Ok "$Name said the plans may still be open, and they were: $($open -join ' ')"
    return 'unconfirmed'
}
# $true when the main address no longer answers 200, so there is no site left.
function Invoke-PlansStopLeg {
    $addresses = @($script:PlansUrl)
    # Asked before the stop: afterwards Cloudflare has no list.
    foreach ($copy in @(Get-PlansCopies) + @(Get-PlansMarkerValue 'notSeenClosed')) { if ($copy -and $addresses -cnotcontains $copy) { $addresses += $copy } }
    $script:PlansAddresses = $addresses
    if ($addresses.Count -le 1) { No "Cloudflare listed no copy of the plans, so only the main address is watched" }
    $outcome = Invoke-PlansStopOnce (Join-Path $work 'plans-stop.log') 'Stop Sharing'
    $tries = 0
    while ($outcome -eq 'unconfirmed' -and $tries -lt $script:PlansTryAgains) {
        $tries++
        $outcome = Invoke-PlansStopOnce (Join-Path $work "plans-stop-again-$tries.log") "Try Again $tries after Stop Sharing"
    }
    if ($outcome -eq 'unconfirmed') { No "the plans were still open after Stop Sharing and $tries Try Agains" }
    if ($outcome -eq 'stopped') { Ok "Stop Sharing ended with every address closed (Try Agains needed: $tries)" }
    $gone = $false
    foreach ($ask in 1..$script:PlansAsks) {
        if ((Get-PlansStatus $script:PlansUrl) -ne 200) { $gone = $true; break }
        Wait-PlansPause
    }
    if ($gone) { Ok "the address no longer answers 200" } else { No "the address still answers 200 after Stop Sharing" }
    return $gone
}

# ---- What the leg borrows, and putting it back on every exit.
# Each path is moved to <path>.verify-deploy-hidden and written down AFTER its
# move, as -FirstPublish does (its comment says why): what stands at a path is
# deleted only when its original is safe beside it, or there never was one.
# A run killed outright is put right by the next run's preflight.
function Get-PlansPaths {
    return @($script:PlansDir, $script:PlansMarker, ($script:PlansMarker -replace '\.json$', '.before'), ($script:PlansMarker -replace '\.json$', '.before-kept'))
}
function Write-PlansSentinel {
    [IO.File]::WriteAllText($script:PlansSentinel, (ConvertTo-Json -InputObject $script:PlansState -Depth 4), (New-Object Text.UTF8Encoding($false)))
}
function Hide-PlansState {
    $script:PlansState = @{
        hadInternal = (Test-Path -LiteralPath (Split-Path -Parent $script:PlansDir))
        hadSites    = (Test-Path -LiteralPath (Split-Path -Parent $script:PlansMarker))
        stored      = $false
        originals   = @{}
    }
    Write-PlansSentinel
    $index = 0
    foreach ($path in @(Get-PlansPaths)) {
        if (Test-Path -LiteralPath "$path.verify-deploy-hidden") { throw "$path.verify-deploy-hidden is already there" }
        if (Test-Path -LiteralPath $path) {
            Move-Item -LiteralPath $path -Destination "$path.verify-deploy-hidden" -ErrorAction Stop
            $script:PlansState.originals["p$index"] = 'hidden'
        } else { $script:PlansState.originals["p$index"] = 'absent' }
        Write-PlansSentinel
        $index++
    }
}
function Restore-PlansState {
    Stop-PlansWatch
    if (-not $script:PlansState) {
        if (-not $script:PlansSentinel -or -not (Test-Path -LiteralPath $script:PlansSentinel)) { return }
        try { $script:PlansState = [IO.File]::ReadAllText($script:PlansSentinel) | ConvertFrom-Json } catch { }
        if (-not $script:PlansState) { Write-Host "  [warn] $($script:PlansSentinel) could not be read, so what an earlier run borrowed is left as it is" -ForegroundColor Yellow; return }
    }
    $state = $script:PlansState
    # A site the leg made and did not stop sharing: this run's, by its name.
    if ($state.originals.p1) {
        $name = [string](@(Get-PlansMarkerValue 'name') | Select-Object -First 1)
        # A share ended before its marker had one wrote the name here first (#992).
        if (-not $name -and $state.originals.p2) { $name = [string](@(Get-PlansMarkerValue 'name' (@(Get-PlansPaths)[2])) | Select-Object -First 1) }
        if (-not $name) { $name = $script:PlansName }
        if ($name -cmatch "plans-$($script:PlansYear)") {
            $gone = Get-PlansApi $name 'DELETE'
            $line = "unit plans' test site ${name}: $(if ($gone -and $gone.success) { 'left by the leg, and DELETED' } else { 'NOT deleted - delete it by hand' })"
            $script:Measured += $line
            Write-Host "  $line" -ForegroundColor Yellow
        }
    }
    $script:PlansName = ''
    if ($state.stored) {
        [void][CredApi]::DeleteSecret($script:PlansTarget)
        Write-Host "  removed the unit plans' test username and password from Credential Manager" -ForegroundColor DarkGray
    }
    $index = 0; $all = $true
    foreach ($path in @(Get-PlansPaths)) {
        $hidden = "$path.verify-deploy-hidden"
        $safe = Test-Path -LiteralPath $hidden
        $original = [string]$state.originals."p$index"
        $index++
        if ((Test-Path -LiteralPath $path) -and (($original -eq 'hidden' -and $safe) -or $original -eq 'absent')) {
            Remove-Item -LiteralPath $path -Recurse -Force -ErrorAction SilentlyContinue
        }
        if ($safe) {
            try { if (Test-Path -LiteralPath $path) { throw "something is still there" }; Move-Item -LiteralPath $hidden -Destination $path -ErrorAction Stop }
            catch { $all = $false; Write-Host "  [warn] could not put $path back from $hidden - move it back by hand: $($_.Exception.Message)" -ForegroundColor Yellow }
        }
    }
    # Folders the leg made for a course that had none: only when empty.
    foreach ($made in @(@{ Had = $state.hadSites; Folder = (Split-Path -Parent $script:PlansMarker) }, @{ Had = $state.hadInternal; Folder = (Split-Path -Parent $script:PlansDir) })) {
        if (-not $made.Had) { try { [IO.Directory]::Delete($made.Folder) } catch { } }
    }
    $script:PlansState = $null
    if ($all) {
        Remove-Item -LiteralPath $script:PlansSentinel -Force -ErrorAction SilentlyContinue
        Write-Host "  put the course's own planning folder back as it was" -ForegroundColor DarkGray
    }
}

# deploy.ps1's Credential Manager class, cut from it; $false when it is not there.
function Import-LauncherCredentials([string]$LauncherFile = (Join-Path $PSScriptRoot 'deploy.ps1')) {
    $launcher = [IO.File]::ReadAllText($LauncherFile) -replace "`r", ''
    $class = [regex]::Match($launcher, "(?ms)^[ \t]*\`$CredCs = @'\n(.*?)\n'@")
    if (-not $class.Success) { return $false }
    if (-not ([Management.Automation.PSTypeName]'CredApi').Type) { Add-Type -TypeDefinition $class.Groups[1].Value -Language CSharp -IgnoreWarnings }
    return $true
}
# deploy.ps1's own Credential Manager class and its own name for a folder, cut
# from it, so this check cannot keep a password where the launcher would not
# look. $false when either is no longer found there.
function Initialize-Plans([string]$LauncherFile = (Join-Path $PSScriptRoot 'deploy.ps1')) {
    $script:PlansDir = Join-Path $WorkingFolder "courses\$Course\.internal\planning"
    $script:PlansMarker = Join-Path $WorkingFolder "courses\$Course\.cloudflare_sites\plans-$($script:PlansYear).json"
    $script:PlansSentinel = Join-Path $WorkingFolder "courses\.verify-deploy-plans.json"
    $launcher = [IO.File]::ReadAllText($LauncherFile) -replace "`r", ''
    $folder = [regex]::Match($launcher, "(?ms)^if \(-not \(\[System\.Management\.Automation\.PSTypeName\]'Plantoir\.PathApi'\)\.Type\) \{\n.*?^\`$WORKDIR_ID = [^\n]+")
    if (-not $folder.Success -or -not (Import-LauncherCredentials $LauncherFile)) { return $false }
    Push-Location -LiteralPath $WorkingFolder
    try { $id = [string](& ([scriptblock]::Create($folder.Value + "`n`$WORKDIR_ID"))) } finally { Pop-Location }
    if ($id -cnotmatch '^[0-9a-f]{8}$') { return $false }
    $script:PlansTarget = "Plantoir unit plan/$id/$($Course.ToUpperInvariant())"
    $script:PlansAccount = [CredApi]::ReadSecret('containerized-quartz-cloudflare-account')
    return $true
}
# Whether one is kept, without reading it out: 'kept', 'none', or 'no answer'
# when Credential Manager failed, which is never 'none' (#1129): the leg would
# replace, then remove, a password it promised not to touch.
function Get-PlansCredential([scriptblock]$Ask = { [CredApi]::HasSecret($script:PlansTarget) }) {
    $answer = & $Ask
    if ($answer -eq 1) { return 'kept' }
    if ($null -ne $answer -and $answer -eq 0) { return 'none' }
    return 'no answer'
}

# ------------------------------- a first publish's own sites (#712, #623, #917)
# Defined ahead of the self-test, which runs them. What is moved aside, and
# why no original can be lost, is told where the paths are listed, below.
$script:HideRecord = @{}
$script:HideSurname = ''
$script:SitesMade = @()      # Kind, Name, Id (Netlify's site id, Cloudflare's account id, GitHub's account), Surname
$script:SitesReport = @()    # what the Result block says about each, deleted or not
function Write-HideSentinel {
    $entries = @(foreach ($key in $script:HideRecord.Keys) { @{ path = $key; original = $script:HideRecord[$key] } })
    [IO.File]::WriteAllText($script:Sentinel, (ConvertTo-Json -InputObject @{ surname = $script:HideSurname; entries = $entries } -Depth 4), (New-Object System.Text.UTF8Encoding($false)))
}
function Test-AnythingHidden {
    if (Test-Path -LiteralPath $script:Sentinel) { return $true }
    foreach ($path in $script:FirstPublishState) { if (Test-Path -LiteralPath "$path.verify-deploy-hidden") { return $true } }
    return $false
}
function Restore-FirstPublishState {
    if (-not (Test-AnythingHidden)) { return }
    $recorded = @{}
    # The surname of the run that hid these records - this run's, or a killed
    # earlier run's - never the current run's guess. '' deletes nothing.
    $surname = ''
    if (Test-Path -LiteralPath $script:Sentinel) {
        try {
            $said = Get-Content -LiteralPath $script:Sentinel -Raw -Encoding UTF8 | ConvertFrom-Json
            $surname = [string]$said.surname
            foreach ($entry in @($said.entries)) { if ($entry.path) { $recorded[[string]$entry.path] = [string]$entry.original } }
        } catch { }
    }
    # The killed run may have been for ANOTHER course or section: the paths its
    # sentinel names are put back too, or removing the sentinel would forget them.
    $paths = @($script:FirstPublishState)
    foreach ($path in @($recorded.Keys)) {
        if (@('hidden', 'absent') -contains $recorded[$path] -and $paths -notcontains $path) { $paths += $path }
    }
    foreach ($path in $paths) {
        $hidden = "$path.verify-deploy-hidden"
        $originalIsSafe = Test-Path -LiteralPath $hidden
        $thereWasNone = $recorded[$path] -eq 'absent'
        if ((Test-Path -LiteralPath $path) -and ($originalIsSafe -or $thereWasNone)) {
            # What deploy.py wrote for the test's site. Its name, and the id the
            # host's API deletes it by, are kept; then the record goes.
            try {
                $record = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
                $kind = ''; $id = ''
                if ($path -like '*\.cloudflare_sites\*') { $kind = 'cloudflare'; $id = [string]$record.account_id }
                elseif ($path -like '*\.github_sites\*' -and $path -notlike '*.address.json') { $kind = 'github'; $id = [string]$record.owner }
                elseif ($path -like '*\.netlify_sites\*' -or $path -like '*\.netlify_site.json') { $kind = 'netlify'; $id = if ($record.site_id) { [string]$record.site_id } else { [string]$record.id } }
                $known = @($script:SitesMade | Where-Object { $_.Kind -eq $kind -and $_.Name -eq $record.name }).Count -gt 0
                if ($kind -and $record.name -and -not $known) { $script:SitesMade += @{ Kind = $kind; Name = [string]$record.name; Id = $id; Surname = $surname } }
            } catch { }
            Remove-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
        }
        if ($originalIsSafe) {
            try { Move-Item -LiteralPath $hidden -Destination $path -Force -ErrorAction Stop }
            catch { Write-Host "  [warn] could not put $path back from $hidden - move it back by hand: $($_.Exception.Message)" -ForegroundColor Yellow; return }
        } elseif ($recorded[$path] -eq 'hidden') {
            Write-Host "  [warn] $path was recorded as moved aside but $hidden is not there; left as it is" -ForegroundColor Yellow
        }
    }
    Remove-Item -LiteralPath $script:Sentinel -Force -ErrorAction SilentlyContinue
    $script:HideRecord = @{}
    Write-Host "  put the saved surname and the section's own site records back" -ForegroundColor DarkGray
}
# Moving them aside happens INSIDE the run's try (below), so the finally that
# puts them back covers every exit path after it, Ctrl+C included.
function Hide-FirstPublishState {
    # A hidden original already there is the only copy of the course's own
    # record: refused before anything is moved, and before the sentinel of the
    # run that hid it is written over.
    foreach ($path in $script:FirstPublishState) {
        if (Test-Path -LiteralPath "$path.verify-deploy-hidden") {
            return "$path.verify-deploy-hidden is still there from a run that was stopped, and it is the section's own record (close whatever is using it, then run this again: the preflight puts it back)"
        }
    }
    $script:HideSurname = $script:Surname
    Write-HideSentinel
    foreach ($path in $script:FirstPublishState) {
        if (Test-Path -LiteralPath $path) {
            try { Move-Item -LiteralPath $path -Destination "$path.verify-deploy-hidden" -Force -ErrorAction Stop }
            catch { return "could not move $path aside: $($_.Exception.Message)" }
            $script:HideRecord[$path] = 'hidden'
        } else {
            $script:HideRecord[$path] = 'absent'
        }
        Write-HideSentinel
    }
    return ""
}
# Deletes the sites a first publish made, through each host's own API: the twin
# of verify-deploy.sh's delete_sites_made, by its test. Only a site whose record
# deploy.py wrote while the originals were hidden (collected by the restore
# above) AND whose name carries the random surname of the run that hid them is
# ever touched: never the section's own, and never one found by listing an
# account. A surname or an id that is not of the shape this script and the
# hosts make sends nothing. The token goes on the request inside this process.
function Send-SiteDelete([string]$Kind, [string]$Url) {
    if (-not (Import-LauncherCredentials)) { return 0 }
    $token = [CredApi]::ReadSecret("containerized-quartz-$Kind")
    if (-not $token) { return 0 }
    $said = Get-PlansAnswer -Url $Url -Bearer $token -Method 'DELETE'
    $token = $null
    return $said.Code
}
function Remove-SitesMade {
    $labels = @{ netlify = 'Netlify site'; cloudflare = 'Cloudflare Pages project'; github = 'GitHub repository' }
    foreach ($site in $script:SitesMade) {
        $what = "$($labels[$site.Kind]) $($site.Name)"
        if ($site.Surname -cnotmatch '^vd[a-z]{8}$') {
            $script:SitesReport += "${what}: NOT deleted (the run that made it left no surname to check it against) - delete it by hand if it is a test site"
            continue
        }
        if (-not $site.Name.ToLowerInvariant().Contains($site.Surname)) {
            $script:SitesReport += "${what}: NOT deleted (its name does not carry the surname $($site.Surname) of the run that made it)"
            continue
        }
        if ($site.Kind -eq 'github' -and ($site.Name -cnotmatch '^[a-z0-9-]+$' -or -not $site.Name.StartsWith($script:GhTestName, [StringComparison]::Ordinal))) {
            $script:SitesReport += "${what}: NOT deleted (only a repository whose name begins $($script:GhTestName) may be deleted)"
            continue
        }
        $url = ''
        if ($site.Kind -eq 'netlify' -and $site.Id -match '^[0-9a-f-]{36}$') { $url = "https://api.netlify.com/api/v1/sites/$($site.Id)" }
        if ($site.Kind -eq 'cloudflare' -and $site.Id -match '^[0-9a-f]{32}$' -and $site.Name -match '^[a-z0-9-]+$') { $url = "https://api.cloudflare.com/client/v4/accounts/$($site.Id)/pages/projects/$($site.Name)" }
        # Only ever on the test account this run names.
        if ($site.Kind -eq 'github' -and $env:VERIFY_DEPLOY_GITHUB_ACCOUNT -and $site.Id -ieq $env:VERIFY_DEPLOY_GITHUB_ACCOUNT -and $site.Id -match '^[A-Za-z0-9-]+$') { $url = "https://api.github.com/repos/$($site.Id)/$($site.Name)" }
        $code = if ($url) { Send-SiteDelete $site.Kind $url } else { 0 }
        if ($code -ge 200 -and $code -lt 300) { $script:SitesReport += "${what}: created by the first publish as $($site.Surname), and DELETED (HTTP $code)" }
        else { $script:SitesReport += "${what}: created by the first publish as $($site.Surname), NOT deleted (HTTP $(if ($code) { $code } else { 'none' })) - delete it by hand" }
    }
    $script:SitesMade = @()
}
# The teacher's own folder, by its name wherever it stands (the mac's refusal).
function Test-TeachingFolder([string]$Folder) {
    $full = [IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Folder))
    return (Split-Path -Leaf $full.TrimEnd('\', '/')) -eq 'Class Websites'
}
# Both, on every way out. Never by -RenderedHere, which reaches no publishing
# host: what a killed first publish left stays for the next full run.
function Complete-FirstPublish {
    if ($RenderedHere) { return }
    Restore-FirstPublishState
    Remove-SitesMade
}

# ----------------------------------------------------------------- self-test
# The wait above, proved against a stub server on 127.0.0.1 that serves the
# OLD bytes for the first K requests to a path and the NEW after: no
# credentials, no network, nothing borrowed from any folder. Runs before the
# preflight, so it touches nothing a real run uses. The stub is a COPY of
# verify-deploy.sh's (its run_self_test, lines 178-211 on 2026-10-28), kept
# byte for byte so the two harnesses are proved by the same server; change
# both or neither. The eight cases are the mac's, by the same names. Since
# #743 a second stub (the mac's files.py, also copied byte for byte) proves
# Get-CheckedResponse with the mac's five #740 cases, and since #877 a third
# (its whole.py) the real page and link checks with its #869 cases, 25 in all.
# The unit plans leg (#824) adds 40 of its own, with a stub of its own. #917
# adds the mac's cases for the rendered check per host, a second deploy, the
# sharing card, the live-reload rule and the launcher's questions.
function Invoke-SelfTest {
    $st = Join-Path ([IO.Path]::GetTempPath()) ("plantoir-deploy-selftest-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    $script:CfPoll = 1
    $script:CfWait = 8
    $script:RunMark = "plantoir-verify-deploy-run-selftest-$PID"
    # The course and section a snapshot must name, as the mac's self-test
    # sets COURSE and SECTION; nothing else reads them in a self-test run.
    $script:Course = 'ADA1O'; $script:Section = 1
    $site = Join-Path $st 'site'
    $public = Join-Path $st 'Plantoir\builds\5f3a9c1e\ADA1O\section1\public'
    $snap = Join-Path $st 'snap'
    foreach ($d in $site, $public, $snap) { New-Item -ItemType Directory -Force -Path $d | Out-Null }
    $noBom = New-Object System.Text.UTF8Encoding($false)
    [IO.File]::WriteAllText((Join-Path $site 'old-front.html'), "<html><body>front page</body></html>`n", $noBom)
    [IO.File]::WriteAllText((Join-Path $site 'new-front.html'), "<html><body>front page, rebuilt</body></html>`n", $noBom)
    [IO.File]::WriteAllText((Join-Path $site 'old-runner.html'), "<html><body>runnable code, run plantoir-verify-deploy-run-before</body></html>`n", $noBom)
    [IO.File]::WriteAllText((Join-Path $site 'new-runner.html'), "<html><body>runnable code, run $($script:RunMark)</body></html>`n", $noBom)
    Copy-Item (Join-Path $site 'new-front.html') (Join-Path $snap 'front.html')
    Copy-Item (Join-Path $site 'new-runner.html') (Join-Path $snap 'runner.html')
    $stub = @'
import http.server, os, pathlib, sys
portfile, folder, front_mode, runner_mode = sys.argv[1:5]
folder = pathlib.Path(folder)
routes = {"/": ("front", front_mode), "/Runner-Deploy-Check": ("runner", runner_mode)}
counts = {}
class Handler(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        path = self.path.split("?")[0]
        if path not in routes:
            self.send_error(404)
            return
        name, mode = routes[path]
        seen = counts.get(path, 0)
        counts[path] = seen + 1
        kind, _, limit = mode.partition(":")
        status, body = 200, (folder / f"new-{name}.html").read_bytes()
        if kind != "new" and (limit == "inf" or seen < int(limit)):
            if kind == "404":
                status, body = 404, b"not here yet\n"
            else:
                body = (folder / f"old-{name}.html").read_bytes()
        self.send_response(status)
        self.send_header("Content-Type", "text/html")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)
    def log_message(self, *args):
        pass
server = http.server.HTTPServer(("127.0.0.1", 0), Handler)
pathlib.Path(portfile + ".part").write_text(str(server.server_port))
os.replace(portfile + ".part", portfile)
server.serve_forever()
'@
    $stubFile = Join-Path $st 'stub.py'
    [IO.File]::WriteAllText($stubFile, ($stub -replace "`r`n", "`n"), $noBom)
    # The bundled runtime's Python when there is one, as the real run uses;
    # any `python` otherwise. -I, so nothing beside the stub is imported.
    $runtime = if ($env:PLANTOIR_RUNTIME) { $env:PLANTOIR_RUNTIME } else { Join-Path $PSScriptRoot 'windows-app\Vendor\runtime' }
    $python = Join-Path $runtime 'python\python.exe'
    if (-not (Test-Path -LiteralPath $python)) { $python = 'python' }
    # What the page and link checks read from the run (#877).
    $script:RuntimePython = $python
    $work = Join-Path $st 'work'
    New-Item -ItemType Directory -Force -Path $work | Out-Null
    $script:StubProcess = $null
    $script:StubUrl = ''
    $portFile = Join-Path $st 'port'
    function Start-Stub([string]$FrontMode, [string]$RunnerMode) {
        Remove-Item -LiteralPath $portFile -ErrorAction SilentlyContinue
        $script:StubProcess = Start-Process -FilePath $python -PassThru -WindowStyle Hidden `
            -ArgumentList ('-I "' + $stubFile + '" "' + $portFile + '" "' + $site + '" ' + $FrontMode + ' ' + $RunnerMode)
        foreach ($i in 1..100) { if ((Test-Path -LiteralPath $portFile) -and (Get-Item -LiteralPath $portFile).Length -gt 0) { break }; Start-Sleep -Milliseconds 100 }
        $port = if (Test-Path -LiteralPath $portFile) { ([IO.File]::ReadAllText($portFile)).Trim() } else { '' }
        $script:StubUrl = "http://127.0.0.1:$port"
    }
    function Stop-Stub {
        if ($script:StubProcess -and -not $script:StubProcess.HasExited) {
            Stop-Process -Id $script:StubProcess.Id -Force -ErrorAction SilentlyContinue
            try { $script:StubProcess.WaitForExit(5000) | Out-Null } catch { }
        }
        $script:StubProcess = $null
    }
    # The second stub (#743), for a brand-new site's files: a COPY of
    # verify-deploy.sh's files.py (its run_self_test), kept byte for byte like
    # the first. One path, the swift worker, served as 404:K (a 404 for the
    # first K requests), 404:inf, nocoep:K (200 without COEP at first), or
    # saved:0 (the plain address answers from a copy of an earlier deploy).
    $filesStub = @'
import http.server, os, pathlib, sys
portfile, mode = sys.argv[1:3]
kind, _, limit = mode.partition(":")
seen = {"n": 0}
class Handler(http.server.BaseHTTPRequestHandler):
    def do_HEAD(self):
        self.do_GET()
    def do_GET(self):
        n = seen["n"]; seen["n"] = n + 1
        early = limit == "inf" or n < int(limit)
        # saved: the plain address answers from a copy of an earlier deploy.
        if (kind == "404" and early) or (kind == "saved" and "?" in self.path):
            body = b"Not Found - Request ID: stub\n"
            self.send_response(404)
            self.send_header("Content-Type", "text/plain; charset=utf-8")
        else:
            body = b"self.onmessage = () => {};\n"
            self.send_response(200)
            self.send_header("Content-Type", "application/javascript; charset=UTF-8")
            if not (kind == "nocoep" and early):
                self.send_header("Cross-Origin-Embedder-Policy", "require-corp")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)
    def log_message(self, *args):
        pass
server = http.server.HTTPServer(("127.0.0.1", 0), Handler)
pathlib.Path(portfile + ".part").write_text(str(server.server_port))
os.replace(portfile + ".part", portfile)
server.serve_forever()
'@
    $filesFile = Join-Path $st 'files.py'
    [IO.File]::WriteAllText($filesFile, ($filesStub -replace "`r`n", "`n"), $noBom)
    $fportFile = Join-Path $st 'fport'
    $script:FileStubUrl = ''
    function Start-FileStub([string]$Mode) {
        Remove-Item -LiteralPath $fportFile -ErrorAction SilentlyContinue
        $script:StubProcess = Start-Process -FilePath $python -PassThru -WindowStyle Hidden `
            -ArgumentList ('-I "' + $filesFile + '" "' + $fportFile + '" ' + $Mode)
        foreach ($i in 1..100) { if ((Test-Path -LiteralPath $fportFile) -and (Get-Item -LiteralPath $fportFile).Length -gt 0) { break }; Start-Sleep -Milliseconds 100 }
        $port = if (Test-Path -LiteralPath $fportFile) { ([IO.File]::ReadAllText($fportFile)).Trim() } else { '' }
        $script:FileStubUrl = "http://127.0.0.1:$port/static/swift/plantoir-swift-worker.js"
    }
    # Does the stub serve that file now?
    function Test-Serves([string]$Path, [string]$Expected) {
        $judged = Join-Path $st 'judged.html'
        Remove-Item -LiteralPath $judged -ErrorAction SilentlyContinue
        & $script:Curl -s --max-time 5 -o $judged "$($script:StubUrl)$Path" 2>$null
        return (Test-Path -LiteralPath $judged) -and (Get-FileHash -LiteralPath $judged).Hash -eq (Get-FileHash -LiteralPath $Expected).Hash
    }
    # Runs one call with its own Ok/No lines hidden and its counts taken back
    # out, and says what it did: the result, the Ok lines it would have
    # printed (Passes) and the failures it recorded. Passes is the mac's
    # grep for its ok mark: a wait that returns $true without saying so fails.
    function Measure-Case([scriptblock]$Call) {
        $pass = $script:Pass; $fail = $script:Fail; $failures = $script:Failures
        $script:Quiet = $true
        try { $result = & $Call } finally { $script:Quiet = $false }
        $said = @($script:Failures | Select-Object -Skip $failures.Count)
        $passes = $script:Pass - $pass
        $script:Pass = $pass; $script:Fail = $fail; $script:Failures = $failures
        return @{ Result = $result; Passes = $passes; Failures = $said }
    }

    Hdr "Self-test - the wait for Cloudflare's production address (#680, the mac's #665)"
    try {
        Start-Stub 'old:3' 'old:3'
        if (Test-Serves '/' (Join-Path $site 'old-front.html')) { Ok "control: fetched at once, the stub serves the OLD front page (the race, reproduced)" }
        else { No "control: the stub did not serve the old front page first, so it proves nothing" }
        Stop-Stub

        Start-Stub 'old:3' 'old:3'
        $case = Measure-Case { Wait-CloudflareProduction "case" $script:StubUrl $snap }
        $n = $script:CfWaited
        if ($case.Result -eq $true -and $n -ge 2 -and (Test-Serves '/' (Join-Path $site 'new-front.html')) -and (Test-Serves '/Runner-Deploy-Check' (Join-Path $site 'new-runner.html'))) {
            Ok "production switches after 3 requests: the wait passes (after $n s) and what is judged next is the NEW deployment"
        } else { No "production switches after 3 requests: result $($case.Result), after $n s, said: $($case.Failures -join ' | ')" }
        Stop-Stub

        Start-Stub 'old:inf' 'old:inf'
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $case = Measure-Case { Wait-CloudflareProduction "case" $script:StubUrl $snap }
        $elapsed = [int]$clock.Elapsed.TotalSeconds
        if ($case.Result -eq $false -and $case.Failures.Count -eq 1 -and $case.Failures[0] -like "*within 8 s; judging what it does serve" -and $elapsed -ge 8 -and $elapsed -le 15) {
            Ok "production never switches: exactly one failure, at the cap ($elapsed s), and the run goes on"
        } else { No "production never switches: result $($case.Result), $($case.Failures.Count) failure(s), $elapsed s, said: $($case.Failures -join ' | ')" }
        Stop-Stub

        Start-Stub '404:2' '404:2'
        $case = Measure-Case { Wait-CloudflareProduction "case" $script:StubUrl $snap }
        if ($case.Result -eq $true -and $case.Passes -eq 1 -and $case.Failures.Count -eq 0) { Ok "a brand-new project answers 404 at first: that is 'not yet', and the wait passes when it answers" }
        else { No "a brand-new project answers 404 at first: result $($case.Result), $($case.Passes) ok line(s), said: $($case.Failures -join ' | ')" }
        Stop-Stub

        Start-Stub 'new' 'old:3'
        $case = Measure-Case { Wait-CloudflareProduction "case" $script:StubUrl $snap }
        $n = $script:CfWaited
        if ($case.Result -eq $true -and $n -ge 2 -and (Test-Serves '/Runner-Deploy-Check' (Join-Path $site 'new-runner.html'))) {
            Ok "only the static files moved (same front page): the wait holds until the page of runnable code switches (after $n s)"
        } else { No "only the static files moved (same front page): result $($case.Result), after $n s, said: $($case.Failures -join ' | ')" }
        Stop-Stub

        $ghPollBefore = $script:GhPoll; $ghWaitBefore = $script:GhWait
        $script:GhPoll = 1; $script:GhWait = 4
        Start-Stub 'old:2' 'old:3'
        $case = Measure-Case { Wait-GitHubPages "case" $script:StubUrl $snap }
        if ($case.Result -eq $true -and $case.Passes -eq 1 -and $case.Failures.Count -eq 0) { Ok "GitHub Pages shows an earlier version at first: the wait holds until both pages are this deploy's (#669)" }
        else { No "GitHub Pages shows an earlier version at first: result $($case.Result), said: $($case.Failures -join ' | ')" }
        Stop-Stub
        Start-Stub 'old:inf' 'old:inf'
        $case = Measure-Case { Wait-GitHubPages "case" $script:StubUrl $snap }
        if ($case.Result -eq $false -and $case.Failures.Count -eq 1 -and $case.Failures[0] -like '*could not be checked*') { Ok "GitHub Pages never shows this deploy: one failure, that it could not be checked (#669)" }
        else { No "GitHub Pages never shows this deploy: result $($case.Result), said: $($case.Failures -join ' | ')" }
        Stop-Stub
        $script:GhPoll = $ghPollBefore; $script:GhWait = $ghWaitBefore

        # A real run's log is PtyDriver's raw transcript, so its lines end in
        # \r\n, and the path is the Windows builds folder's.
        $crlf = "Deploying ADA1O S1 from this PC ...`r`n Deploying from local build: $public`r`n Live URL: https://example.pages.dev`r`n"
        Copy-Item (Join-Path $site 'new-front.html') (Join-Path $public 'index.html') -Force
        Copy-Item (Join-Path $site 'new-runner.html') (Join-Path $public 'Runner-Deploy-Check.html') -Force
        $case = Measure-Case { Save-CloudflareUpload "case" $crlf (Join-Path $st 'snap-crlf') }
        if ($case.Result -eq $true -and $case.Failures.Count -eq 0 -and
            (Get-FileHash -LiteralPath (Join-Path $st 'snap-crlf\runner.html')).Hash -eq (Get-FileHash -LiteralPath (Join-Path $public 'Runner-Deploy-Check.html')).Hash) {
            Ok "a terminal transcript's \r\n line names this section's build: the upload is kept to compare with"
        } else { No "a terminal transcript's \r\n line: result $($case.Result), said: $($case.Failures -join ' | ')" }

        $other = " Deploying from local build: $($public -replace '\\section1\\public$', '\section2\public')`r`n"
        $case = Measure-Case { Save-CloudflareUpload "case" $other (Join-Path $st 'snap-other') }
        if ($case.Result -eq $false -and $case.Failures.Count -eq 1) { Ok "a leg that uploaded another section's build is one failure, not a wait against the wrong bytes" }
        else { No "a leg that uploaded another section's build: result $($case.Result), said: $($case.Failures -join ' | ')" }

        Copy-Item (Join-Path $site 'old-runner.html') (Join-Path $public 'Runner-Deploy-Check.html') -Force
        $case = Measure-Case { Save-CloudflareUpload "case" $crlf (Join-Path $st 'snap-unmarked') }
        if ($case.Result -eq $false -and ($case.Failures -join ' ') -like "*does not carry this run's mark*") { Ok "an upload whose page of runnable code lacks this run's mark is a failure, since the wait could not tell it from the last" }
        else { No "an upload without this run's mark: result $($case.Result), said: $($case.Failures -join ' | ')" }

        # ---- #743, the mac's #740: the same five cases, by the same names.
        Hdr "Self-test - a brand-new site's files, asked again (#743, the mac's #740)"
        $script:NsPoll = 1; $script:NsWait = 4
        $script:RetryLog = @()
        $script:NsFirstPublish = $true

        Start-FileStub '404:2'
        $script:NsSaid = @()
        $case = Measure-Case { Get-CheckedResponse '200' $script:FileStubUrl }
        $said = $script:NsSaid -join ' | '
        $entry = @($script:RetryLog | Select-Object -Last 1)
        if ($case.Result.Code -eq 200 -and ([string]$case.Result.Headers['content-type']) -match '^application/javascript' -and
            $said -like '*needed 2 retries*' -and $entry.Count -eq 1 -and $entry[0].Tries -eq 2 -and $entry[0].Good -eq $true) {
            Ok "a brand-new site answers 404 twice, then the file: asked again, it passes, and the log says it took 2 retries"
        } else { No "a brand-new site answers 404 twice, then the file: got HTTP $($case.Result.Code), said: $said" }
        Stop-Stub

        Start-FileStub 'nocoep:2'
        $script:NsSaid = @()
        $case = Measure-Case { Get-CheckedResponse 'coep' $script:FileStubUrl }
        if (([string]$case.Result.Headers['cross-origin-embedder-policy']) -match '^require-corp') {
            Ok "a brand-new site sends the file without COEP twice, then with it: asked again, the COEP check passes"
        } else { No "a brand-new site sends the file without COEP twice: said: $($script:NsSaid -join ' | ')" }
        Stop-Stub

        Start-FileStub '404:inf'
        $script:NsSaid = @()
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $case = Measure-Case { Get-CheckedResponse '200' $script:FileStubUrl }
        $elapsed = [int][Math]::Floor($clock.Elapsed.TotalSeconds)
        $said = $script:NsSaid -join ' | '
        $n = if ($said -match 'needed (\d+) retr') { [int]$Matches[1] } else { -1 }
        if ($case.Result.Code -eq 404 -and $said -like '*never answered as wanted*' -and
            $n -ge 2 -and $n -le 5 -and $elapsed -ge 4 -and $elapsed -le 10) {
            Ok "a brand-new site that never serves the file: still the check's failure, judged on the last answer, at the cap ($elapsed s, $n retries)"
        } else { No "a brand-new site that never serves the file: HTTP $($case.Result.Code), $elapsed s, said: $said" }
        Stop-Stub

        # Its own log, so the count below stays the three cases' above.
        $kept = $script:RetryLog
        Start-FileStub 'saved:0'
        $script:NsSaid = @()
        $case = Measure-Case { Get-CheckedResponse '200' $script:FileStubUrl }
        if ($case.Result.Code -eq 404 -and ($script:NsSaid -join ' ') -like '*answers from a copy saved earlier*') {
            Ok "a file missing from this deploy, still answered from a saved copy at its plain address: the check's failure (#597)"
        } else { No "a file missing from this deploy, answered from a saved copy: HTTP $($case.Result.Code), said: $($script:NsSaid -join ' | ')" }
        Stop-Stub
        $script:RetryLog = $kept

        # The count, against the log the three cases above wrote: summed from
        # the log, never a fixed number.
        $script:Measured = @()
        Measure-NewSiteRetries "Netlify" "http://127.0.0.1:"
        $total = (@($script:RetryLog) | Measure-Object -Property Tries -Sum).Sum
        $twice = @($script:RetryLog | Where-Object { $_.Good -eq $true -and $_.Tries -eq 2 }).Count
        if ($script:Measured.Count -eq 1 -and $script:Measured[0] -like "*3 file(s) needed asking again, $total retries in all*" -and $twice -eq 2) {
            Ok "the Result block counts them: $($script:Measured[0] -replace '^[^:]*: ', '')"
        } else { No "the Result block's count: $($script:Measured -join ' | ')" }
        $script:Measured = @()

        # A plain run (#762, #917): asked again, the first time after
        # $NsPlainFirst s, and counted; what stays wrong still fails.
        $script:NsFirstPublish = $false
        $script:NsPlainFirst = 2; $script:NsWait = 30
        $script:RetryLog = @(); $script:NsSaid = @()
        Start-FileStub '404:2'
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $case = Measure-Case { Get-CheckedResponse '200' $script:FileStubUrl }
        $elapsed = $clock.Elapsed.TotalSeconds
        Measure-NewSiteRetries "Netlify" "http://127.0.0.1:"
        if ($case.Result.Code -eq 200 -and $elapsed -ge 3 -and ($script:NsSaid -join ' ') -like '*just uploaded (#762)*needed 2 retries*' -and
            $script:Measured.Count -eq 1 -and $script:Measured[0] -like 'Netlify, answered on retry (#762), files and pages*: 1 file(s) needed asking again, 2 retries in all*') {
            Ok "a plain run's file answers 404 twice, then the file: asked again, it passes, and the Result block counts it as answered on retry"
        } else { No "a plain run's 404 then 200: HTTP $($case.Result.Code), $elapsed s, said: $($script:NsSaid -join ' | ') measured: $($script:Measured -join ' | ')" }
        Stop-Stub
        $script:NsWait = 4; $script:Measured = @(); $script:NsSaid = @()
        Start-FileStub '404:inf'
        $case = Measure-Case { Get-CheckedResponse '200' $script:FileStubUrl }
        if ($case.Result.Code -eq 404 -and ($script:NsSaid -join ' ') -like '*never answered as wanted*') {
            Ok "a plain run's file that stays 404 is still the check's failure, judged on the last answer"
        } else { No "a plain run's file that stays 404: HTTP $($case.Result.Code), said: $($script:NsSaid -join ' | ')" }
        Stop-Stub
        $script:RetryLog = @(); $script:Measured = @()
        Measure-NewSiteRetries "Netlify" "http://127.0.0.1:"
        if ($script:Measured.Count -eq 0) { Ok "a plain run that asked nothing again says nothing about it in the Result block" }
        else { No "a plain run with no retry: $($script:Measured -join ' | ')" }

        # ---- #877, the mac's #869: the same cases, by the same names, less
        # the one that runs the page-links program as Windows used to (two
        # arguments). The third stub is a whole site, a COPY of verify-deploy.sh's
        # whole.py, kept byte for byte like the other two, so the REAL
        # Check-Engine and Check-PageLinks run against it.
        Hdr "Self-test - a brand-new site's pages, asked again (#877, the mac's #869)"
        $wholeStub = @'
import http.server, os, pathlib, sys
portfile, runner_mode, front_mode, lesson_mode = sys.argv[1:5]
program = "static/swift-wasm/" + "ab" * 32 + ".wasm"
links = '<a href="/Runner-Deploy-Check">code</a> <a href="/Lesson-One">lesson</a>'
runner = f'<html><body>{links}<div class="plantoir-runner" data-runner-wasm="{program}"></div></body></html>'.encode()
front = f"<html><body>{links}</body></html>".encode()
types = {".wasm": "application/wasm", ".mjs": "application/javascript", ".js": "application/javascript",
         ".zip": "application/zip", ".json": "application/json", ".css": "text/css", ".woff2": "font/woff2"}
counts = {}
def early(path, mode):
    kind, _, limit = mode.partition(":")
    seen = counts.get(path, 0)
    counts[path] = seen + 1
    if kind == "good" or not (limit == "inf" or seen < int(limit)):
        return ""
    return kind
class Handler(http.server.BaseHTTPRequestHandler):
    def answer(self, status, body, kind, extra=()):
        self.send_response(status)
        self.send_header("Content-Type", kind)
        for name, value in extra:
            self.send_header(name, value)
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)
    def not_yet(self, kind):
        if kind == "404":
            self.answer(404, b"Not Found - Request ID: stub\n", "text/plain")
        elif kind == "522":
            self.answer(522, b"error code: 522\n", "text/plain")
        else:
            self.answer(200, b"<html><body>a placeholder</body></html>", "text/html")
    def do_GET(self):
        path = self.path.split("?")[0]
        if path == "/Runner-Deploy-Check.html":
            self.send_response(308)
            self.send_header("Location", "/Runner-Deploy-Check")
            self.send_header("Content-Length", "0")
            self.end_headers()
            return
        if path == "/Runner-Deploy-Check":
            kind = early(path, runner_mode)
            if kind:
                return self.not_yet(kind)
            return self.answer(200, runner, "text/html", (("Cross-Origin-Opener-Policy", "same-origin"),
                                                          ("Cross-Origin-Embedder-Policy", "require-corp")))
        if path == "/":
            kind = early(path, front_mode)
            if kind:
                return self.not_yet(kind)
            return self.answer(200, front, "text/html")
        if path == "/Lesson-One":
            kind = early(path, lesson_mode)
            if kind:
                return self.not_yet(kind)
            return self.answer(200, front, "text/html")
        if path == "/" + program:
            return self.answer(200, b"\0asm\1\0\0\0", "application/wasm")
        if path.startswith("/static/"):
            return self.answer(200, b"x", types.get(pathlib.PurePosixPath(path).suffix, "application/octet-stream"),
                               (("Cross-Origin-Embedder-Policy", "require-corp"),))
        self.answer(404, b"no such page\n", "text/plain")
    def log_message(self, *args):
        pass
server = http.server.HTTPServer(("127.0.0.1", 0), Handler)
pathlib.Path(portfile + ".part").write_text(str(server.server_port))
os.replace(portfile + ".part", portfile)
server.serve_forever()
'@
        $wholeFile = Join-Path $st 'whole.py'
        [IO.File]::WriteAllText($wholeFile, ($wholeStub -replace "`r`n", "`n"), $noBom)
        $wportFile = Join-Path $st 'wport'
        # Each argument: good, 404:K, 522:K or bare:K.
        function Start-WholeStub([string]$RunnerMode, [string]$FrontMode, [string]$LessonMode) {
            Remove-Item -LiteralPath $wportFile -ErrorAction SilentlyContinue
            $script:StubProcess = Start-Process -FilePath $python -PassThru -WindowStyle Hidden `
                -ArgumentList ('-I "' + $wholeFile + '" "' + $wportFile + '" ' + $RunnerMode + ' ' + $FrontMode + ' ' + $LessonMode)
            foreach ($i in 1..100) { if ((Test-Path -LiteralPath $wportFile) -and (Get-Item -LiteralPath $wportFile).Length -gt 0) { break }; Start-Sleep -Milliseconds 100 }
            $port = if (Test-Path -LiteralPath $wportFile) { ([IO.File]::ReadAllText($wportFile)).Trim() } else { '' }
            $script:WholeUrl = "http://127.0.0.1:$port/"
            $script:NsSaid = @(); $script:Measured = @()
        }
        function Measure-Engine { Measure-Case { Check-Engine 'case' $script:WholeUrl } }
        # The same call on time of its own, for the cases about a deadline: only
        # the wait between two asks passes any, so how long an answer takes on a
        # busy PC cannot change which fetches are asked again.
        $script:OwnSeconds = 0
        function Measure-EngineOnItsOwnTime {
            Measure-Case {
                function Start-NsClock {
                    $began = $script:OwnSeconds
                    $clock = New-Object PSObject -Property @{ Began = $began }
                    $clock | Add-Member -MemberType ScriptProperty -Name Elapsed -Value { [TimeSpan]::FromSeconds($script:OwnSeconds - $this.Began) }
                    return $clock
                }
                function Wait-NsPoll { $script:OwnSeconds += $script:NsPoll }
                Check-Engine 'case' $script:WholeUrl
            }
        }
        function Measure-Links { Measure-Case { Check-PageLinks 'case' $script:WholeUrl 'cloudflare' } }
        # What a case that went wrong says, for its No line.
        function Get-CaseWords($Case) { "$($Case.Passes) ok line(s), failed: $(@($Case.Failures | Select-Object -First 4) -join ' | ') said: $($script:NsSaid -join ' | ') measured: $($script:Measured -join ' | ')" }
        $script:NsFirstPublish = $true
        # The cases that end in an answer wait longer than the mac's 4 s: they
        # stop as soon as it comes, and one ask can take seconds on a busy PC
        # (a first run here got one retry in, not two, in 10 s).
        $script:NsPoll = 1; $script:NsWait = 30; $script:NsCallWait = 60

        Start-WholeStub good good good
        $case = Measure-Engine
        if ($case.Failures.Count -eq 0 -and $case.Passes -ge 20 -and $script:NsSaid.Count -eq 0) {
            Ok "control: the whole stub site passes every Check-Engine check at once, so the cases below test only the page"
        } else { No "control: the whole stub site did not pass Check-Engine at once: $(Get-CaseWords $case)" }
        Stop-Stub

        foreach ($mode in '404:2', '522:2', 'bare:2') {
            Start-WholeStub $mode good good
            $case = Measure-Engine
            $kind = $mode.Split(':')[0]
            if ($case.Failures.Count -eq 0 -and $case.Passes -ge 20 -and ($script:NsSaid -join ' | ') -like '*Runner-Deploy-Check needed 2 retries*' -and
                ($script:Measured -join ' | ') -like 'case, *(#740, #869): 1 file(s) needed asking again, 2 retries in all*') {
                Ok "a brand-new site's page of runnable code answers $kind twice, then the page: asked again, the runnable block and Swift program checks pass, counted in the Result block"
            } else { No "a brand-new site's page of runnable code answers $kind twice: $(Get-CaseWords $case)" }
            Stop-Stub
        }

        # The front page's own wait, inside Check-Engine: a late answer passes.
        Start-WholeStub good '522:2' good
        $case = Measure-Engine
        if ($case.Failures.Count -eq 0 -and $case.Passes -ge 20 -and ($script:NsSaid -join ' | ') -match '127\.0\.0\.1:\d+/ needed 2 retries' -and
            ($script:Measured -join ' | ') -like 'case, *(#740, #869): 1 file(s) needed asking again, 2 retries in all*') {
            Ok "a brand-new site's front page answers 522 twice, then the page: Check-Engine asks again and passes, counted in the Result block"
        } else { No "a brand-new site's front page answers 522 twice: $(Get-CaseWords $case)" }
        Stop-Stub

        # Three fetches of the page (its block, its isolation, its CSP) are
        # each asked again until $NsWait: three lines, never fewer, and three
        # that the last answer says nothing about the page (#669's review).
        $script:NsWait = 4
        Start-WholeStub '522:inf' good good
        $case = Measure-EngineOnItsOwnTime
        $failed = $case.Failures -join ' | '
        $asked = @($script:NsSaid | Where-Object { $_ -like '*Runner-Deploy-Check needed 4 retries over 4 s (never answered as wanted)*' }).Count
        $unjudged = @($script:NsSaid | Where-Object { $_ -like "*Runner-Deploy-Check could not be judged, since the host's last answer says nothing about it (HTTP 522)*" }).Count
        if ($failed -like '*page of runnable code answered HTTP 522 or carries no runnable block*' -and
            $failed -like '*page of runnable code carries no Swift program*' -and $asked -eq 3 -and $unjudged -eq 3 -and $script:NsSaid.Count -eq 6) {
            Ok "a brand-new site's page that never comes is still the checks' failure, judged on the last answer (HTTP 522, each of its three fetches asked again)"
        } else { No "a brand-new site's page that never comes: $asked fetches asked again to the end, $(Get-CaseWords $case)" }
        # A negative check passes only on a real answer.
        if ($failed -like "*case's page of runnable code answered HTTP 522, so whether its CSP names a CDN could not be judged*") {
            Ok "a page of runnable code that never answers fails the CSP check rather than passing it"
        } else { No "a page that never answers, CSP: $(Get-CaseWords $case)" }
        Stop-Stub

        $script:NsWait = 30
        Start-WholeStub good '404:2' '404:1'
        $case = Measure-Links
        $said = $script:NsSaid -join ' | '
        if ($case.Failures.Count -eq 0 -and $case.Passes -eq 1 -and $said -match '127\.0\.0\.1:\d+/ needed 2 retries' -and $said -like '*Lesson-One needed 1 retry*' -and
            ($script:Measured -join ' | ') -like "case, a brand-new site's page links (#869): 2 page(s) or link(s) needed asking again, 3 retries in all*") {
            Ok "a brand-new site's front page and one link answer 404 at first: the page links are asked again, pass, and are counted in the Result block"
        } else { No "a brand-new site's page links: $(Get-CaseWords $case)" }
        Stop-Stub

        $script:NsWait = 4
        Start-WholeStub good '522:inf' good
        $case = Measure-EngineOnItsOwnTime
        if (($case.Failures -join ' | ') -like "*case's front page answered HTTP 522, so whether it sends COEP could not be judged*") {
            Ok "a front page that never answers fails the no-COEP check rather than passing it"
        } else { No "a front page that never answers: $(Get-CaseWords $case)" }
        Stop-Stub

        # One deadline per call: once it has passed, the fetches left are asked
        # once. Both waits are the mac's 4 s.
        $script:NsWait = 4; $script:NsCallWait = 4
        Start-WholeStub '522:inf' good good
        $case = Measure-EngineOnItsOwnTime
        $asked = @($script:NsSaid | Where-Object { $_ -like '*Runner-Deploy-Check needed*' }).Count
        if ($asked -eq 1 -and ($case.Failures -join ' | ') -like '*page of runnable code carries no Swift program*') {
            Ok "Check-Engine's call deadline: of the page's three fetches only the first is asked again, and the checks still fail"
        } else { No "Check-Engine's call deadline: $asked fetches asked again, $(Get-CaseWords $case)" }
        Stop-Stub
        # The links program keeps real time, so its waits are longer than the
        # mac's 4 s: the front page must be asked twice inside them.
        $script:NsWait = 15; $script:NsCallWait = 15
        Start-WholeStub good '404:inf' '404:inf'
        $case = Measure-Links
        $said = $script:NsSaid -join ' | '
        if ($said -match '127\.0\.0\.1:\d+/ needed' -and $said -notlike '*Lesson-One needed*' -and $case.Failures.Count -eq 1) {
            Ok "Check-PageLinks' call deadline: the front page is asked again, the link after the deadline is asked once, and the check still fails"
        } else { No "Check-PageLinks' call deadline: $(Get-CaseWords $case)" }
        Stop-Stub
        $script:NsCallWait = 60

        # A plain run asks a just-uploaded page and link again too (#762, #917).
        $script:NsFirstPublish = $false
        $script:NsPlainFirst = 1; $script:NsWait = 30
        Start-WholeStub '404:2' good '404:1'
        $engine = Measure-Engine
        $links = Measure-Links
        $said = $script:NsSaid -join ' | '; $counted = $script:Measured -join ' | '
        if ($engine.Failures.Count -eq 0 -and $engine.Passes -ge 20 -and $links.Failures.Count -eq 0 -and $links.Passes -eq 1 -and
            $said -like '*Runner-Deploy-Check needed 2 retries*' -and $said -like '*Lesson-One needed 1 retry*' -and
            $counted -like '*case, answered on retry (#762), files and pages*' -and $counted -like '*case, answered on retry (#762), page links*') {
            Ok "a plain run's page answers 404 twice and a link once: both asked again (#762), every check passes, each counted as answered on retry"
        } else { No "a plain run's page and link: $(Get-CaseWords $engine) links: $(Get-CaseWords $links)" }
        Stop-Stub
        $script:Measured = @()

        # ---- #917, the mac's #597 second half: the rendered check judged per
        # host, by the same names. Two more stubs, COPIES of verify-deploy.sh's
        # pages.py (the fixture pages) and checker.py (what the checker says,
        # call by call), kept byte for byte.
        Hdr "Self-test - the rendered check, judged per host (#917, the mac's #597)"
        $pagesStub = @'
import http.server, os, pathlib, sys
portfile, mode, mark = sys.argv[1:4]
kind, _, limit = mode.partition(":")
seen = {"n": 0}
class Handler(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        path = self.path.split("?")[0]
        if path == "/Runner-Deploy-Check":
            body = ("<html><body>runnable code, run " + ("an-earlier-run" if kind == "stale" else mark) + "</body></html>").encode()
            self.send_response(200); self.send_header("Content-Type", "text/html")
            self.send_header("Content-Length", str(len(body))); self.end_headers(); self.wfile.write(body)
            return
        if path == "/Rendered-Check/Quiz" and kind == "404":
            n = seen["n"]; seen["n"] = n + 1
            if limit == "inf" or n < int(limit):
                body = b"Not Found\n"
                self.send_response(404); self.send_header("Content-Type", "text/plain")
                self.send_header("Content-Length", str(len(body))); self.end_headers(); self.wfile.write(body)
                return
        body = b"<html><body>a rendered check page</body></html>"
        self.send_response(200); self.send_header("Content-Type", "text/html")
        self.send_header("Content-Length", str(len(body))); self.end_headers(); self.wfile.write(body)
    def log_message(self, *args):
        pass
server = http.server.HTTPServer(("127.0.0.1", 0), Handler)
pathlib.Path(portfile + ".part").write_text(str(server.server_port))
os.replace(portfile + ".part", portfile)
server.serve_forever()
'@
        $checkerStub = @'
import os, pathlib, sys
plan = pathlib.Path(sys.argv[1])
count = plan / "calls"
n = int(count.read_text()) + 1 if count.exists() else 1
count.write_text(str(n))
with open(plan / "args.log", "a") as log:
    log.write(f"{n}\t{os.environ.get('PLANTOIR_REQUIRE_ENGINES', '')}\t{' '.join(sys.argv[2:])}\n")
step = n if (plan / f"{n}.out").exists() else max(int(p.stem) for p in plan.glob("*.out"))
sys.stdout.write((plan / f"{step}.out").read_text())
sys.exit(int((plan / f"{step}.rc").read_text()))
'@
        $pagesFile = Join-Path $st 'pages.py'; $checkerFile = Join-Path $st 'checker.py'; $plan = Join-Path $st 'plan'
        [IO.File]::WriteAllText($pagesFile, ($pagesStub -replace "`r`n", "`n") + "`n", $noBom)
        [IO.File]::WriteAllText($checkerFile, ($checkerStub -replace "`r`n", "`n") + "`n", $noBom)
        $pportFile = Join-Path $st 'pport'
        # good, stale (an earlier deployment) or 404:K for the Quiz page.
        function Start-PagesStub([string]$Mode) {
            Remove-Item -LiteralPath $pportFile -ErrorAction SilentlyContinue
            $script:StubProcess = Start-Process -FilePath $python -PassThru -WindowStyle Hidden `
                -ArgumentList ('-I "' + $pagesFile + '" "' + $pportFile + '" ' + $Mode + ' "' + $script:RunMark + '"')
            foreach ($i in 1..100) { if ((Test-Path -LiteralPath $pportFile) -and (Get-Item -LiteralPath $pportFile).Length -gt 0) { break }; Start-Sleep -Milliseconds 100 }
            $port = if (Test-Path -LiteralPath $pportFile) { ([IO.File]::ReadAllText($pportFile)).Trim() } else { '' }
            $script:PagesUrl = "http://127.0.0.1:$port/"
            Reset-Plan
        }
        function Reset-Plan {
            if (Test-Path -LiteralPath $plan) { Remove-Item -LiteralPath $plan -Recurse -Force }
            New-Item -ItemType Directory -Force -Path $plan | Out-Null
        }
        function Set-PlanStep([int]$Call, [int]$Code, [string[]]$Lines) {
            [IO.File]::WriteAllText((Join-Path $plan "$Call.out"), ($Lines -join "`n") + "`n", $noBom)
            [IO.File]::WriteAllText((Join-Path $plan "$Call.rc"), "$Code", $noBom)
        }
        function Get-PlanCalls { $file = Join-Path $plan 'calls'; if (Test-Path -LiteralPath $file) { return [int][IO.File]::ReadAllText($file) }; return 0 }
        $perEngine = [int]([IO.File]::ReadAllText($script:RenderedRowsFile) | ConvertFrom-Json).thirdPartyHostsToday.expectedLinesPerEngine
        $allowedList = ([IO.File]::ReadAllText($script:RenderedRowsFile) | ConvertFrom-Json).allowedByRuling
        $allowedRows = @(foreach ($entry in $allowedList.skips) { foreach ($name in $entry.rows) { "ALLOWED: $name [$($entry.engine)]: skipped, allowed by ruling $($entry.ruling): $($entry.says)" } })
        # A passing run's lines in the engines given, as many expected failures
        # in each as rendered_rows.json pins, so the cases outlive #566.
        function Get-GoodLines([string[]]$Engines) {
            foreach ($engine in $Engines) {
                "OK: mermaid [$engine]: 1 diagram(s) drawn"
                for ($n = 1; $n -le $perEngine; $n++) { "EXPECTED: own host [$engine]: asked host $n on some pages: an expected failure" }
            }
            # What a PC's WebKit leaves out, while Edge runs beside it (ruling 288).
            if ($Engines -ccontains 'webkit' -and $Engines -ccontains 'chromium') { $allowedRows }
            if ($Engines -ccontains 'webkit') { 'OK: cold visit [webkit]: first contentful paint after a cold visit or a real press: typed cold: 270 ms' }
            'DONE: 41 OK, 0 FAIL in 70 s (stub)'
            "ENGINES: $($Engines -join ',')"
        }
        $good = @(Get-GoodLines 'chromium', 'webkit')
        # The real rendered section over the targets given; its Ok, No and skip
        # lines counted apart from the self-test's own.
        function Measure-Rendered([hashtable]$Targets, [string]$WhyCloudflare = '', [string[]]$Hosts = @()) {
            $script:Measured = @(); $script:NsSaid = @(); $script:RenderResults = @(); $script:RenderExpected = @(); $script:RenderByDesign = @(); $script:RenderAllowed = @()
            $script:RenderTargets = $Targets; $script:RenderWhy = @{}
            if ($WhyCloudflare) { $script:RenderWhy['cloudflare'] = $WhyCloudflare }
            # The two-host cases keep two; GitHub Pages has its own (#669).
            $script:RenderHosts = if ($Hosts) { $Hosts } else { @('netlify', 'cloudflare') }
            $skips = $script:Skip
            $case = Measure-Case { Invoke-RenderedSection }
            $case.Skips = $script:Skip - $skips
            $script:Skip = $skips
            $case.Netlify = [string]@($script:RenderResults | Where-Object { $_ -like 'Netlify:*' })
            $case.Cloudflare = [string]@($script:RenderResults | Where-Object { $_ -like 'Cloudflare Pages:*' })
            $case.GitHub = [string]@($script:RenderResults | Where-Object { $_ -like 'GitHub Pages:*' })
            $case.Words = "failed: $($case.Failures -join ' | ') results: $($script:RenderResults -join ' | ') measured: $($script:Measured -join ' | ')"
            return $case
        }
        $hostsBefore = $script:RenderHosts
        $checkerBefore = $script:RenderedChecker; $nodeBefore = $script:RenderedNode; $edgeBefore = $script:RenderedEdge
        $node = Join-Path $runtime 'node\node.exe'
        if (-not (Test-Path -LiteralPath $node)) { $node = [string](Get-Command node.exe -ErrorAction SilentlyContinue | Select-Object -First 1).Source }
        $script:RenderedChecker = @($python, '-I', $checkerFile, $plan)
        $script:RenderedNode = $node; $script:RenderedEdge = 'stub-edge'
        $script:NsFirstPublish = $false; $script:NsPlainFirst = 1; $script:NsWait = 30; $script:NsCallWait = 60

        Start-PagesStub good
        $both = @{ netlify = @{ Base = $script:PagesUrl; LegFails = 0 }; cloudflare = @{ Base = $script:PagesUrl; LegFails = 0 } }
        Set-PlanStep 1 0 $good
        $case = Measure-Rendered $both
        $asked = if (Test-Path -LiteralPath (Join-Path $plan 'args.log')) { [IO.File]::ReadAllText((Join-Path $plan 'args.log')) } else { '' }
        if ($case.Failures.Count -eq 0 -and $case.Netlify -like 'Netlify: checked in Edge and in*' -and $case.Cloudflare -like 'Cloudflare Pages: checked in Edge and in*' -and
            $asked -match "1`tchromium`t--base http\S+/ --host netlify " -and $asked -match '--host cloudflare ' -and $asked -match '--chrome stub-edge' -and
            $script:RenderExpected.Count -eq 4 * $perEngine -and ($script:Measured -join ' ') -like '*cold visits*270 ms*') {
            Ok "both hosts reached and rendered: each 'checked', Edge required of the checker, the expected failures counted against the pin and the cold visits measured"
        } else { No "both hosts rendered: $($case.Words) asked: $asked" }

        $three = @{ netlify = $both.netlify; cloudflare = $both.cloudflare; github = @{ Base = $script:PagesUrl; LegFails = 0 } }
        $case = Measure-Rendered $three '' $hostsBefore
        if ($case.Failures.Count -eq 0 -and $case.GitHub -like 'GitHub Pages: checked in Edge and in*') { Ok "GitHub Pages is on the list and is rendered as the other two hosts are (#669)" }
        else { No "GitHub Pages rendered: $($case.Words)" }
        $case = Measure-Rendered $both '' $hostsBefore
        if ($case.Failures.Count -eq 1 -and $case.Failures[0] -like 'GitHub Pages: NOT REACHED*') { Ok "a run that never reached GitHub Pages fails by name (#669)" }
        else { No "GitHub Pages not reached: $($case.Words)" }

        $one = @{ netlify = @{ Base = $script:PagesUrl; LegFails = 2 }; cloudflare = $both.cloudflare }
        $case = Measure-Rendered $one
        if ($case.Netlify -like 'Netlify: FAILED before the browser check (2 failure(s)*then passed*' -and $case.Cloudflare -like '*: checked *') { Ok "a Netlify leg that failed before the browser check reads as FAILED in the Result block, though the browsers passed, never as checked" }
        else { No "a leg that failed first: $($case.Words)" }

        $only = @{ netlify = $both.netlify }
        Reset-Plan; Set-PlanStep 1 0 $good
        $case = Measure-Rendered $only 'no Cloudflare token in Credential Manager'
        if ($case.Failures.Count -eq 1 -and $case.Failures[0] -like 'Cloudflare Pages: NOT REACHED*no Cloudflare token*' -and $case.Cloudflare -like '*NOT REACHED*' -and (Get-PlanCalls) -eq 1) { Ok "a host on the list that never gave an address is a failure by name, NOT REACHED, and the checker ran for the other host only" }
        else { No "a host not reached: $($case.Words)" }
        $case = Measure-Rendered $only
        if ($case.Cloudflare -like '*NOT REACHED - its leg never ran') { Ok "a host whose deploy block never said why is still NOT REACHED, as its leg never having run" }
        else { No "a host with no reason recorded: $($case.Words)" }

        # Ruled on #893: Edge is required; a WebKit that is not here is a skip.
        $noWebKit = @(Get-GoodLines 'chromium') + "SKIPPED: engine [webkit]: Safari's engine is not in the cache"
        Reset-Plan; Set-PlanStep 1 3 $noWebKit
        $case = Measure-Rendered $both
        if ($case.Failures.Count -eq 0 -and $case.Skips -eq 2 -and $case.Netlify -like 'Netlify: checked in Edge; WebKit did not run*' -and (Get-PlanCalls) -eq 2) { Ok "a WebKit that is not on this PC is a skip by name on each host, and Edge's rows are judged against Edge's own pin" }
        else { No "a missing WebKit: $($case.Skips) skip(s), $(Get-PlanCalls) calls, $($case.Words)" }
        Reset-Plan; Set-PlanStep 1 3 (@($good) + 'SKIPPED: mermaid [chromium]: the network was not there')
        $case = Measure-Rendered $both
        if ($case.Failures.Count -eq 2 -and $case.Netlify -like '*FAILED*' -and (Get-PlanCalls) -eq 4) { Ok "a row that was SKIPPED fails each host (asked twice each), never a pass" }
        else { No "a skipped row: $(Get-PlanCalls) calls, $($case.Words)" }
        Reset-Plan; Set-PlanStep 1 1 @('FAIL: engine [chromium]: required by PLANTOIR_REQUIRE_ENGINES and not here: no Edge', 'DONE: 0 OK, 1 FAIL in 0 s (stub)', 'ENGINES: webkit')
        $case = Measure-Rendered $only 'x'
        if ($case.Netlify -like 'Netlify: FAILED*') { Ok "an Edge that is not on this PC fails the host" } else { No "a missing Edge: $($case.Words)" }
        Reset-Plan; Set-PlanStep 1 1 (@('FAIL: quiz [chromium]: the answer did not show') + $noWebKit)
        $case = Measure-Rendered $only 'x'
        if ($case.Netlify -like 'Netlify: FAILED*' -and ($case.Failures -join ' ') -like '*a row FAILED*') { Ok "a missing WebKit beside a row that failed in Edge is still the host's failure" }
        else { No "a missing WebKit and a failed row: $($case.Words)" }
        Reset-Plan; Set-PlanStep 1 0 (Get-GoodLines 'webkit')
        $case = Measure-Rendered $only 'x'
        if ($case.Netlify -like 'Netlify: FAILED*') { Ok "a checker that passed without saying it ran in Edge fails the host" } else { No "a run not in Edge: $($case.Words)" }

        Reset-Plan; Set-PlanStep 1 1 (@('FAIL: quiz [chromium]: the answer did not show') + $good); Set-PlanStep 2 0 $good
        $case = Measure-Rendered $only 'x'
        if ($case.Netlify -like 'Netlify: checked *answered on retry: quiz `[chromium`]' -and ($script:Measured -join ' ') -like '*answered on retry (#762), the whole check run twice: quiz*' -and (Get-PlanCalls) -eq 2) { Ok "a row that fails at first and passes when the check is run once more: passed, and counted as answered on retry by name" }
        else { No "a row answered on retry: $($case.Words)" }
        Reset-Plan; Set-PlanStep 1 1 (@('FAIL: quiz [chromium]: the answer did not show') + $good)
        $case = Measure-Rendered $only 'x'
        if ($case.Netlify -like 'Netlify: FAILED - *' -and ($script:Measured -join ' ') -notlike '*answered on retry*' -and (Get-PlanCalls) -eq 2) { Ok "a row that fails again on the re-run is the host's failure, never answered on retry" }
        else { No "a re-run that fails again: $($case.Words)" }
        Reset-Plan; Set-PlanStep 1 1 (@('FAIL: own host, an expected failure that stopped [chromium]: no page asks it any more') + $good)
        $case = Measure-Rendered $only 'x'
        if ($case.Netlify -like 'Netlify: FAILED - *') { Ok "an expected failure that stopped failing is a failure" } else { No "an expected failure that stopped: $($case.Words)" }
        Reset-Plan; Set-PlanStep 1 0 (@('EXPECTED: own host [chromium]: asked one more host') + $good)
        $case = Measure-Rendered $only 'x'
        if (($case.Failures -join ' ') -like '*thirdPartyHostsToday pins*' -and $case.Netlify -like '*FAILED*') { Ok "expected failures that do not number the pinned count fail the host, though the checker passed" }
        else { No "expected failures against the pin: $($case.Words)" }

        $badge = @('EXPECTED: clean page [chromium]: refused by design on 13 of 13 pages', 'EXPECTED: clean page [webkit]: refused by design on 13 of 13 pages')
        Reset-Plan; Set-PlanStep 1 0 ($badge + $good)
        $case = Measure-Rendered $only 'x'
        if ($case.Netlify -like 'Netlify: checked *' -and $script:RenderByDesign.Count -eq 2 -and $script:RenderExpected.Count -eq 2 * $perEngine) { Ok "Netlify's badge refused by design in each engine: checked, counted apart from the expected failures' pin, and named in the Result block" }
        else { No "Netlify's badge refused by design: $($case.Words)" }
        $case = Measure-Rendered @{ cloudflare = $both.cloudflare }
        if ($case.Cloudflare -like '*FAILED*' -and ($case.Failures -join ' ') -like '*refusedByDesign allows 0 on this host*') { Ok "a refusal set aside as by design on a host refusedByDesign does not name fails" }
        else { No "by design on Cloudflare: $($case.Words)" }
        Reset-Plan; Set-PlanStep 1 0 ($badge + $badge[0] + $good)
        $case = Measure-Rendered $only 'x'
        if (($case.Failures -join ' ') -like '*refusedByDesign allows 2 on this host*') { Ok "more refusals set aside than refusedByDesign allows a host fails" } else { No "too many set aside: $($case.Words)" }
        # What the owner let the check leave out (ruling 288): by name, counted,
        # and nothing beside it.
        $unload = 'ALLOWED: clean page [chromium]: Simulation: 1 line(s) "Permissions policy violation: unload is not allowed in this document." from a simulation set aside, allowed by ruling 288.3'
        Reset-Plan; Set-PlanStep 1 0 (@($unload) + $good)
        $case = Measure-Rendered $only 'x'
        $listed = $script:RenderAllowed -join ' | '
        if ($case.Netlify -like 'Netlify: checked *' -and $case.Failures.Count -eq 1 -and $case.Skips -eq $allowedRows.Count -and $script:RenderAllowed.Count -eq $allowedRows.Count + 1 -and
            $listed.Contains('phet [webkit]: skipped, allowed by ruling 288.1') -and $listed.Contains('allowed by ruling 288.3')) { Ok "what the owner let the check leave out: checked, each skip a skip by name with its ruling, and all of it listed and counted in the Result block" }
        else { No "what a ruling lets go: $($case.Skips) skip(s), listed: $listed, $($case.Words)" }
        foreach ($stranger in 'ALLOWED: quiz [webkit]: skipped, allowed by ruling 288.1: x', 'ALLOWED: phet [chromium]: skipped, allowed by ruling 288.1: x',
                 'ALLOWED: clean page [webkit]: Quiz: 1 line(s) "Permissions policy violation: unload is not allowed in this document." from a simulation set aside, allowed by ruling 288.3',
                 'ALLOWED: clean page [chromium]: Quiz: 1 line(s) "another line" from a simulation set aside, allowed by ruling 288.3') {
            Reset-Plan; Set-PlanStep 1 0 (@($stranger) + $good)
            $case = Measure-Rendered $only 'x'
            if ($case.Netlify -like 'Netlify: FAILED*' -and ($case.Failures -join ' ') -like '*left out what no ruling allows*') { Ok "left out with no ruling fails the host: $($stranger.Substring(9, [Math]::Min(60, $stranger.Length - 9)))" }
            else { No "left out with no ruling ($stranger): $($case.Words)" }
        }
        Reset-Plan; Set-PlanStep 1 0 @($good | Where-Object { $_ -cnotlike 'ALLOWED: *' })
        $case = Measure-Rendered $only 'x'
        if ($case.Netlify -like 'Netlify: FAILED*' -and ($case.Failures -join ' ') -like '*did not say it left out*phet*') { Ok "a row left out in silence fails the host" } else { No "a row left out in silence: $($case.Words)" }
        $red = Join-Path $st 'red.log'
        $leftToEdge = @(foreach ($entry in $allowedList.skips) { foreach ($name in $entry.sabotages) { "OK: sabotage $name [$($entry.leftTo)]: failed for its own reason"; "ALLOWED: sabotage $name [$($entry.engine)]: skipped, allowed by ruling $($entry.ruling): $($entry.says)" } })
        [IO.File]::WriteAllText($red, ($leftToEdge -join "`n") + "`n", $noBom)
        $wrong = Get-AllowedProblem $red 'sabotages' @('chromium', 'webkit')
        if ($leftToEdge.Count -gt 0 -and $wrong -ceq '') { Ok "the sabotages a ruling leaves to Edge, each seen by Edge: nothing wrong" } else { No "the sabotages left to Edge: $wrong" }
        foreach ($line in @($leftToEdge | Where-Object { $_ -clike 'OK: *' })) {
            [IO.File]::WriteAllText($red, (@($leftToEdge | Where-Object { $_ -cne $line }) -join "`n") + "`n", $noBom)
            $wrong = Get-AllowedProblem $red 'sabotages' @('chromium', 'webkit')
            if ($wrong -like '*did not see it*') { Ok "left to Edge and not seen there is a failure: $($line.Substring(4, $line.IndexOf(']') - 3))" } else { No "left to Edge and not seen there ($line): $wrong" }
        }
        Reset-Plan; Set-PlanStep 1 0 (@('NOTE: index wait [webkit]: Tasks, row tasks: gave up at 30 s, 1 time') + $good)
        $case = Measure-Rendered $only 'x'
        if (($script:Measured -join ' | ') -like '*Netlify, the rendered check (#597): index wait*Tasks, row tasks*1 time*') { Ok "a wait for a page's own index that reached its ceiling is in the Result block, with the page, the row and the count" }
        else { No "an index wait that reached its ceiling was dropped: $($case.Words)" }
        Reset-Plan; Set-PlanStep 1 2 @('FAIL: --base must end in /')
        $case = Measure-Rendered $only 'x'
        if (($case.Failures -join ' ') -like '*the check could not run (exit 2*' -and (Get-PlanCalls) -eq 2) { Ok "a checker that could not run (exit 2) fails the host, after its one re-run" } else { No "a checker exit 2: $($case.Words)" }
        Reset-Plan; Set-PlanStep 1 0 $good
        $script:RenderedNode = ''
        $case = Measure-Rendered $only 'x'
        if ($case.Netlify -like '*FAILED*no Node 22*' -and (Get-PlanCalls) -eq 0) { Ok "no Node 22 fails the host before the checker runs" } else { No "a missing Node: $($case.Words)" }
        $script:RenderedNode = $node
        Stop-Stub

        Start-PagesStub '404:2'
        Set-PlanStep 1 0 $good
        $case = Measure-Rendered @{ netlify = @{ Base = $script:PagesUrl; LegFails = 0 } } 'x'
        if ($case.Netlify -like 'Netlify: checked *' -and ($script:NsSaid -join ' ') -like '*Rendered-Check/Quiz needed 2 retries*' -and ($script:Measured -join ' ') -like '*answered on retry (#762)*') { Ok "a fixture page that answers 404 twice is asked again before the browsers, the way the files are, and counted" }
        else { No "a fixture page asked again: $($case.Words) said: $($script:NsSaid -join ' | ')" }
        Stop-Stub
        $script:NsWait = 3
        Start-PagesStub '404:inf'
        Set-PlanStep 1 0 $good
        $case = Measure-Rendered @{ netlify = @{ Base = $script:PagesUrl; LegFails = 0 } } 'x'
        if (($case.Failures -join ' ') -like "*Netlify: 1 of the rendered check's*pages did not answer 200*" -and $case.Netlify -like '*FAILED*') { Ok "a fixture page that never answers is a failure, and the host is never checked" }
        else { No "a fixture page that never answers: $($case.Words)" }
        Stop-Stub
        Start-PagesStub 'stale'
        Set-PlanStep 1 0 $good
        $case = Measure-Rendered @{ netlify = @{ Base = $script:PagesUrl; LegFails = 0 } } 'x'
        if ($case.Netlify -like "*FAILED - it did not serve this run's deployment*") { Ok "a host still serving an earlier deployment (no run mark) reads FAILED though the browsers passed, never checked" }
        else { No "an earlier deployment: $($case.Words)" }
        Stop-Stub
        # The checker's own judgements, offline, with the real Node.
        foreach ($test in 'test_expected_failures.mjs', 'test_frame_refusals.mjs', 'test_refused_by_design.mjs', 'test_index_wait.mjs', 'test_allowed_by_ruling.mjs', 'test_this_deploy.mjs', 'test_kept_drawing.mjs', 'test_must_red.mjs', 'test_site_path.mjs', 'test_time_limit.mjs', 'test_website_check_models_and_tunes.mjs', 'test_sketch_lines.mjs', 'test_why_it_failed.mjs') {
            $log = Join-Path $st "$test.log"
            $code = Invoke-ToFile $script:RenderedNode @((Join-Path $PSScriptRoot "browser-checks\lib\$test")) $log 120
            $cases = @(Get-LogLines $log '^OK: ').Count
            if ($code -eq 0 -and $cases -gt 0) { Ok "browser-checks/lib/${test}: $cases cases" } else { No "browser-checks/lib/$test exited ${code}: $(@(Get-LogLines $log '^FAIL') -join ' | ')" }
        }
        $script:RenderHosts = $hostsBefore
        $script:RenderedChecker = $checkerBefore; $script:RenderedNode = $nodeBefore; $script:RenderedEdge = $edgeBefore
        $script:RenderTargets = @{}; $script:RenderResults = @(); $script:RenderExpected = @(); $script:RenderByDesign = @(); $script:RenderAllowed = @(); $script:Measured = @()

        Hdr "Self-test - a second deploy with nothing changed (#892), and the sharing card (#799)"
        $nothingSent = ' No file uploads needed (all content already present on Netlify).'
        foreach ($c in @(
            @('netlify', 0, 'built nothing, uploaded nothing', "Netlify reusing its build and uploading nothing passes", $nothingSent),
            @('cloudflare', 0, 'built nothing, uploaded nothing', "Cloudflare reusing its build with 0 files uploaded passes", 'Success! Uploaded 0 files (212 already uploaded) (0.41 sec)'),
            @('cloudflare', 0, 'BUILT AGAIN - the #892 shape', "a Cloudflare deploy that rebuilt for its own address is named as #892's shape", " Updating Quartz baseUrl to 'example.pages.dev' and rebuilding for production`r`nSuccess! Uploaded 0 files (212 already uploaded)"),
            @('netlify', 0, 'BUILT AGAIN - Something in this course', "a deploy whose launcher built again first fails", "Something in this course has changed since its site was last built,`r`n$nothingSent"),
            @('cloudflare', 0, 'UPLOADED - Uploaded 3 files', "a deploy that uploaded files fails, naming the count", 'Success! Uploaded 3 files (209 already uploaded)'),
            @('netlify', 0, 'UPLOADED - Netlify requires 10 file', "a Netlify deploy that uploaded files fails, naming the count", ' Netlify requires 10 file(s) for this deploy.'),
            @('github', 0, 'built nothing (the upload is not counted)', "GitHub Pages reusing its build passes, its upload uncounted", ' Uploading the built site to GitHub'),
            @('github', 0, 'NOT JUDGED', "a GitHub Pages deploy that never said it uploaded is not a pass", ' Deploying'),
            @('netlify', 0, 'NOT JUDGED', "a deploy that said nothing about its upload is not a pass", ' Deploying to Netlify'),
            @('netlify', 1, 'EXITED 1', "a second deploy that uploaded nothing and then exited 1 fails, whatever its log said", " Netlify requires 0 file(s)`r`n$nothingSent")
        )) {
            $script:SecondDeployResults = @()
            $case = Measure-Case { Judge-SecondDeploy 'case' $c[0] $c[4] $c[1] }
            $passed = $case.Failures.Count -eq 0 -and $case.Passes -eq 1
            if ($passed -eq ($c[2] -like 'built nothing*') -and $script:SecondDeployResults.Count -eq 1 -and $script:SecondDeployResults[0] -like "case: $($c[2])*") { Ok $c[3] }
            else { No "$($c[3]): said $($script:SecondDeployResults -join ' | ')" }
        }
        $script:SecondDeployResults = @()

        $domains = @{
            none = '{"deploy_target": "cloudflare_pages"}'
            typed = '{"deploy_target": "netlify", "custom_domains": {"sections": {"section1": {"cloudflare_pages": "https://class.example.org/"}}}}'
            primary = '{"deploy_target": "cloudflare_pages", "custom_domains": {"sections": {"section1": "class.example.org"}}}'
            other = '{"deploy_target": "netlify", "custom_domains": {"sections": {"section1": "class.example.org"}}}'
            capitals = '{"deploy_target": "netlify", "custom_domains": {"sections": {"section1": {"cloudflare_pages": "https://Class.Example.ORG/"}}}}'
        }
        foreach ($name in $domains.Keys) { [IO.File]::WriteAllText((Join-Path $st "og-$name.json"), $domains[$name], $noBom) }
        $cf = 'https://ada1o-s1.pages.dev'; $nl = 'https://ada1o-s1.netlify.app'; $own = 'https://class.example.org/static/og-image.png'
        foreach ($c in @(
            @($true, 'on its own host', "a site whose og:image is on its own host passes", $cf, "$cf/static/og-image.png", 'cloudflare_pages', 'none'),
            @($false, "#892's shape", "a Cloudflare site whose og:image names the Netlify site is named as #892's shape", $cf, "$nl/static/og-image.png", 'cloudflare_pages', 'none'),
            @($false, 'on another host', "an og:image on any other host fails", $nl, "$cf/static/og-image.png", 'netlify', 'none'),
            @($false, 'not an absolute address', "a relative og:image fails", $nl, './static/og-image.png', 'netlify', 'none'),
            @($false, 'carries no og:image', "a front page with no og:image fails", $nl, '', 'netlify', 'none'),
            @($true, 'on the custom domain', "a site with a custom domain recorded for its destination passes when its og:image names that domain", $cf, $own, 'cloudflare_pages', 'typed'),
            @($false, "names the service's own host", "a site with a custom domain recorded fails when its og:image names the service's own host", $cf, "$cf/static/og-image.png", 'cloudflare_pages', 'typed'),
            @($true, 'on the custom domain', "the older bare-string domain is the primary destination's", $cf, $own, 'cloudflare_pages', 'primary'),
            @($true, 'on its own host', "the older bare-string domain is no other destination's, so that leg expects its own host", $cf, "$cf/static/og-image.png", 'cloudflare_pages', 'other'),
            @($true, 'on its own host', "a domain recorded for one destination is never another's: the Netlify leg expects its own host", $nl, "$nl/static/og-image.png", 'netlify', 'typed'),
            @($true, 'on its own host', "an og:image whose host differs from the site's only in case is on its own host", 'https://testingqznxlc.netlify.app', 'https://Testingqznxlc.netlify.app/static/og-image.png', 'netlify', 'none'),
            @($true, 'on the custom domain', "a custom domain recorded in capitals matches the og:image's host in lower case", $cf, $own, 'cloudflare_pages', 'capitals')
        )) {
            $page = Join-Path $st 'og.html'
            $meta = if ($c[4]) { '<meta property="og:image" content="' + $c[4] + '"/>' } else { '' }
            [IO.File]::WriteAllText($page, "<html><head>$meta</head><body></body></html>`n", $noBom)
            $script:Said = @()
            $case = Measure-Case { function Ok([string]$text) { $script:Pass++; $script:Said += $text }; Judge-OgImage 'case' $c[3] $page $c[5] (Join-Path $st "og-$($c[6]).json") 1 }
            $words = (@($case.Failures) + $script:Said) -join ' | '
            if (($case.Failures.Count -eq 0) -eq $c[0] -and $words -like "*$($c[1])*") { Ok $c[2] } else { No "$($c[2]): said $words" }
        }

        Hdr "Self-test - a preview's live-reload client, by the contract's rule (#291)"
        $folderBefore = $WorkingFolder
        $WorkingFolder = Join-Path $st 'no-working-folder'   # so this checkout's contract is read
        $asWritten = (Read-AppRules).buildFreshness.previewBuild.signature.asQuartzWritesIt
        $lr = Join-Path $st 'lr'
        function Reset-LiveReloadSite {
            if (Test-Path -LiteralPath $lr) { Remove-Item -LiteralPath $lr -Recurse -Force }
            New-Item -ItemType Directory -Force -Path (Join-Path $lr 'notes'), (Join-Path $lr 'static\geogebra') | Out-Null
            [IO.File]::WriteAllText((Join-Path $lr 'index.html'), "<html><body>Welcome</body></html>`n", $noBom)
            [IO.File]::WriteAllText((Join-Path $lr 'notes\day-1.html'), "<html><body>Day 1</body></html>`n", $noBom)
        }
        foreach ($c in @(
            @('static\geogebra\11.cache.js', 'const i=Object.assign({collabUrl:"ws://localhost:3001"},s)', $true, "a published folder whose GeoGebra engine carries a default ws://localhost address is not a preview's"),
            @('notes\day-1.html', '<html><body><p>Connect to ws://localhost:8080 with <code>new WebSocket(''ws://localhost:8080'')</code>.</p></body></html>', $true, "a page that only mentions ws://localhost is not a preview's (#291)"),
            @('notes\day-1.html', "<html><body>Day 1$asWritten</body></html>", $false, "a page holding the client as Quartz writes it, behind a clean front page, is a preview's"),
            @('notes\DAY-2.HTML', $asWritten, $false, "a preview's page named DAY-2.HTML is a page all the same"),
            @('notes\day-2.htm', $asWritten, $false, "a preview's page named day-2.htm is a page all the same"),
            @('notes\Day-2.Htm', $asWritten, $false, "a preview's page named Day-2.Htm is a page all the same"),
            @('notes\day-2.txt', $asWritten, $true, "a file that is not a page (day-2.txt) is not read as one")
        )) {
            Reset-LiveReloadSite
            [IO.File]::WriteAllText((Join-Path $lr $c[0]), $c[1], $noBom)
            $case = Measure-Case { Check-Folder 'case' $lr }
            $clean = $case.Failures.Count -eq 0
            if ($asWritten -and $clean -eq $c[2] -and ($clean -or $case.Failures[0] -like 'case CONTAINS THE LIVE-RELOAD CLIENT*')) { Ok $c[3] } else { No "$($c[3]): $($case.Failures -join ' | ')" }
        }
        $WorkingFolder = Join-Path $st 'broken-folder'
        New-Item -ItemType Directory -Force -Path (Join-Path $WorkingFolder '.toolchain\contracts') | Out-Null
        [IO.File]::WriteAllText((Join-Path $WorkingFolder '.toolchain\contracts\app-rules.json'), "{}`n", $noBom)
        $case = Measure-Case { Check-Folder 'case' $lr }
        if (($case.Failures -join ' ') -like "*the rule for a preview's page could not be read*") { Ok "a working folder whose contract has no rule is a failure that says so, never a clean folder" }
        else { No "an unreadable rule: $($case.Failures -join ' | ')" }

        Hdr "Self-test - the deploy's questions, answered by question (#917)"
        if (@(Get-PromptRules 'Testing').Count -eq 0) { Ok "a working folder whose contract names no questions gives no rules, so Run-Launcher runs nothing" }
        else { No "a contract with no questions gave rules" }
        $WorkingFolder = Join-Path $st 'no-working-folder'
        $rules = @(Get-PromptRules 'Testing')
        foreach ($c in @(
            @('First time setup... what is your last name? (letters only): ', 'Testing', "the surname is typed at its question"),
            @("Please enter letters only for your last name (e.g., 'Quillfeather'): ", 'Testing', "the surname is typed again when it is asked again"),
            @('Enter Netlify site name [ada1o-s1-2026-testing]: ', '{ENTER}', "the site name takes its default"),
            @("Choose a different Netlify site name (or 'q' to cancel) [ada1o-s1-2026-testing-01]: ", '{ENTER}', "a site name already taken: the next question takes its suggested name"),
            @('Saved teacher last name for future deploys: ', '', "deploy.py's line about the saved surname is not a question, and nothing is typed at it"),
            @('Paste Netlify token: ', '', "a question about a token is never answered"),
            @('Share these files with anyone who has the address? [y/N]: ', '', "no other question is answered")
        )) {
            $reply = Get-PromptReply $rules $c[0]
            if ($reply -ceq $c[1]) { Ok $c[2] } else { No "$($c[2]): '$reply' would be typed" }
        }
        $WorkingFolder = $folderBefore

        Hdr "Self-test - a first publish's own sites, deleted by name only (#917, the mac's #712)"
        $fp = Join-Path $st 'first-publish'
        $script:Sentinel = Join-Path $fp 'sentinel.json'
        $netlifyRecord = Join-Path $fp '.netlify_sites\section1.json'; $cloudflareRecord = Join-Path $fp '.cloudflare_sites\section1.json'
        $script:FirstPublishState = @((Join-Path $fp 'profile.json'), $netlifyRecord, $cloudflareRecord)
        $siteId = '01234567-89ab-cdef-0123-456789abcdef'; $accountId = '0123456789abcdef0123456789abcdef'
        $surnameBefore = $script:Surname
        $mine = 'ics3u-s1-2026-vdabcdefgh'
        $deleteNetlify = "netlify https://api.netlify.com/api/v1/sites/$siteId"
        $deleteCloudflare = "cloudflare https://api.cloudflare.com/client/v4/accounts/$accountId/pages/projects/$mine"
        # Name of the site made, the hosts' answer, who puts things back, the
        # requests wanted, and what the report says.
        foreach ($c in @(
            @($mine, 204, 'this run', @($deleteNetlify, $deleteCloudflare), 'and DELETED (HTTP 204)', "both sites this run made are deleted, by their own ids, and nothing else is asked for"),
            @($mine, 204, 'the next run', @($deleteNetlify, $deleteCloudflare), 'and DELETED (HTTP 204)', "a killed run's sites are matched against ITS surname, kept in the sentinel"),
            @($mine, 403, 'this run', @($deleteNetlify, $deleteCloudflare), 'NOT deleted (HTTP 403) - delete it by hand', "a host that refuses is said, never taken as deleted"),
            @('ics3u-s1-2026-teacher', 204, 'this run', @(), 'its name does not carry the surname vdabcdefgh', "a site whose name does not carry the run's surname is never touched"),
            @($mine, 204, 'a sentinel with no surname', @(), 'left no surname to check it against', "with no surname to check against, nothing is deleted"),
            @("$mine/../own", 204, 'this run', @($deleteNetlify), 'NOT deleted (HTTP none)', "a Cloudflare name that is not a project's name sends nothing")
        )) {
            if (Test-Path -LiteralPath $fp) { Remove-Item -LiteralPath $fp -Recurse -Force }
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $netlifyRecord), (Split-Path -Parent $cloudflareRecord) | Out-Null
            [IO.File]::WriteAllText($netlifyRecord, '{"name": "own-testing", "id": "ffffffff-ffff-ffff-ffff-ffffffffffff"}', $noBom)
            [IO.File]::WriteAllText($cloudflareRecord, '{"name": "own-testing", "account_id": "ffffffffffffffffffffffffffffffff"}', $noBom)
            $script:HideRecord = @{}; $script:SitesMade = @(); $script:SitesReport = @(); $script:Asked = @()
            $script:Surname = 'vdabcdefgh'
            $problem = Hide-FirstPublishState
            [IO.File]::WriteAllText($netlifyRecord, "{`"name`": `"$($c[0])`", `"id`": `"$siteId`"}", $noBom)
            [IO.File]::WriteAllText($cloudflareRecord, "{`"name`": `"$($c[0])`", `"account_id`": `"$accountId`"}", $noBom)
            if ($c[2] -ne 'this run') { $script:HideRecord = @{}; $script:HideSurname = ''; $script:Surname = 'Testing' }
            if ($c[2] -eq 'a sentinel with no surname') { [IO.File]::WriteAllText($script:Sentinel, [IO.File]::ReadAllText($script:Sentinel).Replace('vdabcdefgh', ''), $noBom) }
            & {
                function Send-SiteDelete([string]$Kind, [string]$Url) { $script:Asked += "$Kind $Url"; return $c[1] }
                Complete-FirstPublish
                Complete-FirstPublish   # the finally's second call changes nothing
            }
            $ownBack = [IO.File]::ReadAllText($netlifyRecord).Contains('own-testing') -and [IO.File]::ReadAllText($cloudflareRecord).Contains('own-testing') -and -not (Test-Path -LiteralPath $script:Sentinel)
            if (-not $problem -and $ownBack -and ($script:Asked -join ' | ') -ceq ($c[3] -join ' | ') -and $script:SitesReport.Count -eq 2 -and ($script:SitesReport -join ' ').Contains($c[4])) { Ok $c[5] }
            else { No "$($c[5]): own records back $ownBack, asked: $($script:Asked -join ' | ') said: $($script:SitesReport -join ' | ') $problem" }
        }
        # The own records at their paths, and a sentinel that says nothing of
        # them (a kill before the first move): neither is taken for the test's.
        $ownNetlify = '{"name": "own-testing", "id": "ffffffff-ffff-ffff-ffff-ffffffffffff"}'
        $ownCloudflare = '{"name": "own-testing", "account_id": "ffffffffffffffffffffffffffffffff"}'
        [IO.File]::WriteAllText($netlifyRecord, $ownNetlify, $noBom)
        [IO.File]::WriteAllText($cloudflareRecord, $ownCloudflare, $noBom)
        [IO.File]::WriteAllText($script:Sentinel, '{"surname": "vdabcdefgh", "entries": []}', $noBom)
        $script:HideRecord = @{}; $script:SitesMade = @(); $script:SitesReport = @(); $script:Asked = @()
        & {
            function Send-SiteDelete([string]$Kind, [string]$Url) { $script:Asked += "$Kind $Url"; return 204 }
            Complete-FirstPublish
        }
        $bothThere = (Test-Path -LiteralPath $netlifyRecord) -and (Test-Path -LiteralPath $cloudflareRecord) -and [IO.File]::ReadAllText($netlifyRecord) -ceq $ownNetlify -and [IO.File]::ReadAllText($cloudflareRecord) -ceq $ownCloudflare
        if ($bothThere -and $script:Asked.Count -eq 0 -and $script:SitesReport.Count -eq 0) { Ok "a run killed before its first move: the section's own records stay, and nothing is asked for" }
        else { No "a run killed before its first move: own records there $bothThere, asked: $($script:Asked -join ' | ') said: $($script:SitesReport -join ' | ')" }
        # A hidden original a failed put-back left, and another first publish.
        $killed = '{"surname": "vdabcdefgh", "entries": []}'
        [IO.File]::WriteAllText("$cloudflareRecord.verify-deploy-hidden", $ownCloudflare, $noBom)
        [IO.File]::WriteAllText($cloudflareRecord, '{"name": "made-by-the-killed-run"}', $noBom)
        [IO.File]::WriteAllText($script:Sentinel, $killed, $noBom)
        $script:Surname = 'vdzzzzzzzz'
        $problem = Hide-FirstPublishState
        $untouched = [IO.File]::ReadAllText("$cloudflareRecord.verify-deploy-hidden") -ceq $ownCloudflare -and [IO.File]::ReadAllText($script:Sentinel) -ceq $killed -and (Test-Path -LiteralPath $netlifyRecord)
        if ("$problem" -like '*is still there from a run that was stopped*run this again*' -and $untouched) { Ok "a hidden original already there: a first publish is refused before anything moves" }
        else { No "a hidden original already there: untouched $untouched, said: $problem" }
        # Killed in section 1, which had no Netlify record; the next run is for
        # section 2: section 1 is put right all the same.
        Remove-Item -LiteralPath $fp -Recurse -Force
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $netlifyRecord), (Split-Path -Parent $cloudflareRecord) | Out-Null
        [IO.File]::WriteAllText($cloudflareRecord, $ownCloudflare, $noBom)
        $script:HideRecord = @{}; $script:SitesMade = @(); $script:SitesReport = @(); $script:Asked = @()
        $script:Surname = 'vdabcdefgh'
        $problem = Hide-FirstPublishState
        [IO.File]::WriteAllText($netlifyRecord, "{`"name`": `"$mine`", `"id`": `"$siteId`"}", $noBom)
        [IO.File]::WriteAllText($cloudflareRecord, "{`"name`": `"$mine`", `"account_id`": `"$accountId`"}", $noBom)
        $script:HideRecord = @{}; $script:HideSurname = ''; $script:Surname = 'Testing'
        $script:FirstPublishState = @((Join-Path $fp 'profile.json'), (Join-Path $fp '.netlify_sites\section2.json'), (Join-Path $fp '.cloudflare_sites\section2.json'))
        & {
            function Send-SiteDelete([string]$Kind, [string]$Url) { $script:Asked += "$Kind $Url"; return 204 }
            Complete-FirstPublish
        }
        $putRight = -not (Test-Path -LiteralPath $netlifyRecord) -and [IO.File]::ReadAllText($cloudflareRecord) -ceq $ownCloudflare -and -not (Test-Path -LiteralPath "$cloudflareRecord.verify-deploy-hidden") -and -not (Test-AnythingHidden)
        if (-not $problem -and $putRight -and $script:Asked.Count -eq 2 -and $script:Asked -contains $deleteNetlify -and $script:Asked -contains $deleteCloudflare) { Ok "a run killed in another section: that section's records are put right, and its two sites deleted" }
        else { No "a run killed in another section: put right $putRight, asked: $($script:Asked -join ' | ') $problem" }
        foreach ($c in @(@('C:\Users\someone\Desktop\Class Websites', $true), @('C:\Users\someone\OneDrive\Desktop\class websites\', $true), @('C:\Users\someone\Desktop\plantoir-deploy-verify', $false))) {
            if ((Test-TeachingFolder $c[0]) -eq $c[1]) { Ok "the teaching folder is refused, a test folder is not: $($c[0])" } else { No "the teaching folder's test is wrong about $($c[0])" }
        }
        # GitHub Pages (#669): the name, the account, and nothing else, is deleted.
        $accountBefore = $env:VERIFY_DEPLOY_GITHUB_ACCOUNT
        $testRepository = 'plantoir-pages-test-vdabcdefgh'
        foreach ($c in @(
            @($testRepository, 'test-account', 'Test-Account', "github https://api.github.com/repos/test-account/$testRepository", 'and DELETED (HTTP 204)', "a repository the run made on the test account is deleted"),
            @($mine, 'test-account', 'test-account', '', 'only a repository whose name begins plantoir-pages-test- may be deleted', "a repository of any other name is never deleted (ruling 302.1)"),
            @("$testRepository/../own", 'test-account', 'test-account', '', 'only a repository whose name begins plantoir-pages-test- may be deleted', "a name that is not a repository's name sends nothing"),
            @($testRepository, 'a-teacher', 'test-account', '', 'NOT deleted (HTTP none)', "a repository of another account is never deleted"),
            @($testRepository, 'test-account', '', '', 'NOT deleted (HTTP none)', "with no test account named, no repository is deleted")
        )) {
            $env:VERIFY_DEPLOY_GITHUB_ACCOUNT = $c[2]
            $script:Asked = @(); $script:SitesReport = @()
            $script:SitesMade = @(@{ Kind = 'github'; Name = $c[0]; Id = $c[1]; Surname = 'vdabcdefgh' })
            & {
                function Send-SiteDelete([string]$Kind, [string]$Url) { $script:Asked += "$Kind $Url"; return 204 }
                Remove-SitesMade
            }
            if (($script:Asked -join ' | ') -ceq $c[3] -and ($script:SitesReport -join ' ').Contains($c[4])) { Ok $c[5] }
            else { No "$($c[5]): asked: $($script:Asked -join ' | ') said: $($script:SitesReport -join ' | ')" }
        }
        foreach ($c in @(
            @($false, 'test-account', 'test-account', 'no GitHub token*', "no saved token: GitHub Pages is not deployed to"),
            @($true, '', 'test-account', 'VERIFY_DEPLOY_GITHUB_ACCOUNT does not name*', "no test account named: GitHub Pages is not deployed to"),
            @($true, 'test-account', '', 'GitHub did not say*', "GitHub does not say whose the token is: GitHub Pages is not deployed to"),
            @($true, 'test-account', 'a-teacher', 'the saved GitHub token is not the test account*', "another account's token: GitHub Pages is not deployed to"),
            @($true, 'Test-Account', 'test-account', '', "the test account's own token: GitHub Pages may be deployed to")
        )) {
            $env:VERIFY_DEPLOY_GITHUB_ACCOUNT = $c[1]
            $why = & {
                function Get-GitHubLogin { return $c[2] }
                Get-GitHubNotReady $c[0]
            }
            if ("$why" -like $c[3]) { Ok $c[4] } else { No "$($c[4]): said '$why'" }
        }
        $env:VERIFY_DEPLOY_GITHUB_ACCOUNT = $accountBefore
        $script:Surname = $surnameBefore
        $script:HideRecord = @{}; $script:HideSurname = ''; $script:SitesReport = @()

        # ---- the unit plans leg (#824): its real functions, a stand-in
        # launcher and a stand-in Cloudflare. The stop cases are those of
        # scripts/test_verify_deploy_stop.py. One line of <name>.txt is one
        # answer, <status>|<header: value;;...>|<body>, and the last one stays.
        $plansStub = @'
import base64, http.server, os, pathlib, sys, threading, time
portfile, folder = sys.argv[1], pathlib.Path(sys.argv[2])
seen, lock = {}, threading.Lock()
class Handler(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        name = self.path.strip("/").replace("/", "_")
        if name == "locked":
            good = self.headers.get("Authorization") == "Basic " + base64.b64encode(b"someone:a pass:word").decode()
            line = "200||" if good else "401||"
        else:
            line = "404||"
            for _ in range(20):
                try:
                    text = (folder / (name + ".txt")).read_text()
                except OSError:
                    text = ""
                if text.endswith("\n"):
                    lines = text.splitlines()
                    with lock:
                        n = seen.get((name, text), 0)
                        seen[(name, text)] = n + 1
                    line = lines[min(n, len(lines) - 1)]
                    break
                if not (folder / (name + ".txt")).exists():
                    break
                time.sleep(0.01)
        status, headers, body = line.split("|", 2)
        body = body.replace("\\r", "\r").replace("\\n", "\n").encode()
        self.send_response(int(status))
        for header in filter(None, headers.split(";;")):
            self.send_header(*header.split(": ", 1))
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)
    def log_message(self, *args):
        pass
server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler)
pathlib.Path(portfile + ".part").write_text(str(server.server_port))
os.replace(portfile + ".part", portfile)
server.serve_forever()
'@
        Hdr "Self-test - sharing unit plans (#824)"
        $plansFile = Join-Path $st 'plans.py'
        [IO.File]::WriteAllText($plansFile, ($plansStub -replace "`r`n", "`n"), $noBom)
        # A name no other stub uses: 'pport' is the pages stub's, and its file,
        # still there, was read as this one's before this one had started
        # (2026-12-27, the first run on the PC: 18 rows asked a dead port).
        $plansPort = Join-Path $st 'plans-port'
        $plansErrors = Join-Path $st 'plans-errors.txt'
        $answers = Join-Path $st 'answers'
        New-Item -ItemType Directory -Force -Path $answers | Out-Null
        Remove-Item -LiteralPath $plansPort -ErrorAction SilentlyContinue
        $script:StubProcess = Start-Process -FilePath $python -PassThru -WindowStyle Hidden -RedirectStandardError $plansErrors -ArgumentList ('-I "' + $plansFile + '" "' + $plansPort + '" "' + $answers + '"')
        foreach ($i in 1..100) { if ((Test-Path -LiteralPath $plansPort) -and (Get-Item -LiteralPath $plansPort).Length -gt 0) { break }; Start-Sleep -Milliseconds 100 }
        $port = if (Test-Path -LiteralPath $plansPort) { ([IO.File]::ReadAllText($plansPort)).Trim() } else { '' }
        $plansBase = "http://127.0.0.1:$port"
        # It must answer before any row asks it; if it does not, what was seen.
        foreach ($i in 1..10) {
            $first = Get-PlansAnswer -Url "$plansBase/locked"
            if ($first.Code -eq 401) { break }
            Start-Sleep -Milliseconds 200
        }
        if ($first.Code -eq 401) { Ok "the stand-in site answers (port $port)" }
        else {
            $words = 'a plain connection was accepted'
            $client = New-Object Net.Sockets.TcpClient
            try { $client.Connect('127.0.0.1', [int]$port) } catch { $words = $_.Exception.GetBaseException().Message } finally { $client.Close() }
            $alive = if ($script:StubProcess.HasExited) { "has ended, exit code $($script:StubProcess.ExitCode)" } else { "is running, pid $($script:StubProcess.Id)" }
            $printed = try { (@(Get-Content -LiteralPath $plansErrors -ErrorAction Stop) | Select-Object -Last 5) -join ' / ' } catch { $_.Exception.Message }
            No "the self-test's own stand-in site does not answer, so the failures below are not the check's: port '$port', answered $($first.Code) $($first.Why); connecting: $words; its Python $alive; it printed: $printed"
        }
        $script:PlansPauseMs = 20
        function Set-PlansStub([string]$Name, [string[]]$Lines) { [IO.File]::WriteAllText((Join-Path $answers "$Name.txt"), (($Lines -join "`n") + "`n"), $noBom) }
        # What the stand-in Cloudflare says, one text an ask, the last one stays.
        function Get-PlansApi([string]$Path, [string]$Method = 'GET') {
            $text = $script:ApiSays[[Math]::Min($script:ApiAsked, $script:ApiSays.Count - 1)]
            $script:ApiAsked++
            if ($text) { return ($text | ConvertFrom-Json) }
        }

        $locked = "$plansBase/locked"
        $codes = @((Get-PlansStatus $locked), (Get-PlansStatus $locked 'someone:wrong'), (Get-PlansStatus $locked 'someone:a pass:word')) -join ' '
        if ($codes -eq '401 401 200') { Ok "a password reaches the site, and only the right one opens it" } else { No "the password cases answered $codes, not 401 401 200" }
        $nobody = Get-PlansAnswer -Url 'http://127.0.0.1:1/'
        if ($nobody.Code -eq 0 -and $nobody.Why) { Ok "an address that does not answer is no status at all ($($nobody.Why))" } else { No "an address that does not answer said $($nobody.Code) $($nobody.Why)" }

        $closedApi = '{"result": {"deployment_configs": {"production": {"fail_open": false}, "preview": {"fail_open": false}}}}'
        $openApi = '{"result": {"deployment_configs": {"production": {"fail_open": false}, "preview": {"fail_open": true}}}}'
        $facts = @(
            @{ Name = 'robots.txt'; Fact = { Test-PlansRobotsTwoLines }; Late = @{ 'main_robots.txt' = '404||', '200||<html>', '200||User-agent: *\r\nDisallow: /\r\n' }; Never = @{ 'main_robots.txt' = , '200||User-agent: *\n' } },
            @{ Name = 'fail_open'; Fact = { Test-PlansFailClosed }; LateApi = '', $openApi, $closedApi; NeverApi = , $openApi },
            @{ Name = 'one deployment'; Fact = { Test-PlansOneDeployment }; LateApi = '', '{"result": [{"url": "a"}, {"url": "b"}]}', '{"result": [{"url": "a"}]}'; NeverApi = , '{"result": []}' }
        )
        $number = 0
        foreach ($fact in $facts) {
            foreach ($kind in 'Late', 'Never') {
                $number++
                $script:PlansUrl = "$plansBase/fact$number/main/"; $script:Measured = @()
                $script:ApiAsked = 0; $script:ApiSays = @($fact["${kind}Api"])
                if ($fact[$kind]) { foreach ($name in $fact[$kind].Keys) { Set-PlansStub "fact${number}_$name" @($fact[$kind][$name]) } }
                $so = Test-PlansFact 'it' $fact.Fact
                $said = $script:Measured -join ' | '
                if ($kind -eq 'Late') {
                    if ($so -eq $true -and $said -ceq 'unit plans, it: so at ask 3, not the first') { Ok "$($fact.Name), late twice: waited for, and counted" } else { No "$($fact.Name), late twice: $so, said: $said" }
                } elseif ($so -eq $false -and -not $said) { Ok "$($fact.Name), never so: still the failure" } else { No "$($fact.Name), never so: $so, said: $said" }
            }
        }

        # The header checks (#1173): the cases of HeaderChecksTests in
        # scripts/test_verify_deploy_stop.py. Missed is what the Result block
        # must say, one text a look; Looks is how many looks missed.
        $robots = @("open: X-Robots-Tag is sent", "open: no X-Robots-Tag", 'x-robots-tag', 'noindex, nofollow')
        $share = @("open: every answer carries the share's own id", "open: an answer without the share's own id", 'x-plantoir-share', '')
        $protected = @("protected: the 401 comes from the new share's deployment", "protected: the 401 does not carry the new share's id", 'x-plantoir-share', '!before')
        $new = '200|x-plantoir-share: new|'
        $bound = $script:PlansAsks
        $headers = @(
            @{ Name = 'X-Robots-Tag, there at once'; Check = $robots; Main = , '200|x-robots-tag: noindex, nofollow|'; Good = $true; Missed = @() },
            @{ Name = 'X-Robots-Tag, late twice'; Check = $robots; Main = '522||', '404||', '200|x-robots-tag: noindex, nofollow|'; Good = $true; Missed = "main/ answered 522 with x-robots-tag 'none'", "main/ answered 404 with x-robots-tag 'none'" },
            @{ Name = 'X-Robots-Tag, never sent'; Check = $robots; Main = , '200||'; Missed = , "main/ answered 200 with x-robots-tag 'none'" },
            @{ Name = 'X-Robots-Tag, another value'; Check = $robots; Main = , '200|x-robots-tag: noindex|'; Missed = , "main/ answered 200 with x-robots-tag 'noindex'" },
            @{ Name = "the share's own id, late twice"; Check = $share; Main = , $new; Missing = '404|x-plantoir-share: old|', '522||', '404|x-plantoir-share: new|'; Good = $true; Missed = "main/no-such-page answered 404 with x-plantoir-share 'old'", "main/no-such-page answered 522 with x-plantoir-share 'none'" },
            @{ Name = "the share's own id, on no answer"; Check = $share; Main = , '200||'; Missing = , '404||'; Missed = , "main/ answered 200 with x-plantoir-share 'none'" },
            @{ Name = "the share's own id, not on the front page"; Check = $share; Main = , '200||'; Missing = , '404|x-plantoir-share: new|'; Missed = , "main/ answered 200 with x-plantoir-share 'none'" },
            @{ Name = "the share's own id, not on a missing page"; Check = $share; Main = , $new; Missing = , '404||'; Missed = , "main/no-such-page answered 404 with x-plantoir-share 'none'" },
            @{ Name = "the share's own id, two answers from two shares"; Check = $share; Main = , $new; Missing = , '404|x-plantoir-share: other|'; Missed = , "main/no-such-page answered 404 with x-plantoir-share 'other'" },
            @{ Name = "the new share's id, late twice"; Check = $protected; Main = '401|x-plantoir-share: before|', '401||', '401|x-plantoir-share: new|'; Good = $true; Missed = "main/ answered 401 with x-plantoir-share 'before'", "main/ answered 401 with x-plantoir-share 'none'" },
            @{ Name = "the new share's id, always the old one"; Check = $protected; Main = , '401|x-plantoir-share: before|'; Missed = , "main/ answered 401 with x-plantoir-share 'before'" },
            @{ Name = "the new share's id, on no answer"; Check = $protected; Main = , '401||'; Missed = , "main/ answered 401 with x-plantoir-share 'none'" },
            @{ Name = 'an address that does not answer'; Check = $robots; Nobody = $true; Missed = , "http://127.0.0.1:1/ answered $($nobody.Why) with x-robots-tag 'none'" }
        )
        $number = 0
        foreach ($header in $headers) {
            $number++
            $words = $header.Check
            $addresses = @("$plansBase/header$number/main/")
            if ($header.Main) { Set-PlansStub "header${number}_main" @($header.Main) }
            if ($header.Missing) { Set-PlansStub "header${number}_main_no-such-page" @($header.Missing); $addresses += "$plansBase/header$number/main/no-such-page" }
            # Two looks only where nothing answers: Windows takes a while to say so.
            if ($header.Nobody) { $addresses = @('http://127.0.0.1:1/'); $script:PlansAsks = 2 }
            $script:Measured = @()
            $case = Measure-Case { Expect-PlansHeader $words[0] $words[1] $words[2] $words[3] $addresses }
            $looks = if ($header.Good) { @($header.Missed).Count } else { $script:PlansAsks }
            $script:PlansAsks = $bound
            $written = @($script:Measured).Count -eq $looks
            foreach ($at in 1..$looks) {
                if ($looks -eq 0) { break }
                $wanted = @($header.Missed)[[Math]::Min($at, @($header.Missed).Count) - 1]
                $line = [string]@($script:Measured)[$at - 1]
                if (-not $line.StartsWith("$($words[0]), look $at (#1173): ") -or -not $line.EndsWith($wanted)) { $written = $false }
            }
            $told = "$($case.Passes) ok line(s), failed: $($case.Failures -join ' | ') measured: $($script:Measured -join ' | ')"
            if ($header.Good) {
                if ($written -and $case.Passes -eq 1 -and $case.Failures.Count -eq 0) { Ok "$($header.Name): passes, and each look that missed is written down" } else { No "$($header.Name): $told" }
            } elseif ($written -and $case.Passes -eq 0 -and $case.Failures.Count -eq 1 -and $case.Failures[0].StartsWith("$($words[1]): ") -and $case.Failures[0].EndsWith(@($header.Missed)[0])) {
                Ok "$($header.Name): still the failure, and each look is written down"
            } else { No "$($header.Name): $told" }
        }
        $script:Measured = @()

        # What the leg cuts from deploy.ps1. The class moved into a function
        # once (#1129) and was no longer found, so this is asked with no account.
        foreach ($kind in 'as it is', 'without its class') {
            $WorkingFolder = $st; $Course = 'ics3u'
            $script:PlansTarget = ''
            $launcher = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'deploy.ps1'))
            if ($kind -eq 'as it is') {
                $found = Initialize-Plans
                if ($found -eq $true -and $script:PlansTarget -cmatch '^Plantoir unit plan/[0-9a-f]{8}/ICS3U$' -and
                    $launcher.Contains('$PLAN_CRED_TARGET = ''Plantoir unit plan/{0}/{1}'' -f $WORKDIR_ID, $COURSE_CODE')) { Ok "deploy.ps1's way to keep a password and to name a folder are found in it" }
                else { No "deploy.ps1's way to keep a password or to name a folder was not found in it: $found, $($script:PlansTarget)" }
            } else {
                $other = Join-Path $st 'deploy-without.ps1'
                [IO.File]::WriteAllText($other, $launcher.Replace('$CredCs = @', '$Moved = @'), $noBom)
                if ((Initialize-Plans $other) -eq $false) { Ok "a deploy.ps1 without its Credential Manager class: said, not guessed at" } else { No "a deploy.ps1 without its Credential Manager class was taken as good" }
            }
        }
        $script:PlansAccount = ''

        # A Credential Manager that fails is not one that keeps nothing.
        $words = @(foreach ($given in 0, 1, -1) { Get-PlansCredential { $given } }) -join ', '
        if ($words -ceq 'none, kept, no answer') { Ok "Credential Manager's three answers: nothing kept, one kept, and no answer, which is never 'nothing kept'" }
        else { No "Credential Manager's three answers were read as: $words" }

        # The Result block's last line, and what it does to the exit code.
        $legBefore = $script:PlansLeg
        foreach ($leg in @(@{ Says = 'RAN'; Want = $true; Line = 'SHARING LEG: RAN' }, @{ Says = 'DID NOT RUN (a reason)'; Want = $false; Line = 'SHARING LEG: DID NOT RUN (a reason), so this run is not a pass' })) {
            $script:PlansLeg = $leg.Says
            $said = @(Write-PlansLeg 6>&1)
            $line = ([string]$said[0]).Trim()
            if ($said.Count -eq 2 -and $line -ceq $leg.Line -and $said[1] -eq $leg.Want) { Ok "the last line for a leg that $($leg.Says): '$line'" }
            else { No "the last line for a leg that $($leg.Says): $($said -join ' | ')" }
        }
        $script:PlansLeg = $legBefore

        # One line of $script:Presses per press: exit, word, main, copy, stillOpen.
        function Invoke-PlansShare([string]$Log, [string[]]$Flags = @()) {
            $code, $word, $main, $copy, $open = $script:Presses[$script:Pressed] -split ' '
            $script:Pressed++
            Start-Sleep -Milliseconds 400
            $later = if ($code -eq '0' -and $script:Later) { @($script:Later) } else { @() }
            Set-PlansStub "$($script:StopCase)_copy" @("$copy||")
            Set-PlansStub "$($script:StopCase)_main" (@("$main||") + $later)
            if ($code -eq '0') { if (-not $script:KeepsMarker) { Remove-Item -LiteralPath $script:PlansMarker -Force } }
            else {
                $list = if ($open -eq 'copy') { ', "stillOpen": ["' + $script:PlansUrl.Replace('/main/', '/copy/') + '"]' } else { '' }
                [IO.File]::WriteAllText($script:PlansMarker, '{"state": "' + $script:StateAfter + '"' + $list + '}', $noBom)
            }
            Start-Sleep -Milliseconds 200
            return @{ ExitCode = [int]$code; Log = "PLANTOIR_PLAN_STOPPED: ICS3U 2099 $($script:PlansUrl) $word`r`n" }
        }
        $still = '1 unconfirmed 522 200 copy'
        $stops = @(
            @{ Name = 'a stop that closes at once'; Presses = @('0 deleted 522 404 none'); Fails = '' },
            @{ Name = 'an unconfirmed stop that was true, then Try Again'; Presses = @($still, '0 alreadyGone 522 522 none'); Fails = '' },
            @{ Name = 'still opens, though the check saw it closed'; Presses = @('1 unconfirmed 522 522 copy'); CopyBefore = 522; Fails = '*still opens, and this check had not seen it open*' },
            @{ Name = 'could not check'; Presses = @('1 unconfirmed 522 522 none'); Fails = 'Stop Sharing could not check*' },
            @{ Name = 'plans that never close'; Presses = @($still, $still, $still, $still); Fails = 'the plans were still open after Stop Sharing and 3 Try Agains' },
            @{ Name = 'a refused stop'; Presses = @('1 failed 522 522 none'); Fails = 'Stop Sharing failed*' },
            @{ Name = 'stopped while a copy still opens'; Presses = @('0 deleted 522 200 none'); Fails = 'Stop Sharing said stopped while an address still answered with the plans*' },
            @{ Name = 'an address that opens again after stopped'; Presses = @('0 deleted 522 404 none'); Later = (@('522||') * 24) + @('401||', '522||'); Fails = '*answered with the plans again*' },
            @{ Name = 'unconfirmed, and the marker does not say stopping'; Presses = @($still); StateAfter = 'shared'; Fails = '*did not keep the year''s marker as stopping' },
            @{ Name = 'stopped, and the marker left behind'; Presses = @('0 deleted 522 404 none'); KeepsMarker = $true; Fails = 'Stop Sharing said stopped and left the year''s marker' },
            @{ Name = 'no copy listed'; Presses = @('0 deleted 522 404 none'); Listed = '{"result": []}'; Fails = 'Cloudflare listed no copy of the plans*' }
        )
        $script:PlansMarker = Join-Path $st 'plans-2099.json'
        $script:PlansName = 'plans'
        $number = 0
        foreach ($stop in $stops) {
            $number++
            $script:StopCase = "stop$number"; $script:Pressed = 0; $script:Presses = $stop.Presses; $script:Later = $stop.Later
            $script:KeepsMarker = [bool]$stop.KeepsMarker; $script:StateAfter = if ($stop.StateAfter) { $stop.StateAfter } else { 'stopping' }
            $script:PlansUrl = "$plansBase/stop$number/main/"
            $script:ApiAsked = 0; $script:ApiSays = @($(if ($stop.Listed) { $stop.Listed } else { '{"result": [{"url": "' + "$plansBase/stop$number/copy" + '"}]}' }))
            Set-PlansStub "stop${number}_main" @('200||')
            Set-PlansStub "stop${number}_copy" @("$(if ($stop.CopyBefore) { $stop.CopyBefore } else { 200 })||")
            [IO.File]::WriteAllText($script:PlansMarker, '{"state": "shared"}', $noBom)
            $case = Measure-Case { Invoke-PlansStopLeg }
            $said = $case.Failures -join ' | '
            if ($stop.Fails) {
                if (@($case.Failures | Where-Object { $_ -like $stop.Fails }).Count -gt 0) { Ok "$($stop.Name): fails, and says so" } else { No "$($stop.Name): did not fail as it should, failed: $said" }
            } elseif ($case.Failures.Count -eq 0 -and $script:Pressed -eq $stop.Presses.Count) { Ok "$($stop.Name): passes" }
            else { No "$($stop.Name): $($script:Pressed) press(es), failed: $said" }
        }

        # What the leg borrows, put back: a planning folder and a marker of the
        # course's own, by this run and by the run after one killed outright;
        # and a course that had neither.
        $script:ApiSays = @('{"success": true}'); $script:ApiAsked = 0
        foreach ($kind in 'the same run', 'the next run', 'a course with none') {
            $borrowed = Join-Path $st ("borrow-" + $kind.Replace(' ', '-'))
            $script:PlansDir = Join-Path $borrowed '.internal\planning'
            $script:PlansMarker = Join-Path $borrowed '.cloudflare_sites\plans-2099.json'
            $script:PlansSentinel = Join-Path $borrowed 'sentinel.json'
            New-Item -ItemType Directory -Force -Path $borrowed | Out-Null
            $own = $kind -ne 'a course with none'
            if ($own) {
                New-Item -ItemType Directory -Force -Path $script:PlansDir, (Split-Path -Parent $script:PlansMarker) | Out-Null
                [IO.File]::WriteAllText((Join-Path $script:PlansDir 'own.txt'), 'own', $noBom)
                [IO.File]::WriteAllText($script:PlansMarker, '{"name": "own"}', $noBom)
            }
            Hide-PlansState
            New-Item -ItemType Directory -Force -Path $script:PlansDir, (Split-Path -Parent $script:PlansMarker) | Out-Null
            [IO.File]::WriteAllText((Join-Path $script:PlansDir 'borrowed.txt'), 'x', $noBom)
            [IO.File]::WriteAllText($script:PlansMarker, '{"name": "ics3u-plans-2099-x"}', $noBom)
            if ($kind -eq 'the next run') { $script:PlansState = $null }
            $script:Measured = @()
            Restore-PlansState
            $back = if ($own) {
                (Test-Path -LiteralPath (Join-Path $script:PlansDir 'own.txt')) -and -not (Test-Path -LiteralPath (Join-Path $script:PlansDir 'borrowed.txt')) -and
                    [IO.File]::ReadAllText($script:PlansMarker) -ceq '{"name": "own"}'
            } else { @(Get-ChildItem -LiteralPath $borrowed -Force).Count -eq 0 }
            if ($back -and -not (Test-Path -LiteralPath $script:PlansSentinel) -and ($script:Measured -join '') -like '*ics3u-plans-2099-x: left by the leg, and DELETED') { Ok "put back by ${kind}: everything the leg borrowed, and its own site deleted" }
            else { No "put back by ${kind}: not as it was ($($script:Measured -join ' | '))" }
        }
        $script:Measured = @()
        Stop-Stub
    } finally {
        Stop-PlansWatch
        Stop-Stub
        Remove-Item -LiteralPath $st -Recurse -Force -ErrorAction SilentlyContinue
    }

    Hdr "Result"
    Write-Host "  $($script:Pass) passed, $($script:Fail) failed, $($script:Skip) skipped"
    if ($script:Fail -gt 0) {
        Write-Host "  Failures:" -ForegroundColor Red
        foreach ($f in $script:Failures) { Write-Host "    - $f" -ForegroundColor Red }
        exit 1
    }
    exit 0
}
if ($SelfTest) { Invoke-SelfTest }
if ($RenderedHere -and $FirstPublish) {
    Write-Host "-RenderedHere reaches no publishing host, so it cannot go with -FirstPublish." -ForegroundColor Red
    exit 1
}

if (Test-TeachingFolder $WorkingFolder) {
    Write-Host "$WorkingFolder is the teaching folder (Class Websites); run this against a test folder." -ForegroundColor Red
    exit 1
}

# ------------------------------------------------------------------ preflight
Hdr "Preflight - refuse clearly rather than half-running"

$config = Join-Path $WorkingFolder "courses\$Course\course_config.json"
if (-not (Test-Path $config)) {
    Write-Host "No course at $config" -ForegroundColor Red
    Write-Host "Point -WorkingFolder at a working folder that has one." -ForegroundColor Red
    exit 1
}
Ok "course found: $Course section $Section in $WorkingFolder"

# The course's own settings are restored on every exit path, including Ctrl+C.
$originalConfig = Get-Content -LiteralPath $config -Raw -Encoding UTF8
$work = Join-Path ([IO.Path]::GetTempPath()) ("plantoir-deploy-verify-" + [Guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Force -Path $work | Out-Null
$folderTarget = Join-Path $work "published"

# ------------------------------------------- the runtime the launchers build with
# REQUIRED, and defaulted to this checkout's own (#630). With no
# PLANTOIR_RUNTIME the launchers fall back to the INSTALLED app's runtime,
# which is whatever release was installed last: at the 1.8.5 cut that one had
# no vendor\pyodide, so every engine check failed and read as a product
# failure. A teacher never meets this - the app sets its own runtime - so this
# is the harness's to get right. Exported so PtyDriver, cmd and the launcher
# all inherit it.
if (-not $env:PLANTOIR_RUNTIME) {
    $env:PLANTOIR_RUNTIME = Join-Path $PSScriptRoot "windows-app\Vendor\runtime"
    $runtimeSaid = "defaulted to this checkout's"
} else { $runtimeSaid = "from PLANTOIR_RUNTIME" }
$script:Runtime = $env:PLANTOIR_RUNTIME
if (-not (Test-Path (Join-Path $script:Runtime 'manifest.json')) -or -not (Test-Path (Join-Path $script:Runtime 'vendor\pyodide'))) {
    Write-Host "The runtime at $($script:Runtime) has no manifest.json or no vendor\pyodide." -ForegroundColor Red
    Write-Host "Run windows-app\Vendor\fetch-runtime.ps1, or set PLANTOIR_RUNTIME to a runtime that has them." -ForegroundColor Red
    exit 1
}
$script:RuntimePython = Join-Path $script:Runtime 'python\python.exe'
Ok "runtime ($runtimeSaid): $($script:Runtime)"
# A run killed outright may have left the rendered check's pages in the course:
# taken out before the settings kept to put back are read, or they would be
# "put back" with the pages' folder still shared.
if (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $config) 'Rendered Check\.plantoir-rendered-check')) {
    Remove-RenderedPages
    $originalConfig = Get-Content -LiteralPath $config -Raw -Encoding UTF8
    Ok "a run before this one was stopped half way: the rendered check's pages it had planted were taken out first"
}
# The rendered check's browsers (#893): the pinned driver and WebKit, fetched
# once into a development cache, and Edge, which comes with Windows.
$script:RenderedNode = Join-Path $script:Runtime 'node\node.exe'
$script:RenderedChecker = @($script:RenderedNode, (Join-Path $PSScriptRoot 'browser-checks\rendered_features.mjs'))
$script:RenderedEdge = Find-Edge
if ($script:RenderedEdge) { Ok "Edge is here for the rendered check, version $((Get-Item -LiteralPath $script:RenderedEdge).VersionInfo.ProductVersion)" }
else { No "Edge was not found on this PC, and the rendered check requires it (set PLANTOIR_CHROME to its msedge.exe)" }
& (Join-Path $PSScriptRoot 'browser-checks\fetch-browsers.ps1') -Runtime $script:Runtime
switch ($LASTEXITCODE) {
    0 { Ok "Playwright's pinned driver and WebKit are here for the rendered check" }
    3 { Skipped "Playwright's WebKit is not on this PC, so the rendered check runs in Edge only" }
    default { No "Playwright's pinned driver could not be fetched, so no browser can be driven" }
}
# The Python every Netlify publish and deploy.py's Cloudflare calls run on,
# and the OpenSSL under them (#764: 3.11.9 carried 3.0.13 unnoticed). Recorded,
# not judged: fetch-runtime.ps1 and the app's build refuse the wrong one.
$pythonSaid = (& $script:RuntimePython -I -c "import ssl, sys; print(sys.version.split()[0] + ', ' + ssl.OPENSSL_VERSION)" 2>&1 | Out-String).Trim()
$script:Measured += "the runtime's Python and the OpenSSL its deploy requests use: $pythonSaid"
# Which of the variables that make wrangler 4.108+ delegate a NEW project to
# Workers this run hands it (names only): the evidence that Check-NoDelegation
# was asked under the trigger, not around it (#719).
$agentVariables = @(@('CLAUDECODE', 'AI_AGENT', 'CODEX_THREAD_ID', 'GEMINI_CLI') | Where-Object { [Environment]::GetEnvironmentVariable($_) })
$script:Measured += "the agent variables wrangler's Workers delegation looks for, set in this run's environment: $(if ($agentVariables.Count -gt 0) { $agentVariables -join ', ' } else { 'none' })"

# Anything else that might rewrite this folder's .toolchain while the run is
# using it. A WARNING, not a refusal: a running Plantoir or plantoir-mcp
# usually serves a different working folder (the director's session runs
# one), and only a person can say which.
$others = @(Get-Process -Name Plantoir, plantoir-mcp -ErrorAction SilentlyContinue)
foreach ($other in $others) {
    $path = try { $other.Path } catch { "" }
    Write-Host "  [warn] $($other.ProcessName) is running (pid $($other.Id)$(if ($path) { ", $path" })). If it serves $WorkingFolder it can rewrite .toolchain under this run." -ForegroundColor Yellow
}

# ------------------------------------- the recipe the launchers run, mirrored
# The checks below read THIS checkout's contracts/, so the launchers must run
# THIS checkout's recipe (#630). They run whatever the folder's .toolchain\
# last received, and nothing refreshes it but the app: at the 1.8.5 cut the
# mirror dated from a week before, 79 files under scripts\ differed, and a run
# gave 59 passed, 89 failed - against a product that was fine.
#
# MIRRORED rather than refused, because mirroring is exactly what the app does
# to a folder it touches (ToolchainMirror.RefreshLaunchers/RefreshToolchain),
# and a refusal would only hand the person running this the robocopy remedy
# every time. A TRUE mirror, as ToolchainMirror.SyncDirectory is: a file the
# checkout no longer has is deleted, or a removed script would go on running.
# From the WORKING TREE, not `git archive HEAD` (the screenshot harness's
# choice): the checks read the working tree's contracts, so a HEAD recipe
# would recreate the mismatch this exists to remove. Which tree it was is
# printed in the Result block.
$script:RecipeRootFiles = @('Dockerfile', 'setup.sh', 'preview.sh', 'deploy.sh',
                            'setup.bat', 'preview.bat', 'deploy.bat', 'setup.ps1', 'preview.ps1', 'deploy.ps1')
$script:Launchers = @('setup.ps1', 'preview.ps1', 'deploy.ps1', 'setup.bat', 'preview.bat', 'deploy.bat')
$script:MirrorChanged = @()
function Sync-RecipeFile([string]$Source, [string]$Destination) {
    $src = Get-Item -LiteralPath $Source
    $dst = Get-Item -LiteralPath $Destination -ErrorAction SilentlyContinue
    if ($dst -and $dst.Length -eq $src.Length) {
        if ([Math]::Abs(($src.LastWriteTimeUtc - $dst.LastWriteTimeUtc).TotalSeconds) -lt 0.002) { return }
        if ((Get-FileHash -LiteralPath $Source).Hash -eq (Get-FileHash -LiteralPath $Destination).Hash) {
            $dst.LastWriteTimeUtc = $src.LastWriteTimeUtc
            return
        }
    }
    $folder = Split-Path -Parent $Destination
    if (-not (Test-Path -LiteralPath $folder)) { New-Item -ItemType Directory -Force -Path $folder | Out-Null }
    Copy-Item -LiteralPath $Source -Destination $Destination -Force
    (Get-Item -LiteralPath $Destination).LastWriteTimeUtc = $src.LastWriteTimeUtc
    $script:MirrorChanged += $Destination.Substring($WorkingFolder.TrimEnd('\').Length + 1)
}
function Sync-RecipeFolder([string]$Source, [string]$Destination) {
    $wanted = @{}
    foreach ($file in Get-ChildItem -LiteralPath $Source -Recurse -File -Force) {
        $relative = $file.FullName.Substring($Source.Length + 1)
        # Python's caches are made by running the tests; the app bundles none.
        if ($relative -match '(^|\\)__pycache__\\' -or $relative -like '*.pyc') { continue }
        $wanted[$relative.ToLowerInvariant()] = $true
        Sync-RecipeFile $file.FullName (Join-Path $Destination $relative)
    }
    if (Test-Path -LiteralPath $Destination) {
        foreach ($file in Get-ChildItem -LiteralPath $Destination -Recurse -File -Force) {
            $relative = $file.FullName.Substring($Destination.Length + 1)
            if ($wanted.ContainsKey($relative.ToLowerInvariant())) { continue }
            # The launchers run Python FROM .toolchain, so it makes caches of
            # its own there. Deleting them would count as a change on every
            # run and force a --full-rebuild each time (measured: the second
            # run "mirrored" 22 files, every one a .pyc).
            if ($relative -match '(^|\\)__pycache__\\' -or $relative -like '*.pyc') { continue }
            Remove-Item -LiteralPath $file.FullName -Force
            $script:MirrorChanged += "$($Destination.Substring($WorkingFolder.TrimEnd('\').Length + 1))\$relative (deleted)"
        }
    }
}
try {
    $toolchainRoot = Join-Path $WorkingFolder ".toolchain"
    foreach ($name in $script:Launchers) { Sync-RecipeFile (Join-Path $PSScriptRoot $name) (Join-Path $WorkingFolder $name) }
    foreach ($name in $script:RecipeRootFiles) { Sync-RecipeFile (Join-Path $PSScriptRoot $name) (Join-Path $toolchainRoot $name) }
    $recipeFolders = (Get-Content -LiteralPath (Join-Path $PSScriptRoot "contracts\toolchain.json") -Raw -Encoding UTF8 | ConvertFrom-Json).recipeFolders.folders
    foreach ($folder in $recipeFolders) { Sync-RecipeFolder (Join-Path $PSScriptRoot $folder) (Join-Path $toolchainRoot $folder) }
} catch {
    Write-Host "The recipe could not be mirrored into $WorkingFolder : $($_.Exception.Message)" -ForegroundColor Red
    Write-Host "Refusing to run: the checks would judge this checkout against whatever the folder had before." -ForegroundColor Red
    exit 1
}
if ($script:MirrorChanged.Count -eq 0) { Ok "the folder already runs this checkout's recipe (launchers and .toolchain, nothing differed)" }
else {
    Ok "mirrored this checkout's recipe into the folder: $($script:MirrorChanged.Count) file(s) changed, the first: $((@($script:MirrorChanged) | Select-Object -First 5) -join ', ')"
}
$script:Commit = (& git -C $PSScriptRoot rev-parse --short HEAD 2>$null)
$script:Dirty = @(& git -C $PSScriptRoot status --porcelain 2>$null).Count

# ------------------------------------------------- a FIRST publish (#123, #623)
# What a first publish reads, moved aside so deploy.py asks for a surname and
# names new sites: the saved surname (and its pre-.internal location), the
# section's Netlify record (and its legacy per-section one) and its
# Cloudflare record.
#
# THE ORIGINALS ARE NEVER DELETED, only renamed to <path>.verify-deploy-hidden,
# and the sentinel records, path by path and AFTER each step, whether that
# path's original was hidden or absent. Restoring deletes what is at a path
# only when its original is safe beside it (hidden) or there never was one
# (absent): then it is a record deploy.py wrote for the test's site. Anything
# else - a move that failed, a kill between a move and the sentinel - is left
# alone, and a hidden original is always moved back. So a run killed half way
# is put right by the NEXT run's preflight, and no failure on the way can cost
# the course its real records. (The first version wrote every path into the
# sentinel before moving anything and then deleted whatever stood at each: a
# move that failed would have deleted the real record. Opus review.)
$script:FirstPublishState = @(
    (Join-Path $WorkingFolder "courses\.internal\profile.json"),
    (Join-Path $WorkingFolder "courses\_secrets\profile.json"),
    (Join-Path $WorkingFolder "courses\$Course\.netlify_sites\section$Section.json"),
    (Join-Path $WorkingFolder "courses\$Course\.cloudflare_sites\section$Section.json"),
    (Join-Path $WorkingFolder "courses\$Course\.github_sites\section$Section.json"),
    (Join-Path $WorkingFolder "courses\$Course\.github_sites\section$Section.address.json"),
    (Join-Path $WorkingFolder "courses\$Course\section$Section\.netlify_site.json")
)
$script:Sentinel = Join-Path $WorkingFolder "courses\.verify-deploy-first-publish.json"
if (-not $RenderedHere -and (Test-AnythingHidden)) {
    Complete-FirstPublish
    foreach ($line in $script:SitesReport) { Write-Host "    $line" }
    if (Test-AnythingHidden) {
        Write-Host "A FIRST-publish run before this one was stopped half way, and the section's own records could not all be put back." -ForegroundColor Red
        Write-Host "Nothing was published. Close whatever is using the file named above, then run this again." -ForegroundColor Red
        exit 1
    }
    Ok "a FIRST-publish run before this one was stopped half way: its surname and site records were put back first"
    $script:SitesReport = @()
}
$script:Surname = 'Testing'
if ($FirstPublish) {
    $letters = 'abcdefghijklmnopqrstuvwxyz'.ToCharArray()
    $script:Surname = 'vd' + (-join (1..8 | ForEach-Object { $letters | Get-Random }))
}

# A page of runnable code and a formula (#455, #494, #583), borrowed into the
# section so every destination carries the Python engine, the site's own
# KaTeX and the isolation headers; removed on EVERY exit path (the finally at
# the bottom). The same page as verify-deploy.sh's, Swift fence included:
# since v1.8.6 (#570) Windows compiles Swift too, so the preview gets Swift
# ready on this PC the way a teacher's first Swift preview does (the product
# path, preview.ps1 -> swift_windows_fetch.py: about 2.3 GB the first time,
# nothing after) and every site must carry the page's compiled program.
$runnerPage = Join-Path $WorkingFolder "courses\$Course\section$Section\Runner Deploy Check.md"
$runnerPageText = @'
---
title: Runner Deploy Check
codeRunner: true
---
A page of runnable code borrowed by verify-deploy.ps1 (plantoir-runner-deploy-7f3a), and a formula: $\frac{a}{b} = c^2$.

```python run stdin
name = input("Name? ")
print("Hello,", name)
```

```swift run
print("What is your name?")
let name = readLine() ?? ""
print("Hello, \(name)!")
```
'@
function Remove-RunnerPage {
    if (Test-Path -LiteralPath $runnerPage) {
        Remove-Item -LiteralPath $runnerPage -Force -ErrorAction SilentlyContinue
        Write-Host "  took the borrowed page of runnable code away" -ForegroundColor DarkGray
    }
}

# UTF-8 with NO byte-order mark, always. Windows PowerShell 5.1's
# `-Encoding UTF8` writes a BOM, and `build_site.py` reads course_config.json
# as plain utf-8 and dies on it: "Unexpected UTF-8 BOM (decode using
# utf-8-sig)". Every publish in the first run of this script failed that way,
# and the failure looked exactly like a broken product rather than a broken
# test. The app itself never writes the file this way; only a script would.
$script:NoBom = New-Object System.Text.UTF8Encoding($false)
function Write-Utf8NoBom([string]$path, [string]$text) {
    [IO.File]::WriteAllText($path, $text, $script:NoBom)
}

function Restore-Config {
    if ($originalConfig) { Write-Utf8NoBom $config $originalConfig }
}

# The #749 step edits one stylesheet in the folder's .toolchain to stand for a
# new version of Plantoir; this puts it back byte for byte on every exit path.
$script:StyleEdited = $null
$script:StyleOriginal = $null
function Restore-Stylesheet {
    if ($script:StyleEdited -and $null -ne $script:StyleOriginal) {
        try { [IO.File]::WriteAllBytes($script:StyleEdited, $script:StyleOriginal) } catch { }
        $script:StyleEdited = $null
    }
}

# Kill a process AND ITS CHILDREN.
#
# `$process.Kill($true)` is what this used to call, and under Windows
# PowerShell 5.1 it does not exist: System.Diagnostics.Process there offers
# only `Kill()` â€” the boolean overload is .NET Core 3 and later. The call threw
# and an empty catch swallowed it, so a timed-out launcher was never stopped at
# all. Two runs of this script left a powershell.exe and its python.exe child
# sitting at a prompt for forty-five minutes because of it.
#
# `Kill()` alone would not be enough either: it ends the shell and leaves the
# Python and node underneath it running, which is the very orphaning this
# repository's stop-preview work is about. taskkill /T walks the tree.
function Stop-Tree([int]$processId) {
    try { & taskkill.exe /PID $processId /T /F *> $null } catch { }
}

# The preview launched below, so it can be stopped on EVERY exit path.
$script:PreviewProcess = $null
function Stop-AnyPreview {
    if ($script:PreviewProcess -and -not $script:PreviewProcess.HasExited) {
        Stop-Tree $script:PreviewProcess.Id
    }
    # And the section's own processes, through the launcher's own stop mode -
    # the same sweep the app uses, so a run that dies early does not leave a
    # preview serving for the next one to trip over.
    try {
        & cmd.exe /c "cd /d `"$WorkingFolder`" && .\preview.bat $Course $Section --stop" *> $null
    } catch { }
}

# Credentials decide what can be exercised. Read through the same Credential
# Manager target names deploy.ps1 uses, and never printed.
function Has-Credential([string]$target) {
    $listed = cmdkey /list:$target 2>&1 | Out-String
    return -not ($listed -match 'NONE' -or $listed -match 'Cannot find')
}
$haveNetlify = Has-Credential 'containerized-quartz-netlify'
$haveCloudflare = (Has-Credential 'containerized-quartz-cloudflare') -and (Has-Credential 'containerized-quartz-cloudflare-account')
if ($haveNetlify) { Ok "Netlify credentials present" } else { Skipped "no Netlify credentials - those cases will be skipped, and the rendered check fails Netlify as not reached (#597)" }
if ($haveCloudflare) { Ok "Cloudflare credentials present" } else { Skipped "no Cloudflare credentials - those cases will be skipped, and the rendered check fails Cloudflare as not reached (#597)" }
$githubNotReady = if ($RenderedHere) { 'not asked for -RenderedHere' } else { Get-GitHubNotReady (Has-Credential 'containerized-quartz-github') }
if (-not $githubNotReady) { Ok "GitHub token present, and it is the test account's" } else { Skipped "GitHub Pages cases will be skipped, and the rendered check fails GitHub Pages as not reached (#669): $githubNotReady" }

# The unit plans leg's names, and what a run killed half way through it left.
$plansReady = $false
# Never by -RenderedHere: putting it back can delete the leg's own site.
if ($haveCloudflare -and -not $RenderedHere) {
    $plansReady = Initialize-Plans
    if ($plansReady -and (Test-Path -LiteralPath $script:PlansSentinel)) {
        Restore-PlansState
        Ok "a run before this one was stopped half way through sharing unit plans: what it borrowed was put back first"
    }
}

# PtyDriver, which is what answers the launcher's questions.
#
# BUILT HERE rather than assumed present: it is a project in the solution and
# nothing else in this script would notice a stale or missing binary. A build
# failure is a FAILURE and not a skip - a harness that quietly stops answering
# prompts is a harness that silently goes back to the thing this replaced,
# which took every default in silence and covered the first-publish path with
# nothing at all.
$ptyProject = Join-Path $PSScriptRoot "windows-app\PtyDriver\PtyDriver.csproj"
$ptyBuild = & dotnet build $ptyProject -c Debug --nologo 2>&1 | Out-String
$script:PtyDriver = Join-Path $PSScriptRoot "windows-app\PtyDriver\bin\Debug\net9.0\PtyDriver.exe"
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $script:PtyDriver)) {
    Write-Host $ptyBuild -ForegroundColor DarkGray
    Write-Host "PtyDriver could not be built, and it is what answers the launcher's questions." -ForegroundColor Red
    Write-Host "Refusing to run: without it every prompt would go unanswered and the run would hang." -ForegroundColor Red
    exit 1
}
Ok "PtyDriver built - the launcher's questions will be answered by prompt text"

# ------------------------------------------------------------------- helpers
function Set-Destination {
    param([string]$Primary, [string]$FolderPath = "", [string]$AdditionalJson = "")
    $json = Get-Content -LiteralPath $config -Raw -Encoding UTF8 | ConvertFrom-Json
    $json.deploy_target = $Primary
    if ($json.PSObject.Properties.Name -contains 'deploy_folder_path') { $json.deploy_folder_path = $FolderPath }
    else { $json | Add-Member -NotePropertyName deploy_folder_path -NotePropertyValue $FolderPath }
    if ($AdditionalJson) {
        # Unwrapped into a plain array: Windows PowerShell 5.1 hands the
        # parsed array over wrapped, and ConvertTo-Json then writes it as
        # {"value":[...],"Count":1} - which nothing read while every call here
        # named its destination, and which a no-flag deploy (#739) reads,
        # correctly, as no additional destinations at all.
        $extras = [object[]]@((ConvertFrom-Json $AdditionalJson) | ForEach-Object { $_ })
        $json | Add-Member -NotePropertyName additional_deploy_targets -NotePropertyValue $extras -Force
    } elseif ($json.PSObject.Properties.Name -contains 'additional_deploy_targets') {
        $json.PSObject.Properties.Remove('additional_deploy_targets')
    }
    Write-Utf8NoBom $config ($json | ConvertTo-Json -Depth 30)
}


# Every prompt this harness is willing to answer, and what it answers.
#
# ANSWERING BY PROMPT TEXT rather than feeding blind newlines, which is what
# the mac's verify-deploy.sh has done for months through `expect`. Its own
# comment carries the reason: "a blind feed of newlines cannot tell one prompt
# from another and was tried first, and failed." This side redirected stdin
# from a file instead, which made `sys.stdin.isatty()` false so deploy.py
# asked NOTHING and took every default silently - so the first-publish path
# was covered by no automated check at all (GitHub issue #123).
#
# THE REGEXES ARE ANCHORED, AND THAT IS THE WHOLE SAFETY STORY. PtyDriver
# matches the last non-empty line and the first rule wins, so a loose pattern
# answers a question it was not written for. That matters more here than
# anywhere else in this repository: `deploy.py` says it plainly at the site
# prompt - "This name is shared globally with all users across the world" - so
# a wrong answer does not clutter an account, it CLAIMS a global address.
#
# The failure modes are asymmetric, which is why these are few and tight. A
# rule that does not match is safe: PtyDriver waits, times out, kills, and the
# run is reported as a hang. A rule that matches too eagerly is the expensive
# one.
#
# Since #917 each pattern is a QUESTION deploy.py asks, whole, read from
# contracts/app-rules.json -> credentialPrompts (Get-PromptRules, above): the
# loose 'last name.*:$' this list held also matched deploy.py's own "Saved
# teacher last name for future deploys: ..." line. On the mac that shape typed
# the surname as a Netlify site's name.
#
# NO `(y/n)` CATCH-ALL, on either platform. Nothing in the publish path asks
# one: the only [Y/n] is deploy.ps1's course-code guard, and it cannot fire
# for a code that does not end in a digit-zero. A catch-all answering "yes" to
# any future question is a bet on nobody ever adding a destructive one.
#
# `{ENTER}` accepts the offered default rather than typing a name, which is
# the conservative choice and the mac's. On a name CONFLICT that means
# accepting `<base>-01`: deliberately matching macOS (Russell, 2026-09-09)
# rather than answering 'q' to cancel, which was the other candidate.
$script:PromptRules = @(Get-PromptRules $script:Surname)

function Run-Launcher {
    param([string]$Script, [string[]]$LauncherArgs, [string]$LogFile, [int]$TimeoutSeconds = 900)

    # Refuse in a way that COUNTS, rather than letting Start-Process throw.
    #
    # This is not defensive padding. The first run of the rewritten harness put
    # the PtyDriver path in $script:PtyDriver in the preflight and then wiped it
    # a few lines later with a leftover initialiser, so every launcher call died
    # on a parameter-binding error - and the run ended with no Result block and
    # EXIT CODE 0. A harness that stops half way and reports success is the
    # failure this whole file exists to prevent, and it took the harness itself
    # to demonstrate it.
    if (-not $script:PtyDriver -or -not (Test-Path $script:PtyDriver)) {
        No "PtyDriver is not available, so no launcher question could be answered"
        return @{ ExitCode = 125; Log = "" }
    }
    if ($script:PromptRules.Count -lt 5) {
        No "the launcher's questions could not be read from contracts/app-rules.json -> credentialPrompts, so nothing was run"
        return @{ ExitCode = 125; Log = "" }
    }

    Remove-Item $LogFile -ErrorAction SilentlyContinue
    $quoted = ($LauncherArgs | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '

    # The launcher is still run from a generated .cmd, and that is now doing
    # MORE work than it was: it keeps every argument quoted in a file rather
    # than threaded through two more layers of command line, and it records the
    # launcher's own errorlevel.
    #
    # WHAT CHANGED: it no longer redirects output to $LogFile. It must not -
    # PtyDriver is the thing reading the output now, and a redirect would send
    # the prompts to a file where nothing can see them to answer. The log comes
    # from PtyDriver's --raw-log instead.
    $codeFile = Join-Path $work ("code-" + [Guid]::NewGuid().ToString('N').Substring(0,6) + ".txt")
    $runner = Join-Path $work ("run-" + [Guid]::NewGuid().ToString('N').Substring(0,6) + ".cmd")
    Write-Utf8NoBom $runner (@(
        "@echo off",
        "call .\$Script $quoted",
        "echo %ERRORLEVEL% > `"$codeFile`""
    ) -join "`r`n")

    # --raw-log, NOT --log. PtyDriver's --log is a TranscriptBuilder view: it
    # DROPS PLANTOIR_HEALTH: lines, and past MaximumRetainedLines it used to
    # stop writing altogether. Every assertion below reads this file, and one
    # of them ("Killed existing process on port") reports Ok when its line is
    # ABSENT - so a truncated log would turn a real regression into a pass.
    $rawLog = $LogFile

    # ONE STRING, every argument quoted by hand. `Start-Process -ArgumentList`
    # joins an ARRAY with spaces and quotes NOTHING, so `last name.*:$` arrived
    # as two arguments and every rule after it shifted by one - measured while
    # writing this, against a stub, which is why no real site paid for it.
    # TrimEnd on the separator before quoting: a folder path ending in a
    # backslash makes the closing quote an escaped one (\"), which corrupts
    # argv for everything after it.
    $parts = @('--cwd', ('"' + $WorkingFolder.TrimEnd('\','/') + '"'),
               '--raw-log', ('"' + $rawLog + '"'),
               '--settle', '600',
               '--timeout', "$TimeoutSeconds")
    foreach ($rule in $script:PromptRules) {
        $parts += '--rule'
        $parts += ('"' + $rule.Pattern + '=>' + $rule.Reply + '"')
    }
    $parts += @('--', 'cmd.exe', '/c', ('"' + $runner + '"'))

    # NOT redirected, and that is load-bearing. PtyDriver captured NOTHING when
    # its own stdout was redirected - not from PowerShell and not from a shell -
    # which is the same shape as issue #89, "starting the Windows app with
    # redirected output makes every launcher fail silently". It reads its child
    # through a pseudoconsole, so it needs no console of its own; it needs its
    # stdout left alone. The log is a FILE, so nothing is lost by that.
    $process = Start-Process -FilePath $script:PtyDriver -ArgumentList ($parts -join ' ') `
                             -WorkingDirectory $WorkingFolder -PassThru -WindowStyle Hidden
    if (-not $process.WaitForExit(($TimeoutSeconds + 60) * 1000)) {
        Stop-Tree $process.Id
        $partial = if (Test-Path $rawLog) { Get-Content $rawLog -Raw } else { "" }
        # 124 is "timed out", kept distinct from any code the launcher itself
        # can return, so a hang never reads as a refusal.
        return @{ ExitCode = 124; Log = $partial }
    }
    try { $process.WaitForExit() } catch { }

    $text = if (Test-Path $rawLog) { Get-Content $rawLog -Raw } else { "" }

    # A HANG STILL READS AS 124, which it had stopped doing. PtyDriver's own
    # --timeout is $TimeoutSeconds and the wait below it is $TimeoutSeconds+60,
    # so PtyDriver always fires first: it kills the tree, cmd.exe comes back
    # 0xFFFFFFFF, and both the .cmd's errorlevel and PtyDriver's exit are -1.
    # The console then said "exited -1" and only the log carried the reason -
    # so a hang read as an ordinary refusal, which is the distinction this
    # script's own comment says must never blur. Its own transcript is the one
    # place that knows, so it is read.
    if ($text -match '(?m)^# (TIMEOUT|SAFETY VALVE)') {
        return @{ ExitCode = 124; Log = $text }
    }
    # The launcher's OWN errorlevel, from the .cmd, in preference to
    # PtyDriver's. PtyDriver returns the child's code faithfully, but the
    # .cmd's record is the one this script has trusted since a measured bug
    # (Start-Process reporting an empty ExitCode) made two real Netlify
    # publishes read as failures while the sites they had just created
    # answered 200.
    $code = -1
    if (Test-Path $codeFile) {
        $raw = (Get-Content $codeFile -Raw).Trim()
        if ($raw -match '^-?\d+$') { $code = [int]$raw }
    }
    if ($code -eq -1) { $code = $process.ExitCode }

    Assert-OnlyExpectedPromptsWereAnswered $text
    return @{ ExitCode = $code; Log = $text }
}

# Every question this run answered was one it meant to answer.
#
# THE FIRST VERSION OF THIS WAS A TAUTOLOGY, and it is worth saying so where
# the next person will read it. It re-tested each answered prompt against
# $script:PromptRules - the very list PtyDriver had just matched to decide to
# answer. PtyDriver only replies when a rule matches, and the "# prompt:" line
# it writes is that same matched string, so every prompt matched by
# construction and the check could not fail. It was claimed to turn an
# over-eager rule into a failed run. It did nothing of the kind. Found by
# adversarial review, 2026-09-09.
#
# What gives it teeth is being STRICTER than the matching rules: these are the
# exact sentences deploy.py prints, anchored at both ends. A rule that matched
# something else still answers it - nothing can prevent that - but the run then
# FAILS instead of passing green with a stranger's address taken.
#
# Copied from scripts/deploy.py: :336 and :339 (the surname and its retry),
# :381 rendering "Enter Netlify site name [<default>]: ", and :488 the
# conflict. Kept as anchored patterns rather than literals because the default
# inside the brackets varies with the course.
$script:ExpectedQuestions = @(
    '^First time setup\.\.\. what is your last name\? \(letters only\):$',
    "^Please enter letters only for your last name \(e\.g\., 'Quillfeather'\):$",
    '^Enter Netlify site name \[[^\]]*\]:$',
    "^Choose a different Netlify site name \(or 'q' to cancel\) \[[^\]]*\]:$",
    "^Choose a different GitHub repository name \(or 'q' to cancel\)( \[[^\]]*\])?:$"
)

function Assert-OnlyExpectedPromptsWereAnswered([string]$log) {
    if (-not $log) { return }
    $conflicts = 0
    foreach ($line in ($log -split "`r?`n")) {
        if ($line -notmatch '^# prompt:\s*(.+)$') { continue }
        $asked = $Matches[1].Trim()

        $known = $false
        foreach ($pattern in $script:ExpectedQuestions) {
            if ($asked -match $pattern) { $known = $true; break }
        }
        if (-not $known) {
            No "the harness answered a question deploy.py does not ask: `"$asked`" - a rule matched something it was not written for"
        }
        if ($asked -match 'different (Netlify site|GitHub repository) name') { $conflicts++ }
    }

    # A name conflict means the address was taken and the run accepted
    # <base>-01, then -02... Each is a real global address. deploy.py returns at
    # the first success so one leg creates at most one site, but a run walking
    # several suffixes is worth knowing about rather than passing silently.
    if ($conflicts -gt 2) {
        No "the harness accepted $conflicts fallback site names in one leg - addresses are being taken faster than expected"
    }
}

# A folder deploy is never marked as Netlify's: its links keep their capitals. Run
# on all three folder legs here (the mac runs it on two), so it is a superset.
function Check-NoMarkerFolder([string]$What, [string]$Site) {
    $marked = @(Get-ChildItem -LiteralPath $Site -Recurse -File -ErrorAction SilentlyContinue |
                Select-String -Pattern 'data-plantoir-paths' -SimpleMatch -List | Select-Object -First 1)
    if ($marked.Count -gt 0) { No "$What carries data-plantoir-paths, which only a Netlify publish adds (#628)" }
    else { Ok "$What carries no Netlify marker (#628)" }
}

# The build's own half of #628 reached a Windows-built site: the router, the
# link previews and the search previews each follow the marker, so the built
# postscript.js names plantoirPaths exactly three times
# (build_site._wire_served_case, which only WARNS when an anchor has moved -
# so this is the one place a moved anchor fails anything). Read from a folder
# publish because the build keeps no scaffold to inspect.
function Check-ServedCase([string]$What, [string]$Site) {
    $script = Join-Path $Site "postscript.js"
    if (-not (Test-Path -LiteralPath $script)) { No "$What has no postscript.js"; return }
    $count = [regex]::Matches((Get-Content -LiteralPath $script -Raw -Encoding UTF8), 'plantoirPaths').Count
    if ($count -eq 3) { Ok "$What's postscript.js follows the Netlify marker in all three places (plantoirPaths x3)" }
    else { No "$What's postscript.js names plantoirPaths $count time(s), not 3 - an anchor in _wire_served_case moved" }
}

# The wait for Cloudflare's production address, and the snapshot it judges
# against, are defined near the top (Save-CloudflareUpload and
# Wait-CloudflareProduction, #680), because -SelfTest runs them before the
# preflight.

# Every address a publish answered at, for the Result block: a FIRST-publish
# run creates them, and deletes them at its end (Remove-SitesMade).
$script:SitesUsed = @()
function Note-Site([string]$Url) { if ($Url -and $script:SitesUsed -notcontains $Url) { $script:SitesUsed += $Url } }

# Which host a published address belongs to. A publish is only proved by an
# address of the RIGHT KIND: the first version of this script checked a
# netlify.app URL and called it a Cloudflare pass.
function Expected-Host([string]$destination) {
    if ($destination -eq 'cloudflare_pages') { return 'pages.dev' }
    return 'netlify.app'
}

function Check-Url {
    param([string]$What, [string]$Url, [int]$Attempts = 12, [string]$MustEndWith = "")
    # A site created moments ago does not answer immediately - the first run of
    # this script reported a 404 for a Netlify site that answered 200 a few
    # minutes later in the very next case. A publish is not wrong because DNS
    # is slow, so this waits rather than judging on the first try.
    $response = $null
    foreach ($attempt in 1..$Attempts) {
        try {
            $response = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 60
            if ($response.StatusCode -eq 200) { break }
        } catch { $response = $null }
        if ($attempt -lt $Attempts) { Start-Sleep -Seconds 20 }
    }
    try {
        if ($null -eq $response) { No "$What could not be fetched after $Attempts tries"; return }
        if ($response.StatusCode -ne 200) { No "$What answered HTTP $($response.StatusCode)"; return }
        # The address must belong to the host this case is about. Without this,
        # a leg that silently published somewhere ELSE passes: the Cloudflare
        # cases did exactly that, verifying a netlify.app address three times
        # over and reporting three green Cloudflare publishes.
        if ($MustEndWith -and -not ($Url -match ([regex]::Escape($MustEndWith) + '(/|$)'))) {
            No "$What answered, but at $Url - that is not a $MustEndWith address, so this destination did not publish"
            return
        }
        Ok "$What answered HTTP 200"
        Judge-LiveReload $What (Test-LiveReloadText ([string]$response.Content)) "SERVED THE LIVE-RELOAD CLIENT - a preview build reached students"
    } catch { No "$What could not be fetched: $($_.Exception.Message)" }
}

function Url-FromLog([string]$log) {
    # PREFER the production address over a deployment-specific one. Cloudflare
    # prints both - "https://21a7e1ae.mcr3u-....pages.dev" for that particular
    # deployment and "https://mcr3u-....pages.dev" for the site itself - and
    # taking the first match took the hashed one. On a project's FIRST publish
    # that subdomain needs longer to resolve than the site does, so a real,
    # successful publish was reported as "could not be fetched after 6 tries"
    # while the site itself was already serving. It is also simply the wrong
    # thing to check: the production address is the one a teacher gives out.
    $all = [regex]::Matches($log, 'https://[^\s""]+\.(?:netlify\.app|pages\.dev)') |
           ForEach-Object { $_.Value } | Select-Object -Unique
    if (-not $all) { return "" }
    $plain = $all | Where-Object {
        $hostName = ([Uri]$_).Host
        # A deployment-specific Cloudflare address has one extra label in front
        # of the project name: <hash>.<project>.pages.dev is four labels,
        # <project>.pages.dev is three.
        -not ($hostName -like "*.pages.dev" -and ($hostName.Split(".").Count -gt 3))
    }
    if ($plain) { return @($plain)[0] }
    return @($all)[0]
}

# The pinned engine files, byte for byte, in a folder publish.
function Check-EngineFolder([string]$What, [string]$Site) {
    $pins = @{}
    foreach ($pin in (Get-Content -LiteralPath (Join-Path $script:ContractsDir "toolchain.json") -Raw -Encoding UTF8 | ConvertFrom-Json).pins) { $pins[$pin.pin] = $pin }
    $problems = @()
    foreach ($entry in $pins['pyodide'].files.PSObject.Properties) {
        $path = Join-Path $Site "static\pyodide\$($entry.Name)"
        if (-not (Test-Path -LiteralPath $path) -or (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash.ToLowerInvariant() -ne $entry.Value) { $problems += "static/pyodide/$($entry.Name)" }
    }
    foreach ($entry in $pins['katex'].files.PSObject.Properties) {
        $relative = $entry.Name -replace '^dist/', ''
        $path = Join-Path $Site ("static\katex\" + $relative.Replace('/', '\'))
        if (-not (Test-Path -LiteralPath $path) -or (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash.ToLowerInvariant() -ne $entry.Value) { $problems += "static/katex/$relative" }
    }
    if (-not (Test-Path -LiteralPath (Join-Path $Site "static\pyodide\plantoir-worker.js"))) { $problems += "static/pyodide/plantoir-worker.js" }
    # Swift's thread, as it is in support/gated/swift, and the page's program.
    foreach ($item in Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot "support\gated\swift") -File) {
        $copy = Join-Path $Site "static\swift\$($item.Name)"
        if (-not (Test-Path -LiteralPath $copy) -or (Get-FileHash -LiteralPath $copy).Hash -ne (Get-FileHash -LiteralPath $item.FullName).Hash) { $problems += "static/swift/$($item.Name)" }
    }
    if ($problems.Count -eq 0) { Ok "$What carries the pinned Python engine, KaTeX and Swift's thread, byte for byte" }
    else { No "$What lacks or changed: $($problems -join ', ')" }
    $programs = @(Get-ChildItem -LiteralPath (Join-Path $Site "static\swift-wasm") -Filter '*.wasm' -File -ErrorAction SilentlyContinue)
    $notPrograms = @($programs | Where-Object { ((([IO.File]::ReadAllBytes($_.FullName) | Select-Object -First 4) | ForEach-Object { $_.ToString('x2') }) -join '') -ne '0061736d' })
    if ($programs.Count -gt 0 -and $notPrograms.Count -eq 0) { Ok "$What carries the page's Swift program in static/swift-wasm ($($programs.Count))" }
    else { No "$What carries no Swift program in static/swift-wasm, or one that is not a WebAssembly program" }
}

# The borrowed page's Swift fence was made ready to run (#570): the build's
# count says so, and no `plantoir: error:` line or swiftCouldNotBePrepared
# folder problem names it.
function Check-SwiftWasMadeReady([string]$What, [string]$Log) {
    if ($Log -match 'Swift programs? on this site ready to run' -and $Log -notmatch '0 of \d+ Swift program') { Ok "$What made the page's Swift program ready to run" }
    else { No "$What did not make the page's Swift program ready to run" }
    $line = ($Log -split "`r?`n" | Where-Object { $_ -match '^plantoir: error: .*Runner Deploy Check\.md: swift block' } | Select-Object -First 1)
    if ($line) { No "$What said the Swift block is not ready: $line" }
    elseif ($Log -match 'PLANTOIR_HEALTH: \{"name": "swiftCouldNotBePrepared"') { No "$What reported the swiftCouldNotBePrepared folder problem" }
    else { Ok "$What said nothing is wrong with the Swift block" }
}

# How long a publish takes and how many bytes it sends: seconds around the
# launcher, and the SentBytes delta of the interface the default route uses
# (read on a quiet machine, or it counts everything else too).
function Get-SentBytes {
    try {
        # The route Windows actually takes: route metric PLUS interface metric.
        # Sorting on RouteMetric alone picked a Wi-Fi beside a wired adapter on
        # the build PC (both 0) and read a counter that never moved: 0 KiB.
        $alias = (Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction Stop |
            Sort-Object { $_.RouteMetric + (Get-NetIPInterface -InterfaceIndex $_.InterfaceIndex -AddressFamily IPv4).InterfaceMetric } |
            Select-Object -First 1).InterfaceAlias
        return @{ Alias = $alias; Bytes = [int64](Get-NetAdapterStatistics -Name $alias -ErrorAction Stop).SentBytes }
    } catch { return @{ Alias = '?'; Bytes = [int64]0 } }
}
function Measure-Deploy([string]$Label, [string]$Script, [string[]]$LauncherArgs, [string]$LogFile) {
    $before = Get-SentBytes
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $run = Run-Launcher -Script $Script -LauncherArgs $LauncherArgs -LogFile $LogFile
    $seconds = [int]$clock.Elapsed.TotalSeconds
    $after = Get-SentBytes
    # A FIRST-ever Cloudflare upload prints "Uploaded N files (T sec)" with
    # no "(N already uploaded)" part (the mac's #712), so that part is optional.
    $files = [regex]::Matches([string]$run.Log, 'Netlify requires \d+ file|Uploaded \d+ files(?: \(\d+ already uploaded\))?') | Select-Object -Last 1
    $count = if ($files) { $files.Value } else { "no upload count" }
    $script:Measured += "${Label}: $seconds s, $count, $([int](($after.Bytes - $before.Bytes) / 1024)) KiB sent on $($after.Alias)"
    return $run
}

# Everything from here is wrapped so the course's own settings are put back on
# EVERY exit path. It used to rely on `trap`, which does not run on Ctrl+C -
# so interrupting a run left the course pointed at whichever destination the
# script had been testing at the time.
try {

if ($FirstPublish) {
    $hideProblem = Hide-FirstPublishState
    if ($hideProblem) {
        No "FIRST publish: $hideProblem - refusing to publish, and putting back what was moved"
        Complete-FirstPublish
        $script:ReachedTheEnd = $true
        exit 1
    }
    Ok "FIRST publish: the surname and the section's site records are moved aside; deploy.py will be told '$($script:Surname)'"
}

# --------------------------------------------------- the preview, and the race
Hdr "Preview - serve mode, which is what a teacher actually uses"
# --full-rebuild when the mirror above changed anything: some of build_site's
# edits run only when the Quartz scaffold is first copied, so a section built
# by the folder's previous recipe keeps them until it is rebuilt from scratch
# (#630; the 1.8.5 cut's remedy was deleting the builds folder by hand).
if ($script:MirrorChanged.Count -gt 0) { Ok "the recipe changed, so the preview rebuilds the section from scratch (--full-rebuild)" }
# This run's mark on the page (#680): the one thing in the built site that
# tells this run's deployment from the last, which the Cloudflare wait needs.
# LF, no BOM - the mac's `printf '\nThis run: %s.\n' >>`.
[IO.File]::WriteAllText($runnerPage, ($runnerPageText -replace "`r`n", "`n") + "`n`nThis run: $($script:RunMark).`n", $script:NoBom)
Ok "a page of runnable code borrowed into section $Section, marked for this run (removed on any exit)"
Add-RenderedPages
if ($RenderedHere) {
    Invoke-RenderedHere
    $script:ReachedTheEnd = $true
    Hdr "Result"
    Write-Host "  $($script:Pass) passed, $($script:Fail) failed, $($script:Skip) skipped"
    foreach ($line in $script:Measured) { Write-Host "    $line" }
    Write-Host "  Left out because the owner allowed it, each by name above (browser-checks/rendered_rows.json -> allowedByRuling): $($script:RenderAllowed.Count)"
    Write-Host "  recipe: this checkout at $($script:Commit)$(if ($script:Dirty -gt 0) { " with $($script:Dirty) uncommitted change(s)" } else { ', clean' })"
    Write-Host "  logs: $work"
    foreach ($f in $script:Failures) { Write-Host "    - $f" -ForegroundColor Red }
    Write-Host "  RENDERED HERE ONLY: no publishing host was touched, so nothing about publishing was proved"
    if ($script:Fail -gt 0) { exit 1 }
    exit 0
}
$previewLog = Join-Path $work "preview.log"
$previewProcess = Start-Process -FilePath "cmd.exe" `
    -ArgumentList "/c", ".\preview.bat $Course $Section$(if ($script:MirrorChanged.Count -gt 0) { ' --full-rebuild' }) > `"$previewLog`" 2>&1" `
    -WorkingDirectory $WorkingFolder -PassThru -WindowStyle Hidden
$script:PreviewProcess = $previewProcess

$port = $null
$deadline = (Get-Date).AddMinutes(10)
while ((Get-Date) -lt $deadline -and -not $port) {
    Start-Sleep -Seconds 5
    if (Test-Path $previewLog) {
        $text = Get-Content $previewLog -Raw -ErrorAction SilentlyContinue
        if ($text -match 'available at: http://localhost:(\d+)') { $port = $Matches[1] }
    }
}
if (-not $port) {
    No "the preview never announced an address"
} else {
    Ok "the preview announced port $port"
    $served = $false
    foreach ($i in 1..40) {
        try {
            $r = Invoke-WebRequest "http://localhost:$port/" -UseBasicParsing -TimeoutSec 5
            if ($r.StatusCode -eq 200) { $served = $true; break }
        } catch { }
        Start-Sleep -Seconds 5
    }
    if (-not $served) { No "the preview never answered" }
    else {
        Ok "the preview serves its front page"
        if ($r.Content -match 'ws://localhost') {
            Ok "the preview carries the live-reload client, as a preview should"
            # The only place anything reads a REAL serve-mode page: were the
            # client to change its shape, every check below would read a
            # preview's site as production (#291).
            if ((Test-LiveReloadText ([string]$r.Content)) -ceq 'yes') { Ok "the preview's live-reload client matches the rule in contracts/app-rules.json" }
            else { No "the preview's live-reload client no longer matches the rule in contracts/app-rules.json - re-measure it (#291)" }
        }
        else { No "the preview has no live-reload client - serve mode may not be running" }
        # The preview's own server sends the isolation headers by the same
        # rule (build_site._wire_isolation_serve on the section's copy of
        # Quartz's handlers.js, which the native preview runs - #591).
        Check-Engine "the preview" "http://localhost:$port/"
        Check-SwiftWasMadeReady "the preview" (Get-Content -LiteralPath $previewLog -Raw -Encoding UTF8)
    }
}

# Killing the LAUNCHER is what a teacher closing a window does, and it does NOT
# stop the preview: the node server and its Python parent outlive it, and the
# parent's sync watcher goes on mirroring the SERVE build into the section's
# build directory about once a second. The next case publishes into exactly
# that state.
#
# THIS ONE KILL MUST NOT WALK THE TREE, and that is the whole case. It briefly
# used Stop-Tree, which is taskkill /T, and taskkill /T takes the node server
# and the Python down with the launcher - so there was no orphaned preview
# left, nothing for the publish to stop, and the assertion below failed
# claiming the race was back. The harness had quietly stopped reproducing its
# own precondition. Killing ONLY this process is what leaves the preview
# serving, which is the state a teacher is really in.
if ($previewProcess -and -not $previewProcess.HasExited) {
    try { Stop-Process -Id $previewProcess.Id -Force -ErrorAction Stop } catch { }
}
Start-Sleep -Seconds 3

Hdr "Publishing straight after a preview must not ship the live-reload client"
Remove-Item -Recurse -Force $folderTarget -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $folderTarget | Out-Null
Set-Destination -Primary "local_folder" -FolderPath $folderTarget
$afterPreview = Run-Launcher -Script "deploy.bat" -LauncherArgs @($Course, "$Section", "--to-folder", $folderTarget) -LogFile (Join-Path $work "deploy-after-preview.log")
if ($afterPreview.ExitCode -ne 0) { No "publishing after a preview exited $($afterPreview.ExitCode)" }
else { Ok "publishing after a preview exited 0" }
# Asserted, not skipped. A preview WAS left serving above, so if nothing was
# stopped the race is back - and a check that can only pass or be skipped
# proves nothing.
if ($afterPreview.Log -match 'Stopped the preview that was still serving this section') {
    Ok "the rebuild stopped the preview still serving THIS section, so it could not overwrite"
} else {
    No "nothing stopped the preview that was still serving - the race is back"
}
if ($afterPreview.Log -match 'Killed existing process on port') {
    No "a preview was stopped BY PORT, which takes down other sections' previews"
} else {
    Ok "no preview was stopped by port"
}
Check-Folder "folder (after a preview)" (Join-Path $folderTarget "section$Section")
# The publish that REBUILDS (the preview's site is never shipped), so the one
# that says what its build found; the folder publish below reuses that build.
Check-SwiftWasMadeReady "the publish after a preview" $afterPreview.Log

# ----------------------------------------------- each destination on its own
Hdr "Destination 1 of 4 - a folder on this PC"
Remove-Item -Recurse -Force $folderTarget -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $folderTarget | Out-Null
Set-Destination -Primary "local_folder" -FolderPath $folderTarget
$folderRun = Run-Launcher -Script "deploy.bat" -LauncherArgs @($Course, "$Section", "--to-folder", $folderTarget) -LogFile (Join-Path $work "deploy-folder.log")
if ($folderRun.ExitCode -eq 0) { Ok "publish to a folder exited 0" } else { No "publish to a folder exited $($folderRun.ExitCode)" }
Check-Folder "folder" (Join-Path $folderTarget "section$Section")
Check-EngineFolder "the folder" (Join-Path $folderTarget "section$Section")
Check-NoMarkerFolder "the folder" (Join-Path $folderTarget "section$Section")
Check-ServedCase "the folder" (Join-Path $folderTarget "section$Section")

# ------------------------- a new version of Plantoir rebuilds the site (#749)
# The mac's #746 on Windows. A folder publish never enters deploy.py, so
# deploy.ps1 asks the shared Python which toolchain built the site. One edit to
# a stylesheet in this folder's .toolchain stands for a new version: the next
# publish, with no page changed, must build again and ship the edit; the one
# after must not build at all. Offline; put back on every exit path.
Hdr "A site an earlier version built is built again before it is deployed (#749)"
$styleFile = Join-Path $WorkingFolder ".toolchain\support\quartz\components\styles\tasks.scss"
if (-not (Test-Path -LiteralPath $styleFile)) {
    No "no .toolchain\support\quartz\components\styles\tasks.scss to stand for a new version"
} else {
    $script:StyleOriginal = [IO.File]::ReadAllBytes($styleFile)
    $script:StyleEdited = $styleFile
    $styleMark = "plantoir-verify-749-" + $script:RunMark.Replace(' ', '-').Replace(':', '-')
    [IO.File]::WriteAllText($styleFile, ([Text.Encoding]::UTF8.GetString($script:StyleOriginal)) + "`n.$styleMark { color: #749749; }`n", $script:NoBom)
    Ok "one rule added to tasks.scss in .toolchain, as a new version of Plantoir would change it"
    Set-Destination -Primary "local_folder" -FolderPath $folderTarget
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $newVersion = Run-Launcher -Script "deploy.bat" -LauncherArgs @($Course, "$Section", "--to-folder", $folderTarget) -LogFile (Join-Path $work "deploy-new-version.log")
    $rebuildSeconds = [int]$clock.Elapsed.TotalSeconds
    if ($newVersion.ExitCode -eq 0) { Ok "the publish after the new version exited 0" } else { No "the publish after the new version exited $($newVersion.ExitCode)" }
    if ($newVersion.Log -match 'Plantoir has been updated since this site was built') { Ok "it said the site would be built again, and why" }
    else { No "it did not build the site again - a new version's stylesheet would not reach students" }
    $css = Join-Path $folderTarget "section$Section\index.css"
    if ((Test-Path -LiteralPath $css) -and ([IO.File]::ReadAllText($css)).Contains($styleMark)) { Ok "the deployed index.css carries the new version's rule" }
    else { No "the deployed index.css does not carry the new version's rule" }
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $sameVersion = Run-Launcher -Script "deploy.bat" -LauncherArgs @($Course, "$Section", "--to-folder", $folderTarget) -LogFile (Join-Path $work "deploy-same-version.log")
    $sameSeconds = [int]$clock.Elapsed.TotalSeconds
    if ($sameVersion.ExitCode -eq 0) { Ok "the next publish exited 0" } else { No "the next publish exited $($sameVersion.ExitCode)" }
    if ($sameVersion.Log -match $script:BuiltAgainLines) { No "the next publish built again although nothing had changed" }
    else { Ok "the next publish, with nothing changed, did not build again" }
    $script:Measured += "A folder publish after a new version (#749): $rebuildSeconds s with the rebuild, then $sameSeconds s with nothing changed"
    Restore-Stylesheet
    Ok "tasks.scss put back as it was"
}

# ---------- a deploy reuses the last build only when nothing changed (#799)
# The mac's #768 on Windows, offline, as verify.sh's #768 proof: a folder
# deploy with nothing changed builds nothing and leaves the deployed files
# byte for byte; a page added builds once, deploys the page and writes ONE
# "site built again before deploying" line with the pages words; that page
# deleted builds once and it is gone from the folder (#741); the next deploy
# builds nothing. The trail is this run's own (PLANTOIR_TRAIL_DIR), never the
# teacher's. The page is put away on every exit path.
Hdr "A deploy reuses the last build only when nothing has changed (#799)"
$script:TrailDir799 = Join-Path $work "trail-799"
$script:TrailDirBefore799 = $env:PLANTOIR_TRAIL_DIR
$env:PLANTOIR_TRAIL_DIR = $script:TrailDir799
$trail799 = Join-Path $script:TrailDir799 "activity.txt"
function Get-BuiltAgain799 { if (Test-Path -LiteralPath $trail799) { @(Get-Content -LiteralPath $trail799 -Encoding UTF8 | Where-Object { $_ -like "*$Course/$Section *before deploying it*" }) } else { @() } }
function Get-FolderManifest799([string]$Dir) {
    @(Get-ChildItem -LiteralPath $Dir -Recurse -File -Force | Sort-Object FullName | ForEach-Object { $_.FullName.Substring($Dir.Length) + ' ' + (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }) -join "`n"
}
function Find-Mark799([string]$Dir, [string]$Mark) {
    foreach ($f in @(Get-ChildItem -LiteralPath $Dir -Recurse -File -Filter *.html -Force)) { if ([IO.File]::ReadAllText($f.FullName).Contains($Mark)) { return $true } }
    return $false
}
$sectionOut = Join-Path $folderTarget "section$Section"
$page799Mark = "plantoir-verify-799-" + $script:RunMark.Replace(' ', '-').Replace(':', '-')
$script:Page799 = Join-Path (Split-Path -Parent $runnerPage) "Plantoir verify 799.md"
Set-Destination -Primary "local_folder" -FolderPath $folderTarget
# Settled first: the stylesheet just put back is a toolchain change of its own.
$settle = Run-Launcher -Script "deploy.bat" -LauncherArgs @($Course, "$Section", "--to-folder", $folderTarget) -LogFile (Join-Path $work "deploy-799-settle.log")
if ($settle.ExitCode -ne 0) { No "the settling deploy exited $($settle.ExitCode)" }
$manifestBefore = Get-FolderManifest799 $sectionOut
$linesBefore = @(Get-BuiltAgain799).Count
$clock = [Diagnostics.Stopwatch]::StartNew()
$unchanged = Run-Launcher -Script "deploy.bat" -LauncherArgs @($Course, "$Section", "--to-folder", $folderTarget) -LogFile (Join-Path $work "deploy-799-unchanged.log")
$unchangedSeconds = [math]::Round($clock.Elapsed.TotalSeconds, 1)
if ($unchanged.ExitCode -eq 0 -and $unchanged.Log -notmatch $script:BuiltAgainLines) { Ok "a deploy with nothing changed did not build ($unchangedSeconds s)" }
else { No "a deploy with nothing changed built again or failed (exit $($unchanged.ExitCode))" }
if ((Get-FolderManifest799 $sectionOut) -ceq $manifestBefore) { Ok "and the deployed files are byte for byte as they were" } else { No "the deployed files changed although nothing had" }
if (@(Get-BuiltAgain799).Count -eq $linesBefore) { Ok "and it wrote no 'built again' line" } else { No "a deploy that built nothing wrote a 'built again' line" }
[IO.File]::WriteAllText($script:Page799, "---`npublish: true`n---`n`n$page799Mark`n", $script:NoBom)
$clock = [Diagnostics.Stopwatch]::StartNew()
$added = Run-Launcher -Script "deploy.bat" -LauncherArgs @($Course, "$Section", "--to-folder", $folderTarget) -LogFile (Join-Path $work "deploy-799-added.log")
$addedSeconds = [math]::Round($clock.Elapsed.TotalSeconds, 1)
$newLines = @(Get-BuiltAgain799 | Select-Object -Skip $linesBefore)
if ($added.ExitCode -eq 0 -and $added.Log -match 'Something in this course has changed since its site was last built') { Ok "a page added: it said the site would be built again, and why ($addedSeconds s)" }
else { No "a page added: it did not say it was building for the pages (exit $($added.ExitCode))" }
if (Find-Mark799 $sectionOut $page799Mark) { Ok "the added page was deployed" } else { No "the added page did not reach the folder" }
if ($newLines.Count -eq 1 -and $newLines[0] -like '*something in the course had changed since it was last built') { Ok "one 'built again' line, with the pages words" } else { No "the trail has $($newLines.Count) 'built again' lines for one build: $($newLines -join ' / ')" }
Remove-Item -LiteralPath $script:Page799 -Force
$clock = [Diagnostics.Stopwatch]::StartNew()
$deleted = Run-Launcher -Script "deploy.bat" -LauncherArgs @($Course, "$Section", "--to-folder", $folderTarget) -LogFile (Join-Path $work "deploy-799-deleted.log")
$deletedSeconds = [math]::Round($clock.Elapsed.TotalSeconds, 1)
if ($deleted.ExitCode -eq 0 -and $deleted.Log -match 'Something in this course has changed since its site was last built') { Ok "the page deleted: it built again ($deletedSeconds s)" } else { No "the page deleted: it did not build again (exit $($deleted.ExitCode)) - the deleted page would stay on the site (#741)" }
if (-not (Find-Mark799 $sectionOut $page799Mark)) { Ok "the deleted page is gone from the folder" } else { No "the deleted page is still in the deployed folder (#741)" }
$clock = [Diagnostics.Stopwatch]::StartNew()
$after = Run-Launcher -Script "deploy.bat" -LauncherArgs @($Course, "$Section", "--to-folder", $folderTarget) -LogFile (Join-Path $work "deploy-799-after.log")
$afterSeconds = [math]::Round($clock.Elapsed.TotalSeconds, 1)
if ($after.ExitCode -eq 0 -and $after.Log -notmatch $script:BuiltAgainLines) { Ok "the deploy after that built nothing ($afterSeconds s)" } else { No "the deploy after that built again although nothing had changed (exit $($after.ExitCode))" }
$script:Measured += "A folder deploy (#799): nothing changed $unchangedSeconds s; a page added $addedSeconds s with the build; deleted $deletedSeconds s with the build; then $afterSeconds s with nothing changed"
$env:PLANTOIR_TRAIL_DIR = $script:TrailDirBefore799

# --------------- the course's own destinations, nothing typed (#739, offline)
# A deploy given neither --target nor --to-folder reads the course's settings
# and runs a leg per destination (app-rules.json -> savedDestinations). Two
# FOLDER legs, so no web host is touched: both must be written, and the run
# says each leg. Then the first leg is one its own run refuses (a folder with
# no drive), and the run must still write the second and end with the first
# failing leg's code.
Hdr "The course's own destinations, nothing typed - two folders (#739)"
$folderB = Join-Path $work "published-b"
foreach ($f in @($folderTarget, $folderB)) { Remove-Item -Recurse -Force $f -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force -Path $f | Out-Null }
Set-Destination -Primary "local_folder" -FolderPath $folderTarget -AdditionalJson "[{`"type`":`"local_folder`",`"path`":`"$($folderB.Replace('\','\\'))`"}]"
$twoLegs = Run-Launcher -Script "deploy.bat" -LauncherArgs @($Course, "$Section") -LogFile (Join-Path $work "deploy-two-saved-legs.log")
if ($twoLegs.ExitCode -eq 0) { Ok "a deploy with nothing typed and two saved folders exited 0" } else { No "a deploy with nothing typed and two saved folders exited $($twoLegs.ExitCode)" }
$legsSaid = ([regex]::Matches([string]$twoLegs.Log, "Deploying $Course section $Section to a folder on this computer, as its settings say\.")).Count
if ($legsSaid -eq 2) { Ok "it said each of the two legs" } else { No "it said $legsSaid legs, not 2" }
Check-Folder "the first saved folder" (Join-Path $folderTarget "section$Section")
Check-Folder "the second saved folder" (Join-Path $folderB "section$Section")
Remove-Item -Recurse -Force $folderB -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force -Path $folderB | Out-Null
Set-Destination -Primary "local_folder" -FolderPath "C:no-drive-folder" -AdditionalJson "[{`"type`":`"local_folder`",`"path`":`"$($folderB.Replace('\','\\'))`"}]"
$failedFirst = Run-Launcher -Script "deploy.bat" -LauncherArgs @($Course, "$Section") -LogFile (Join-Path $work "deploy-first-leg-fails.log")
if ($failedFirst.ExitCode -eq 1) { Ok "a run whose first leg failed ends with that leg's code (1)" } else { No "a run whose first leg failed exited $($failedFirst.ExitCode), not 1" }
Check-Folder "the leg after a failed one" (Join-Path $folderB "section$Section")

Hdr "Destination 2 of 4 - Netlify"
if ($haveNetlify) {
    $failsBefore = $script:Fail
    Set-Destination -Primary "netlify"
    # Named, as the app names every leg since #739: with no destination typed
    # deploy.ps1 reads the course's settings and deploys every saved leg.
    $netlifyRun = Measure-Deploy "Netlify, first publish with the engine" "deploy.bat" @($Course, "$Section", "--target", "netlify") (Join-Path $work "deploy-netlify.log")
    if ($netlifyRun.ExitCode -eq 0) { Ok "publish to Netlify exited 0" } else { No "publish to Netlify exited $($netlifyRun.ExitCode)" }
    $netlifyUrl = Url-FromLog $netlifyRun.Log
    if ($netlifyUrl) {
        Note-Site $netlifyUrl
        Check-Url "Netlify" $netlifyUrl -MustEndWith "netlify.app"
        Check-Engine "Netlify" "$($netlifyUrl.TrimEnd('/'))/"
        Check-PageLinks "Netlify" "$($netlifyUrl.TrimEnd('/'))/" netlify
        Check-SharingCard "Netlify" $netlifyUrl "netlify"
    } else { No "no Netlify address in the output" }
    Add-RenderTarget 'netlify' $netlifyUrl $failsBefore
} else {
    Skipped "Netlify (no credentials)"
    Add-RenderTarget 'netlify' '' 0 'no Netlify token in Credential Manager'
}

Hdr "Destination 3 of 4 - Cloudflare Pages"
if ($haveCloudflare) {
    $failsBefore = $script:Fail
    Set-Destination -Primary "cloudflare_pages"
    # --target is passed, as the app passes it. Before #739 it was REQUIRED
    # because deploy.ps1 never read deploy_target (setting the key alone once
    # published to Netlify while this script reported a Cloudflare pass); now
    # a flagless call would deploy every saved destination, so each case here
    # names the one it is about.
    $cloudflareRun = Measure-Deploy "Cloudflare, first publish with the engine" "deploy.bat" @($Course, "$Section", "--target", "cloudflare") (Join-Path $work "deploy-cloudflare.log")
    $cfSnapped = Save-CloudflareUpload "Cloudflare Pages" $cloudflareRun.Log (Join-Path $work "cf-alone")
    if ($cloudflareRun.ExitCode -eq 0) { Ok "publish to Cloudflare exited 0" } else { No "publish to Cloudflare exited $($cloudflareRun.ExitCode)" }
    if ($cloudflareRun.Log -match '(?i)cloudflare|wrangler|pages\.dev') { Ok "the launcher really went to Cloudflare" }
    else { No "the Cloudflare leg's output never mentions Cloudflare - it published somewhere else" }
    Check-NoDelegation "Cloudflare Pages" $cloudflareRun.Log
    $cloudflareUrl = Url-FromLog $cloudflareRun.Log
    if ($cloudflareUrl) {
        Note-Site $cloudflareUrl
        Check-Url "Cloudflare Pages" $cloudflareUrl -MustEndWith "pages.dev"
        if ($cfSnapped) { [void](Wait-CloudflareProduction "Cloudflare Pages" $cloudflareUrl (Join-Path $work "cf-alone")) }
        Check-Engine "Cloudflare Pages" "$($cloudflareUrl.TrimEnd('/'))/"
        Check-PageLinks "Cloudflare Pages" "$($cloudflareUrl.TrimEnd('/'))/" cloudflare
        Check-SharingCard "Cloudflare Pages" $cloudflareUrl "cloudflare_pages"
    } else { No "no Cloudflare address in the output" }
    Add-RenderTarget 'cloudflare' $cloudflareUrl $failsBefore
} else {
    Skipped "Cloudflare Pages (no credentials)"
    Add-RenderTarget 'cloudflare' '' 0 'no Cloudflare token or account ID in Credential Manager'
}

Hdr "Destination 4 of 4 - GitHub Pages"
if (-not $githubNotReady) {
    $failsBefore = $script:Fail
    $githubShown = ''   # the address, once it shows this deploy
    $githubWhy = 'its publish printed no address'
    Set-Destination -Primary "github_pages"
    if ($FirstPublish) { Write-FirstRepositoryName (Join-Path $WorkingFolder "courses\$Course\.github_sites\section$Section.address.json") }
    $githubRun = Measure-Deploy "GitHub Pages, first publish with the engine" "deploy.bat" @($Course, "$Section", "--target", "github") (Join-Path $work "deploy-github.log")
    if ($githubRun.ExitCode -eq 0) { Ok "publish to GitHub Pages exited 0" } else { No "publish to GitHub Pages exited $($githubRun.ExitCode)" }
    $githubSnapshot = Join-Path $work "github-alone"
    $githubSnapped = Save-CloudflareUpload "GitHub Pages" $githubRun.Log $githubSnapshot
    $githubUrl = GitHubUrl-FromLog ([string]$githubRun.Log)
    if ($FirstPublish -and $githubUrl -and -not $githubUrl.Contains("/$($script:GhTestName)")) {
        No "the first publish's repository was not given a name that may be deleted ($githubUrl), so it stays on the test account"
    }
    if (-not $githubUrl) { No "no GitHub Pages address in the output" }
    else {
        Note-Site $githubUrl
        if (-not $githubSnapped) { $githubWhy = 'could not be checked: what it should show is unknown' }
        elseif (Wait-GitHubPages "GitHub Pages" $githubUrl $githubSnapshot) {
            $githubShown = $githubUrl
            Check-Url "GitHub Pages" $githubUrl -MustEndWith "github.io"
            Check-Engine "GitHub Pages" $githubUrl github
            Check-PageLinks "GitHub Pages" $githubUrl github
            Check-SharingCard "GitHub Pages" $githubUrl "github_pages"
        } else { $githubWhy = "could not be checked: it did not show this deploy's pages within $($script:GhWait) s" }
    }
    Add-RenderTarget 'github' $githubShown $failsBefore $githubWhy
} else {
    Skipped "GitHub Pages ($githubNotReady)"
    Add-RenderTarget 'github' '' 0 $githubNotReady
}

# ------------------------------ rendered in two browsers, per host (#597, #917)
# Right after the destinations, while each host still serves this run's own
# deployment: the pairings below deploy to the same sites again.
Hdr "Rendered in Edge and in Playwright's WebKit, on every host (#597)"
Invoke-RenderedSection

Hdr "A second deploy with nothing changed builds nothing, on every host (#892)"
Invoke-SecondDeploys

# ------------------------------------------- sharing unit plans (#709, #824)
# verify-deploy.sh's leg, in its order and its words (the functions are above
# the self-test). documentation/07-deployment.md -> "Sharing a unit plan (#709)"
# says why each check is here.
Hdr "Sharing unit plans - Cloudflare Pages (#709)"
$plansKept = if ($haveCloudflare -and $plansReady) { Get-PlansCredential } else { '' }
if (-not $haveCloudflare) {
    $script:PlansLeg = 'DID NOT RUN (no Cloudflare credentials)'
    Skipped "unit plans (no Cloudflare credentials)"
} elseif (-not $plansReady) {
    $script:PlansLeg = 'DID NOT RUN (what it needs from deploy.ps1 was not found there)'
    No "unit plans: how deploy.ps1 names a folder or keeps a password was not found in it, so the leg could not run"
} elseif ($plansKept -ceq 'no answer') {
    $script:PlansLeg = 'DID NOT RUN (Credential Manager did not say whether a username and password are kept already)'
    No "unit plans: Credential Manager did not say whether this folder already keeps a username and password for $Course's plans, so nothing was shared"
} elseif ($plansKept -cne 'none') {
    $script:PlansLeg = 'DID NOT RUN (this folder already keeps a username and password for the plans)'
    Skipped "unit plans: this folder already keeps a username and password for $Course's plans, which this run will not read or replace"
} else {
    $script:PlansLeg = 'DID NOT RUN to its end (its failures say why)'
    $hidden = $true
    try { Hide-PlansState } catch { $hidden = $false; No "unit plans: the course's own planning folder could not be set aside, so nothing was shared: $($_.Exception.Message)" }
    if ($hidden) {
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $script:PlansDir) | Out-Null
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'support\agent_guidance\skills\plantoir-unit-planning\template') -Destination $script:PlansDir -Recurse
        $pdfs = Join-Path $script:PlansDir 'unit\pdfs'
        New-Item -ItemType Directory -Force -Path $pdfs | Out-Null
        Write-Utf8NoBom (Join-Path $pdfs 'Quiz 1, Part A.pdf') "%PDF-1.4 invented quiz`n"
        Write-Utf8NoBom (Join-Path $pdfs 'Quiz 1 - Solutions.pdf') "%PDF-1.4 invented answer key`n"
        # Written down before it is kept, so a run killed between leaves nothing.
        $script:PlansState.stored = $true
        Write-PlansSentinel
        $first = "$($script:PlansUser):$($script:PlansPass)"
        $second = "$($script:PlansUser):$($script:PlansPass2)"
        if (-not [CredApi]::WriteSecret($script:PlansTarget, $env:USERNAME, $first)) { No "the unit plans' test username and password could not be kept in Credential Manager" }

        # 1. Open.
        $share = Invoke-PlansShare (Join-Path $work 'plans-open.log')
        if ($share.ExitCode -eq 0) { Ok "an open share exited 0" } else { No "an open share failed" }
        $script:PlansName = [string](@(Get-PlansMarkerValue 'name') | Select-Object -First 1)
        $script:PlansUrl = [string](@(Get-PlansMarkerValue 'address') | Select-Object -First 1)
        if (-not $script:PlansUrl) {
            No "the open share wrote no address into its marker"
        } else {
            $url = $script:PlansUrl
            $quiz = 'unit/pdfs/Quiz%201%2C%20Part%20A.pdf'
            $key = 'unit/pdfs/Quiz%201%20-%20Solutions.pdf'
            Expect-Plans "open: the list of plans" 200 $url
            Expect-Plans "open: a unit's plan" 200 "${url}unit/"
            Expect-Plans "open: a PDF with a space and a comma" 200 "$url$quiz"
            Expect-Plans "open: the answer key, left out" 404 "$url$key"
            Expect-Plans "open: a missing path" 404 "${url}no-such-page"
            Expect-Plans "open: /_worker.js" 404 "${url}_worker.js"
            Expect-PlansHeader "open: X-Robots-Tag is sent" "open: no X-Robots-Tag" 'x-robots-tag' 'noindex, nofollow' @($url)
            # Each share's worker names itself on every answer, which is how the
            # share's own proof tells its deployment from the one before (#709 M1).
            Expect-PlansHeader "open: every answer carries the share's own id" "open: an answer without the share's own id" 'x-plantoir-share' '' @($url, "${url}no-such-page")
            $script:PlansShareOpen = $script:PlansSeen
            if (Test-PlansFact "robots.txt" { Test-PlansRobotsTwoLines }) { Ok "open: robots.txt is the two lines" } else { No "open: robots.txt is not the two lines" }
            if (Test-PlansFact "fail_open" { Test-PlansFailClosed }) { Ok "fail_open is false on both environments" } else { No "fail_open is not false on both environments" }
            # The deployment's OWN address (eight hex characters before the
            # project), not the main one the share line prints after it. A new
            # project's need their certificate first (about 135 s on the mac),
            # or "the old address no longer answers" below would pass for the
            # wrong reason: 60 asks, 5 s apart.
            $oldCopy = [regex]::Matches([string]$share.Log, 'https://[0-9a-f]{8}\.[a-z0-9-]+\.pages\.dev') | Select-Object -Last 1
            $oldCopy = if ($oldCopy) { "$($oldCopy.Value)/" } else { '' }
            $answered = $false
            if ($oldCopy) {
                foreach ($ask in 1..60) {
                    if ((Get-PlansStatus $oldCopy) -eq 200) { $answered = $true; break }
                    Start-Sleep -Seconds 5
                }
            }
            if ($answered) { Ok "the first deployment's own address answers before the protected share" }
            else { No "the first deployment's own address never answered, so the old-copy check below proves nothing" }

            # 2. Protected.
            $share = Invoke-PlansShare (Join-Path $work 'plans-protect.log') @('--protect')
            if ($share.ExitCode -eq 0) { Ok "a protected share exited 0" } else { No "a protected share failed" }
            foreach ($path in '', 'unit/', $quiz, 'no-such-page', '_worker.js') {
                Expect-Plans "protected: /$path without the password" 401 "$url$path"
                Expect-Plans "protected: /$path with a wrong password" 401 "$url$path" "$($script:PlansUser):wrong-password"
            }
            Expect-PlansHeader "protected: the 401 comes from the new share's deployment" "protected: the 401 does not carry the new share's id" 'x-plantoir-share' "!$($script:PlansShareOpen)" @($url)
            Expect-Plans "protected: the list of plans with the password" 200 $url $first
            Expect-Plans "protected: the answer key, included" 200 "$url$key" $first
            Expect-Plans "protected: /_worker.js with the password" 404 "${url}_worker.js" $first
            # Asked once, on purpose: the share has said the old copies are
            # closed, and waiting here would hide one that was still open.
            if (-not $oldCopy -or (Get-PlansStatus $oldCopy) -ne 200) { Ok "the old open deployment's own address no longer answers 200" }
            else { No "the OLD OPEN DEPLOYMENT still answers 200 without a password" }
            if (Test-PlansFact "one deployment left" { Test-PlansOneDeployment }) { Ok "exactly one deployment is left" } else { No "older deployments were left" }

            # 3. Sticky.
            $share = Invoke-PlansShare (Join-Path $work 'plans-again.log')
            if ($share.ExitCode -eq 0) { Ok "a share with no flag exited 0" } else { No "a share with no flag failed" }
            Expect-Plans "a share with no flag is still protected" 401 $url

            # 4. A new password.
            if (-not [CredApi]::WriteSecret($script:PlansTarget, $env:USERNAME, $second)) { No "the unit plans' second test password could not be kept in Credential Manager" }
            $share = Invoke-PlansShare (Join-Path $work 'plans-new-password.log') @('--protect')
            if ($share.ExitCode -eq 0) { Ok "a share with a new password exited 0" } else { No "a share with a new password failed" }
            Expect-Plans "the old password" 401 $url $first
            Expect-Plans "the new password" 200 $url $second

            # 5. Open again.
            $share = Invoke-PlansShare (Join-Path $work 'plans-open-again.log') @('--remove-password')
            if ($share.ExitCode -eq 0) { Ok "Remove Password exited 0" } else { No "Remove Password failed" }
            Expect-Plans "open again: the list of plans" 200 $url
            Expect-Plans "open again: the answer key colleagues opened with the password" 404 "$url$key"
            $plansKept = Get-PlansCredential
            if ($plansKept -ceq 'kept') { No "Remove Password left the Credential Manager item" }
            elseif ($plansKept -cne 'none') { No "Credential Manager did not say whether Remove Password removed its item" }
            else { Ok "Remove Password removed the Credential Manager item"; $script:PlansState.stored = $false; Write-PlansSentinel }
            if ([string](@(Get-PlansMarkerValue 'address') | Select-Object -First 1) -ceq $url) { Ok "the address did not change" } else { No "the address changed" }

            # 6. Stop sharing. Gone already: nothing is left to delete.
            if ((Invoke-PlansStopLeg) -and -not (Test-Path -LiteralPath $script:PlansMarker)) { $script:PlansName = '' }
            $script:PlansLeg = 'RAN'
        }
        $first = $null; $second = $null
    }
    Restore-PlansState
}

# ------------------------------------------------------------- the pairings
# Run as the APP runs them: the primary first, then each additional, one
# launcher call apiece, each NAMING its destination (MultiDestinationDeployRunner
# loops; app-rules.json -> deployArguments pins the argument lists). Since #739
# deploy.ps1 given no destination also runs every saved leg itself - the
# offline two-folder case above proves that path - so a flagless Netlify call
# here would deploy the folder leg too, and every call is named.
Hdr "Pairing 1 of 3 - Netlify primary, a folder also"
if ($haveNetlify) {
    Remove-Item -Recurse -Force $folderTarget -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force -Path $folderTarget | Out-Null
    Set-Destination -Primary "netlify" -AdditionalJson "[{`"type`":`"local_folder`",`"path`":`"$($folderTarget.Replace('\','\\'))`"}]"
    $legOne = Run-Launcher -Script "deploy.bat" -LauncherArgs @($Course, "$Section", "--target", "netlify") -LogFile (Join-Path $work "pair1-netlify.log")
    $legTwo = Run-Launcher -Script "deploy.bat" -LauncherArgs @($Course, "$Section", "--to-folder", $folderTarget) -LogFile (Join-Path $work "pair1-folder.log")
    if ($legOne.ExitCode -eq 0 -and $legTwo.ExitCode -eq 0) { Ok "both legs exited 0" }
    else { No "a leg failed (netlify $($legOne.ExitCode), folder $($legTwo.ExitCode))" }
    $u = Url-FromLog $legOne.Log
    if ($u) {
        Note-Site $u
        Check-Url "Netlify (paired)" $u -MustEndWith "netlify.app"
        Check-PageLinks "Netlify (paired with a folder)" "$($u.TrimEnd('/'))/" netlify
        Check-SharingCard "Netlify (paired with a folder)" $u "netlify"
    } else { No "no Netlify address in the paired output" }
    Check-Folder "folder (paired)" (Join-Path $folderTarget "section$Section")
    Check-EngineFolder "the folder (paired with Netlify)" (Join-Path $folderTarget "section$Section")
    Check-NoMarkerFolder "the folder (paired with Netlify)" (Join-Path $folderTarget "section$Section")
    Check-ServedCase "the folder (paired with Netlify)" (Join-Path $folderTarget "section$Section")
} else { Skipped "Netlify + folder (no Netlify credentials)" }

Hdr "Pairing 2 of 3 - Cloudflare primary, a folder also"
if ($haveCloudflare) {
    Remove-Item -Recurse -Force $folderTarget -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force -Path $folderTarget | Out-Null
    Set-Destination -Primary "cloudflare_pages" -AdditionalJson "[{`"type`":`"local_folder`",`"path`":`"$($folderTarget.Replace('\','\\'))`"}]"
    $legOne = Run-Launcher -Script "deploy.bat" -LauncherArgs @($Course, "$Section", "--target", "cloudflare") -LogFile (Join-Path $work "pair2-cf.log")
    # Kept NOW: the folder leg below rebuilds the section before production
    # is judged, and the wait used to read the index.html it had rewritten.
    $cfSnapped = Save-CloudflareUpload "Cloudflare (paired with a folder)" $legOne.Log (Join-Path $work "cf-with-folder")
    Check-NoDelegation "Cloudflare (paired with a folder)" $legOne.Log
    $legTwo = Run-Launcher -Script "deploy.bat" -LauncherArgs @($Course, "$Section", "--to-folder", $folderTarget) -LogFile (Join-Path $work "pair2-folder.log")
    if ($legOne.ExitCode -eq 0 -and $legTwo.ExitCode -eq 0) { Ok "both legs exited 0" }
    else { No "a leg failed (cloudflare $($legOne.ExitCode), folder $($legTwo.ExitCode))" }
    $cfPaired = Url-FromLog $legOne.Log
    if ($cfPaired) {
        Note-Site $cfPaired
        Check-Url "Cloudflare (paired with a folder)" $cfPaired -MustEndWith "pages.dev"
        if ($cfSnapped) { [void](Wait-CloudflareProduction "Cloudflare (paired with a folder)" $cfPaired (Join-Path $work "cf-with-folder")) }
        Check-PageLinks "Cloudflare (paired with a folder)" "$($cfPaired.TrimEnd('/'))/" cloudflare
        Check-SharingCard "Cloudflare (paired with a folder)" $cfPaired "cloudflare_pages"
    }
    else { No "no Cloudflare address in the paired output" }
    Check-Folder "folder (paired with Cloudflare)" (Join-Path $folderTarget "section$Section")
    Check-EngineFolder "the folder (paired with Cloudflare)" (Join-Path $folderTarget "section$Section")
    Check-NoMarkerFolder "the folder (paired with Cloudflare)" (Join-Path $folderTarget "section$Section")
    Check-ServedCase "the folder (paired with Cloudflare)" (Join-Path $folderTarget "section$Section")
} else { Skipped "Cloudflare + folder (no Cloudflare credentials)" }

Hdr "Pairing 3 of 3 - Netlify primary, Cloudflare also"
if ($haveNetlify -and $haveCloudflare) {
    Set-Destination -Primary "netlify" -AdditionalJson '[{"type":"cloudflare_pages"}]'
    # Kept: an older bare custom domain is the PRIMARY's, which the next
    # Set-Destination changes.
    $netlifySettings = Join-Path $work "pair3-netlify-settings.json"
    Copy-Item -LiteralPath $config -Destination $netlifySettings
    $legOne = Measure-Deploy "Netlify, second publish" "deploy.bat" @($Course, "$Section", "--target", "netlify") (Join-Path $work "pair3-netlify.log")
    Set-Destination -Primary "cloudflare_pages"
    $legTwo = Measure-Deploy "Cloudflare, second publish" "deploy.bat" @($Course, "$Section", "--target", "cloudflare") (Join-Path $work "pair3-cf.log")
    $cfSnapped = Save-CloudflareUpload "Cloudflare (paired with Netlify)" $legTwo.Log (Join-Path $work "cf-with-netlify")
    Check-NoDelegation "Cloudflare (paired with Netlify)" $legTwo.Log
    if ($legOne.ExitCode -eq 0 -and $legTwo.ExitCode -eq 0) { Ok "both legs exited 0" }
    else { No "a leg failed (netlify $($legOne.ExitCode), cloudflare $($legTwo.ExitCode))" }
    $u1 = Url-FromLog $legOne.Log
    if ($u1) {
        Note-Site $u1
        Check-Url "Netlify (paired with Cloudflare)" $u1 -MustEndWith "netlify.app"
        Check-Engine "Netlify (paired with Cloudflare)" "$($u1.TrimEnd('/'))/"
        Check-PageLinks "Netlify (paired with Cloudflare)" "$($u1.TrimEnd('/'))/" netlify
        Check-SharingCard "Netlify (paired with Cloudflare)" $u1 "netlify" $netlifySettings
    } else { No "no Netlify address in the paired output" }
    $u2 = Url-FromLog $legTwo.Log
    if ($u2) {
        Note-Site $u2
        Check-Url "Cloudflare (paired with Netlify)" $u2 -MustEndWith "pages.dev"
        if ($cfSnapped) { [void](Wait-CloudflareProduction "Cloudflare (paired with Netlify)" $u2 (Join-Path $work "cf-with-netlify")) }
        Check-Engine "Cloudflare (paired with Netlify)" "$($u2.TrimEnd('/'))/"
        Check-PageLinks "Cloudflare (paired with Netlify)" "$($u2.TrimEnd('/'))/" cloudflare
        Check-SharingCard "Cloudflare (paired with Netlify)" $u2 "cloudflare_pages"
    } else { No "no Cloudflare address in the paired output" }
} else { Skipped "Netlify + Cloudflare (needs both sets of credentials)" }

# ------------------------------------------------------------------ finishing
$script:ReachedTheEnd = $true
# Put a first publish's surname and records back, and delete the sites it made, BEFORE the Result block, so
# the names of the sites it made can be listed in it. The finally below does
# it again, harmlessly, on every other exit path. A record still hidden fails
# the run.
Complete-FirstPublish
if (Test-AnythingHidden) { No "the section's own records could not all be put back; the file is named above" }
Hdr "Result"
Write-Host "  $($script:Pass) passed, $($script:Fail) failed, $($script:Skip) skipped"
Write-RenderedResult
if ($script:Measured.Count -gt 0) {
    Write-Host ""
    Write-Host "  Measured: publishing a site that carries the Python engine (#455), what was asked again (#740, #762), and the cold visits (#625):"
    foreach ($line in $script:Measured) { Write-Host "    $line" }
}
Write-Host "  recipe: this checkout at $($script:Commit)$(if ($script:Dirty -gt 0) { " with $($script:Dirty) uncommitted change(s)" } else { ', clean' }); $($script:MirrorChanged.Count) file(s) mirrored into the folder"
Write-Host "  runtime: $($script:Runtime)"
if ($script:SitesUsed.Count -gt 0) {
    Write-Host "  published to$(if ($FirstPublish) { ' (the sites this first-publish run made; what became of each is below)' }):"
    foreach ($site in $script:SitesUsed) { Write-Host "    $site" }
}
foreach ($line in $script:SitesReport) { Write-Host "    $line" }
Write-Host "  logs: $work"
if ($script:Fail -gt 0) {
    Write-Host "  Failures:" -ForegroundColor Red
    foreach ($f in $script:Failures) { Write-Host "    - $f" -ForegroundColor Red }
}
$shared = Write-PlansLeg
if ($script:Fail -gt 0 -or -not $shared) { exit 1 }
exit 0

}
finally {
    if ($script:PlansState) { Restore-PlansState }
    $reported = $script:SitesReport.Count
    Complete-FirstPublish
    foreach ($line in @($script:SitesReport | Select-Object -Skip $reported)) { Write-Host "  $line" }
    # Before the settings go back: taking the pages out edits the settings too.
    Remove-RenderedPages
    Restore-Config
    Restore-Stylesheet
    Stop-AnyPreview
    Remove-RunnerPage
    if ($script:Page799 -and (Test-Path -LiteralPath $script:Page799)) { Remove-Item -LiteralPath $script:Page799 -Force -ErrorAction SilentlyContinue }
    if ($script:TrailDir799) { $env:PLANTOIR_TRAIL_DIR = $script:TrailDirBefore799 }

    # DID THIS RUN ACTUALLY FINISH? Measured the hard way: a PowerShell error
    # inside Run-Launcher ended the run after four checks, printed no Result
    # block at all, and the process still exited 0 - because a script that
    # stops without an explicit `exit` exits 0, whatever went wrong on the way.
    # Anything reading the exit code, a person or a release checklist, would
    # have been told the publishing path was verified when nine tenths of it
    # never ran.
    if (-not $script:ReachedTheEnd) {
        Write-Host ""
        Write-Host "THIS RUN DID NOT FINISH - it stopped before the Result block." -ForegroundColor Red
        Write-Host "Whatever it printed above, the publishing path is NOT verified." -ForegroundColor Red
        [void](Write-PlansLeg)
        exit 1
    }
}
