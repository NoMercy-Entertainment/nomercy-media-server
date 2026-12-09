using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Api.Plugins;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Service.Workers;

namespace NoMercy.Tests.Service.Workers;

[Trait("Category", "Unit")]
public sealed class PeriodicUpdateCheckRunTests
{
    [Fact]
    public void CheckInterval_IsSixHours()
    {
        Assert.Equal(TimeSpan.FromHours(6), PeriodicUpdateCheckService.CheckInterval);
    }

    [Fact]
    public async Task RunOnceAsync_CatalogueRefreshFails_StillChecksServerAndAnnounces()
    {
        Mock<IUpdateChecker> checker = new();
        Mock<IPluginRepository> repository = new();
        repository
            .Setup(r => r.RefreshAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("offline"));
        Mock<IUpdateAnnouncer> announcer = new();
        PeriodicUpdateCheckService service = new(
            checker.Object,
            repository.Object,
            announcer.Object,
            NullLogger<PeriodicUpdateCheckService>.Instance
        );

        await service.RunOnceAsync(CancellationToken.None);

        checker.Verify(c => c.IsUpdateAvailableAsync(), Times.Once);
        announcer.Verify(a => a.AnnounceAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RunOnceAsync_ServerCheckFails_StillRefreshesCatalogueAndAnnounces()
    {
        Mock<IUpdateChecker> checker = new();
        checker.Setup(c => c.IsUpdateAvailableAsync()).ThrowsAsync(new InvalidOperationException());
        Mock<IPluginRepository> repository = new();
        Mock<IUpdateAnnouncer> announcer = new();
        PeriodicUpdateCheckService service = new(
            checker.Object,
            repository.Object,
            announcer.Object,
            NullLogger<PeriodicUpdateCheckService>.Instance
        );

        await service.RunOnceAsync(CancellationToken.None);

        repository.Verify(r => r.RefreshAsync(It.IsAny<CancellationToken>()), Times.Once);
        announcer.Verify(a => a.AnnounceAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
