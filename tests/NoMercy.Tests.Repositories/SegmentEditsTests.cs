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

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Segments;
using NoMercy.Database.Segments;
using NoMercy.Tests.Repositories.Infrastructure;

namespace NoMercy.Tests.Repositories;

[Trait("Category", "Characterization")]
public class SegmentEditsTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly SegmentEdits _edits;
    private readonly SegmentQueries _queries;

    public SegmentEditsTests()
    {
        (IDbContextFactory<MediaContext> factory, SqliteConnection connection) =
            TestMediaContextFactory.CreateSeededFactory();
        _connection = connection;
        _edits = new(factory);
        _queries = new(factory);
    }

    [Fact]
    public async Task CreateAsync_PersistsAndStampsTimestamps()
    {
        ContentSegment seg = Build(episodeId: 62085, type: ContentSegmentType.Intro);

        ContentSegment saved = await _edits.CreateAsync(seg);

        Assert.NotEqual(default, saved.CreatedAt);
        Assert.Equal(saved.CreatedAt, saved.UpdatedAt);

        ContentSegment? loaded = await _queries.ById(saved.Id, CancellationToken.None);
        Assert.NotNull(loaded);
        Assert.Equal(62085, loaded!.EpisodeId);
    }

    [Fact]
    public async Task GetForEpisodeAsync_ReturnsOnlyMatchingEpisode_OrderedByStart()
    {
        await _edits.CreateAsync(
            Build(episodeId: 62085, type: ContentSegmentType.Outro, start: 1800, end: 1830)
        );
        await _edits.CreateAsync(
            Build(episodeId: 62085, type: ContentSegmentType.Intro, start: 5, end: 60)
        );
        await _edits.CreateAsync(
            Build(episodeId: 62086, type: ContentSegmentType.Intro, start: 10, end: 40)
        );

        List<ContentSegment> forEpisode = await _queries.ForEpisode(62085, CancellationToken.None);

        Assert.Equal(2, forEpisode.Count);
        Assert.Equal(ContentSegmentType.Intro, forEpisode[0].SegmentType);
        Assert.Equal(ContentSegmentType.Outro, forEpisode[1].SegmentType);
    }

    [Fact]
    public async Task GetForMovieAsync_ReturnsOnlyMovieMatches()
    {
        await _edits.CreateAsync(
            Build(
                episodeId: null,
                movieId: 129,
                type: ContentSegmentType.Credits,
                start: 6000,
                end: 6300
            )
        );
        await _edits.CreateAsync(Build(episodeId: 62085, type: ContentSegmentType.Intro));

        List<ContentSegment> forMovie = await _queries.ForMovie(129, CancellationToken.None);

        Assert.Single(forMovie);
        Assert.Equal(ContentSegmentType.Credits, forMovie[0].SegmentType);
    }

    [Fact]
    public async Task UpdateAsync_UnknownId_ReturnsNull()
    {
        ContentSegment? updated = await _edits.UpdateAsync(Ulid.NewUlid(), _ => { });
        Assert.Null(updated);
    }

    [Fact]
    public async Task UpdateAsync_ChangesTimestamp()
    {
        ContentSegment original = await _edits.CreateAsync(Build(episodeId: 62085));
        await Task.Delay(5);

        ContentSegment? updated = await _edits.UpdateAsync(original.Id, s => s.Confidence = 0.5);

        Assert.NotNull(updated);
        Assert.Equal(0.5, updated!.Confidence);
        Assert.True(updated.UpdatedAt >= original.UpdatedAt);
    }

    [Fact]
    public async Task DeleteAsync_ExistingRow_Removes()
    {
        ContentSegment seg = await _edits.CreateAsync(Build(episodeId: 62085));

        bool removed = await _edits.DeleteAsync(seg.Id);

        Assert.True(removed);
        Assert.Null(await _queries.ById(seg.Id, CancellationToken.None));
    }

    [Fact]
    public async Task DeleteAsync_UnknownId_ReturnsFalse()
    {
        bool removed = await _edits.DeleteAsync(Ulid.NewUlid());
        Assert.False(removed);
    }

    [Fact]
    public async Task ApplyAsync_StoresAPrecedencePlan_AndKeepsManualEdits()
    {
        ContentSegment manual = await _edits.CreateAsync(
            Build(
                episodeId: 62085,
                type: ContentSegmentType.Intro,
                start: 0,
                end: 30,
                source: "manual"
            )
        );
        await _edits.CreateAsync(
            Build(
                episodeId: 62085,
                type: ContentSegmentType.Outro,
                start: 1700,
                end: 1730,
                source: "detector"
            )
        );

        List<ContentSegment> stored = await _queries.ForEpisodes([62085], CancellationToken.None);
        ContentSegmentWritePlan plan = ContentSegmentPrecedence.Plan(
            stored,
            [
                Build(
                    episodeId: 62085,
                    type: ContentSegmentType.Intro,
                    start: 10,
                    end: 60,
                    source: "detector"
                ),
                Build(
                    episodeId: 62085,
                    type: ContentSegmentType.Outro,
                    start: 1800,
                    end: 1830,
                    source: "detector"
                ),
            ],
            ContentSegmentSource.Detector
        );

        await _edits.ApplyAsync([plan]);

        List<ContentSegment> after = await _queries.ForEpisode(62085, CancellationToken.None);
        Assert.Equal(2, after.Count);
        Assert.Contains(after, s => s.Id == manual.Id);
        Assert.Contains(after, s =>
            s is { Source: "detector", SegmentType: ContentSegmentType.Outro, StartSeconds: 1800 }
        );
        Assert.DoesNotContain(after, s =>
            s is { Source: "detector", SegmentType: ContentSegmentType.Intro }
        );
    }

    [Fact]
    public async Task GetForEpisodesAsync_ReturnsEverySourceOfTheGivenEpisodesOnly()
    {
        await _edits.CreateAsync(
            Build(episodeId: 62085, type: ContentSegmentType.Intro, source: "manual")
        );
        await _edits.CreateAsync(
            Build(episodeId: 62085, type: ContentSegmentType.Outro, source: "chapters")
        );
        await _edits.CreateAsync(
            Build(episodeId: 62086, type: ContentSegmentType.Intro, source: "detector")
        );

        List<ContentSegment> rows = await _queries.ForEpisodes([62085], CancellationToken.None);

        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(62085, r.EpisodeId));
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    private static ContentSegment Build(
        int? episodeId = 100,
        int? movieId = null,
        ContentSegmentType type = ContentSegmentType.Intro,
        double start = 0,
        double end = 60,
        string source = "detector"
    ) =>
        new()
        {
            EpisodeId = episodeId,
            MovieId = movieId,
            SegmentType = type,
            StartSeconds = start,
            EndSeconds = end,
            Source = source,
            Confidence = 1.0,
        };
}
