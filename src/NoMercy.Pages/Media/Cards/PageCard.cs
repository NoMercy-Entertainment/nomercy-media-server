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
using NoMercy.Database.Queries.Shared;
using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

/// <summary>One title as a page card draws it, made from a query row.</summary>
public sealed record PageCard
{
    private const string VoiceMark = "(voice)";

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
    public Text? Subtitle { get; init; }
    public DateTime? Added { get; init; }
    public bool HasDied { get; init; }

    /// <summary>The thing the card shows, so a change of it reaches this card alone.</summary>
    public string Shows => Shown.As(Kind, Id);

    public static PageCard From(TitleCardRow row) =>
        Faced(
            row,
            kind: row.Kind,
            id: row.Id.ToString(),
            title: row.Title,
            link: $"/{row.Kind}/{row.Id}"
        ) with
        {
            TitleSort = row.TitleSort,
            Added = row.Added,
        };

    // The words, art and counts every card row carries.
    private static PageCard Faced(
        CardFace face,
        string kind,
        string id,
        string title,
        string link
    ) =>
        new()
        {
            Kind = kind,
            Id = id,
            Title = title,
            Link = link,
            Overview = face.Overview,
            Poster = face.Poster,
            Backdrop = face.Backdrop,
            Logo = face.Logo,
            ColorPalette = ColorPalette.FromJsonOrNull(face.ColorPalette),
            HaveItems = face.HaveItems,
            NumberOfItems = face.NumberOfItems,
        };

    public static PageCard From(PersonRow row) =>
        new()
        {
            Kind = "person",
            Id = row.Id.ToString(),
            Title = row.HasDied switch
            {
                true => $"{row.Name} †",
                false => row.Name,
            },
            Link = $"/person/{row.Id}",
            Poster = row.Profile,
            ColorPalette = ColorPalette.FromJsonOrNull(row.ColorPalette),
            Subtitle = CreditOf(row),
            HasDied = row.HasDied,
        };

    // A voice role is named by its character alone.
    private static Text? CreditOf(PersonRow row) =>
        row.Credit?.Replace(VoiceMark, string.Empty).Trim() switch
        {
            null or "" => null,
            { } credit => Words.Verbatim(credit),
        };

    // The biography is the overview of the head card.
    public static PageCard From(PersonFacts facts) =>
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

    // A collection drops its " Collection" suffix, as today's cards do.
    private static string CardTitle(string kind, string title) =>
        kind switch
        {
            MediaTypes.CollectionMediaType => CollectionTitleFormatter.StripCollectionSuffix(title),
            _ => title,
        };

    public static PageCard From(OverviewCardRow row) =>
        row.Kind switch
        {
            OverviewCardRow.PlaylistKind => Linked(row, $"/lists/{row.Id}") with
            {
                // A list says in words how much it holds; the "2 of 7" mark is for titles with files.
                Subtitle = KitCards.CountOf(row.NumberOfItems),
                HaveItems = null,
                NumberOfItems = null,
            },
            _ => Linked(row, $"/{row.Kind}/{row.Id}"),
        };

    private static PageCard Linked(OverviewCardRow row, string link) =>
        Faced(
            row,
            kind: row.Kind,
            id: row.Id,
            title: CardTitle(row.Kind, row.Title),
            link: link
        ) with
        {
            TitleSort = row.TitleSort ?? string.Empty,
        };

    // A continue card opens the player of its title, on the episode a show continues on.
    public static PageCard From(ContinueRow row) =>
        Faced(
            row,
            kind: row.Kind,
            id: row.Id,
            title: CardTitle(row.Kind, row.Title),
            link: row.StartsOn switch
            {
                { } start =>
                    $"/{row.Kind}/{row.Id}/watch?season={start.Season}&episode={start.Episode}",
                null => $"/{row.Kind}/{row.Id}/watch",
            }
        );
}

/// <summary>The one title a home card or a hero leads with.</summary>
public sealed record HeroCard
{
    public required string Shows { get; init; }
    public required string Title { get; init; }
    public required string Link { get; init; }
    public string? Overview { get; init; }
    public string? Backdrop { get; init; }
    public string? Poster { get; init; }
    public bool PosterIsTextless { get; init; }
    public string? Logo { get; init; }
    public ColorPalette? ColorPalette { get; init; }

    public static HeroCard From(PageCard card) =>
        new()
        {
            Shows = card.Shows,
            Title = card.Title,
            Link = card.Link,
            Overview = card.Overview,
            Backdrop = card.Backdrop,
            Poster = card.Poster,
            Logo = card.Logo,
            ColorPalette = card.ColorPalette,
        };
}
