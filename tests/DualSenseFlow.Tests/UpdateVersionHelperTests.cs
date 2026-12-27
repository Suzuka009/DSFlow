using DualSenseFlow.Core.Updates;
using Xunit;

namespace DualSenseFlow.Tests;

public class UpdateVersionHelperTests
{
    [Theory]
    [InlineData("v1.3.0", 1, 3, 0)]
    [InlineData("1.3.0", 1, 3, 0)]
    [InlineData("V2.10.4", 2, 10, 4)]
    [InlineData("1.3.0.0", 1, 3, 0)]
    [InlineData("v1.5.230.0", 1, 5, 230)]
    [InlineData("setup-v3.2.1", 3, 2, 1)]
    [InlineData("setup-v3.2.1-r2", 3, 2, 1)]
    [InlineData("v1.4.2-beta.1", 1, 4, 2)]
    [InlineData("v1.5.0+abc123", 1, 5, 0)]
    [InlineData("1.2", 1, 2, 0)]
    public void TryParseSemVer_ValidInputs_ParsesExpectedVersion(string raw, int major, int minor, int patch)
    {
        bool ok = UpdateVersionHelper.TryParseSemVer(raw, out var version);

        Assert.True(ok);
        Assert.Equal(new Version(major, minor, patch), version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("v1")]
    [InlineData("not-a-version")]
    [InlineData("v-1.0.0")]
    public void TryParseSemVer_InvalidInputs_ReturnsFalse(string? raw)
    {
        bool ok = UpdateVersionHelper.TryParseSemVer(raw, out _);
        Assert.False(ok);
    }

    [Theory]
    [InlineData("v1.3.1", "1.3.0", true)]
    [InlineData("v1.4.0", "1.3.9", true)]
    [InlineData("v2.0.0", "1.9.9", true)]
    [InlineData("v1.3.0", "1.3.0", false)]
    [InlineData("1.3.0", "v1.3.0", false)]
    [InlineData("v1.2.9", "1.3.0", false)]
    [InlineData("invalid", "1.3.0", false)]
    [InlineData("v1.3.1", "invalid", false)]
    public void IsNewerVersion_ComparesSemanticVersionsAccurately(string remoteTag, string currentVersion, bool expected)
    {
        Assert.Equal(expected, UpdateVersionHelper.IsNewerVersion(remoteTag, currentVersion));
    }

    [Fact]
    public void SelectExecutableAsset_PrefersExactDSFlowExe_AndIgnoresNonExeAssets()
    {
        var assets = new[]
        {
            new ReleaseAssetInfo("DSFlow.pdb", "https://example.com/DSFlow.pdb", 100_000),
            new ReleaseAssetInfo("Source.zip", "https://example.com/Source.zip", 500_000),
            new ReleaseAssetInfo("OtherTool.exe", "https://example.com/OtherTool.exe", 2_000_000),
            new ReleaseAssetInfo("DSFlow.exe", "https://example.com/DSFlow.exe", 68_000_000)
        };

        var selected = UpdateVersionHelper.SelectExecutableAsset(assets);

        Assert.NotNull(selected);
        Assert.Equal("DSFlow.exe", selected!.Name);
        Assert.Equal("https://example.com/DSFlow.exe", selected.DownloadUrl);
    }

    [Fact]
    public void SelectExecutableAsset_ReturnsNull_WhenOnlyArchivesOrSymbolsExist()
    {
        var assets = new[]
        {
            new ReleaseAssetInfo("DSFlow.pdb", "https://example.com/DSFlow.pdb", 100_000),
            new ReleaseAssetInfo("v1.3.0.tar.gz", "https://example.com/v1.3.0.tar.gz", 500_000)
        };

        Assert.Null(UpdateVersionHelper.SelectExecutableAsset(assets));
    }

    [Fact]
    public void IsValidPeExecutable_RequiresMzMagicHeaderAndMinimumSize()
    {
        byte[] validHeader = [(byte)'M', (byte)'Z', 0x90, 0x00];
        byte[] htmlHeader = [(byte)'<', (byte)'!', (byte)'D', (byte)'O'];

        Assert.True(UpdateVersionHelper.IsValidPeExecutable(validHeader, 1_048_576));
        Assert.False(UpdateVersionHelper.IsValidPeExecutable(validHeader, 1024));
        Assert.False(UpdateVersionHelper.IsValidPeExecutable(htmlHeader, 1_048_576));
        Assert.False(UpdateVersionHelper.IsValidPeExecutable([(byte)'M'], 1_048_576));
    }

    [Fact]
    public void SummarizeReleaseNotes_StripsHeadersAndShaLines()
    {
        const string body = """
            ### DSFlow v1.3.0 (Standalone Windows x64)
            - **Zero-WPF Daemon**: Runs in ~4-8 MB RAM.
            - **Auto-Updater**: Self-replacing `DSFlow.exe`.

            **SHA-256 (`DSFlow.exe`)**: `deadbeef`
            """;

        string summary = UpdateVersionHelper.SummarizeReleaseNotes(body);

        Assert.Contains("Zero-WPF Daemon", summary);
        Assert.Contains("Auto-Updater", summary);
        Assert.DoesNotContain("SHA-256", summary);
        Assert.DoesNotContain("###", summary);
    }

    [Fact]
    public void TempStagingPaths_LiveStrictlyUnderTempDSFlowUpdateFolder()
    {
        string tempRoot = Path.Combine("C:", "Users", "مستخدم", "AppData", "Local", "Temp");

        string updateDir = UpdateVersionHelper.GetTempUpdateDirectory(tempRoot);
        string stagedExe = UpdateVersionHelper.GetStagedExePath(tempRoot);
        string scriptPath = UpdateVersionHelper.GetApplyScriptPath(tempRoot);

        Assert.EndsWith("DSFlow_Update", updateDir);
        Assert.Equal(Path.Combine(updateDir, "DSFlow.exe"), stagedExe);
        Assert.Equal(Path.Combine(updateDir, "apply_update.ps1"), scriptPath);
    }

    [Fact]
    public void BuildPowerShellUpdateScript_SwapsExactPathAndCleansTempDirWithLiteralPaths()
    {
        string script = UpdateVersionHelper.BuildPowerShellUpdateScript();

        // Uses -LiteralPath for safe handling of spaces, brackets, and Unicode/Arabic paths
        // The old exe is set aside (not deleted) until the new one is in place
        Assert.Contains("Move-Item -LiteralPath $TargetExePath -Destination $backupPath -Force", script);
        Assert.Contains("Move-Item -LiteralPath $backupPath -Destination $TargetExePath -Force", script);
        Assert.DoesNotContain("Remove-Item -LiteralPath $TargetExePath", script);
        // Split-Path has no parameter set that takes both -LiteralPath and -Parent
        Assert.DoesNotContain("Split-Path -LiteralPath", script);
        Assert.Contains("Move-Item -LiteralPath $StagedExePath -Destination $TargetExePath -Force", script);
        Assert.Contains("Remove-Item -LiteralPath $TempDir -Recurse -Force", script);

        // Waits for process exit and exclusive file lock release before replacing
        Assert.Contains("Get-Process -Id $id", script);
        Assert.Contains("[System.IO.FileShare]::None", script);

        // Never creates .old or .bak backup files in executable commands
        string executableLines = string.Join(
            "\n",
            script.Split('\n').Where(line => !line.TrimStart().StartsWith('#')));
        Assert.DoesNotContain(".old", executableLines, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(".bak", executableLines, StringComparison.OrdinalIgnoreCase);
    }
}
