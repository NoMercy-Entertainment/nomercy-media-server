using NoMercy.NmSystem.SystemCalls;
using Xunit;

namespace NoMercy.Tests.Api.Services;

[Trait("Category", "Unit")]
public class LauncherStartedTests
{
    [Fact]
    public void TheLauncherMark_MeansTheLauncherStartedThisServer() =>
        ServerRestartPlan
            .IsLauncherStarted(name =>
                name switch
                {
                    "NOMERCY_SUPERVISOR" => "launcher",
                    _ => null,
                }
            )
            .Should()
            .BeTrue();

    [Fact]
    public void Systemd_IsASupervisor_ButNotTheLauncher()
    {
        Func<string, string?> env = name =>
            name switch
            {
                "INVOCATION_ID" => "abc",
                _ => null,
            };

        ServerRestartPlan.IsSupervised(env).Should().BeTrue();
        ServerRestartPlan.IsLauncherStarted(env).Should().BeFalse();
    }
}
