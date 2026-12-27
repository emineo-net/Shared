using System.Security.Cryptography;
using System.Text.Json;

namespace NetAi.LlmCore.Downloads;

/// <summary>Data folder of an app that may hold models: <c>Models\</c> and <c>settings.json</c> inside it.</summary>
public sealed record ModelAppPlace(string AppName, string DataDirectory);

/// <summary>A pinned model file found outside the app's own models folder.</summary>
/// <param name="Path">Full path of the file.</param>
/// <param name="AppName">App whose folder or settings led to it; null when only the store knew it.</param>
/// <param name="IsVerified">SHA-256 already checked and unchanged since; otherwise <see cref="SharedModelLocator.VerifyAsync" /> hashes it once.</param>
public sealed record SharedModel(string Path, string? AppName, bool IsVerified);

/// <summary>
///     Finds a pinned model (Inkling 2 Mini, Qwen3.5-4B, …) that is already on this PC, so an app or a portable copy
///     points to it instead of downloading it again. Looks in the data folders of the installed apps (<c>Models\</c>,
///     <c>ModelsDirectory</c> and <c>Model.FilePath</c> of their <c>settings.json</c>), in portable copies next to a
///     portable app, in its own settings and in <see cref="VerifiedModelStore" />. A file counts only with the pinned size;
///     its SHA-256 is checked once and remembered. Files are never copied, moved or deleted here.
/// </summary>
public sealed class SharedModelLocator
{
    /// <summary>At most this many neighbour folders of a portable copy are looked at (a drive root may hold many).</summary>
    internal const int MaxSiblingFolders = 64;

    private const string PortableMarkerFile = "portable.txt";
    private const string SettingsFileName = "settings.json";
    private const string ModelsFolderName = "Models";

    private static readonly JsonDocumentOptions JsonOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly string _ownDataDirectory;
    private readonly IReadOnlyList<ModelAppPlace> _places;

    public SharedModelLocator(IEnumerable<ModelAppPlace> places, VerifiedModelStore store, string ownDataDirectory)
    {
        _places = places.ToList();
        Store = store;
        _ownDataDirectory = ownDataDirectory;
    }

    public VerifiedModelStore Store { get; }

    /// <summary>Data folders of the installed desktop apps for this Windows user (the LetterLoom folder keeps its old name).</summary>
    public static IReadOnlyList<ModelAppPlace> InstalledApps { get; } =
    [
        new("MediaLoom", Path.Combine(LocalAppData, "MediaLoom")),
        new("LetterLoom", Path.Combine(LocalAppData, "NetAi.LetterLoom"))
    ];

    private static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>
    ///     Locator for one app: the installed apps, portable copies in neighbour folders (only when this one is portable),
    ///     then its own data folder.
    /// </summary>
    public static SharedModelLocator ForApp(string appName, string dataDirectory, bool portable)
    {
        var places = new List<ModelAppPlace>(InstalledApps);
        if (portable)
        {
            places.AddRange(PortableSiblings(dataDirectory));
        }

        places.Add(new ModelAppPlace(appName, dataDirectory));
        return new SharedModelLocator(places, VerifiedModelStore.ForApp(dataDirectory, portable), dataDirectory);
    }

    /// <summary>
    ///     Files with the pinned size of <paramref name="model" /> outside <paramref name="ownModelsDirectory" />, verified
    ///     ones first. The own folder is left out: the app finds its own file there anyway.
    /// </summary>
    public IReadOnlyList<SharedModel> Find(LlmDownload model, string ownModelsDirectory)
    {
        var found = new List<SharedModel>();
        foreach (var (path, appName) in Candidates(model))
        {
            if (found.Any(f => VerifiedModelStore.SamePath(f.Path, path)) ||
                VerifiedModelStore.SamePath(Path.GetDirectoryName(path) ?? "", ownModelsDirectory) ||
                SizeOf(path) != model.Size)
            {
                continue;
            }

            found.Add(new SharedModel(Path.GetFullPath(path), appName, Store.IsVerified(path, model.Sha256)));
        }

        return found.OrderByDescending(f => f.IsVerified).ToList();
    }

    /// <summary>
    ///     True when the file has the pinned size and SHA-256. The hash runs only when the store does not know the file
    ///     unchanged; a match is remembered.
    /// </summary>
    public async Task<bool> VerifyAsync(string path, LlmDownload model, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (SizeOf(path) != model.Size)
        {
            return false;
        }

        if (Store.IsVerified(path, model.Sha256))
        {
            progress?.Report(100);
            return true;
        }

        var hash = await HashAsync(path, model.Size, progress, ct).ConfigureAwait(false);
        if (!string.Equals(hash, model.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        Store.Remember(path, hash);
        return true;
    }

    /// <summary>
    ///     Other apps whose <c>settings.json</c> uses this file as their model (the own app is left out). A model in this
    ///     list must not be deleted or moved.
    /// </summary>
    public IReadOnlyList<string> UsersOf(string modelPath)
    {
        return _places
            .Where(p => !VerifiedModelStore.SamePath(p.DataDirectory, _ownDataDirectory))
            .Where(p => ReadSettings(p.DataDirectory).ModelFile is { } file && VerifiedModelStore.SamePath(file, modelPath))
            .Select(p => p.AppName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private IEnumerable<(string Path, string? AppName)> Candidates(LlmDownload model)
    {
        foreach (var place in _places)
        {
            yield return (Path.Combine(place.DataDirectory, ModelsFolderName, model.FileName), place.AppName);

            var settings = ReadSettings(place.DataDirectory);
            if (!string.IsNullOrWhiteSpace(settings.ModelsDirectory))
            {
                yield return (Path.Combine(settings.ModelsDirectory, model.FileName), place.AppName);
            }

            // Any name: the user may have picked a renamed copy; size and hash decide
            if (!string.IsNullOrWhiteSpace(settings.ModelFile))
            {
                yield return (settings.ModelFile, place.AppName);
            }
        }

        foreach (var known in Store.KnownPaths())
        {
            yield return (known, null);
        }
    }

    /// <summary>Folders next to a portable copy that are portable copies themselves (e.g. D:\Apps\MediaLoom beside D:\Apps\LetterLoom).</summary>
    internal static IEnumerable<ModelAppPlace> PortableSiblings(string dataDirectory)
    {
        var own = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory));
        var parent = Path.GetDirectoryName(own);
        if (parent is null)
        {
            return [];
        }

        try
        {
            return Directory.EnumerateDirectories(parent)
                .Take(MaxSiblingFolders)
                .Where(d => !VerifiedModelStore.SamePath(d, own) && File.Exists(Path.Combine(d, PortableMarkerFile)))
                .Select(d => new ModelAppPlace(Path.GetFileName(d), d))
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }
    }

    private static (string? ModelsDirectory, string? ModelFile) ReadSettings(string dataDirectory)
    {
        try
        {
            var file = Path.Combine(dataDirectory, SettingsFileName);
            if (!File.Exists(file))
            {
                return (null, null);
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(file), JsonOptions);
            var root = doc.RootElement;
            var modelsDir = root.TryGetProperty("ModelsDirectory", out var dir) && dir.ValueKind == JsonValueKind.String ? dir.GetString() : null;
            var modelFile = root.TryGetProperty("Model", out var model) && model.ValueKind == JsonValueKind.Object &&
                            model.TryGetProperty("FilePath", out var path) && path.ValueKind == JsonValueKind.String
                ? path.GetString()
                : null;
            return (modelsDir, modelFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return (null, null);
        }
    }

    private static long SizeOf(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? info.Length : -1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return -1;
        }
    }

    private static async Task<string> HashAsync(string path, long size, IProgress<double>? progress, CancellationToken ct)
    {
        const int bufferSize = 4 << 20;
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[bufferSize];
        long done = 0;
        var lastReport = DateTime.MinValue;
        int read;
        while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            sha.AppendData(buffer, 0, read);
            done += read;
            if (progress is not null && DateTime.UtcNow - lastReport > TimeSpan.FromMilliseconds(250))
            {
                progress.Report(size > 0 ? done * 100.0 / size : 0);
                lastReport = DateTime.UtcNow;
            }
        }

        progress?.Report(100);
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }
}
