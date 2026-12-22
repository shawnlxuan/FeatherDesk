using DeskBox.Services;

namespace DeskBox.Tests;

public sealed class DeskBoxDataPathIsolationTests
{
    [Fact]
    public void ProductionRoot_UsesIndependentInstanceNamesAndRecoveryLocation()
    {
        var service = new DeskBoxDataPathService();

        Assert.False(service.IsDevelopmentRoot);
        Assert.Equal("FeatherDesk_Activate_Event_BC78CF6D", service.ActivationEventName);
        Assert.Equal("FeatherDesk_SingleInstance_Mutex_BC78CF6D", service.SingleInstanceMutexName);
        Assert.Equal(
            Path.Combine(Path.GetDirectoryName(service.RootPath)!, "FeatherDesk-Recovery"),
            service.RecoveryDirectory);
    }

    [Fact]
    public void DevelopmentRoot_IsolatesDataRecoveryAndInstanceNames()
    {
        string firstRoot = Path.Combine(Path.GetTempPath(), "DeskBox-Dev-QuickCapture139");
        string secondRoot = Path.Combine(Path.GetTempPath(), "DeskBox-Dev-Todo139");
        var first = new DeskBoxDataPathService(firstRoot);
        var same = new DeskBoxDataPathService(firstRoot.ToLowerInvariant());
        var second = new DeskBoxDataPathService(secondRoot);

        Assert.True(first.IsDevelopmentRoot);
        Assert.Equal($"{first.RootPath}-Recovery", first.RecoveryDirectory);
        Assert.StartsWith(first.RootPath, first.DataDirectory, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(first.SingleInstanceMutexName, same.SingleInstanceMutexName);
        Assert.NotEqual(first.SingleInstanceMutexName, second.SingleInstanceMutexName);
        Assert.NotEqual("FeatherDesk_SingleInstance_Mutex_BC78CF6D", first.SingleInstanceMutexName);
    }

    [Fact]
    public void DebugEnvironmentVariable_IsPartOfTheStartupContract()
    {
        string source = File.ReadAllText(TestPaths.FromRepository(
            "src/DeskBox/Services/DeskBoxDataPathService.cs"));

        Assert.Contains("DESKBOX_DEV_DATA_ROOT", source, StringComparison.Ordinal);
        Assert.Contains("#if DEBUG", source, StringComparison.Ordinal);
        Assert.Contains("ResolveConfiguredRoot", source, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("src/DeskBox/Services/SettingsService.cs")]
    [InlineData("src/DeskBox/Services/QuickCaptureStore.cs")]
    [InlineData("src/DeskBox/Services/TodoWidgetStore.cs")]
    [InlineData("src/DeskBox/Services/SearchHistoryService.cs")]
    [InlineData("src/DeskBox/Services/LegacySearchIndexCleanupService.cs")]
    [InlineData("src/DeskBox/Services/DesktopOrganizationRecoveryStore.cs")]
    public void AppOwnedStorage_UsesSharedDataRoot(string relativePath)
    {
        string source = File.ReadAllText(TestPaths.FromRepository(relativePath));

        Assert.Contains("DeskBoxDataPathService.Current", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Environment.SpecialFolder.LocalApplicationData", source, StringComparison.Ordinal);
    }

    [Fact]
    public void DebugLauncher_DefaultsToAWorktreeScopedDataRoot()
    {
        string source = File.ReadAllText(TestPaths.FromRepository("scripts/start-debug.ps1"));

        Assert.Contains("FeatherDesk-Dev", source, StringComparison.Ordinal);
        Assert.Contains("DESKBOX_DEV_DATA_ROOT", source, StringComparison.Ordinal);
        Assert.Contains("UseProductionData", source, StringComparison.Ordinal);
        Assert.Contains("ExecutablePath.StartsWith($repoRootPath", source, StringComparison.Ordinal);
    }

    [Fact]
    public void TestHosts_NeverConstructTheProductionPathOrganizerService()
    {
        // The public OrganizerService ctor hardcodes the production
        // suppression ledger and recovery journal; a test using it silently
        // reads and rewrites the real data directory and races the running
        // app. History: unisolated tests once grew the ledger to 8.4 MB and
        // left 27 quarantined corrupt backups. Every test must go through
        // TestOrganizerServices (or the internal ctor with injected paths).
        string testsRoot = TestPaths.FromRepository("tests/DeskBox.Tests");
        // Assembled from fragments so this test's own source does not carry
        // the literal it bans.
        string bannedConstruction = "new " + "OrganizerService(";
        foreach (string file in Directory.EnumerateFiles(
                     testsRoot,
                     "*.cs",
                     SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") ||
                Path.GetFileName(file) is "TestOrganizerServices.cs")
            {
                continue;
            }

            string source = File.ReadAllText(file);
            Assert.False(
                source.Contains(bannedConstruction, StringComparison.Ordinal),
                $"{file} constructs OrganizerService directly; use " +
                "TestOrganizerServices.Create so the suppression ledger and " +
                "recovery journal stay off the real data directory.");
        }
    }

    [Fact]
    public void TestHost_IsolatesSharedDataRootOffProductionProfile()
    {
        DeskBoxDataPathService current = DeskBoxDataPathService.Current;
        string productionRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FeatherDesk")));
        string tempRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        string actualRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(current.RootPath));

        Assert.True(current.IsDevelopmentRoot);
        Assert.StartsWith(tempRoot + Path.DirectorySeparatorChar, actualRoot, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(productionRoot, actualRoot, StringComparer.OrdinalIgnoreCase);
    }
}
