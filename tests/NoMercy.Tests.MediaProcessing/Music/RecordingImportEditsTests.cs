// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Music;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.MediaProcessing.Music;

public sealed class RecordingImportEditsTests
{
    private const string FirstFile = "example.flac";
    private const string SecondFile = "revised.flac";
    private const string FirstFolder = "/example";
    private const string SecondFolder = "/revised";

    private static Track ExampleTrack() =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = "Example track",
            Filename = FirstFile,
            HostFolder = FirstFolder,
        };

    [Theory]
    [InlineData(true, FirstFile)]
    [InlineData(false, SecondFile)]
    public async Task Track_refresh_preserves_placement_only_when_requested(
        bool preserve,
        string expectedFile
    )
    {
        Track track = ExampleTrack();
        using InMemoryMedia media = new(track);
        await using MediaContext context = media.CreateDbContext();

        track.Filename = SecondFile;
        track.HostFolder = SecondFolder;
        track.Name = "Revised track";
        await RecordingImportEdits.Store(context, track, update: preserve);

        Track stored = await context.Tracks.SingleAsync();
        stored.Name.Should().Be(track.Name);
        stored.Filename.Should().Be(expectedFile);
        stored.MissingSince.Should().BeNull();
    }

    [Fact]
    public async Task Stored_track_links_answer_file_ownership_and_follow_a_repoint()
    {
        Track track = ExampleTrack();
        Guid album = Guid.NewGuid();
        Ulid library = Ulid.NewUlid();
        using InMemoryMedia media = new(track);
        await using MediaContext context = media.CreateDbContext();

        await RecordingImportEdits.LinkToRelease(context, new(album, track.Id));
        await RecordingImportEdits.LinkTrackToLibraryAsync(context, new(library, track.Id));
        bool owned = await RecordingImportEdits.FileOwnedByOtherTrack(
            context: context,
            albumId: album,
            trackId: Guid.NewGuid(),
            hostFolder: FirstFolder,
            filename: FirstFile
        );
        owned.Should().BeTrue();
        int updated = await RecordingImportEdits.RepointTrackFile(
            context: context,
            fromHostFolder: FirstFolder,
            fromFilename: FirstFile,
            to: (Ulid.NewUlid(), "revised", SecondFolder, SecondFile)
        );

        updated.Should().Be(1);
        (await context.Tracks.SingleAsync()).Filename.Should().Be(SecondFile);
        (await context.LibraryTrack.SingleAsync()).LibraryId.Should().Be(library);
    }

    [Fact]
    public async Task Lyrics_refresh_increments_the_stored_version()
    {
        Track track = new()
        {
            Id = Guid.NewGuid(),
            Name = "Example track",
            LyricsVersion = 2,
        };
        using InMemoryMedia media = new(track);
        await using MediaContext context = media.CreateDbContext();

        await RecordingImportEdits.UpdateTrackLyricsAsync(
            context: context,
            track: track,
            serializeObject: "[]",
            source: "example",
            timing: "plain"
        );

        Track stored = await context.Tracks.SingleAsync();
        stored.LyricsVersion.Should().Be(3);
        stored._lyrics.Should().Be("[]");
        stored.LyricsSource.Should().Be("example");
    }
}
