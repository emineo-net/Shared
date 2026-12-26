using NetAi.LlmCore.Hardware;

namespace NetAi.LlmCore.Tests.Hardware;

public class HardwareMatchingTests
{
    private const long Gb = 1024L * 1024 * 1024;

    [Fact]
    public void AssignRegistryVram_WithMatchingDriverName_TakesRegistryValue()
    {
        // Arrange
        var wmi = new[] { new GpuInfo("AMD Radeon RX 7800 XT", 0xFFF0_0000L, GpuVendor.Amd) };
        var registry = new List<(string?, long)> { ("AMD Radeon RX 7800 XT", 16 * Gb) };

        // Act
        var gpus = HardwareParsers.AssignRegistryVram(wmi, registry);

        // Assert
        gpus.Should().ContainSingle().Which.VramBytes.Should().Be(16 * Gb);
    }

    [Fact]
    public void AssignRegistryVram_WithoutNameMatch_OnlyFixesCappedValues()
    {
        // Arrange: the integrated GPU reports 1 GB (not capped), the dedicated one is capped at ~4 GB
        var wmi = new[]
        {
            new GpuInfo("Intel(R) UHD Graphics", 1 * Gb, GpuVendor.Intel),
            new GpuInfo("Radeon RX", 0xFFF0_0000L, GpuVendor.Amd)
        };
        var registry = new List<(string?, long)> { ("Other name", 12 * Gb) };

        // Act
        var gpus = HardwareParsers.AssignRegistryVram(wmi, registry);

        // Assert
        gpus[0].VramBytes.Should().Be(1 * Gb);
        gpus[1].VramBytes.Should().Be(12 * Gb);
    }

    [Fact]
    public void AssignRegistryVram_WithoutWmiGpus_UsesLargestRegistryValue()
    {
        // Arrange
        var registry = new List<(string?, long)> { ("NVIDIA GeForce RTX 3060", 12 * Gb), ("Intel UHD", 1 * Gb) };

        // Act
        var gpus = HardwareParsers.AssignRegistryVram([], registry);

        // Assert
        gpus.Should().ContainSingle();
        gpus[0].Should().Be(new GpuInfo("NVIDIA GeForce RTX 3060", 12 * Gb, GpuVendor.Nvidia));
    }

    [Fact]
    public void ApplyNvidiaSmi_WithMatchingName_ReplacesNvidiaMemoryOnly()
    {
        // Arrange
        var gpus = new[]
        {
            new GpuInfo("NVIDIA GeForce RTX 4070", 4 * Gb, GpuVendor.Nvidia),
            new GpuInfo("AMD Radeon(TM) Graphics", 512L * 1024 * 1024, GpuVendor.Amd)
        };
        var smi = new List<(string, long)> { ("NVIDIA GeForce RTX 4070", 12282L) };

        // Act
        var result = HardwareParsers.ApplyNvidiaSmi(gpus, smi);

        // Assert
        result[0].VramBytes.Should().Be(12282L * 1024 * 1024);
        result[1].Should().Be(gpus[1]);
    }

    [Fact]
    public void ApplyNvidiaSmi_WithoutWmiGpus_TakesNvidiaSmiList()
    {
        // Act
        var result = HardwareParsers.ApplyNvidiaSmi([], [("NVIDIA GeForce RTX 3090", 24576L)]);

        // Assert
        result.Should().ContainSingle().Which.Vendor.Should().Be(GpuVendor.Nvidia);
    }

    [Theory]
    [InlineData(0xFFF0_0000L, true)]
    [InlineData(4L * 1024 * 1024 * 1024 - 1, true)]
    [InlineData(2L * 1024 * 1024 * 1024, false)]
    [InlineData(8L * 1024 * 1024 * 1024, false)]
    public void IsCappedAdapterRam_DetectsUInt32Overflow(long bytes, bool expected)
    {
        // Act / Assert
        HardwareParsers.IsCappedAdapterRam(bytes).Should().Be(expected);
    }
}

/// <summary>Runs against the real hardware of the test PC: checks plausibility only.</summary>
public class HardwareInfoServiceTests
{
    [Fact]
    public void GetInfo_OnThisMachine_ReturnsPlausibleValues()
    {
        // Arrange
        var service = new HardwareInfoService();

        // Act
        var info = service.GetInfo();

        // Assert
        info.LogicalProcessors.Should().BePositive();
        info.PhysicalCores.Should().BeInRange(1, info.LogicalProcessors);
        info.TotalRamBytes.Should().BePositive();
        info.InstalledRamGb.Should().BeGreaterThanOrEqualTo(4);
        info.Gpus.Should().OnlyContain(g => g.VramBytes >= 0 && !string.IsNullOrWhiteSpace(g.Name));
    }

    [Fact]
    public void GetRuntimes_WithoutCudaDriver_HasNoVersion()
    {
        // Act
        var runtimes = new HardwareInfoService().GetRuntimes();

        // Assert
        if (!runtimes.HasCudaDriver)
        {
            runtimes.CudaDriverVersion.Should().BeNull();
        }
    }

    [Fact]
    public void GetInfo_WithinCacheTime_ReturnsSameInstance()
    {
        // Arrange
        var service = new HardwareInfoService();

        // Act
        var first = service.GetInfo();
        var second = service.GetInfo();

        // Assert
        second.Should().BeSameAs(first);
    }
}
