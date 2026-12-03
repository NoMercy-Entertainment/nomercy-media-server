using NoMercy.Launcher.Services;
using Xunit;

namespace NoMercy.Tests.Launcher.Services;

public class ServerProcessLauncherSignInAppTests
{
    [Fact]
    public void CloseSignInApp_LeavesAnAppItDidNotOpenForSignIn()
    {
        ServerProcessLauncher launcher = new(() => Task.FromResult(true), null, () => false, _ => Task.FromResult(true));

        launcher.CloseSignInApp().Should().BeFalse();
    }

    [Fact]
    public async Task UnderTest_ASignIn_StartsNoRealApp()
    {
        ServerProcessLauncher launcher = new();

        (await launcher.LaunchAppSignInAsync("https://auth-dev.nomercy.tv/realms/NoMercyTV/device")).Should().BeFalse();
    }
}
