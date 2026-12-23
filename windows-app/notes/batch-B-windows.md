# Batch B, Windows: preview and launch (2026-12-23)

- #929: `ScriptRunner.WhenAServedRunEndsByItself`; `SectionDetailView.AServedPreviewEndedByItself`. The `preview` work lease on disk already went back; the window's own lease did not, so an ordinary press was refused. `EveryPressCase` has `A.pageAnswers` and `A.servedRunEnds`.
- #930: `ActivityTrail.NoteRunCouldNotBeLaunched`, called by `ScriptRunner.Run` (twice), `LauncherRunner` (twice) and `ScheduledRun.RunWrapperForReal`. It replaces the `could not start` line of a missing launcher; a run held back while the tools are copied keeps that line. The stop sweep (`PreviewStopper`) is not a run and writes nothing.
- `ConPtyProcess.Start` closes what it opened when the launch is refused.
