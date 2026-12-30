// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Music;

namespace NoMercy.Database.Queries.Music;

public static class RecordingImportEdits
{
    public static Task Store(MediaContext context, Track recording, bool update = false) =>
        context
            .Tracks.Upsert(recording)
            .On(track => new { track.Id })
            .WhenMatched(
                update switch
                {
                    true => UpdateMetadata,
                    false => UpdatePlacement,
                }
            )
            .RunAsync();

    private static readonly Expression<Func<Track, Track, Track>> UpdatePlacement = (
        stored,
        incoming
    ) =>
        new()
        {
            Id = incoming.Id,
            Name = incoming.Name,
            DiscNumber = incoming.DiscNumber,
            TrackNumber = incoming.TrackNumber,
            Date = incoming.Date,
            MissingSince = null,
            Folder = incoming.Folder,
            FolderId = incoming.FolderId,
            HostFolder = incoming.HostFolder,
            Duration = incoming.Duration,
            Filename = incoming.Filename,
            Quality = incoming.Quality,
        };

    private static readonly Expression<Func<Track, Track, Track>> UpdateMetadata =
        PreservePlacement();

    private static Expression<Func<Track, Track, Track>> PreservePlacement()
    {
        if (UpdatePlacement.Body is not MemberInitExpression template)
            throw new InvalidOperationException("The track update must initialize a track.");

        ParameterExpression stored = UpdatePlacement.Parameters[0];
        IEnumerable<MemberBinding> bindings = template.Bindings.Select(binding =>
            binding.Member.Name switch
            {
                nameof(Track.Folder)
                or nameof(Track.FolderId)
                or nameof(Track.HostFolder)
                or nameof(Track.Duration)
                or nameof(Track.Filename)
                or nameof(Track.Quality) => Expression.Bind(
                    binding.Member,
                    Expression.MakeMemberAccess(stored, binding.Member)
                ),
                _ => binding,
            }
        );
        return Expression.Lambda<Func<Track, Track, Track>>(
            Expression.MemberInit(template.NewExpression, bindings),
            UpdatePlacement.Parameters
        );
    }

    public static Task<bool> FileOwnedByOtherTrack(
        MediaContext context,
        Guid albumId,
        Guid trackId,
        string hostFolder,
        string filename
    ) =>
        context
            .AlbumTrack.AsNoTracking()
            .AnyAsync(albumTrack =>
                albumTrack.AlbumId == albumId
                && albumTrack.TrackId != trackId
                && albumTrack.Track.HostFolder == hostFolder
                && albumTrack.Track.Filename == filename
            );

    public static Task<int> RepointTrackFile(
        MediaContext context,
        string fromHostFolder,
        string fromFilename,
        (Ulid FolderId, string Folder, string HostFolder, string Filename) to
    )
    {
        // ExecuteUpdate skips the entity setters, so the separators are normalized here.
        string fromHost = fromHostFolder.Replace('\\', '/');
        string toFolder = to.Folder.Replace('\\', '/');
        string toHost = to.HostFolder.Replace('\\', '/');

        return context
            .Tracks.Where(track => track.HostFolder == fromHost && track.Filename == fromFilename)
            .ExecuteUpdateAsync(setters =>
                setters
                    .SetProperty(track => track.FolderId, to.FolderId)
                    .SetProperty(track => track.Folder, toFolder)
                    .SetProperty(track => track.HostFolder, toHost)
                    .SetProperty(track => track.Filename, to.Filename)
            );
    }

    public static Task LinkToRelease(MediaContext context, AlbumTrack trackRelease)
    {
        return context
            .AlbumTrack.Upsert(trackRelease)
            .On(e => new { e.AlbumId, e.TrackId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { AlbumId = incoming.AlbumId, TrackId = incoming.TrackId }
            )
            .RunAsync();
    }

    public static async Task<int> UpdateTrackLyricsAsync(
        MediaContext context,
        Track track,
        string serializeObject,
        string? source,
        string? timing
    )
    {
        return await context
            .Upsert(track)
            .On(v => new { v.Id })
            .WhenMatched(v =>
                new()
                {
                    _lyrics = serializeObject,
                    LyricsSource = source,
                    LyricsTiming = timing,
                    LyricsVersion = v.LyricsVersion + 1,
                }
            )
            .RunAsync();
    }

    public static Task LinkTrackToLibraryAsync(MediaContext context, LibraryTrack libraryTrack)
    {
        return context
            .LibraryTrack.Upsert(new(libraryTrack.LibraryId, libraryTrack.TrackId))
            .On(v => new { v.LibraryId, v.TrackId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { LibraryId = incoming.LibraryId, TrackId = incoming.TrackId }
            )
            .RunAsync();
    }
}
