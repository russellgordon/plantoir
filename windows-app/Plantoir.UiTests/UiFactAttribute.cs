namespace Plantoir.UiTests;

/// <summary>
/// A test that drives the real app, and therefore needs a desktop session, a
/// built x64 binary, and permission to put a window on screen.
///
/// <para>Skipped unless <c>PLANTOIR_UI_TESTS=1</c>. That is not shyness about
/// running them — it is the difference between a suite that is COMPILED on
/// every build and one that is RUN by accident. `dotnet test` is the ordinary
/// gate and must stay fast, offline and headless; these are the opt-in kind,
/// the same posture <c>verify-deploy.ps1</c> has for publishing. Run them with
/// <c>run-ui-tests.ps1</c>.</para>
/// </summary>
public sealed class UiFactAttribute : FactAttribute
{
    public UiFactAttribute() => Skip = WhySkipped;

    /// <summary>Why no window test runs now, or null when they do.</summary>
    internal static string? WhySkipped =>
        Environment.GetEnvironmentVariable("PLANTOIR_UI_TESTS") == "1" ? null
        : "UI test — set PLANTOIR_UI_TESTS=1 (or run run-ui-tests.ps1) to drive the real app.";
}

/// <summary>
/// A <see cref="UiFactAttribute"/> that may also find, part way, that this
/// computer cannot show what it is about (<c>Xunit.Skip.If</c>): reported as
/// skipped, with the reason, instead of failed (#769).
/// </summary>
public sealed class UiSkippableFactAttribute : SkippableFactAttribute
{
    public UiSkippableFactAttribute() => Skip = UiFactAttribute.WhySkipped;
}
