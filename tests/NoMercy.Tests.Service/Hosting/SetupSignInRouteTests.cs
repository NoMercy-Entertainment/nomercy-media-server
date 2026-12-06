using NoMercy.Service.Hosting;

namespace NoMercy.Tests.Service.Hosting;

// The Launcher owns sign-in on a desktop: it shows the device code in its own window.
// A server it started must not open the browser setup page (nomercy-media-server#727).
[Trait("Category", "Unit")]
public class SetupSignInRouteTests
{
    [Fact]
    public void AServerTheLauncherStarted_OnADesktop_OpensNoBrowser_AndStartsTheDeviceCode()
    {
        SetupSignInRoute route = SetupSignInRoute.For(
            runAsService: false,
            desktop: true,
            launcherStarted: true
        );

        route.OpenSetupBrowser.Should().BeFalse();
        route.StartDeviceCode.Should().BeTrue();
    }

    [Fact]
    public void AServerStartedByHand_OnADesktop_OpensTheSetupPage()
    {
        SetupSignInRoute route = SetupSignInRoute.For(
            runAsService: false,
            desktop: true,
            launcherStarted: false
        );

        route.OpenSetupBrowser.Should().BeTrue();
        route.StartDeviceCode.Should().BeFalse();
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void AServiceOrAHeadlessServer_StartsTheDeviceCode_AndOpensNoBrowser(
        bool runAsService,
        bool desktop
    )
    {
        SetupSignInRoute route = SetupSignInRoute.For(
            runAsService,
            desktop,
            launcherStarted: false
        );

        route.OpenSetupBrowser.Should().BeFalse();
        route.StartDeviceCode.Should().BeTrue();
    }
}
