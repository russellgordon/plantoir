#!/usr/bin/env pwsh
#requires -Version 5.1
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new()

function Show-Help {
@"
Usage:
  .\deploy.bat <COURSE_CODE> <SECTION_NUMBER> [--target netlify|cloudflare|github] [--diagnose] [--team <TEAM_SLUG>] [--to-folder <PATH>] [--reset-token|--logout] [--non-interactive]
  .\deploy.bat <COURSE_CODE> --plans [--protect|--remove-password] [--change-password [--password-only]] [--include-answer-keys] [--year <YYYY>] [--stop-sharing] [--put-back [--cancelled] [--do-not-wait]] [--account <ACCOUNT_ID>] [--non-interactive]
  .\deploy.bat --token saved|status|save|remove --target netlify|cloudflare|github [--account <ACCOUNT_ID>] [--use-anyway]

Examples:
  .\deploy.bat ICS3U 1
  .\deploy.bat ICS3U 1 --diagnose
  .\deploy.bat ICS3U 1 --team my-org-slug
  .\deploy.bat ICS3U 1 --target cloudflare

Notes:
- Deploys the section's built site from Plantoir's builds folder on this PC.
- You must build first (.\preview.bat <COURSE> <SECTION> --build-only).
- With neither --target nor --to-folder, the course's own settings decide
  where it goes, as Plantoir's Deploy button does: every destination they
  name is deployed in turn, and a course that names none goes to Netlify.
- --target chooses where the built site goes instead: netlify, cloudflare or
  github (GitHub Pages: the files can be seen by anyone on GitHub).
- The last build is deployed as it stands when nothing has changed since it
  was made. It is built again first, for any destination, when something in
  the course has changed since, when an earlier version of Plantoir or a
  preview built it, or when it is dated later than now.
- The token for whichever service you deploy to is stored as a Windows Generic
  Credential and injected securely at runtime. Netlify, Cloudflare and
  GitHub tokens are stored separately, so using one never disturbs the others.
- A Cloudflare token needs one permission: Account - Cloudflare Pages - Edit.
  The account is discovered from the token, so there is nothing else to enter.
- Use --reset-token (or --logout) to remove the saved token and re-link on next
  run; combine it with --target cloudflare or --target github to clear that one
  instead.
  It deploys nothing. A folder has nothing to sign out of, so it is refused
  with --to-folder, or for a course that deploys to a folder unless --target
  names the service to sign out of.
- --token looks after the saved Netlify, Cloudflare or GitHub token without
  deploying anything, and answers with one line of JSON. save reads the new token from
  standard input, never from the command line.
- --plans, in place of the section number, shares the course's unit plans
  through Cloudflare Pages (never Netlify or a folder). --put-back puts a
  stopped share back as it was.
- If your course code ends with '0' (zero), you'll be prompted to correct it to 'O' for Open-level courses.
"@ | Out-Host
}

function Normalize-HostPath([string]$p) {
  if (-not $p) { return $p }
  try { $r = (Resolve-Path -LiteralPath $p).Path } catch { $r = $p }
  return $r.TrimEnd('\','/')
}

# Ensure we run from the script directory
$ScriptDir = Split-Path -Path $MyInvocation.MyCommand.Path -Parent
if (-not $ScriptDir) { $ScriptDir = Get-Location }
Set-Location -LiteralPath $ScriptDir

# ======================
# Defaults / constants
# ======================
# One container per working folder, so two folders never repoint each
# other's mounts. The name is a short hash of this folder's PHYSICAL path
# (true on-disk casing, symlinks resolved) plus a trailing newline —
# parity with `pwd -P | shasum -a 256` on macOS. The app derives the
# identical name, so this derivation must not drift.
if (-not ([System.Management.Automation.PSTypeName]'Plantoir.PathApi').Type) {
  Add-Type -Namespace Plantoir -Name PathApi -MemberDefinition @'
[DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)]
public static extern IntPtr CreateFileW(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);
[DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)]
public static extern uint GetFinalPathNameByHandleW(IntPtr hFile, System.Text.StringBuilder lpszFilePath, uint cchFilePath, uint dwFlags);
[DllImport("kernel32.dll")]
public static extern bool CloseHandle(IntPtr hObject);
'@
}
function Get-PhysicalPath([string]$p) {
  try {
    $h = [Plantoir.PathApi]::CreateFileW($p, 0, 7, [IntPtr]::Zero, 3, 0x02000000, [IntPtr]::Zero)
    if ($h.ToInt64() -ne -1) {
      $sb = New-Object System.Text.StringBuilder 4096
      $len = [Plantoir.PathApi]::GetFinalPathNameByHandleW($h, $sb, 4096, 0)
      [void][Plantoir.PathApi]::CloseHandle($h)
      if ($len -gt 0) {
        $r = $sb.ToString()
        if ($r.StartsWith('\\?\UNC\')) { $r = '\\' + $r.Substring(8) }
        elseif ($r.StartsWith('\\?\')) { $r = $r.Substring(4) }
        return $r.TrimEnd('\')
      }
    }
  } catch {}
  return ([System.IO.Path]::GetFullPath($p)).TrimEnd('\')
}
$WORKDIR_PHYSICAL = Get-PhysicalPath (Get-Location).Path
$WORKDIR_ID = ([BitConverter]::ToString([System.Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes("$WORKDIR_PHYSICAL`n"))) -replace '-','').Substring(0,8).ToLower()
$CONTAINER_NAME = "teaching-quartz-$WORKDIR_ID"

# ==================== Native toolchain (no container) ====================
# When the app's bundled runtime folder is present, everything runs directly
# on this PC: no WSL2, no Docker, no administrator rights, no one-time
# machine setup at all. The runtime is found through PLANTOIR_RUNTIME (set
# by the app), falling back to the installed app's own folder so launchers
# run by hand still find it. The container path is GONE on Windows - the
# native runtime is the only way this launcher builds anything.
$NATIVE_RUNTIME = $env:PLANTOIR_RUNTIME
if (-not $NATIVE_RUNTIME) {
  $appRuntime = Join-Path $env:LOCALAPPDATA 'Programs\Plantoir\runtime'
  if (Test-Path (Join-Path $appRuntime 'manifest.json')) { $NATIVE_RUNTIME = $appRuntime }
}
if ($NATIVE_RUNTIME -and -not (Test-Path (Join-Path $NATIVE_RUNTIME 'manifest.json'))) { $NATIVE_RUNTIME = $null }

# Points the shared Python at the bundled runtime and this working folder,
# and returns the bundled interpreter's path. $WORKDIR_ID is computed below,
# before any caller runs.
function Enter-NativeRuntime {
  $env:PATH = (Join-Path $NATIVE_RUNTIME 'node') + ';' + (Join-Path $NATIVE_RUNTIME 'wrangler\node_modules\.bin') + ';' + $env:PATH
  $toolchainDir = Join-Path (Get-Location).Path '.toolchain'
  $base = if (Test-Path (Join-Path $toolchainDir 'scripts')) { $toolchainDir } else { (Get-Location).Path }
  $env:PLANTOIR_SCRIPTS_DIR = Join-Path $base 'scripts'
  $env:PLANTOIR_SUPPORT_DIR = Join-Path $base 'support'
  $env:PLANTOIR_CONTRACTS_DIR = Join-Path $base 'contracts'
  $env:PLANTOIR_QUARTZ_DIR  = Join-Path $NATIVE_RUNTIME 'quartz'
  $env:PLANTOIR_EMOJI_FONT  = Join-Path $NATIVE_RUNTIME 'fonts\NotoColorEmoji.ttf'
  $env:PLANTOIR_COURSES_DIR = Join-Path (Get-Location).Path 'courses'
  # Build output lives OUTSIDE the working folder: teachers keep working
  # folders in OneDrive, and a build's thousands of small files would sync
  # and lock in place there.
  $buildRoot = Join-Path $env:LOCALAPPDATA ('Plantoir\builds\' + $WORKDIR_ID)
  $env:PLANTOIR_BUILD_ROOT = $buildRoot
  $env:PLANTOIR_WORK_DIR   = Join-Path $buildRoot 'work'
  # The embeddable Python defaults to the ANSI code page; the scripts print
  # their progress with emoji.
  $env:PYTHONUTF8 = '1'
  $env:PYTHONIOENCODING = 'utf-8'
  return (Join-Path $NATIVE_RUNTIME 'python\python.exe')
}
# =========================================================================
$KEY_TARGET     = 'containerized-quartz-netlify'  # Windows Credential Manager target
# Cloudflare's token lives under its own name, so a teacher who publishes some
# courses to Netlify and others to Cloudflare keeps both without one clobbering
# the other, and --reset-token only clears the one they are actually using.
$CF_KEY_TARGET  = 'containerized-quartz-cloudflare'
# Remembered separately, and only used when the token cannot name its own
# account — a teacher should never be asked for this twice.
$CF_ACCT_TARGET = 'containerized-quartz-cloudflare-account'
# GitHub Pages (#669): one entry, and no account beside it.
$GITHUB_KEY_TARGET = 'containerized-quartz-github'
$TOKENS_FILE    = Join-Path -Path $ScriptDir -ChildPath 'courses\.internal\tokens.json'
$KEY_FILE       = Join-Path -Path $ScriptDir -ChildPath 'courses\.internal\.key'

# The image is built locally from this folder's recipe. Resolved later,
# once the helper functions are defined (PowerShell reads top to bottom).
$script:IMAGE_REF = $null

# >>> NAME THE QUESTION >>>
# Run by the app (PLANTOIR_RUN_BY_APP=1), every question is NAMED on one line
# before it is asked, so the app never has to guess from its words which one
# it is (#1019). $Id is the question, $Facts its facts as name and value pairs.
# Run by hand in a terminal it prints nothing.
# contracts/app-rules.json -> scriptQuestions. The three launchers carry this
# function word for word; ScriptQuestionsContractTests holds them equal.
function Write-QuestionName([string]$Id, [string[]]$Facts = @()) {
  if ($env:PLANTOIR_RUN_BY_APP -cne '1') { return }
  $written = @()
  for ($k = 0; $k + 1 -lt $Facts.Count; $k += 2) {
    $value = [regex]::Replace($Facts[$k + 1], '[\x00-\x1F\x7F]', '')
    $value = $value.Replace('\', '\\').Replace('"', '\"')
    $written += ('"' + $Facts[$k] + '": "' + $value + '"')
  }
  Write-Host ('PLANTOIR_QUESTION: ' + $Id + ' {' + ($written -join ', ') + '}')
}
# <<< NAME THE QUESTION <<<

# Called immediately before every question this script asks. Under
# --non-interactive there is nobody to answer it - the deploy was set to
# happen on its own, at half six, with the app closed - so it REFUSES and says
# which question it could not ask, rather than waiting for an answer that will
# never come or quietly taking a default.
#
# Exit code 3 means that and nothing else, matching deploy.py's NEEDS_AN_ANSWER;
# the scheduled wrapper reads it and leaves a note for the app to show the
# teacher. Every other exit in this script is 0 or 1.
#
# $whatToDo is empty when nothing in Plantoir would answer it.
# $id is the question's name in contracts/app-rules.json -> scriptQuestions, and
# $facts its facts as name and value pairs. Run by the app, the question is
# named first, and one the app has no answer for stops there with the same
# status: it can never sit waiting (#1019).
function Assert-CanAsk([string]$id, [string]$question, [string]$whatToDo, [string[]]$facts = @()) {
  Write-QuestionName $id $facts
  if (-not $NON_INTERACTIVE) {
    if ($env:PLANTOIR_RUN_BY_APP -ceq '1' -and @('courseCodeZero', 'settingsToken') -ccontains $id) { exit 3 }
    return
  }
  Write-Host ""
  Write-Host "This deploy was set to happen on its own, so nobody is here to answer:"
  Write-Host ("   {0}" -f $question)
  if ($whatToDo) { Write-Host (" {0}" -f $whatToDo) }
  Write-Host " Nothing was deployed."
  exit 3
}

# Called immediately before each question about an account or a token. A deploy
# the app started for a teacher to watch is never stopped part-way to ask for
# one (#1129): they are added in Settings only, so it stops and says where.
# contracts/shared-rules.json -> deployTokens.partWay.
function Assert-NotKeptInSettings([string]$need) {
  if (-not $ACCOUNTS_FROM_SETTINGS) { return }
  Write-Host ""
  Write-Host ("Plantoir needs your {0} to deploy." -f $need)
  Write-Host "Add it in Settings."
  exit 1
}

# ======================
# Deploy tokens: the store, the checks, and the --token mode (#921, mac #696)
# ======================
# Defined here, above everything that is about a course, because
# `deploy.ps1 --token ...` runs before a course is known. The rules are
# contracts/shared-rules.json -> deployTokens;
# windows-app/test_deploy_tokens.ps1 runs every case through this file.
# Compiled only by a run that needs a token, so a deploy to a folder does not
# wait for it.
function Import-CredentialStore {
  if ('CredApi' -as [type]) { return }
  $CredCs = @'
using System;
using System.Runtime.InteropServices;

public static class CredApi {
  [DllImport("advapi32", CharSet=CharSet.Unicode, SetLastError=true)]
  public static extern bool CredRead(string target, int type, int reservedFlag, out IntPtr pCredential);

  [DllImport("advapi32", CharSet=CharSet.Unicode, SetLastError=true)]
  public static extern bool CredWrite(ref CREDENTIAL userCredential, uint flags);

  [DllImport("advapi32", SetLastError=true)]
  public static extern void CredFree(IntPtr buffer);

  [DllImport("advapi32", CharSet=CharSet.Unicode, SetLastError=true)]
  public static extern bool CredDelete(string target, int type, int flags);

  public const int CRED_TYPE_GENERIC = 1;
  public const uint CRED_PERSIST_LOCAL_MACHINE = 2;

  [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
  public struct CREDENTIAL {
    public uint Flags;
    public uint Type;
    public string TargetName;
    public string Comment;
    public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
    public uint CredentialBlobSize;
    public IntPtr CredentialBlob;
    public uint Persist;
    public uint AttributeCount;
    public IntPtr Attributes;
    public string TargetAlias;
    public string UserName;
  }

  public static string ReadSecret(string target) {
    IntPtr pcred;
    if (!CredRead(target, CRED_TYPE_GENERIC, 0, out pcred)) return null;
    try {
      CREDENTIAL cred = (CREDENTIAL) Marshal.PtrToStructure(pcred, typeof(CREDENTIAL));
      if (cred.CredentialBlob == IntPtr.Zero || cred.CredentialBlobSize == 0) return null;
      byte[] bytes = new byte[cred.CredentialBlobSize];
      Marshal.Copy(cred.CredentialBlob, bytes, 0, (int)cred.CredentialBlobSize);
      return System.Text.Encoding.UTF8.GetString(bytes);
    } finally {
      CredFree(pcred);
    }
  }

  public static bool WriteSecret(string target, string username, string secret) {
    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(secret ?? "");
    IntPtr blob = Marshal.AllocHGlobal(bytes.Length);
    try {
      Marshal.Copy(bytes, 0, blob, bytes.Length);
      CREDENTIAL cred = new CREDENTIAL();
      cred.Flags = 0;
      cred.Type = CRED_TYPE_GENERIC;
      cred.TargetName = target;
      cred.UserName = username ?? Environment.UserName;
      cred.CredentialBlobSize = (uint)bytes.Length;
      cred.CredentialBlob = blob;
      cred.Persist = CRED_PERSIST_LOCAL_MACHINE;
      return CredWrite(ref cred, 0);
    } finally {
      Marshal.FreeHGlobal(blob);
    }
  }

  // Whether there is a secret: 1 there, 0 not there, -1 when Credential
  // Manager did not answer, which is never "not there" (#1129). The secret
  // itself is never copied out.
  public static int HasSecret(string target) {
    IntPtr pcred;
    if (!CredRead(target, CRED_TYPE_GENERIC, 0, out pcred)) {
      const int ERROR_NOT_FOUND = 1168;
      return Marshal.GetLastWin32Error() == ERROR_NOT_FOUND ? 0 : -1;
    }
    try {
      CREDENTIAL cred = (CREDENTIAL) Marshal.PtrToStructure(pcred, typeof(CREDENTIAL));
      return cred.CredentialBlob == IntPtr.Zero || cred.CredentialBlobSize == 0 ? 0 : 1;
    } finally {
      CredFree(pcred);
    }
  }

  public static bool DeleteSecret(string target) {
    return CredDelete(target, CRED_TYPE_GENERIC, 0);
  }
}
'@
  Add-Type -TypeDefinition $CredCs -Language CSharp -IgnoreWarnings
}

# What Credential Manager says of one service's token, without reading it out:
# 1 there, 0 not there, -1 no answer.
function Get-StoredTokenPresence([string]$Service) {
  if ($Service -eq 'cloudflare') { return [CredApi]::HasSecret($CF_KEY_TARGET) }
  if ($Service -eq 'github') { return [CredApi]::HasSecret($GITHUB_KEY_TARGET) }
  return [CredApi]::HasSecret($KEY_TARGET)
}
function Get-TokenFromCredMan { [CredApi]::ReadSecret($KEY_TARGET) }
function Set-TokenInCredMan([string]$token) {
  $ok = [CredApi]::WriteSecret($KEY_TARGET, $env:USERNAME, $token)
  if (-not $ok) { throw "Failed to write token to Windows Credential Manager." }
}
function Remove-TokenInCredMan { [CredApi]::DeleteSecret($KEY_TARGET) | Out-Null }

function Get-CfTokenFromCredMan { [CredApi]::ReadSecret($CF_KEY_TARGET) }
function Set-CfTokenInCredMan([string]$token) {
  $ok = [CredApi]::WriteSecret($CF_KEY_TARGET, $env:USERNAME, $token)
  if (-not $ok) { throw "Failed to write token to Windows Credential Manager." }
}
function Remove-CfTokenInCredMan { [CredApi]::DeleteSecret($CF_KEY_TARGET) | Out-Null }

function Get-CfAccountFromCredMan { [CredApi]::ReadSecret($CF_ACCT_TARGET) }
function Set-CfAccountInCredMan([string]$id) { [CredApi]::WriteSecret($CF_ACCT_TARGET, $env:USERNAME, $id) | Out-Null }
function Remove-CfAccountInCredMan { [CredApi]::DeleteSecret($CF_ACCT_TARGET) | Out-Null }

function Get-GitHubTokenFromCredMan { [CredApi]::ReadSecret($GITHUB_KEY_TARGET) }
function Set-GitHubTokenInCredMan([string]$token) {
  $ok = [CredApi]::WriteSecret($GITHUB_KEY_TARGET, $env:USERNAME, $token)
  if (-not $ok) { throw "Failed to write token to Windows Credential Manager." }
}
function Remove-GitHubTokenInCredMan { [CredApi]::DeleteSecret($GITHUB_KEY_TARGET) | Out-Null }

# The page GitHub's token is made on, with its form filled in, for the day
# given (contracts/shared-rules.json -> githubPages.token.link). The days run
# to the next 31 July at least 60 days away, and GitHub takes at most 366.
function Get-GitHubTokenDays([datetime]$Today) {
  $days = ((New-Object DateTime($Today.Year, 7, 31)) - $Today.Date).Days
  if ($days -lt 60) { $days = ((New-Object DateTime(($Today.Year + 1), 7, 31)) - $Today.Date).Days }
  if ($days -gt 366) { $days = 366 }
  return $days
}
# The end date as step 1 says it: a token made in June ends the next June.
function Get-GitHubTokenEndWords([datetime]$Today) {
  if ($Today.Date.AddDays((Get-GitHubTokenDays $Today)).Month -eq 6) { return 'next June' }
  return 'after your school year'
}
function Get-GitHubTokenLink([datetime]$Today) {
  $days = Get-GitHubTokenDays $Today
  return ('https://github.com/settings/personal-access-tokens/new?name=Class%20websites&expires_in={0}&administration=write&contents=write&pages=write' -f $days)
}

# ---- What a token's check heard back, as one word (#705, mac #716; #923) ----
#
#   accepted  the service answered and took the token
#   refused   the service answered and said no: HTTP 400, 401 or 403 with
#             the service's own answer in the body
#   unheard   anything else - no answer at all (offline, a timeout, a name
#             that did not resolve), a captive portal's page or redirect, a
#             429, a 5xx, a 2xx that does not say yes, or a 400/401/403 that
#             is not the service's answer (a school web filter's block page)
#
# Only "refused" may clear a saved token. Until #705 the check was a yes/no
# probe whose catch swallowed every failure, so a PC on a captive portal or a
# school network that dropped for a moment lost a good token (and, for
# Cloudflare, its account) and was sent to make another - which a deploy set
# for later cannot even answer. Since #923 a token just pasted, and the one in
# the old tokens file, are judged by the same three words: "unheard" is never
# told as a refusal, and saves nothing.
#
# The URL and the two patterns each service's body must match are
# contracts/app-rules.json -> savedTokenCheck.services, and the cases are
# savedTokenCheck.cases; windows-app/test_launcher_rules.ps1 runs every case
# through Get-TokenCheckAnswer with THESE patterns and checks they are the
# contract's. The patterns are written so .NET and deploy.sh's grep -E read
# them identically: literal characters and ranges only (a POSIX class such as
# [[:space:]] is, to .NET, a set of the letters in it - wrong, with no error).
function Get-TokenCheckPatterns([string]$Service) {
  if ($Service -eq 'cloudflare') {
    return [pscustomobject]@{
      Url = 'https://api.cloudflare.com/client/v4/user/tokens/verify'
      Accepted = "`"success`":[ `t]*true"
      Refused = "`"success`":[ `t]*false"
    }
  }
  if ($Service -eq 'github') {
    return [pscustomobject]@{
      Url = 'https://api.github.com/user'
      Accepted = "`"login`"[ `t]*:"
      Refused = "`"message`":[ `t]*`"Bad credentials`""
    }
  }
  return [pscustomobject]@{
    Url = 'https://api.netlify.com/api/v1/user'
    Accepted = "`"id`"[ `t]*:"
    Refused = "`"code`":[ `t]*4[0-9][0-9]"
  }
}

# Pure over its arguments, so the contract's cases run against it. Status 0
# means nothing answered. Matched case-SENSITIVELY, as grep -E matches.
function Get-TokenCheckAnswer([int]$Status, [string]$Body, [string]$AcceptPattern, [string]$RefusalPattern) {
  if ($null -eq $Body) { $Body = '' }
  if ($Status -eq 400 -or $Status -eq 401 -or $Status -eq 403) {
    if (-not $RefusalPattern -or [regex]::IsMatch($Body, $RefusalPattern)) { return 'refused' }
    return 'unheard'
  }
  if ($Status -ge 200 -and $Status -le 299) {
    if (-not $AcceptPattern -or [regex]::IsMatch($Body, $AcceptPattern)) { return 'accepted' }
    return 'unheard'
  }
  return 'unheard'
}

# Asks once and returns the status and the body, never throwing: every
# failure to get an answer is status 0. System.Net.Http rather than
# Invoke-WebRequest, because on Windows PowerShell 5.1 a 4xx THROWS there and
# its body is hard to get back reliably, and a refusal is read from its body.
# Redirects are not followed, so a captive portal's 302 is heard as itself
# (unheard), not as the portal's 200 page. The system proxy is used, as
# Invoke-WebRequest uses it; a proxy that asks for its own sign-in answers
# 407, which is "unheard" and keeps the token (reasoned, not measured: no
# such proxy here). The token goes in the Authorization header only. The
# request names Plantoir, as curl names itself: HttpClient names nothing unless
# told to, and GitHub answers a request that names no program 403, whatever its
# token, which was heard as "unheard" and stopped every GitHub deploy (#669).
# GitHub's answers carry the token's end date in a header (#1275), returned as
# TokenEnds. $Sent, when given, is JSON to send: the request is then a POST.
function Invoke-TokenCheck([string]$Url, [string]$Token, [string]$Sent = '') {
  $client = $null; $handler = $null; $request = $null; $response = $null
  try {
    Add-Type -AssemblyName System.Net.Http
    $handler = New-Object System.Net.Http.HttpClientHandler
    $handler.AllowAutoRedirect = $false
    $client = New-Object System.Net.Http.HttpClient($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(20)
    $request = New-Object System.Net.Http.HttpRequestMessage([System.Net.Http.HttpMethod]::Get, $Url)
    if ($Sent) {
      $request.Method = [System.Net.Http.HttpMethod]::Post
      $request.Content = New-Object System.Net.Http.StringContent($Sent, [System.Text.Encoding]::UTF8, 'application/json')
    }
    $request.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue('Bearer', $Token)
    [void]$request.Headers.TryAddWithoutValidation('User-Agent', 'Plantoir')
    $response = $client.SendAsync($request).GetAwaiter().GetResult()
    $body = ''
    try { $body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() } catch { $body = '' }
    $tokenEnds = ''
    foreach ($header in $response.Headers) {
      if ($header.Key -eq 'github-authentication-token-expiration') { $tokenEnds = [string](@($header.Value)[0]) }
    }
    return [pscustomobject]@{ Status = [int]$response.StatusCode; Body = [string]$body; TokenEnds = $tokenEnds }
  } catch {
    return [pscustomobject]@{ Status = 0; Body = ''; TokenEnds = '' }
  } finally {
    foreach ($disposable in @($response, $request, $client, $handler)) {
      if ($null -ne $disposable) { try { $disposable.Dispose() } catch {} }
    }
  }
}

# The word for one service's token, saved or just pasted. An empty token is
# refused, as deploy.sh's token_check_answer says. An accepted Cloudflare or
# GitHub token leaves its end date, or 'none', in $script:CHECKED_TOKEN_ENDS, read from the
# same answer, for Write-TokenEnd: no second request. Cloudflare's own word for
# it (active, expired, disabled) is left in $script:CHECKED_TOKEN_STATUS.
$script:CHECKED_TOKEN_ENDS = ''
$script:CHECKED_TOKEN_STATUS = ''
function Get-SavedTokenAnswer([string]$Service, [string]$Token) {
  $script:CHECKED_TOKEN_ENDS = ''
  $script:CHECKED_TOKEN_STATUS = ''
  if (-not $Token) { return 'refused' }
  $patterns = Get-TokenCheckPatterns $Service
  $heard = Invoke-TokenCheck $patterns.Url $Token
  $word = Get-TokenCheckAnswer $heard.Status $heard.Body $patterns.Accepted $patterns.Refused
  if ($word -eq 'accepted' -and $Service -eq 'cloudflare') {
    $script:CHECKED_TOKEN_ENDS = Get-CloudflareTokenEnd $heard.Body
    if (-not $script:CHECKED_TOKEN_ENDS) { $script:CHECKED_TOKEN_ENDS = 'none' }
    $script:CHECKED_TOKEN_STATUS = Get-CloudflareTokenStatusWord $heard.Body
  }
  if ($word -eq 'accepted' -and $Service -eq 'github') {
    $script:CHECKED_TOKEN_ENDS = Get-GitHubTokenEnd $heard.TokenEnds
    if (-not $script:CHECKED_TOKEN_ENDS) { $script:CHECKED_TOKEN_ENDS = 'none' }
  }
  return $word
}

# Best-effort account lookup, so that in the common case a teacher pastes a
# token and nothing else — the account ID is a 32-character hex string buried
# in the dashboard and asking for it loses people.
#
# This is deliberately NOT treated as proof of validity. Tested against a real
# token: /accounts can answer success with an EMPTY list, because listing
# accounts is its own permission and a token scoped only to Pages need not
# carry it. Returns $null to mean "ask the teacher", never "bad token".
function Get-CloudflareAccountId([string]$token) {
  if (-not $token) { return $null }
  try {
    $r = Invoke-RestMethod -Uri 'https://api.cloudflare.com/client/v4/accounts' `
                           -Headers @{ Authorization = "Bearer $token" } `
                           -Method GET -TimeoutSec 20
    if ($r.success) {
      $accounts = @($r.result)
      if ($accounts.Count -ge 1) { return $accounts[0].id }
    }
  } catch {}
  return $null
}

# Only reached when the token cannot name its own account.
function Read-CloudflareAccountId {
@"
One more thing from Cloudflare.

The token you just made is allowed to deploy, but not to look up which
Cloudflare account it belongs to - so the account's ID is needed as well.
This is the only time you will be asked for it.

  1. Open this page:  https://dash.cloudflare.com
  2. Choose "Workers & Pages" from the list on the left.
  3. Find "Account ID" on the right-hand side, and copy it.
     (It is also the long code in the address bar, just after
     dash.cloudflare.com/.)
"@ | Out-Host
  # The ▸ is spelled as a character code: this file has no byte-order mark and
  # Windows PowerShell 5.1 reads it in the system code page, where a literal
  # one arrives garbled (#490; the [char] convention used for · and — above).
  Assert-CanAsk cloudflareAccountID "Paste Cloudflare Account ID" ("Add your Cloudflare Account ID in Plantoir {0} Settings {0} Deploying, then deploy again." -f [char]0x25B8)
  $entered = (Read-Host "Paste Cloudflare Account ID").Trim()
  if ($entered -notmatch '^[0-9a-fA-F]{32}$') {
    Write-Host "That does not look like an Account ID (it should be 32 letters and digits)."
    return ''
  }
  return $entered.ToLower()
}

function Read-LegacyTokenXor {
  if (-not (Test-Path -LiteralPath $TOKENS_FILE) -or -not (Test-Path -LiteralPath $KEY_FILE)) { return $null }
  try {
    $json = Get-Content -LiteralPath $TOKENS_FILE -Raw -Encoding UTF8 | ConvertFrom-Json
    $obf  = $json.tokens.netlify.obf
    if (-not $obf) { return $null }
    $raw  = [Convert]::FromBase64String($obf)
    $key  = [IO.File]::ReadAllBytes($KEY_FILE)
    $out  = New-Object byte[] ($raw.Length)
    for ($i=0; $i -lt $raw.Length; $i++) { $out[$i] = $raw[$i] -bxor $key[$i % $key.Length] }
    return [Text.Encoding]::UTF8.GetString($out)
  } catch { return $null }
}
function Read-LegacyTokenPlain {
  if (-not (Test-Path -LiteralPath $TOKENS_FILE)) { return $null }
  try {
    $txt     = Get-Content -LiteralPath $TOKENS_FILE -Raw -Encoding UTF8
    $pattern = '(?i)"(netlify|netlify_token|NETLIFY_AUTH_TOKEN|token)"\s*:\s*"([^"]+)"'
    $m       = [regex]::Match($txt, $pattern)
    if ($m.Success) { return $m.Groups[2].Value }
  } catch {}
  return $null
}
# The token a folder's old tokens file still holds, or '' (#926): the one the
# next deploy to Netlify moves into Credential Manager and deploys with.
function Get-OldTokensFileToken {
  $found = Read-LegacyTokenXor
  if (-not $found) { $found = Read-LegacyTokenPlain }
  # A key file that is not this folder's gives characters no token has, and a
  # request with them is never sent: that is no token, not a service that did
  # not answer.
  return (Get-TidiedToken ([string]$found)).Token
}
# Takes Netlify's token out of the old tokens file, in every shape the two
# readers above read, or Settings would go on showing a token just removed.
function Prune-LegacyNetlifyEntry {
  if (-not (Test-Path -LiteralPath $TOKENS_FILE)) { return }
  try {
    $json = [IO.File]::ReadAllText($TOKENS_FILE) | ConvertFrom-Json
    if ($null -eq $json) { return }
    $plainNames = @('netlify', 'netlify_token', 'NETLIFY_AUTH_TOKEN', 'token')
    $changed = $false
    $holders = @($json)
    if ($json.tokens -is [System.Management.Automation.PSCustomObject]) {
      if ($json.tokens.PSObject.Properties['netlify']) {
        $json.tokens.PSObject.Properties.Remove('netlify')
        $changed = $true
      }
      $holders += $json.tokens
    }
    foreach ($holder in $holders) {
      foreach ($property in @($holder.PSObject.Properties)) {
        if (($plainNames -contains $property.Name) -and ($property.Value -is [string])) {
          $holder.PSObject.Properties.Remove($property.Name)
          $changed = $true
        }
      }
    }
    if (-not $changed) { return }
    # A file whose list of tokens is now empty goes, as deploy.sh's does.
    $left = @($json.PSObject.Properties).Count
    if ($json.tokens -is [System.Management.Automation.PSCustomObject] -and @($json.tokens.PSObject.Properties).Count -eq 0) { $left = 0 }
    if ($left -gt 0) {
      [IO.File]::WriteAllText($TOKENS_FILE, ($json | ConvertTo-Json -Depth 20))
    } else {
      Remove-Item -LiteralPath $TOKENS_FILE -Force
    }
  } catch {}
}

# Asked only where a person is at the keyboard; guarded on the line above the
# question, as every question here is. The answer is in memory only.
function Read-PastedToken([string]$Id, [string]$Question, [string]$WhatToDo = 'Deploy this section once from Plantoir, where you can paste it. It is saved afterwards.') {
  Assert-CanAsk $Id $Question $WhatToDo
  $typed = Read-Host -AsSecureString $Question
  $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($typed)
  try     { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer) }
  finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer) }
}

# The paste rule (deployTokens.paste): what is kept of what was pasted, or why
# it cannot be a token. Whitespace of every kind is trimmed from both ends
# (a no-break space, a zero-width space and a byte-order mark included), and
# one leading "Bearer " taken off. Whitespace left inside is refused, never
# removed: a paste with some is two things pasted. So is anything that is not
# printable ASCII, and a quote mark or a backtick.
function Get-TidiedToken([string]$Pasted) {
  [char[]]$anySpace = @([char]0x20, [char]0x09, [char]0x0A, [char]0x0B, [char]0x0C, [char]0x0D, [char]0xA0, [char]0x200B, [char]0xFEFF)
  [char[]]$quoteMarks = @([char]0x22, [char]0x27, [char]0x60)
  $tidied = ([string]$Pasted).Trim($anySpace)
  # By regular expression, never -eq, which passes over characters that take
  # no room, such as a soft hyphen.
  if ([regex]::IsMatch($tidied, '^[Bb][Ee][Aa][Rr][Ee][Rr][ \t\n\v\f\r]')) {
    $tidied = $tidied.Substring(7).Trim($anySpace)
  }
  $problem = ''
  if ($tidied.Length -eq 0 -or [regex]::IsMatch($tidied, '^[Bb][Ee][Aa][Rr][Ee][Rr]\z')) { $problem = 'tokenEmpty' }
  elseif ($tidied.IndexOfAny($anySpace) -ge 0) { $problem = 'tokenHasSpaces' }
  elseif ([regex]::IsMatch($tidied, '[^\x21-\x7E]') -or $tidied.IndexOfAny($quoteMarks) -ge 0) { $problem = 'tokenNotPlainText' }
  if ($problem) { $tidied = '' }
  return [pscustomobject]@{ Token = $tidied; Problem = $problem }
}

# What Cloudflare's token check says about the token itself
# (deployTokens.endDate.reading): its status word, and its end date exactly as
# Cloudflare wrote it, or ''. An end date in any other shape than the one the
# apps read back is dropped rather than guessed at. Read as text, as deploy.sh
# reads it, because ConvertFrom-Json may turn a date into another spelling.
function Get-CloudflareTokenStatusWord([string]$Body) {
  $found = [regex]::Match($Body, "`"status`"[ `t]*:[ `t]*`"([a-z]+)`"")
  if ($found.Success) { return $found.Groups[1].Value }
  return ''
}
function Get-CloudflareTokenEnd([string]$Body) {
  $found = [regex]::Match($Body, "`"expires_on`"[ `t]*:[ `t]*`"([^`"]*)`"")
  if (-not $found.Success) { return '' }
  $end = $found.Groups[1].Value
  if ([regex]::IsMatch($end, '^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]+)?(Z|[+-][0-9]{2}:[0-9]{2})\z')) { return $end }
  return ''
}

# GitHub's header, "2027-01-09 00:30:58 UTC", as the same instant in the shape
# the apps read back (deployTokens.endDate.reading.githubRule), or ''.
function Get-GitHubTokenEnd([string]$Header) {
  $found = [regex]::Match($Header, '^([0-9]{4}-[0-9]{2}-[0-9]{2}) ([0-9]{2}:[0-9]{2}:[0-9]{2}) (?:UTC|([+-][0-9]{2}):?([0-9]{2}))\z')
  if (-not $found.Success) { return '' }
  $zone = 'Z'
  if ($found.Groups[3].Success) { $zone = $found.Groups[3].Value + ':' + $found.Groups[4].Value }
  return $found.Groups[1].Value + 'T' + $found.Groups[2].Value + $zone
}

# Whether GitHub says this token may not make a repository, which every first
# deploy does (#1275, deployTokens.check). Its account check says yes to a
# token that may do nothing. It is asked for a repository with NO name: GitHub
# makes none without one, so nothing can change. Only GitHub's own refusal
# counts; any other answer says nothing of the token.
function Test-GitHubTokenCannotDeploy([string]$Token) {
  $heard = Invoke-TokenCheck 'https://api.github.com/user/repos' $Token '{}'
  return $heard.Status -eq 403 -and [regex]::IsMatch($heard.Body, "`"message`":[ `t]*`"Resource not accessible by personal access token`"")
}

# The service's answer about the token (deployTokens.check): Answer, Problem
# and EndsOn, '' for nothing. The word comes from Get-TokenCheckAnswer, the one
# classifier; a Cloudflare token it accepts is then refused when Cloudflare
# itself says it has expired or been turned off, and, with an Account ID, when
# it cannot see that account's Pages projects.
function Get-DeployTokenCheck([string]$Service, [string]$Token, [string]$Account) {
  $patterns = Get-TokenCheckPatterns $Service
  $heard = Invoke-TokenCheck $patterns.Url $Token
  $word = Get-TokenCheckAnswer $heard.Status $heard.Body $patterns.Accepted $patterns.Refused
  if ($word -eq 'refused') { return [pscustomobject]@{ Answer = 'refused'; Problem = 'tokenRefused'; EndsOn = '' } }
  if ($word -ne 'accepted') { return [pscustomobject]@{ Answer = 'unheard'; Problem = ''; EndsOn = '' } }
  # GitHub's answer names the account, not what the token may do: a save asks
  # that as well (Test-GitHubTokenCannotDeploy).
  if ($Service -eq 'github') { return [pscustomobject]@{ Answer = 'accepted'; Problem = ''; EndsOn = (Get-GitHubTokenEnd $heard.TokenEnds) } }
  if ($Service -ne 'cloudflare') { return [pscustomobject]@{ Answer = 'accepted'; Problem = ''; EndsOn = '' } }
  $endsOn = Get-CloudflareTokenEnd $heard.Body
  $status = Get-CloudflareTokenStatusWord $heard.Body
  if ($status -ceq 'expired') { return [pscustomobject]@{ Answer = 'refused'; Problem = 'tokenExpired'; EndsOn = $endsOn } }
  if ($status -ceq 'disabled') { return [pscustomobject]@{ Answer = 'refused'; Problem = 'tokenDisabled'; EndsOn = $endsOn } }
  if ($Account) {
    $heard = Invoke-TokenCheck ('https://api.cloudflare.com/client/v4/accounts/{0}/pages/projects' -f $Account) $Token
    $word = Get-TokenCheckAnswer $heard.Status $heard.Body $patterns.Accepted $patterns.Refused
    # 404 is how Cloudflare may answer an account the token does not name; it
    # is a refusal only when the body is Cloudflare's own.
    if ($word -eq 'refused' -or ($heard.Status -eq 404 -and [regex]::IsMatch($heard.Body, $patterns.Refused))) {
      return [pscustomobject]@{ Answer = 'refused'; Problem = 'tokenCannotUseAccount'; EndsOn = $endsOn }
    }
    if ($word -ne 'accepted') { return [pscustomobject]@{ Answer = 'unheard'; Problem = ''; EndsOn = '' } }
  }
  return [pscustomobject]@{ Answer = 'accepted'; Problem = ''; EndsOn = $endsOn }
}

# Can this token reach the class website a marker names? Answers reachable,
# unreachable, unheard, noSite or unchecked (deployTokens.reachability).
# "unreachable" is the service's own 401, 403 or 404, because that is what
# makes the next deploy create a NEW site at a new address and report success.
# A marker that is not JSON, or names its site in a shape no host gives, is
# unheard, never passed over. "noSite" is a marker that names no site at all
# (the app writes one holding only choices before a first share), which every
# caller passes over. "unchecked" is a Cloudflare marker with no Account ID to
# look it up in. A GitHub repository is public and answers anybody's token, so
# there the account the token signs in as is compared with the record's owner
# (githubPages.token.belongsTo).
function Get-SiteReachability([string]$Service, [string]$Token, [string]$Account, [string]$MarkerPath) {
  $key = 'id'
  if ($Service -eq 'cloudflare') { $key = 'name' }
  if ($Service -eq 'github') { $key = 'owner' }
  try {
    $text = [IO.File]::ReadAllText($MarkerPath)
    if (-not $text.TrimStart().StartsWith('{')) { return 'unheard' }
    $marker = $text | ConvertFrom-Json
  } catch { return 'unheard' }
  if ($null -eq $marker) { return 'unheard' }
  $hasTheKey = $false
  $site = $null
  # The top level only, and the key in its own case.
  foreach ($property in @($marker.PSObject.Properties)) {
    if ($property.Name -ceq $key) { $hasTheKey = $true; $site = $property.Value }
  }
  if (-not $hasTheKey) { return 'noSite' }
  if ($site -isnot [string]) { return 'unheard' }
  if ($site.Length -eq 0) { return 'noSite' }
  if (-not [regex]::IsMatch($site, '^[A-Za-z0-9._-]+\z')) { return 'unheard' }
  if ($Service -eq 'github') {
    $patterns = Get-TokenCheckPatterns $Service
    $heard = Invoke-TokenCheck $patterns.Url $Token
    $word = Get-TokenCheckAnswer $heard.Status $heard.Body $patterns.Accepted $patterns.Refused
    if ($word -eq 'refused') { return 'unreachable' }
    if ($word -ne 'accepted') { return 'unheard' }
    $signedInAs = [regex]::Match($heard.Body, "`"login`"[ `t]*:[ `t]*`"([^`"]*)`"").Groups[1].Value
    if ([string]::Equals($signedInAs, $site, [StringComparison]::OrdinalIgnoreCase)) { return 'reachable' }
    return 'unreachable'
  }
  if ($Service -eq 'cloudflare') {
    if (-not $Account) { return 'unchecked' }
    $url = 'https://api.cloudflare.com/client/v4/accounts/{0}/pages/projects/{1}' -f $Account, $site
  } else {
    $url = 'https://api.netlify.com/api/v1/sites/{0}' -f $site
  }
  $heard = Invoke-TokenCheck $url $Token
  if ($heard.Status -ge 200 -and $heard.Status -le 299) { return 'reachable' }
  $patterns = Get-TokenCheckPatterns $Service
  $isTheirRefusal = [regex]::IsMatch($heard.Body, $patterns.Refused)
  if (@(401, 403, 404) -contains $heard.Status -and $isTheirRefusal) { return 'unreachable' }
  return 'unheard'
}

# The LIVE markers of the class websites this folder has deployed to one
# service, each with its Path and its Place ("COURSE/SECTION", or
# "COURSE/plans-<year>" for a course's unit plans). With a course, only that
# deploy's own: its section's, or, for 'plans', the course's plans markers.
# section<N>.previous-<stamp>.json is last year's and is never tried, and a
# course folder whose name starts with a dot is still being made.
#   Netlify: courses\<C>\.netlify_sites\section<N>.json, or, for a section
#     with none, the old place deploy.py still reads. On Windows that is in the
#     builds folder (toolchain_paths.merged_output_root with
#     PLANTOIR_BUILD_ROOT), never in the working folder.
#   Cloudflare: courses\<C>\.cloudflare_sites\section<N>.json and
#     plans-<year>.json.
#   GitHub: courses\<C>\.github_sites\section<N>.json.
function Get-DeployedMarkers([string]$Service, [string]$OnlyCourse = '', [string]$OnlySection = '') {
  $found = @()
  $coursesFolder = Join-Path $ScriptDir 'courses'
  if (-not [IO.Directory]::Exists($coursesFolder)) { return }
  $courseNames = @()
  foreach ($folder in [IO.Directory]::GetDirectories($coursesFolder)) {
    $name = [IO.Path]::GetFileName($folder)
    if (-not $name.StartsWith('.')) { $courseNames += $name }
  }
  [string[]]$courseNames = $courseNames
  if ($courseNames.Count -eq 0) { return }
  [Array]::Sort($courseNames, [StringComparer]::Ordinal)

  $kept = '.netlify_sites'
  $shape = '^section([0-9]+)\.json\z'
  if ($Service -eq 'cloudflare') { $kept = '.cloudflare_sites'; $shape = '^(?:section([0-9]+)|(plans-[0-9]{4}))\.json\z' }
  if ($Service -eq 'github') { $kept = '.github_sites' }
  foreach ($course in $courseNames) {
    $folder = Join-Path (Join-Path $coursesFolder $course) $kept
    if (-not [IO.Directory]::Exists($folder)) { continue }
    [string[]]$files = [IO.Directory]::GetFiles($folder)
    [Array]::Sort($files, [StringComparer]::Ordinal)
    foreach ($file in $files) {
      $named = [regex]::Match([IO.Path]::GetFileName($file), $shape)
      if (-not $named.Success) { continue }
      $found += [pscustomobject]@{ Path = $file; Course = $course; Section = ($named.Groups[1].Value + $named.Groups[2].Value) }
    }
  }
  if ($Service -eq 'netlify') {
    $buildRoot = Join-Path $env:LOCALAPPDATA ('Plantoir\builds\' + $WORKDIR_ID)
    foreach ($course in $courseNames) {
      $folder = Join-Path $buildRoot $course
      if (-not [IO.Directory]::Exists($folder)) { continue }
      [string[]]$sections = [IO.Directory]::GetDirectories($folder)
      [Array]::Sort($sections, [StringComparer]::Ordinal)
      foreach ($section in $sections) {
        $named = [regex]::Match([IO.Path]::GetFileName($section), '^section([0-9]+)\z')
        $file = Join-Path $section '.netlify_site.json'
        if (-not $named.Success -or -not [IO.File]::Exists($file)) { continue }
        $number = $named.Groups[1].Value
        if ([IO.File]::Exists((Join-Path $coursesFolder ('{0}\.netlify_sites\section{1}.json' -f $course, $number)))) { continue }
        $found += [pscustomobject]@{ Path = $file; Course = $course; Section = $number }
      }
    }
  }
  foreach ($marker in $found) {
    $wanted = $true
    if ($OnlyCourse) {
      $wanted = $marker.Course -eq $OnlyCourse
      if ($OnlySection -eq 'plans') { $wanted = $wanted -and $marker.Section.StartsWith('plans-') }
      else { $wanted = $wanted -and $marker.Section -eq $OnlySection }
    }
    if ($wanted) { [pscustomobject]@{ Path = $marker.Path; Place = ('{0}/{1}' -f $marker.Course, $marker.Section) } }
  }
}

# Keeps a token, and answers whether Credential Manager took it: a refusal is
# said (couldNotSave), never a run that ends without a word.
function Save-DeployToken([string]$Service, [string]$Token) {
  try {
    if ($Service -eq 'cloudflare') { Set-CfTokenInCredMan $Token }
    elseif ($Service -eq 'github') { Set-GitHubTokenInCredMan $Token }
    else { Set-TokenInCredMan $Token }
    return $true
  } catch { return $false }
}

# What a deploy says when it does not save a token it was just given: the two
# lines of deployTokens.deployTimeRefusals, the first ending "saved as your
# token", which the app's FailureExplainer lifts and joins. No cross and no
# indent here; deploy.sh prints both. A character outside ASCII is a character
# code, because this file has no byte-order mark (#490).
function Get-TokenNotSavedLines([string]$Key, [string]$Service) {
  $whereSettingsIs = 'File {0} Settings {0} Deploying' -f [char]0x25B8
  switch -CaseSensitive ($Key) {
    'tokenEmpty' {
      'Nothing was pasted, so nothing was saved as your token.'
      "Copy the token from $Service's page, then deploy again and paste it."
    }
    'tokenHasSpaces' {
      'What was pasted has a space or a line break inside it, so it was not saved as your token.'
      "Copy the token again from $Service's page, and paste only the token itself."
    }
    'tokenNotPlainText' {
      'What was pasted has a character no token has, such as a curly quote, so it was not saved as your token.'
      "Copy the token again from $Service's page, and paste only the token itself."
    }
    'tokenCannotReachSite' {
      "That token cannot reach this section's existing $Service website, so it was not saved as your token."
      ("It may belong to another $Service account: paste one from the account this section was deployed with. If the website was deleted on purpose, save the token with Change Token{0} in {1}." -f [char]0x2026, $whereSettingsIs)
    }
    'tokenNotChecked' {
      "Plantoir could not reach $Service to check that token, so it was not saved as your token."
      'Check that this computer is online, then try again in a few minutes.'
    }
    'couldNotSave' {
      "$Service accepted that token, but it could not be saved as your token."
      'Restart the PC, then deploy again and paste it.'
    }
    'siteNotChecked' {
      "Plantoir could not reach $Service to check that token against this section's website, so it was not saved as your token."
      'Check that this computer is online, then try again in a few minutes.'
    }
  }
}
function Write-TokenNotSaved([string]$Key, [string]$Service) {
  foreach ($line in @(Get-TokenNotSavedLines $Key $Service)) { Write-Host $line }
}

# The saved Netlify token, or the old tokens file's, could not be checked: the
# deploy stops and the token stays (#705, #923).
function Write-NetlifyWasNotReached {
  Write-Host "Plantoir could not reach Netlify to check the saved token, so this section was not deployed there."
  Write-Host "   The token is still saved. Check that this computer is online, then try again in a few minutes."
}

# This run's own websites: the section's, or for --plans the course's shared
# unit plans (deploy.sh's check_the_pasted_token_for_this_deploy).
function Get-PlaceAPastedTokenIsTriedOn {
  if ($PLANS_MODE) { return 'plans' }
  return [string]$SECTION_NUM
}

# A token pasted at a deploy, tried against that deploy's own website before
# it is saved (#696). Says nothing when it may be saved; says the two lines and
# ends the run when not.
function Stop-WhenThePastedTokenCannotReach([string]$Service, [string]$Token, [string]$Account) {
  $serviceName = 'Netlify'
  if ($Service -eq 'cloudflare') { $serviceName = 'Cloudflare' }
  if ($Service -eq 'github') { $serviceName = 'GitHub' }
  foreach ($marker in @(Get-DeployedMarkers $Service $COURSE_CODE (Get-PlaceAPastedTokenIsTriedOn))) {
    $reach = Get-SiteReachability $Service $Token $Account $marker.Path
    if ($reach -eq 'unreachable') { Write-TokenNotSaved 'tokenCannotReachSite' $serviceName; exit 1 }
    if ($reach -eq 'unheard' -or $reach -eq 'unchecked') { Write-TokenNotSaved 'siteNotChecked' $serviceName; exit 1 }
  }
}

# The end date of the Cloudflare or GitHub token a deploy is using, for the app to keep
# (deployTokens.endDate.marker): one machinery line, kept out of the console.
# Nothing when the date was not read, so a dropped connection never erases a
# date the app already has. Never the token.
function Write-TokenEnd([string]$EndsOn, [string]$Service = 'cloudflare') {
  if ($EndsOn) { Write-Host ("PLANTOIR_TOKEN_ENDS: {0} {1}" -f $Service, $EndsOn) }
}

# The --token mode's one line of JSON (deployTokens.answerShape). A course's
# name may hold letters outside ASCII, so those are written as \u escapes and
# no code page can change them.
function ConvertTo-TokenAnswerText([string]$Text) {
  if (-not $Text) { return 'null' }
  $written = New-Object System.Text.StringBuilder
  foreach ($character in $Text.ToCharArray()) {
    $code = [int]$character
    if ($code -lt 0x20 -or $code -gt 0x7E -or $code -eq 0x22 -or $code -eq 0x5C) { $null = $written.AppendFormat('\u{0:x4}', $code) }
    else { $null = $written.Append($character) }
  }
  return '"' + $written.ToString() + '"'
}
function Write-TokenAnswer([bool]$Saved, [string]$Answer, [string]$Problem = '', [string]$EndsOn = '', $Unreachable = @(), $Unchecked = @()) {
  $lists = @()
  foreach ($places in @($Unreachable, $Unchecked)) {
    $written = @()
    foreach ($place in $places) { $written += (ConvertTo-TokenAnswerText $place) }
    $lists += ($written -join ',')
  }
  $savedWord = 'false'
  if ($Saved) { $savedWord = 'true' }
  Write-Host ('{{"saved":{0},"answer":{1},"endsOn":{2},"problem":{3},"unreachable":[{4}],"unchecked":[{5}]}}' -f $savedWord, (ConvertTo-TokenAnswerText $Answer), (ConvertTo-TokenAnswerText $EndsOn), (ConvertTo-TokenAnswerText $Problem), $lists[0], $lists[1])
}

# All of standard input as UTF-8, whatever this PC's code page is: a paste
# with a line break inside is then refused by the paste rule rather than cut
# at the break, and a no-break space is still one.
function Read-PipedToken {
  $reader = New-Object System.IO.StreamReader([Console]::OpenStandardInput(), (New-Object System.Text.UTF8Encoding($false)))
  try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
}

# `deploy.ps1 --token saved|status|save|remove --target netlify|cloudflare|github
# [--account <ID>] [--use-anyway]` (deployTokens.launcherMode): a mode of its
# own, with no course and no section. It answers with ONE line of JSON and
# nothing else, and never prints, logs or passes on the token; save reads the
# token from standard input only; saved asks Credential Manager alone whether a
# token is there: no request, and the token is not read. A refusal of an argument is a plain line and
# exit 1, which the app reads as no answer.
function Invoke-TokenMode([string[]]$Arguments) {
  $action = ''; $service = ''; $account = ''; $useAnyway = $false
  # Read here, because the deploy's own flags are read only later: under it
  # the question below refuses rather than waits.
  $NON_INTERACTIVE = $false
  if ($null -eq $Arguments) { $Arguments = @() }
  for ($k = 0; $k -lt $Arguments.Count; $k++) {
    $argument = $Arguments[$k]
    if (@('saved', 'status', 'save', 'remove') -ccontains $argument) {
      if ($action) { Write-Host "--token takes one of saved, status, save or remove."; exit 1 }
      $action = $argument
    } elseif ($argument -ceq '--non-interactive') {
      $NON_INTERACTIVE = $true
    } elseif ($argument -ceq '--use-anyway') {
      $useAnyway = $true
    } elseif ($argument -ceq '--target') {
      if ($k + 1 -ge $Arguments.Count) { Write-Host "Missing value for --target"; exit 1 }
      $k++; $service = $Arguments[$k].ToLowerInvariant()
    } elseif ($argument.StartsWith('--target=', [StringComparison]::Ordinal)) {
      $service = $argument.Substring(9).ToLowerInvariant()
    } elseif ($argument -ceq '--account') {
      if ($k + 1 -ge $Arguments.Count) { Write-Host "Missing value for --account"; exit 1 }
      $k++; $account = $Arguments[$k]
    } elseif ($argument.StartsWith('--account=', [StringComparison]::Ordinal)) {
      $account = $argument.Substring(10)
    } else {
      # Not repeated back: it could be a token typed in the wrong place.
      Write-Host "Unknown option for --token."
      exit 1
    }
  }
  if (-not $action) { Write-Host "--token takes one of saved, status, save or remove."; exit 1 }
  if ($service -cne 'netlify' -and $service -cne 'cloudflare' -and $service -cne 'github') {
    Write-Host "--token needs --target netlify, --target cloudflare or --target github."
    exit 1
  }
  # An Account ID that is not 32 letters and digits cannot name an account. A
  # Cloudflare SAVE refuses it rather than keep a token unchecked against the
  # account; status makes the checks it can without it.
  $account = ($account -replace '\s', '').ToLowerInvariant()
  $accountIsWhole = $true
  if ($account -and -not [regex]::IsMatch($account, '^[0-9a-f]{32}\z')) { $account = ''; $accountIsWhole = $false }

  Import-CredentialStore
  if ($action -eq 'remove') {
    if ($service -eq 'netlify') {
      Remove-TokenInCredMan
      Prune-LegacyNetlifyEntry
    } elseif ($service -eq 'github') {
      Remove-GitHubTokenInCredMan
    } else {
      # The account entry stays: the Account ID belongs to Settings.
      Remove-CfTokenInCredMan
    }
    # Looked at, not taken for granted: Credential Manager may refuse, and the
    # old tokens file may be held by another program. No answer then, which the
    # app says as such.
    $isLeft = (Get-StoredTokenPresence $service) -ne 0
    if (-not $isLeft -and $service -eq 'netlify' -and (Get-OldTokensFileToken)) { $isLeft = $true }
    if ($isLeft) { Write-Host "The token could not be removed."; exit 1 }
    Write-TokenAnswer $false 'notSaved'
    exit 0
  }

  if ($action -eq 'saved') {
    $presence = Get-StoredTokenPresence $service
    # The old tokens file counts for Netlify, as the next deploy uses it (#926).
    if ($presence -eq 0 -and $service -eq 'netlify' -and (Get-OldTokensFileToken)) { $presence = 1 }
    if ($presence -eq 1) { Write-TokenAnswer $true 'notChecked' }
    elseif ($presence -eq 0) { Write-TokenAnswer $false 'notSaved' }
    else { Write-TokenAnswer $false 'unheard' }
    exit 0
  }

  if ($action -eq 'status') {
    $isFromTheOldFile = $false
    if ($service -eq 'cloudflare') { $savedToken = Get-CfTokenFromCredMan }
    elseif ($service -eq 'github') { $savedToken = Get-GitHubTokenFromCredMan }
    else { $savedToken = Get-TokenFromCredMan }
    # A store that did not answer is not an empty one (#1129): no answer, which
    # the app says as such.
    if (-not $savedToken -and (Get-StoredTokenPresence $service) -lt 0) { Write-Host "Credential Manager did not answer."; exit 1 }
    # A folder with only the old tokens file: the next deploy uses that token,
    # unless Netlify refuses it, and then there is none (#926).
    if (-not $savedToken -and $service -eq 'netlify') {
      $savedToken = Get-OldTokensFileToken
      $isFromTheOldFile = $true
    }
    if (-not $savedToken) { Write-TokenAnswer $false 'notSaved'; exit 0 }
    $checked = Get-DeployTokenCheck $service $savedToken $account
    $savedToken = $null
    if ($isFromTheOldFile -and $checked.Answer -eq 'refused') { Write-TokenAnswer $false 'notSaved'; exit 0 }
    # Never cleared from here, refused or not: Settings shows it refused and
    # leaves the change to the teacher.
    Write-TokenAnswer $true $checked.Answer $checked.Problem $checked.EndsOn
    exit 0
  }

  # save
  if ($service -eq 'cloudflare' -and -not $accountIsWhole) { Write-TokenAnswer $false 'notSent' 'accountNotValid'; exit 0 }
  if ([Console]::IsInputRedirected) {
    $pasted = Read-PipedToken
  } else {
    $pasted = Read-PastedToken settingsToken "Paste the token" ("Save the token with Change Token{0} in Plantoir {1} Settings {1} Deploying." -f [char]0x2026, [char]0x25B8)
  }
  $tidied = Get-TidiedToken $pasted
  $pasted = $null
  if ($tidied.Problem) { Write-TokenAnswer $false 'notSent' $tidied.Problem; exit 0 }
  $checked = Get-DeployTokenCheck $service $tidied.Token $account
  if ($checked.Answer -ne 'accepted') { Write-TokenAnswer $false $checked.Answer $checked.Problem $checked.EndsOn; exit 0 }

  # A GitHub token that may not make a website is said here, not when a deploy
  # stops (#1275).
  if ($service -eq 'github' -and (Test-GitHubTokenCannotDeploy $tidied.Token)) { Write-TokenAnswer $false 'refused' 'tokenCannotDoThis' $checked.EndsOn; exit 0 }

  # A token that cannot reach this folder's class websites is not saved until
  # the teacher says so (#696, second ruling), because the next deploy would
  # make each one again at a new address and call it a success.
  if (-not $useAnyway) {
    $unreachable = @(); $unchecked = @()
    foreach ($marker in @(Get-DeployedMarkers $service)) {
      $reach = Get-SiteReachability $service $tidied.Token $account $marker.Path
      # 'unchecked' (no Account ID to look the project up in) does not stop
      # the save: no deploy to Cloudflare from Plantoir starts without one.
      if ($reach -eq 'unreachable') { $unreachable += $marker.Place }
      elseif ($reach -eq 'unheard') { $unchecked += $marker.Place }
    }
    if ($unreachable.Count -gt 0) { Write-TokenAnswer $false 'accepted' 'tokenCannotReachSites' $checked.EndsOn $unreachable; exit 0 }
    if ($unchecked.Count -gt 0) { Write-TokenAnswer $false 'unheard' 'sitesNotChecked' '' @() $unchecked; exit 0 }
  }
  if (-not (Save-DeployToken $service $tidied.Token)) { Write-TokenAnswer $false 'accepted' 'couldNotSave' $checked.EndsOn; exit 0 }
  Write-TokenAnswer $true 'accepted' '' $checked.EndsOn
  exit 0
}

# >>> TOKEN MODE DISPATCH >>>
if ($args.Count -ge 1 -and [string]$args[0] -ceq '--token') {
  $tokenModeArguments = @()
  for ($i = 1; $i -lt $args.Count; $i++) { $tokenModeArguments += [string]$args[$i] }
  Invoke-TokenMode $tokenModeArguments
}
# <<< TOKEN MODE DISPATCH <<<

# ======================
# Arg parsing
# ======================
if ($args.Count -lt 2) { Show-Help; exit 1 }

$COURSE_CODE = $args[0].ToUpperInvariant()

# A course code may not begin with a dot, and the refusal is here rather than
# in a comment claiming it cannot happen. Plantoir builds a reference course
# under a HIDDEN folder inside courses/ and renames it into place as the last
# act; handed that hidden name, this script used to treat it as an ordinary
# course, and during the copy there is no marker yet to refuse it. The app can
# never pass such a name, but a person or another program can type one.
if ($COURSE_CODE -like '.*') {
    Write-Host ""
    Write-Host "A course code cannot begin with a dot."
    Write-Host "   Choose one of your courses - the codes in Plantoir's sidebar."
    Write-Host ""
    exit 1
}
# BEGIN Deploy flags
# `deploy.ps1 <CODE> --plans ...` shares the course's unit plans (#709, #824)
# rather than deploying a section: --plans takes the section number's place,
# and every step below that is about a section's built site is skipped in this
# mode ($PLANS_MODE). The steps come in deploy.sh's order.
$PLANS_MODE  = ([string]$args[1] -ceq '--plans')
$SECTION_NUM = $args[1]
if ($PLANS_MODE) { $SECTION_NUM = '' }
$DIAGNOSE    = ''
$TEAM_SLUG   = ''
$RESET_TOKEN = $false
$TO_FOLDER = ''
# Where a folder deploy, or one to GitHub Pages (#669), keeps what it replaces
# or removes (#1071 D1a): the app's own place, given for its Undo; empty, nothing is kept.
$KEEP_REPLACED_IN = ''
# #1071 D4c, Plantoir's own use: a folder holding the one page an Undo of
# a section's first deploy stands in for the class site. deploy.py uploads
# it to the section's recorded website and nothing is built or recorded.
$ONE_PAGE = ''
# #669, Plantoir's own use: Undo and Redo of a GitHub Pages deploy send the
# version kept in --keep-replaced-in again, while the website still shows the
# version given with --replacing. Nothing is built.
$PUT_BACK_VERSION = ''
$REPLACING_VERSION = ''
# --report-preflight-changes <file> (#1097), Plantoir's own use, as deploy.sh
# takes it: a rebuild this deploy makes, here or in deploy.py, writes nothing
# inside the course and writes what it would have changed to that file
# (preview.ps1's flag, passed on), so the app makes it part of the deploy's one
# step. A deploy typed at a prompt passes none, and its rebuild writes in the
# course as before.
$REPORT_PREFLIGHT_CHANGES = ''
$TARGET = 'netlify'
# Whether --target was typed. Without it, and without --to-folder, the
# destination comes from the course's own settings (#739, below).
$TARGET_WAS_GIVEN = $false
$ACCOUNT_ARG = ''
$NON_INTERACTIVE = $false
# Set by the app for a deploy a teacher is watching (#1129,
# deployTokens.partWay): an account or a token is never asked for part-way.
$ACCOUNTS_FROM_SETTINGS = $false
# Sharing unit plans: every one of these is refused without --plans.
$PLAN_PROTECT = $false
$PLAN_REMOVE_PASSWORD = $false
$PLAN_CHANGE_PASSWORD = $false
$PLAN_PASSWORD_ONLY = $false
$PLAN_KEYS_OPENLY = $false
$PLAN_ANSWER_KEYS = $false
$PLAN_STOP = $false
$PLAN_PUT_BACK = $false
$PLAN_CANCELLED = $false
$PLAN_DO_NOT_WAIT = $false
$PLAN_YEAR = ''
$PLAN_YEAR_GIVEN = $false
$PLAN_FLAG_SEEN = ''
# Every flag as typed, kept for the legs of a course with more than one
# destination (below), which run this script again once per destination.
$DEPLOY_FLAGS_AS_GIVEN = @()
if ($args.Count -gt 2) { $DEPLOY_FLAGS_AS_GIVEN = @($args[2..($args.Count - 1)]) }

for ($i = 2; $i -lt $args.Count; $i++) {
  switch -Regex ($args[$i]) {
    '^--help$|^-h$'      { Show-Help; exit 0 }
    '^--diagnose$'       { $DIAGNOSE = '--diagnose'; continue }
    '^--non-interactive$' { $NON_INTERACTIVE = $true; continue }
    '^--accounts-from-settings$' { $ACCOUNTS_FROM_SETTINGS = $true; continue }
    '^--target$'         { if ($i + 1 -ge $args.Count) { Write-Host "Missing value for --target"; Show-Help; exit 1 }; $TARGET = ([string]$args[$i+1]).ToLower(); $TARGET_WAS_GIVEN = $true; $i++; continue }
    '^--target=(.+)$'    { $TARGET = $Matches[1].ToLower(); $TARGET_WAS_GIVEN = $true; continue }
    '^--account$'        { if ($i + 1 -ge $args.Count) { Write-Host "Missing value for --account"; Show-Help; exit 1 }; $ACCOUNT_ARG = ([string]$args[$i+1]).Trim(); $i++; continue }
    '^--account=(.+)$'   { $ACCOUNT_ARG = $Matches[1].Trim(); continue }
    '^--team$'           { if ($i + 1 -ge $args.Count) { Write-Host "Missing value for --team"; Show-Help; exit 1 }; $TEAM_SLUG = $args[$i+1]; $i++; continue }
    '^--team=(.+)$'      { $TEAM_SLUG = $Matches[1]; continue }
    '^--team-slug$'      { if ($i + 1 -ge $args.Count) { Write-Host "Missing value for --team-slug"; Show-Help; exit 1 }; $TEAM_SLUG = $args[$i+1]; $i++; continue }
    '^--team-slug=(.+)$' { $TEAM_SLUG = $Matches[1]; continue }
    '^--to-folder$'      { if ($i + 1 -ge $args.Count) { Write-Host "Missing value for --to-folder"; Show-Help; exit 1 }; $TO_FOLDER = $args[$i+1]; $i++; continue }
    '^--to-folder=(.+)$' { $TO_FOLDER = $Matches[1]; continue }
    '^--reset-token$'    { $RESET_TOKEN = $true; continue }
    '^--logout$'         { $RESET_TOKEN = $true; continue }
    '^--keep-replaced-in$' { if ($i + 1 -ge $args.Count) { Write-Host "Missing value for --keep-replaced-in"; Show-Help; exit 1 }; $KEEP_REPLACED_IN = [string]$args[$i+1]; $i++; continue }
    '^--keep-replaced-in=(.+)$' { $KEEP_REPLACED_IN = [string]$Matches[1]; continue }
    '^--report-preflight-changes$' { if ($i + 1 -ge $args.Count -or -not [string]$args[$i+1]) { Write-Host "Missing value for --report-preflight-changes"; Show-Help; exit 1 }; $REPORT_PREFLIGHT_CHANGES = [string]$args[$i+1]; $i++; continue }
    '^--report-preflight-changes=(.*)$' { if (-not $Matches[1]) { Write-Host "Missing value for --report-preflight-changes"; Show-Help; exit 1 }; $REPORT_PREFLIGHT_CHANGES = [string]$Matches[1]; continue }
    '^--one-page$'       { if ($i + 1 -ge $args.Count) { Write-Host "Missing value for --one-page"; Show-Help; exit 1 }; $ONE_PAGE = [string]$args[$i+1]; $i++; continue }
    '^--one-page=(.+)$'  { $ONE_PAGE = [string]$Matches[1]; continue }
    '^--put-back-version$' { if ($i + 1 -ge $args.Count) { Write-Host "Missing value for --put-back-version"; Show-Help; exit 1 }; $PUT_BACK_VERSION = [string]$args[$i+1]; if ($PUT_BACK_VERSION -cnotmatch '^[0-9a-f]{40}\z') { Write-Host "--put-back-version takes a version, 40 letters and digits."; exit 1 }; $i++; continue }
    '^--replacing$' { if ($i + 1 -ge $args.Count) { Write-Host "Missing value for --replacing"; Show-Help; exit 1 }; $REPLACING_VERSION = [string]$args[$i+1]; if ($REPLACING_VERSION -cnotmatch '^[0-9a-f]{40}\z') { Write-Host "--replacing takes a version, 40 letters and digits."; exit 1 }; $i++; continue }
    '^--protect$' { $PLAN_PROTECT = $true; if (-not $PLAN_FLAG_SEEN) { $PLAN_FLAG_SEEN = '--protect' }; continue }
    '^--remove-password$' { $PLAN_REMOVE_PASSWORD = $true; if (-not $PLAN_FLAG_SEEN) { $PLAN_FLAG_SEEN = '--remove-password' }; continue }
    '^--change-password$' { $PLAN_CHANGE_PASSWORD = $true; if (-not $PLAN_FLAG_SEEN) { $PLAN_FLAG_SEEN = '--change-password' }; continue }
    '^--password-only$' { $PLAN_PASSWORD_ONLY = $true; if (-not $PLAN_FLAG_SEEN) { $PLAN_FLAG_SEEN = '--password-only' }; continue }
    '^--include-answer-keys$' { $PLAN_ANSWER_KEYS = $true; if (-not $PLAN_FLAG_SEEN) { $PLAN_FLAG_SEEN = '--include-answer-keys' }; continue }
    '^--send-answer-keys-openly$' { $PLAN_KEYS_OPENLY = $true; if (-not $PLAN_FLAG_SEEN) { $PLAN_FLAG_SEEN = '--send-answer-keys-openly' }; continue }
    '^--stop-sharing$' { $PLAN_STOP = $true; if (-not $PLAN_FLAG_SEEN) { $PLAN_FLAG_SEEN = '--stop-sharing' }; continue }
    '^--put-back$' { $PLAN_PUT_BACK = $true; if (-not $PLAN_FLAG_SEEN) { $PLAN_FLAG_SEEN = '--put-back' }; continue }
    '^--cancelled$' { $PLAN_CANCELLED = $true; if (-not $PLAN_FLAG_SEEN) { $PLAN_FLAG_SEEN = '--cancelled' }; continue }
    '^--do-not-wait$' { $PLAN_DO_NOT_WAIT = $true; if (-not $PLAN_FLAG_SEEN) { $PLAN_FLAG_SEEN = '--do-not-wait' }; continue }
    '^--year$'           { if ($i + 1 -ge $args.Count) { Write-Host "Missing value for --year"; Show-Help; exit 1 }; $PLAN_YEAR = [string]$args[$i+1]; $PLAN_YEAR_GIVEN = $true; if (-not $PLAN_FLAG_SEEN) { $PLAN_FLAG_SEEN = '--year' }; $i++; continue }
    '^--year=(.*)$'      { $PLAN_YEAR = [string]$Matches[1]; $PLAN_YEAR_GIVEN = $true; if (-not $PLAN_FLAG_SEEN) { $PLAN_FLAG_SEEN = '--year' }; continue }
    '^--plans$'          { Write-Host "--plans goes straight after the course code, in place of the section number."; exit 1 }
    default              { Write-Host "Unknown option: $($args[$i])"; Show-Help; exit 1 }
  }
}

# The one page goes to a website only, and must be a page: deploy.sh's two
# refusals, in its words (without its picture, as this script's other lines).
if ($ONE_PAGE -and ($TO_FOLDER -or -not $TARGET_WAS_GIVEN)) {
  Write-Host "--one-page goes to a website: give it with --target netlify, --target cloudflare or --target github. Nothing was uploaded."
  exit 1
}
if ($ONE_PAGE -and -not (Test-Path -LiteralPath (Join-Path $ONE_PAGE 'index.html') -PathType Leaf)) {
  Write-Host ("No page to upload at {0}. Nothing was uploaded." -f $ONE_PAGE)
  exit 1
}

if ($TARGET -ne 'netlify' -and $TARGET -ne 'cloudflare' -and $TARGET -ne 'github') {
  Write-Host ("Unknown deploy target '{0}'. Use netlify, cloudflare or github." -f $TARGET)
  exit 1
}

if (($PUT_BACK_VERSION -or $REPLACING_VERSION) -and
    ($TARGET -ne 'github' -or $TO_FOLDER -or -not $PUT_BACK_VERSION -or -not $REPLACING_VERSION -or -not $KEEP_REPLACED_IN)) {
  Write-Host "--put-back-version, --replacing and --keep-replaced-in go together, with --target github. Nothing was uploaded."
  exit 1
}

# ---- Sharing unit plans: what --plans may be given (#709) ----
# deploy.sh's refusals, in its order and words. netlifyNever and notToAFolder
# are contracts/shared-rules.json -> unitPlanning.share.refusals, word for word
# (PlanShareLauncherTests compares them).
function Stop-PlanFlags([string]$why) {
  Write-Host $why
  exit 1
}
if (-not $PLANS_MODE -and $PLAN_FLAG_SEEN) {
  Stop-PlanFlags ("{0} is for sharing unit plans: use it with --plans." -f $PLAN_FLAG_SEEN)
}
if ($PLANS_MODE) {
  $planShares = $PLAN_PROTECT -or $PLAN_REMOVE_PASSWORD -or $PLAN_CHANGE_PASSWORD -or $PLAN_ANSWER_KEYS
  if ($TO_FOLDER) { Stop-PlanFlags "Unit plans are shared through Cloudflare Pages, not to a folder." }
  if ($TARGET_WAS_GIVEN -and $TARGET -eq 'netlify') {
    Stop-PlanFlags "Unit plans are shared through Cloudflare Pages only, because Netlify's free plan cannot ask for a password."
  }
  if ($TARGET_WAS_GIVEN -and $TARGET -eq 'github') {
    Stop-PlanFlags "Unit plans are shared through Cloudflare Pages only, because GitHub Pages cannot ask for a password."
  }
  if ($PLAN_PROTECT -and $PLAN_REMOVE_PASSWORD) { Stop-PlanFlags "--protect and --remove-password cannot be given together." }
  if ($PLAN_STOP -and $planShares) { Stop-PlanFlags "--stop-sharing cannot be given with a flag that shares." }
  if ($PLAN_PUT_BACK -and ($PLAN_STOP -or $planShares -or $PLAN_KEYS_OPENLY)) {
    Stop-PlanFlags "--put-back cannot be given with a flag that shares or stops sharing."
  }
  if (-not $PLAN_PUT_BACK -and ($PLAN_CANCELLED -or $PLAN_DO_NOT_WAIT)) { Stop-PlanFlags "--cancelled and --do-not-wait go with --put-back." }
  if ($RESET_TOKEN -or $DIAGNOSE -or $TEAM_SLUG) { Stop-PlanFlags "--reset-token, --diagnose and --team are for deploying a section, not for --plans." }
  if ($ONE_PAGE) { Stop-PlanFlags "--one-page is for deploying a section, not for --plans." }
  if ($PLAN_YEAR_GIVEN -and $PLAN_YEAR -notmatch '^[0-9]{4}\z') { Stop-PlanFlags "--year takes the year a school year began in, such as 2026." }
  if ($PLAN_KEYS_OPENLY -and ($PLAN_STOP -or $PLAN_PASSWORD_ONLY)) {
    Stop-PlanFlags "--send-answer-keys-openly goes with a share, not with --stop-sharing or --password-only."
  }
  if ($PLAN_PASSWORD_ONLY -and (-not $PLAN_CHANGE_PASSWORD -or $PLAN_STOP -or $PLAN_REMOVE_PASSWORD -or $PLAN_ANSWER_KEYS)) {
    Stop-PlanFlags "--password-only goes with --change-password, and with no flag that shares or stops sharing."
  }
  # Unit plans go to Cloudflare Pages and nowhere else (Russell, 2026-11-12),
  # so the course's saved destinations below are never read in this mode.
  $TARGET = 'cloudflare'
}
# END Deploy flags

# The container path is gone on Windows: a copy without the bundled runtime
# cannot build anything, and the fix for a teacher is a reinstall.
# Asked after the flags, as deploy.sh does: a mistyped command is refused in
# the same words on a machine with no runtime (#1097).
if (-not $NATIVE_RUNTIME) {
  Write-Host "ERROR: This copy of Plantoir is missing its website builder."
  Write-Host "Reinstall Plantoir, then try again."
  exit 1
}

# Friendly guard: 'Open' course code ended with zero. A course of that very
# code is taken as typed: nothing is asked about it (#1019, S3).
if ($COURSE_CODE -match '^[A-Z]{3}[0-9]0$' -and -not (Test-Path -LiteralPath (Join-Path $ScriptDir "courses\$COURSE_CODE") -PathType Container)) {
  $suggested = $COURSE_CODE.Substring(0, $COURSE_CODE.Length-1) + 'O'
  Write-Host ""
  Write-Host ("It looks like you entered '{0}' (ends with zero)." -f $COURSE_CODE)
  Write-Host "Ontario 'Open' level course codes end with the LETTER 'O' (oh)."
  $suggestedCfg = Join-Path -Path $ScriptDir -ChildPath ("courses\{0}\course_config.json" -f $suggested)
  if (Test-Path -LiteralPath $suggestedCfg) {
    Write-Host ("I see setup data for '{0}' on disk." -f $suggested)
  }
  Assert-CanAsk courseCodeZero ("Fix course code to '{0}'? [Y/n]" -f $suggested) "" @('course', $COURSE_CODE, 'suggested', $suggested)
  $ans = Read-Host ("Fix course code to '{0}'? [Y/n]" -f $suggested)
  if (-not $ans) { $ans = 'Y' }
  if ($ans -match '^[Yy]$') {
    $COURSE_CODE = $suggested
    Write-Host ("Using corrected course code: {0}" -f $COURSE_CODE)
  } else {
    Write-Host ("Continuing with: {0}" -f $COURSE_CODE)
  }
  Write-Host ""
}

# ---------- A course kept for reference is never deployed ----------
#
# HERE, early, for the same reason deploy.sh checks here: this script's own
# folder-publish branch copies host-side and never enters the container, so
# deploy.py's refusal never runs on that path. A guard written only in the
# shared Python would leave the folder destination wide open. verify.sh greps
# BOTH launchers for this, from the mac, so its absence here is caught on that
# side rather than only by somebody noticing.
#
# Plain PowerShell, reading the settings file directly: this path needs no
# python on the host and must not start to.
#
# FAILS CLOSED — a settings file that is there and cannot be read refuses. A
# settings file that is ABSENT is not this check's business; the course-folder
# check further down says that in its own words.
#
# The sentence is a constant so a test can compare it with
# contracts/shared-rules.json -> referenceCourses.refusal.sentence.
$REFERENCE_COURSE_REFUSAL = "is kept for reference, so it is never deployed. Deploy the course you are teaching instead."
$referenceCfg = Join-Path -Path $ScriptDir -ChildPath ("courses\{0}\course_config.json" -f $COURSE_CODE)
# -PathType Leaf: Test-Path matches CONTAINERS too, so a folder named
# course_config.json passed this and then threw inside Get-Content, refusing a
# course the mac and the shared Python both allow. One word, and the four
# readers agree on that row.
if (Test-Path -LiteralPath $referenceCfg -PathType Leaf) {
  $referenceText = $null
  try {
    $referenceText = Get-Content -LiteralPath $referenceCfg -Raw -ErrorAction Stop
  } catch {
    Write-Host ""
    # [char]0x2019 is the curly apostrophe: a literal one arrives garbled (#490).
    Write-Host ("Plantoir could not read {0}{1}s settings, so it could not tell whether the course is kept for reference. Nothing was deployed. Open Course Settings and check them." -f $COURSE_CODE, [char]0x2019)
    exit 1
  }
  # .NET regex: `\s` matches a newline, so no flattening is needed here — and
  # `-match` is case-INSENSITIVE by default in PowerShell, which is why the
  # bash twin spells the value out as [Tt][Rr][Uu][Ee] rather than relying on
  # a `-i` the two shells would not share. The table of inputs both launchers
  # and the shared Python must agree on is
  # contracts/shared-rules.json -> referenceCourses.markerAgreement.
  # A marker that is there with a value that is neither true nor false. Same
  # rule and the same sentence as the bash twin.
  # An object KEY written with a \u escape — see the bash twin for why, and
  # why VALUES are left alone.
  if ($referenceText -cmatch '[{,]\s*"[^"]*\\u[0-9a-fA-F]{4}[^"]*"\s*:') {
    Write-Host ""
    Write-Host ("Plantoir cannot tell whether {0} is kept for reference -" -f $COURSE_CODE)
    Write-Host "   its settings say something other than true or false. Nothing was deployed."
    Write-Host ""
    exit 1
  }
  if (($referenceText -cmatch '"[^"]*ept_for_reference"') -and
      -not ($referenceText -cmatch '"[^"]*ept_for_reference"\s*:\s*[Tt][Rr][Uu][Ee]') -and
      -not ($referenceText -cmatch '"[^"]*ept_for_reference"\s*:\s*[Ff][Aa][Ll][Ss][Ee]')) {
    Write-Host ""
    Write-Host ("Plantoir cannot tell whether {0} is kept for reference -" -f $COURSE_CODE)
    Write-Host "   its settings say something other than true or false. Nothing was deployed."
    Write-Host ""
    exit 1
  }
  # -cmatch, case-SENSITIVE. `-match` is case-insensitive in PowerShell, and
  # that applied to the KEY as well as the value — so "KEPT_FOR_REFERENCE"
  # refused here while the mac and the Python allowed it, stranding a Windows
  # teacher with a live course whose Deploy button could never work. JSON keys
  # are case-sensitive; the value's own case is spelled out instead.
  if ($referenceText -cmatch '"[^"]*ept_for_reference"\s*:\s*[Tt][Rr][Uu][Ee]') {
    # The code a TEACHER reads, which for a reference course is deliberately
    # not the folder name. Falls back to the folder when there is none.
    $referenceCode = $COURSE_CODE
    if ($referenceText -match '"course_code"\s*:\s*"([^"]*)"') {
      if ($Matches[1]) { $referenceCode = $Matches[1] }
    }
    Write-Host ""
    Write-Host ("{0} {1}" -f $referenceCode, $REFERENCE_COURSE_REFUSAL)
    Write-Host ""
    exit 1
  }
}

# ---- Where this course deploys, when no destination was typed (#739) ----
# Russell, 2026-11-01 (mac #668): a deploy typed at the command line goes
# where the course's settings say, as the app's Deploy button does - so a
# course made for Cloudflare Pages is not quietly deployed to Netlify. Read
# only when neither --target nor --to-folder was given; either one still
# decides, exactly as before. The mapping is the app's (DeployCommand.Arguments,
# contracts/app-rules.json -> deployArguments), and the cases are
# app-rules.json -> savedDestinations, run against Get-SavedDestinations by
# windows-app/test_launcher_rules.ps1:
#   deploy_target absent, "", null or "netlify" -> Netlify
#   "cloudflare_pages"                         -> --target cloudflare
#   "github_pages"                             -> --target github
#   "local_folder"                             -> --to-folder deploy_folder_path
# and each additional_deploy_targets entry is deployed after it, one leg each,
# by running this script again with that leg's flag - the app's own shape
# (MultiDestinationDeployRunner), so every leg goes through every check below,
# the deploy guard included (a leg's guard never counts its own parent: this
# run is an ancestor). A leg that fails does not stop the others; the run ends
# with the first failing leg's exit code. The legs come from a variable, never
# from stdin, which is the trap deploy.sh fell into (#668 review H1).
#
# Read with ConvertFrom-Json: no extra interpreter. A settings file that is
# there and cannot be read REFUSES rather than falling back to Netlify:
# falling back is exactly the silent wrong-host deploy this exists to stop.
# An ABSENT file is left to the course-folder check further down.
#
# Pure over its arguments: $null when the settings cannot be read, otherwise
# one entry per destination, main first, each with Kind, Path, Words (what a
# teacher reads), Flags (the leg's arguments) and Refusal (the sentence when
# the destination cannot be deployed, else $null).
function Get-SavedDestinations([string]$Text, [string]$Course) {
  $settings = $null
  try { $settings = $Text | ConvertFrom-Json -ErrorAction Stop } catch { return $null }
  if ($null -eq $settings -or $settings -isnot [System.Management.Automation.PSCustomObject]) { return $null }
  function AsText($value) {
    if ($null -eq $value) { return '' }
    if ($value -is [string]) { return $value }
    return ($value | ConvertTo-Json -Compress -Depth 5)
  }
  $found = New-Object System.Collections.Generic.List[object]
  $pairs = New-Object System.Collections.Generic.List[object]
  $main = AsText $settings.deploy_target
  if (-not $main) { $main = 'netlify' }
  $pairs.Add(@($main, (AsText $settings.deploy_folder_path)))
  $extras = $settings.additional_deploy_targets
  if ($extras -is [System.Array]) {
    foreach ($extra in $extras) {
      if ($extra -isnot [System.Management.Automation.PSCustomObject]) { continue }
      if ($extra.type -isnot [string] -or -not $extra.type) { continue }
      $pairs.Add(@($extra.type, (AsText $extra.path)))
    }
  }
  foreach ($pair in $pairs) {
    # One line per leg, as deploy.sh carries a tab-separated line: a tab, a
    # carriage return or a line break in a kind or a path becomes a space
    # there, and here too (#788: the kind kept them until 1.9.3).
    $kind = ([string]$pair[0]).Replace("`t", ' ').Replace("`r", ' ').Replace("`n", ' ')
    $path = ([string]$pair[1]).Replace("`t", ' ').Replace("`r", ' ').Replace("`n", ' ')
    $words = 'Netlify'
    if ($kind -ceq 'cloudflare_pages') { $words = 'Cloudflare Pages' }
    elseif ($kind -ceq 'github_pages') { $words = 'GitHub Pages' }
    elseif ($kind -ceq 'local_folder') { $words = 'a folder on this computer' }
    $flags = @(); $refusal = $null
    if ($kind -ceq 'netlify') { $flags = @('--target', 'netlify') }
    elseif ($kind -ceq 'cloudflare_pages') { $flags = @('--target', 'cloudflare') }
    elseif ($kind -ceq 'github_pages') { $flags = @('--target', 'github') }
    elseif ($kind -ceq 'local_folder') {
      if (-not $path) { $refusal = ("{0} deploys to a folder on this computer, but no folder is chosen in its settings." -f $Course) }
      else { $flags = @('--to-folder', $path) }
    } else {
      $refusal = ("{0}'s settings name a destination Plantoir does not know: {1}." -f $Course, $kind)
    }
    $found.Add([pscustomobject]@{ Kind = $kind; Path = $path; Words = $words; Flags = $flags; Refusal = $refusal })
  }
  return ,$found.ToArray()
}

if (-not $PLANS_MODE -and -not $TARGET_WAS_GIVEN -and -not $TO_FOLDER -and (Test-Path -LiteralPath $referenceCfg -PathType Leaf)) {
  $savedText = $null
  try { $savedText = [IO.File]::ReadAllText($referenceCfg) } catch { $savedText = $null }
  $legs = $null
  if ($null -ne $savedText) { $legs = Get-SavedDestinations $savedText $COURSE_CODE }
  if ($null -eq $legs -or @($legs).Count -eq 0) {
    Write-Host ""
    Write-Host ("Plantoir could not read where {0} deploys from its settings." -f $COURSE_CODE)
    Write-Host "   Nothing was deployed. Choose one with --target netlify, --target cloudflare or --target github."
    Write-Host ""
    exit 1
  }
  $legs = @($legs)
  # Clearing a token deploys nothing, so only the main destination is asked.
  if ($RESET_TOKEN) { $legs = @($legs[0]) }
  if ($legs.Count -gt 1) {
    $firstFailure = 0
    foreach ($leg in $legs) {
      if ($leg.Refusal) {
        Write-Host ""
        Write-Host ("{0} Nothing was deployed there." -f $leg.Refusal)
        if ($firstFailure -eq 0) { $firstFailure = 1 }
        continue
      }
      Write-Host ""
      Write-Host ("Deploying {0} section {1} to {2}, as its settings say." -f $COURSE_CODE, $SECTION_NUM, $leg.Words)
      $legArguments = @()
      foreach ($argument in (@($COURSE_CODE, [string]$SECTION_NUM) + $DEPLOY_FLAGS_AS_GIVEN + $leg.Flags)) {
        # Windows PowerShell 5.1 wraps an argument with a space in quotes and
        # escapes nothing, so a saved folder like C:\Sites\pub one\ reached
        # the leg as C:\Sites\pub one" - the last backslash escaped the
        # quote (measured, #749's review). Doubling the trailing backslashes
        # of such an argument is what the program's own reading undoes. A
        # quote cannot be in a Windows folder name, so none is handled.
        $text = [string]$argument
        if ($text -match '\s' -and $text -match '\\+$') { $text = $text + $Matches[0] }
        $legArguments += $text
      }
      # A leg is this script again, in a powershell.exe of its own, so its
      # every exit (a refusal, a question nobody can answer) ends that leg and
      # not this run. It inherits this console, so a question still reaches
      # whoever is there.
      $legStatus = 1
      try {
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath @legArguments
        $legStatus = $LASTEXITCODE
      } catch { $legStatus = 1 }
      if ($legStatus -ne 0 -and $firstFailure -eq 0) { $firstFailure = $legStatus }
    }
    exit $firstFailure
  }
  $only = $legs[0]
  if ($only.Refusal) {
    Write-Host ""
    Write-Host ("{0} Nothing was deployed." -f $only.Refusal)
    Write-Host ""
    exit 1
  }
  if ($only.Kind -ceq 'cloudflare_pages') { $TARGET = 'cloudflare' }
  elseif ($only.Kind -ceq 'github_pages') { $TARGET = 'github' }
  elseif ($only.Kind -ceq 'local_folder') { $TO_FOLDER = $only.Path }
  else { $TARGET = 'netlify' }
  # Not for --reset-token or --logout, which deploy nothing (#799's fixes
  # review, L1): the line used to say "Deploying to ..." before a sign-out.
  if (-not $RESET_TOKEN) { Write-Host ("Deploying to {0}, as {1}'s settings say." -f $only.Words, $COURSE_CODE) }
}

# --reset-token or --logout with a FOLDER destination is refused (#799,
# Russell's ruling 2026-11-13; contracts/app-rules.json -> launcherFlags.
# deployExtras, "--logout" -> refusedWithAFolder, word for word): a folder has
# nothing to sign out of. Typed --to-folder, or the course's main saved
# destination (the flags look only at the main one, above). Before #799's
# review this ran the folder branch and mirrored the site without asking
# whether it was a preview's; the first fix cleared the PC's Netlify token
# instead, which a folder course never uses. Neither copies nor clears now.
# A purely web course signs out exactly as before.
if ($RESET_TOKEN -and $TO_FOLDER) {
  Write-Host "A folder on this computer has no sign-in to clear, so nothing was deployed and nothing was cleared: to sign out of Netlify or Cloudflare, give --logout with --target netlify or --target cloudflare."
  exit 1
}

# >>> DEPLOY WHILE ITS SECTION DEPLOYS BLOCK >>> - identical in preview.ps1 and
# deploy.ps1. LauncherRulesContractTests checks that the two copies match, and
# windows-app/test_launcher_rules.ps1 runs every contract case against EACH
# copy. Keep the markers. ASCII only: both files are read by Windows
# PowerShell 5.1 without a BOM, so the cross, the dot and the dash are
# written as code points.

# One line on the teacher's activity trail, for a refusal made HERE - a
# launcher typed at a command line has no app to read a marker, and a refusal
# a teacher met there is exactly the one nobody else saw. Same file, same
# stamp, same lock as the app's own writer (ActivityTrail.Append: the named
# mutex Local\PlantoirActivityTrail, an append opened to share), so two
# writers cannot tear a line. Never fails the launcher.
#
# WHICH trail (#682, the Windows half of mac #664): the app hands every
# launcher its own trail folder in PLANTOIR_TRAIL_DIR (contracts/app-rules.json
# -> launcherTrailFolder), so an app started with --state-dir keeps a
# launcher's lines in ITS trail rather than the real one. Taken only when it
# is ABSOLUTE: a drive letter and a separator, or a UNC \\server\share.
# [IO.Path]::IsPathRooted is not enough on Windows PowerShell 5.1: it is true
# for \state\Logs (relative to the current drive) and for C:state (relative
# to the current folder on C:). A trailing separator is dropped, except that
# C:\ stays C:\. Anything else means the default folder. Only the trail
# moves; the mutex is a name, not a path, so it still serialises against the
# app.
function Write-TrailLine {
    param([string]$What)
    try {
        $dir = Join-Path $env:LOCALAPPDATA 'Plantoir\Logs'
        $handed = $env:PLANTOIR_TRAIL_DIR
        if ($handed -and ($handed -match '^[A-Za-z]:[\\/]' -or $handed -match '^[\\/]{2}[^\\/]+[\\/][^\\/]+')) {
            $trimmed = $handed.TrimEnd([char[]]@([char]92, [char]47))
            if ($trimmed -match '^[A-Za-z]:$') { $trimmed += '\' }
            $dir = $trimmed
        }
        if (-not (Test-Path -LiteralPath $dir)) { $null = New-Item -ItemType Directory -Force -Path $dir }
        $line = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss', [Globalization.CultureInfo]::InvariantCulture) + ' ' + [char]0x00B7 + ' ' + $What + [Environment]::NewLine
        $bytes = (New-Object System.Text.UTF8Encoding($false)).GetBytes($line)
        $mutex = New-Object System.Threading.Mutex($false, 'Local\PlantoirActivityTrail')
        $held = $false
        try {
            try { $held = $mutex.WaitOne(5000) } catch [System.Threading.AbandonedMutexException] { $held = $true }
            $share = [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete
            $stream = New-Object IO.FileStream((Join-Path $dir 'activity.txt'), [IO.FileMode]::Append, [IO.FileAccess]::Write, $share)
            try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
        } finally {
            if ($held) { $mutex.ReleaseMutex() }
            $mutex.Dispose()
        }
    } catch {}
}

# ---- Who is deploying this section, from the LIVE process table ----
# Two guards ask this, and both read Win32_Process - never a remembered
# process id, a lease file or an outcome record, so nothing left on disk can
# refuse a deploy for ever:
#   * preview.ps1 on a SERVING run (#386 / mac #381,
#     contracts/shared-rules.json -> previewWhileItsSectionDeploys);
#   * deploy.ps1, and preview.ps1 --build-only (#467 / mac #439,
#     contracts/shared-rules.json -> deployWhileItsSectionDeploys).
# What counts, each only as the PROGRAM (Get-LaunchedScriptIndex):
#   * 'later' - a deploy set for later of C/S whose wrapper is running: the
#     script Task Scheduler's run hands powershell.exe, named
#     SafeName(TaskScheduling.NameFor(C, S, folder)) + '.ps1', carrying THIS
#     folder's id (#309), or the folder-less name a task set before #309
#     still runs (counted for every folder: it names none). The app's own
#     `Plantoir.exe --run-scheduled-deploy "<task name>"` line does NOT count
#     on its own: that run waits up to ten minutes for the course BEFORE it
#     writes and starts its wrapper, and counting it would refuse the
#     window's own deploy while the run waits for the window. LauncherRules-
#     ContractTests pins these names against the app's own.
#   * 'another' - deploy.ps1 C S, whose own arguments BEGIN with the course,
#     read whole ("AP CALC" is two words however the caller quoted it; CALC 2
#     is not AP CALC 2), then exactly this section (1 is not 12) - not
#     --reset-token, --logout or --help, which deploy nothing. Its folder is
#     the script's own directory when the path names one; a relative path
#     names none, and a deploy of this very section whose folder cannot be
#     told still counts (the safe side for the deploy). Since #828 (mac
#     #729) also a deploy's own build leg, preview.ps1 C S --build-only
#     --for-deploy, read by the same course, section and folder rules.
#   * 'building' (#828 / mac #729) - any OTHER preview.ps1 C S --build-only
#     of this folder, not --stop: the assistant's rebuild, or one typed at a
#     command line. Two builds of one section clear and fill the same folder,
#     so the first one fails. A preview being SERVED is not counted: the
#     table cannot tell one still building from one already serving.
# 'later' wins when it is seen at all (a wrapper's own deploy leg is in the
# table beside it), then 'another', then 'building' (a deploy.ps1 beside its
# own rebuild is a deploy). This run and its ancestors never count, so a scheduled run's own
# legs are never refused by its own wrapper, and a folder deploy's own
# rebuild is never refused by the deploy.ps1 that started it. A table that
# cannot be read - the query fails or times out, or its answer does not list
# this run ($PID) - lets the run THROUGH: failing closed would refuse every
# deploy, and every scheduled run's own legs, for as long as it cannot read.
# Known limit: a script typed at an interactive prompt (.\deploy.ps1 ICS4U 2)
# runs INSIDE that prompt's process, whose line names no script, so it is not
# seen; nor is a process started elevated, whose line an ordinary one cannot
# read (documentation/03-launcher-scripts.md).
function Split-CommandLine([string]$Line) {
    $words = New-Object System.Collections.Generic.List[string]
    if (-not $Line) { return ,$words }
    foreach ($m in [regex]::Matches($Line, '"([^"]*)"|(\S+)')) {
        if ($m.Groups[1].Success) { $words.Add($m.Groups[1].Value) } else { $words.Add($m.Groups[2].Value) }
    }
    return ,$words
}

# Which word is the script a process is RUNNING, or -1: the word after -File
# (or -f, -fi, -fil - Windows PowerShell takes any of them), or, for
# powershell.exe and pwsh themselves, the first *.ps1 handed to them as a
# plain word. Nothing after -Command or -EncodedCommand is a program: that
# script is only mentioned, or run by a shell whose own child is the program.
function Get-LaunchedScriptIndex($Words) {
    if ($null -eq $Words -or $Words.Count -lt 2) { return -1 }
    $program = ($Words[0] -split '[\\/]')[-1]
    $isShell = $program -imatch '^(powershell|pwsh)(\.exe)?$'
    for ($i = 1; $i -lt $Words.Count; $i++) {
        $word = [string]$Words[$i]
        if ($word.Length -gt 1 -and ($word.StartsWith('-') -or $word.StartsWith('/'))) {
            $option = $word.Substring(1)
            if ('file'.StartsWith($option, [StringComparison]::OrdinalIgnoreCase)) {
                if ($i + 1 -lt $Words.Count) { return $i + 1 }
                return -1
            }
            if ('command'.StartsWith($option, [StringComparison]::OrdinalIgnoreCase) -or
                'encodedcommand'.StartsWith($option, [StringComparison]::OrdinalIgnoreCase) -or
                $option -ieq 'ec') { return -1 }
            continue
        }
        if ($isShell -and $word -ilike '*.ps1') { return $i }
    }
    return -1
}

# The names a deploy set for later of C/S in THIS folder can carry: the task
# TaskScheduling.NameFor names (with the folder id, #309) and the one
# OldNameFor named (none) - a task set before #309 still runs under it, and
# names no folder, so it counts for every folder. Must stay the app's own
# shape; LauncherRulesContractTests compares them with the app's.
function Get-ScheduledDeployTaskNames([string]$Course, [string]$Section, [string]$FolderId) {
    $old = 'Plantoir deploy ' + $Course.ToUpperInvariant() + ' section ' + $Section
    if ($FolderId) { return @(($old + ' ' + $FolderId), $old) }
    return @($old)
}

# The wrapper each of those tasks runs: TaskScheduling.WrapperScriptPath's
# leaf, through SafeName (letters and digits kept, anything else '-').
function Get-ScheduledDeployScriptNames([string]$Course, [string]$Section, [string]$FolderId) {
    foreach ($name in @(Get-ScheduledDeployTaskNames $Course $Section $FolderId)) {
        (-join ($name.ToCharArray() | ForEach-Object { if ([char]::IsLetterOrDigit($_)) { $_ } else { '-' } })) + '.ps1'
    }
}

# 'later', 'another', 'building', or $null (nothing, or a table that cannot
# be trusted). Pure over its arguments, so test_launcher_rules.ps1 can run
# the cases.
function Get-WhatIsDeployingThisSection {
    param($Snapshot, [string]$Course, [string]$Section, [string]$Here, [string]$FolderId, [uint32]$Self)
    if ($null -eq $Snapshot) { return $null }
    $rows = @($Snapshot)
    if (-not ($rows | Where-Object { [uint32]$_.ProcessId -eq $Self })) { return $null }

    # This run's own ancestors never count.
    $ancestors = New-Object 'System.Collections.Generic.HashSet[uint32]'
    $cursor = $Self
    for ($depth = 0; $depth -lt 64; $depth++) {
        $row = $rows | Where-Object { [uint32]$_.ProcessId -eq $cursor } | Select-Object -First 1
        if (-not $row -or $null -eq $row.ParentProcessId) { break }
        $parent = [uint32]$row.ParentProcessId
        if ($parent -eq 0 -or -not $ancestors.Add($parent)) { break }
        $cursor = $parent
    }

    $courseWords = @(($Course.Trim() -split '\s+') | Where-Object { $_ })
    $scheduledNames = @(Get-ScheduledDeployScriptNames ($courseWords -join ' ') $Section $FolderId)
    $seen = $null
    foreach ($proc in $rows) {
        $processId = [uint32]$proc.ProcessId
        if ($processId -eq $Self -or $ancestors.Contains($processId)) { continue }
        $words = Split-CommandLine ([string]$proc.CommandLine)
        $at = Get-LaunchedScriptIndex $words
        if ($at -lt 0) { continue }
        $script = $words[$at]
        $leaf = ($script -split '[\\/]')[-1]
        if ($scheduledNames -icontains $leaf) { return 'later' }
        $isBuild = $leaf -ieq 'preview.ps1'
        if (-not $isBuild -and $leaf -ine 'deploy.ps1') { continue }

        # Its own arguments, each split into words: the app and the wrapper
        # QUOTE a course with a space ("AP CALC"), and one quoted word must
        # read as the two the course is.
        $own = New-Object System.Collections.Generic.List[string]
        for ($k = $at + 1; $k -lt $words.Count; $k++) {
            foreach ($piece in ([string]$words[$k] -split '\s+')) { if ($piece) { $own.Add($piece) } }
        }
        if ($own.Count -lt $courseWords.Count + 1) { continue }
        $same = $true
        for ($w = 0; $w -lt $courseWords.Count; $w++) { if ($own[$w] -ine $courseWords[$w]) { $same = $false; break } }
        if (-not $same -or $own[$courseWords.Count] -cne $Section) { continue }
        if ($isBuild) {
            # A build only: a serving preview, and --stop, build nothing here.
            if (($own -icontains '--stop') -or -not ($own -icontains '--build-only')) { continue }
        } else {
            $deploysNothing = $false
            foreach ($flag in $own) { if ($flag -in @('--reset-token', '--logout', '--help', '-h')) { $deploysNothing = $true } }
            if ($deploysNothing) { continue }
        }

        if ($script -match '^[A-Za-z]:[\\/]|^[\\/][\\/]') {
            try {
                $folder = Get-PhysicalPath (Split-Path -Parent $script)
                if ($folder -and $Here -and ($folder -ine $Here)) { continue }
            } catch {}
        }
        if ($isBuild -and -not ($own -icontains '--for-deploy')) {
            if ($seen -ne 'another') { $seen = 'building' }
        } else {
            $seen = 'another'
        }
    }
    return $seen
}

# #386's question: is this section being deployed at all? Everything the
# deploy guard counts, and one thing more: a deploy set for later whose run is
# still WAITING for the course - Plantoir.exe --run-scheduled-deploy "<task>"
# for C/S, before it has started its wrapper. A preview counts that run (mac
# #381's rule: its runner lives for the whole run) because the preview would
# be serving from the folder the run is about to build into; a DEPLOY does
# not, because that run may be waiting for the very deploy it would refuse.
# A plain rebuild ('building', #828) is NOT a deploy: refusing a preview while
# the assistant refreshes it would say something false. A deploy's build leg
# ('another', --for-deploy) is.
function Test-SectionIsBeingDeployed {
    param($Snapshot, [string]$Course, [string]$Section, [string]$Here, [string]$FolderId, [uint32]$Self)
    $who = Get-WhatIsDeployingThisSection -Snapshot $Snapshot -Course $Course -Section $Section -Here $Here -FolderId $FolderId -Self $Self
    if ($who -eq 'later' -or $who -eq 'another') { return $true }
    if ($null -eq $Snapshot) { return $false }
    $rows = @($Snapshot)
    if (-not ($rows | Where-Object { [uint32]$_.ProcessId -eq $Self })) { return $false }
    $courseWords = @(($Course.Trim() -split '\s+') | Where-Object { $_ })
    $taskNames = @(Get-ScheduledDeployTaskNames ($courseWords -join ' ') $Section $FolderId)
    foreach ($proc in $rows) {
        if ([uint32]$proc.ProcessId -eq $Self) { continue }
        $words = Split-CommandLine ([string]$proc.CommandLine)
        if ($words.Count -lt 1 -or (($words[0] -split '[\\/]')[-1]) -inotmatch '^Plantoir(\.exe)?$') { continue }
        for ($i = 1; $i -lt $words.Count - 1; $i++) {
            if ($words[$i] -ieq '--run-scheduled-deploy' -and ($taskNames -icontains $words[$i + 1])) { return $true }
        }
    }
    return $false
}

# The live table, or $null when it cannot be read. Thirty seconds at most: a
# wedged WMI service must not turn "let it through" into a run that hangs
# with its leases held at six in the morning.
function Get-ProcessTable {
    try {
        return ,@(Get-CimInstance Win32_Process -OperationTimeoutSec 30 -ErrorAction Stop | Select-Object ProcessId, ParentProcessId, CommandLine)
    } catch {
        return $null
    }
}

# ---- A section still being deployed is not deployed again (#467 / mac #439) ----
# Asked by deploy.ps1 (not with --reset-token or --logout, which deploy
# nothing) and by preview.ps1 on a --build-only run only - a serving preview
# has #386's own guard, which counts every deploy - after the arguments are
# checked and before anything is changed. LEG is 'deploy', 'build', or
# (#828 / mac #729) 'deploy-build': a deploy's own build leg, preview.ps1
# --build-only --for-deploy. The sentences are contracts/shared-rules.json ->
# deployWhileItsSectionDeploys.sentences.launcher, chosen by
# Get-DeployRefusalSentence, and the trail lines that entry's launcherLines;
# both are checked word for word by test_launcher_rules.ps1. Exit 1, as #386's.

# The contract's sentence key for who is in the way and which leg asked
# (launcherCasesShape): a deploy takes the 'Deploy' sentences and a build the
# 'Build' ones; a deploy's build leg takes 'Build' too, except that another
# BUILD in the way says 'buildingDeploy' - the teacher pressed Deploy, so the
# line says it cannot be deployed.
function Get-DeployRefusalSentence([string]$Who, [string]$Leg) {
    if ($Leg -eq 'deploy' -or ($Leg -eq 'deploy-build' -and $Who -eq 'building')) { return $Who + 'Deploy' }
    return $Who + 'Build'
}

function Stop-WhileThisSectionDeploys([string]$Course, [string]$Section, [string]$Leg) {
    $who = Get-WhatIsDeployingThisSection -Snapshot (Get-ProcessTable) -Course $Course -Section $Section -Here $WORKDIR_PHYSICAL -FolderId $WORKDIR_ID -Self ([uint32]$PID)
    if (-not $who) { return }
    $cross = [char]::ConvertFromUtf32(0x274C)
    $dot = [char]0x00B7
    $dash = [char]0x2014
    Write-Host ""
    switch (Get-DeployRefusalSentence $who $Leg) {
        'laterBuild'     { Write-Host ("{0} {1} section {2} is still being deployed by a scheduled deploy that is still running, so it cannot be built until that has finished." -f $cross, $Course, $Section) }
        'laterDeploy'    { Write-Host ("{0} {1} section {2} is still being deployed by a scheduled deploy that is still running, so it cannot be deployed again until that has finished." -f $cross, $Course, $Section) }
        'anotherBuild'   { Write-Host ("{0} {1} section {2} is already being deployed, so it cannot be built until that has finished." -f $cross, $Course, $Section) }
        'buildingDeploy' { Write-Host ("{0} {1} section {2} is already being built, so it cannot be deployed until that has finished." -f $cross, $Course, $Section) }
        'buildingBuild'  { Write-Host ("{0} {1} section {2} is already being built, so it cannot be built again until that has finished." -f $cross, $Course, $Section) }
        default          { Write-Host ("{0} {1} section {2} is already being deployed, so it cannot be deployed again until that has finished." -f $cross, $Course, $Section) }
    }
    Write-Host "   Nothing was changed."
    Write-Host ""
    # The trail's {leg} is 'deploy' or 'build': a deploy's build leg is a build.
    if ($Leg -eq 'deploy-build') { $Leg = 'build' }
    if ($who -eq 'later') {
        Write-TrailLine ("{0}/{1} {2} the {3} stopped before it started {4} this section was still being deployed by a scheduled deploy that was still running" -f $Course, $Section, $dot, $Leg, $dash)
    } elseif ($who -eq 'building') {
        Write-TrailLine ("{0}/{1} {2} the {3} stopped before it started {4} this section was already being built" -f $Course, $Section, $dot, $Leg, $dash)
    } else {
        Write-TrailLine ("{0}/{1} {2} the {3} stopped before it started {4} this section was already being deployed" -f $Course, $Section, $dot, $Leg, $dash)
    }
    exit 1
}
# <<< DEPLOY WHILE ITS SECTION DEPLOYS BLOCK <<<

# ---------- A section still being deployed is not deployed again (#467) ----------
# After the Open-code question and the reference-course refusal (the order
# deploy.sh asks in), before anything is changed. Not for --reset-token or
# --logout, which deploy nothing; --help has already exited.
# In plans mode the section is empty, which names no place, so this asks nothing.
if (-not $RESET_TOKEN) { Stop-WhileThisSectionDeploys $COURSE_CODE ([string]$SECTION_NUM) 'deploy' }

# ---- A course's unit plans being shared are not shared again (#709) ----
# deploy.sh's refuse_while_these_plans_share. The same reader, asked about the
# place "<COURSE> --plans", so a share never stops a section's deploy, nor the
# other way round. The sentence is contracts/shared-rules.json ->
# unitPlanning.share.refusals.stillSharing. A putting back asks it too: it
# starts only once the share it follows has gone.
function Stop-WhileThesePlansShare([string]$Course) {
  $who = Get-WhatIsDeployingThisSection -Snapshot (Get-ProcessTable) -Course $Course -Section '--plans' -Here $WORKDIR_PHYSICAL -FolderId $WORKDIR_ID -Self ([uint32]$PID)
  if (-not $who) { return }
  Write-Host ""
  Write-Host ("{0} These unit plans are already being shared, so they cannot be shared again until that has finished." -f [char]::ConvertFromUtf32(0x274C))
  Write-Host "   Nothing was changed."
  Write-Host ""
  Write-TrailLine ("{0} {1} unit plans not shared: they were already being shared" -f $Course, [char]0x00B7)
  exit 1
}
if ($PLANS_MODE) { Stop-WhileThesePlansShare $COURSE_CODE }

# >>> WORK LEASE BLOCK >>>
# ---- This run holds its section while it works (#956, #962 / mac #829) ----
# deploy.sh's block, in PowerShell: a run that deploys one section writes a
# build and a publish lease for its own process (contracts/file-formats.json
# -> workLease; the rule and its cases are contracts/shared-rules.json ->
# workLeases.launcherLeases) and gives both back in the finally at the end of
# this script, which every exit, error and Ctrl+C below passes through. A run
# that is ended outright gives nothing back; its leases then name a process
# that is gone, and every reader ignores them at once. When a Plantoir window's
# deploy or its assistant server started that run, it removes the two files
# itself; for Undo's upload of one page and a scheduled deploy they stay.
#
# Taken whoever starts it. The Plantoir that started this run reads them as its
# own (WorkLease.HolderIsOwn), and when that Plantoir has ended they are another
# program's, so the window builds and deploys nothing until this run ends too.
#
# Taking them and giving them back each write a line on the trail, left out
# while the Plantoir that started this run is running (it hands its process id
# in PLANTOIR_LEASES_HELD_BY): its own "started deploy" line is that deploy's
# record. When it has ended by the time they are given back, the second line is
# written after all.
$script:WORK_LEASES_TAKEN = @()
$script:WORK_LEASE_FOLDERS_MADE = @()
$script:WORK_LEASE_PLACE = ''
$script:WORK_LEASE_APP = $null

# A start as WorkLease.StartMoment writes it: seconds since 1970, a dot, six digits.
function Get-StartMoment([DateTime]$Started) {
  $ticks = $Started.ToUniversalTime().Ticks - 621355968000000000
  $rest = $ticks % 10000000
  return ('{0}.{1:D6}' -f [long](($ticks - $rest) / 10000000), [long](($rest - $rest % 10) / 10))
}

# The program HELD_BY names, as its id and start, or $null when none is running.
# The start tells it from a later program that was handed the same id.
function Get-PlantoirThatStartedThisRun([string]$HeldBy) {
  $id = 0
  if ($HeldBy -notmatch '^[0-9]+$' -or -not [int]::TryParse($HeldBy, [ref]$id) -or $id -le 0) { return $null }
  $app = Get-Process -Id $id -ErrorAction SilentlyContinue
  if (-not $app) { return $null }
  $started = ''
  try { if ($app.HasExited) { return $null } } catch {}
  try { $started = Get-StartMoment $app.StartTime } catch {}
  return ('{0} {1}' -f $id, $started)
}

# Tells every open Plantoir to look at the leases again (LeaseNotice.cs, #1152).
# The file is only touched: Plantoir makes it, and with none nobody listens.
function Send-LeaseNotice {
  try { [IO.File]::SetLastWriteTimeUtc((Join-Path $env:LOCALAPPDATA 'Plantoir\lease-notice\changed'), [DateTime]::UtcNow) } catch {}
}

# A failure never stops the deploy: the guard above is what refuses an overlap.
function Enter-WorkLeases([string]$Course, [string]$Section, [string]$HeldBy) {
  $courses = Join-Path $ScriptDir 'courses'
  if ($Course -match '[\\/]' -or -not (Test-Path -LiteralPath $courses -PathType Container)) { return }
  try {
    # A start that cannot be read means no lease, rather than one that would be
    # judged on its name alone.
    $me = Get-Process -Id $PID
    $start = Get-StartMoment $me.StartTime
    $moment = [DateTime]::UtcNow.ToString('o', [Globalization.CultureInfo]::InvariantCulture)
    $body = (@($PID, $me.ProcessName, $moment, $start, '', ("sections {0}={1}" -f $Section, $moment)) -join "`n") + "`n"
    $internal = Join-Path $courses '.internal'
    $activity = Join-Path $internal 'activity'
    foreach ($folder in @($internal, $activity)) {
      if ([IO.Directory]::Exists($folder)) { continue }
      $null = [IO.Directory]::CreateDirectory($folder)
      $script:WORK_LEASE_FOLDERS_MADE = @($folder) + $script:WORK_LEASE_FOLDERS_MADE
    }
    foreach ($kind in @('build', 'publish')) {
      $lease = Join-Path $activity ("{0}.{1}.{2}.lease" -f $Course, $kind, $PID)
      $beside = $lease + '.writing'
      try {
        [IO.File]::WriteAllText($beside, $body, (New-Object System.Text.UTF8Encoding($false)))
        # One an ended run with this same id left behind.
        if ([IO.File]::Exists($lease)) { [IO.File]::Delete($lease) }
        [IO.File]::Move($beside, $lease)
        $script:WORK_LEASES_TAKEN += $lease
      } catch { try { [IO.File]::Delete($beside) } catch {} }
    }
  } catch {}
  if ($script:WORK_LEASES_TAKEN.Count -eq 0) { return }
  Send-LeaseNotice
  $script:WORK_LEASE_PLACE = '{0}/{1}' -f $Course, $Section
  $script:WORK_LEASE_APP = Get-PlantoirThatStartedThisRun $HeldBy
  if (-not $script:WORK_LEASE_APP) {
    # activityTrail.mustRecord -> "task started" -> launcherLineWhenADeployRunningOutsidePlantoirHoldsItsSection
    Write-TrailLine ("{0} {1} a deploy running outside Plantoir is holding this section while it works" -f $script:WORK_LEASE_PLACE, [char]0x00B7)
  }
}

function Exit-WorkLeases {
  foreach ($lease in $script:WORK_LEASES_TAKEN) { try { [IO.File]::Delete($lease) } catch {} }
  if ($script:WORK_LEASES_TAKEN.Count -gt 0) { Send-LeaseNotice }
  $script:WORK_LEASES_TAKEN = @()
  # Only the folders this run made, innermost first, and only when empty.
  foreach ($folder in $script:WORK_LEASE_FOLDERS_MADE) { try { [IO.Directory]::Delete($folder) } catch {} }
  $script:WORK_LEASE_FOLDERS_MADE = @()
  if (-not $script:WORK_LEASE_PLACE) { return }
  $app = $script:WORK_LEASE_APP
  if (-not $app -or (Get-PlantoirThatStartedThisRun ($app -split ' ')[0]) -cne $app) {
    # activityTrail.mustRecord -> "task finished" -> launcherLineWhenItLetsItsSectionGo
    Write-TrailLine ("{0} {1} the deploy running outside Plantoir has ended, and this section is free again" -f $script:WORK_LEASE_PLACE, [char]0x00B7)
  }
  $script:WORK_LEASE_PLACE = ''
}
# <<< WORK LEASE BLOCK <<<

# Where a --to-folder value publishes, resolved ONCE against the working
# folder (#304), or $null when it cannot be told. A plain relative name
# ("out site", "Sites\x") is taken from the working folder, as deploy.sh
# takes it. A DRIVE-relative ("C:foo") or ROOT-relative ("\out") path is
# refused: [IO.Path]::IsPathRooted calls both rooted, and GetFullPath then
# resolves them against the PROCESS directory, which is the hole the review
# of bundle 4 found (L1). Fully qualified means a drive and a separator, or
# a UNC path - the test the app's DeployFolderProblem makes.
function Resolve-PublishFolder([string]$Asked, [string]$WorkingFolder) {
  $p = $Asked.Trim()
  if ($p.Length -eq 0) { return $null }
  if ($p -match '^[A-Za-z]:[\\/]' -or $p -match '^[\\/][\\/]') { return [IO.Path]::GetFullPath($p) }
  if ($p -match '^[A-Za-z]:' -or $p -match '^[\\/]') { return $null }
  return [IO.Path]::GetFullPath((Join-Path -Path $WorkingFolder -ChildPath $p))
}

# ---- Does this deploy have to build first? (#799, mac #768) ----
# Russell's ruling, 2026-11-12: any deploy, typed here or pressed in the app,
# reuses the last build when nothing has changed and builds again otherwise
# (contracts/app-rules.json -> buildFreshness.reuseTheLastBuild). The shared
# Python answers, in its order: a preview's site first (a preview never stamps
# its site, so "only ever previewed" must say preview, never the update line),
# then the toolchain (#749: 1.9.1 served 1.9.0's stylesheet because no page had
# changed), then the clock and the pages - the course folder itself and every
# entry under it whose NAME does not start with a dot, modified or created
# after the build that made the site STARTED (a deleted page shows only in its
# folder's time, #741).
#
# It prints one word, and only a plain 'reuse' with exit 0 reuses: a POSITIVE
# token, because an empty answer is also what a Python that died after
# replacing stdout prints. One of preview, toolchain, pages or clock is that
# reason; ANYTHING else - Python missing, an import that fails, a traceback, a
# stamp that cannot be read, two words - builds, with the toolchain's words,
# the safe direction: a wrong answer that way costs one build, and the other
# way publishes a stale site and says it succeeded. A site with files but no
# front page (neverBuilt; the preflight has refused an empty one) is a
# preview's if any page carries the client, else deployed as it stands when
# this toolchain stamped it, as deploy.py maps it. Nothing is redirected,
# because under this script's $ErrorActionPreference = 'Stop' a native
# program's stderr read through a redirection on Windows PowerShell 5.1
# becomes a terminating error; the Python silences its own stderr, flushes
# before os._exit (which does not), and the call is inside try/catch for the
# program that cannot start. The code has no double quotes: Windows PowerShell
# 5.1 does not escape them when it hands an argument to a native program. The
# scheduled wrapper asks with the same code, pinned byte for byte
# (TaskScheduling, BuildBeforeDeployingQuestion.PythonLines).
function Get-WhyBuildBeforeDeploying([string]$Python, [string]$ScriptsDir, [string]$CourseDir, [string]$SectionDir) {
  $check = @'
import os, sys
sys.stderr = open(os.devnull, 'w')
answer = 'failed'
try:
    sys.path.insert(0, sys.argv[1])
    import toolchain_paths as t
    from pathlib import Path
    reason = t.why_build_before_deploying(sys.argv[2], sys.argv[3])
    if reason == t.REASON_NEVER_BUILT:
        if t.site_carries_preview_client(Path(sys.argv[3]) / 'public'):
            reason = t.REASON_PREVIEW
        elif t.site_was_built_by_this_toolchain(sys.argv[3]):
            reason = None
        else:
            reason = t.REASON_TOOLCHAIN
    answer = reason if reason else 'reuse'
except BaseException:
    answer = 'failed'
sys.stdout.write(answer)
sys.stdout.flush()
os._exit(0)
'@
  $saved = $ErrorActionPreference
  try {
    $ErrorActionPreference = 'Continue'
    $global:LASTEXITCODE = 1
    $answer = (@(& $Python -c $check $ScriptsDir $CourseDir $SectionDir) -join "`n").Trim()
    if ($LASTEXITCODE -ne 0) { return 'toolchain' }
    if ($answer -ceq 'reuse') { return $null }
    if (@('preview', 'toolchain', 'pages', 'clock') -ccontains $answer) { return $answer }
    return 'toolchain'
  } catch {
    return 'toolchain'
  } finally {
    $ErrorActionPreference = $saved
  }
}

# ---- Build first when the question says so: ONE place, every destination ----
# Called at the top of the folder branch and at the top of the native run,
# right after Enter-NativeRuntime and BEFORE any token is put in the
# environment, so a build never inherits a deploy token (the #799 plan
# review's M3). Two call sites rather than one before the branch: asking there
# would build for a minute and THEN meet a Netlify or Cloudflare token
# refusal, which this script never did before. Nothing between the two places
# writes inside the course folder (the token functions write
# courses\.internal\), so asking later sees the same thing. deploy.py then
# asks again for itself (PLANTOIR_PAGES_ALREADY_ASKED is never set here),
# finds this build current, and builds only for a new address.
#
# Every line it prints is printed from here only, ASCII (three dots for
# deploy.sh's ellipsis, no picture in front), and LauncherRulesContractTests
# pins each against deploy.sh. A build that went through writes one trail line
# (activityTrail.mustRecord -> "site built again before deploying") with the
# reason it built for; a build that failed, needed an answer, or left a
# preview's site or no front page behind writes nothing. Both call sites are
# unconditional: --reset-token and --logout deploy nothing and reach neither
# (the folder branch is not entered for them, and the token code exits before
# the native run).
function Invoke-BuildFirstWhenAsked([string]$Python, [bool]$ForAFolder = $false) {
  $reason = Get-WhyBuildBeforeDeploying $Python $env:PLANTOIR_SCRIPTS_DIR $COURSE_DIR_HOST $SECTION_DIR_HOST
  # A folder deploy also needs the folder's form of the site (#849). A site with
  # none was built by an earlier Plantoir, which is what those words say.
  if (-not $reason -and $ForAFolder -and -not (Test-FolderSiteIsThisBuilds $SECTION_DIR_HOST)) { $reason = 'toolchain' }
  if (-not $reason) { return }
  if ($reason -eq 'preview') {
    # Plain words (#296, rule 1): this used to say "bakes in a live-reload
    # script". deploy.sh took this wording (#407) and changed "for
    # publishing" to "before it is deployed", because publishing marks a
    # page for the website and this step is the deploy; taken back here
    # word for word (#438).
    Write-Host "This site was built by a preview, which adds live updating"
    Write-Host "  that students' browsers would ask about. Rebuilding it before it is deployed..."
  } elseif ($reason -eq 'pages') {
    Write-Host "Something in this course has changed since its site was last built,"
    Write-Host "   so the site is being built again before it is deployed..."
  } elseif ($reason -eq 'clock') {
    Write-Host "This site's last build is dated later than now, so this computer's clock"
    Write-Host "   has changed since and the site is being built again before it is deployed..."
  } else {
    # deploy.sh's two lines (#746), also for a question that failed.
    Write-Host "Plantoir has been updated since this site was built, so it is"
    Write-Host "   building it again before it is deployed..."
  }
  # Forward the flag. Without it this rebuild is a SECOND way a scheduled
  # publish can meet a question nobody is there to answer: preview.ps1 asks
  # about a course code ending in a zero, and about a section the
  # configuration does not list. Under the wrapper's -NonInteractive
  # PowerShell an unanswered Read-Host THROWS, and preview.ps1's
  # $ErrorActionPreference = 'Stop' turns that into a bare exit 1 with
  # nothing said - measured, not assumed; see the long note at the top of
  # preview.ps1. Mirrors deploy.sh, which has forwarded it since 2026-09-09
  # (GitHub issue #124). Any later flag is one more line here.
  $previewExtra = @()
  if ($NON_INTERACTIVE) { $previewExtra += '--non-interactive' }
  if ($REPORT_PREFLIGHT_CHANGES) { $previewExtra += @('--report-preflight-changes', $REPORT_PREFLIGHT_CHANGES) }
  # preview.ps1 itself, never preview.bat: on Ctrl+C (the app's Cancel) cmd.exe
  # asks "Terminate batch job (Y/N)?" and waits for an answer nobody gives, so
  # this script never reached its finally and its leases stayed (#962, measured).
  & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $ScriptDir 'preview.ps1') $COURSE_CODE $SECTION_NUM "--build-only" @previewExtra
  if ($LASTEXITCODE -eq 3) {
    # Passed straight through, because 3 means one thing: a question went
    # unanswered. A caller that saw 1 here would tell the teacher their
    # deploy failed, when what it needs to say is which question nobody
    # was there to answer.
    Write-Host "Could not rebuild this site before deploying it: it needed an answer."
    exit 3
  }
  if ($LASTEXITCODE -ne 0) {
    Write-Host "Could not rebuild this site before deploying it."
    exit 1
  }
  # Wait for the rebuild to become VISIBLE here before going on: the
  # filesystem settling after a large write, and OneDrive can add to it.
  # Waits on the condition (a front page and no page carrying the preview's
  # client), not a guessed interval, and is bounded. The WHOLE TREE, not the
  # front page: serve mode bakes the client into every page and the mirror is
  # replaced file by file, so a clean front page with stale pages behind it is
  # a real state - and deploying that mixture is worse than deploying the
  # preview wholesale, because the front page looks fine. See the same comment
  # in deploy.sh, which asks this for every destination too.
  $publishedIndex = Join-Path $PUBLIC_DIR_HOST "index.html"
  for ($w = 0; $w -lt 150; $w++) {
    if ((Test-Path -LiteralPath $publishedIndex) -and
        -not (Test-CarriesLiveReload $PUBLIC_DIR_HOST)) { break }
    Start-Sleep -Milliseconds 200
  }
  if (Test-CarriesLiveReload $PUBLIC_DIR_HOST) {
    Write-Host "The rebuilt site still carries the preview's live updating."
    # "Nothing was deployed", as deploy.sh says it (#407, #438).
    Write-Host "  Nothing was deployed, rather than deploying pages students'"
    Write-Host "  browsers would ask about."
    exit 1
  }
  # deploy.sh has had this since the empty-publish bug; this side did not,
  # so after a timeout with no front page the HTML scan found nothing, the
  # loop fell through, and robocopy mirrored an empty directory while
  # reporting success. Found by review on 2026-09-05.
  # Nor is a folder deploy's own form of the site there, when it needs one (#849).
  if (-not (Test-Path -LiteralPath $publishedIndex) -or ($ForAFolder -and -not (Test-FolderSiteIsThisBuilds $SECTION_DIR_HOST))) {
    Write-Host "The rebuilt site has not appeared. Nothing was deployed."
    exit 1
  }
  # The words are the contract's (whyWords), in ASCII: the dot and the dash
  # as code points, as the guard block writes its own.
  $why = switch ($reason) {
    'preview' { 'the last build was made by a preview' }
    'pages'   { 'something in the course had changed since it was last built' }
    'clock'   { "its last build was dated later than now, so the computer's clock had changed" }
    default   { 'Plantoir had been updated since it was last built' }
  }
  Write-TrailLine ("{0}/{1} {2} built the website again before deploying it {3} {4}" -f $COURSE_CODE, $SECTION_NUM, [char]0x00B7, [char]0x2014, $why)
}

# BEGIN Test-FolderSiteIsThisBuilds
# The site as a folder deploy copies it (#849): every build for deploying makes
# it beside public\ (scripts\folder_site.py, contracts\shared-rules.json ->
# folderPageAddresses). Good only when it was made from the build public\ holds:
# its id is written last. deploy.sh's folder_site_is_this_builds.
function Test-FolderSiteIsThisBuilds([string]$sectionFolder) {
  $built = [IO.Path]::Combine($sectionFolder, '.build-id')
  $made = [IO.Path]::Combine($sectionFolder, '.folder-site-build-id')
  if (-not [IO.Directory]::Exists([IO.Path]::Combine($sectionFolder, 'folder-site'))) { return $false }
  if (-not [IO.File]::Exists($built) -or -not [IO.File]::Exists($made)) { return $false }
  $builtId = [IO.File]::ReadAllText($built).Trim()
  return ($builtId -ne '' -and $builtId -ceq [IO.File]::ReadAllText($made).Trim())
}
# END Test-FolderSiteIsThisBuilds

function Test-CarriesLiveReload([string]$root) {
  # Does any page under $root still carry the preview's live-reload client?
  #
  # WHY THIS IS A FUNCTION AND NOT THE OBVIOUS ONE-LINER. Windows PowerShell
  # 5.1's `Select-String -Quiet`, fed a PIPELINE of file objects, emits one
  # result PER FILE rather than one answer overall. A clean site of 314 pages
  # therefore comes back as a 314-element array of $null - and in PowerShell
  # a non-empty array is TRUE whatever is in it. So
  #
  #     if ($files | Select-String -Pattern ... -List -Quiet) { ... }
  #
  # was true whenever the site had TWO OR MORE pages, which is every real
  # site. (Exactly one page is the one case it got right, by accident: a
  # single-element array unwraps to the scalar it holds, which is falsy.)
  # The consequences were both invisible and total: every publish to a folder
  # announced "This site was built by a preview", rebuilt whether or not it
  # needed to, waited the full 30 s for a condition that could never become
  # false, and then refused with "The rebuilt site still carries the
  # preview's live-reload script. Nothing was published." Publishing to a
  # folder could not succeed on Windows, ever. Measured 2026-09-05 by
  # publishing a site whose 314 pages contained no live-reload client at all
  # and watching it be refused three times running.
  #
  # `deploy.sh` is not affected: `grep -rq` returns one exit status for the
  # whole tree, which is the answer this needs. The bug is entirely in the
  # PowerShell port of that check.
  #
  # The fix then was to test for one MatchInfo instead of a Boolean array.
  # Since #272 the function returns ONE scalar from a loop that writes
  # nothing to the pipeline, which keeps the same property: one answer for
  # the whole tree, whatever the page count.
  #
  # WHAT IS LOOKED FOR (#272, from mac #291 and #136): the client's script TAG,
  # then any run of POSIX-space bytes (space, tab, LF, VT, FF, CR - never .NET's
  # Unicode \s), then its first statement - contracts/app-rules.json ->
  # buildFreshness.previewBuild.signature. The bare address matched any page
  # that MENTIONS it (a networking lesson), so a folder publish of such a
  # course refused every time. Quartz writes the tag and the client on
  # DIFFERENT lines, so Select-String (line by line, and case-INsensitive by
  # default) cannot see it: each page is read WHOLE, as bytes, and matched
  # case-sensitively. Bytes are widened one to one (ISO-8859-1), so a byte
  # that is not UTF-8 anywhere before the client changes nothing (case 15).
  # Every *.html page, hidden (dot) folders included (-Force), front page
  # first; a page that cannot be opened is PASSED OVER, as every other reader
  # does - under this script's $ErrorActionPreference = 'Stop' an unguarded
  # read would throw and fail the publish instead.
  if (-not (Test-Path -LiteralPath $root)) { return $false }
  $signature = [regex]::new(
    [regex]::Escape('<script type="application/javascript">') + '[ \t\n\x0B\f\r]*' +
    [regex]::Escape("const socket = new WebSocket('ws://localhost:"),
    [Text.RegularExpressions.RegexOptions]::CultureInvariant)
  $latin1 = [Text.Encoding]::GetEncoding(28591)
  $pages = @()
  $front = Join-Path $root 'index.html'
  if (Test-Path -LiteralPath $front -PathType Leaf) { $pages += $front }
  $pages += @(Get-ChildItem -LiteralPath $root -Recurse -File -Force -ErrorAction SilentlyContinue |
              Where-Object { $_.Name -clike '*.html' -and $_.FullName -ne $front } |
              ForEach-Object { $_.FullName })
  foreach ($page in $pages) {
    $text = $null
    try { $text = $latin1.GetString([IO.File]::ReadAllBytes($page)) } catch { continue }
    if ($signature.IsMatch($text)) { return $true }
  }
  return $false
}

# ======================
# Preflight checks
# ======================
$COURSE_DIR_HOST  = Normalize-HostPath (Join-Path -Path (Get-Location) -ChildPath ("courses\{0}" -f $COURSE_CODE))
$MERGED_DIR_HOST  = Normalize-HostPath (Join-Path -Path $COURSE_DIR_HOST -ChildPath ".merged_output")
# The published-pages record (#392 / mac #379; contracts/file-formats.json ->
# publishedPagesRecord). The folder branch never enters deploy.py, so it
# records itself, as deploy.sh's record_published_pages does: after the copy
# succeeded, copy .visible-pages.json into
# courses/<CODE>/.publish_state/section<N>.published-pages/<yyyyMMddTHHmmssZ>-folder.json,
# only when its buildId is .build-id's (a list from an earlier build is never
# taken for this site's). Any failure records nothing and publishes anyway,
# because the pages are already out. On Windows both files sit in
# PLANTOIR_BUILD_ROOT\<CODE>\section<N>\, beside public\ — no .merged_output
# level (the trap firstDeployMarkers warns about).
# BEGIN Record-PublishedPages
function Record-PublishedPages([string]$built, [string]$course, [string]$section, [string]$destination) {
  try {
    $listing = Join-Path $built ".visible-pages.json"
    $idFile = Join-Path $built ".build-id"
    if (-not (Test-Path -LiteralPath $listing) -or -not (Test-Path -LiteralPath $idFile)) { return }
    $current = ([System.IO.File]::ReadAllText($idFile)).Trim()
    $text = [System.IO.File]::ReadAllText($listing)
    if ($text -notmatch '"buildId"\s*:\s*"([^"]*)"') { return }
    if ([string]::IsNullOrEmpty($current) -or $Matches[1] -ne $current) { return }
    $folder = Join-Path "courses" (Join-Path $course (Join-Path ".publish_state" ("section{0}.published-pages" -f $section)))
    New-Item -ItemType Directory -Force -Path $folder -ErrorAction Stop | Out-Null
    $name = "{0}-{1}.json" -f ([DateTime]::UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", [System.Globalization.CultureInfo]::InvariantCulture)), $destination
    $temporary = Join-Path $folder (".{0}.{1}.tmp" -f $name, $PID)
    Copy-Item -LiteralPath $listing -Destination $temporary -ErrorAction Stop
    Move-Item -LiteralPath $temporary -Destination (Join-Path $folder $name) -Force -ErrorAction Stop
  } catch {
    # Recording is never worth failing a publish that already happened.
  }
}
# END Record-PublishedPages

# ---- What a folder deploy replaced (#1071 D1a, the mac's D1) ----
# The folder leg's PLANTOIR_DEPLOY_REPLACED: line, the machine line deploy.py
# prints for Netlify and Cloudflare Pages: a folder has no versions, so before
# and after are null; `kept` is where the replaced and removed files were kept
# (null without --keep-replaced-in, or when keeping them failed: the deploy
# still goes ahead, and a later Undo is refused rather than guessed); `added`
# lists every file and then every folder the copy added, deepest folder first,
# relative to the section folder with "/" between names, as on the mac.
#
# robocopy keeps nothing it replaces, so the two folders are compared in
# PowerShell BEFORE the copy, by robocopy's own rule for /MIR: a file is
# copied when it is new or its size or time differs, and whatever is in the
# destination but not in the site is removed. The comparison, not robocopy's
# /L listing, because that listing's words are in Windows' own language.
# Names compare without regard to case, as Windows' do. The line is one ASCII
# line (every other letter written \uXXXX), whatever the console's code page.
# BEGIN Copy-SiteToFolder
function ConvertTo-DeployJsonString([string]$text) {
  $out = New-Object System.Text.StringBuilder
  $null = $out.Append('"')
  foreach ($ch in $text.ToCharArray()) {
    $code = [int]$ch
    if ($ch -eq '"') { $null = $out.Append('\"') }
    elseif ($ch -eq '\') { $null = $out.Append('\\') }
    elseif ($code -lt 0x20 -or $code -gt 0x7E) { $null = $out.Append(('\u{0:x4}' -f $code)) }
    else { $null = $out.Append($ch) }
  }
  $null = $out.Append('"')
  return $out.ToString()
}

# Every file and folder under $root, by its path relative to $root ("/"
# between names), each with whether it is a folder, its size and its time.
function Get-FolderEntries([string]$root) {
  $entries = New-Object 'System.Collections.Generic.Dictionary[string,object]' ([StringComparer]::OrdinalIgnoreCase)
  if (-not [IO.Directory]::Exists($root)) { return ,$entries }
  $full = [IO.Path]::GetFullPath($root).TrimEnd('\', '/')
  foreach ($info in (New-Object IO.DirectoryInfo $full).GetFileSystemInfos('*', [IO.SearchOption]::AllDirectories)) {
    $relative = $info.FullName.Substring($full.Length).TrimStart('\', '/').Replace('\', '/')
    $isFolder = ($info -is [IO.DirectoryInfo])
    $length = 0
    if (-not $isFolder) { $length = $info.Length }
    $entries[$relative] = [pscustomobject]@{ Path = $relative; IsFolder = $isFolder; Length = $length; Time = $info.LastWriteTimeUtc }
  }
  return ,$entries
}

# Copies $source over $target as robocopy /MIR, keeping first in $keepIn
# (when given) every file the copy replaces or removes, and making there
# every folder it removes. Returns the copy's exit code and the line.
function Copy-SiteToFolder([string]$source, [string]$target, [string]$keepIn) {
  # A folder that cannot be read (a subfolder the account may not list, a path
  # too long for Windows PowerShell 5.1, a folder taken away during the walk)
  # keeps nothing and lists nothing: robocopy still copies, as before D1a.
  $compared = $true
  try {
    $inTarget = Get-FolderEntries $target
    $inSource = Get-FolderEntries $source
  } catch {
    $compared = $false
    $inTarget = New-Object 'System.Collections.Generic.Dictionary[string,object]' ([StringComparer]::OrdinalIgnoreCase)
    $inSource = New-Object 'System.Collections.Generic.Dictionary[string,object]' ([StringComparer]::OrdinalIgnoreCase)
  }
  $addedFiles = New-Object 'System.Collections.Generic.List[string]'
  $addedFolders = New-Object 'System.Collections.Generic.List[string]'
  foreach ($entry in $inSource.Values) {
    if ($inTarget.ContainsKey($entry.Path)) { continue }
    if ($entry.IsFolder) { $addedFolders.Add($entry.Path) } else { $addedFiles.Add($entry.Path) }
  }
  $addedFiles.Sort([StringComparer]::Ordinal)
  # Deepest first, so taking them away in this order empties each folder before it goes.
  $foldersByDepth = @($addedFolders | Sort-Object -Property @{ Expression = { $_.Split('/').Count }; Descending = $true }, @{ Expression = { $_ }; Descending = $false })

  $kept = $null
  if ($keepIn -and $compared) {
    try {
      $null = [IO.Directory]::CreateDirectory($keepIn)
      foreach ($entry in $inTarget.Values) {
        $coming = $null
        if ($inSource.ContainsKey($entry.Path)) { $coming = $inSource[$entry.Path] }
        $keptPath = [IO.Path]::Combine($keepIn, $entry.Path.Replace('/', '\'))
        if ($entry.IsFolder) {
          if ($null -eq $coming) { $null = [IO.Directory]::CreateDirectory($keptPath) }
          continue
        }
        $replaced = ($null -ne $coming -and -not $coming.IsFolder -and ($coming.Length -ne $entry.Length -or $coming.Time -ne $entry.Time))
        if ($null -eq $coming -or $replaced) {
          $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($keptPath))
          [IO.File]::Copy([IO.Path]::Combine($target, $entry.Path.Replace('/', '\')), $keptPath, $true)
        }
      }
      $kept = $keepIn
    } catch {
      $kept = $null
    }
  }

  robocopy $source $target /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
  $copyExit = $LASTEXITCODE

  $added = New-Object 'System.Collections.Generic.List[string]'
  foreach ($path in $addedFiles) { $added.Add((ConvertTo-DeployJsonString $path)) }
  foreach ($path in $foldersByDepth) { $added.Add((ConvertTo-DeployJsonString $path)) }
  $keptJson = 'null'
  if ($null -ne $kept) { $keptJson = ConvertTo-DeployJsonString $kept }
  $line = 'PLANTOIR_DEPLOY_REPLACED: {"destination":"local_folder","before":null,"after":null,"kept":' + $keptJson + ',"added":[' + ($added -join ',') + ']}'
  return [pscustomobject]@{ Exit = $copyExit; Line = $line }
}
# END Copy-SiteToFolder

$SECTION_DIR_HOST = Normalize-HostPath (Join-Path -Path $MERGED_DIR_HOST -ChildPath ("section{0}" -f $SECTION_NUM))
$PUBLIC_DIR_HOST  = Normalize-HostPath (Join-Path -Path $SECTION_DIR_HOST -ChildPath "public")
if ($NATIVE_RUNTIME) {
  # Native builds land in the app's data folder, not the working folder
  # (teachers keep working folders in OneDrive) - same derivation as
  # Enter-NativeRuntime and toolchain_paths.merged_output_root. The first
  # smoke-test deploy failed exactly here, on the container-era path.
  $MERGED_DIR_HOST  = Normalize-HostPath (Join-Path $env:LOCALAPPDATA ("Plantoir\builds\{0}\{1}" -f $WORKDIR_ID, $COURSE_CODE))
  $SECTION_DIR_HOST = Normalize-HostPath (Join-Path $MERGED_DIR_HOST ("section{0}" -f $SECTION_NUM))
  $PUBLIC_DIR_HOST  = Normalize-HostPath (Join-Path $SECTION_DIR_HOST "public")
}

$HOST_TZ_OFFSET = (Get-Date).ToString('zzz').Replace(':','')
Write-Host ("Host timezone offset: {0}" -f $HOST_TZ_OFFSET)

if (-not (Test-Path -LiteralPath $COURSE_DIR_HOST)) {
  Write-Host "Course folder not found on host:"
  Write-Host " $COURSE_DIR_HOST"
  Write-Host ""
  Write-Host "Make sure you've run the course setup and/or preview steps."
  Write-Host ("Try: .\preview.bat {0} {1}" -f $COURSE_CODE, $SECTION_NUM)
  $coursesRoot = Join-Path -Path (Get-Location) -ChildPath 'courses'
  if (Test-Path $coursesRoot) {
    Write-Host ""
    Write-Host "Available course folders:"
    Get-ChildItem -LiteralPath $coursesRoot -Directory | ForEach-Object { " - $($_.Name)" } | Out-Host
  }
  exit 1
}

# From here to the end of the script this run holds its section (the WORK LEASE
# BLOCK above); the finally on the last lines gives it back on every way out.
# After the refusal above, so a mistyped course takes nothing, and not for
# --reset-token or --logout, which deploy nothing. Nor for a course's unit
# plans: a share holds no section (workLeases.launcherLeases).
try {
if (-not $RESET_TOKEN -and -not $PLANS_MODE) { Enter-WorkLeases $COURSE_CODE ([string]$SECTION_NUM) $env:PLANTOIR_LEASES_HELD_BY }

# BEGIN Built site looked for
# The one page (#1071 D4c) and a version put back (#669) need no built site, so
# none is looked for (deploy.sh's same skip).
if (-not $PLANS_MODE -and -not $ONE_PAGE -and -not $PUT_BACK_VERSION -and -not (Test-Path -LiteralPath $SECTION_DIR_HOST)) {
  Write-Host "Section directory not found on host:"
  Write-Host " $SECTION_DIR_HOST"
  Write-Host ""
  Write-Host "You likely need to build the merged output first:"
  Write-Host (" .\preview.bat {0} {1}" -f $COURSE_CODE, $SECTION_NUM)
  if (Test-Path -LiteralPath $MERGED_DIR_HOST) {
    $existing = Get-ChildItem -LiteralPath $MERGED_DIR_HOST -Directory -Filter 'section*' -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Name
    if ($existing) {
      Write-Host ""
      Write-Host ("Existing merged sections for {0}:" -f $COURSE_CODE)
      $existing | ForEach-Object { " - $_" } | Out-Host
    }
  }
  exit 1
}

$builtFound = $false
if ($PLANS_MODE -or $ONE_PAGE -or $PUT_BACK_VERSION) { $builtFound = $true }
for ($i = 0; $i -lt 10 -and -not $builtFound; $i++) {
  if ((Test-Path -LiteralPath $PUBLIC_DIR_HOST) -and (Get-ChildItem -LiteralPath $PUBLIC_DIR_HOST -Force | Select-Object -First 1)) {
    $builtFound = $true
    break
  }
  Start-Sleep -Milliseconds 200
}

if (-not $builtFound) {
  Write-Host "Built site not found at:"
  Write-Host " $PUBLIC_DIR_HOST"
  Write-Host ""
  Write-Host " If you have just built, check this section still has its front page."
  Write-Host " A section without one produces no website, so there is nothing to deploy."
  Write-Host ""
  Write-Host "Build first:"
  Write-Host (" .\preview.bat {0} {1} --build-only" -f $COURSE_CODE, $SECTION_NUM)
  exit 1
}
# END Built site looked for

# ======================
# Publish to a local folder
# ======================
# The built site already sits on the host (the working folder is
# bind-mounted), so publishing to a folder is a host-side incremental
# mirror via robocopy — only changed files move, removals propagate.
# Each section lands in its own subfolder so sections never overwrite
# one another. Netlify is not involved.
#
# Never with --reset-token or --logout: a folder destination with either is
# refused above (#799). The condition stays as a belt, so a refusal moved
# later can never let this branch mirror a site its question was not asked
# about (#799's review, H1, measured: a preview's pages and "Deployed.").
if ($TO_FOLDER -and -not $RESET_TOKEN) {
  # Resolved ONCE, against THIS working folder, before anything uses it
  # (#304 / mac #227). The app refuses a partial path outright; a command
  # line can still hand one over, and one-argument GetFullPath (like robocopy,
  # a native program) resolves against the PROCESS directory, which
  # Set-Location does not change - so a relative path could be created in one
  # folder and copied into another. The two-argument GetFullPath does not
  # exist on .NET Framework (PowerShell 5.1), hence the Join-Path first.
  $folderAsked = Resolve-PublishFolder $TO_FOLDER $ScriptDir
  if (-not $folderAsked) {
    Write-Host "That deploy folder is blank or only partly written: a drive with no folder after it, or a folder with no drive."
    Write-Host "   Give the folder's full location, then try again. Nothing was deployed."
    exit 1
  }
  $targetDir = [IO.Path]::Combine($folderAsked.TrimEnd('\','/'), ("section{0}" -f $SECTION_NUM))
  # Not New-Item -Path, which reads [ and ] in a folder name as wildcards.
  $null = [IO.Directory]::CreateDirectory($targetDir)
  # A PREVIEW build must never reach a deployed site, a site an earlier
  # version built is built again, and so is one the course has changed since
  # (#749, #799): Invoke-BuildFirstWhenAsked, above, asks the shared Python
  # and builds once. This branch deploys host-to-host and never enters
  # deploy.py, so it is the only check a folder deploy gets. Asked on every
  # path that reaches the mirror below: --reset-token and --logout never
  # enter this branch (above).
  Invoke-BuildFirstWhenAsked (Enter-NativeRuntime) $true
  $folderSite = [IO.Path]::Combine($SECTION_DIR_HOST, 'folder-site')

  Write-Host ("Deploying {0} section {1} to a folder..." -f $COURSE_CODE, $SECTION_NUM)
  # /MIR mirrors (copies changes, deletes removals); robocopy exit codes
  # below 8 all mean success. Copy-SiteToFolder (above) keeps first what the
  # copy replaces or removes, when --keep-replaced-in names a place (#1071 D1a).
  # Resolved as --to-folder is (above); a partly written place keeps nothing.
  if ($KEEP_REPLACED_IN) { $KEEP_REPLACED_IN = Resolve-PublishFolder $KEEP_REPLACED_IN $ScriptDir }
  if (-not $KEEP_REPLACED_IN) { $KEEP_REPLACED_IN = '' }
  $folderCopy = Copy-SiteToFolder $folderSite $targetDir $KEEP_REPLACED_IN
  if ($folderCopy.Exit -ge 8) {
    # deploy.sh's own words for the same failure (#304), so the app's one
    # explanation lifts both; the copy's number stays for whoever reads on.
    $copyExit = $folderCopy.Exit
    Write-Host ("{0} Not every page could be copied into the deploy folder, so it is not up to date." -f [char]::ConvertFromUtf32(0x274C))
    Write-Host ("   Folder: {0}" -f $targetDir)
    Write-Host ("   (copy error {0})" -f $copyExit)
    exit 1
  }
  $global:LASTEXITCODE = 0
  Record-PublishedPages $SECTION_DIR_HOST $COURSE_CODE $SECTION_NUM "folder"
  # What this deploy replaced, for its Undo (#1071 D1a); hidden from the console.
  Write-Host $folderCopy.Line
  Write-Host "Deployed."
  Write-Host (" Folder: {0}" -f $targetDir)
  Write-Host " Upload that folder to your web host however you prefer (e.g. SFTP)."
  # The app reads this line to offer the folder in Explorer.
  Write-Host ("PUBLISHED_FOLDER={0}" -f $targetDir)
  exit 0
}

Import-CredentialStore
if ($RESET_TOKEN -and $TARGET -eq 'cloudflare') {
  Write-Host "Clearing saved Cloudflare token from Windows Credential Manager..."
  Remove-CfTokenInCredMan
  Remove-CfAccountInCredMan
  Write-Host "Done. Next deploy will ask for a new token."
  exit 0
}

if ($RESET_TOKEN -and $TARGET -eq 'github') {
  Write-Host "Clearing saved GitHub token from Windows Credential Manager..."
  Remove-GitHubTokenInCredMan
  Write-Host "Done. Next deploy will ask for a new token."
  exit 0
}

if ($RESET_TOKEN) {
  Write-Host "Clearing saved Netlify token from Windows Credential Manager..."
  Remove-TokenInCredMan
  if (Test-Path $TOKENS_FILE) {
    Write-Host "Removing legacy Netlify entry from: $TOKENS_FILE"
    Prune-LegacyNetlifyEntry
  }
  Write-Host "Done. Next run will prompt to create/paste a new token."
  exit 0
}

$CF_TOKEN   = ''
$CF_ACCOUNT = ''
$CF_TOKEN_TO_SAVE_AFTER_THE_CHECK = $false
# The token's end date this run read, for Write-TokenEnd: 'none', a date, or
# '' when it was not read (#696).
$CF_TOKEN_ENDS = ''
if ($TARGET -eq 'cloudflare') {
  $CF_TOKEN = Get-CfTokenFromCredMan
  if ($CF_TOKEN) {
    # Cleared only when Cloudflare SAYS no; kept when it could not be asked
    # (#705, above Get-TokenCheckPatterns). The run stops there rather than
    # carrying on, because the upload needs the same connection and would only
    # fail later with a less useful message.
    switch (Get-SavedTokenAnswer 'cloudflare' $CF_TOKEN) {
      'accepted' { $CF_TOKEN_ENDS = $script:CHECKED_TOKEN_ENDS }
      'refused' {
        Write-Host "The saved Cloudflare token no longer works, so it has been cleared."
        Remove-CfTokenInCredMan
        Remove-CfAccountInCredMan
        $CF_TOKEN = ''
        # The app forgets the end date it kept for that token (#926).
        Write-Host "PLANTOIR_TOKEN_ENDS: cloudflare cleared"
      }
      default {
        Write-Host "Plantoir could not reach Cloudflare to check the saved token, so this section was not deployed there."
        Write-Host "   The token is still saved. Check that this computer is online, then try again in a few minutes."
        exit 1
      }
    }
  }
  if (-not $CF_TOKEN) {
    Assert-NotKeptInSettings 'Cloudflare token'
@"
Connect to Cloudflare.

Cloudflare hosts this section's website for free, and it needs to know that
the deploys are coming from you. It does that with an API token - a long
code that acts like a password made just for this app. Creating one takes
about two minutes, and you will not be asked again: it is saved securely on
this computer.

  1. Open this page:  https://dash.cloudflare.com/profile/api-tokens
     (Sign in if you are asked to.)
  2. Choose "Create Token", then "Create Custom Token".
  3. Name it something you will recognise later, such as "Class websites".
  4. Give it ONE permission, chosen from the three dropdowns:
     Account  ->  Cloudflare Pages  ->  Edit
  5. Under "Account Resources", choose "Include" and then your own account
     by name. A token that names no account cannot deploy anything, and
     what you get back if you skip this does not mention accounts at all.
  6. Under "TTL", set the end date to after the end of your school year -
     next July is a safe choice - or leave it with no end date. An expired
     token stops your deploys working. The next deploy then says the saved
     token no longer works, and clears it.
  7. Choose "Continue to summary", then "Create Token".
  8. Copy the long code Cloudflare shows you - it is only shown once - and
     paste it below. Nothing appears as you paste; that is normal.
"@ | Out-Host
    $plain = Read-PastedToken cloudflareToken "Paste Cloudflare token"
    # The paste rule (#696, deployTokens.paste) before anything is sent.
    $tidied = Get-TidiedToken $plain
    $plain = $null
    if ($tidied.Problem) { Write-TokenNotSaved $tidied.Problem 'Cloudflare'; exit 1 }
    $answer = Get-SavedTokenAnswer 'cloudflare' $tidied.Token
    # Accepted, and called expired or turned off by Cloudflare itself: refused,
    # as Settings refuses it.
    if ($answer -eq 'accepted' -and @('expired', 'disabled') -ccontains $script:CHECKED_TOKEN_STATUS) { $answer = 'refused' }
    switch ($answer) {
      'accepted' { }
      'refused' {
        Write-Host "Cloudflare did not accept that token."
        Write-Host "Check that it has the 'Cloudflare Pages - Edit' permission, then try again."
        exit 1
      }
      default { Write-TokenNotSaved 'tokenNotChecked' 'Cloudflare'; exit 1 }
    }
    $CF_TOKEN = $tidied.Token
    $CF_TOKEN_ENDS = $script:CHECKED_TOKEN_ENDS
    $tidied = $null
    # A section that has deployed to Cloudflare before is checked against its
    # own project BEFORE the token is saved (#696, second ruling), which needs
    # the account, known only below: saving waits until then. Nothing deployed
    # yet means nothing to check, and the token is saved at once.
    if (@(Get-DeployedMarkers 'cloudflare' $COURSE_CODE (Get-PlaceAPastedTokenIsTriedOn)).Count -gt 0) {
      $CF_TOKEN_TO_SAVE_AFTER_THE_CHECK = $true
    } else {
      if (-not (Save-DeployToken 'cloudflare' $CF_TOKEN)) { Write-TokenNotSaved 'couldNotSave' 'Cloudflare'; exit 1 }
      Write-Host "Saved token to Windows Credential Manager (target: $CF_KEY_TARGET)."
    }
  }

  # Preferred: the token names its own account. Otherwise fall back to what we
  # were told last time, and only then ask. A token can be entirely valid and
  # still list no accounts, so an empty answer here is never treated as a bad
  # token — it just means we have to ask once.
  if ($ACCOUNT_ARG) {
    # The app collected it from the teacher, which beats any guess we can make.
    $CF_ACCOUNT = $ACCOUNT_ARG
    Set-CfAccountInCredMan $CF_ACCOUNT
  }
  if (-not $CF_ACCOUNT) { $CF_ACCOUNT = Get-CloudflareAccountId $CF_TOKEN }
  if (-not $CF_ACCOUNT) { $CF_ACCOUNT = Get-CfAccountFromCredMan }
  if (-not $CF_ACCOUNT) {
    Assert-NotKeptInSettings 'Cloudflare Account ID'
    $CF_ACCOUNT = Read-CloudflareAccountId
    if (-not $CF_ACCOUNT) { exit 1 }
    Set-CfAccountInCredMan $CF_ACCOUNT
  }

  # The token pasted above, checked against this section's own project now
  # that the account is known, and saved only if it can reach it.
  if ($CF_TOKEN_TO_SAVE_AFTER_THE_CHECK) {
    Stop-WhenThePastedTokenCannotReach 'cloudflare' $CF_TOKEN $CF_ACCOUNT
    if (-not (Save-DeployToken 'cloudflare' $CF_TOKEN)) { Write-TokenNotSaved 'couldNotSave' 'Cloudflare'; exit 1 }
    Write-Host "Saved token to Windows Credential Manager (target: $CF_KEY_TARGET)."
  }
  Write-TokenEnd $CF_TOKEN_ENDS
}

# GitHub (#669): the same order and the same rules as the other two. A
# character outside ASCII is a character code: this file has no byte-order mark.
$GITHUB_TOKEN_FOR_THIS_DEPLOY = ''
if ($TARGET -eq 'github') {
  $GITHUB_TOKEN_FOR_THIS_DEPLOY = Get-GitHubTokenFromCredMan
  if ($GITHUB_TOKEN_FOR_THIS_DEPLOY) {
    # Cleared only when GitHub SAYS no, as the other two are (#705).
    switch (Get-SavedTokenAnswer 'github' $GITHUB_TOKEN_FOR_THIS_DEPLOY) {
      'accepted' { Write-TokenEnd $script:CHECKED_TOKEN_ENDS 'github' }
      'refused' {
        Write-Host "The saved GitHub token no longer works, so it has been cleared."
        Remove-GitHubTokenInCredMan
        # The app forgets the end date it kept for that token (#926, #1275).
        Write-TokenEnd 'cleared' 'github'
        $GITHUB_TOKEN_FOR_THIS_DEPLOY = ''
      }
      default {
        Write-Host "Plantoir could not reach GitHub to check the saved token, so this section was not deployed there."
        Write-Host "   The token is still saved. Check that this computer is online, then try again in a few minutes."
        exit 1
      }
    }
  }
  if (-not $GITHUB_TOKEN_FOR_THIS_DEPLOY) {
    Assert-NotKeptInSettings 'GitHub token'
    # The sheet's words: contracts/shared-rules.json -> githubPages.words.
    $apostrophe = [string][char]0x2019; $open = [string][char]0x201C; $close = [string][char]0x201D
    $today = Get-Date
    $tokenLink = Get-GitHubTokenLink $today
    $tokenEnds = Get-GitHubTokenEndWords $today
@"
Add your GitHub token

GitHub keeps each class website in a repository, its word for a folder of
files. This token lets Plantoir make them for you.

The website${apostrophe}s files can be seen by anyone on GitHub. A page you hide later
may still be found there.

This token can also read, change or delete any other repository you own,
private ones too. Keep it private, as you would a password.

  1. Open this page, and sign in if you are asked to:
     $tokenLink
     Most of the form is already filled in, with an end date
     $tokenEnds. After that date, deploys stop until you make a new
     token.
  2. Under ${open}Repository access${close}, choose ${open}All repositories${close}. Plantoir makes a
     new repository for each section, and GitHub lets a token make
     repositories only with this choice.
  3. Choose ${open}Generate token${close}.
  4. Copy the long code GitHub shows you before you leave that page.
  5. Paste it below. Nothing appears as you paste; that is normal.
"@ | Out-Host
    $plain = Read-PastedToken githubToken "Paste GitHub token"
    # The paste rule (#696, deployTokens.paste) before anything is sent.
    $tidied = Get-TidiedToken $plain
    $plain = $null
    if ($tidied.Problem) { Write-TokenNotSaved $tidied.Problem 'GitHub'; exit 1 }
    switch (Get-SavedTokenAnswer 'github' $tidied.Token) {
      'accepted' { }
      'refused' {
        Write-Host "GitHub did not accept that token. Nothing was saved."
        exit 1
      }
      default { Write-TokenNotSaved 'tokenNotChecked' 'GitHub'; exit 1 }
    }
    Stop-WhenThePastedTokenCannotReach 'github' $tidied.Token ''
    if (-not (Save-DeployToken 'github' $tidied.Token)) { Write-TokenNotSaved 'couldNotSave' 'GitHub'; exit 1 }
    $GITHUB_TOKEN_FOR_THIS_DEPLOY = $tidied.Token
    $tidied = $null
    Write-Host "Saved token to Windows Credential Manager (target: $GITHUB_KEY_TARGET)."
    Write-TokenEnd $script:CHECKED_TOKEN_ENDS 'github'
  }
  # Where the website this deploy replaces is kept: deploy.py runs on this PC
  # itself, so any folder will do. A partly written one keeps nothing, as for a
  # folder deploy, and puts nothing back.
  if ($KEEP_REPLACED_IN) { $KEEP_REPLACED_IN = Resolve-PublishFolder $KEEP_REPLACED_IN $ScriptDir }
  if (-not $KEEP_REPLACED_IN -and $PUT_BACK_VERSION) {
    Write-Host "--keep-replaced-in needs the folder's full location. Nothing was uploaded."
    exit 1
  }
}

$TOKEN = ''
if ($TARGET -eq 'netlify') {
$TOKEN = Get-TokenFromCredMan
if ($TOKEN) {
  # Cleared only when Netlify SAYS no, as Cloudflare's is (#705).
  switch (Get-SavedTokenAnswer 'netlify' $TOKEN) {
    'accepted' { }
    'refused' {
      Write-Host "The saved Netlify token no longer works, so it has been cleared."
      Remove-TokenInCredMan
      $TOKEN = $null
    }
    default { Write-NetlifyWasNotReached; exit 1 }
  }
}
# The old tokens file's token moves into Credential Manager once Netlify takes
# it. One answer for both of the file's shapes, and not heard is not refused
# (#923): the file keeps its token and the deploy stops.
if (-not $TOKEN -and (Test-Path -LiteralPath $TOKENS_FILE)) {
  $oldToken = Get-OldTokensFileToken
  if (-not $oldToken) {
    Write-Host "Legacy tokens file found, but no Netlify token key detected."
  } else {
    switch (Get-SavedTokenAnswer 'netlify' $oldToken) {
      'accepted' {
        if (-not (Save-DeployToken 'netlify' $oldToken)) { Write-TokenNotSaved 'couldNotSave' 'Netlify'; exit 1 }
        $TOKEN = $oldToken
        Write-Host "Migrated Netlify token into Windows Credential Manager."
        Prune-LegacyNetlifyEntry
      }
      'refused' { Write-Host "Legacy token value found, but it is invalid." }
      default { Write-NetlifyWasNotReached; exit 1 }
    }
  }
}

if (-not $TOKEN) {
  Assert-NotKeptInSettings 'Netlify token'
@"
Connect to Netlify.

Netlify hosts this section's website for free, and it needs to know that the
deploys are coming from you. It does that with an access token - a long
code that acts like a password made just for this app. Creating one takes
about a minute, and you will not be asked again: it is saved securely on
this computer.

  1. Open this page:
     https://app.netlify.com/user/applications#personal-access-tokens
     (Sign in if you are asked to.)
  2. Choose "New access token".
  3. Describe it as something you will recognise later, such as
     "Class websites".
  4. Change the expiry - it starts at 7 days. Set a date after the end of
     your school year: next July is a safe choice. Choose "No expiration"
     instead if it is offered. An expired token stops your deploys working.
     The next deploy then says the saved token no longer works, and clears
     it.
  5. Choose "Generate token", then copy the long code Netlify shows you -
     it is only shown once.
  6. Paste it below. Nothing appears as you paste; that is normal.
"@ | Out-Host
  $plain = Read-PastedToken netlifyToken "Paste Netlify token"
  # The paste rule (#696, deployTokens.paste) before anything is sent.
  $tidied = Get-TidiedToken $plain
  $plain = $null
  if ($tidied.Problem) { Write-TokenNotSaved $tidied.Problem 'Netlify'; exit 1 }
  switch (Get-SavedTokenAnswer 'netlify' $tidied.Token) {
    'accepted' { }
    'refused' {
      Write-Host "Token invalid (Netlify rejected it). Please try again."
      exit 1
    }
    default { Write-TokenNotSaved 'tokenNotChecked' 'Netlify'; exit 1 }
  }
  # A section that has deployed to Netlify before is checked against its own
  # site BEFORE the token is saved (#696, second ruling): a token from another
  # account cannot see it, and deploy.py would make a new site at a new
  # address and report success.
  Stop-WhenThePastedTokenCannotReach 'netlify' $tidied.Token ''
  if (-not (Save-DeployToken 'netlify' $tidied.Token)) { Write-TokenNotSaved 'couldNotSave' 'Netlify'; exit 1 }
  $TOKEN = $tidied.Token
  $tidied = $null
  Write-Host "Saved token to Windows Credential Manager (target: $KEY_TARGET)."
}
}  # end: Netlify-only token discovery

# BEGIN Plan credential
# -------------------- A unit plan's username and password (#709) --------
# contracts/shared-rules.json -> unitPlanning.share.credential, kept in Windows
# Credential Manager: one item per course across school years, target
# "Plantoir unit plan/<folder id>/<CODE>", secret username:password. They reach
# share_plan.py through a file only this user can read; never an argument, an
# environment variable, the console or the trail.
$PLAN_CRED_TARGET = 'Plantoir unit plan/{0}/{1}' -f $WORKDIR_ID, $COURSE_CODE
$PLAN_CRED = ''
$PLAN_CRED_TO_SAVE = ''
$PLAN_SHARE_PROTECTED = $false

function Get-PlanCredential { [CredApi]::ReadSecret($PLAN_CRED_TARGET) }
function Set-PlanCredential([string]$secret) { return [CredApi]::WriteSecret($PLAN_CRED_TARGET, $env:USERNAME, $secret) }
function Remove-PlanCredential { [CredApi]::DeleteSecret($PLAN_CRED_TARGET) | Out-Null }

# The school year a share is for: the year it began, rolling over on 1 August
# (unitPlanning.share.schoolYear), on this PC's own clock.
function Get-PlansSchoolYear([datetime]$Day) {
  if ($Day.Month -ge 8) { return $Day.Year }
  return $Day.Year - 1
}

# A file's text, or '' when there is none to read: the marker and the record.
function Get-PlanFileText([string]$Path) {
  if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return '' }
  try { return [IO.File]::ReadAllText($Path) } catch { return '' }
}

# Whether the year's marker last asked for protection: a share with neither
# --protect nor --remove-password keeps it (modeCases).
function Test-PlansWereProtected([string]$MarkerPath) {
  $text = Get-PlanFileText $MarkerPath
  return ($text -cmatch '"asked"\s*:\s*"protected"') -or ($text -cmatch '"protected"\s*:\s*true')
}

# One answer read without echo, exactly as typed (spaces at either end kept).
# Read-Host puts ": " after the prompt itself.
function Read-PlanAnswer([string]$Id, [string]$Prompt) {
  Assert-CanAsk $Id $Prompt "Share these unit plans once from Plantoir, where you can choose a username and password. They are saved afterwards." @('course', $COURSE_CODE)
  $typed = Read-Host -AsSecureString $Prompt
  $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($typed)
  try     { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr) }
  finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
}

function Read-PlanCredential {
  # Refused before the lines below are printed. When it is asked, Read-PlanAnswer
  # names it, so that it is named once.
  if ($NON_INTERACTIVE) {
    Assert-CanAsk unitPlanUsername "Choose a username for these unit plans" "Share these unit plans once from Plantoir, where you can choose a username and password. They are saved afterwards." @('course', $COURSE_CODE)
  }
  Write-Host ""
  Write-Host "Colleagues will be asked for this username and password before the plans open."
  Write-Host "Choose ones made for them, not the password to your own accounts."
  $username = Read-PlanAnswer unitPlanUsername "Choose a username for these unit plans"
  while ($username -cnotmatch '^[A-Za-z0-9._-]{1,32}\z') {
    $username = Read-PlanAnswer unitPlanUsername "Please choose a username of 1 to 32 letters, digits, dots, dashes or underscores"
  }
  $password = Read-PlanAnswer unitPlanPassword "Choose a password for these unit plans (8 to 64 characters)"
  while ($password -cnotmatch '^[ -~]{8,64}\z') {
    $password = Read-PlanAnswer unitPlanPassword "Please choose a password of 8 to 64 letters, digits, spaces or symbols"
  }
  return ($username + ':' + $password)
}

if ($PLANS_MODE) {
  if (-not $PLAN_YEAR) { $PLAN_YEAR = [string](Get-PlansSchoolYear (Get-Date)) }
  $PLAN_SITES  = Join-Path $COURSE_DIR_HOST '.cloudflare_sites'
  $PLAN_MARKER = Join-Path $PLAN_SITES ("plans-{0}.json" -f $PLAN_YEAR)
  $PLAN_BEFORE = Join-Path $PLAN_SITES ("plans-{0}.before" -f $PLAN_YEAR)
  # A putting back (#992) sends no password, so it asks for none.
  if (-not $PLAN_STOP -and -not $PLAN_PUT_BACK) {
    $PLAN_SHARE_PROTECTED = $PLAN_PROTECT -or (-not $PLAN_REMOVE_PASSWORD -and (Test-PlansWereProtected $PLAN_MARKER))
    if ($PLAN_SHARE_PROTECTED) {
      if (-not $PLAN_CHANGE_PASSWORD) { $PLAN_CRED = [string](Get-PlanCredential) }
      if (-not $PLAN_CRED) {
        # Never saved here: a share saves it once the plans' address uses it,
        # and Change Password as the last thing it does (#1153), so one that is
        # cancelled changes nothing.
        $PLAN_CRED = Read-PlanCredential
        $PLAN_CRED_TO_SAVE = $PLAN_CRED
      }
    } elseif ($PLAN_CHANGE_PASSWORD) {
      Write-Host "--change-password is for unit plans shared with a password: add --protect."
      exit 1
    }
  }
}
# END Plan credential

# BEGIN Plan share run
# ---- Sharing unit plans (#709, #824): share_plan.py, then the saved password --
# deploy.sh's steps in deploy.sh's order (documentation/03-launcher-scripts.md
# -> "Sharing unit plans from deploy.ps1"). Windows has no signal to
# catch: the app ends the whole process tree and waits until it has gone, then
# runs --put-back. share_plan.py then ends, from Windows' own list, only what
# outlived that, or outlived the app itself.
if ($PLANS_MODE) {
  $py = Enter-NativeRuntime
  $sharePlan = Join-Path $env:PLANTOIR_SCRIPTS_DIR 'share_plan.py'
  $env:HOST_TZ_OFFSET = $HOST_TZ_OFFSET
  if ($PLAN_STOP) { Write-Host ("Stopping sharing {0}'s unit plans" -f $COURSE_CODE) }
  elseif (-not $PLAN_PUT_BACK) { Write-Host ("Sharing {0}'s unit plans" -f $COURSE_CODE) }
  # A putting back says what it does itself, on share_plan.py's own lines.

  # Folders a share ended outright left behind, older than any share can still
  # be reading (share_plan.py's own sweep looks in /tmp, which Windows lacks).
  $credentialRoot = Join-Path $env:LOCALAPPDATA 'Plantoir'
  foreach ($left in @(Get-ChildItem -LiteralPath $credentialRoot -Directory -Filter 'plan_cred.*' -ErrorAction SilentlyContinue)) {
    if ($left.Name -match '^plan_cred\.[A-Za-z0-9]{6}$' -and $left.LastWriteTimeUtc -lt [DateTime]::UtcNow.AddMinutes(-10)) {
      try { [IO.Directory]::Delete($left.FullName, $true) } catch {}
    }
  }

  # A fresh file for each share, in a folder of its own only this user can open.
  # Only its path is handed on; share_plan.py deletes both on every way out.
  $credentialFolder = ''
  $credentialFile = ''
  if ($PLAN_SHARE_PROTECTED -and -not $PLAN_PASSWORD_ONLY) {
    try {
      $me = [Security.Principal.WindowsIdentity]::GetCurrent().User
      $onlyMe = New-Object Security.AccessControl.DirectorySecurity
      $onlyMe.SetAccessRuleProtection($true, $false)
      $onlyMe.AddAccessRule((New-Object Security.AccessControl.FileSystemAccessRule($me, 'FullControl', 'ContainerInherit, ObjectInherit', 'None', 'Allow')))
      $credentialFolder = Join-Path $credentialRoot ('plan_cred.' + [IO.Path]::GetRandomFileName().Substring(0, 6))
      [void][IO.Directory]::CreateDirectory($credentialFolder, $onlyMe)
      $credentialFile = Join-Path $credentialFolder 'cred'
      [IO.File]::WriteAllBytes($credentialFile, (New-Object Text.UTF8Encoding($false)).GetBytes($PLAN_CRED))
    } catch {
      if ($credentialFolder) { try { [IO.Directory]::Delete($credentialFolder, $true) } catch {} }
      Write-Host "Plantoir could not hand the username and password to the website builder, so nothing was shared."
      exit 1
    }
  }
  $PLAN_CRED = ''

  $planArgs = @('--year', $PLAN_YEAR)
  if ($credentialFile) { $planArgs += @('--credential-file', $credentialFile) }
  if ($PLAN_STOP) { $planArgs += '--stop' }
  elseif ($PLAN_PUT_BACK) {
    $planArgs += '--put-back'
    if ($PLAN_CANCELLED) { $planArgs += '--cancelled' }
    if ($PLAN_DO_NOT_WAIT) { $planArgs += '--do-not-wait' }
  }
  elseif ($PLAN_PASSWORD_ONLY) { $planArgs += '--new-password-waiting' }
  elseif ($PLAN_SHARE_PROTECTED) { $planArgs += '--protect' }
  elseif ($PLAN_REMOVE_PASSWORD) { $planArgs += '--remove-password' }
  if ($PLAN_ANSWER_KEYS) { $planArgs += '--include-answer-keys' }
  if ($PLAN_KEYS_OPENLY) { $planArgs += '--send-answer-keys-openly' }
  if ($NON_INTERACTIVE) { $planArgs += '--non-interactive' }

  # From here a Cancel of a Stop Sharing or a Change Password may have
  # something to put back, and before it never has: the app goes by this line
  # (stopPutsBack.steps.handedOver, #1153).
  if ($PLAN_STOP -or $PLAN_PASSWORD_ONLY) {
    Write-Host ("PLANTOIR_PLAN_STEP: {0} handedOver" -f $COURSE_CODE.Replace(' ', '+'))
  }

  if ($PLAN_PASSWORD_ONLY) {
    # The marker first, then the saved password, then the record that would
    # take the marker back. What share_plan.py says of the saved password is
    # kept until it is true.
    $noted = @(& $py -u $sharePlan '--host-os' 'windows' '--course' $COURSE_CODE @planArgs)
    $status = $LASTEXITCODE
    if ($status -ne 0) {
      foreach ($line in $noted) { if ([string]$line -cnotlike 'PLANTOIR_PLAN_PASSWORD_SAVED:*') { Write-Host $line } }
      exit $status
    }
    # ^C is not heard between the last two: it would leave the new password
    # saved and the marker put back.
    try { [Console]::TreatControlCAsInput = $true } catch {}
    $saved = $false
    try { $saved = Set-PlanCredential $PLAN_CRED_TO_SAVE } catch { $saved = $false }
    if ($saved) {
      $kept = $PLAN_BEFORE + '-kept'
      if (Test-Path -LiteralPath $kept -PathType Leaf) { Move-Item -LiteralPath $kept -Destination $PLAN_BEFORE -Force }
      elseif ((Get-PlanFileText $PLAN_BEFORE) -cmatch '"phase"\s*:\s*"asking"') { [IO.File]::Delete($PLAN_BEFORE) }
    }
    try { [Console]::TreatControlCAsInput = $false } catch {}
    $PLAN_CRED_TO_SAVE = ''
    if (-not $saved) {
      & $py -u $sharePlan '--host-os' 'windows' '--course' $COURSE_CODE '--year' $PLAN_YEAR '--new-password-not-saved'
      exit 1
    }
    Write-Host "Saved the username and password for these unit plans in Windows Credential Manager."
    foreach ($line in $noted) { Write-Host $line }
    exit 0
  }

  # A Stop Sharing the putting back finishes (#1153) leaves the saved password
  # as any other Stop Sharing does.
  $stopToFinish = $PLAN_PUT_BACK -and ((Get-PlanFileText $PLAN_BEFORE) -cmatch '"phase"\s*:\s*"stopping"')
  # The year's marker as it is before the share, to tell a share that was put
  # back from one that got as far as the address (#992).
  $markerBefore = Get-PlanFileText $PLAN_MARKER

  # The token rides the child's environment, never a command line.
  $env:CLOUDFLARE_API_TOKEN = $CF_TOKEN
  if ($CF_ACCOUNT) { $env:CLOUDFLARE_ACCOUNT_ID = $CF_ACCOUNT }
  $status = 1
  try {
    & $py -u $sharePlan '--host-os' 'windows' '--course' $COURSE_CODE @planArgs
    $status = $LASTEXITCODE
  } finally {
    $env:CLOUDFLARE_API_TOKEN = $null
    $env:CLOUDFLARE_ACCOUNT_ID = $null
    if ($credentialFolder -and (Test-Path -LiteralPath $credentialFolder)) { try { [IO.Directory]::Delete($credentialFolder, $true) } catch {} }
  }

  if ($status -eq 0) {
    if ($PLAN_REMOVE_PASSWORD) { Remove-PlanCredential }
    if ($PLAN_STOP -or $stopToFinish) {
      # Exactly plans-<year>.json with an address: a marker a reference copy
      # moved aside, or one holding only choices, is no year still shared.
      $stillShared = $false
      foreach ($marker in @(Get-ChildItem -LiteralPath $PLAN_SITES -File -Force -ErrorAction SilentlyContinue)) {
        if ($marker.Name -match '^plans-[0-9]{4}\.json$' -and (Get-PlanFileText $marker.FullName) -cmatch '"address"') { $stillShared = $true }
      }
      if (-not $stillShared) { Remove-PlanCredential }
    }
  }
  # A password asked for this share is kept once the plans' address may use
  # it: the share succeeded, or it changed the year's marker and is not still
  # to be put back. A share that failed before that, or was put back, keeps none.
  if ($PLAN_CRED_TO_SAVE) {
    $markerNow = Get-PlanFileText $PLAN_MARKER
    $addressMayUseIt = ($markerNow -cmatch '"address"') -and ($markerNow -cne $markerBefore) -and
                       -not ((Get-PlanFileText $PLAN_BEFORE) -cmatch '"phase"\s*:\s*"sending"')
    if ($status -eq 0 -or $addressMayUseIt) {
      if (-not (Set-PlanCredential $PLAN_CRED_TO_SAVE)) { exit 1 }
      Write-Host "Saved the username and password for these unit plans in Windows Credential Manager."
    }
    $PLAN_CRED_TO_SAVE = ''
  }
  exit $status
}
# END Plan share run

# ======================
# Native run (no container)
# ======================
# BEGIN Native deploy run
if ($NATIVE_RUNTIME) {
  $py = Enter-NativeRuntime
  # Asked HERE, before any token is put in the environment below, so the
  # build and its node processes never inherit one (#799; the reasons for
  # this place, and for two call sites, are above Invoke-BuildFirstWhenAsked).
  # --reset-token and --logout have exited above, after clearing the token,
  # and never reach this upload. The one page (#1071 D4c) and a version put
  # back (#669) are never built for.
  if (-not $ONE_PAGE -and -not $PUT_BACK_VERSION) { Invoke-BuildFirstWhenAsked $py }
  $env:HOST_TZ_OFFSET = $HOST_TZ_OFFSET
  Write-Host ("Deploying {0} S{1} from this PC ..." -f $COURSE_CODE, $SECTION_NUM)
  $deployArgs = @('--host-os','windows')
  if ($TARGET -eq 'cloudflare') { $deployArgs += @('--target','cloudflare') }
  if ($TARGET -eq 'github') { $deployArgs += @('--target','github') }
  $deployArgs += @('--course', $COURSE_CODE, '--section', $SECTION_NUM)
  if ($DIAGNOSE)  { $deployArgs += $DIAGNOSE }
  # PARSING the flag is not enough - it has to reach the Python child, which is
  # where the site-name question lives. A launcher that took the flag and never
  # forwarded it would leave a green test suite and an unchanged 45-minute hang.
  if ($NON_INTERACTIVE) { $deployArgs += '--non-interactive' }
  if ($TEAM_SLUG) { $deployArgs += @('--team', $TEAM_SLUG) }
  # The one page (#1071 D4c), handed to deploy.py as one argument.
  if ($ONE_PAGE) { $deployArgs += @('--one-page', $ONE_PAGE) }
  # The report file (#1097) the same way: deploy.py builds again for its address.
  if ($REPORT_PREFLIGHT_CHANGES) { $deployArgs += @('--report-preflight-changes', $REPORT_PREFLIGHT_CHANGES) }
  # GitHub Pages (#669): the kept website, and which version to send again.
  if ($TARGET -eq 'github' -and $KEEP_REPLACED_IN) { $deployArgs += @('--keep-replaced-in', $KEEP_REPLACED_IN) }
  if ($PUT_BACK_VERSION) { $deployArgs += @('--put-back-version', $PUT_BACK_VERSION, '--replacing', $REPLACING_VERSION) }
  # The token rides the child's environment, never a command line: process
  # environments are not persisted anywhere, and wrangler itself reads
  # CLOUDFLARE_API_TOKEN this way.
  if ($TARGET -eq 'cloudflare') {
    $env:CLOUDFLARE_API_TOKEN = $CF_TOKEN
    if ($CF_ACCOUNT) { $env:CLOUDFLARE_ACCOUNT_ID = $CF_ACCOUNT }
  } elseif ($TARGET -eq 'github') {
    $env:GITHUB_PAGES_TOKEN = $GITHUB_TOKEN_FOR_THIS_DEPLOY
  } else {
    $env:NETLIFY_AUTH_TOKEN = $TOKEN
  }
  & $py -u (Join-Path $env:PLANTOIR_SCRIPTS_DIR 'deploy.py') @deployArgs
  $nativeExit = $LASTEXITCODE
  $env:NETLIFY_AUTH_TOKEN = $null
  $env:CLOUDFLARE_API_TOKEN = $null
  $env:CLOUDFLARE_ACCOUNT_ID = $null
  $env:GITHUB_PAGES_TOKEN = $null
  exit $nativeExit
}
# END Native deploy run
} finally { Exit-WorkLeases }
