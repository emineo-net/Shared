using System.Security.Cryptography;
using System.Text.Json;
using NetAi.LlmCore.Downloads;

namespace NetAi.LlmCore.Tests.Downloads;

public sealed class SharedModelLocatorTests : IDisposable
{
    private static readonly byte[] Content = "inkling test model"u8.ToArray();

    private readonly string _root = Path.Combine(Path.GetTempPath(), "llmcore-shared-" + Guid.NewGuid().ToString("N"));

    private readonly LlmDownload _model = new()
    {
        Key = "test",
        FileName = "Model.strata",
        Size = Content.Length,
        Sha256 = Convert.ToHexStringLower(SHA256.HashData(Content))
    };

    public SharedModelLocatorTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // temp folder, left for the system cleanup
        }
    }

    [Fact]
    public void Find_ModelInModelsFolderOfOtherApp_IsFound()
    {
        // Arrange
        var other = Dir("MediaLoom");
        var file = WriteModel(Path.Combine(other, "Models"));
        var locator = Locator(new ModelAppPlace("MediaLoom", other));

        // Act
        var result = locator.Find(_model, Dir("own", "Models"));

        // Assert
        result.Should().ContainSingle().Which.Should().Be(new SharedModel(file, "MediaLoom", false));
    }

    [Fact]
    public void Find_WrongSize_IsIgnored()
    {
        // Arrange
        var other = Dir("MediaLoom");
        WriteModel(Path.Combine(other, "Models"), "incomplete"u8.ToArray());
        var locator = Locator(new ModelAppPlace("MediaLoom", other));

        // Act
        var result = locator.Find(_model, Dir("own", "Models"));

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public void Find_FileInOwnModelsFolder_IsLeftOut()
    {
        // Arrange
        var own = Dir("own");
        WriteModel(Path.Combine(own, "Models"));
        var locator = Locator(new ModelAppPlace("LetterLoom", own));

        // Act
        var result = locator.Find(_model, Path.Combine(own, "Models"));

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public void Find_FollowsModelsDirectoryAndFilePathOfSettings()
    {
        // Arrange
        var other = Dir("LetterLoom");
        var custom = WriteModel(Dir("D-AI"));
        var picked = WriteModel(Dir("Picked"), fileName: "renamed.strata");
        WriteSettings(other, Dir("D-AI"), picked);
        var locator = Locator(new ModelAppPlace("LetterLoom", other));

        // Act
        var result = locator.Find(_model, Dir("own", "Models"));

        // Assert
        result.Select(r => r.Path).Should().BeEquivalentTo([custom, picked]);
        result.Should().OnlyContain(r => r.AppName == "LetterLoom");
    }

    [Fact]
    public void Find_SameFileFromTwoPlaces_IsListedOnce()
    {
        // Arrange
        var media = Dir("MediaLoom");
        var file = WriteModel(Path.Combine(media, "Models"));
        var letter = Dir("LetterLoom");
        WriteSettings(letter, null, file);
        var locator = Locator(new ModelAppPlace("MediaLoom", media), new ModelAppPlace("LetterLoom", letter));

        // Act
        var result = locator.Find(_model, Dir("own", "Models"));

        // Assert
        result.Should().ContainSingle().Which.AppName.Should().Be("MediaLoom");
    }

    [Fact]
    public void Find_FileOnlyKnownToStore_IsFound()
    {
        // Arrange
        var file = WriteModel(Dir("Elsewhere"));
        var locator = Locator();
        locator.Store.Remember(file, null);

        // Act
        var result = locator.Find(_model, Dir("own", "Models"));

        // Assert
        result.Should().ContainSingle().Which.Should().Be(new SharedModel(file, null, false));
    }

    [Fact]
    public async Task VerifyAsync_MatchingFile_IsRememberedAsVerified()
    {
        // Arrange
        var other = Dir("MediaLoom");
        var file = WriteModel(Path.Combine(other, "Models"));
        var locator = Locator(new ModelAppPlace("MediaLoom", other));

        // Act
        var ok = await locator.VerifyAsync(file, _model);

        // Assert
        ok.Should().BeTrue();
        locator.Store.IsVerified(file, _model.Sha256).Should().BeTrue();
        locator.Find(_model, Dir("own", "Models")).Should().ContainSingle().Which.IsVerified.Should().BeTrue();
    }

    [Fact]
    public async Task VerifyAsync_ChangedContentWithSameSize_IsRejected()
    {
        // Arrange
        var file = WriteModel(Dir("MediaLoom", "Models"), "INKLING TEST MODEL"u8.ToArray());
        var locator = Locator();

        // Act
        var ok = await locator.VerifyAsync(file, _model);

        // Assert
        ok.Should().BeFalse();
        locator.Store.IsVerified(file, _model.Sha256).Should().BeFalse();
    }

    [Fact]
    public async Task IsVerified_FileChangedAfterHash_IsNoLongerVerified()
    {
        // Arrange
        var file = WriteModel(Dir("MediaLoom", "Models"));
        var locator = Locator();
        await locator.VerifyAsync(file, _model);

        // Act
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(5));

        // Assert
        locator.Store.IsVerified(file, _model.Sha256).Should().BeFalse();
    }

    [Fact]
    public void UsersOf_ReturnsOtherAppsUsingTheFile_NotTheOwnApp()
    {
        // Arrange
        var media = Dir("MediaLoom");
        var file = WriteModel(Path.Combine(media, "Models"));
        WriteSettings(media, null, file);
        var own = Dir("LetterLoom");
        WriteSettings(own, null, file);
        var unrelated = Dir("Other");
        WriteSettings(unrelated, null, Path.Combine(_root, "else.strata"));
        var locator = new SharedModelLocator(
            [new ModelAppPlace("MediaLoom", media), new ModelAppPlace("Other", unrelated), new ModelAppPlace("LetterLoom", own)],
            new VerifiedModelStore(Path.Combine(_root, "store.json")), own);

        // Act
        var users = locator.UsersOf(file);

        // Assert
        users.Should().Equal("MediaLoom");
    }

    [Fact]
    public void PortableSiblings_FindsOnlyFoldersWithPortableMarker()
    {
        // Arrange
        var own = Dir("Apps", "LetterLoom");
        var media = Dir("Apps", "MediaLoom");
        File.WriteAllText(Path.Combine(media, "portable.txt"), "");
        File.WriteAllText(Path.Combine(own, "portable.txt"), "");
        Dir("Apps", "Photos");

        // Act
        var result = SharedModelLocator.PortableSiblings(own);

        // Assert
        result.Should().Equal(new ModelAppPlace("MediaLoom", media));
    }

    [Fact]
    public void Store_PortableReadsSharedFileButWritesOwn()
    {
        // Arrange
        var file = WriteModel(Dir("MediaLoom", "Models"));
        var shared = Path.Combine(_root, "shared", VerifiedModelStore.FileName);
        new VerifiedModelStore(shared).Remember(file, _model.Sha256);
        var portableFile = Path.Combine(_root, "portable", VerifiedModelStore.FileName);
        var portable = new VerifiedModelStore(portableFile, shared);

        // Act
        var verified = portable.IsVerified(file, _model.Sha256);
        portable.Remember(file, _model.Sha256);

        // Assert
        verified.Should().BeTrue();
        File.Exists(portableFile).Should().BeTrue();
        new VerifiedModelStore(shared).KnownPaths().Should().Equal(file);
    }

    private SharedModelLocator Locator(params ModelAppPlace[] places)
    {
        return new SharedModelLocator(places, new VerifiedModelStore(Path.Combine(_root, "store.json")), Dir("own"));
    }

    private string Dir(params string[] parts)
    {
        var dir = Path.Combine([_root, .. parts]);
        Directory.CreateDirectory(dir);
        return dir;
    }

    private string WriteModel(string dir, byte[]? content = null, string? fileName = null)
    {
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, fileName ?? _model.FileName);
        File.WriteAllBytes(file, content ?? Content);
        return file;
    }

    private static void WriteSettings(string dataDir, string? modelsDir, string? modelFile)
    {
        var json = JsonSerializer.Serialize(new { ModelsDirectory = modelsDir, Model = new { Kind = 2, FilePath = modelFile } });
        File.WriteAllText(Path.Combine(dataDir, "settings.json"), json);
    }
}
