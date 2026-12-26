namespace NetAi.LlmCore.Llama;

/// <summary>Image projector (mmproj) of a llama.cpp vision model, next to the model file.</summary>
public static class LlamaProjector
{
    /// <summary>
    ///     The "*mmproj*.gguf" in the model's folder that belongs to it: the one whose name (without "mmproj") shares the
    ///     longest start with the model's name, e.g. "mmproj-Qwen3.5-4B-Q8_0.gguf" for "Qwen3.5-4B-Q4_K_M.gguf". Null when
    ///     none fits; a projector of another model would make llama-server fail.
    /// </summary>
    public static string? Find(string modelPath)
    {
        try
        {
            var dir = Path.GetDirectoryName(modelPath);
            return dir is null || !Directory.Exists(dir) ? null : Pick(Path.GetFileName(modelPath), Directory.GetFiles(dir, "*mmproj*.gguf"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static string? Pick(string modelFileName, IEnumerable<string> candidates)
    {
        var model = Stem(modelFileName);
        return candidates
            .Select(path => (Path: path, Score: CommonPrefix(model, Stem(Path.GetFileName(path).Replace("mmproj", "", StringComparison.OrdinalIgnoreCase)))))
            .Where(c => c.Score >= MinShared(model))
            .OrderByDescending(c => c.Score)
            .ThenBy(c => c.Path, StringComparer.OrdinalIgnoreCase)
            .Select(c => c.Path)
            .FirstOrDefault();
    }

    /// <summary>Name without extension and leading separators, lower case.</summary>
    private static string Stem(string name)
    {
        return Path.GetFileNameWithoutExtension(name).TrimStart('-', '_', '.', ' ').ToLowerInvariant();
    }

    private static int CommonPrefix(string a, string b)
    {
        var n = 0;
        while (n < a.Length && n < b.Length && a[n] == b[n])
        {
            n++;
        }

        return n;
    }

    /// <summary>The family and size must match ("qwen3.5-4b"), not only "qwen".</summary>
    private static int MinShared(string model)
    {
        var dash = model.IndexOf('-', StringComparison.Ordinal);
        var second = dash < 0 ? -1 : model.IndexOf('-', dash + 1);
        return second > 0 ? second : Math.Max(1, model.Length);
    }
}
