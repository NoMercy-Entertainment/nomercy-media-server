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

using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Music;

// A picture for an artist without a cover: their photo, else the cover of an album with a track
// of theirs, their own albums first.
public static class ArtistCardCovers
{
    private sealed record Coverless(Guid Id, Ulid? LibraryId);

    private const string Portrait = "thumb";
    private const string WidePhoto = "background";

    // An album cover names its library: a track can also sit on an album this user cannot open.
    private sealed record Candidate(
        Guid ArtistId,
        string Path,
        bool IsFirstChoice,
        Ulid? LibraryId
    );

    public static async Task<List<ArtistCardDto>> FillAsync(
        MediaContext context,
        List<ArtistCardDto> cards,
        CancellationToken ct
    )
    {
        List<ArtistCardDto> coverless = [.. cards.Where(card => string.IsNullOrEmpty(card.Cover))];
        Dictionary<Guid, string> pictures = await PicturesAsync(
            context,
            [.. coverless.Select(card => new Coverless(card.Id, card.LibraryId))],
            ct
        );
        foreach (ArtistCardDto card in coverless)
            card.Cover = pictures.GetValueOrDefault(card.Id);

        return cards;
    }

    /// <summary>The same rule for the rows of the pages, which do not carry the artist's library.</summary>
    public static async Task<List<MusicCardRow>> FillAsync(
        MediaContext context,
        List<MusicCardRow> cards,
        CancellationToken ct
    )
    {
        List<Guid> ids =
        [
            .. cards
                .Where(card => string.IsNullOrEmpty(card.Cover))
                .Select(card => Guid.Parse(card.Id)),
        ];
        if (ids.Count == 0)
            return cards;

        List<Coverless> coverless = await context
            .Artists.AsNoTracking()
            .Where(artist => ids.Contains(artist.Id))
            .Select(artist => new Coverless(artist.Id, artist.LibraryId))
            .ToListAsync(ct);
        Dictionary<Guid, string> pictures = await PicturesAsync(context, coverless, ct);

        return
        [
            .. cards.Select(card =>
                pictures.TryGetValue(Guid.Parse(card.Id), out string? picture) switch
                {
                    true => card with { Cover = picture },
                    false => card,
                }
            ),
        ];
    }

    private static async Task<Dictionary<Guid, string>> PicturesAsync(
        MediaContext context,
        List<Coverless> artists,
        CancellationToken ct
    )
    {
        Dictionary<Guid, string> pictures = await BestAsync(artists, artistIds =>
            PhotosAsync(context, artistIds, ct)
        );
        Dictionary<Guid, string> albumCovers = await BestAsync(
            [.. artists.Where(artist => !pictures.ContainsKey(artist.Id))],
            artistIds => AlbumCoversAsync(context, artistIds, ct)
        );

        return pictures.Concat(albumCovers).ToDictionary();
    }

    private static async Task<Dictionary<Guid, string>> BestAsync(
        List<Coverless> artists,
        Func<List<Guid>, Task<List<Candidate>>> findCandidates
    )
    {
        if (artists.Count == 0)
            return [];

        List<Candidate> candidates = await findCandidates([.. artists.Select(artist => artist.Id)]);
        Dictionary<Guid, Ulid?> libraries = artists.ToDictionary(
            artist => artist.Id,
            artist => artist.LibraryId
        );

        return candidates
            .Where(candidate =>
                candidate.LibraryId is null || candidate.LibraryId == libraries[candidate.ArtistId]
            )
            .OrderByDescending(candidate => candidate.IsFirstChoice)
            .ThenBy(candidate => candidate.Path, StringComparer.Ordinal)
            .DistinctBy(candidate => candidate.ArtistId)
            .ToDictionary(candidate => candidate.ArtistId, candidate => candidate.Path);
    }

    private static async Task<List<Candidate>> PhotosAsync(
        MediaContext context,
        List<Guid> artistIds,
        CancellationToken ct
    ) =>
        await context
            .Images.AsNoTracking()
            .Where(image => image.ArtistId != null && artistIds.Contains(image.ArtistId.Value))
            .Where(image => image.Type == Portrait || image.Type == WidePhoto)
            .Select(image => new Candidate(
                image.ArtistId!.Value,
                image.FilePath,
                image.Type == Portrait,
                null
            ))
            .ToListAsync(ct);

    // Comparing the libraries in SQL makes SQLite walk every album per artist (67 s for 4,482 artists).
    private static async Task<List<Candidate>> AlbumCoversAsync(
        MediaContext context,
        List<Guid> artistIds,
        CancellationToken ct
    ) =>
        await context
            .ArtistTrack.AsNoTracking()
            .Where(link => artistIds.Contains(link.ArtistId))
            .Join(
                context.AlbumTrack,
                link => link.TrackId,
                albumTrack => albumTrack.TrackId,
                (link, albumTrack) => new { link.ArtistId, albumTrack.Album }
            )
            .Where(row => row.Album.Cover != null && row.Album.Cover != "")
            .Select(row => new Candidate(
                row.ArtistId,
                row.Album.Cover!,
                row.Album.AlbumArtist.Any(albumArtist => albumArtist.ArtistId == row.ArtistId),
                row.Album.LibraryId
            ))
            .Distinct()
            .ToListAsync(ct);
}
