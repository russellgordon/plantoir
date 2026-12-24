using System.Security.Cryptography;

namespace Plantoir.Core.SharedMedia;

/// <summary>
/// The store's file steps on Windows (#912 W4): the mac's
/// <c>SharedMediaStore.checksum</c>, <c>flushToDisk</c>,
/// <c>moveRefusingAnExistingName</c> and the copy half of <c>keep</c> with
/// <c>SharedMediaFiles.copy</c>, with only what NTFS has.
/// <list type="bullet">
/// <item>A copy is made under a NEW temporary name <c>.incoming-&lt;uuid&gt;</c> in the
/// destination folder, by streaming the bytes (never <c>File.Copy</c>, which carries
/// the source's attributes and its alternate data streams, the twin of the mac's
/// extended attributes), re-hashed, flushed to disk, then renamed to its final name,
/// replacing whatever is there, as the mac's <c>keep</c> does with <c>renameat</c>: a
/// damaged kept file is mended, and two backups keeping the same new picture both
/// succeed. Only a small backup's finished zip (W5) is renamed refusing an existing
/// name (<c>MoveRefusingAnExistingName</c>, the mac's <c>RENAME_EXCL</c>).</item>
/// <item>The copy never carries the read-only attribute, whatever its source carried
/// (785b-5b0: a kept copy is an ordinary file, as a whole zip's restore leaves one).
/// A reference course's own lock on Windows is a deny entry
/// (<c>Models/ReferenceLock.cs</c>), which a new file never inherits from its
/// source either.</item>
/// <item>Every temporary file it makes is removed after a failure, and is removable
/// if a crash leaves it.</item>
/// </list>
/// Paths reach the system as .NET passes them, which accepts paths past 259
/// characters on its own.
/// </summary>
public static class SharedMediaFiles
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The start of the temporary name a copy arrives under.</summary>
    public const string IncomingPrefix = ".incoming-";

    private const int ReadSize = 1024 * 1024;

    private const int ErrorFileExists = 80;

    private const int ErrorAlreadyExists = 183;

    // ---- Functions -----------------------------------------------------------------

    /// <summary>
    /// The SHA-256 of a file as 64 lower-case hex digits, read a megabyte at a time;
    /// null when it cannot be read.
    /// </summary>
    public static string? Checksum(string path) => Checksum(path, out _);

    /// <param name="stoppedBy">Why it could not be read; null when it was.</param>
    private static string? Checksum(string path, out Exception? stoppedBy)
    {
        stoppedBy = null;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                                              ReadSize, FileOptions.SequentialScan);
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[ReadSize];
            while (true)
            {
                int count = stream.Read(buffer, 0, buffer.Length);
                if (count == 0)
                {
                    break;
                }
                hasher.AppendData(buffer, 0, count);
            }
            return Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            stoppedBy = error;
            return null;
        }
    }

    /// <summary>
    /// <see cref="Checksum(string)"/>, asked again for a moment while another program
    /// holds the file (#1043, <see cref="Plantoir.Core.Models.HeldFiles.Pauses"/>):
    /// one that reading met, or one open without letting it be deleted.
    /// </summary>
    public static string? ChecksumWaitingForAHold(string path)
    {
        for (int attempt = 0; ; attempt++)
        {
            string? checksum = Checksum(path, out Exception? stoppedBy);
            if (stoppedBy is null) return checksum;
            bool isHeld = Plantoir.Core.Models.HeldFiles.IsSharingViolation(stoppedBy) || Plantoir.Core.Models.HeldFiles.IsHeld(path);
            if (!isHeld || !Plantoir.Core.Models.HeldFiles.WaitBeforeTryingAgain(attempt)) return checksum;
        }
    }

    /// <summary>
    /// Copies <paramref name="sourcePath"/> into <paramref name="folder"/> as
    /// <paramref name="finalName"/>: under a new <c>.incoming-&lt;uuid&gt;</c> name first
    /// (<paramref name="copied"/> is told its path, a test's and the writer's hook),
    /// re-hashed, flushed, then renamed over whatever is under the final name. False, with nothing
    /// left behind, when the copy's checksum is not <paramref name="expectedChecksum"/>
    /// (the caller reads the source again to say which went wrong, as the mac's
    /// <c>keep</c> does). Throws the system's own error when a step fails; the
    /// temporary file is removed either way, unless
    /// <paramref name="removingTheTemporaryAfterAFailure"/> is false (a small backup's
    /// <c>TidiesUpAfterAFailure</c> hook, which makes a failure behave like a crash).
    /// </summary>
    public static bool KeepCopy(string sourcePath, string folder, string finalName, string expectedChecksum,
                                Action<string>? copied = null, bool removingTheTemporaryAfterAFailure = true)
    {
        string temporary = Path.Combine(folder, IncomingPrefix + Guid.NewGuid().ToString("D"));
        try
        {
            CopyBytes(sourcePath, temporary);
            copied?.Invoke(temporary);
            if (!string.Equals(Checksum(temporary), expectedChecksum, StringComparison.Ordinal))
            {
                if (removingTheTemporaryAfterAFailure)
                {
                    Remove(temporary);
                }
                return false;
            }
            FlushToDisk(temporary);
            MoveReplacingAnExistingName(temporary, Path.Combine(folder, finalName));
            return true;
        }
        catch
        {
            if (removingTheTemporaryAfterAFailure)
            {
                Remove(temporary);
            }
            throw;
        }
    }

    /// <summary>
    /// Renames <paramref name="source"/> to <paramref name="destination"/>, refusing a
    /// name that is there (a move without overwrite, which the system refuses as a
    /// whole): <c>NameAlreadyTaken</c> naming the destination's file name, both files
    /// left as they were. Any other failure is the system's own error.
    /// </summary>
    public static void MoveRefusingAnExistingName(string source, string destination)
    {
        try
        {
            Plantoir.Core.Models.HeldFiles.WhileHeld(() => File.Move(source, destination, overwrite: false), source);
        }
        catch (IOException error) when ((error.HResult & 0xFFFF) is ErrorFileExists or ErrorAlreadyExists)
        {
            throw SharedMediaProblem.NameAlreadyTaken(Path.GetFileName(destination));
        }
    }

    /// <summary>
    /// Renames <paramref name="source"/> to <paramref name="destination"/>, replacing a
    /// file that is there (<c>MoveFileEx</c> with <c>MOVEFILE_REPLACE_EXISTING</c>), as the
    /// mac's <c>SharedMediaFiles.rename</c> (<c>renameat</c>) does for a kept file. Asked
    /// again while another program holds either (#1037); then the system's own error.
    /// </summary>
    public static void MoveReplacingAnExistingName(string source, string destination)
    {
        Plantoir.Core.Models.HeldFiles.WhileHeld(() => File.Move(source, destination, overwrite: true), source, destination);
    }

    /// <summary>Asks the system to write a file's bytes to the disk (<c>FlushFileBuffers</c>).</summary>
    public static void FlushToDisk(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        stream.Flush(flushToDisk: true);
    }

    /// <summary>Removes a file this store made, saying nothing when it is already gone or cannot be.</summary>
    public static void Remove(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The source's bytes into a NEW file, streamed; the new file carries none of the source's attributes (a restore's copy too, W6).</summary>
    internal static void CopyBytes(string sourcePath, string destinationPath)
    {
        using var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                                          ReadSize, FileOptions.SequentialScan);
        using var destination = new FileStream(destinationPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                                               ReadSize);
        source.CopyTo(destination, ReadSize);
    }
}
