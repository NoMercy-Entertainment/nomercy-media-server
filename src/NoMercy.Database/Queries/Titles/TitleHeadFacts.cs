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

namespace NoMercy.Database.Queries.Titles;

/// <summary>A named thing a title links to: a genre, a keyword, a company, a network or a creator.</summary>
public sealed record HeadTag(int Id, string Name, string? Image)
{
    /// <summary>The own site of a company or a network, as TMDB has it.</summary>
    public Uri? Homepage { get; init; }
}

/// <summary>A trailer or clip of a title.</summary>
public sealed record HeadVideo(string Src, string? Type, string? Name, string? Site);

/// <summary>One provider that shows a title in a country.</summary>
public sealed record HeadProvider(
    int ProviderId,
    string Name,
    string Type,
    string CountryCode,
    string? Logo,
    string? Link
);

/// <summary>The head facts of one movie or show that its card does not carry.</summary>
public sealed record TitleHeadFacts
{
    public int Year { get; init; }
    public int DurationSeconds { get; init; }
    public double VoteAverage { get; init; }
    public string? Certification { get; init; }
    public string? ImdbId { get; init; }
    public string? TvdbId { get; init; }
    public int? EpisodeCount { get; init; }
    public bool Watched { get; init; }
    public bool Favorite { get; init; }
    public List<HeadTag> Genres { get; init; } = [];
    public List<HeadTag> Keywords { get; init; } = [];
    public List<HeadTag> Companies { get; init; } = [];
    public List<HeadTag> Networks { get; init; } = [];
    public List<HeadTag> Creators { get; init; } = [];
    public List<HeadTag> Writers { get; init; } = [];
    public List<HeadTag> Directors { get; init; } = [];
    public List<HeadVideo> Videos { get; init; } = [];
    public List<string> Backdrops { get; init; } = [];
    public List<HeadProvider> Providers { get; init; } = [];

    /// <summary>The facts with each service of the country once, however many offers it has.</summary>
    public TitleHeadFacts InCountry(string country) =>
        this with
        {
            Providers =
            [
                .. Providers
                    .Where(provider => provider.CountryCode == country)
                    .DistinctBy(provider => provider.ProviderId),
            ],
        };
}
