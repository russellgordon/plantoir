<#
Fetches llama.cpp's Windows x64 Vulkan build into windows-app/Vendor/llama/.

The assistant runs its model NATIVELY on the host rather than in WSL2/Docker,
because WSL2 containerization is a Linux VM without direct GPU access.
Running llama-server.exe natively with Vulkan enables hardware-accelerated
inference on Intel (UHD/Iris/Arc), AMD, and NVIDIA GPUs across Windows machines.

The binaries are NOT committed (a 34.6 MB zip, about 100 MB unpacked). Run this
script once per clone before building or running the Windows app: publish.ps1
REFUSES to build a release without them (#700; the signed 1.9.0 shipped with no
llama\ folder because nothing looked).
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

# Pinned deliberately. An assistant whose engine changes under it between two
# builds is one whose measurements mean nothing.
$Build = "b10435"
$Archive = "llama-$Build-bin-win-vulkan-x64.zip"
$Url = "https://github.com/ggml-org/llama.cpp/releases/download/$Build/$Archive"
# The zip's size and SHA-256, pinned (#700) as fetch-runtime.ps1 pins its
# downloads: GitHub's own digest for the release asset, read with
# `gh release view b10435 --repo ggml-org/llama.cpp --json assets` on
# 2026-11-12 and matching the zip the 1.9.3 candidate was built from. A
# mismatch is refused and nothing is installed.
$ArchiveSize = 34573315
$ArchiveSha256 = "8e03436cf1b52fb858fcf2985f02d8b8af07b914595777725804353391c14bc1"

$VendorDir = $PSScriptRoot
$Destination = Join-Path $VendorDir "llama"
# Filled and checked beside it first, then put in its place with one move, so a
# copy that stops part way never leaves a partial engine there (#779's review).
$Incoming = Join-Path $VendorDir "llama-incoming"

# A copy already here is checked file by file against the pinned archive's
# contents (#779); one that differs is fetched again and replaced whole.
. (Join-Path $PSScriptRoot "llama-files.ps1")
if (Test-Path (Join-Path $Destination "llama-server.exe")) {
    $differences = Get-AssistantEngineDifferences $Destination
    if ($differences.Count -eq 0) {
        Write-Host "[OK] llama.cpp $Build is already in place ($Destination), $($AssistantEngineContents.Count) files checked." -ForegroundColor Green
        exit 0
    }
    Write-Host "The llama.cpp in $Destination is not the pinned ${Build}: $($differences -join '; '). Fetching it again." -ForegroundColor Yellow
}

$TempDir = Join-Path ([System.IO.Path]::GetTempPath()) ("llama-fetch-" + [System.Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $TempDir -Force | Out-Null

try {
    $ArchivePath = Join-Path $TempDir $Archive
    Write-Host "Fetching llama.cpp $Build for Windows (x64 Vulkan)..." -ForegroundColor Cyan
    
    # Use curl.exe for robust and fast download with redirect following
    & curl.exe -fL --retry 3 -o $ArchivePath $Url
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $ArchivePath)) {
        throw "Failed to download $Url"
    }
    $size = (Get-Item $ArchivePath).Length
    if ($size -ne $ArchiveSize) {
        throw "$Archive is $size bytes, not the pinned $ArchiveSize. Nothing was installed."
    }
    $sha = (Get-FileHash -LiteralPath $ArchivePath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($sha -ne $ArchiveSha256) {
        throw "$Archive has SHA-256 $sha, not the pinned $ArchiveSha256. Nothing was installed."
    }
    Write-Host "[OK] $Archive is the pinned one ($size bytes, SHA-256 $ArchiveSha256)." -ForegroundColor Green

    Write-Host "Unpacking..." -ForegroundColor Cyan
    Expand-Archive -Path $ArchivePath -DestinationPath $TempDir -Force

    $ServerExe = Get-ChildItem -Path $TempDir -Filter "llama-server.exe" -Recurse | Select-Object -First 1
    if (-not $ServerExe) {
        throw "Archive did not contain llama-server.exe. Nothing was installed."
    }

    $SourceDir = $ServerExe.DirectoryName
    if (Test-Path -LiteralPath $Incoming) {
        Remove-Item -LiteralPath $Incoming -Recurse -Force
    }
    New-Item -ItemType Directory -Path $Incoming -Force | Out-Null

    # Copy all binaries and DLLs from the archive directory
    Get-ChildItem -Path "$SourceDir\*" -Include *.exe, *.dll -File | ForEach-Object {
        Copy-Item -Path $_.FullName -Destination $Incoming -Force
    }

    $differences = Get-AssistantEngineDifferences $Incoming
    if ($differences.Count -gt 0) {
        throw "What was unpacked is not the pinned ${Build}: $($differences -join '; '). Nothing was installed."
    }
    if (Test-Path -LiteralPath $Destination) {
        Remove-Item -LiteralPath $Destination -Recurse -Force
    }
    Move-Item -LiteralPath $Incoming -Destination $Destination

    $sizeMb = ((Get-ChildItem -Path $Destination -Recurse | Measure-Object -Property Length -Sum).Sum / 1MB)
    Write-Host ("[OK] llama.cpp {0} installed into {1} ({2:N1} MB)." -f $Build, $Destination, $sizeMb) -ForegroundColor Green
}
finally {
    if (Test-Path $TempDir) {
        Remove-Item -Path $TempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $Incoming) {
        Remove-Item -LiteralPath $Incoming -Recurse -Force -ErrorAction SilentlyContinue
    }
}
