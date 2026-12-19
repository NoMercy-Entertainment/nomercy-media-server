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
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Music;
using NoMercy.NmSystem.Information;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.Api.Music;

/// <summary>
/// One music genre a user can see, with a playable track and one album per
/// cover. Each cover file is written to the music image folder, so the cover
/// pick finds it stored.
/// </summary>
internal static class MusicGenreSeed
{
    /// <summary>Genres without covers, each with one playable track, visible to the user.</summary>
    internal static InMemoryMedia Genres(Guid userId, params string[] names)
    {
        Ulid library = Ulid.NewUlid();
        List<object> rows =
        [
            new Library
            {
                Id = library,
                Title = "Songs",
                Type = "music",
            },
            new LibraryUser(library, userId),
        ];
        foreach (string name in names)
        {
            Guid genre = Guid.NewGuid();
            Guid track = Guid.NewGuid();
            Guid album = Guid.NewGuid();
            rows.Add(
                new Track
                {
                    Id = track,
                    Name = name,
                    FolderId = Ulid.NewUlid(),
                }
            );
            rows.Add(new MusicGenre { Id = genre, Name = name });
            rows.Add(new MusicGenreTrack(genre, track));
            rows.Add(
                new Album
                {
                    Id = album,
                    Name = name,
                    LibraryId = library,
                    Library = null!,
                    FolderId = Ulid.NewUlid(),
                    LibraryFolder = null!,
                    HostFolder = "/music",
                }
            );
            rows.Add(new AlbumMusicGenre(album, genre));
        }

        return new(rows.ToArray());
    }

    internal static InMemoryMedia Genre(
        Guid userId,
        Guid genreId,
        string name,
        PaletteColors palette,
        params string[] covers
    )
    {
        Ulid library = Ulid.NewUlid();
        Guid track = Guid.NewGuid();
        List<object> rows =
        [
            new Library
            {
                Id = library,
                Title = "Songs",
                Type = "music",
            },
            new LibraryUser(library, userId),
            new Track
            {
                Id = track,
                Name = "Made Up Song",
                FolderId = Ulid.NewUlid(),
            },
            new MusicGenre { Id = genreId, Name = name },
            new MusicGenreTrack(genreId, track),
        ];

        Directory.CreateDirectory(AppFiles.MusicImagesPath);
        foreach (string cover in covers)
        {
            Guid album = Guid.NewGuid();
            File.WriteAllBytes(
                Path.Combine(AppFiles.MusicImagesPath, Path.GetFileName(cover)),
                [1]
            );
            rows.Add(
                new Album
                {
                    Id = album,
                    Name = cover,
                    Cover = cover,
                    ColorPalette = new() { Cover = palette },
                    LibraryId = library,
                    Library = null!,
                    FolderId = Ulid.NewUlid(),
                    LibraryFolder = null!,
                    HostFolder = "/music",
                }
            );
            rows.Add(new AlbumMusicGenre(album, genreId));
        }

        return new(rows.ToArray());
    }
}
