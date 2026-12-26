using Moq;
using NoMercy.Api.Plugins;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.NmSystem.Status;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Provenance;
using NoMercy.Service.Workers;

namespace NoMercy.Tests.Service.Workers;

[Trait("Category", "Unit")]
public sealed class UpdateAnnouncerTests
{
    private sealed class MemoryConfiguration : IPluginPlatformConfiguration
    {
        public readonly Dictionary<Type, object> Records = [];

        public T? GetConfiguration<T>()
            where T : class, new() =>
            Records.TryGetValue(typeof(T), out object? r) switch
            {
                true => (T)r,
                false => null,
            };

        public Task<T?> GetConfigurationAsync<T>(CancellationToken ct = default)
            where T : class, new() => Task.FromResult(GetConfiguration<T>());

        public void SaveConfiguration<T>(T configuration)
            where T : class => Records[typeof(T)] = configuration;

        public Task SaveConfigurationAsync<T>(T configuration, CancellationToken ct = default)
            where T : class
        {
            SaveConfiguration(configuration);
            return Task.CompletedTask;
        }

        public bool HasConfiguration() => Records.Count > 0;

        public void DeleteConfiguration() => Records.Clear();

        public void Update<T>(Func<T, bool> change)
            where T : class, new()
        {
            T record = GetConfiguration<T>() ?? new();
            if (change(record))
                Records[typeof(T)] = record;
        }
    }

    private sealed class Rig
    {
        public readonly InMemoryEventBus Bus = new();
        public readonly MemoryConfiguration Config = new();
        public readonly UpdateStatus Status = new();
        public readonly List<User> Users = [];
        public readonly List<PluginInfo> Installed = [];
        public readonly List<PluginRepositoryEntry> Catalog = [];
        public readonly List<UserNotifiedEvent> Notices = [];
        public readonly Guid OwnerId = Guid.NewGuid();

        public Rig()
        {
            Bus.Subscribe<UserNotifiedEvent>(
                (notice, _) =>
                {
                    Notices.Add(notice);
                    return Task.CompletedTask;
                }
            );
        }

        public string OfferedChannel { get; init; } = PluginChannels.Stable;

        public void WithOwner() => Users.Add(new() { Id = OwnerId, Owner = true });

        public void AddPlugin(string installed, params string[] offered)
        {
            Ulid id = Ulid.NewUlid();
            Installed.Add(
                new()
                {
                    Id = id,
                    Name = "Example plugin",
                    Description = "d",
                    Version = Version.Parse(installed),
                    Status = default,
                }
            );
            Catalog.Add(
                new()
                {
                    Id = id,
                    Name = "Example plugin",
                    Description = "d",
                    Versions = offered
                        .Select(v => new PluginVersionEntry
                        {
                            Version = v,
                            Channel = OfferedChannel,
                            DownloadUrl = "https://example.invalid/a.zip",
                        })
                        .ToList(),
                }
            );
        }

        public UpdateAnnouncer Build()
        {
            Mock<IUserCache> cache = new();
            cache.SetupGet(c => c.Users).Returns(Users);
            Mock<IPluginManager> manager = new();
            manager.Setup(m => m.GetInstalledPlugins()).Returns(Installed);
            Mock<IPluginRepository> repository = new();
            repository.Setup(r => r.GetAvailablePlugins()).Returns(Catalog);
            Mock<IPluginInstallSourceStore> sources = new();
            sources
                .Setup(store => store.ChannelOf(It.IsAny<Ulid>()))
                .Returns(PluginChannels.Stable);
            return new(
                Bus,
                cache.Object,
                manager.Object,
                repository.Object,
                Config,
                Status,
                sources.Object
            );
        }
    }

    [Fact]
    public async Task AnnounceAsync_AListingWithOnlyBetas_AnnouncesItsNewestBeta()
    {
        Rig rig = new() { OfferedChannel = PluginChannels.Beta };
        rig.WithOwner();
        rig.AddPlugin("1.0.0", "1.1.0-beta.1");

        await rig.Build().AnnounceAsync(CancellationToken.None);

        UserNotifiedEvent notice = Assert.Single(rig.Notices);
        Assert.Equal(new object[] { "Example plugin", "1.1.0-beta.1" }, notice.Args);
    }

    [Fact]
    public async Task AnnounceAsync_NewerPluginVersion_SendsOnePluginNoticeToTheOwner()
    {
        Rig rig = new();
        rig.WithOwner();
        rig.AddPlugin("1.0.0", "1.0.0", "1.2.0");

        await rig.Build().AnnounceAsync(CancellationToken.None);

        UserNotifiedEvent notice = Assert.Single(rig.Notices);
        Assert.Equal("notifications.plugin_update.title", notice.TitleKey);
        Assert.Equal("notifications.plugin_update.message", notice.MessageKey);
        Assert.Equal(new object[] { "Example plugin", "1.2.0" }, notice.Args);
        Assert.Equal("info", notice.Type);
        Assert.Equal("/dashboard/plugins", notice.Route);
        Assert.Equal(rig.OwnerId, notice.UserId);
    }

    [Fact]
    public async Task AnnounceAsync_SameVersionTwiceOrAfterRestart_SendsOnlyOnce()
    {
        Rig rig = new();
        rig.WithOwner();
        rig.AddPlugin("1.0.0", "1.2.0");

        await rig.Build().AnnounceAsync(CancellationToken.None);
        await rig.Build().AnnounceAsync(CancellationToken.None);

        Assert.Single(rig.Notices);
    }

    [Fact]
    public async Task AnnounceAsync_TwoChecksAtOnce_SendOnlyOnce()
    {
        Rig rig = new();
        rig.WithOwner();
        rig.AddPlugin("1.0.0", "1.2.0");
        rig.Bus.Subscribe<UserNotifiedEvent>((_, ct) => Task.Delay(50, ct));
        UpdateAnnouncer announcer = rig.Build();

        await Task.WhenAll(
            announcer.AnnounceAsync(CancellationToken.None),
            announcer.AnnounceAsync(CancellationToken.None)
        );

        Assert.Single(rig.Notices);
    }

    [Fact]
    public async Task AnnounceAsync_LaterVersionAfterAnAnnouncedOne_SendsAgain()
    {
        Rig rig = new();
        rig.WithOwner();
        rig.AddPlugin("1.0.0", "1.2.0");
        await rig.Build().AnnounceAsync(CancellationToken.None);

        rig.Catalog[0]
            .Versions.Add(
                new() { Version = "1.3.0", DownloadUrl = "https://example.invalid/b.zip" }
            );
        await rig.Build().AnnounceAsync(CancellationToken.None);

        Assert.Equal(2, rig.Notices.Count);
        Assert.Equal("1.3.0", rig.Notices[1].Args![1]);
    }

    [Fact]
    public async Task AnnounceAsync_NoOwnerYet_SendsNothingAndAnnouncesWhenOwnerAppears()
    {
        Rig rig = new();
        rig.AddPlugin("1.0.0", "1.2.0");
        rig.Status.UpdateAvailable = true;
        rig.Status.LatestVersion = "9.9.9";

        await rig.Build().AnnounceAsync(CancellationToken.None);
        Assert.Empty(rig.Notices);

        rig.WithOwner();
        await rig.Build().AnnounceAsync(CancellationToken.None);

        Assert.Equal(2, rig.Notices.Count);
    }

    [Fact]
    public async Task AnnounceAsync_PluginAlreadyCurrent_SendsNothing()
    {
        Rig rig = new();
        rig.WithOwner();
        rig.AddPlugin("1.2.0", "1.2.0", "1.1.0");

        await rig.Build().AnnounceAsync(CancellationToken.None);

        Assert.Empty(rig.Notices);
    }

    [Fact]
    public async Task AnnounceAsync_NewerServerVersion_SendsOneServerNoticeOnce()
    {
        Rig rig = new();
        rig.WithOwner();
        rig.Status.UpdateAvailable = true;
        rig.Status.LatestVersion = "9.9.9";

        await rig.Build().AnnounceAsync(CancellationToken.None);
        await rig.Build().AnnounceAsync(CancellationToken.None);

        UserNotifiedEvent notice = Assert.Single(rig.Notices);
        Assert.Equal("notifications.server_update.title", notice.TitleKey);
        Assert.Equal("notifications.server_update.message", notice.MessageKey);
        Assert.Equal(new object[] { "9.9.9" }, notice.Args);
        Assert.Equal("info", notice.Type);
        Assert.Equal("/dashboard/system", notice.Route);
    }

    [Fact]
    public async Task AnnounceAsync_LaterServerVersion_SendsAgain()
    {
        Rig rig = new();
        rig.WithOwner();
        rig.Status.UpdateAvailable = true;
        rig.Status.LatestVersion = "9.9.9";
        await rig.Build().AnnounceAsync(CancellationToken.None);

        rig.Status.LatestVersion = "9.9.10";
        await rig.Build().AnnounceAsync(CancellationToken.None);

        Assert.Equal(2, rig.Notices.Count);
    }
}
