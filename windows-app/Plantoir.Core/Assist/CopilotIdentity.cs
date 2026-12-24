using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Win32.SafeHandles;

namespace Plantoir.Core.Assist;

/// <summary>
/// Whether a <c>copilot</c> on this PC is GitHub's (#884;
/// <c>contracts/app-rules.json</c> → <c>outsideAgents.agents[copilot].identity.onWindows</c>).
/// Other makers have a program of that name too, and one of theirs would stop
/// at once on this door's arguments. It asks WHICH program it is, never
/// whether anybody is signed in to it (<c>neverProbedForSignIn</c>).
/// </summary>
/// <remarks>
/// <para>A <c>copilot.exe</c>: its Authenticode signature is valid
/// (<c>WinVerifyTrust</c>) and its signer's certificate names
/// <see cref="SignedOrganisation"/>. Never the issuer or the thumbprint, which
/// change from release to release (<c>notes/884-copilot.md</c>).</para>
///
/// <para>A <c>copilot.cmd</c> or <c>.bat</c> cannot be signed: it is GitHub's
/// when it is npm's shim for the <c>@github/copilot</c> package, which names
/// the program it starts (<see cref="NpmShimNames"/>).</para>
///
/// <para>A valid signature is read whole, so a program found to be GitHub's is
/// remembered by its path, length and time of writing, and an updated one is
/// read again. A refusal is not remembered: it can be a passing one (the file
/// being replaced).</para>
/// </remarks>
public static class CopilotIdentity
{
    /// <summary><c>identity.onWindows.signedOrganisation</c>.</summary>
    public const string SignedOrganisation = "GitHub, Inc.";

    /// <summary><c>identity.onWindows.npmShimNames</c>.</summary>
    public const string NpmShimNames = @"\@github\copilot\";

    /// <summary>No shim npm writes comes near this; anything longer is not one.</summary>
    private const long LongestShim = 64 * 1024;

    private const string OrganisationOid = "2.5.4.10";

    private static readonly object Gate = new();
    private static readonly HashSet<Mark> KnownAsGitHubs = new();

    /// <summary>One program as it was when it was looked at: an updated one has another.</summary>
    internal readonly record struct Mark(string Path, long Length, DateTime Written);

    /// <summary>The program's mark as it is now, or null when it cannot be read. Reads none of the program itself.</summary>
    internal static Mark? MarkOf(string path)
    {
        try
        {
            using SafeFileHandle file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return MarkOf(path, file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static Mark MarkOf(string path, SafeFileHandle file) =>
        new(path.ToUpperInvariant(), RandomAccess.GetLength(file), File.GetLastWriteTimeUtc(file));

    /// <summary>Whether the program at <paramref name="path"/> is GitHub's Copilot. False for anything that cannot be read.</summary>
    public static bool IsGitHubs(string path) =>
        OutsideDoor.IsBatch(path) ? IsNpmsShim(path) : IsSignedByGitHub(path);

    private static bool IsSignedByGitHub(string path)
    {
        try
        {
            // Held open over the whole question, so that the file whose
            // signature is checked is the one whose signer is read.
            using SafeFileHandle file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            Mark known = MarkOf(path, file);
            lock (Gate)
                if (KnownAsGitHubs.Contains(known)) return true;
            if (!IsSignedBy(path, SignedOrganisation)) return false;
            lock (Gate) KnownAsGitHubs.Add(known);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Whether the program at <paramref name="path"/> carries a valid signature whose signer is <paramref name="organisation"/>.</summary>
    internal static bool IsSignedBy(string path, string organisation)
    {
        if (!SignatureIsValid(path)) return false;
        try
        {
            // CreateFromSignedFile is the one call that reads a program's signer; X509CertificateLoader has none.
#pragma warning disable SYSLIB0057
            using X509Certificate signer = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            return OrganisationOf(signer.Subject) == organisation;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>The organisation (O) a certificate's subject names, or null: read as a distinguished name, since the name itself holds a comma.</summary>
    internal static string? OrganisationOf(string subject)
    {
        foreach (X500RelativeDistinguishedName part in new X500DistinguishedName(subject).EnumerateRelativeDistinguishedNames())
            if (!part.HasMultipleElements && part.GetSingleElementType().Value == OrganisationOid)
                return part.GetSingleElementValue();
        return null;
    }

    private static bool IsNpmsShim(string path)
    {
        try
        {
            if (new FileInfo(path).Length > LongestShim) return false;
            return ShimTextIsNpms(File.ReadAllText(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Whether a shim's text starts a program of the npm package <c>@github/copilot</c>.</summary>
    internal static bool ShimTextIsNpms(string text) =>
        text.Replace('/', '\\').Contains(NpmShimNames, StringComparison.OrdinalIgnoreCase);

    // ---- Windows' own check of a signature ----------------------------------

    /// <summary>What Get-AuthenticodeSignature calls Valid: signed, unchanged since, by a maker this PC trusts. No window.
    /// No question about a certificate taken back. Windows may still fetch a root
    /// or intermediate certificate this PC lacks, as it does for any program;
    /// Plantoir itself contacts nobody. WTD_CACHE_ONLY_URL_RETRIEVAL (0x1000) is
    /// left out on purpose: with it, a PC that has never held the root of
    /// Microsoft's signing service would read GitHub's own Copilot as not valid
    /// and not offer it.</summary>
    private static bool SignatureIsValid(string path)
    {
        IntPtr name = Marshal.StringToCoTaskMemUni(path);
        IntPtr file = Marshal.AllocCoTaskMem(Marshal.SizeOf<TrustFile>());
        try
        {
            Marshal.StructureToPtr(new TrustFile { Size = (uint)Marshal.SizeOf<TrustFile>(), Path = name }, file, fDeleteOld: false);
            var data = new TrustData
            {
                Size = (uint)Marshal.SizeOf<TrustData>(),
                Interface = NoInterface,
                Revocation = NoRevocation,
                Choice = ChoiceIsAFile,
                File = file,
                StateAction = StateVerify,
                Flags = VerifyFlags,
            };
            Guid action = GenericVerify;
            int answer = WinVerifyTrust(NoWindow, ref action, ref data);
            data.StateAction = StateClose;
            _ = WinVerifyTrust(NoWindow, ref action, ref data);
            return answer == 0;
        }
        finally
        {
            Marshal.FreeCoTaskMem(file);
            Marshal.FreeCoTaskMem(name);
        }
    }

    private static readonly IntPtr NoWindow = new(-1);
    private static readonly Guid GenericVerify = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
    private const uint NoInterface = 2, NoRevocation = 0, ChoiceIsAFile = 1, StateVerify = 1, StateClose = 2;

    /// <summary>WTD_REVOCATION_CHECK_NONE alone (see <see cref="SignatureIsValid"/>).</summary>
    internal const uint VerifyFlags = 0x10;

    /// <summary>WINTRUST_FILE_INFO.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct TrustFile
    {
        public uint Size;
        public IntPtr Path;
        public IntPtr Handle;
        public IntPtr KnownSubject;
    }

    /// <summary>WINTRUST_DATA.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint Interface;
        public uint Revocation;
        public uint Choice;
        public IntPtr File;
        public uint StateAction;
        public IntPtr StateData;
        public IntPtr UrlReference;
        public uint Flags;
        public uint Context;
        public IntPtr SignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
}
