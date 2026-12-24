using System;
using System.IO;

namespace Plantoir.Core.Models;

/// <summary>
/// The Licence Agreement step (#1018; Russell, 2026-12-23, rulings 116 and
/// 127): a Windows teacher who has not agreed to Microsoft's terms for the one
/// file of theirs Plantoir carries is asked before Plantoir opens anything,
/// and once they agree is never asked again on that Windows account. The
/// installer's own page asks at an install run by hand and leaves the same
/// record (<c>installer.iss</c>, <c>CurStepChanged</c>); this is for the
/// teacher it could not ask: the portable copy, and an update that installed
/// itself. The words, the record and the cases are
/// <c>contracts/toolchain.json</c> → <c>windowsNodeVcRuntime.agreeing</c>.
/// </summary>
public static class LicenceAgreement
{
    // ---- The words ---------------------------------------------------------

    public const string Title = "Licence Agreement";

    public const string Introduction =
        "Please read the following Licence Agreement. You must accept the terms of this agreement before using Plantoir.";

    public const string TermsHeading = "Microsoft Visual C++ runtime";

    /// <summary>The installer page's own paragraph (<c>installer-licence.txt</c>), word for word.</summary>
    public const string Terms =
        "Plantoir includes vcruntime140.dll, a file of the Microsoft Visual C++ runtime, so that its website builder works on a computer that does not have it. " +
        "Microsoft licenses that file; it is not sold. " +
        "The MIT License that covers Plantoir's own code does not apply to it. " +
        "You may use it only as part of Plantoir. " +
        "You may not copy it out of Plantoir to use it on its own, change it, or reverse engineer, decompile or disassemble it, except where the law allows it despite this limit. " +
        "Microsoft and its suppliers provide it \"as is\", without warranty of any kind.";

    public const string Accept = "I accept the agreement";
    public const string DoNotAccept = "I do not accept the agreement";
    public const string ContinueButton = "Continue";
    public const string QuitButton = "Quit Plantoir";

    // ---- The trail ---------------------------------------------------------

    public const string AgreedLine = "agreed to the Licence Agreement";
    public const string ClosedWithoutAgreeingLine = "closed at the Licence Agreement without agreeing";

    // ---- The record --------------------------------------------------------

    /// <summary>The record's file name, in Plantoir's own folder for this Windows account (<see cref="AppDataRoot"/>).</summary>
    public const string RecordName = "licence-agreed.txt";

    /// <summary>Which words were agreed to: what the record holds. Kept for whoever asks later; never compared.</summary>
    public const string TermsVersion = "2026-11-19";

    /// <summary>Whether this teacher has agreed, in the installer or here: the record is there and not empty.</summary>
    public static bool HasAgreed(string stateFolder)
    {
        try
        {
            var record = new FileInfo(Path.Combine(stateFolder, RecordName));
            return record.Exists && record.Length > 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Records that the teacher agreed. False when it could not be written:
    /// they have agreed all the same, so Plantoir opens, and asks once more
    /// the next time.
    /// </summary>
    public static bool RecordAgreement(string stateFolder)
    {
        try
        {
            Directory.CreateDirectory(stateFolder);
            File.WriteAllText(Path.Combine(stateFolder, RecordName), TermsVersion);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    // ---- The rule ----------------------------------------------------------

    /// <summary>What Plantoir was started to do.</summary>
    public enum Opening
    {
        /// <summary>Its windows, for a teacher.</summary>
        Window,
        /// <summary>A deploy set for later: it runs whether or not the teacher has agreed yet, so students are not left waiting.</summary>
        ScheduledDeploy,
        /// <summary><c>plantoir-mcp</c>, started by an outside assistant: no window to ask in.</summary>
        AssistantServer,
        /// <summary>A picture staged for plantoir.app: no teacher.</summary>
        MarketingScene,
    }

    /// <summary>Whether to ask before anything opens. PURE.</summary>
    public static bool MustAsk(Opening opening, bool hasAgreed) => opening == Opening.Window && !hasAgreed;

    /// <summary>Whether Continue can be pressed: only while "I accept the agreement" is the choice. PURE.</summary>
    /// <param name="accepts">The teacher's choice; null while neither is made, as the step opens.</param>
    public static bool CanContinue(bool? accepts) => accepts == true;

    /// <summary>
    /// Whether Enter presses Continue: it is the default button while it can be
    /// pressed (drawing 40), and a button that has the focus keeps its own Enter,
    /// so Enter on Quit Plantoir quits. PURE.
    /// </summary>
    public static bool EnterPressesContinue(bool? accepts, bool aButtonHasTheFocus) => CanContinue(accepts) && !aButtonHasTheFocus;

    /// <summary>
    /// The step's smallest size, in EFFECTIVE pixels, never more than the work
    /// area holds: the presenter applies the display's scale itself (measured
    /// for #542, <c>MainWindow.ApplyMinimumSize</c>), and a minimum taller than
    /// the screen would push the buttons off it. PURE.
    /// </summary>
    /// <param name="workWidth">The work area's width in physical pixels, as Windows gives it.</param>
    /// <param name="workHeight">Its height, the same.</param>
    /// <param name="scale">The display's scale: 1.5 at 150%.</param>
    public static (int Width, int Height) MinimumSize(int workWidth, int workHeight, double scale) =>
        (Math.Min(420, (int)(workWidth / scale)), Math.Min(360, (int)(workHeight / scale)));
}
