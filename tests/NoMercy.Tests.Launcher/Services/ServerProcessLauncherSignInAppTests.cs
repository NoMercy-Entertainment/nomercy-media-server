using NoMercy.Launcher.Services;
using Xunit;

namespace NoMercy.Tests.Launcher.Services;

public class ServerProcessLauncherSignInAppTests
{
    [Fact]
    public void CloseSignInApp_LeavesAnAppItDidNotOpenForSignIn()
    {
        ServerProcessLauncher launcher = new(
            () => Task.FromResult(true),
            null,
            () => false,
            _ => Task.FromResult(true)
        );

        launcher.CloseSignInApp().Should().BeFalse();
    }

    // Linux has no main window handle, so the graceful close fails and the sign-in app stayed
    // open; "Open app" then started nothing (nomercy-media-server#727 follow-up).
    [Fact]
    public void ASignInWindowThatIgnoresTheClose_IsEnded()
    {
        bool ended = false;

        bool closed = ServerProcessLauncher.CloseWindowOrEnd(() => false, () => ended = true);

        closed.Should().BeTrue();
        ended.Should().BeTrue();
    }

    [Fact]
    public void ASignInWindowThatCloses_IsNotEnded()
    {
        bool ended = false;

        bool closed = ServerProcessLauncher.CloseWindowOrEnd(() => true, () => ended = true);

        closed.Should().BeTrue();
        ended.Should().BeFalse();
    }

    [Fact]
    public async Task UnderTest_ASignIn_StartsNoRealApp()
    {
        ServerProcessLauncher launcher = new();

        (await launcher.LaunchAppSignInAsync("https://auth-dev.nomercy.tv/realms/NoMercyTV/device"))
            .Should()
            .BeFalse();
    }
}
