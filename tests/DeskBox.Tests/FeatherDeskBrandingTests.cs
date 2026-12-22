using DeskBox.Helpers;
using DeskBox.Models;
using DeskBox.Services;

namespace DeskBox.Tests;

public sealed class FeatherDeskBrandingTests
{
    [Fact]
    public void ProductAndIconReferencesUseTheForkAssets()
    {
        Assert.Equal("FeatherDesk", typeof(App).Assembly.GetName().Name);
        Assert.Equal("FeatherDesk.exe", AppExecutablePath.MainExecutableFileName);
        Assert.Equal("featherdesk.png", Path.GetFileName(AppBranding.LogoImageUri.AbsolutePath));
        foreach (var icon in new[] { AppBranding.LogoIconPath, AppBranding.TrayIconDarkPath, AppBranding.TrayIconLightPath })
        {
            var name = Path.GetFileName(icon);
            Assert.StartsWith("featherdesk", name);
            var bytes = File.ReadAllBytes(TestPaths.FromRepository($"src/DeskBox/Assets/{name}"));
            Assert.Equal(1, BitConverter.ToUInt16(bytes, 2));
            int count = BitConverter.ToUInt16(bytes, 4);
            Assert.InRange(count, 2, 32);
            var sizes = Enumerable.Range(0, count).Select(i => (int)bytes[6 + 16 * i]).ToArray();
            Assert.Contains(16, sizes);
            Assert.Contains(0, sizes); // ICO encodes a 256-pixel edge as zero.
        }
    }

    [Theory]
    [InlineData("https://raw.githubusercontent.com/shawnlxuan/FeatherDesk/main/catalog/widgets.v1.json", true)]
    [InlineData("https://raw.githubusercontent.com/shawnlxuan/FeatherDesk-extra/main/catalog/prompts.v1.json", false)]
    [InlineData("https://raw.githubusercontent.com/Tianyu199509/DeskBox/main/catalog/widgets.v1.json", false)]
    [InlineData("https://deskbox.fun/widgets/prompts.v1.json", false)]
    [InlineData("https://api.deskbox.fun/", false)]
    public void OnlyTrustThisForkForBuiltInCatalogRequests(string address, bool expected) =>
        Assert.Equal(expected, CustomWidgetNetworkSecurity.IsTrustedOfficialRemoteHost(new Uri(address)));

    [Fact]
    public void NoDefaultFeedbackServerOrUpstreamUpdateChannel()
    {
        Assert.Empty(FeedbackService.DefaultApiBaseUrl);
        Assert.StartsWith("https://github.com/shawnlxuan/FeatherDesk/releases/", AppUpdateService.DefaultManifestUrl);
        Assert.StartsWith("https://api.github.com/repos/shawnlxuan/FeatherDesk/", AppUpdateService.DefaultGitHubLatestReleaseApiUrl);
        var window = File.ReadAllText(TestPaths.FromRepository("src/DeskBox/Views/SettingsWindow.xaml"));
        Assert.DoesNotContain("ShowFeedbackDialogButton_Click", window);
        Assert.DoesNotContain("SupportDeskBoxDialog", window);
    }
}
