using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.MediaProcessing.Libraries;
using NoMercy.NmSystem.Domain;
using NoMercyQueue.Core.Interfaces;

namespace NoMercy.Tests.MediaProcessing.Libraries;

/// <summary>A library with an auto-refresh interval is rescanned on that interval; one without is not.</summary>
[Trait("Category", "Unit")]
public sealed class LibraryAutoRefreshCronJobTests : IDisposable
{
    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<MediaContext> _options;
    private readonly ManualClock _clock = new();
    private readonly Mock<JobDispatcher> _dispatcher = new();
    private readonly Dictionary<string, string> _settings = new();
    private readonly Mock<IConfigurationStore> _store = new();
    private readonly LibraryAutoRefreshState _state;

    public LibraryAutoRefreshCronJobTests()
    {
        _store
            .Setup(s => s.GetValue(It.IsAny<string>()))
            .Returns((string key) => _settings.GetValueOrDefault(key));
        _store
            .Setup(s => s.SetValue(It.IsAny<string>(), It.IsAny<string>()))
            .Callback((string key, string value) => _settings[key] = value);
        _state = new(_store.Object);
        _connection = new("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options;
        using MediaContext context = new(_options);
        context.Database.EnsureCreated();
        _settings[LibraryAutoRefreshSettings.MinMinutesKey] = "1";
    }

    [Fact]
    public async Task Default_floor_is_one_day_so_a_30_minute_library_scans_daily()
    {
        _settings.Remove(LibraryAutoRefreshSettings.MinMinutesKey);
        Ulid id = await AddLibrary(30);
        LibraryAutoRefreshCronJob job = CreateJob();

        await Tick(job, 0);
        await Tick(job, 1439);
        _dispatcher.Verify(d => d.DispatchJob<LibraryScanJob>(id, false), Times.Never);

        await Tick(job, 1);
        _dispatcher.Verify(d => d.DispatchJob<LibraryScanJob>(id, false), Times.Once);
    }

    public void Dispose() => _connection.Dispose();

    private async Task<Ulid> AddLibrary(int interval)
    {
        Library library = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Test " + interval,
            Type = MediaTypes.MovieMediaType,
            AutoRefreshInterval = interval,
        };
        await using MediaContext context = new(_options);
        context.Libraries.Add(library);
        await context.SaveChangesAsync();
        return library.Id;
    }

    private async Task SetInterval(Ulid id, int interval)
    {
        await using MediaContext context = new(_options);
        await context
            .Libraries.Where(l => l.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.AutoRefreshInterval, interval));
    }

    private LibraryAutoRefreshCronJob CreateJob(LibraryAutoRefreshState? state = null)
    {
        Mock<IDbContextFactory<MediaContext>> factory = new();
        factory
            .Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new(_options));
        return new(
            factory.Object,
            _dispatcher.Object,
            new LibraryAutoRefreshSettings(_store.Object),
            state ?? _state,
            _clock,
            NullLogger<LibraryAutoRefreshCronJob>.Instance
        );
    }

    private async Task Tick(LibraryAutoRefreshCronJob job, int minutesLater)
    {
        _clock.Advance(TimeSpan.FromMinutes(minutesLater));
        await job.RunAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Library_with_an_interval_is_scanned_when_the_interval_has_passed()
    {
        Ulid id = await AddLibrary(30);
        LibraryAutoRefreshCronJob job = CreateJob();

        await Tick(job, 0);
        await Tick(job, 29);
        _dispatcher.Verify(d => d.DispatchJob<LibraryScanJob>(id, false), Times.Never);

        await Tick(job, 1);
        _dispatcher.Verify(d => d.DispatchJob<LibraryScanJob>(id, false), Times.Once);

        await Tick(job, 1);
        _dispatcher.Verify(d => d.DispatchJob<LibraryScanJob>(id, false), Times.Once);
    }

    [Fact]
    public async Task RunAsync_RestartWithinAWeekOfTheLastFullScan_DoesNotScanAfterTheStart()
    {
        _settings.Remove(LibraryAutoRefreshSettings.MinMinutesKey);
        Ulid id = await AddLibrary(30);
        await Tick(CreateJob(), 0);
        _clock.Advance(TimeSpan.FromDays(6));

        LibraryAutoRefreshCronJob restarted = CreateJob(new(_store.Object));
        await Tick(restarted, 0);
        await Tick(restarted, 120);

        _dispatcher.Verify(d => d.DispatchJob<LibraryScanJob>(id, false), Times.Never);
    }

    [Fact]
    public async Task RunAsync_RestartAWeekAfterTheLastFullScan_ScansOnceTheServerIsUpForAnHour()
    {
        _settings.Remove(LibraryAutoRefreshSettings.MinMinutesKey);
        Ulid id = await AddLibrary(30);
        await Tick(CreateJob(), 0);
        _clock.Advance(TimeSpan.FromDays(7));

        LibraryAutoRefreshCronJob restarted = CreateJob(new(_store.Object));
        await Tick(restarted, 0);
        await Tick(restarted, 59);
        _dispatcher.Verify(d => d.DispatchJob<LibraryScanJob>(id, false), Times.Never);

        await Tick(restarted, 1);
        _dispatcher.Verify(d => d.DispatchJob<LibraryScanJob>(id, false), Times.Once);
    }

    [Fact]
    public async Task RunAsync_FailedDispatch_KeepsTheTimeOfTheLastFullScan()
    {
        Ulid id = await AddLibrary(30);
        _dispatcher
            .Setup(d => d.DispatchJob<LibraryScanJob>(id, false))
            .Throws(new InvalidOperationException("queue unavailable"));
        LibraryAutoRefreshCronJob job = CreateJob();
        await Tick(job, 0);

        await Tick(job, 30);

        _settings[LibraryAutoRefreshState.LastFullScanKeyPrefix + id]
            .Should()
            .Be("2030-01-01T00:00:00.0000000Z");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task Library_without_a_usable_interval_is_never_scanned(int interval)
    {
        Ulid id = await AddLibrary(interval);
        LibraryAutoRefreshCronJob job = CreateJob();

        await Tick(job, 0);
        await Tick(job, 100000);

        _dispatcher.Verify(d => d.DispatchJob<LibraryScanJob>(id, false), Times.Never);
    }

    [Fact]
    public async Task Interval_below_the_minimum_setting_is_raised_to_it()
    {
        Ulid id = await AddLibrary(1);
        _settings[LibraryAutoRefreshSettings.MinMinutesKey] = "10";
        LibraryAutoRefreshCronJob job = CreateJob();

        await Tick(job, 0);
        await Tick(job, 9);
        _dispatcher.Verify(d => d.DispatchJob<LibraryScanJob>(id, false), Times.Never);

        await Tick(job, 1);
        _dispatcher.Verify(d => d.DispatchJob<LibraryScanJob>(id, false), Times.Once);
    }

    [Fact]
    public async Task Interval_above_the_maximum_setting_is_lowered_to_it()
    {
        Ulid id = await AddLibrary(5000);
        _settings[LibraryAutoRefreshSettings.MaxMinutesKey] = "60";
        LibraryAutoRefreshCronJob job = CreateJob();

        await Tick(job, 0);
        await Tick(job, 60);

        _dispatcher.Verify(d => d.DispatchJob<LibraryScanJob>(id, false), Times.Once);
    }

    [Fact]
    public async Task Clearing_the_interval_stops_the_schedule()
    {
        Ulid id = await AddLibrary(30);
        LibraryAutoRefreshCronJob job = CreateJob();
        await Tick(job, 0);

        await SetInterval(id, 0);
        await Tick(job, 120);

        _dispatcher.Verify(d => d.DispatchJob<LibraryScanJob>(id, false), Times.Never);
        Assert.False(_state.IsTracked(id));
    }

    [Fact]
    public async Task Changing_the_interval_applies_the_new_one()
    {
        Ulid id = await AddLibrary(60);
        LibraryAutoRefreshCronJob job = CreateJob();
        await Tick(job, 0);

        await SetInterval(id, 10);
        await Tick(job, 10);

        _dispatcher.Verify(d => d.DispatchJob<LibraryScanJob>(id, false), Times.Once);
    }

    [Fact]
    public async Task Deleted_library_is_dropped_without_a_scan()
    {
        Ulid id = await AddLibrary(30);
        LibraryAutoRefreshCronJob job = CreateJob();
        await Tick(job, 0);

        await using (MediaContext context = new(_options))
            await context.Libraries.Where(l => l.Id == id).ExecuteDeleteAsync();
        await Tick(job, 60);

        _dispatcher.Verify(d => d.DispatchJob<LibraryScanJob>(id, false), Times.Never);
        Assert.False(_state.IsTracked(id));
    }

    [Fact]
    public async Task Failed_dispatch_for_one_library_does_not_stop_the_others()
    {
        Ulid bad = await AddLibrary(30);
        Ulid good = await AddLibrary(30);
        _dispatcher
            .Setup(d => d.DispatchJob<LibraryScanJob>(bad, false))
            .Throws(new InvalidOperationException("queue unavailable"));
        LibraryAutoRefreshCronJob job = CreateJob();

        await Tick(job, 0);
        await Tick(job, 30);

        _dispatcher.Verify(d => d.DispatchJob<LibraryScanJob>(good, false), Times.Once);
    }
}
