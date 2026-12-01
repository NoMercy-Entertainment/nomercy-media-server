using NoMercy.App;
using Xunit;

namespace NoMercy.Tests.App;

public class AppIdentityTests
{
    [Fact]
    public void UserAgent_IsTheEdgeWebView2AgentWithTheAppTokenAppended()
    {
        const string major = "131";
        string? userAgent = AppIdentity.UserAgent(true, $"{major}.0.2903.70", "0.1.707");

        userAgent.Should().Be(
            $"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/{major}.0.0.0 Safari/537.36 Edg/{major}.0.0.0 NoMercyApp/0.1.707"
        );
    }

    [Fact]
    public void UserAgent_KeepsTheEngineDefault_WhenTheRuntimeVersionIsUnknown()
    {
        AppIdentity.UserAgent(true, null, "0.1.707").Should().BeNull();
    }

    [Fact]
    public void UserAgent_KeepsTheEngineDefault_OffWindows()
    {
        AppIdentity.UserAgent(false, "131.0.2903.70", "0.1.707").Should().BeNull();
    }
}
