using DualSenseFlow.Core.Drivers;
using DualSenseFlow.Core.Updates;
using Xunit;

namespace DualSenseFlow.Tests;

public sealed class DriverCatalogTests
{
    [Fact]
    public void AllDrivers_HaveValidDownloadUrlsSilentFlagsAndGitHubMetadata()
    {
        var hidHide = DriverCatalog.FindById(DriverCatalog.HidHideId);
        var vigem = DriverCatalog.FindById(DriverCatalog.ViGEmBusId);
        var bthPs3 = DriverCatalog.FindById(DriverCatalog.BthPs3Id);

        Assert.NotNull(hidHide);
        Assert.NotNull(vigem);
        Assert.NotNull(bthPs3);

        // HidHide v1.5.230.0 exact tag and verified WinGet silent flags
        Assert.Equal("https://github.com/nefarius/HidHide/releases/download/v1.5.230.0/HidHide_1.5.230_x64.exe", hidHide!.InstallerUrl);
        Assert.Contains("/qn", hidHide.SilentArgs);
        Assert.Contains("/norestart", hidHide.SilentArgs);
        Assert.Equal("nefarius/HidHide", hidHide.GitHubRepo);

        // ViGEmBus v1.22.0 exact URL and /qn /norestart (never invalid /quiet)
        Assert.Equal("https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe", vigem!.InstallerUrl);
        Assert.Equal("/qn /norestart", vigem.SilentArgs);
        Assert.Equal("nefarius/ViGEmBus", vigem.GitHubRepo);

        // BthPS3 setup-v3.2.1 exact MSI URL
        Assert.Equal("https://github.com/nefarius/BthPS3/releases/download/setup-v3.2.1/Nefarius_BthPS3_Drivers_x64_arm64_v3.2.1.msi", bthPs3!.InstallerUrl);
        Assert.Equal("/qn /norestart", bthPs3.SilentArgs);
        Assert.Equal("nefarius/BthPS3", bthPs3.GitHubRepo);

        foreach (var drv in DriverCatalog.AllDrivers)
        {
            Assert.StartsWith("https://github.com/", drv.InstallerUrl);
            Assert.StartsWith("https://github.com/", drv.ReleasesPageUrl);
            Assert.StartsWith("https://api.github.com/repos/", DriverCatalog.GetLatestReleaseApiUrl(drv));
        }
    }

    [Fact]
    public void SelectInstallerAsset_PrefersX64ExeOrMsi_AndIgnoresArchivesAndArm64Only()
    {
        var assets = new[]
        {
            new ReleaseAssetInfo("symbols.zip", "https://example.com/symbols.zip", 1_000_000),
            new ReleaseAssetInfo("checksums.sha256", "https://example.com/checksums.sha256", 256),
            new ReleaseAssetInfo("Driver_arm64.exe", "https://example.com/Driver_arm64.exe", 5_000_000),
            new ReleaseAssetInfo("Driver_x86.exe", "https://example.com/Driver_x86.exe", 5_000_000),
            new ReleaseAssetInfo("HidHide_1.5.230_x64.exe", "https://example.com/HidHide_1.5.230_x64.exe", 8_078_016)
        };

        var selected = DriverCatalog.SelectInstallerAsset(assets);

        Assert.NotNull(selected);
        Assert.Equal("HidHide_1.5.230_x64.exe", selected!.Name);
    }

    [Fact]
    public void SelectInstallerAsset_SelectsMultiArchMsi_WhenNoExePresent()
    {
        var assets = new[]
        {
            new ReleaseAssetInfo("BthPS3_symbols.zip", "https://example.com/BthPS3_symbols.zip", 1_000_000),
            new ReleaseAssetInfo("Nefarius_BthPS3_Drivers_x64_arm64_v3.2.1.msi", "https://example.com/Nefarius_BthPS3_Drivers_x64_arm64_v3.2.1.msi", 6_500_000)
        };

        var selected = DriverCatalog.SelectInstallerAsset(assets);

        Assert.NotNull(selected);
        Assert.Equal("Nefarius_BthPS3_Drivers_x64_arm64_v3.2.1.msi", selected!.Name);
    }

    [Fact]
    public void IsValidInstallerBinary_ValidatesPeAndMsiHeadersAndMinimumSize()
    {
        byte[] peHeader = [(byte)'M', (byte)'Z', 0x90, 0x00];
        byte[] msiHeader = [0xD0, 0xCF, 0x11, 0xE0];
        byte[] htmlHeader = [(byte)'<', (byte)'h', (byte)'t', (byte)'m'];

        Assert.True(DriverCatalog.IsValidInstallerBinary("HidHide_1.5.230_x64.exe", peHeader, 8_000_000));
        Assert.True(DriverCatalog.IsValidInstallerBinary("Nefarius_BthPS3_Drivers_x64_arm64_v3.2.1.msi", msiHeader, 6_000_000));

        Assert.False(DriverCatalog.IsValidInstallerBinary("HidHide_1.5.230_x64.exe", htmlHeader, 8_000_000));
        Assert.False(DriverCatalog.IsValidInstallerBinary("HidHide_1.5.230_x64.exe", msiHeader, 8_000_000));
        Assert.False(DriverCatalog.IsValidInstallerBinary("BthPS3.msi", peHeader, 6_000_000));
        Assert.False(DriverCatalog.IsValidInstallerBinary("HidHide_1.5.230_x64.exe", peHeader, 1024));
    }
}
