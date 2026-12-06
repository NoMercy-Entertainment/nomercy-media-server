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

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;

namespace NoMercy.Database.Models.Movies;

[PrimaryKey(nameof(Id))]
[Index(nameof(Title))]
[Index(nameof(TitleSort))]
[Index(nameof(LibraryId))]
public class Collection : ColorPaletteTimeStamps, IHasLibrary
{
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    [JsonProperty("id")]
    public int Id { get; set; }

    [JsonProperty("title")]
    public string Title { get; set; } = string.Empty;

    [JsonProperty("title_sort")]
    public string? TitleSort { get; set; }

    [JsonProperty("backdrop")]
    public string? Backdrop { get; set; }

    [JsonProperty("poster")]
    public string? Poster { get; set; }

    [MaxLength(4096)]
    [JsonProperty("overview")]
    public string? Overview { get; set; }

    [JsonProperty("parts")]
    public int Parts { get; set; }

    [JsonProperty("library_id")]
    public Ulid LibraryId { get; set; }
    public Library Library { get; set; } = null!;

    [JsonProperty("collection_movies")]
    public ICollection<CollectionMovie> CollectionMovies { get; set; } = [];

    [JsonProperty("translations")]
    public ICollection<Translation> Translations { get; set; } = [];

    [JsonProperty("images")]
    public ICollection<Image> Images { get; set; } = [];

    [JsonProperty("collection_user")]
    public ICollection<CollectionUser> CollectionUser { get; set; } = [];

    [JsonProperty("user_data")]
    public ICollection<UserData> UserData { get; set; } = [];

    [JsonIgnore]
    public ICollection<WatchListItem> WatchListItems { get; set; } = [];

    // public Collection(TmdbCollectionAppends tmdbCollection, Ulid libraryId)
    // {
    //     Id = tmdbCollection.Id;
    //     Title = tmdbCollection.Name;
    //     TitleSort = tmdbCollection.Name.TitleSort(tmdbCollection.Parts.MinBy(movie => movie.ReleaseDate)?.ReleaseDate);
    //     Backdrop = tmdbCollection.BackdropPath;
    //     Poster = tmdbCollection.PosterPath;
    //     Overview = tmdbCollection.Overview;
    //     Parts = tmdbCollection.Parts.Length;
    //     LibraryId = libraryId;
    // }
}
