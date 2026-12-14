using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NoMercy.Api.Controllers.V1.Dashboard.Plugins;
using NoMercy.Api.DashboardWrites;
using NoMercy.Authorization;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.UserData;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

/// <summary>The shared writes answer what the old routes answered, for the same made-up data.</summary>
[Trait("Category", "Unit")]
public sealed class PluginHostWritesTests
{
    private static readonly Ulid Plugin = Ulid.Parse("01JCCCCCCCCCCCCCCCCCCCCCCC");
    private static readonly Guid Owner = Guid.Parse("00000000-0000-4000-8000-0000000000a1");
    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-0000000000b2");

    private static ClaimsPrincipal Caller(Guid id) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], "test"));

    [Fact]
    public async Task Add_ABlankName_IsInvalidWithTheOldRoutesWords()
    {
        PluginWrite write = await new PluginRepositoryWrites(Mock.Of<IPluginRepository>())
            .Add("  ", "https://example.com/index.json", default);

        write.Status.Should().Be(PluginWriteStatus.Invalid);
        write.Message.Should().Be("A repository needs a name");
    }

    [Theory]
    [InlineData("file:///etc/passwd")]
    [InlineData("ftp://example.com/index.json")]
    [InlineData("not an address")]
    public async Task Add_AnAddressThatIsNotHttp_IsRefusedAndReadsNothing(string url)
    {
        Mock<IPluginRepository> repository = new();

        PluginWrite write = await new PluginRepositoryWrites(repository.Object)
            .Add("Example", url, default);

        write.Message.Should().Be("A repository URL must be http or https");
        repository.Verify(
            value => value.AddRepositoryAsync(It.IsAny<string>(), It.IsAny<string>(), default),
            Times.Never
        );
    }

    [Fact]
    public async Task Remove_TheOfficialRepository_IsAConflict()
    {
        Mock<IPluginRepository> repository = new();
        repository
            .Setup(value => value.RemoveRepositoryAsync("official", default))
            .ThrowsAsync(new OfficialRepositoryProtectedException("official"));

        PluginWrite write = await new PluginRepositoryWrites(repository.Object).Remove("official", default);

        write.Status.Should().Be(PluginWriteStatus.Conflict);
    }

    [Fact]
    public async Task Remove_AnUnknownRepository_IsNotFound()
    {
        Mock<IPluginRepository> repository = new();
        repository
            .Setup(value => value.RemoveRepositoryAsync("missing", default))
            .ThrowsAsync(new InvalidOperationException("No such repository"));

        PluginWrite write = await new PluginRepositoryWrites(repository.Object).Remove("missing", default);

        write.Status.Should().Be(PluginWriteStatus.NotFound);
    }

    [Fact]
    public async Task TheOldRepositoryRoute_SendsTheWritesAnswerAsItsOwnProblem()
    {
        Mock<IPluginRepository> repository = new();
        repository
            .Setup(value => value.RemoveRepositoryAsync("missing", default))
            .ThrowsAsync(new InvalidOperationException("No such repository"));

        IActionResult result = await PluginControllers
            .Repository(repository.Object)
            .Remove("missing", default);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(404);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void SetMode_WithLessThanOneDay_IsInvalid(int days)
    {
        PluginWrite write = new PluginOfflineWrites().SetMode(true, days);

        write.Status.Should().Be(PluginWriteStatus.Invalid);
        write.Message.Should().Contain("at least one day");
    }

    private static PluginInfo Known() =>
        new()
        {
            Id = Plugin,
            Name = "Example plugin",
            Description = "",
            Version = new(1, 0, 0),
            Status = PluginStatus.Active,
        };

    private static PluginUserDataWrites UserData(bool manages, bool pluginExists)
    {
        Mock<IMediaAuthorizationPolicy> policy = new();
        policy
            .Setup(value => value.Holds(It.IsAny<ClaimsPrincipal?>(), MediaPermissionKeys.PluginsManage))
            .Returns(manages);
        Mock<IPluginManager> plugins = new();
        plugins
            .Setup(value => value.GetPluginInfo(Plugin))
            .Returns(pluginExists switch { true => Known(), false => null });

        return new(plugins.Object, policy.Object, null!);
    }

    [Fact]
    public void Delete_SomebodyElsesData_WithoutTheRight_IsForbidden()
    {
        PluginWrite write = UserData(manages: false, pluginExists: true).Delete(Caller(Owner), Plugin, Other);

        write.Status.Should().Be(PluginWriteStatus.Forbidden);
        write.Message.Should().Be("That is not your account");
    }

    [Fact]
    public void Delete_OfAnUnknownPlugin_IsNotFound()
    {
        PluginWrite write = UserData(manages: false, pluginExists: false).Delete(Caller(Owner), Plugin, Owner);

        write.Status.Should().Be(PluginWriteStatus.NotFound);
    }

    [Fact]
    public void Refuse_OwnDataOfAKnownPlugin_IsAllowed()
    {
        UserData(manages: false, pluginExists: true).Refuse(Caller(Owner), Plugin, Owner).Should().BeNull();
    }

    [Fact]
    public void PluginWrite_EnsureOfADoneWrite_ThrowsNothing()
    {
        Action act = PluginWrite.Done("fine").Ensure;

        act.Should().NotThrow();
    }
}
