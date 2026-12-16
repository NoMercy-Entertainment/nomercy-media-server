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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Titles;

namespace NoMercy.Api.DTOs.Media;

/// <summary>What the main button of a title page will play for the signed-in person.</summary>
public record NextUpDto
{
    public const string Resume = ContinueTarget.Resume;
    public const string Next = ContinueTarget.Next;
    public const string Start = ContinueTarget.Start;

    [JsonProperty("kind")]
    public string Kind { get; set; } = Start;

    [JsonProperty("season")]
    public int? Season { get; set; }

    [JsonProperty("episode")]
    public int? Episode { get; set; }

    [JsonProperty("title")]
    public string? Title { get; set; }

    [JsonProperty("progress")]
    public double Progress { get; set; }

    [JsonProperty("minutes_left")]
    public int? MinutesLeft { get; set; }

    [JsonProperty("link")]
    public Uri Link { get; set; } = null!;

    /// <summary>The continue-watching rule for one show, in the wire shape of the info response.</summary>
    public static NextUpDto? ForShow(int tvId, IEnumerable<Episode> episodes) =>
        Wire(ContinueTarget.ForShow(tvId, episodes));

    /// <summary>A movie has a next-up only when it was started and not finished.</summary>
    public static NextUpDto? ForMovie(Movie movie) => Wire(ContinueTarget.ForMovie(movie));

    private static NextUpDto? Wire(ContinueTarget? target) =>
        target switch
        {
            null => null,
            _ => new()
            {
                Kind = target.Kind,
                Season = target.Season,
                Episode = target.Episode,
                Title = target.Title,
                Progress = target.Progress,
                MinutesLeft = target.MinutesLeft,
                Link = target.Link,
            },
        };
}
