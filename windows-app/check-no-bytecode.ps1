<#
Refuses a published Plantoir folder that carries compiled Python in its
Toolchain (#808; the counterpart of the mac's release/check-no-bytecode.sh).

    .\check-no-bytecode.ps1 <publish folder>

Plantoir.csproj leaves __pycache__, .pyc and .pyo out of the four recipe folders, so
this should never fire; it is the release's own proof, read from the PUBLISHED
tree. publish.ps1 runs it before anything is signed or packaged.
#>
param([Parameter(Mandatory = $true)][string]$PublishFolder)

$ErrorActionPreference = 'Stop'
$toolchain = Join-Path $PublishFolder 'Toolchain'
foreach ($folder in 'patches', 'scripts', 'support', 'contracts') {
    if (-not (Test-Path -LiteralPath (Join-Path $toolchain $folder) -PathType Container)) {
        Write-Host "$(Join-Path $toolchain $folder) is missing, so the published folder cannot be checked for compiled Python." -ForegroundColor Red
        exit 1
    }
}

# An unreadable folder stops the check (ErrorActionPreference): nobody has looked in it.
$found = @(Get-ChildItem -LiteralPath $toolchain -Recurse -Force |
    Where-Object { $_.Name -eq '__pycache__' -or $_.Extension -in '.pyc', '.pyo' })
if ($found.Count -gt 0) {
    foreach ($item in $found) { Write-Host "  $($item.FullName)" }
    Write-Host "The published folder's Toolchain carries compiled Python. Delete those from the checkout and from the publish folder, then publish again." -ForegroundColor Red
    exit 1
}
Write-Host "No compiled Python in the published Toolchain." -ForegroundColor Green
exit 0
