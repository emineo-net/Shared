using NetAi.LlmCore.Hardware;

namespace NetAi.LlmCore.Tests.Hardware;

public class HardwareParsersTests
{
    [Theory]
    [InlineData(@"PCI\VEN_10DE&DEV_2786&SUBSYS_51111458&REV_A1\4&1234", GpuVendor.Nvidia)]
    [InlineData(@"PCI\VEN_1002&DEV_744C&SUBSYS_0E3B1002&REV_C8\6&ABC", GpuVendor.Amd)]
    [InlineData(@"pci\ven_8086&dev_a7a0&subsys_0b231028&rev_04\3&11583659", GpuVendor.Intel)]
    [InlineData(@"PCI\VEN_1AB8&DEV_0010\3&267A616A", GpuVendor.Other)]
    [InlineData(@"ROOT\DISPLAY\0000", GpuVendor.Other)]
    public void DetectVendor_WithPnpDeviceId_UsesPciVendorId(string pnpId, GpuVendor expected)
    {
        // Act
        var vendor = HardwareParsers.DetectVendor(pnpId, "irrelevant");

        // Assert
        vendor.Should().Be(expected);
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 4070", GpuVendor.Nvidia)]
    [InlineData("AMD Radeon RX 7900 XTX", GpuVendor.Amd)]
    [InlineData("Radeon Pro W6800", GpuVendor.Amd)]
    [InlineData("Intel(R) Arc(TM) A770 Graphics", GpuVendor.Intel)]
    [InlineData("Microsoft Basic Display Adapter", GpuVendor.Unknown)]
    [InlineData(null, GpuVendor.Unknown)]
    public void DetectVendor_WithoutPnpDeviceId_FallsBackToName(string? name, GpuVendor expected)
    {
        // Act
        var vendor = HardwareParsers.DetectVendor(null, name);

        // Assert
        vendor.Should().Be(expected);
    }

    [Fact]
    public void ParseNvidiaSmi_WithMultipleGpus_ReturnsNameAndVramPerLine()
    {
        // Arrange
        const string output = "NVIDIA GeForce RTX 4090, 24564\r\nNVIDIA GeForce RTX 3060, 12288\r\n";

        // Act
        var gpus = HardwareParsers.ParseNvidiaSmi(output);

        // Assert
        gpus.Should().Equal(
            ("NVIDIA GeForce RTX 4090", 24564L),
            ("NVIDIA GeForce RTX 3060", 12288L));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("NVIDIA-SMI has failed because it couldn't communicate with the NVIDIA driver.")]
    [InlineData("NVIDIA GeForce RTX 4070, [N/A]")]
    public void ParseNvidiaSmi_WithErrorOrGarbage_ReturnsEmpty(string? output)
    {
        // Act
        var gpus = HardwareParsers.ParseNvidiaSmi(output);

        // Assert
        gpus.Should().BeEmpty();
    }

    [Theory]
    [InlineData(12040, 12, 4)]
    [InlineData(12080, 12, 8)]
    [InlineData(13000, 13, 0)]
    [InlineData(11080, 11, 8)]
    public void DecodeCudaDriverVersion_ReturnsMajorMinor(int raw, int major, int minor)
    {
        // Act
        var version = HardwareParsers.DecodeCudaDriverVersion(raw);

        // Assert
        version.Should().Be(new Version(major, minor));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void DecodeCudaDriverVersion_WithInvalidValue_ReturnsNull(int raw)
    {
        // Act
        var version = HardwareParsers.DecodeCudaDriverVersion(raw);

        // Assert
        version.Should().BeNull();
    }
}
