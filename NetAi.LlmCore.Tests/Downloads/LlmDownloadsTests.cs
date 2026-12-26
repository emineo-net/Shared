using NetAi.LlmCore.Downloads;
using NetAi.LlmCore.Llama;

namespace NetAi.LlmCore.Tests.Downloads;

public class LlmDownloadsTests
{
    [Fact]
    public void All_EveryEntry_IsPinnedWithSizeHashAndUrl()
    {
        // Act
        var entries = LlmDownloads.All;

        // Assert
        entries.Should().NotBeEmpty();
        entries.Select(e => e.Key).Should().OnlyHaveUniqueItems();
        entries.Select(e => e.FileName).Should().OnlyHaveUniqueItems();
        entries.Should().OnlyContain(e =>
            e.Size > 0 && e.Sha256.Length == 64 && e.Urls.Count > 0 && e.Urls.All(u => u.StartsWith("https://")) &&
            (e.Target == "llama-server" || e.Target == "models"));
    }

    [Fact]
    public void All_LlamaZips_BelongToThePinnedBuild()
    {
        // Act
        var llama = LlmDownloads.All.Where(e => e.Target == "llama-server").ToList();

        // Assert
        llama.Should().HaveCount(4);
        llama.Should().OnlyContain(e => e.Url.Contains($"/download/{LlmDownloads.LlamaBuild}/"));
        LlmDownloads.LlamaCudaVersion.Should().Be(new Version(12, 4));
    }

    [Fact]
    public void All_HuggingFaceUrls_ArePinnedToACommit()
    {
        // Act
        var hf = LlmDownloads.All.SelectMany(e => e.Urls).Where(u => u.Contains("huggingface.co")).ToList();

        // Assert
        hf.Should().NotBeEmpty().And.OnlyContain(u => !u.Contains("/resolve/main/"));
    }

    [Theory]
    [InlineData(LlamaBuildKind.Cpu, new[] { "llama-cpu" })]
    [InlineData(LlamaBuildKind.Vulkan, new[] { "llama-vulkan" })]
    [InlineData(LlamaBuildKind.Cuda, new[] { "llama-cuda", "llama-cudart" })]
    public void ForLlamaBuild_ReturnsZipsInInstallOrder(LlamaBuildKind kind, string[] keys)
    {
        // Act / Assert
        LlmDownloads.ForLlamaBuild(kind).Select(e => e.Key).Should().Equal(keys);
    }

    [Fact]
    public void Models_HaveTheExpectedFiles()
    {
        // Act / Assert
        LlmDownloads.LocalModel.FileName.Should().EndWith(".gguf");
        LlmDownloads.LocalProjector.FileName.Should().StartWith("mmproj-");
        LlmDownloads.StrataModel.FileName.Should().EndWith(".strata");
        LlmDownloads.FindByFileName(LlmDownloads.LocalModel.FileName.ToUpperInvariant()).Should().Be(LlmDownloads.LocalModel);
    }

    [Fact]
    public void LlamaFolderName_ContainsBuildAndKind()
    {
        // Act / Assert
        LlmDownloads.LlamaFolderName(LlamaBuildKind.Cuda).Should().Be($"{LlmDownloads.LlamaBuild}-cuda");
    }
}
