<#
.SYNOPSIS
    Fetches what the rendered check (rendered_features.mjs, #597) needs on
    Windows beyond Edge. The Windows counterpart of fetch-browsers.sh (#893).

.DESCRIPTION
    Playwright's driver, pinned exactly by package.json and package-lock.json
    beside this script, and the WebKit build that pin names (a stand-in for
    Safari's engine on Windows). Edge is not fetched: it comes with Windows.

    Everything goes in a DEVELOPMENT cache outside the repository, never in a
    teacher's runtime:

      %PLANTOIR_BROWSERS_CACHE%, else %LOCALAPPDATA%\Plantoir-dev\browsers
        playwright\node_modules\playwright-core\   the driver (npm ci)
        playwright\engines\webkit-<revision>\      the engine

    Node and npm are the runtime's own: -Runtime, else PLANTOIR_RUNTIME, else
    this checkout's windows-app\Vendor\runtime.

    Exit 0: both are there. Exit 3: the driver is there and WebKit is not,
    which the rendered check says as a skip, by name (ruled on #893,
    2026-11-14: Edge is required, a missing WebKit is a skip). Exit 1: no
    driver, so no browser can be driven at all.

.PARAMETER Check
    Say what is there and fetch nothing.
#>
[CmdletBinding()]
param([string]$Runtime = '', [switch]$Check)

$ErrorActionPreference = 'Continue'
if (-not $Runtime) { $Runtime = $env:PLANTOIR_RUNTIME }
if (-not $Runtime) { $Runtime = Join-Path (Split-Path -Parent $PSScriptRoot) 'windows-app\Vendor\runtime' }
$nodeFolder = Join-Path $Runtime 'node'
$node = Join-Path $nodeFolder 'node.exe'
$npm = Join-Path $nodeFolder 'npm.cmd'
if (-not (Test-Path -LiteralPath $node) -or -not (Test-Path -LiteralPath $npm)) {
    Write-Host "fetch-browsers: no Node in $Runtime (run windows-app\Vendor\fetch-runtime.ps1)"
    exit 1
}
$root = if ($env:PLANTOIR_BROWSERS_CACHE) { $env:PLANTOIR_BROWSERS_CACHE } else { Join-Path $env:LOCALAPPDATA 'Plantoir-dev\browsers' }
$cache = Join-Path $root 'playwright'
$engines = Join-Path $cache 'engines'
$driver = Join-Path $cache 'node_modules\playwright-core'
$lock = Join-Path $PSScriptRoot 'package-lock.json'

# Single quotes only inside these programs: Windows PowerShell 5.1 drops
# double quotes from an argument it hands to another program.
$pinned = [string](& $node -e 'console.log(require(process.argv[1]).packages[''node_modules/playwright-core''].version)' $lock)

function Test-Driver {
    if (-not (Test-Path -LiteralPath (Join-Path $driver 'package.json'))) { return $false }
    $kept = Join-Path $cache 'package-lock.json'
    if (-not (Test-Path -LiteralPath $kept) -or (Get-FileHash -LiteralPath $kept).Hash -ne (Get-FileHash -LiteralPath $lock).Hash) { return $false }
    $got = [string](& $node -e 'console.log(require(process.argv[1]).version)' (Join-Path $driver 'package.json'))
    return ($got -ceq $pinned)
}
# Where the pinned driver looks for WebKit, asked of the driver itself.
function Get-WebKitFolder {
    return [string](& $node -e 'console.log(require(''node:path'').dirname(require(process.argv[1]).webkit.executablePath()))' $driver)
}
function Test-WebKit([string]$Folder) { return ($Folder -and (Test-Path -LiteralPath (Join-Path $Folder 'INSTALLATION_COMPLETE'))) }

$pathBefore = $env:PATH
$enginesBefore = $env:PLAYWRIGHT_BROWSERS_PATH
$code = 0
try {
    $env:PATH = "$nodeFolder;$env:PATH"
    $env:PLAYWRIGHT_BROWSERS_PATH = $engines
    $ready = Test-Driver
    if (-not $ready -and -not $Check) {
        New-Item -ItemType Directory -Force -Path $cache, $engines | Out-Null
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'package.json'), $lock -Destination $cache -Force
        # --ignore-scripts: playwright-core has no install script, and nothing
        # else should run. npm ci checks the lockfile's integrity hash.
        Push-Location -LiteralPath $cache
        try { & $npm @('ci', '--ignore-scripts', '--no-audit', '--no-fund', '--loglevel=error') | Out-Host } finally { Pop-Location }
        $ready = Test-Driver
    }
    if (-not $ready) {
        Write-Host "fetch-browsers: Playwright's driver $pinned is not in $cache (it comes from the npm registry, so this needs the network once)"
        $code = 1
    } else {
        $folder = Get-WebKitFolder
        if (-not (Test-WebKit $folder) -and -not $Check) {
            Write-Host "fetch-browsers: downloading $(Split-Path -Leaf $folder)"
            & $node (Join-Path $driver 'cli.js') install webkit | Out-Host
        }
        if (Test-WebKit $folder) {
            $size = [int]((Get-ChildItem -LiteralPath $folder -Recurse -File -Force | Measure-Object -Property Length -Sum).Sum / 1048576)
            Write-Host "fetch-browsers: ready - driver $pinned and $(Split-Path -Leaf $folder) ($size MB) in $cache"
        } else {
            Write-Host "fetch-browsers: driver $pinned is there, but not $(Split-Path -Leaf $folder)"
            $code = 3
        }
    }
} finally {
    $env:PATH = $pathBefore
    $env:PLAYWRIGHT_BROWSERS_PATH = $enginesBefore
}
exit $code
