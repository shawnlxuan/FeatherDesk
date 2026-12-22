namespace DeskBox.Tests;

public sealed class SettingsAboutContactTests
{
    [Fact]
    public void AboutSection_ShowsForkIdentityWithoutPaymentOrUploadActions()
    {
        static string Source(string file) =>
            File.ReadAllText(TestPaths.FromRepository("src/DeskBox/" + file));
        var xaml = Source("Views/SettingsWindow.xaml");
        var document = System.Xml.Linq.XDocument.Parse(xaml);
        Assert.Single(document.Descendants().Where(element =>
            element.Name.LocalName == "TextBlock" &&
            element.Attribute("Text")?.Value == "{Binding AppVersion}"));
        Assert.Contains("x:Name=\"AboutRightPanel\"", xaml);
        Assert.Contains("ms-appx:///Assets/featherdesk.png", xaml);
        Assert.Contains("Settings.Dialog.AboutMeP1", xaml);
        Assert.Contains("https://github.com/shawnlxuan/FeatherDesk", Source("ViewModels/SettingsViewModel.cs"));
        Assert.Contains("非官方", Source("Strings/zh-CN.json"));
        Assert.Contains("unofficial", Source("Strings/en-US.json"));
        Assert.DoesNotContain("FeedbackEmailButton", xaml);
        Assert.DoesNotContain("FeedbackEmail", Source("ViewModels/SettingsViewModel.AboutAndUpdates.cs"));
        Assert.DoesNotContain("ShowFeedbackDialogButton_Click", xaml);
        Assert.DoesNotContain("ShowMyFeedbackButton_Click", xaml);
        Assert.DoesNotContain("AboutWechatQrContainer", xaml);
        Assert.DoesNotContain("SupportDialogContent", xaml);
        Assert.DoesNotContain("support-wechat", Source("Views/SettingsWindow.StorageAndUpdates.cs"));
        Assert.DoesNotContain("support-alipay", Source("Views/SettingsWindow.StorageAndUpdates.cs"));
        Assert.DoesNotContain("wechat-qrcode", Source("DeskBox.csproj"));
    }
}
