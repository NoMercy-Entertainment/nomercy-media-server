using NoMercy.App;
using Xunit;

namespace NoMercy.Tests.App;

public class AppIdentityTests
{
    // InfiniFrame replaces the engine agent with "InfiniFrame WebView" and cannot read it back,
    // so the app states the engine agent itself; the web app's parser needs the OS and browser in it.
    [Fact]
    public void EngineAgent_OnWindows_IsTheEdgeWebViewAgentOfTheInstalledRuntime()
    {
        // Chromium reduces the agent to the major version: "<major>.0.0.0".
        string reduced = string.Join('.', "158", "0", "0", "0");
        AppIdentity
            .EngineAgent(AppPlatform.Windows, "158.0.4370")
            .Should()
            .Be(
                $"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/{reduced} Safari/537.36 Edg/{reduced}"
            );
    }

    [Theory]
    [InlineData(
        AppPlatform.MacOs,
        "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko)"
    )]
    [InlineData(
        AppPlatform.Linux,
        "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/605.1.15 (KHTML, like Gecko)"
    )]
    public void EngineAgent_OnWebKit_IsTheWebKitAgent(AppPlatform platform, string expected)
    {
        AppIdentity.EngineAgent(platform, null).Should().Be(expected);
    }

    [Fact]
    public void EngineAgent_OnWindowsWithoutAKnownRuntime_StillNamesWindowsAndEdge()
    {
        AppIdentity
            .EngineAgent(AppPlatform.Windows, null)
            .Should()
            .Contain("Windows NT 10.0")
            .And.Contain("Edg/");
    }

    [Theory]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Edg/1")]
    [InlineData("Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/605.1.15 (KHTML, like Gecko)")]
    [InlineData(
        "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko)"
    )]
    public void WithToken_AppendsTheAppTokenToTheEnginesOwnAgent(string engineAgent)
    {
        AppIdentity
            .WithToken(engineAgent, "0.1.707")
            .Should()
            .Be($"{engineAgent} NoMercyApp/0.1.707");
    }

    [Fact]
    public void WithToken_LeavesAnAgentThatAlreadyCarriesTheToken()
    {
        AppIdentity.WithToken("Mozilla/5.0 NoMercyApp/0.1.707", "0.1.707").Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void WithToken_ChangesNothing_WhenTheEngineGaveNoAgent(string? engineAgent)
    {
        AppIdentity.WithToken(engineAgent, "0.1.707").Should().BeNull();
    }
}
