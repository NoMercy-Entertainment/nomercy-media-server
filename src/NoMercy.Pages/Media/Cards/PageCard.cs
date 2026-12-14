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
using NoMercy.Database.Models;
using NoMercy.Database.Queries.Continue;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Pages.Media.Cards;

/// <summary>One title as a page card draws it, made from a query row.</summary>
public sealed record PageCard
{
    public required string Kind { get; init; }
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string TitleSort { get; init; } = string.Empty;
    public required string Link { get; init; }
    public string? Overview { get; init; }
    public string? Poster { get; init; }
    public string? Backdrop { get; init; }
    public string? Logo { get; init; }
    public ColorPalette? ColorPalette { get; init; }
    public int? HaveItems { get; init; }
    public int? NumberOfItems { get; init; }
    public string? Subtitle { get; init; }
    public DateTime? Added { get; init; }

    public static PageCard Of(TitleCardRow row) =>
        new()
        {
            Kind = row.Kind,
            Id = row.Id.ToString(),
            Title = row.Title,
            TitleSort = row.TitleSort,
            Link = $"/{row.Kind}/{row.Id}",
            Overview = row.Overview,
            Poster = row.Poster,
            Backdrop = row.Backdrop,
            Logo = row.Logo,
            ColorPalette = ColorPalette.FromJsonOrNull(row.ColorPalette),
            HaveItems = row.HaveItems,
            NumberOfItems = row.NumberOfItems,
            Added = row.Added,
        };

    public static PageCard Of(PersonRow row) =>
        new()
        {
            Kind = "person",
            Id = row.Id.ToString(),
            Title = row.Name,
            Link = $"/person/{row.Id}",
            Poster = row.Profile,
            ColorPalette = ColorPalette.FromJsonOrNull(row.ColorPalette),
        };

    // The biography is the overview of the head card.
    public static PageCard Of(PersonFacts facts) =>
        new()
        {
            Kind = "person",
            Id = facts.Id.ToString(),
            Title = facts.Name,
            Link = $"/person/{facts.Id}",
            Overview = facts.Biography,
            Poster = facts.Profile,
            ColorPalette = ColorPalette.FromJsonOrNull(facts.ColorPalette),
        };

    public static PageCard Of(SeasonRow row, int tvId) =>
        new()
        {
            Kind = "season",
            Id = row.SeasonNumber.ToString(),
            Title = row.Title ?? $"Season {row.SeasonNumber}",
            Link = $"/tv/{tvId}/season/{row.SeasonNumber}",
            Poster = row.Poster,
            NumberOfItems = row.EpisodeCount,
        };

    // A list opens on /lists; a collection drops its " Collection" suffix, as today's cards do.
    public static PageCard Of(OverviewCardRow row) =>
        new()
        {
            Kind = row.Kind,
            Id = row.Id,
            Title = row.Kind switch
            {
                MediaTypes.CollectionMediaType => CollectionTitleFormatter.StripCollectionSuffix(
                    row.Title
                ),
                _ => row.Title,
            },
            Link = row.Kind switch
            {
                OverviewCardRow.PlaylistKind => $"/lists/{row.Id}",
                _ => $"/{row.Kind}/{row.Id}",
            },
            Overview = row.Overview,
            Poster = row.Poster,
            Backdrop = row.Backdrop,
            Logo = row.Logo,
            ColorPalette = ColorPalette.FromJsonOrNull(row.ColorPalette),
            HaveItems = row.HaveItems,
            NumberOfItems = row.NumberOfItems,
        };

    // A continue card opens the player of its title.
    public static PageCard Of(ContinueRow row) =>
        new()
        {
            Kind = row.Kind,
            Id = row.Id,
            Title = row.Kind switch
            {
                MediaTypes.CollectionMediaType => CollectionTitleFormatter.StripCollectionSuffix(
                    row.Title
                ),
                _ => row.Title,
            },
            Link = $"/{row.Kind}/{row.Id}/watch",
            Overview = row.Overview,
            Poster = row.Poster,
            Backdrop = row.Backdrop,
            Logo = row.Logo,
            ColorPalette = ColorPalette.FromJsonOrNull(row.ColorPalette),
            HaveItems = row.HaveItems,
            NumberOfItems = row.NumberOfItems,
        };
}

/// <summary>The one title a home card or a hero leads with.</summary>
public sealed record HeroCard
{
    public required string Title { get; init; }
    public required string Link { get; init; }
    public string? Overview { get; init; }
    public string? Backdrop { get; init; }
    public string? Poster { get; init; }
    public bool PosterIsTextless { get; init; }
    public string? Logo { get; init; }
    public ColorPalette? ColorPalette { get; init; }

    public static HeroCard Of(PageCard card) =>
        new()
        {
            Title = card.Title,
            Link = card.Link,
            Overview = card.Overview,
            Backdrop = card.Backdrop,
            Poster = card.Poster,
            Logo = card.Logo,
            ColorPalette = card.ColorPalette,
        };
}
