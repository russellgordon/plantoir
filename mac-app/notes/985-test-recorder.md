# #985: a recorder in the test copy (ruling 149), 2026-12-23

Reasons, measurements and what it can and cannot see: `documentation/09-mac-app.md`, "The recorder (#985)".

- Mac only; no contract, no teacher-facing words, no Windows half.
- A teacher's launch: `RealWriteRecorder`, its call in `PlantoirMain`, `RealHome.realHomeForTheRecorder` and `PlantoirDefaults.savedSettings` are all inside `#if DEBUG`, so a release build holds none of it.
- `FSEventStreamScheduleWithRunLoop` is deprecated in favour of a `DispatchQueue`; the run loop is used because no GCD is written here, and it keeps the recorder on one thread with no lock.
