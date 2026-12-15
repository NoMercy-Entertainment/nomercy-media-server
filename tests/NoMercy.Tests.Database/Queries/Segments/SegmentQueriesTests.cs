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

using FluentAssertions;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Segments;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Segments;

/// <summary>The watch page loads segment skip only for a title with intro or credit markers (SPEC 12.3).</summary>
[Trait("Category", "Unit")]
public class SegmentQueriesTests : IDisposable
{
    private readonly BudgetDatabase _database = new(movies: 2, shows: 2);

    public SegmentQueriesTests()
    {
        using MediaContext context = _database.CreateDbContext();
        context.ContentSegments.Add(
            new()
            {
                MovieId = 1001,
                SegmentType = ContentSegmentType.Intro,
                StartSeconds = 10,
                EndSeconds = 60,
            }
        );
        context.ContentSegments.Add(
            new()
            {
                EpisodeId = 20010,
                SegmentType = ContentSegmentType.Credits,
                StartSeconds = 1200,
                EndSeconds = 1300,
            }
        );
        context.SaveChanges();
        _database.Budget.Clear();
    }

    private SegmentQueries Queries => new(_database);

    [Fact]
    public async Task A_film_with_a_marker_has_markers()
    {
        (await Queries.MovieHasMarkers(1001, default)).Should().BeTrue();
        (await Queries.MovieHasMarkers(1002, default)).Should().BeFalse();
    }

    [Fact]
    public async Task A_show_has_markers_when_any_episode_has_one()
    {
        (await Queries.ShowHasMarkers(2001, default)).Should().BeTrue();
        (await Queries.ShowHasMarkers(2002, default)).Should().BeFalse();
    }

    [Fact]
    public async Task The_check_is_one_command()
    {
        await Queries.ShowHasMarkers(2001, default);

        _database.Budget.Commands.Should().HaveCount(1);
    }

    [Fact]
    public async Task Segments_of_a_film_are_only_the_ones_of_that_film()
    {
        List<ContentSegment> segments = await Queries.ForMovie(1001, default);

        segments.Should().ContainSingle().Which.SegmentType.Should().Be(ContentSegmentType.Intro);
        (await Queries.ForMovie(1002, default)).Should().BeEmpty();
    }

    [Fact]
    public async Task Segments_of_an_episode_are_only_the_ones_of_that_episode()
    {
        List<ContentSegment> segments = await Queries.ForEpisode(20010, default);

        segments.Should().ContainSingle().Which.SegmentType.Should().Be(ContentSegmentType.Credits);
    }

    [Fact]
    public async Task The_listing_and_the_total_keep_only_the_asked_type()
    {
        List<ContentSegment> listed = await Queries.Listed(10, 0, ContentSegmentType.Credits, default);

        listed.Should().ContainSingle().Which.EpisodeId.Should().Be(20010);
        (await Queries.Total(ContentSegmentType.Credits, default)).Should().Be(1);
        (await Queries.Total(null, default)).Should().Be(2);
    }

    [Fact]
    public async Task The_listing_pages_through_every_segment()
    {
        List<ContentSegment> second = await Queries.Listed(1, 1, null, default);

        second.Should().HaveCount(1);
    }

    public void Dispose()
    {
        _database.Dispose();
        GC.SuppressFinalize(this);
    }
}
