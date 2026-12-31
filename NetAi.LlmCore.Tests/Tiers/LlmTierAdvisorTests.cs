using NetAi.LlmCore.Hardware;
using NetAi.LlmCore.Llama;
using NetAi.LlmCore.Tiers;

namespace NetAi.LlmCore.Tests.Tiers;

public class LlmTierAdvisorTests
{
    private const long Gb = 1024L * 1024 * 1024;

    internal static HardwareInfo Pc(int ramGb, double freeDiskGb, GpuRuntimes? runtimes = null, params GpuInfo[] gpus)
    {
        return new HardwareInfo
        {
            TotalRamBytes = ramGb * Gb - 200L * 1024 * 1024, // Windows reports a bit less than installed
            Gpus = gpus,
            Runtimes = runtimes ?? GpuRuntimes.None,
            FixedDisks = [new DiskInfo("C:\\", "", "Fixed", 1000 * Gb, (long)(freeDiskGb * Gb))]
        };
    }

    [Fact]
    public void Evaluate_WithRtxCard_RecommendsStrata()
    {
        // Arrange
        var hw = Pc(32, 100, new GpuRuntimes(true, new Version(12, 8), true),
            new GpuInfo("NVIDIA GeForce RTX 4070", 12 * Gb, GpuVendor.Nvidia));

        // Act
        var result = LlmTierAdvisor.Evaluate(hw);

        // Assert
        result.Strata.Fits.Should().BeTrue();
        result.Local.Fits.Should().BeTrue();
        result.Recommended.Should().Be(LlmTier.Strata);
        result.LlamaBuild.Kind.Should().Be(LlamaBuildKind.Cuda);
    }

    [Theory]
    [InlineData("AMD Radeon RX 7800 XT")]
    [InlineData("AMD Radeon RX 9070 XT")]
    [InlineData("AMD Radeon AI PRO R9700")]
    public void IsStrataGpu_WithSupportedAmdCard_IsTrue(string name)
    {
        // Act / Assert
        LlmTierAdvisor.IsStrataGpu(new GpuInfo(name, 16 * Gb, GpuVendor.Amd)).Should().BeTrue();
    }

    [Theory]
    [InlineData("NVIDIA GeForce GTX 1080", GpuVendor.Nvidia)]
    [InlineData("AMD Radeon RX 6800", GpuVendor.Amd)]
    [InlineData("Intel(R) Arc(TM) A770 Graphics", GpuVendor.Intel)]
    [InlineData("Microsoft Basic Display Adapter RTX", GpuVendor.Other)]
    public void IsStrataGpu_WithOtherCard_IsFalse(string name, GpuVendor vendor)
    {
        // Act / Assert
        LlmTierAdvisor.IsStrataGpu(new GpuInfo(name, 16 * Gb, vendor)).Should().BeFalse();
    }

    [Fact]
    public void IsStrataGpu_WithUnknownVendor_UsesName()
    {
        // Act / Assert
        LlmTierAdvisor.IsStrataGpu(new GpuInfo("NVIDIA GeForce RTX 3060", 12 * Gb)).Should().BeTrue();
    }

    [Fact]
    public void Evaluate_WithRtxCardButTooLittleVram_ExplainsMissingMemory()
    {
        // Arrange
        var hw = Pc(16, 100, null, new GpuInfo("NVIDIA GeForce RTX 3050 Laptop GPU", 2 * Gb, GpuVendor.Nvidia));

        // Act
        var result = LlmTierAdvisor.Evaluate(hw);

        // Assert
        result.Strata.Fits.Should().BeFalse();
        result.Strata.Missing.Should().ContainSingle().Which.Format.Should().Contain("graphics memory");
        result.Recommended.Should().Be(LlmTier.Local);
    }

    [Fact]
    public void Evaluate_LaptopWithoutGpu_RecommendsLocalOnCpu()
    {
        // Arrange
        var hw = Pc(16, 50, null, new GpuInfo("Intel(R) Iris(R) Xe Graphics", 128L * 1024 * 1024, GpuVendor.Intel));

        // Act
        var result = LlmTierAdvisor.Evaluate(hw);

        // Assert
        result.Strata.Fits.Should().BeFalse();
        result.Local.Fits.Should().BeTrue();
        result.Recommended.Should().Be(LlmTier.Local);
        result.LlamaBuild.Kind.Should().Be(LlamaBuildKind.Cpu);
    }

    [Fact]
    public void Evaluate_With8GbRam_StillFitsLocal()
    {
        // Act
        var result = LlmTierAdvisor.Evaluate(Pc(8, 20));

        // Assert
        result.Local.Fits.Should().BeTrue();
    }

    [Fact]
    public void Evaluate_WithLittleRoomOnTheModelDrive_IgnoresTheEmptierDrive()
    {
        // Act
        var result = LlmTierAdvisor.Evaluate(Pc(32, 500), freeDiskBytes: 2 * Gb);

        // Assert
        result.Local.Missing.Single().ToString().Should().Contain("disk space").And.Contain("2 GB");
    }

    [Fact]
    public void Evaluate_WithTooLittleRamAndDisk_RecommendsApiAndNamesBoth()
    {
        // Act
        var result = LlmTierAdvisor.Evaluate(Pc(4, 2));

        // Assert
        result.Local.Fits.Should().BeFalse();
        result.Local.Missing.Select(m => m.Format).Should().HaveCount(2)
            .And.Contain(f => f.Contains("RAM"))
            .And.Contain(f => f.Contains("disk space"));
        result.Recommended.Should().Be(LlmTier.Api);
        result.Api.Fits.Should().BeTrue();
    }

    [Fact]
    public void Evaluate_MissingTexts_FormatWithTheirArguments()
    {
        // Act
        var text = LlmTierAdvisor.Evaluate(Pc(4, 50)).Local.Missing.Single();

        // Assert
        text.ToString().Should().Be($"Needs at least {LlmTierAdvisor.LocalMinRamGb} GB RAM (found 4 GB).");
    }
}

public class LlamaBuildSelectorTests
{
    private const long Gb = 1024L * 1024 * 1024;

    [Fact]
    public void Select_NvidiaWithNewDriver_PicksCuda()
    {
        // Arrange
        var hw = LlmTierAdvisorTests.Pc(16, 50, new GpuRuntimes(true, new Version(12, 4), true),
            new GpuInfo("NVIDIA GeForce RTX 3060", 12 * Gb, GpuVendor.Nvidia));

        // Act / Assert
        LlamaBuildSelector.Select(hw).Kind.Should().Be(LlamaBuildKind.Cuda);
    }

    [Fact]
    public void Select_NvidiaWithoutCudaBuild_PicksVulkan()
    {
        // Arrange
        var hw = LlmTierAdvisorTests.Pc(16, 50, new GpuRuntimes(true, new Version(12, 4), true),
            new GpuInfo("NVIDIA GeForce RTX 3060", 12 * Gb, GpuVendor.Nvidia));

        // Act
        var choice = LlamaBuildSelector.Select(hw, false);

        // Assert
        choice.Kind.Should().Be(LlamaBuildKind.Vulkan);
        choice.Reason.Format.Should().NotContain("CUDA");
    }

    [Fact]
    public void Select_NvidiaWithOldDriver_FallsBackToVulkan()
    {
        // Arrange
        var hw = LlmTierAdvisorTests.Pc(16, 50, new GpuRuntimes(true, new Version(11, 8), true),
            new GpuInfo("NVIDIA GeForce GTX 1070", 8 * Gb, GpuVendor.Nvidia));

        // Act
        var choice = LlamaBuildSelector.Select(hw);

        // Assert
        choice.Kind.Should().Be(LlamaBuildKind.Vulkan);
        choice.Reason.Format.Should().Contain("CUDA driver missing");
    }

    [Fact]
    public void Select_AmdWithVulkan_PicksVulkan()
    {
        // Arrange
        var hw = LlmTierAdvisorTests.Pc(16, 50, new GpuRuntimes(false, null, true),
            new GpuInfo("AMD Radeon RX 6700 XT", 12 * Gb, GpuVendor.Amd));

        // Act / Assert
        LlamaBuildSelector.Select(hw).Kind.Should().Be(LlamaBuildKind.Vulkan);
    }

    [Fact]
    public void Select_GpuWithoutRuntime_PicksCpu()
    {
        // Arrange
        var hw = LlmTierAdvisorTests.Pc(16, 50, GpuRuntimes.None, new GpuInfo("AMD Radeon RX 6700 XT", 12 * Gb, GpuVendor.Amd));

        // Act
        var choice = LlamaBuildSelector.Select(hw);

        // Assert
        choice.Kind.Should().Be(LlamaBuildKind.Cpu);
        choice.Reason.Format.Should().Contain("no CUDA or Vulkan driver");
    }

    [Fact]
    public void Select_IntegratedGpu_PicksCpu()
    {
        // Arrange
        var hw = LlmTierAdvisorTests.Pc(16, 50, new GpuRuntimes(false, null, true),
            new GpuInfo("Intel(R) UHD Graphics", 1 * Gb, GpuVendor.Intel));

        // Act / Assert
        LlamaBuildSelector.Select(hw).Kind.Should().Be(LlamaBuildKind.Cpu);
    }
}
