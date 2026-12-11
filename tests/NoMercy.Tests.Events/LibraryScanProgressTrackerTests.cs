using FluentAssertions;
using NoMercy.Events;
using NoMercy.Events.Library;
using Xunit;

namespace NoMercy.Tests.Events;

public class LibraryScanProgressTrackerTests
{
    private readonly InMemoryEventBus _bus = new();
    private readonly LibraryScanProgressTracker _tracker;

    public LibraryScanProgressTrackerTests()
    {
        _tracker = new(_bus);
    }

    private Task Queue(Ulid id) => _bus.PublishAsync(new LibraryScanQueuedEvent { LibraryId = id });

    private Task Start(Ulid id, string name) =>
        _bus.PublishAsync(new LibraryScanStartedEvent { LibraryId = id, LibraryName = name });

    private Task Complete(Ulid id, string name) =>
        _bus.PublishAsync(
            new LibraryScanCompletedEvent
            {
                LibraryId = id,
                LibraryName = name,
                ItemsFound = 3,
                Duration = TimeSpan.FromSeconds(1),
            }
        );

    [Fact]
    public async Task EveryScanChange_TellsClientsToRefetchTheScanStatus()
    {
        List<string[]> keys = [];
        _bus.Subscribe<LibraryRefreshedEvent>(
            (e, _) =>
            {
                keys.Add([.. e.QueryKey.Select(k => k?.ToString() ?? "")]);
                return Task.CompletedTask;
            }
        );
        Ulid id = Ulid.NewUlid();

        await Queue(id);
        await Start(id, "Movies");
        await Complete(id, "Movies");

        keys.Should().HaveCount(3);
        keys.Should().AllBeEquivalentTo(new[] { "libraries", "scan-status" });
    }

    [Fact]
    public void Snapshot_NothingQueued_IsNotScanning()
    {
        LibraryScanSnapshot snapshot = _tracker.Snapshot();

        snapshot.Scanning.Should().BeFalse();
        snapshot.Total.Should().Be(0);
    }

    [Fact]
    public async Task Snapshot_TwoQueuedOneDone_ReportsOneOfTwo()
    {
        Ulid first = Ulid.NewUlid();
        Ulid second = Ulid.NewUlid();

        await Queue(first);
        await Queue(second);
        await Start(first, "Movies");
        await Complete(first, "Movies");

        LibraryScanSnapshot snapshot = _tracker.Snapshot();

        snapshot.Scanning.Should().BeTrue();
        snapshot.Total.Should().Be(2);
        snapshot.Completed.Should().Be(1);
        snapshot.Libraries.Single(l => l.LibraryId == first).Name.Should().Be("Movies");
        snapshot
            .Libraries.Single(l => l.LibraryId == second)
            .State.Should()
            .Be(LibraryScanState.Queued);
    }

    [Fact]
    public async Task Snapshot_AllDone_StopsScanningAndKeepsNames()
    {
        Ulid only = Ulid.NewUlid();

        await Queue(only);
        await Start(only, "Anime");
        await Complete(only, "Anime");

        LibraryScanSnapshot snapshot = _tracker.Snapshot();

        snapshot.Scanning.Should().BeFalse();
        snapshot.Completed.Should().Be(1);
    }

    [Fact]
    public async Task Snapshot_NewScanAfterFinishedBatch_StartsFreshBatch()
    {
        Ulid old = Ulid.NewUlid();
        Ulid fresh = Ulid.NewUlid();
        await Queue(old);
        await Complete(old, "Old");

        await Queue(fresh);

        LibraryScanSnapshot snapshot = _tracker.Snapshot();

        snapshot.Total.Should().Be(1);
        snapshot.Libraries.Single().LibraryId.Should().Be(fresh);
    }

    // Stoney, 2026-12-06: the scan message was for onboarding ("why is that message showing up
    // every time i open the app now?"). A background scan nobody announced stays out of the status.
    [Fact]
    public async Task Snapshot_UnannouncedBackgroundScan_IsNotScanning()
    {
        Ulid id = Ulid.NewUlid();

        await Start(id, "Movies");

        _tracker.Snapshot().Scanning.Should().BeFalse();
        _tracker.Snapshot().Total.Should().Be(0);
    }

    [Fact]
    public async Task Snapshot_BackgroundScanDuringAnAnnouncedOne_CountsOnlyTheAnnounced()
    {
        Ulid announced = Ulid.NewUlid();
        Ulid background = Ulid.NewUlid();
        await Queue(announced);

        await Start(background, "Music");
        await Complete(background, "Music");

        LibraryScanSnapshot snapshot = _tracker.Snapshot();
        snapshot.Total.Should().Be(1);
        snapshot.Libraries.Single().LibraryId.Should().Be(announced);
    }

    [Fact]
    public async Task Snapshot_QueuedAgainWhileScanning_KeepsScanningState()
    {
        Ulid id = Ulid.NewUlid();
        await Queue(id);
        await Start(id, "Shows");

        await Queue(id);

        _tracker.Snapshot().Libraries.Single().State.Should().Be(LibraryScanState.Scanning);
    }
}
