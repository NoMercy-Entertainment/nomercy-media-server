using NoMercy.App;
using Xunit;

namespace NoMercy.Tests.App;

public class AppIdentityTests
{
    [Theory]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Edg/1")]
    [InlineData("Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/605.1.15 (KHTML, like Gecko)")]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko)")]
    public void WithToken_AppendsTheAppTokenToTheEnginesOwnAgent(string engineAgent)
    {
        AppIdentity.WithToken(engineAgent, "0.1.707").Should().Be($"{engineAgent} NoMercyApp/0.1.707");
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
