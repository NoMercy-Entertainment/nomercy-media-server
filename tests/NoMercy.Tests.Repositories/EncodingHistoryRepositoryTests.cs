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

using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Encoder;
using NoMercy.Tests.Repositories.Infrastructure;

namespace NoMercy.Tests.Repositories;

[Trait("Category", "Characterization")]
public class EncodingHistoryRepositoryTests : IDisposable
{
    private readonly MediaContext _context;
    private readonly EncodingHistoryQueries _repository;
    private readonly EncodingHistoryEdits _edits;

    public EncodingHistoryRepositoryTests()
    {
        _context = TestMediaContextFactory.CreateSeededContext();
        _repository = new(SameDatabase.As(_context));
        _edits = new(SameDatabase.As(_context));
    }

    [Fact]
    public async Task AddAsync_PersistsEntry()
    {
        EncodingHistory entry = Build();

        await _edits.AddAsync(entry);

        EncodingHistory? loaded = await _repository.GetByIdAsync(entry.Id);
        Assert.NotNull(loaded);
        Assert.Equal(entry.InputPath, loaded!.InputPath);
        Assert.Equal(entry.ProfileName, loaded.ProfileName);
    }

    [Fact]
    public async Task GetRecentAsync_OrdersNewestFirst()
    {
        EncodingHistory older = Build(
            profileName: "older",
            createdAt: new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
        );
        EncodingHistory newer = Build(
            profileName: "newer",
            createdAt: new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc)
        );

        await _edits.AddAsync(older);
        await _edits.AddAsync(newer);

        List<EncodingHistory> page = await _repository.GetRecentAsync(pageSize: 10, pageIndex: 0);

        Assert.Equal("newer", page[0].ProfileName);
        Assert.Equal("older", page[1].ProfileName);
    }

    [Fact]
    public async Task GetRecentAsync_PaginatesCorrectly()
    {
        for (int i = 0; i < 15; i++)
            await _edits.AddAsync(
                Build(profileName: $"profile-{i:D2}", createdAt: DateTime.UtcNow.AddMinutes(i))
            );

        List<EncodingHistory> page1 = await _repository.GetRecentAsync(pageSize: 5, pageIndex: 0);
        List<EncodingHistory> page2 = await _repository.GetRecentAsync(pageSize: 5, pageIndex: 1);

        Assert.Equal(5, page1.Count);
        Assert.Equal(5, page2.Count);
        Assert.DoesNotContain(page1.Select(p => p.Id), id => page2.Select(p => p.Id).Contains(id));
    }

    [Fact]
    public async Task GetRecentAsync_NormalizesBadArguments()
    {
        await _edits.AddAsync(Build());

        List<EncodingHistory> result = await _repository.GetRecentAsync(
            pageSize: -1,
            pageIndex: -5
        );

        Assert.NotEmpty(result);
    }

    [Fact]
    public async Task GetTotalCountAsync_ReturnsRowCount()
    {
        await _edits.AddAsync(Build());
        await _edits.AddAsync(Build());
        await _edits.AddAsync(Build());

        int count = await _repository.GetTotalCountAsync();

        Assert.Equal(3, count);
    }

    [Fact]
    public async Task GetByIdAsync_UnknownId_ReturnsNull()
    {
        EncodingHistory? loaded = await _repository.GetByIdAsync(Ulid.NewUlid());

        Assert.Null(loaded);
    }

    [Fact]
    public async Task DeleteAsync_ExistingRow_Removes()
    {
        EncodingHistory entry = Build();
        await _edits.AddAsync(entry);

        bool removed = await _edits.DeleteAsync(entry.Id);

        Assert.True(removed);
        Assert.Null(await _repository.GetByIdAsync(entry.Id));
    }

    [Fact]
    public async Task DeleteAsync_UnknownId_ReturnsFalse()
    {
        bool removed = await _edits.DeleteAsync(Ulid.NewUlid());

        Assert.False(removed);
    }

    [Fact]
    public async Task DeleteOlderThanAsync_RemovesOnlyOlderEntries()
    {
        await _edits.AddAsync(Build(createdAt: DateTime.UtcNow.AddDays(-60)));
        await _edits.AddAsync(Build(createdAt: DateTime.UtcNow.AddDays(-30)));
        await _edits.AddAsync(Build(createdAt: DateTime.UtcNow.AddDays(-5)));

        int removed = await _edits.DeleteOlderThanAsync(DateTime.UtcNow.AddDays(-15));

        Assert.Equal(2, removed);
        Assert.Equal(1, await _repository.GetTotalCountAsync());
    }

    [Fact]
    public async Task DeleteAllAsync_RemovesEverything()
    {
        await _edits.AddAsync(Build());
        await _edits.AddAsync(Build());

        int removed = await _edits.DeleteAllAsync();

        Assert.Equal(2, removed);
        Assert.Equal(0, await _repository.GetTotalCountAsync());
    }

    [Fact]
    public async Task GetAggregateStatsAsync_EmptyTable_ReturnsZeros()
    {
        EncodingHistoryStats stats = await _repository.GetAggregateStatsAsync();

        Assert.Equal(0, stats.TotalEncodes);
        Assert.Equal(0, stats.TotalInputBytes);
        Assert.Equal(0, stats.TotalOutputBytes);
    }

    [Fact]
    public async Task GetAggregateStatsAsync_AggregatesAcrossRows()
    {
        await _edits.AddAsync(Build(profileName: "a", createdAt: DateTime.UtcNow.AddHours(-1)));
        await _edits.AddAsync(Build(profileName: "b", createdAt: DateTime.UtcNow.AddHours(-2)));

        EncodingHistoryStats stats = await _repository.GetAggregateStatsAsync();

        Assert.Equal(2, stats.TotalEncodes);
        Assert.Equal(16_000_000_000, stats.TotalInputBytes);
        Assert.Equal(8_000_000_000, stats.TotalOutputBytes);
        Assert.Equal(2.0, stats.AverageSpeed);
    }

    public void Dispose()
    {
        _context.Dispose();
        GC.SuppressFinalize(this);
    }

    private static EncodingHistory Build(
        string profileName = "default",
        DateTime? createdAt = null
    ) =>
        new()
        {
            InputPath = "/media/source.mkv",
            OutputPath = "/media/encoded/movie.NoMercy.m3u8",
            ProfileId = Ulid.NewUlid(),
            ProfileName = profileName,
            EncoderUsed = "libx264",
            GpuUsed = null,
            DurationSeconds = 300,
            InputSizeBytes = 8_000_000_000,
            OutputSizeBytes = 4_000_000_000,
            CompressionRatio = 0.5,
            AverageSpeed = 2.0,
            AverageFps = 24.0,
            CreatedAt = createdAt ?? DateTime.UtcNow,
        };
}
