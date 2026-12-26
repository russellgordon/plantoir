using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models.SetUp;

/// <summary>What fetching the maker's set-up gave: its bytes, or why it was refused.</summary>
public sealed record SetUpFetched(byte[]? Script, string Refusal)
{
    public static SetUpFetched Of(byte[] script) => new(script, "");
    public static SetUpFetched Refused(string why) => new(null, why);
}

/// <summary>How the download of a maker's archive ended.</summary>
/// <param name="Refusal">Why it is not there, or empty when it is.</param>
/// <param name="TookTooLong">It was still coming when the longest time was up.</param>
public readonly record struct SetUpDownload(string Refusal = "", bool TookTooLong = false);

/// <summary>One program to run with no window: its whole environment, and nothing inherited.</summary>
public sealed record SetUpCommand(string Program, IReadOnlyList<string> Arguments,
                                  IReadOnlyDictionary<string, string> Environment, string WorkingFolder);

/// <summary>How a program that was run ended.</summary>
public enum SetUpRunEnding
{
    Exited,
    TimedOut,
    CouldNotStart,
}

/// <summary>How a program ended, with its exit code when it ended by itself.</summary>
public readonly record struct SetUpExit(SetUpRunEnding Ending, int Code = 0);

/// <summary>
/// What a set-up reaches outside its own folders, gathered so a test can stand
/// in for every piece of it. The app always uses <see cref="LiveSetUpWorld"/>.
/// </summary>
public interface ISetUpWorld
{
    /// <summary>Whether <paramref name="host"/> answers at all.</summary>
    Task<bool> AnswersAsync(string host, CancellationToken stop);

    /// <summary>The maker's set-up, fetched through <paramref name="allowedAddresses"/> only.</summary>
    Task<SetUpFetched> FetchAsync(Uri address, IReadOnlyList<string> allowedAddresses, CancellationToken stop);

    /// <summary>
    /// The maker's archive, fetched as <see cref="FetchAsync"/> does and written
    /// to <paramref name="toFile"/>. A stop is thrown; <paramref name="longest"/>
    /// is an end like any other.
    /// </summary>
    Task<SetUpDownload> DownloadAsync(Uri address, IReadOnlyList<string> allowedAddresses, string toFile, TimeSpan longest, CancellationToken stop);

    /// <summary>
    /// Runs it with no window and waits until it and everything it started are
    /// gone. <paramref name="stop"/> ends them all at once; a stop is an end
    /// like any other, never thrown.
    /// </summary>
    Task<SetUpExit> RunAsync(SetUpCommand command, TimeSpan longest, CancellationToken stop);

    /// <summary>Whether the program is signed by <paramref name="organisation"/> and unchanged since.</summary>
    bool IsSignedBy(string program, string organisation);

    /// <summary>The teacher's own search path as it is written, or null when there is none.</summary>
    string? ReadUserPath();

    /// <summary>Writes it back; null takes it away.</summary>
    void WriteUserPath(string? value);
}

/// <summary>The real network, programs, signatures and search path.</summary>
public sealed class LiveSetUpWorld : ISetUpWorld
{
    /// <summary>Far more than any of the makers' set-ups, each under 100 KB (2026-12-25).</summary>
    private const int LargestSetUp = 2_000_000;

    /// <summary>Far more than GitHub's, 164 MB at the most (2026-12-25).</summary>
    private const long LargestArchive = 1_000_000_000;

    private const int MostRedirects = 10;

    private static readonly TimeSpan LongestAnswer = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan LongestFetch = TimeSpan.FromSeconds(60);

    private readonly HttpMessageInvoker _network;

    public LiveSetUpWorld() : this(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.All,
        // A school's proxy may ask who the teacher is, as it does of a browser.
        DefaultProxyCredentials = CredentialCache.DefaultCredentials,
    })
    {
    }

    /// <summary>For a test: answers of its own in place of the network.</summary>
    internal LiveSetUpWorld(HttpMessageHandler answers) => _network = new HttpMessageInvoker(answers);

    // ---- The network ----------------------------------------------------------

    /// <summary>ANY answer counts (a 403 at the root is still one); only a failure to connect does not.</summary>
    public async Task<bool> AnswersAsync(string host, CancellationToken stop)
    {
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(stop);
        bound.CancelAfter(LongestAnswer);
        try
        {
            using HttpRequestMessage request = Asking(HttpMethod.Head, new Uri($"https://{host}/"));
            using HttpResponseMessage answer = await _network.SendAsync(request, bound.Token).ConfigureAwait(false);
            return true;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            return false;
        }
    }

    public async Task<SetUpFetched> FetchAsync(Uri address, IReadOnlyList<string> allowedAddresses, CancellationToken stop)
    {
        using var whole = new MemoryStream();
        SetUpDownload fetched = await CopyAsync(address, allowedAddresses, () => whole, LargestSetUp, LongestFetch, stop).ConfigureAwait(false);
        return fetched.Refusal.Length == 0 ? SetUpFetched.Of(whole.ToArray()) : SetUpFetched.Refused(fetched.Refusal);
    }

    public Task<SetUpDownload> DownloadAsync(Uri address, IReadOnlyList<string> allowedAddresses, string toFile, TimeSpan longest, CancellationToken stop) =>
        CopyAsync(address, allowedAddresses, () => new FileStream(toFile, FileMode.CreateNew, FileAccess.Write, FileShare.None), LargestArchive, longest, stop);

    /// <summary>
    /// Follows the maker's redirects and copies the answer, whole or not at all.
    /// <paramref name="opens"/> is asked only once there is an answer to copy.
    /// </summary>
    private async Task<SetUpDownload> CopyAsync(Uri address, IReadOnlyList<string> allowedAddresses, Func<Stream> opens, long largest,
                                                TimeSpan longest, CancellationToken stop)
    {
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(stop);
        bound.CancelAfter(longest);
        try
        {
            Uri next = address;
            for (int asked = 0; asked <= MostRedirects; asked++)
            {
                if (!StaysWithTheMaker(next, allowedAddresses)) return new SetUpDownload("answered from another host");
                using HttpRequestMessage request = Asking(HttpMethod.Get, next);
                using HttpResponseMessage answer = await _network.SendAsync(request, bound.Token).ConfigureAwait(false);
                if (answer.StatusCode is HttpStatusCode.Moved or HttpStatusCode.Found or HttpStatusCode.SeeOther
                        or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect
                    && answer.Headers.Location is { } location)
                {
                    next = new Uri(next, location);
                    continue;
                }
                if (answer.StatusCode != HttpStatusCode.OK) return new SetUpDownload($"answer {(int)answer.StatusCode}");
                await using Stream into = opens();
                return await FitsAsync(answer.Content, into, largest, bound.Token).ConfigureAwait(false)
                    ? new SetUpDownload() : new SetUpDownload("not a set-up");
            }
            return new SetUpDownload("the download failed");
        }
        catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException)
        {
            return new SetUpDownload("the download failed");
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            return new SetUpDownload("the download failed", TookTooLong: true);
        }
    }

    /// <summary>
    /// Whether an address is one the recipe names: HTTPS, and starting with an
    /// allowed address down to its path. <see cref="Uri"/> has already resolved
    /// any dot segments, so it is compared as the address it really names.
    /// </summary>
    internal static bool StaysWithTheMaker(Uri address, IReadOnlyList<string> allowedAddresses) =>
        address.IsAbsoluteUri && address.Scheme == Uri.UriSchemeHttps
        && allowedAddresses.Any(allowed => address.AbsoluteUri.StartsWith(allowed, StringComparison.Ordinal));

    private static HttpRequestMessage Asking(HttpMethod method, Uri address)
    {
        var request = new HttpRequestMessage(method, address);
        request.Headers.UserAgent.ParseAdd("Plantoir");
        return request;
    }

    /// <summary>Copies the whole answer; false when it is empty, or larger than <paramref name="largest"/>.</summary>
    private static async Task<bool> FitsAsync(HttpContent content, Stream into, long largest, CancellationToken stop)
    {
        await using Stream stream = await content.ReadAsStreamAsync(stop).ConfigureAwait(false);
        byte[] part = new byte[64 * 1024];
        long copied = 0;
        int read;
        while ((read = await stream.ReadAsync(part, stop).ConfigureAwait(false)) > 0)
        {
            copied += read;
            if (copied > largest) return false;
            await into.WriteAsync(part.AsMemory(0, read), stop).ConfigureAwait(false);
        }
        return copied > 0;
    }

    // ---- A program with no window ---------------------------------------------

    /// <summary>
    /// It has a console with no window rather than none at all: a program it
    /// starts would otherwise open one on the teacher's screen. Its input is
    /// empty, so nothing it asks is waited on, and what it says is thrown away.
    /// Every program it starts is held with it (<see cref="LauncherTree"/>): a
    /// line is sent to its input only once it is held, for a command that must
    /// start nothing before then (<see cref="SetUpRunner"/>'s does).
    /// </summary>
    public async Task<SetUpExit> RunAsync(SetUpCommand command, TimeSpan longest, CancellationToken stop)
    {
        var info = new ProcessStartInfo
        {
            FileName = command.Program,
            WorkingDirectory = command.WorkingFolder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in command.Arguments) info.ArgumentList.Add(argument);
        info.Environment.Clear();
        foreach (var (name, value) in command.Environment) info.Environment[name] = value;

        using var process = new Process { StartInfo = info };
        try
        {
            using var tree = new LauncherTree();
            if (!process.Start()) return new SetUpExit(SetUpRunEnding.CouldNotStart);
            if (!tree.Hold(process.SafeHandle))
            {
                process.Kill(entireProcessTree: true);
                return new SetUpExit(SetUpRunEnding.CouldNotStart);
            }
            Task said = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, CancellationToken.None);
            Task saidWrong = process.StandardError.BaseStream.CopyToAsync(Stream.Null, CancellationToken.None);
            using var limit = new CancellationTokenSource(longest);
            using CancellationTokenRegistration whenStopped = stop.Register(tree.End);
            using CancellationTokenRegistration whenTooLong = limit.Token.Register(tree.End);
            try
            {
                process.StandardInput.WriteLine();
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // It has ended already, and its exit code says how.
            }
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            bool wasTooLong = limit.IsCancellationRequested;
            int code = process.ExitCode;
            // A download it left working must not outlive it.
            tree.EndAndWait();
            try { await Task.WhenAll(said, saidWrong).ConfigureAwait(false); }
            catch (IOException) { }
            return wasTooLong ? new SetUpExit(SetUpRunEnding.TimedOut) : new SetUpExit(SetUpRunEnding.Exited, code);
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            return new SetUpExit(SetUpRunEnding.CouldNotStart);
        }
    }

    // ---- Whose program it is --------------------------------------------------

    /// <summary>The door's own check of a signature, which reads the whole program.</summary>
    public bool IsSignedBy(string program, string organisation) => CopilotIdentity.IsSignedBy(program, organisation);

    // ---- The teacher's own search path ----------------------------------------

    private const string AccountEnvironment = "Environment";
    private const string PathValue = "Path";

    public string? ReadUserPath()
    {
#pragma warning disable CA1416 // Plantoir.Core runs on Windows only.
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(AccountEnvironment);
        return key?.GetValue(PathValue, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
#pragma warning restore CA1416
    }

    /// <summary>
    /// Written as the kind of value it was, which
    /// <see cref="Environment.SetEnvironmentVariable(string, string, EnvironmentVariableTarget)"/>
    /// does not keep: a <c>%NAME%</c> in the rest of it would stop being read as one.
    /// </summary>
    public void WriteUserPath(string? value)
    {
#pragma warning disable CA1416
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(AccountEnvironment))
        {
            if (value is null)
            {
                key.DeleteValue(PathValue, throwOnMissingValue: false);
            }
            else
            {
                RegistryValueKind kind = key.GetValue(PathValue) is null ? RegistryValueKind.ExpandString : key.GetValueKind(PathValue);
                key.SetValue(PathValue, value, kind);
            }
        }
#pragma warning restore CA1416
        // So that a window opened from now on has it, as Windows' own settings do.
        SendMessageTimeoutW(EveryWindow, SettingChanged, 0, AccountEnvironment, AbortIfHung, 1000, out _);
    }

    private static readonly nint EveryWindow = 0xffff;
    private const uint SettingChanged = 0x001A;
    private const uint AbortIfHung = 0x0002;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint SendMessageTimeoutW(nint window, uint message, nint wide, string about, uint flags, uint milliseconds, out nint answer);
}
