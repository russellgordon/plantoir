namespace Plantoir.UiTests;

/// <summary>
/// A disk really filled, with one file of the test's own, until disposed: for
/// a virtual machine only, since whatever else runs finds the disk full too.
/// How much is free is never asked: Windows can say far less than a write is
/// then given (measured in VM B, 2026-12-25: 112 GB said, 213 GB given), and
/// the write that was to fail succeeds. The file grows until Windows refuses.
/// It is never written to, only made longer, and Windows deletes it when it is
/// closed, also when the test is stopped.
/// </summary>
internal sealed class FullDisk : IDisposable
{
    private readonly FileStream _filler;

    /// <param name="folder">Where the file goes, on the disk to fill.</param>
    /// <param name="roomLeft">The bytes given back once the disk is full.</param>
    public FullDisk(string folder, long roomLeft)
    {
        _filler = new FileStream(Path.Combine(folder, "filler.bin"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Delete, 1, FileOptions.DeleteOnClose);
        for (long more = 64L << 30; more >= 64 << 10;)
        {
            try { _filler.SetLength(_filler.Length + more); }
            catch (IOException) { more /= 4; }   // refused: the rest is less than this
        }
        _filler.SetLength(Math.Max(0, _filler.Length - roomLeft));
    }

    /// <summary>There is room again.</summary>
    public void Dispose() => _filler.Dispose();
}
