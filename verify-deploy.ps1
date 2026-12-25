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
    Result block; nothing deletes them. Without it, the run publishes to the
    sites the section already has and asks nothing.
    On a first publish only, a file a brand-new site does not yet serve as
    its check wants is asked for again every 5 s for up to 60 s, and the
    Result block counts the retries per site (#743, the mac's #740).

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
function Skipped([string]$text) { $script:Skip++; Write-Host "  [skip] $text" -ForegroundColor Yellow }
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
# -FirstPublish run ONLY, a per-file fetch-back in Check-Engine that does not
# get the answer its check wants (HTTP 200, plus COEP require-corp for the
# COEP checks) is asked again every $NsPoll s until a deadline $NsWait s
# after the first ask. Each retry is written down and counted in the Result
# block, and an answer that never comes is still the check's failure, judged
# on the last answer. A plain run's sites are old, and a wrong answer from
# them is a fault, so a plain run asks once; so does the local preview on
# any run (it is no new site). Rejected: a fixed sleep after making the site
# (a guessed duration for a race that differs file by file); retrying on a
# plain run (it would hide a real 404 on a site that has existed for
# weeks). documentation/07-deployment.md -> "A brand-new site's files, asked
# again (#740)". The environment overrides exist for -SelfTest, as the
# Cloudflare wait's do, and are the mac's names.
$script:NsPoll = 5
if ($env:VERIFY_DEPLOY_NS_POLL) { $script:NsPoll = [int]$env:VERIFY_DEPLOY_NS_POLL }
$script:NsWait = 60
if ($env:VERIFY_DEPLOY_NS_WAIT) { $script:NsWait = [int]$env:VERIFY_DEPLOY_NS_WAIT }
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

# Says one fetch that was asked again, and writes it down for the Result block.
function Add-Retry([string]$Url, [int]$Tries, [int]$Waited, [bool]$Good) {
    $line = "  [again] a brand-new site: $Url needed $Tries $(if ($Tries -eq 1) { 'retry' } else { 'retries' }) over $Waited s ($(if ($Good) { 'then answered' } else { 'never answered as wanted' }))"
    $script:NsSaid += $line
    if (-not $script:Quiet) { Write-Host $line -ForegroundColor Yellow }
    $script:RetryLog += [pscustomobject]@{ Url = $Url; Tries = $Tries; Waited = $Waited; Good = $Good }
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
        $waited = [int][Math]::Floor($clock.Elapsed.TotalSeconds)
        if ($good) { break }
        if (-not $script:NsFirstPublish) { break }
        if ($Url.StartsWith('http://localhost:', [StringComparison]::OrdinalIgnoreCase)) { break }  # the preview is no new site
        if ($clock.Elapsed.TotalSeconds -ge $script:NsWait) { break }
        if ($script:NsCallClock -and $script:NsCallClock.Elapsed.TotalSeconds -ge $script:NsCallWait) { break }
        $tries++
        Wait-NsPoll
    }
    if ($tries -gt 0) { Add-Retry $Url $tries $waited $good }
    return $r
}

# One line per site for the Result block: how many of its files and pages a
# brand-new site needed asking again, and the most it took. Nothing on a
# plain run or for the preview.
function Measure-NewSiteRetries([string]$What, [string]$Base, [string]$Of = "a brand-new site's files and pages (#740, #869)",
                                [string]$Counted = 'file(s)', [string]$One = 'one file', [string]$None = 'no file') {
    if (-not $script:NsFirstPublish) { return }
    if ($Base.StartsWith('http://localhost:', [StringComparison]::OrdinalIgnoreCase)) { return }
    $mine = @($script:RetryLog | Where-Object { $_.Url.StartsWith($Base, [StringComparison]::Ordinal) })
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
    # Asked again on a first publish only, by the program's own rule and with
    # its own retry log, counted in the Result block like Check-Engine's (#877).
    $log = "$out.retries.tsv"
    $script:RetryLog = @()
    $again = if ($script:NsFirstPublish) { 'true' } else { 'false' }
    $env:PYTHONUTF8 = '1'; $env:PYTHONIOENCODING = 'utf-8'
    try {
        $p = Start-Process -FilePath $script:RuntimePython -ArgumentList @('-X', 'utf8', '-I', ('"' + $program + '"'), ('"' + $Base + '"'), $Kind,
                                                                                        $again, $script:NsPoll, $script:NsWait, ('"' + $log + '"'), $script:NsCallWait) `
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

function Check-Engine([string]$What, [string]$Base) {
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
    $r = Get-CheckedResponse 'isolated' "${Base}Runner-Deploy-Check"
    if ($r.Headers['cross-origin-opener-policy'] -match '^same-origin' -and $r.Headers['cross-origin-embedder-policy'] -match '^require-corp') {
        Ok "$What isolates the page of runnable code (COOP same-origin, COEP require-corp), so it asks for input as it runs"
    } else { No "$What does not send COOP and COEP on the page of runnable code, so it keeps the input box" }
    foreach ($name in @('pyodide/pyodide.mjs', 'pyodide/plantoir-worker.js', 'swift/plantoir-wasi.mjs', 'swift/plantoir-swift-worker.js')) {
        $r = Get-CheckedResponse 'coep' "${Base}static/$name"
        if ($r.Headers['cross-origin-embedder-policy'] -match '^require-corp') { Ok "$What sends COEP on static/$name" }
        else { No "$What sends no COEP on static/$name, which an isolated page's worker needs" }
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

# deploy.ps1's own Credential Manager class and its own name for a folder, cut
# from it, so this check cannot keep a password where the launcher would not
# look. $false when either is no longer found there.
function Initialize-Plans([string]$LauncherFile = (Join-Path $PSScriptRoot 'deploy.ps1')) {
    $script:PlansDir = Join-Path $WorkingFolder "courses\$Course\.internal\planning"
    $script:PlansMarker = Join-Path $WorkingFolder "courses\$Course\.cloudflare_sites\plans-$($script:PlansYear).json"
    $script:PlansSentinel = Join-Path $WorkingFolder "courses\.verify-deploy-plans.json"
    $launcher = [IO.File]::ReadAllText($LauncherFile) -replace "`r", ''
    $class = [regex]::Match($launcher, "(?ms)^[ \t]*\`$CredCs = @'\n(.*?)\n'@")
    $folder = [regex]::Match($launcher, "(?ms)^if \(-not \(\[System\.Management\.Automation\.PSTypeName\]'Plantoir\.PathApi'\)\.Type\) \{\n.*?^\`$WORKDIR_ID = [^\n]+")
    if (-not $class.Success -or -not $folder.Success) { return $false }
    if (-not ([Management.Automation.PSTypeName]'CredApi').Type) { Add-Type -TypeDefinition $class.Groups[1].Value -Language CSharp -IgnoreWarnings }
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
# The unit plans leg (#824) adds 40 of its own, with a stub of its own: 65.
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
    # first K requests), 404:inf, or nocoep:K (200 without COEP at first).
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
        if kind == "404" and early:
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

        $script:NsFirstPublish = $false
        $script:RetryLog = @()
        $script:NsSaid = @()
        Start-FileStub '404:2'
        $case = Measure-Case { Get-CheckedResponse '200' $script:FileStubUrl }
        if ($case.Result.Code -eq 404 -and $script:NsSaid.Count -eq 0 -and @($script:RetryLog).Count -eq 0) {
            Ok "a plain run's long-lived site answers 404: judged at once, never asked again"
        } else { No "a plain run's 404: HTTP $($case.Result.Code), said: $($script:NsSaid -join ' | ')" }
        Stop-Stub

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
        # each asked again until $NsWait: three lines, never fewer.
        $script:NsWait = 4
        Start-WholeStub '522:inf' good good
        $case = Measure-EngineOnItsOwnTime
        $failed = $case.Failures -join ' | '
        $asked = @($script:NsSaid | Where-Object { $_ -like '*Runner-Deploy-Check needed 4 retries over 4 s (never answered as wanted)*' }).Count
        if ($failed -like '*page of runnable code answered HTTP 522 or carries no runnable block*' -and
            $failed -like '*page of runnable code carries no Swift program*' -and $asked -eq 3 -and $script:NsSaid.Count -eq 3) {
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

        # A plain run's site is old: every answer is judged at once (asking a
        # just-uploaded file again on a plain run, the mac's #762, is #917).
        $script:NsFirstPublish = $false
        Start-WholeStub '404:1' good '404:1'
        $engine = Measure-Engine
        $links = Measure-Links
        if (($engine.Failures -join ' | ') -like '*page of runnable code answered HTTP 404 or carries no runnable block*' -and
            $links.Failures.Count -eq 1 -and $links.Failures[0] -like "case's page links: 2 same-site links, 1 answered 200*" -and
            $script:NsSaid.Count -eq 0 -and $script:Measured.Count -eq 0) {
            Ok "a plain run's page and link answer 404: each judged at once, never asked again"
        } else { No "a plain run's page and link: $(Get-CaseWords $engine) links: $(Get-CaseWords $links)" }
        Stop-Stub
        $script:Measured = @()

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
        $plansPort = Join-Path $st 'pport'
        $answers = Join-Path $st 'answers'
        New-Item -ItemType Directory -Force -Path $answers | Out-Null
        $script:StubProcess = Start-Process -FilePath $python -PassThru -WindowStyle Hidden -ArgumentList ('-I "' + $plansFile + '" "' + $plansPort + '" "' + $answers + '"')
        foreach ($i in 1..100) { if (Test-Path -LiteralPath $plansPort) { break }; Start-Sleep -Milliseconds 100 }
        $plansBase = "http://127.0.0.1:$(([IO.File]::ReadAllText($plansPort)).Trim())"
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
    (Join-Path $WorkingFolder "courses\$Course\section$Section\.netlify_site.json")
)
$script:Sentinel = Join-Path $WorkingFolder "courses\.verify-deploy-first-publish.json"
$script:SitesWritten = @()
$script:HideRecord = @{}
function Write-HideSentinel {
    $entries = @(foreach ($key in $script:HideRecord.Keys) { @{ path = $key; original = $script:HideRecord[$key] } })
    [IO.File]::WriteAllText($script:Sentinel, (ConvertTo-Json -InputObject @{ entries = $entries } -Depth 4), (New-Object System.Text.UTF8Encoding($false)))
}
function Test-AnythingHidden {
    if (Test-Path -LiteralPath $script:Sentinel) { return $true }
    foreach ($path in $script:FirstPublishState) { if (Test-Path -LiteralPath "$path.verify-deploy-hidden") { return $true } }
    return $false
}
function Restore-FirstPublishState {
    if (-not (Test-AnythingHidden)) { return }
    $recorded = @{}
    if (Test-Path -LiteralPath $script:Sentinel) {
        try {
            $said = Get-Content -LiteralPath $script:Sentinel -Raw -Encoding UTF8 | ConvertFrom-Json
            foreach ($entry in @($said.entries)) { if ($entry.path) { $recorded[[string]$entry.path] = [string]$entry.original } }
        } catch { }
    }
    foreach ($path in $script:FirstPublishState) {
        $hidden = "$path.verify-deploy-hidden"
        $originalIsSafe = Test-Path -LiteralPath $hidden
        $thereWasNone = $recorded[$path] -eq 'absent'
        if ((Test-Path -LiteralPath $path) -and ($originalIsSafe -or $thereWasNone)) {
            # What deploy.py wrote for the test's site. Its name is kept for
            # the Result block, then the record goes.
            try {
                $record = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
                $kind = if ($path -like '*cloudflare_sites*') { 'Cloudflare Pages project' } elseif ($path -like '*netlify*') { 'Netlify site' } else { '' }
                if ($kind -and $record.name) { $script:SitesWritten += "$kind $($record.name)" }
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
if (Test-AnythingHidden) {
    Restore-FirstPublishState
    Ok "a FIRST-publish run before this one was stopped half way: its surname and site records were put back first"
    $script:SitesWritten = @()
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
if ($haveNetlify) { Ok "Netlify credentials present" } else { Skipped "no Netlify credentials - those cases will be skipped, not failed" }
if ($haveCloudflare) { Ok "Cloudflare credentials present" } else { Skipped "no Cloudflare credentials - those cases will be skipped, not failed" }

# The unit plans leg's names, and what a run killed half way through it left.
$plansReady = $false
if ($haveCloudflare) {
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
# NO `(y/n)` CATCH-ALL, which the mac's block does carry. On this platform
# nothing in the publish path asks one: the only [Y/n] is deploy.ps1's
# course-code guard, and it cannot fire for a code that does not end in a
# digit-zero. A catch-all answering "yes" to any future question is a bet on
# nobody ever adding a destructive one.
#
# `{ENTER}` accepts the offered default rather than typing a name, which is
# the conservative choice and the mac's. On a name CONFLICT that means
# accepting `<base>-01`: deliberately matching macOS (Russell, 2026-09-09)
# rather than answering 'q' to cancel, which was the other candidate.
$script:PromptRules = @(
    @{ Pattern = 'last name.*:$';                       Reply = $script:Surname },
    @{ Pattern = 'letters only for your last name.*:$'; Reply = $script:Surname },
    @{ Pattern = 'Enter Netlify site name.*\]:$';       Reply = '{ENTER}'  },
    @{ Pattern = 'different Netlify site name.*\]:$';   Reply = '{ENTER}'  }
)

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
    "^Choose a different Netlify site name \(or 'q' to cancel\) \[[^\]]*\]:$"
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
        if ($asked -match 'different Netlify site name') { $conflicts++ }
    }

    # A name conflict means the address was taken and the run accepted
    # <base>-01, then -02... Each is a real global address. deploy.py returns at
    # the first success so one leg creates at most one site, but a run walking
    # several suffixes is worth knowing about rather than passing silently.
    if ($conflicts -gt 2) {
        No "the harness accepted $conflicts fallback site names in one leg - addresses are being taken faster than expected"
    }
}

function Check-Folder {
    param([string]$What, [string]$Path)
    if (-not (Test-Path (Join-Path $Path "index.html"))) { No "$What - no front page was written"; return }
    $pages = @(Get-ChildItem -LiteralPath $Path -Recurse -File -Filter *.html -ErrorAction SilentlyContinue)
    if ($pages.Count -eq 0) { No "$What - nothing was published"; return }
    Ok "$What - $($pages.Count) pages written, front page present"
    $dirty = @($pages | Select-String -Pattern "ws://localhost:" -List | Select-Object -First 1)
    if ($dirty.Count -gt 0) { No "$What - the published site carries the preview's live-reload client" }
    else { Ok "$What - no page carries the live-reload client" }
}

# A folder publish is sent the build's bytes: no marker, links as built. Run
# on all three folder legs here (the mac runs it on two), so it is a superset.
function Check-NoMarkerFolder([string]$What, [string]$Site) {
    $marked = @(Get-ChildItem -LiteralPath $Site -Recurse -File -ErrorAction SilentlyContinue |
                Select-String -Pattern 'data-plantoir-paths' -SimpleMatch -List | Select-Object -First 1)
    if ($marked.Count -gt 0) { No "$What carries data-plantoir-paths, which only a Netlify publish adds (#628)" }
    else { Ok "$What carries the build's links as built, with no Netlify marker (#628)" }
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
# run creates them, and nothing deletes them.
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
        if ($response.Content -match 'ws://localhost:') { No "$What is serving the preview's live-reload client" }
        else { Ok "$What carries no live-reload client" }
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
        Restore-FirstPublishState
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
        if ($r.Content -match 'ws://localhost') { Ok "the preview carries the live-reload client, as a preview should" }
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
Hdr "Destination 1 of 3 - a folder on this PC"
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

# #799: the site carries ITS OWN address. Until #799 a Cloudflare course that
# had ever been deployed to Netlify was built with the Netlify address (the
# Netlify record was read first), so its social cards named the other site,
# and deploy.py rebuilt it on every Cloudflare deploy for an address the
# rebuild never gave it. Quartz writes og:image from the build's baseUrl. A
# custom domain the course records for THIS destination (custom_domains, by
# type; the older bare string is the primary's) is the site's own address too
# (#799's third review, L1): deploy.py builds the leg for it, and the service's
# "Live URL" then differs from it, correctly.
function Check-BuiltForItsAddress([string]$Name, [string]$Url, [string]$Type) {
    $own = @(([Uri]$Url).Host)
    try {
        $saved = [IO.File]::ReadAllText($config) | ConvertFrom-Json
        $entry = $saved.custom_domains.sections.("section$Section")
        $domain = $null
        if ($entry -is [string]) { if (([string]$saved.deploy_target -eq $Type) -or (-not $saved.deploy_target -and $Type -eq 'netlify')) { $domain = $entry } }
        elseif ($entry) { $domain = [string]$entry.$Type }
        if ($domain) { $own += (($domain -replace '^(?i)https?://', '').TrimEnd('/')) }
    } catch { }
    try { $html = (Invoke-WebRequest -UseBasicParsing -TimeoutSec 30 "$($Url.TrimEnd('/'))/").Content } catch { No "$Name's front page could not be fetched to read its address"; return }
    if ($html -match 'property="og:image" content="https://([^/"]+)/') {
        $found = $Matches[1]
        if ($own -ccontains $found) { Ok "$Name's pages carry its own address ($found)" }
        else { No "$Name's pages carry another site's address ($found, not $($own -join ' or '))" }
    } else { No "$Name's front page names no address in og:image" }
}

# #799: the same site deployed again straight after, nothing changed, must
# build nothing. Before #799 every Netlify and Cloudflare deploy here rebuilt:
# deploy.py looked for the build in /tmp/quartz-builds, a folder Windows does
# not use (55 to 66 s on the Lenovo 20QES70500). With -FirstPublish the first
# deploy makes the course's hidden site records at its top, which changes the
# course folder's own time, so the next deploy builds ONCE by the contract's
# knownLimits; that run is measured, not asserted. Only for a course with ONE
# web destination: a course with two builds once per host on every deploy,
# even with nothing changed, because each site carries its own address
# (Russell's ruling on #799, 2026-11-13), so the pairings below assert nothing
# of the kind.
function Check-DeployedAgainUnchanged([string]$Name, [string]$Target) {
    $again = Measure-Deploy "$Name, the same site again, nothing changed (#799)" "deploy.bat" @($Course, "$Section", "--target", $Target) (Join-Path $work "deploy-$Target-again.log")
    $built = $again.Log -match $script:BuiltAgainLines
    if ($again.ExitCode -ne 0) { No "a second $Name deploy exited $($again.ExitCode)" }
    elseif ($FirstPublish) { $script:Measured += "$Name, the same site again after a FIRST publish: built again $built (the site records made at the course's top, knownLimits)"; Ok "a second $Name deploy after a first publish exited 0" }
    elseif ($built) { No "a second $Name deploy with nothing changed built again" }
    else { Ok "a second $Name deploy with nothing changed built nothing" }
}

Hdr "Destination 2 of 3 - Netlify"
if ($haveNetlify) {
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
        Check-BuiltForItsAddress "Netlify" $netlifyUrl "netlify"
    } else { No "no Netlify address in the output" }
    Check-DeployedAgainUnchanged "Netlify" "netlify"
} else { Skipped "Netlify (no credentials)" }

Hdr "Destination 3 of 3 - Cloudflare Pages"
if ($haveCloudflare) {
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
        Check-BuiltForItsAddress "Cloudflare Pages" $cloudflareUrl "cloudflare_pages"
    } else { No "no Cloudflare address in the output" }
    Check-DeployedAgainUnchanged "Cloudflare" "cloudflare"
} else { Skipped "Cloudflare Pages (no credentials)" }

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
    } else { No "no Netlify address in the paired output" }
    $u2 = Url-FromLog $legTwo.Log
    if ($u2) {
        Note-Site $u2
        Check-Url "Cloudflare (paired with Netlify)" $u2 -MustEndWith "pages.dev"
        if ($cfSnapped) { [void](Wait-CloudflareProduction "Cloudflare (paired with Netlify)" $u2 (Join-Path $work "cf-with-netlify")) }
        Check-Engine "Cloudflare (paired with Netlify)" "$($u2.TrimEnd('/'))/"
        Check-PageLinks "Cloudflare (paired with Netlify)" "$($u2.TrimEnd('/'))/" cloudflare
    } else { No "no Cloudflare address in the paired output" }
} else { Skipped "Netlify + Cloudflare (needs both sets of credentials)" }

# ------------------------------------------------------------------ finishing
$script:ReachedTheEnd = $true
# Put a first publish's surname and records back BEFORE the Result block, so
# the names of the sites it made can be listed in it. The finally below does
# it again, harmlessly, on every other exit path.
Restore-FirstPublishState
Hdr "Result"
Write-Host "  $($script:Pass) passed, $($script:Fail) failed, $($script:Skip) skipped"
if ($script:Measured.Count -gt 0) {
    Write-Host ""
    Write-Host "  Publishing a site that carries the Python engine (#455), measured:"
    foreach ($line in $script:Measured) { Write-Host "    $line" }
}
Write-Host "  recipe: this checkout at $($script:Commit)$(if ($script:Dirty -gt 0) { " with $($script:Dirty) uncommitted change(s)" } else { ', clean' }); $($script:MirrorChanged.Count) file(s) mirrored into the folder"
Write-Host "  runtime: $($script:Runtime)"
if ($script:SitesUsed.Count -gt 0) {
    Write-Host "  published to$(if ($FirstPublish) { ' (CREATED by this first-publish run; nothing deletes them)' }):"
    foreach ($site in $script:SitesUsed) { Write-Host "    $site" }
}
foreach ($site in $script:SitesWritten) { Write-Host "    record removed from the course: $site" }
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
    Restore-FirstPublishState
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
