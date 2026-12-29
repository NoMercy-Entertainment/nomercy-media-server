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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Tests.Repositories.Infrastructure;

namespace NoMercy.Tests.Repositories;

public class OfferFileRepositoryTests : IDisposable
{
    private readonly IDbContextFactory<MediaContext> _factory;
    private readonly SqliteConnection _connection;
    private readonly OfferFileRepository _repository;

    public OfferFileRepositoryTests()
    {
        (_factory, _connection) = TestMediaContextFactory.CreateSeededFactory();
        _repository = new(_factory);
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task ListItemFilesAsync_GivesTheFilesOfTheSameMovieAndEpisode_AndNoOthers()
    {
        VideoFile playable = new()
        {
            Id = Ulid.MaxValue,
            Filename = "/other-cut.mkv",
            Folder = "/other-cut",
            HostFolder = "/other-cut",
            MovieId = 129,
            Metadata = new() { Filename = "/other-cut.mkv", HostFolder = "/other-cut" },
        };
        VideoFile withoutFolder = new()
        {
            Filename = "/not-playable.mkv",
            HostFolder = "/not-playable",
            MovieId = 129,
        };
        VideoFile ofNoItem = new()
        {
            Filename = "/loose.mkv",
            Folder = "/loose",
            HostFolder = "/loose",
        };
        await using (MediaContext context = _factory.CreateDbContext())
        {
            context.VideoFiles.AddRange(playable, withoutFolder, ofNoItem);
            await context.SaveChangesAsync();
        }

        List<VideoFile> files = await _repository.ListItemFilesAsync([
            SeedConstants.MovieVideoFile1Id,
            SeedConstants.TvVideoFile1Id,
        ]);

        files
            .Select(file => file.Id)
            .Should()
            .BeEquivalentTo([
                playable.Id,
                SeedConstants.MovieVideoFile1Id,
                SeedConstants.TvVideoFile1Id,
            ]);
        files[0].Id.Should().Be(playable.Id);
        files[0].Metadata?.Filename.Should().Be("/other-cut.mkv");
    }
}
