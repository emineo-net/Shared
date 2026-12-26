using NetAi.LlmCore.Strata;

namespace NetAi.LlmCore.Tests.Strata;

public sealed class StrataCliTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("llmcore-strata-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // ignore
        }
    }

    private string CreateInstall()
    {
        var bin = Path.Combine(_dir, "control", "bin");
        Directory.CreateDirectory(bin);
        File.WriteAllText(Path.Combine(bin, "strata.cmd"), "@echo off");
        var desktop = Path.Combine(_dir, "strata-desktop.exe");
        File.WriteAllText(desktop, "");
        return desktop;
    }

    [Fact]
    public void Normalize_WithDesktopExe_ReturnsCli()
    {
        // Arrange
        var desktop = CreateInstall();

        // Act / Assert
        StrataCli.Normalize(desktop).Should().Be(Path.Combine(_dir, "control", "bin", "strata.cmd"));
    }

    [Fact]
    public void Normalize_WithInstallFolder_ReturnsCli()
    {
        // Arrange
        CreateInstall();

        // Act / Assert
        StrataCli.Normalize(_dir).Should().EndWith(Path.Combine("control", "bin", "strata.cmd"));
    }

    [Fact]
    public void Detect_WithStoredDesktopExe_ReturnsCli()
    {
        // Arrange
        var desktop = CreateInstall();

        // Act / Assert
        StrataCli.Detect(desktop).Should().Be(Path.Combine(_dir, "control", "bin", "strata.cmd"));
    }

    [Fact]
    public void Detect_WithValidCli_KeepsIt()
    {
        // Arrange
        CreateInstall();
        var cli = Path.Combine(_dir, "control", "bin", "strata.cmd");

        // Act / Assert
        StrataCli.Detect(cli).Should().BeNull();
    }

    [Fact]
    public void PickerFilter_EndsWithTranslatedAllFiles()
    {
        // Act / Assert
        StrataCli.PickerFilter("Alle Dateien|*.*").Should().EndWith("|Alle Dateien|*.*");
    }
}
