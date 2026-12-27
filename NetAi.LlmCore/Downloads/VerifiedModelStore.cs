using System.Text.Json;

namespace NetAi.LlmCore.Downloads;

/// <summary>
///     Remembers model files on this PC: where they are and, once hashed, that their SHA-256 matched the pin. A file
///     counts as verified only while its size and last write time are unchanged, so a 10 GB hash runs once. The list also
///     serves as a place to look for models (<see cref="SharedModelLocator" />).
/// </summary>
/// <remarks>
///     Installed apps share one file under %LocalAppData%\NetAi.LlmCore. A portable copy writes only into its own folder
///     (no traces on a foreign PC) and reads the shared file as well.
/// </remarks>
public sealed class VerifiedModelStore
{
    public const string FileName = "verified-models.json";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly Lock _gate = new();
    private readonly IReadOnlyList<string> _readPaths;
    private readonly string _writePath;

    /// <param name="writePath">File this store writes to.</param>
    /// <param name="readOnlyPaths">Further files that are only read (e.g. the shared file for a portable copy).</param>
    public VerifiedModelStore(string writePath, params string[] readOnlyPaths)
    {
        _writePath = writePath;
        _readPaths = [writePath, .. readOnlyPaths.Where(p => !SamePath(p, writePath))];
    }

    /// <summary>%LocalAppData%\NetAi.LlmCore\verified-models.json, shared by the installed apps of this Windows user.</summary>
    public static string SharedPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetAi.LlmCore", FileName);

    /// <summary>Installed: the shared file. Portable: a file in the app folder, the shared one only read.</summary>
    public static VerifiedModelStore ForApp(string dataDirectory, bool portable)
    {
        return portable ? new VerifiedModelStore(Path.Combine(dataDirectory, FileName), SharedPath) : new VerifiedModelStore(SharedPath);
    }

    /// <summary>All model files this store knows that still exist.</summary>
    public IReadOnlyList<string> KnownPaths()
    {
        lock (_gate)
        {
            return _readPaths.SelectMany(Load)
                .Select(e => e.Path)
                .Where(File.Exists)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    /// <summary>True when the file was hashed with this SHA-256 and has not changed since.</summary>
    public bool IsVerified(string path, string sha256)
    {
        if (string.IsNullOrWhiteSpace(sha256) || Stamp(path) is not { } now)
        {
            return false;
        }

        lock (_gate)
        {
            return _readPaths.SelectMany(Load).Any(e =>
                SamePath(e.Path, path) && e.Size == now.Size && e.LastWriteUtcTicks == now.Ticks &&
                string.Equals(e.Sha256, sha256, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Records the file; with <paramref name="sha256" /> it counts as verified until it changes.</summary>
    public void Remember(string path, string? sha256)
    {
        if (Stamp(path) is not { } now)
        {
            return;
        }

        lock (_gate)
        {
            var entries = Load(_writePath).Where(e => !SamePath(e.Path, path) && File.Exists(e.Path)).ToList();
            entries.Add(new Entry
            {
                Path = Path.GetFullPath(path),
                Size = now.Size,
                LastWriteUtcTicks = now.Ticks,
                Sha256 = string.IsNullOrWhiteSpace(sha256) ? null : sha256.ToLowerInvariant()
            });
            Save(entries);
        }
    }

    private static (long Size, long Ticks)? Stamp(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? (info.Length, info.LastWriteTimeUtc.Ticks) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static List<Entry> Load(string file)
    {
        try
        {
            if (!File.Exists(file))
            {
                return [];
            }

            return JsonSerializer.Deserialize<StoreFile>(File.ReadAllText(file), Json)?.Models ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private void Save(List<Entry> entries)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_writePath)!);
            var temp = _writePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new StoreFile { Models = entries }, Json));
            File.Move(temp, _writePath, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Only a cache: next time the file is hashed again
        }
    }

    internal static bool SamePath(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private sealed class StoreFile
    {
        public List<Entry> Models { get; init; } = [];
    }

    private sealed class Entry
    {
        public string Path { get; init; } = "";
        public long Size { get; init; }
        public long LastWriteUtcTicks { get; init; }
        public string? Sha256 { get; init; }
    }
}
