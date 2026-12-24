# PutTextSizeBack.ps1: puts back Windows' own "Text size" when a window test
# changed it and its run was killed before it could. The one test that changes
# it (PlanningTabUiTests, through WindowsTextSize.cs) saves the earlier value in
# this file first; with no file there is nothing to do, and nothing is written.
# Run at the start and at the end of every window run (run-ui-tests.ps1).
# The parameters are for WindowsTextSizeTests. Windows PowerShell 5.1; ASCII only.
param(
    [string]$Key = 'Software\Microsoft\Accessibility',
    [string]$SavedIn = (Join-Path $env:LOCALAPPDATA 'Plantoir-ui-tests\text-size-before.txt')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $SavedIn -PathType Leaf)) { exit 0 }
$before = [IO.File]::ReadAllText($SavedIn).Trim()
$settings = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($Key)
try {
    if ($before -match '^[0-9]+$') { $settings.SetValue('TextScaleFactor', [int]$before, [Microsoft.Win32.RegistryValueKind]::DWord) }
    else { $settings.DeleteValue('TextScaleFactor', $false) }
} finally { $settings.Close() }
[IO.File]::Delete($SavedIn)
Write-Host "Put Windows' text size back to what it was ($before), which an earlier run had left changed."
exit 0
