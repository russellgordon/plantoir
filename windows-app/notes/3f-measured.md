# 3f-0: what was measured before the GitHub Copilot door and the set-up (#884, #903)

2026-12-23, Windows VM A (Windows 11, 26300, ARM64, Windows PowerShell 5.1.26100 only, no Node, no `pwsh`), put back to its dev snapshot afterwards. Nobody signed in to anything. GitHub Copilot CLI 1.0.129 was installed by winget; Codex rust-v0.180.0 was downloaded and its signatures read, not run. Claude Code was not measured again.

## 1. Who signs them
Authenticode, all `Valid`:

| Program | Subject | Issuer |
|---|---|---|
| `copilot.exe` | `CN="GitHub, Inc.", O="GitHub, Inc.", L=San Francisco, S=California, C=US` | Microsoft ID Verified CS EOC CA 03 |
| `codex-aarch64-…` and `codex-x86_64-pc-windows-msvc.exe`, with every `codex-*.exe` helper beside them | `CN="OpenAI OpCo, LLC", O="OpenAI OpCo, LLC", L=San Francisco, S=California, C=US` | Microsoft ID Verified CS AOC CA 04 |

- `rg.exe`, in Codex's zip, is not signed: check the program, never the whole folder.
- The issuers are Microsoft's short-lived signing service, and the two differ: match the subject's organisation and `Valid`, never the issuer or a thumbprint.

## 2. `copilot.cmd` through cmd
A shim of npm's own shape in front of a program that writes its arguments down, started with `OutsideDoor.CmdArguments` (`keepOpen: false`), eight messages in three folders (a plain one, one with a space, `&` and a letter outside ASCII, one named `100%PATH%`). Every argument arrived as sent, `@{config}` included: the `@` needs nothing of its own.

- The contract's longest written-out `greetingCases` text is 1,177 characters: a line of 1,366 to 1,396 characters.
- At the contract's limit (`greetingMaxCharacters`, 6,500): 6,689 to 6,719 characters of plain words, and 7,691 to 7,721 with cmd's own characters in every phrase. All under 8,191, with about 470 to spare. The folders here were short; `OutsideDoor` already allows for the line the shim expands.
- Not measured: npm's real `copilot.cmd` (no Node in the VM).

## 3. winget, and each maker's script
- **winget is there** (v1.30.320) in this Windows 11. On its first use the Store source asks for agreements: `--accept-source-agreements` answers. A PC with App Installer removed was not measured.
- `winget install GitHub.Copilot --silent --scope user --accept-source-agreements --accept-package-agreements`: exit 0 in 32 s, no question, no administrator.
  - The program: `%LOCALAPPDATA%\Microsoft\WinGet\Packages\GitHub.Copilot_Microsoft.Winget.Source_8wekyb3d8bbwe\copilot.exe`.
  - `%LOCALAPPDATA%\Microsoft\WinGet\Links\copilot.exe` points at it. That folder is on the user's PATH, which a Plantoir already running does not see: look in the folder itself.
  - **It brought PowerShell 7.7.1 with it, as its own dependency.** The set-up's record has to name that apart. Remove must not take it away unless Plantoir's set-up added it.
  - On its first run Copilot unpacks itself into `%LOCALAPPDATA%\copilot\pkg\win32-arm64\1.0.129`, which winget does not know about.
- GitHub's address `gh.io/copilot-install` answers with a bash script that only calls winget on Windows. There is no PowerShell script of GitHub's: use winget, or the release zip.
- `claude.ai/install.ps1` ends at `downloads.claude.ai/claude-code-releases/bootstrap.ps1`; `chatgpt.com/codex/install.ps1` at `releases.openai.com/codex/install.ps1`. Both are served as bytes, so `Invoke-WebRequest`'s `Content` is a byte array: decode it as UTF-8.
- **No connection:** Claude Code's stops with "Failed to get latest version: …", Codex's with "Could not fetch GitHub release metadata for Codex latest. …". Fetching the script itself fails before either, as a `WebException`.
- **Constrained Language Mode** (a runspace set to it, the makers' web commands made to fail): both scripts start and reach their first download, so with no connection both modes fail with the same words. The steps after it are refused when run alone: Codex's own checksum and lock lines ("Cannot create type. Only core types are supported in this language mode."; "Cannot invoke method. …"), and `Get-FileHash`, which Claude Code's script uses. Under a real AppLocker or WDAC policy `Get-FileHash` may be allowed, being Microsoft's signed module, and the maker's program may be blocked outright: neither was measured.
- Codex's script asks a question with `Read-Host` unless its input or output is redirected: redirect both.

## 4. Can Copilot work with Windows PowerShell 5.1 only
**By its own text, yes.** Version 1.0.129 says of its shell: "Copilot runs PowerShell 7 (pwsh.exe) when it is on PATH and otherwise Windows PowerShell 5.1 (powershell.exe); no setting picks the executable", and it tells its model to keep to syntax both understand. GitHub's install page, which says PowerShell 6 or later, is behind its program. winget installs PowerShell 7 beside it in any case.

Not seen running: a command needs a sign-in. The first signed-in run (the PC, before the release) should make one handout with `tectonic`.

So the brief's first question for Russell (may Plantoir set up PowerShell 7 too) does not arise.

## Also seen
- `copilot -p` with no sign-in: exit 1 within a second, "No authentication information found." It names `COPILOT_GITHUB_TOKEN`, `GH_TOKEN` and `GITHUB_TOKEN`: the reason the door never adds one.
