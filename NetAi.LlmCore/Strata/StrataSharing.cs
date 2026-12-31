using System.Text.Json;

namespace NetAi.LlmCore.Strata;

/// <summary>What a Strata server says about itself at <c>/health</c>.</summary>
public sealed record StrataHealth(bool IsInkling, long Context, bool Images);

public enum StrataShare
{
    /// <summary>The running server is used from now on.</summary>
    Shared,

    /// <summary>Another app uses the running server, and it does not fit: it must not be stopped.</summary>
    InUse,

    /// <summary>No app uses what runs there, and it does not fit.</summary>
    NotUsable
}

/// <summary>
///     One Strata server for all apps on this PC (they use the same port and model). Every app that uses the server holds
///     a file open; Windows closes and deletes it with the process, also after a crash. The last user stops the server, and
///     only one that an app has started. Starting and stopping happen one app at a time.
/// </summary>
/// <param name="port">Port of the Strata server.</param>
/// <param name="directory">Folder the apps share; null = in the temporary folder of the user.</param>
public sealed class StrataSharing(int port, string? directory = null)
{
    private const int MinContext = 32_000;
    private static readonly TimeSpan ReleaseWait = TimeSpan.FromSeconds(2);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };

    private readonly string _directory = directory ?? Path.Combine(Path.GetTempPath(), "NetAi.LlmCore", "strata");
    private readonly string _name = $"{Environment.ProcessId}-{Guid.NewGuid():N}.user";
    private readonly object _sync = new();
    private FileStream? _use;

    /// <summary>This app started the server and has not written <see cref="StartedFile" /> yet, or it is the one in there.</summary>
    private bool _launched;

    /// <summary>This app holds the turn (<see cref="EnterAsync" />).</summary>
    private volatile bool _entered;

    /// <summary>Start time of the server an app of this PC started: a server with another one belongs to somebody else.</summary>
    private string StartedFile => Path.Combine(_directory, "started.txt");

    /// <summary>
    ///     Waits until no other app starts or stops the server (a start can take minutes). Null when
    ///     <paramref name="abort" /> or the deadline came first.
    /// </summary>
    public async Task<IDisposable?> EnterAsync(DateTime deadlineUtc, Func<bool> abort)
    {
        while (!abort())
        {
            if (TryEnter() is { } turn)
            {
                _entered = true;
                return turn;
            }

            if (DateTime.UtcNow >= deadlineUtc)
            {
                return null;
            }

            await Task.Delay(500);
        }

        return null;
    }

    /// <summary>Uses the server on the port when it fits. A busy server can take a while to answer.</summary>
    public async Task<StrataShare> TryShareAsync(bool needsImages, Func<bool> abort)
    {
        var others = IsUsedByOthers();
        StrataHealth? health = null;
        for (var i = 0; health is null && i < (others ? 10 : 2) && !abort(); i++)
        {
            if (i > 0)
            {
                await Task.Delay(1500);
            }

            health = await ReadHealthAsync();
        }

        if (health is { IsInkling: true } && (health.Images || !needsImages) && health.Context is 0 or >= MinContext)
        {
            Use();
            return StrataShare.Shared;
        }

        return others ? StrataShare.InUse : StrataShare.NotUsable;
    }

    /// <summary>Before this app starts the server.</summary>
    public void Launching()
    {
        TryDelete(StartedFile);
        _launched = true;
        Use();
    }

    /// <summary>The server this app started is up.</summary>
    public void Launched()
    {
        if (ReadStart() is not { } start)
        {
            return;
        }

        try
        {
            File.WriteAllText(StartedFile, start);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Without the file other apps leave the server alone; this one still stops it
        }
    }

    /// <summary>
    ///     This app no longer uses the server; <paramref name="stop" /> runs when no other app does and an app started it.
    ///     Also stops a server left over from a crashed app.
    /// </summary>
    public void Release(Action stop)
    {
        lock (_sync)
        {
            if (_use is null && !_launched && !File.Exists(StartedFile))
            {
                return;
            }

            var ownTurn = _entered;
            var turn = ownTurn ? null : TryEnter(ReleaseWait);
            try
            {
                _use?.Dispose();
                _use = null;
                var launched = _launched;
                _launched = false;
                if ((turn is null && !ownTurn) || IsUsedByOthers())
                {
                    return; // an app that starts or uses it right now stops it later
                }

                var known = ReadStartedFile();
                var running = ReadStart();
                if (known is null || running is null ? launched : known == running)
                {
                    stop();
                }

                TryDelete(StartedFile);
            }
            finally
            {
                turn?.Dispose();
            }
        }
    }

    /// <summary>Another running app uses the server. Files left from a power failure are removed.</summary>
    public bool IsUsedByOthers()
    {
        if (!Directory.Exists(_directory))
        {
            return false;
        }

        var used = false;
        foreach (var file in Directory.GetFiles(_directory, "*.user").Where(f => Path.GetFileName(f) != _name))
        {
            used |= !TryDelete(file); // a file in use cannot be deleted
        }

        return used;
    }

    private void Use()
    {
        lock (_sync)
        {
            try
            {
                Directory.CreateDirectory(_directory);
                _use ??= new FileStream(Path.Combine(_directory, _name), FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1,
                    FileOptions.DeleteOnClose);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Temporary folder not writable: works as if this were the only app
            }
        }
    }

    private Turn? TryEnter(TimeSpan wait)
    {
        var deadline = DateTime.UtcNow + wait;
        while (true)
        {
            if (TryEnter() is { } turn)
            {
                return turn;
            }

            if (DateTime.UtcNow >= deadline)
            {
                return null;
            }

            Thread.Sleep(100);
        }
    }

    /// <summary>Null when another app has the turn.</summary>
    private Turn? TryEnter()
    {
        const int sharingViolation = 32;
        try
        {
            Directory.CreateDirectory(_directory);
            return new Turn(this, new FileStream(Path.Combine(_directory, "turn.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
        }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) == sharingViolation)
        {
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new Turn(this, null); // temporary folder not writable: the model must start all the same
        }
    }

    private sealed class Turn(StrataSharing owner, FileStream? file) : IDisposable
    {
        public void Dispose()
        {
            owner._entered = false;
            file?.Dispose();
        }
    }

    private static bool TryDelete(string file)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private string? ReadStartedFile()
    {
        try
        {
            return File.Exists(StartedFile) ? File.ReadAllText(StartedFile) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task<StrataHealth?> ReadHealthAsync()
    {
        try
        {
            using var doc = JsonDocument.Parse(await Http.GetStringAsync($"http://127.0.0.1:{port}/health"));
            var root = doc.RootElement;
            string Text(string name) => root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString()! : "";
            return new StrataHealth(
                (Text("family") + Text("model")).Contains("inkling", StringComparison.OrdinalIgnoreCase),
                root.TryGetProperty("max_context", out var context) && context.TryGetInt64(out var tokens) ? tokens : 0,
                root.TryGetProperty("images", out var images) && images.ValueKind == JsonValueKind.True);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Start time of the running server ("created" of its model); null when none answers.</summary>
    private string? ReadStart()
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/v1/models");
            using var response = Http.Send(request);
            using var doc = JsonDocument.Parse(response.Content.ReadAsStream());
            return doc.RootElement.GetProperty("data")[0].GetProperty("created").GetInt64().ToString();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException
                                       or KeyNotFoundException or IndexOutOfRangeException or FormatException or IOException)
        {
            return null;
        }
    }
}
