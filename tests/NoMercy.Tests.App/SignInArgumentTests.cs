using NoMercy.App;
using Xunit;

namespace NoMercy.Tests.App;

public class SignInArgumentTests
{
    [Theory]
    [InlineData("https://auth.nomercy.tv/realms/NoMercyTV/device?user_code=ABCD-EFGH")]
    [InlineData("https://auth-dev.nomercy.tv/realms/NoMercyTV/device?user_code=ABCD-EFGH")]
    public void Parse_AcceptsTheNoMercySignInPage(string url)
    {
        SignInArgument.Parse(["--sign-in", url]).Should().Be(url);
        SignInArgument.Parse([$"--sign-in={url}"]).Should().Be(url);
    }

    [Theory]
    [InlineData("http://auth.nomercy.tv/realms/NoMercyTV/device")]
    [InlineData("https://auth.nomercy.tv.example.com/device")]
    [InlineData("https://example.com/?next=auth.nomercy.tv")]
    [InlineData("file:///C:/Windows/win.ini")]
    [InlineData("not a url")]
    public void Parse_RefusesAnythingElse(string url)
    {
        SignInArgument.Parse(["--sign-in", url]).Should().BeNull();
    }

    [Fact]
    public void Parse_IsNull_WithoutTheArgument()
    {
        SignInArgument.Parse(["--route", "/home"]).Should().BeNull();
    }
}
