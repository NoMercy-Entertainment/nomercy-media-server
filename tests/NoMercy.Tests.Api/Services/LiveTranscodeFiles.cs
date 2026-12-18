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

using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.Api.Services;

/// <summary>Builds a real in-memory video file store for the live transcode tests.</summary>
internal static class LiveTranscodeFiles
{
    private static int _nextMovieId = 880_000;

    /// <summary>A store where the file belongs to a movie in a library the given users can see.</summary>
    public static VideoFileQueries Owned(VideoFile file, params Guid[] users) =>
        Build(file, false, users);

    /// <summary>The same store, with the file's share registered as a library folder.</summary>
    public static VideoFileQueries OwnedInLibraryFolder(VideoFile file, params Guid[] users) =>
        Build(file, true, users);

    private static VideoFileQueries Build(VideoFile file, bool libraryFolder, Guid[] users)
    {
        Ulid libraryId = Ulid.NewUlid();
        int movieId = file.MovieId ?? Interlocked.Increment(ref _nextMovieId);
        file.MovieId = movieId;
        InMemoryMedia media = new(
            new Library
            {
                Id = libraryId,
                Title = "Films",
                Type = "movie",
            },
            new Movie
            {
                Id = movieId,
                Title = "Made Up Movie",
                LibraryId = libraryId,
            },
            file
        );
        media.Seed(context =>
        {
            context.LibraryUser.AddRange(
                users.Select(user => new LibraryUser { LibraryId = libraryId, UserId = user })
            );
            if (libraryFolder)
                context.Folders.Add(new() { Id = Ulid.Parse(file.Share), Path = "/library" });
        });

        return new(media);
    }
}
