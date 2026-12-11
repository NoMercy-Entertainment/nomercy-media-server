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
using NoMercy.Database;
using NoMercy.Database.Models.Music;

namespace NoMercy.Api.DTOs.Music;

public record TracksResponseItemDto
{
    [JsonProperty("color_palette")]
    public ColorPalette? ColorPalette { get; set; }

    [JsonProperty("country")]
    public string? Country { get; set; }

    [JsonProperty("cover")]
    public Uri? Cover { get; set; }

    [JsonProperty("description")]
    public string? Description { get; set; }

    [JsonProperty("favorite")]
    public bool Favorite { get; set; }

    [JsonProperty("folder")]
    public string? Folder { get; set; }

    [JsonProperty("id")]
    public Guid Id { get; set; }

    [JsonProperty("library_id")]
    public Ulid? LibraryId { get; set; }

    [JsonProperty("name")]
    public string Name { get; set; } = string.Empty;

    [JsonProperty("type")]
    public string Type { get; set; } = string.Empty;

    [JsonProperty("year")]
    public int? Year { get; set; }

    [JsonProperty("link")]
    public Uri Link { get; set; } = null!;

    [JsonProperty("artists")]
    public List<ArtistDto> Artists { get; set; } = [];

    [JsonProperty("albums")]
    public List<AlbumDto> Albums { get; set; } = [];

    [JsonProperty("tracks")]
    public List<ArtistTrackDto> Tracks { get; set; } = [];

    public TracksResponseItemDto()
    {
        //
    }

    public TracksResponseItemDto(Track track, string country)
    {
        Id = track.Id;
        Name = track.Name;
        Cover = track.Cover switch
        {
            not null => new Uri($"/images/music{track.Cover}", UriKind.Relative),
            _ => null,
        };
        Link = new($"/music/tracks/{track.Id}", UriKind.Relative);

        ColorPalette = track.ColorPalette;
        Favorite = track.TrackUser.Count != 0;
        Type = "favorites";

        Artists = [.. track.ArtistTrack.Select(trackArtist => new ArtistDto(trackArtist, country))];

        Albums = [.. track.AlbumTrack.Select(albumTrack => new AlbumDto(albumTrack, country))];

        Tracks =
        [
            .. track.ArtistTrack.Select(albumTrack => new ArtistTrackDto(albumTrack, country)),
        ];
    }
}
