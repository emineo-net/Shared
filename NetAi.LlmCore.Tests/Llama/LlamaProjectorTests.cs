using FluentAssertions;
using NetAi.LlmCore.Llama;
using Xunit;

namespace NetAi.LlmCore.Tests.Llama;

public class LlamaProjectorTests
{
    [Fact]
    public void Pick_TakesTheProjectorOfTheSameModel()
    {
        // Arrange
        var candidates = new[] { @"C:\m\mmproj-gemma-3-4b-f16.gguf", @"C:\m\mmproj-Qwen3.5-4B-Q8_0.gguf", @"C:\m\mmproj-Qwen3.5-9B-F16.gguf" };

        // Act
        var result = LlamaProjector.Pick("Qwen3.5-4B-Q4_K_M.gguf", candidates);

        // Assert
        result.Should().Be(@"C:\m\mmproj-Qwen3.5-4B-Q8_0.gguf");
    }

    [Fact]
    public void Pick_ProjectorOfAnotherModel_ReturnsNull()
    {
        // Arrange
        var candidates = new[] { @"C:\m\mmproj-Qwen3.5-9B-F16.gguf", @"C:\m\mmproj-gemma-3-4b-f16.gguf" };

        // Act
        var result = LlamaProjector.Pick("Qwen3.5-4B-Q4_K_M.gguf", candidates);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public void Pick_NameWithSuffixMmproj_IsFound()
    {
        // Arrange
        var candidates = new[] { @"C:\m\Qwen2.5-VL-7B-Instruct-mmproj-f16.gguf" };

        // Act
        var result = LlamaProjector.Pick("Qwen2.5-VL-7B-Instruct-Q4_K_M.gguf", candidates);

        // Assert
        result.Should().Be(@"C:\m\Qwen2.5-VL-7B-Instruct-mmproj-f16.gguf");
    }

    [Fact]
    public void Find_MissingFolder_ReturnsNull()
    {
        // Act
        var result = LlamaProjector.Find(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "model.gguf"));

        // Assert
        result.Should().BeNull();
    }
}
