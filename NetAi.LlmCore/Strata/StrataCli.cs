using System.Diagnostics;

namespace NetAi.LlmCore.Strata;

/// <summary>
///     Finds and starts the Strata command line. The desktop app (strata-desktop.exe) brings the CLI as
///     <c>control\bin\strata.cmd</c>; the .cmd only calls the bundled Python with <c>control\strata.py</c>.
/// </summary>
public static class StrataCli
{
    /// <summary>File dialog filter; <paramref name="allFiles" /> is the translated "All files|*.*" part.</summary>
    public static string PickerFilter(string allFiles = "All files|*.*")
    {
        return $"Strata (strata.cmd, strata-desktop.exe)|strata*.cmd;strata*.exe|{allFiles}";
    }

    /// <summary>
    ///     Turns the user's choice into the path of the CLI: strata-desktop.exe or the install folder become
    ///     <c>control\bin\strata.cmd</c>. Other paths stay as they are.
    /// </summary>
    public static string Normalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return path;
        }

        var dir = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(dir))
        {
            return path;
        }

        var isDesktop = Directory.Exists(path) ||
                        Path.GetFileName(path).Equals("strata-desktop.exe", StringComparison.OrdinalIgnoreCase);

        if (isDesktop)
        {
            var cli = Path.Combine(dir, "control", "bin", "strata.cmd");
            if (File.Exists(cli))
            {
                return cli;
            }
        }

        return path;
    }

    /// <summary>
    ///     The path to store: a standard install when <paramref name="currentPath" /> is not a valid file, or the CLI
    ///     instead of a stored strata-desktop.exe. Null = keep <paramref name="currentPath" />.
    /// </summary>
    public static string? Detect(string? currentPath)
    {
        var isReady = !string.IsNullOrWhiteSpace(currentPath) && File.Exists(currentPath);
        if (isReady && !currentPath!.EndsWith("strata-desktop.exe", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var found = isReady ? Normalize(currentPath!) : TryFindInstalled();
        return found is not null && found != currentPath ? found : null;
    }

    /// <summary>Looks for a standard install of the Strata desktop app (per user).</summary>
    public static string? TryFindInstalled()
    {
        var programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Strata");
        var cli = Path.Combine(programs, "control", "bin", "strata.cmd");
        return File.Exists(cli) ? cli : null;
    }

    /// <summary>
    ///     Process start for a CLI call. For the bundled strata.cmd the bundled Python is started directly (as the .cmd
    ///     does), so paths with special characters do not go through cmd.exe.
    /// </summary>
    public static ProcessStartInfo CreateStartInfo(string cliPath, string arguments)
    {
        var psi = new ProcessStartInfo
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };

        if (cliPath.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
            cliPath.EndsWith(".bat", StringComparison.OrdinalIgnoreCase))
        {
            var binDir = Path.GetDirectoryName(cliPath)!;
            var root = File.Exists(Path.Combine(binDir, "strata.py")) ? binDir : Path.GetDirectoryName(binDir)!;
            var python = Path.Combine(root, "python", "python.exe");
            var script = Path.Combine(root, "strata.py");

            if (File.Exists(python) && File.Exists(script))
            {
                psi.FileName = python;
                psi.Arguments = $"\"{script}\" {arguments}";
                psi.WorkingDirectory = root;
                psi.Environment["PYTHONUTF8"] = "1";
                psi.Environment["PYTHONNOUSERSITE"] = "1";
                psi.Environment.Remove("PYTHONHOME");
                psi.Environment.Remove("PYTHONPATH");
                return psi;
            }

            // Fallback: run the .cmd through cmd.exe
            psi.FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";
            psi.Arguments = $"/d /s /c \"\"{cliPath}\" {arguments}\"";
            psi.WorkingDirectory = binDir;
            return psi;
        }

        psi.FileName = cliPath;
        psi.Arguments = arguments;
        psi.WorkingDirectory = Path.GetDirectoryName(cliPath)!;
        return psi;
    }
}
