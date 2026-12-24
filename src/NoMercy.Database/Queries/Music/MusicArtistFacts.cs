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

// What the desktop page of an artist shows beside the tracks: the wide picture, the genres and the guests.
public sealed partial class MusicDetailQueries
{
    private const string BannerImage = "banner";
    private const string BackgroundImage = "background";

    /// <summary>The wide picture of an artist: the banner with the most votes, or else such a background.</summary>
    public async Task<string?> ArtistBanner(Guid id, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Images.AsNoTracking()
            .Where(image => image.ArtistId == id)
            .Where(image => image.Type == BannerImage || image.Type == BackgroundImage)
            .OrderByDescending(image => image.Type == BannerImage)
            .ThenByDescending(image => image.VoteCount)
            .ThenBy(image => image.Id)
            .Select(image => image.FilePath)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>The genres of an artist, by name.</summary>
    public async Task<List<MusicRef>> ArtistGenres(Guid id, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .ArtistMusicGenre.AsNoTracking()
            .Where(link => link.ArtistId == id)
            .OrderBy(link => link.MusicGenre.Name)
            .ThenBy(link => link.MusicGenreId)
            .Select(link => new MusicRef(link.MusicGenreId.ToString(), link.MusicGenre.Name, null))
            .ToListAsync(ct);
    }

    /// <summary>The other artists on these tracks that have a picture, in the order the tracks name them.</summary>
    public async Task<List<MusicRef>> Guests(
        Guid artistId,
        IReadOnlyList<MusicTrackLine> lines,
        CancellationToken ct
    )
    {
        List<Guid> ids =
        [
            .. lines
                .SelectMany(line => line.Artists)
                .Select(artist => Guid.Parse(artist.Id))
                .Where(id => id != artistId)
                .Distinct(),
        ];
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        List<MusicRef> guests = await context
            .Artists.AsNoTracking()
            .Where(artist => ids.Contains(artist.Id))
            .Where(artist => artist.Cover != null && artist.Cover != "")
            .Select(artist => new MusicRef(artist.Id.ToString(), artist.Name, artist.Cover))
            .ToListAsync(ct);

        return [.. guests.OrderBy(guest => ids.IndexOf(Guid.Parse(guest.Id)))];
    }
}
