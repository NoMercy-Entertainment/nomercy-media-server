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

using System.Globalization;
using NoMercy.Api.DTOs.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Progress;
using NoMercy.Database.Queries.Watch;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Watch;

namespace NoMercy.Api.Services;

/// <summary>Cuts a title's playlist into parts and reads only the items of the asked part.</summary>
public sealed class WatchItemsService(
    WatchPlaylistQueries lists,
    ProgressQueries progress,
    WatchResumeSettings resume,
    WatchItemsSettings settings
)
{
    /// <summary>One part of the playlist; null where the old playlist call answers not found.</summary>
    public async Task<WatchItemsResponseDto?> Part(
        string type,
        string id,
        int? start,
        string? cursor,
        Viewer viewer,
        CancellationToken ct
    )
    {
        if (lists.For(type, id, viewer) is not { } list)
            return null;
        if (await list.Count(ct) is not { } total)
            return null;

        Title title = new(type, id, viewer.Country);
        int size = settings.PartSize;
        if (WatchPart.Read(cursor, size) is { } asked)
            return await Answer(list, title, asked, total, ct);

        int place = await StartPlace(list, type, id, start, viewer.UserId, ct);
        WatchPart first = new(Math.Max(0, place - size / 2), size);
        WatchItemsResponseDto answer = await Answer(list, title, first, total, ct);
        if (answer.Data.Count == 0)
            return answer;

        return answer with
        {
            StartIndex = place - first.Offset,
        };
    }

    private sealed record Title(string Type, string Id, string Country);

    // The asked item, else the one the user stopped in, else the first.
    private async Task<int> StartPlace(
        IWatchList list,
        string type,
        string id,
        int? start,
        Guid userId,
        CancellationToken ct
    )
    {
        int? item = start
            ?? (await progress.ResumeOf(userId, type, id, resume.RolloverPercent, ct))?.ItemId;
        if (item is null)
            return 0;

        return await list.PlaceOf(item.Value, ct) ?? 0;
    }

    private async Task<WatchItemsResponseDto> Answer(
        IWatchList list,
        Title title,
        WatchPart part,
        int total,
        CancellationToken ct
    )
    {
        List<WatchEntry> entries = await list.Slice(part.Offset, part.Count, ct);
        int size = settings.PartSize;

        return new()
        {
            Data =
            [
                .. entries.Select(entry => Item(entry, title)).OfType<VideoPlaylistResponseDto>(),
            ],
            Total = total,
            PreviousCursor = part.Previous(size)?.Cursor,
            NextCursor = part.Next(total, size)?.Cursor,
        };
    }

    // The playlist id and the numbering are what the old call of each kind sends.
    private static VideoPlaylistResponseDto? Item(WatchEntry entry, Title title)
    {
        object playlistId = PlaylistId(title.Type, title.Id);
        if (entry.Episode is not null)
            return VideoPlaylistResponseDto.TryCreate(
                entry.Episode,
                title.Type,
                playlistId,
                title.Country,
                entry.Index
            );
        if (entry.Movie is null)
            return null;

        return VideoPlaylistResponseDto.TryCreate(
            entry.Movie,
            title.Type,
            playlistId,
            title.Country,
            entry.Index,
            Numbering(title.Type, playlistId)
        );
    }

    private static object PlaylistId(string type, string id) =>
        type switch
        {
            MediaTypes.SpecialMediaType => Ulid.Parse(id),
            _ => int.Parse(id, CultureInfo.InvariantCulture),
        };

    private static Collection? Numbering(string type, object playlistId) =>
        type switch
        {
            MediaTypes.CollectionMediaType => new() { Id = (int)playlistId },
            _ => null,
        };
}
