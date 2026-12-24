# set-up-assistant: Windows

Windows has no set-up of an outside assistant yet (#903, open). On int/69 the
Windows Revise With menu ends without Set Up an Assistant…
(`windows-app/Plantoir/MainWindow.Menus.cs`, the comment at line 331), and
Settings has no Other Assistants pane. Until #903 lands, the whole page is
true of the Mac only. Draft for a PC, to stand in its place meanwhile:

Plantoir on a PC does not set an assistant up yet. Install the assistant's
command-line tool yourself, as its maker describes, and sign in to it. Plantoir
finds Claude Code and Codex and offers them under Revise With. It does not
work with GitHub Copilot on a PC yet (#884).
