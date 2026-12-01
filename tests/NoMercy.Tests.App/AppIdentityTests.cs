using NoMercy.App;
using Xunit;

namespace NoMercy.Tests.App;

public class AppIdentityTests
{
    [Fact]
    public void Script_DeclaresTheAppByNameVersionAndPlatform()
    {
        string script = AppIdentity.Script("0.1.707", "windows");

        script.Should().Be(
            "<script>window.nomercyApp=Object.freeze({name:\"NoMercy App\",version:\"0.1.707\",platform:\"windows\"})</script>"
        );
    }

    [Fact]
    public void Script_EscapesTheValuesAsJsonStrings()
    {
        string script = AppIdentity.Script("1\"</script>", "linux");

        script.Should().NotContain("1\"</script>");
    }
}
