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

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Music;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Api.DTOs.Music;

public class AlbumDto
{
    [JsonProperty("id")]
    public Guid Id { get; set; }

    [JsonProperty("name")]
    public string Name { get; set; }

    [JsonProperty("backdrop")]
    public string? Backdrop { get; set; }

    [JsonProperty("cover")]
    public string? Cover { get; set; }

    [JsonProperty("disambiguation")]
    public string? Disambiguation { get; set; }

    [JsonProperty("link")]
    public Uri Link { get; set; }

    [JsonProperty("color_palette")]
    public JToken? ColorPalette { get; set; }

    [JsonProperty("description")]
    public string? Description { get; set; }

    [JsonProperty("year")]
    public int? Year { get; set; }

    [JsonProperty("album_artist")]
    public Guid? AlbumArtist { get; set; }

    [JsonProperty("type")]
    public string Type { get; set; }

    private AlbumDto(Album album, string country, Image? background)
    {
        string? translatedDescription = album
            .Translations.FirstOrDefault(translation => translation.Iso31661 == country)
            ?.Description;

        Id = album.Id;
        Name = album.Name;
        Cover = MusicCover.UrlWhenSet(album.Cover);
        Backdrop = background?.FilePath switch
        {
            not null => new Uri($"/images/music{background.FilePath}", UriKind.Relative).ToString(),
            _ => null,
        };
        Disambiguation = album.Disambiguation;
        Link = new($"/music/albums/{Id}", UriKind.Relative);
        Description = translatedDescription.OrWhenEmpty(album.Description);
        Type = "album";
        ColorPalette = album._colorPalette.ToRaw();
        Year = album.Year;
    }

    private static Image? BackgroundOf(IEnumerable<Image>? images)
    {
        return images?.FirstOrDefault(image => image.Type == "background");
    }

    public AlbumDto(AlbumArtist albumArtist, string country)
        : this(albumArtist.Album, country, BackgroundOf(albumArtist.Artist.Images))
    {
        AlbumArtist = albumArtist.ArtistId;
    }

    public AlbumDto(AlbumTrack albumTrack, string country)
        : this(
            albumTrack.Album,
            country,
            BackgroundOf(albumTrack.Album.AlbumArtist.FirstOrDefault()?.Album.Images)
        )
    {
        AlbumArtist = albumTrack.Album.AlbumArtist.MaxBy(at => at.ArtistId)?.ArtistId;
    }

    public AlbumDto(Album album, string country)
        : this(album, country, BackgroundOf(album.AlbumArtist.FirstOrDefault()?.Artist.Images))
    {
        List<IGrouping<Guid, AlbumArtist>> artists =
        [
            .. album
                .AlbumArtist.GroupBy(albumArtist => albumArtist.ArtistId)
                .OrderBy(artist => artist.Count()),
        ];

        int trackCount = album.Tracks;

        int? artistTrackCount = album
            .AlbumTrack.Select(albumTrack => albumTrack.Track)
            .SelectMany(track => track.ArtistTrack)
            .Count();

        bool isAlbumArtist = artistTrackCount >= trackCount * 0.45;

        AlbumArtist = isAlbumArtist switch
        {
            true => artists.FirstOrDefault()?.Key,
            false => null,
        };
    }

    /// <summary>
    /// A copy for the per-broadcast queue projection with the fields no client
    /// renders from a nested queue-entry album nulled out: the album
    /// <c>color_palette</c> (a full swatch graph) and <c>description</c> (an
    /// unbounded bio). Mirrors the queue-entry lyric strip in
    /// <see cref="MusicPlayerState.CloneForBroadcast"/> — together they are the
    /// bulk of the wire weight a long queue re-broadcasts every ~5s. Returns a
    /// throwaway shallow copy; the stored DTO is never mutated.
    /// </summary>
    public AlbumDto ForBroadcastQueueEntry()
    {
        AlbumDto copy = (AlbumDto)MemberwiseClone();
        copy.ColorPalette = null;
        copy.Description = null;
        return copy;
    }
}
