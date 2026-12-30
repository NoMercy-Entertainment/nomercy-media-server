// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Music;

namespace NoMercy.Tests.Database.Queries.Music;

public sealed class MusicDescriptionEditsTests
{
    private const string NewDescription = "An example description";
    private const string OldDescription = "An existing description";
    private const string Language = "FR";
    private const int FormedYear = 1999;

    [Fact]
    public async Task Artist_description_year_and_translation_are_written()
    {
        Artist artist = ExampleArtist();
        using InMemoryMedia media = new(artist);
        await using MediaContext writer = media.CreateDbContext();

        await MusicDescriptionEdits.StoreArtistAsync(
            context: writer,
            artistId: artist.Id,
            readDetails: () => (NewDescription, FormedYear),
            createTranslations: () => [DescriptionRow(artistId: artist.Id)]
        );

        await using MediaContext reader = media.CreateDbContext();
        Artist updated = await reader.Artists.AsNoTracking().SingleAsync();
        updated.Description.Should().Be(NewDescription);
        updated.Year.Should().Be(FormedYear);
        Translation row = await reader.Translations.AsNoTracking().SingleAsync();
        row.ArtistId.Should().Be(artist.Id);
        row.Description.Should().Be(NewDescription);
    }

    [Fact]
    public async Task Missing_release_group_description_keeps_the_stored_description_and_adds_translation()
    {
        ReleaseGroup group = new()
        {
            Id = Guid.NewGuid(),
            Title = "Example release",
            Description = OldDescription,
        };
        using InMemoryMedia media = new(group);
        await using MediaContext writer = media.CreateDbContext();

        await MusicDescriptionEdits.StoreReleaseGroupAsync(
            context: writer,
            releaseGroupId: group.Id,
            readDescription: static () => null,
            createTranslations: () => [DescriptionRow(releaseGroupId: group.Id)]
        );

        await using MediaContext reader = media.CreateDbContext();
        ReleaseGroup stored = await reader.ReleaseGroups.AsNoTracking().SingleAsync();
        stored.Description.Should().Be(OldDescription);
        Translation row = await reader.Translations.AsNoTracking().SingleAsync();
        row.ReleaseGroupId.Should().Be(group.Id);
        row.Description.Should().Be(NewDescription);
    }

    [Fact]
    public async Task Artist_save_survives_a_translation_preparation_error()
    {
        Artist artist = ExampleArtist();
        using InMemoryMedia media = new(artist);
        await using MediaContext writer = media.CreateDbContext();
        InvalidOperationException error = new("Example translation preparation failed");

        Func<Task> store = () =>
            MusicDescriptionEdits.StoreArtistAsync(
                context: writer,
                artistId: artist.Id,
                readDetails: () => (NewDescription, FormedYear),
                createTranslations: () => throw error
            );

        (await Assert.ThrowsAsync<InvalidOperationException>(store)).Should().BeSameAs(error);
        await using MediaContext reader = media.CreateDbContext();
        Artist saved = await reader.Artists.AsNoTracking().SingleAsync();
        saved.Description.Should().Be(NewDescription);
        saved.Year.Should().Be(FormedYear);
    }

    [Fact]
    public async Task Absent_release_group_never_prepares_translations()
    {
        using InMemoryMedia media = new();
        await using MediaContext context = media.CreateDbContext();

        await MusicDescriptionEdits.StoreReleaseGroupAsync(
            context: context,
            releaseGroupId: Guid.NewGuid(),
            readDescription: static () => null,
            createTranslations: static () =>
                throw new InvalidOperationException("Parent lookup must come first")
        );

        (await context.Translations.AsNoTracking().ToListAsync()).Should().BeEmpty();
    }

    private static Artist ExampleArtist() =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = "Example artist",
            HostFolder = "/example/artist",
        };

    private static Translation DescriptionRow(Guid? artistId = null, Guid? releaseGroupId = null) =>
        new()
        {
            ArtistId = artistId,
            ReleaseGroupId = releaseGroupId,
            Iso31661 = Language,
            Description = NewDescription,
        };
}
