// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NoMercy.MediaProcessing.Libraries;

namespace NoMercy.Tests.MediaProcessing.Libraries;

/// <summary>The watched time is stored only once watchers run and scans are queued.</summary>
[Trait("Category", "Unit")]
public sealed class LibraryWatchTimeServiceTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly InMemoryConfigurationStore _store = new();
    private readonly FakeTimeProvider _clock = new(Start);
    private readonly LibraryWatchProgress _progress = new();
    private readonly LibraryWatchTimeService _service;

    public LibraryWatchTimeServiceTests() =>
        _service = new(
            _progress,
            new LibraryWatchTime(_store, _clock),
            NullLogger<LibraryWatchTimeService>.Instance,
            _clock
        );

    public void Dispose() => _service.Dispose();

    private string? Stored => _store.GetValue(LibraryWatchTime.LastWatchedKey);

    private async Task<bool> StoredBecomesAsync(string expected)
    {
        for (int attempt = 0; attempt < 200 && Stored != expected; attempt++)
            await Task.Delay(10);
        return Stored == expected;
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task StopAsync_WatchersOrScansNotReady_KeepsTheStoredTime(
        bool watching,
        bool queued
    )
    {
        await _service.StartAsync(CancellationToken.None);
        if (watching)
            _progress.WatchersStarted();
        if (queued)
            _progress.ScansQueued();
        await Task.Delay(100);

        await _service.StopAsync(CancellationToken.None);

        Stored.Should().BeNull();
    }

    [Fact]
    public async Task ExecuteAsync_WatchingAndQueued_StoresNowAndAgainEveryHeartbeat()
    {
        await _service.StartAsync(CancellationToken.None);
        _progress.WatchersStarted();
        _progress.ScansQueued();
        (await StoredBecomesAsync("2030-01-01T12:00:00.0000000Z")).Should().BeTrue();

        _clock.Advance(TimeSpan.FromMinutes(5));

        (await StoredBecomesAsync("2030-01-01T12:05:00.0000000Z")).Should().BeTrue();
        await _service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task StopAsync_WhileWatching_StoresTheStopTime()
    {
        await _service.StartAsync(CancellationToken.None);
        _progress.WatchersStarted();
        _progress.ScansQueued();
        (await StoredBecomesAsync("2030-01-01T12:00:00.0000000Z")).Should().BeTrue();
        _clock.Advance(TimeSpan.FromMinutes(2));

        await _service.StopAsync(CancellationToken.None);

        Stored.Should().Be("2030-01-01T12:02:00.0000000Z");
    }
}
