<#
.SYNOPSIS
    Runs contracts/shared-rules.json -> deployTokens through the REAL
    deploy.ps1 (#921, #923, #926; the mac's scripts/test_deploy_tokens.py).

.DESCRIPTION
    No host is asked and no saved credential of this PC's is touched: the
    copy of deploy.ps1 each case runs has its Credential Manager functions and
    its one request function replaced, in front of the --token dispatch, by
    files in a scratch folder. Its Import-CredentialStore does nothing, so a
    store function left out of the stand-ins would stop the run.

    1. In this process, on the functions themselves: every paste case, every
       end-date reading, every check case, every refusal line.
    2. reachability.cases (Settings) and reachability.deployCases (a deploy's
       own paste), each through a deploy.ps1 of its own.
    3. Rows the contract cannot carry: the old tokens file in the shape
       Plantoir wrote (obfuscated), what Remove leaves of it, and the
       PLANTOIR_TOKEN_ENDS: line.

    Run by DeployTokenLauncherContractTests, one part at a time: every case
    in one go takes minutes, and a test run stops a test that is silent for
    two. Without -Part, everything runs. Prints "N passed, N failed, N
    skipped" and exits 1 on any failure.
#>
param(
    [ValidateSet('All', 'Words', 'SettingsNetlify', 'SettingsOtherHosts', 'DeploysNetlify', 'DeploysOtherHosts', 'OldTokensFile', 'StoreAndEndDates', 'SavedTokens', 'PartWayAndGitHub')]
    [string]$Part = 'All'
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$launcher = Join-Path $repo 'deploy.ps1'
$sharedRules = Get-Content -LiteralPath (Join-Path $repo 'contracts\shared-rules.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$rules = $sharedRules.deployTokens
$gitHubPages = $sharedRules.githubPages

$passed = 0; $failed = 0; $skipped = 0
function Test-Part([string]$Name) { return ($Part -eq 'All') -or ($Part -eq $Name) }
# A case's part, by its host: a host the contract adds later is in the second one.
function Test-HostPart([string]$Beginning, [string]$Service) {
    if ($Service -eq 'netlify') { return (Test-Part ($Beginning + 'Netlify')) }
    return (Test-Part ($Beginning + 'OtherHosts'))
}
function Report([string]$List, [string]$Name, [bool]$Ok, [string]$Detail = '') {
    if ($Ok) { $script:passed++ } else { $script:failed++; Write-Host ("FAIL [{0}] {1}: {2}" -f $List, $Name, $Detail) }
}
function Test-Has($Object, [string]$Name) { return ($null -ne $Object) -and ($null -ne $Object.PSObject.Properties[$Name]) }
function Get-Listed($Object, [string]$Name) { if (Test-Has $Object $Name) { foreach ($item in $Object.$Name) { $item } } }

# ---- The functions, lifted out by the parser, never by running the launcher ----
$parseErrors = $null; $tokens = $null
$tree = [System.Management.Automation.Language.Parser]::ParseFile($launcher, [ref]$tokens, [ref]$parseErrors)
foreach ($problem in $parseErrors) { Write-Host ("FAIL deploy.ps1 line {0}: {1}" -f $problem.Extent.StartLineNumber, $problem.Message) }
if ($parseErrors.Count -gt 0) { exit 1 }
foreach ($name in @('Get-TokenCheckPatterns', 'Get-TokenCheckAnswer', 'Get-TidiedToken', 'Get-CloudflareTokenStatusWord', 'Get-CloudflareTokenEnd', 'Get-GitHubTokenEnd', 'Get-DeployTokenCheck', 'Get-TokenNotSavedLines', 'Get-GitHubTokenDays', 'Get-GitHubTokenEndWords', 'Get-GitHubTokenLink')) {
    $defined = $tree.Find({ param($node) $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $name }, $true)
    if ($null -eq $defined) { throw "deploy.ps1 no longer defines $name" }
    . ([scriptblock]::Create($defined.Extent.Text))
}

# A case's answers, keyed by the address each route stands for (check.routes).
function Get-AddressesAnswered($Answers, [string]$Account) {
    $byAddress = @{}
    if ($null -eq $Answers) { return $byAddress }
    foreach ($route in $Answers.PSObject.Properties) {
        $kind = $route.Name; $value = ''
        $at = $kind.IndexOf(':')
        if ($at -ge 0) { $value = $kind.Substring($at + 1); $kind = $kind.Substring(0, $at) }
        $address = $null
        foreach ($written in $rules.check.routes.PSObject.Properties) {
            if (($written.Name -split ':')[0] -ceq $kind) { $address = [string]$written.Value }
        }
        if (-not $address) { throw "the contract names no address for $($route.Name)" }
        $address = $address.Replace('{account}', $Account).Replace('{id}', $value).Replace('{name}', $value)
        $ends = ''; if (Test-Has $route.Value 'tokenEnds') { $ends = [string]$route.Value.tokenEnds }
        $byAddress[$address] = @{ status = [int]$route.Value.status; body = [string]$route.Value.body; tokenEnds = $ends }
    }
    return $byAddress
}

# ---- 1. The pure rules ----
$script:answered = @{}
function Invoke-TokenCheck([string]$Url, [string]$Token) {
    if ($script:answered.ContainsKey($Url)) { return [pscustomobject]@{ Status = $script:answered[$Url].status; Body = $script:answered[$Url].body; TokenEnds = $script:answered[$Url].tokenEnds } }
    throw "asked $Url, which the case does not answer"
}
$settingsPath = [string]$rules.placeholders.deployingSettings.windows
function Get-FilledLine([string]$Line, [string]$Service) {
    return $Line.Replace('{service}', $Service).Replace('{deployingSettings}', $settingsPath).Replace('{machine}', 'PC')
}
if (Test-Part 'Words') {
    foreach ($case in $rules.paste.cases) {
        $got = Get-TidiedToken ([string]$case.pasted)
        $wantToken = ''; $wantProblem = ''
        if (Test-Has $case.expect 'token') { $wantToken = [string]$case.expect.token }
        if (Test-Has $case.expect 'problem') { $wantProblem = [string]$case.expect.problem }
        Report 'paste.cases' $case.name ([string]::Equals($got.Token, $wantToken, 'Ordinal') -and $got.Problem -ceq $wantProblem) "got '$($got.Token)' '$($got.Problem)'"
    }
    foreach ($case in $rules.endDate.reading.cases) {
        $status = Get-CloudflareTokenStatusWord ([string]$case.body)
        $end = Get-CloudflareTokenEnd ([string]$case.body)
        Report 'endDate.reading.cases' $case.name ($status -ceq [string]$case.expect.status -and $end -ceq [string]$case.expect.endsOn) "got '$status' '$end'"
    }
    foreach ($case in $rules.endDate.reading.githubCases) {
        $end = Get-GitHubTokenEnd ([string]$case.header)
        Report 'endDate.reading.githubCases' $case.name ($end -ceq [string]$case.endsOn) "got '$end'"
    }
    foreach ($case in $rules.check.cases) {
        $account = ''; if (Test-Has $case 'account') { $account = [string]$case.account }
        $script:answered = Get-AddressesAnswered $case.answers $account
        $got = Get-DeployTokenCheck ([string]$case.service) 'a-made-up-token' $account
        $words = @($got.Answer, $got.Problem, $got.EndsOn)
        for ($k = 0; $k -lt 3; $k++) { if (-not $words[$k]) { $words[$k] = '-' } }
        Report 'check.cases' $case.name (($words -join ' ') -ceq [string]$case.expect) "expected $($case.expect), got $($words -join ' ')"
    }
    foreach ($entry in $rules.deployTimeRefusals.lines.PSObject.Properties) {
        foreach ($service in @('Netlify', 'Cloudflare', 'GitHub')) {
            $said = @(Get-TokenNotSavedLines $entry.Name $service) -join "`n"
            $want = (Get-FilledLine ([string]$entry.Value[0]) $service) + "`n" + (Get-FilledLine ([string]$entry.Value[1]) $service)
            Report 'deployTimeRefusals.lines' "$($entry.Name), $service" ($said -ceq $want) "said: $said"
        }
    }

    # The page GitHub's token is made on, for each day the contract gives (#669).
    foreach ($case in $gitHubPages.token.link.cases) {
        # ConvertFrom-Json hands over a day as text on Windows PowerShell 5.1 and
        # as a date on newer ones.
        if ($case.today -is [datetime]) { $today = $case.today } else { $today = [datetime]::ParseExact([string]$case.today, 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture) }
        $pairs = @()
        foreach ($pair in $gitHubPages.token.link.parameters) { $pairs += ([string]$pair[0] + '=' + ([string]$pair[1]).Replace('{days}', [string]$case.days)) }
        $want = [string]$gitHubPages.token.link.base + '?' + ($pairs -join '&')
        # Late in the evening, which must not cost a day.
        $got = Get-GitHubTokenLink $today.AddHours(23)
        Report 'githubPages.token.link' ('on ' + $today.ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)) ($got -ceq $want) "got $got"
    }

    # Step 1 says when the token really ends (ruling 304.6).
    foreach ($case in @(@('2026-12-28', 'after your school year'), @('2027-06-01', 'after your school year'), @('2027-06-02', 'next June'), @('2027-06-30', 'next June'), @('2027-07-01', 'after your school year'))) {
        $got = Get-GitHubTokenEndWords ([datetime]::ParseExact($case[0], 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture))
        Report 'the end date in words' ('on ' + $case[0]) ($got -ceq $case[1]) "got $got"
    }
}

# ---- The launcher itself, with stand-ins for the store and the network ----
$goodToken = 'good-token'
$oldFileToken = 'old-file-token'
$dispatch = "# >>> TOKEN MODE DISPATCH >>>"
$buildFirst = 'if (-not $ONE_PAGE -and -not $PUT_BACK_VERSION) { Invoke-BuildFirstWhenAsked $py }'
$builder = "& `$py -u (Join-Path `$env:PLANTOIR_SCRIPTS_DIR 'deploy.py') @deployArgs"
$standIns = @'
$WORKDIR_ID = 'testwork'
$FAKE = Join-Path $ScriptDir 'fake'
function Import-CredentialStore { }
function Read-Fake([string]$Name) { $file = Join-Path $FAKE $Name; if ([IO.File]::Exists($file)) { return [IO.File]::ReadAllText($file) }; return $null }
function Write-Fake([string]$Name, [string]$Value) {
  if ([IO.File]::Exists((Join-Path $FAKE 'store-refuses'))) { throw 'the store refuses' }
  [IO.File]::WriteAllText((Join-Path $FAKE $Name), $Value)
}
function Clear-Fake([string]$Name) { if ([IO.File]::Exists((Join-Path $FAKE 'store-keeps'))) { return }; [IO.File]::Delete((Join-Path $FAKE $Name)) }
function Get-StoredTokenPresence([string]$Service) {
  if ([IO.File]::Exists((Join-Path $FAKE 'store-does-not-answer'))) { return -1 }
  if ([IO.File]::Exists((Join-Path $FAKE ('store-' + $Service)))) { return 1 }
  return 0
}
function Get-TokenFromCredMan { Read-Fake 'store-netlify' }
function Set-TokenInCredMan([string]$token) { Write-Fake 'store-netlify' $token }
function Remove-TokenInCredMan { Clear-Fake 'store-netlify' }
function Get-CfTokenFromCredMan { Read-Fake 'store-cloudflare' }
function Set-CfTokenInCredMan([string]$token) { Write-Fake 'store-cloudflare' $token }
function Remove-CfTokenInCredMan { Clear-Fake 'store-cloudflare' }
function Get-GitHubTokenFromCredMan { Read-Fake 'store-github' }
function Set-GitHubTokenInCredMan([string]$token) { Write-Fake 'store-github' $token }
function Remove-GitHubTokenInCredMan { Clear-Fake 'store-github' }
function Get-CfAccountFromCredMan { Read-Fake 'store-account' }
function Set-CfAccountInCredMan([string]$id) { [IO.File]::WriteAllText((Join-Path $FAKE 'store-account'), $id) }
function Remove-CfAccountInCredMan { Clear-Fake 'store-account' }
function Get-CloudflareAccountId([string]$token) { [IO.File]::AppendAllText((Join-Path $FAKE 'requests'), "UNEXPECTED accounts`n"); return $null }
function Read-PastedToken([string]$Id, [string]$Question, [string]$WhatToDo) { Assert-CanAsk $Id $Question $WhatToDo; [IO.File]::WriteAllText((Join-Path $FAKE 'asked'), $Question); return (Read-Fake 'paste') }
function Invoke-TokenCheck([string]$Url, [string]$Token, [string]$Sent = '') {
  $line = $Url
  if (@('good-token', 'old-file-token') -cnotcontains $Token) { $line = 'WRONG-TOKEN ' + $Url }
  $found = $null
  foreach ($route in @((Read-Fake 'answers' | ConvertFrom-Json).routes)) { if ($null -ne $route -and $route.address -ceq $Url) { $found = $route } }
  if ($null -eq $found) { $line = 'UNEXPECTED ' + $Url }
  # A repository is only ever asked for with no name, so none can be made.
  if (($Url -ceq 'https://api.github.com/user/repos') -ne ($Sent -ceq '{}')) { $line = 'UNEXPECTED ' + $Url + ' sent ' + $Sent }
  [IO.File]::AppendAllText((Join-Path $FAKE 'requests'), $line + "`n")
  if ($null -eq $found) { return [pscustomobject]@{ Status = 0; Body = ''; TokenEnds = '' } }
  return [pscustomobject]@{ Status = [int]$found.status; Body = [string]$found.body; TokenEnds = [string]$found.tokenEnds }
}

'@
$source = [IO.File]::ReadAllText($launcher)
$planShare = "`n    & `$py -u `$sharePlan '--host-os' 'windows' '--course' `$COURSE_CODE @planArgs"
foreach ($anchor in @(($dispatch + "`n"), $buildFirst, $builder, $planShare)) {
    if (($source.Replace("`r`n", "`n").Split([string[]]@($anchor), 'None').Count - 1) -ne 1) { throw "deploy.ps1 no longer carries, once: $anchor" }
}
$copy = $source.Replace("`r`n", "`n").Replace($dispatch, $standIns + $dispatch).Replace($buildFirst, '').Replace($builder, "Write-Host 'REACHED-THE-WEBSITE-BUILDER'; exit 0").Replace($planShare, "`n    Write-Host 'REACHED-THE-WEBSITE-BUILDER'; exit 0")

$scratch = Join-Path ([IO.Path]::GetTempPath()) ('deploy-tokens-' + [Guid]::NewGuid().ToString('N'))
$savedEnvironment = @{}
foreach ($name in @('LOCALAPPDATA', 'PLANTOIR_RUNTIME', 'PLANTOIR_TRAIL_DIR')) { $savedEnvironment[$name] = [Environment]::GetEnvironmentVariable($name) }

function New-WorkingFolder {
    $script:folder = Join-Path $scratch ([Guid]::NewGuid().ToString('N').Substring(0, 8))
    foreach ($inside in @('fake', 'courses\.internal', 'home', 'runtime', 'trail', 'scripts')) { $null = [IO.Directory]::CreateDirectory((Join-Path $script:folder $inside)) }
    [IO.File]::WriteAllText((Join-Path $script:folder 'runtime\manifest.json'), '{}')
    [IO.File]::WriteAllText((Join-Path $script:folder 'deploy.ps1'), $copy, (New-Object Text.UTF8Encoding($false)))
    $env:LOCALAPPDATA = Join-Path $script:folder 'home'
    $env:PLANTOIR_RUNTIME = Join-Path $script:folder 'runtime'
    $env:PLANTOIR_TRAIL_DIR = Join-Path $script:folder 'trail'
    Set-Answers @{}
}
function Set-Answers($ByAddress) {
    $routes = @()
    foreach ($address in $ByAddress.Keys) { $routes += [pscustomobject]@{ address = $address; status = $ByAddress[$address].status; body = $ByAddress[$address].body; tokenEnds = [string]$ByAddress[$address].tokenEnds } }
    [IO.File]::WriteAllText((Join-Path $folder 'fake\answers'), ([pscustomobject]@{ routes = $routes } | ConvertTo-Json -Depth 5))
}
function Write-Inside([string]$Relative, [string]$Text) {
    $path = Join-Path $folder $Relative
    $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
    [IO.File]::WriteAllText($path, $Text)
}
function Get-Fake([string]$Name) { $path = Join-Path $folder ('fake\' + $Name); if ([IO.File]::Exists($path)) { return [IO.File]::ReadAllText($path) }; return '' }
function Get-Requests { return @((Get-Fake 'requests') -split "`n" | Where-Object { $_ }) }

function Write-Marker([string]$Service, [string]$Place, [string]$Value, [string]$Suffix = '', [string]$Owner = '') {
    $course, $section = $Place -split '/'
    # As deploy.py writes it, with a nested id further in.
    if ($Service -eq 'netlify') { Write-Inside "courses\$course\.netlify_sites\section$section$Suffix.json" "{`n  `"id`": `"$Value`",`n  `"published_deploy`": {`n    `"id`": `"a-deploy-not-the-site`"`n  }`n}" }
    elseif ($Service -eq 'github') { Write-Inside "courses\$course\.github_sites\section$section$Suffix.json" "{`n  `"name`": `"$Value`",`n  `"owner`": `"$Owner`",`n  `"id`": 1515859978,`n  `"address`": `"$Owner.github.io/$Value`"`n}" }
    else { Write-Inside "courses\$course\.cloudflare_sites\section$section$Suffix.json" "{`n  `"name`": `"$Value`"`n}" }
}
# The old Netlify place. On Windows deploy.py reads it in the builds folder
# (file-formats.json -> firstDeployMarkers.releasedWhenASectionRollsOver).
function Write-OldPlaceMarker([string]$Place, [string]$Value) {
    $course, $section = $Place -split '/'
    # On the Mac the old place is inside the course's folder; here it is not, so
    # the course is made too. What a REMOVED course left behind is never tried.
    $null = [IO.Directory]::CreateDirectory((Join-Path $folder "courses\$course"))
    Write-Inside "home\Plantoir\builds\testwork\$course\section$section\.netlify_site.json" "{`n  `"id`": `"$Value`"`n}"
}
function Write-PlanMarker($Marker, [string]$Course) {
    $text = "{`n  `"documents`" : {`n    `"Unit 1\/plan.md`" : `"shared`"`n  }`n}"
    if (Test-Has $Marker 'value') { $text = "{`n  `"name`": `"$($Marker.value)`",`n  `"year`": $($Marker.year)`n}" }
    Write-Inside "courses\$Course\.cloudflare_sites\plans-$($Marker.year).json" $text
}
function Write-OldTokensFile([string]$Token, [bool]$Obfuscated, [bool]$WithAnotherKey = $false) {
    if (-not $Obfuscated) { Write-Inside 'courses\.internal\tokens.json' ("{`"netlify_token`": `"$Token`"}"); return }
    [byte[]]$key = @(7, 200, 13, 99, 41, 250, 3)
    [byte[]]$plain = [Text.Encoding]::UTF8.GetBytes($Token)
    [byte[]]$hidden = New-Object byte[] $plain.Length
    for ($k = 0; $k -lt $plain.Length; $k++) { $hidden[$k] = $plain[$k] -bxor $key[$k % $key.Length] }
    Write-Inside 'courses\.internal\tokens.json' ('{"tokens": {"netlify": {"obf": "' + [Convert]::ToBase64String($hidden) + '"}}}')
    if ($WithAnotherKey) { [byte[]]$key = @(1, 2, 255, 128) }
    [IO.File]::WriteAllBytes((Join-Path $folder 'courses\.internal\.key'), $key)
}
$oldTokensFile = 'courses\.internal\tokens.json'

function Invoke-Launcher([string[]]$Arguments, [string]$Pasted = '') {
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = 'powershell.exe'
    # Each argument here is a plain word: no quoting is needed but the path's.
    $info.Arguments = '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + (Join-Path $folder 'deploy.ps1') + '" ' + ($Arguments -join ' ')
    $info.WorkingDirectory = $folder
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.RedirectStandardInput = $true
    $info.StandardOutputEncoding = [Text.Encoding]::UTF8
    $process = [Diagnostics.Process]::Start($info)
    $out = $process.StandardOutput.ReadToEndAsync(); $err = $process.StandardError.ReadToEndAsync()
    # As bytes: the app hands the paste over as UTF-8, whatever the code page.
    [byte[]]$bytes = [Text.Encoding]::UTF8.GetBytes($Pasted)
    try { if ($bytes.Length -gt 0) { $process.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length) }; $process.StandardInput.Close() } catch { }
    if (-not $process.WaitForExit(60000)) { try { $process.Kill() } catch { }; return [pscustomobject]@{ Code = -1; Out = 'TIMED OUT'; Err = '' } }
    $process.WaitForExit()
    return [pscustomobject]@{ Code = $process.ExitCode; Out = [string]$out.Result; Err = [string]$err.Result }
}

# What is wrong with a run whichever way it ended, or ''.
function Get-Leak($Run) {
    $everything = $Run.Out + $Run.Err
    foreach ($file in [IO.Directory]::GetFiles((Join-Path $folder 'trail'), '*', 'AllDirectories')) { $everything += [IO.File]::ReadAllText($file) }
    foreach ($secret in @($goodToken, $oldFileToken)) { if ($everything.Contains($secret)) { return 'a token was printed or logged' } }
    foreach ($request in @(Get-Requests)) { if ($request -match '^(UNEXPECTED|WRONG-TOKEN) ') { return $request } }
    return ''
}
# Whether a --token run answered exactly one line, as expected; '' when it did.
function Get-WrongAnswer($Run, $Expect) {
    $leak = Get-Leak $Run
    if ($leak) { return $leak }
    $lines = @($Run.Out -split "`r?`n" | Where-Object { $_ })
    if ($Run.Code -ne 0 -or $lines.Count -ne 1 -or $Run.Err.Trim()) { return "exit $($Run.Code), said: $($Run.Out) $($Run.Err)" }
    $got = $lines[0] | ConvertFrom-Json
    $names = @($got.PSObject.Properties | ForEach-Object { $_.Name }) -join ' '
    if ($names -cne 'saved answer endsOn problem unreachable unchecked') { return "the line's fields are: $names" }
    $wanted = "$($Expect.saved)|$($Expect.answer)|$($Expect.endsOn)|$($Expect.problem)|$(@(Get-Listed $Expect 'unreachable') -join ',')|$(@(Get-Listed $Expect 'unchecked') -join ',')"
    $heard = "$($got.saved)|$($got.answer)|$($got.endsOn)|$($got.problem)|$(@($got.unreachable) -join ',')|$(@($got.unchecked) -join ',')"
    if ($heard -cne $wanted) { return "expected $wanted, got $heard" }
    return ''
}

try {
    # ---- 2a. Settings ----
    foreach ($case in $rules.reachability.cases) {
        if (-not (Test-HostPart 'Settings' ([string]$case.service))) { continue }
        New-WorkingFolder
        $service = [string]$case.service
        $account = ''; if (Test-Has $case 'account') { $account = [string]$case.account }
        Set-Answers (Get-AddressesAnswered $case.answers $account)
        foreach ($marker in @(Get-Listed $case 'markers')) { $owner = ''; if (Test-Has $marker 'owner') { $owner = [string]$marker.owner }; Write-Marker $service $marker.place $marker.value '' $owner }
        foreach ($marker in @(Get-Listed $case 'releasedMarkers')) { Write-Marker $service $marker.place $marker.value ('.previous-' + $marker.stamp) }
        foreach ($marker in @(Get-Listed $case 'legacyMarkers')) { Write-OldPlaceMarker $marker.place $marker.value }
        foreach ($marker in @(Get-Listed $case 'planMarkers')) { Write-PlanMarker $marker $marker.course }
        foreach ($marker in @(Get-Listed $case 'unreadableMarkers')) {
            $course, $section = $marker.place -split '/'
            $kept = '.netlify_sites'; if ($service -eq 'cloudflare') { $kept = '.cloudflare_sites' }
            Write-Inside "courses\$course\$kept\section$section.json" 'not json {'
        }
        if ((Test-Has $case 'saved') -and $case.saved) { Write-Inside "fake\store-$service" $goodToken }
        if ((Test-Has $case 'oldTokensFile') -and $case.oldTokensFile) { Write-OldTokensFile $oldFileToken $false }
        Write-Inside 'fake\store-account' 'the-saved-account'
        $arguments = @('--token', [string]$case.action, '--target', $service)
        if ($account) { $arguments += @('--account', $account) }
        if ((Test-Has $case 'useAnyway') -and $case.useAnyway) { $arguments += '--use-anyway' }
        $pasted = ''
        if ($case.action -eq 'save') { $pasted = $goodToken; if (Test-Has $case 'pasted') { $pasted = [string]$case.pasted } }
        $run = Invoke-Launcher $arguments $pasted
        $wrong = Get-WrongAnswer $run $case.expect
        if (-not $wrong -and (Test-Has $case 'stored') -and ([bool](Get-Fake "store-$service") -ne [bool]$case.stored)) { $wrong = 'the store holds the wrong thing' }
        if (-not $wrong -and (Get-Fake 'store-account') -cne 'the-saved-account') { $wrong = 'the saved Account ID was touched' }
        if (-not $wrong -and (Test-Has $case 'requests') -and @(Get-Requests).Count -ne [int]$case.requests) { $wrong = "made $(@(Get-Requests).Count) requests" }
        Report 'reachability.cases' $case.name (-not $wrong) $wrong
    }

    # ---- 2b. A deploy's own paste ----
    function Invoke-Deploy([string]$Service, [string]$Course, [string]$Section, [string]$Account, [string[]]$More = @()) {
        Write-Inside "courses\$Course\course_config.json" "{`"course_code`":`"$Course`"}"
        Write-Inside "home\Plantoir\builds\testwork\$Course\section$Section\public\index.html" '<html>a built site</html>'
        $arguments = @($Course, $Section, '--target', $Service)
        if ($Account) { $arguments += @('--account', $Account) }
        return (Invoke-Launcher ($arguments + $More))
    }
    # A bothForms case is run with each shape the old tokens file was found in.
    $deployRuns = @()
    foreach ($case in $rules.reachability.deployCases) {
        $deployRuns += [pscustomobject]@{ Case = $case; Obfuscated = $false }
        if ((Test-Has $case 'bothForms') -and $case.bothForms) { $deployRuns += [pscustomobject]@{ Case = $case; Obfuscated = $true } }
    }
    foreach ($deployRun in $deployRuns) {
        $case = $deployRun.Case
        if (-not (Test-HostPart 'Deploys' ([string]$case.service))) { continue }
        $sharesPlans = (Test-Has $case 'plans') -and $case.plans
        New-WorkingFolder
        $service = [string]$case.service
        $serviceName = 'Netlify'; if ($service -eq 'cloudflare') { $serviceName = 'Cloudflare' }; if ($service -eq 'github') { $serviceName = 'GitHub' }
        $account = ''; if (Test-Has $case 'account') { $account = [string]$case.account }
        Set-Answers (Get-AddressesAnswered $case.answers $account)
        if (Test-Has $case 'marker') {
            if ((Test-Has $case 'legacyMarker') -and $case.legacyMarker) { Write-OldPlaceMarker $case.section $case.marker }
            else { $owner = ''; if (Test-Has $case 'owner') { $owner = [string]$case.owner }; Write-Marker $service $case.section $case.marker '' $owner }
        }
        if ((Test-Has $case 'storeRefuses') -and $case.storeRefuses) { Write-Inside 'fake\store-refuses' '' }
        $usesTheOldFile = (Test-Has $case 'oldTokensFile') -and $case.oldTokensFile
        $tokenKept = $goodToken
        if ($usesTheOldFile) { Write-OldTokensFile $oldFileToken $deployRun.Obfuscated; $tokenKept = $oldFileToken }
        $pasted = $goodToken; if (Test-Has $case 'pasted') { $pasted = [string]$case.pasted }
        Write-Inside 'fake\paste' $pasted
        $course, $section = ([string]$case.section) -split '/'
        if (Test-Has $case 'planMarker') { Write-PlanMarker $case.planMarker $course }
        if ($sharesPlans) {
            # A share of unit plans needs the course, not a built section.
            Write-Inside "courses\$course\course_config.json" "{`"course_code`":`"$course`"}"
            $run = Invoke-Launcher @($course, '--plans', '--target', $service, '--account', $account)
        } else {
            $run = Invoke-Deploy $service $course $section $account
        }
        $said = $run.Out.Replace("`r`n", "`n")
        $wrong = Get-Leak $run
        if (-not $wrong -and $run.Code -ne [int]$case.expect.exit) { $wrong = "exit $($run.Code)" }
        if (-not $wrong -and $said.Contains('REACHED-THE-WEBSITE-BUILDER') -ne ([int]$case.expect.exit -eq 0)) { $wrong = 'it went on, or stopped, wrongly' }
        if (-not $wrong -and $case.expect.refusal) {
            $lines = $rules.deployTimeRefusals.lines.([string]$case.expect.refusal)
            if (-not $said.Contains((Get-FilledLine $lines[0] $serviceName) + "`n" + (Get-FilledLine $lines[1] $serviceName))) { $wrong = 'the two lines were not said' }
        }
        if (-not $wrong -and -not $case.expect.refusal -and $said.Contains('saved as your token')) { $wrong = 'a refusal was said' }
        if (-not $wrong -and (Test-Has $case 'says') -and -not $said.Contains([string]$case.says)) { $wrong = "it did not say: $($case.says)" }
        $kept = Get-Fake "store-$service"
        if (-not $wrong -and ($kept -ceq $tokenKept) -ne [bool]$case.expect.stored) { $wrong = "the store holds '$kept'" }
        if (-not $wrong -and $service -eq 'cloudflare' -and $case.expect.stored -and -not $said.Contains("PLANTOIR_TOKEN_ENDS: cloudflare none`n")) { $wrong = 'the end-date line was not said' }
        if (-not $wrong -and $service -eq 'github' -and $case.expect.stored -and -not $said.Contains("PLANTOIR_TOKEN_ENDS: github none`n")) { $wrong = 'the end-date line was not said' }
        if (-not $wrong -and $usesTheOldFile -and (Get-Fake 'asked')) { $wrong = 'it asked for a token' }
        if (-not $wrong -and (Test-Has $case.expect 'oldFileKeepsIt') -and [IO.File]::Exists((Join-Path $folder $oldTokensFile)) -ne [bool]$case.expect.oldFileKeepsIt) { $wrong = 'the old tokens file is wrong' }
        if ($wrong) { $wrong = "$wrong; said: $said $($run.Err)" }
        $form = ''; if ($deployRun.Obfuscated) { $form = ' (the form Plantoir wrote)' }
        Report 'reachability.deployCases' ($case.name + $form) (-not $wrong) $wrong
    }

    # ---- 3. What the contract cannot carry ----
    $netlifyUser = [string]$rules.check.routes.netlifyUser
    $cloudflareVerify = [string]$rules.check.routes.cloudflareVerify
    $gitHubUser = [string]$rules.check.routes.githubUser
    $netlifyYes = @{ status = 200; body = '{"id":"5f1e"}' }
    $noAnswer = @{ status = 0; body = '' }
    $netlifyNo = @{ status = 401; body = '{"code":401,"message":"Access Denied"}' }
    $anAccount = '0123456789abcdef0123456789abcdef'

    if (Test-Part 'OldTokensFile') {
        foreach ($obfuscated in @($true, $false)) {
            $shape = 'plain'; if ($obfuscated) { $shape = 'obfuscated' }

            New-WorkingFolder
            Write-OldTokensFile $oldFileToken $obfuscated
            Set-Answers @{ $netlifyUser = $noAnswer }
            $status = Invoke-Launcher @('--token', 'status', '--target', 'netlify')
            $wrong = Get-WrongAnswer $status ([pscustomobject]@{ saved = $true; answer = 'unheard'; endsOn = $null; problem = $null })
            Report 'oldTokensFile' "$shape, not heard: Settings says it is still there" (-not $wrong) $wrong
            Write-Inside 'fake\paste' $goodToken
            $run = Invoke-Deploy 'netlify' 'ICS3U' '1' ''
            $ok = $run.Code -eq 1 -and $run.Out.Contains('Plantoir could not reach Netlify to check the saved token') -and -not (Get-Fake 'asked') -and [IO.File]::Exists((Join-Path $folder $oldTokensFile)) -and -not (Get-Leak $run)
            Report 'oldTokensFile' "$shape, not heard: the deploy stops, asks for nothing and keeps the file" $ok "exit $($run.Code), said: $($run.Out) $($run.Err)"

            New-WorkingFolder
            Write-OldTokensFile $oldFileToken $obfuscated
            Set-Answers @{ $netlifyUser = $netlifyYes }
            $run = Invoke-Deploy 'netlify' 'ICS3U' '1' ''
            $ok = $run.Code -eq 0 -and (Get-Fake 'store-netlify') -ceq $oldFileToken -and -not [IO.File]::Exists((Join-Path $folder $oldTokensFile)) -and -not (Get-Leak $run)
            Report 'oldTokensFile' "$shape, accepted: the deploy moves it into the store" $ok "exit $($run.Code), said: $($run.Out) $($run.Err)"

            New-WorkingFolder
            Write-OldTokensFile $oldFileToken $obfuscated
            Set-Answers @{ $netlifyUser = $netlifyYes }
            Write-Inside 'fake\store-refuses' ''
            $run = Invoke-Deploy 'netlify' 'ICS3U' '1' ''
            $ok = $run.Code -eq 1 -and $run.Out.Contains((Get-FilledLine $rules.deployTimeRefusals.lines.couldNotSave[0] 'Netlify')) -and [IO.File]::Exists((Join-Path $folder $oldTokensFile)) -and -not (Get-Leak $run)
            Report 'oldTokensFile' "$shape, the store refuses it: said, and the file keeps it" $ok "exit $($run.Code), said: $($run.Out) $($run.Err)"

            New-WorkingFolder
            Write-OldTokensFile $oldFileToken $obfuscated
            Set-Answers @{ $netlifyUser = $netlifyYes }
            $null = Invoke-Launcher @('--token', 'remove', '--target', 'netlify')
            $wrong = Get-WrongAnswer (Invoke-Launcher @('--token', 'status', '--target', 'netlify')) ([pscustomobject]@{ saved = $false; answer = 'notSaved'; endsOn = $null; problem = $null })
            Report 'oldTokensFile' "$shape, removed: Settings then says there is none" (-not $wrong) $wrong
        }

        New-WorkingFolder
        Write-OldTokensFile $oldFileToken $true $true
        $wrong = Get-WrongAnswer (Invoke-Launcher @('--token', 'status', '--target', 'netlify')) ([pscustomobject]@{ saved = $false; answer = 'notSaved'; endsOn = $null; problem = $null })
        Report 'oldTokensFile' 'a key file that does not fit it is no token, not a service that did not answer' (-not $wrong) $wrong

        New-WorkingFolder
        Write-OldTokensFile $oldFileToken $false
        Write-Inside $oldTokensFile '{"netlify_token": "old-file-token", "another_service": "kept"}'
        $null = Invoke-Launcher @('--token', 'remove', '--target', 'netlify')
        $left = ''; if ([IO.File]::Exists((Join-Path $folder $oldTokensFile))) { $left = [IO.File]::ReadAllText((Join-Path $folder $oldTokensFile)) }
        Report 'oldTokensFile' 'removing keeps what is not Netlify''s' ($left.Contains('kept') -and -not $left.Contains($oldFileToken)) "left: $left"
    }

    if (Test-Part 'StoreAndEndDates') {
        # A removal says it only when it is so.
        foreach ($service in @('netlify', 'cloudflare', 'github')) {
            New-WorkingFolder
            Write-Inside "fake\store-$service" $goodToken
            Write-Inside 'fake\store-keeps' ''
            $run = Invoke-Launcher @('--token', 'remove', '--target', $service)
            Report 'tokenMode' "remove, ${service}: a store that keeps the token is not called empty" ($run.Code -eq 1 -and -not $run.Out.Contains('{') -and -not (Get-Leak $run)) "exit $($run.Code), said: $($run.Out)"
        }
        New-WorkingFolder
        Write-OldTokensFile $oldFileToken $false
        $heldOpen = [IO.File]::Open((Join-Path $folder $oldTokensFile), 'Open', 'Read', 'Read')
        try { $run = Invoke-Launcher @('--token', 'remove', '--target', 'netlify') } finally { $heldOpen.Dispose() }
        Report 'tokenMode' 'remove, netlify: an old tokens file another program holds is not called empty' ($run.Code -eq 1 -and -not $run.Out.Contains('{') -and -not (Get-Leak $run)) "exit $($run.Code), said: $($run.Out)"

        # The old Netlify place: passed over beside a live marker, and in a course
        # that is gone. The website it names answers no.
        foreach ($hasALiveOne in @($true, $false)) {
            New-WorkingFolder
            $site = [string]$rules.check.routes.'netlifySite:{id}'
            $answers = @{ $netlifyUser = $netlifyYes; $site.Replace('{id}', 'old-place-site') = @{ status = 404; body = '{"code":404,"message":"Not Found"}' } }
            $name = 'an old marker a removed course left behind is not tried'; $asked = 1
            Write-OldPlaceMarker 'ICS3U/4' 'old-place-site'
            if ($hasALiveOne) {
                $name = 'an old marker beside a live one is not tried'; $asked = 2
                Write-Marker 'netlify' 'ICS3U/4' 'live-site'
                $answers[$site.Replace('{id}', 'live-site')] = @{ status = 200; body = '{"id":"live-site"}' }
            } else { [IO.Directory]::Delete((Join-Path $folder 'courses\ICS3U'), $true) }
            Set-Answers $answers
            $wrong = Get-WrongAnswer (Invoke-Launcher @('--token', 'save', '--target', 'netlify') $goodToken) ([pscustomobject]@{ saved = $true; answer = 'accepted'; endsOn = $null; problem = $null })
            if (-not $wrong -and @(Get-Requests).Count -ne $asked) { $wrong = "made $(@(Get-Requests).Count) requests" }
            Report 'oldMarkerPlace' $name (-not $wrong) $wrong
        }

        # The end-date line, from the saved token's own check.
        foreach ($row in @(
            @{ name = 'a saved token with an end date'; answer = @{ status = 200; body = '{"result":{"status":"active","expires_on":"2027-07-01T00:00:00Z"},"success":true}' }; exit = 0; line = 'PLANTOIR_TOKEN_ENDS: cloudflare 2027-07-01T00:00:00Z' },
            @{ name = 'a saved token with none'; answer = @{ status = 200; body = '{"result":{"status":"active"},"success":true}' }; exit = 0; line = 'PLANTOIR_TOKEN_ENDS: cloudflare none' },
            @{ name = 'a refused token is cleared, and nobody is there to paste another'; answer = @{ status = 401; body = '{"success":false,"errors":[]}' }; exit = 3; line = 'PLANTOIR_TOKEN_ENDS: cloudflare cleared' },
            @{ name = 'a token that could not be checked says nothing'; answer = $noAnswer; exit = 1; line = '' }
        )) {
            New-WorkingFolder
            Write-Inside 'fake\store-cloudflare' $goodToken
            Set-Answers @{ $cloudflareVerify = $row.answer }
            $run = Invoke-Deploy 'cloudflare' 'MPM2D' '3' $anAccount @('--non-interactive')
            $said = @($run.Out -split "`r?`n" | Where-Object { $_ -like '*PLANTOIR_TOKEN_ENDS:*' }) -join '|'
            Report 'endDate.marker' $row.name ($run.Code -eq $row.exit -and $said -ceq $row.line -and -not (Get-Leak $run)) "exit $($run.Code), said '$said' in: $($run.Out) $($run.Err)"
        }

        # GitHub's, whose date comes in the answer's header (#1275).
        foreach ($row in @(
            @{ name = 'a saved GitHub token with an end date'; answer = @{ status = 200; body = '{"login":"quill","id":583231}'; tokenEnds = '2027-07-31 04:00:00 UTC' }; exit = 0; line = 'PLANTOIR_TOKEN_ENDS: github 2027-07-31T04:00:00Z' },
            @{ name = 'a refused GitHub token is cleared'; answer = @{ status = 401; body = '{"message":"Bad credentials"}' }; exit = 3; line = 'PLANTOIR_TOKEN_ENDS: github cleared' },
            @{ name = 'a GitHub token that could not be checked says nothing'; answer = $noAnswer; exit = 1; line = '' }
        )) {
            New-WorkingFolder
            Write-Inside 'fake\store-github' $goodToken
            Set-Answers @{ $gitHubUser = $row.answer }
            $run = Invoke-Deploy 'github' 'MPM2D' '3' '' @('--non-interactive')
            $said = @($run.Out -split "`r?`n" | Where-Object { $_ -like '*PLANTOIR_TOKEN_ENDS:*' }) -join '|'
            Report 'endDate.marker' $row.name ($run.Code -eq $row.exit -and $said -ceq $row.line -and -not (Get-Leak $run)) "exit $($run.Code), said '$said' in: $($run.Out) $($run.Err)"
        }

        # Cloudflare's two saves at a deploy, each refused by the store.
        foreach ($hasAWebsite in @($false, $true)) {
            New-WorkingFolder
            $answers = @{ $cloudflareVerify = @{ status = 200; body = '{"result":{"status":"active"},"success":true}' } }
            $name = 'a Cloudflare paste the store refuses, nothing deployed yet'
            if ($hasAWebsite) {
                $name = 'a Cloudflare paste the store refuses, deployed before'
                Write-Marker 'cloudflare' 'MPM2D/3' 'mpm2d-s3-2026'
                $answers["https://api.cloudflare.com/client/v4/accounts/$anAccount/pages/projects/mpm2d-s3-2026"] = @{ status = 200; body = '{"success":true}' }
            }
            Set-Answers $answers
            Write-Inside 'fake\store-refuses' ''
            Write-Inside 'fake\paste' $goodToken
            $run = Invoke-Deploy 'cloudflare' 'MPM2D' '3' $anAccount
            Report 'storeRefuses' $name ($run.Code -eq 1 -and $run.Out.Contains((Get-FilledLine $rules.deployTimeRefusals.lines.couldNotSave[0] 'Cloudflare')) -and -not (Get-Leak $run)) "exit $($run.Code), said: $($run.Out) $($run.Err)"
        }
    }

    if (Test-Part 'SavedTokens') {
        # --token saved (#1129): the store alone, and no request.
        foreach ($service in @('netlify', 'cloudflare', 'github')) {
            foreach ($row in @(
                @{ name = 'nothing saved'; file = ''; saved = $false; answer = 'notSaved' },
                @{ name = 'saved'; file = "store-$service"; saved = $true; answer = 'notChecked' },
                @{ name = 'the store did not answer'; file = 'store-does-not-answer'; saved = $false; answer = 'unheard' }
            )) {
                New-WorkingFolder
                if ($row.file) { Write-Inside ('fake\' + $row.file) $goodToken }
                $wrong = Get-WrongAnswer (Invoke-Launcher @('--token', 'saved', '--target', $service)) ([pscustomobject]@{ saved = $row.saved; answer = $row.answer; endsOn = $null; problem = $null })
                if (-not $wrong -and @(Get-Requests).Count -ne 0) { $wrong = 'it asked a service' }
                Report 'tokenMode' "saved, ${service}: $($row.name)" (-not $wrong) $wrong
            }
            New-WorkingFolder
            Write-Inside 'fake\store-does-not-answer' ''
            $run = Invoke-Launcher @('--token', 'status', '--target', $service)
            Report 'tokenMode' "status, ${service}: a store that did not answer is not called empty" ($run.Code -eq 1 -and -not $run.Out.Contains('{')) "exit $($run.Code), said: $($run.Out)"
        }
        foreach ($obfuscated in @($true, $false)) {
            New-WorkingFolder
            Write-OldTokensFile $oldFileToken $obfuscated
            $wrong = Get-WrongAnswer (Invoke-Launcher @('--token', 'saved', '--target', 'netlify')) ([pscustomobject]@{ saved = $true; answer = 'notChecked'; endsOn = $null; problem = $null })
            Report 'tokenMode' "saved, netlify: the old tokens file counts (obfuscated: $obfuscated)" (-not $wrong) $wrong
        }
    }

    if (Test-Part 'PartWayAndGitHub') {
        # A deploy the app started never asks part-way (deployTokens.partWay).
        foreach ($service in @('netlify', 'cloudflare', 'github')) {
            foreach ($wasSaved in @($true, $false)) {
                New-WorkingFolder
                $need = 'Netlify token'; $check = $netlifyUser; $no = $netlifyNo
                if ($service -eq 'cloudflare') { $need = 'Cloudflare token'; $check = $cloudflareVerify; $no = @{ status = 401; body = '{"success":false,"errors":[]}' } }
                if ($service -eq 'github') { $need = 'GitHub token'; $check = $gitHubUser; $no = @{ status = 401; body = '{"message":"Bad credentials"}' } }
                Set-Answers @{ $check = $no }
                if ($wasSaved) { Write-Inside "fake\store-$service" $goodToken }
                Write-Inside 'fake\paste' $goodToken
                $run = Invoke-Deploy $service 'MPM2D' '3' $anAccount @([string]$rules.partWay.flag)
                $said = $run.Out.Replace("`r`n", "`n")
                $ok = $run.Code -eq 1 -and $said.Contains($rules.partWay.lines[0].Replace('{need}', $need) + "`n" + $rules.partWay.lines[1] + "`n") -and -not (Get-Fake 'asked') -and -not (Get-Fake "store-$service") -and -not $said.Contains('REACHED-THE-WEBSITE-BUILDER') -and -not (Get-Leak $run)
                Report 'partWay' "$service, a token was saved and refused: $wasSaved" $ok "exit $($run.Code), said: $($run.Out) $($run.Err)"
            }
        }

        New-WorkingFolder
        Set-Answers @{ $cloudflareVerify = @{ status = 200; body = '{"result":{"status":"active"},"success":true}' } }
        Write-Inside 'fake\store-cloudflare' $goodToken
        $run = Invoke-Deploy 'cloudflare' 'MPM2D' '3' '' @([string]$rules.partWay.flag)
        $said = $run.Out.Replace("`r`n", "`n")
        Report 'partWay' 'cloudflare, no Account ID anywhere' ($run.Code -eq 1 -and $said.Contains($rules.partWay.lines[0].Replace('{need}', 'Cloudflare Account ID') + "`n" + $rules.partWay.lines[1] + "`n") -and -not $said.Contains($goodToken)) "exit $($run.Code), said: $($run.Out) $($run.Err)"

        # GitHub Pages at a deploy (#669): a saved token goes on; a paste for the
        # section's own account is saved; and Undo's version put back is neither
        # built for nor looked for, and needs its three flags together.
        $gitHubYes = @{ status = 200; body = '{"login":"Quill","id":583231}' }
        New-WorkingFolder
        Set-Answers @{ $gitHubUser = $gitHubYes }
        Write-Marker 'github' 'ICS3U/1' 'ics3u-s1-2026-quillfeather' '' 'quill'
        Write-Inside 'fake\paste' $goodToken
        $run = Invoke-Deploy 'github' 'ICS3U' '1' ''
        Report 'githubPages' 'a paste for the account the website is in, capitals ignored, is saved' ($run.Code -eq 0 -and (Get-Fake 'store-github') -ceq $goodToken -and $run.Out.Contains('REACHED-THE-WEBSITE-BUILDER') -and -not (Get-Leak $run)) "exit $($run.Code), said: $($run.Out) $($run.Err)"

        $versionBefore = '1' * 40; $versionAfter = 'a' * 40
        New-WorkingFolder
        Set-Answers @{ $gitHubUser = $gitHubYes }
        Write-Inside 'fake\store-github' $goodToken
        Write-Inside 'courses\ICS3U\course_config.json' '{"course_code":"ICS3U"}'
        $run = Invoke-Launcher @('ICS3U', '1', '--target', 'github', '--put-back-version', $versionBefore, '--replacing', $versionAfter, '--keep-replaced-in', 'courses\kept')
        Report 'githubPages' 'a version put back needs no built site' ($run.Code -eq 0 -and $run.Out.Contains('REACHED-THE-WEBSITE-BUILDER') -and -not (Get-Leak $run)) "exit $($run.Code), said: $($run.Out) $($run.Err)"

        $together = '--put-back-version, --replacing and --keep-replaced-in go together, with --target github. Nothing was uploaded.'
        foreach ($row in @(
            @{ name = 'without --replacing'; more = @('--target', 'github', '--put-back-version', $versionBefore, '--keep-replaced-in', 'courses\kept') },
            @{ name = 'without --keep-replaced-in'; more = @('--target', 'github', '--put-back-version', $versionBefore, '--replacing', $versionAfter) },
            @{ name = 'to Netlify'; more = @('--target', 'netlify', '--put-back-version', $versionBefore, '--replacing', $versionAfter, '--keep-replaced-in', 'courses\kept') }
        )) {
            $run = Invoke-Launcher (@('ICS3U', '1') + $row.more)
            Report 'githubPages' ('a version put back is refused ' + $row.name) ($run.Code -eq 1 -and $run.Out.Contains($together)) "exit $($run.Code), said: $($run.Out) $($run.Err)"
        }
        $run = Invoke-Launcher @('ICS3U', '1', '--target', 'github', '--put-back-version', 'main', '--replacing', $versionAfter, '--keep-replaced-in', 'courses\kept')
        Report 'githubPages' 'a version that is not one is refused' ($run.Code -eq 1 -and $run.Out.Contains('--put-back-version takes a version, 40 letters and digits.')) "exit $($run.Code), said: $($run.Out) $($run.Err)"

        # A token typed where an argument goes is not repeated back.
        New-WorkingFolder
        $run = Invoke-Launcher @('--token', 'save', $goodToken, '--target', 'netlify')
        Report 'tokenMode' 'a token given as an argument is refused and not repeated' ($run.Code -eq 1 -and -not (Get-Leak $run) -and -not $run.Out.Contains('{')) "exit $($run.Code), said: $($run.Out)"
    }
} finally {
    foreach ($name in $savedEnvironment.Keys) { [Environment]::SetEnvironmentVariable($name, $savedEnvironment[$name]) }
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ("{0} passed, {1} failed, {2} skipped" -f $passed, $failed, $skipped)
if ($failed -gt 0) { exit 1 }
exit 0
