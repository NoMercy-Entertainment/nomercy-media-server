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

using NoMercy.Database.Queries.People;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

/// <summary>A person with the cards of the titles the viewer can play, by the thing each card shows.</summary>
public sealed record PersonTitles(PersonRecord Person, IReadOnlyDictionary<string, PageCard> Held)
{
    /// <summary>The titles the person is known for, the best known first; one the server holds has its real card.</summary>
    public IEnumerable<PageCard> KnownFor() => BestKnown(CardOf);

    /// <summary>The same titles for a TV, which names the character under each.</summary>
    public IEnumerable<PageCard> KnownByRole() =>
        BestKnown(credit =>
            credit.IsActing switch
            {
                true => Named(CardOf(credit), credit),
                false => CardOf(credit),
            }
        );

    private IEnumerable<PageCard> BestKnown(Func<PersonCredit, PageCard> draw) =>
        Person
            .Credits.OrderByDescending(credit => credit.Fame)
            .Select(draw)
            .DistinctBy(card => card.Shows)
            .Take(PersonRows.CastLimit);

    /// <summary>The cards of the held titles in a group, each once, with the character or the job under it.</summary>
    public IEnumerable<PageCard> HeldIn(CreditGroup group) =>
        Person
            .Credits.Where(group.Holds)
            .Where(Holds)
            .Select(credit => Named(CardOf(credit), credit))
            .DistinctBy(card => card.Shows);

    private static PageCard Named(PageCard card, PersonCredit credit) =>
        card with
        {
            Subtitle = credit.Role switch
            {
                null or "" => null,
                { } role => Words.Verbatim(role),
            },
        };

    public bool Holds(PersonCredit credit) => Held.ContainsKey(ShownBy(credit));

    private PageCard CardOf(PersonCredit credit) =>
        Held.GetValueOrDefault(ShownBy(credit))
        ?? new()
        {
            Kind = credit.Kind,
            Id = $"{credit.TitleId}",
            Title = credit.Title,
            Link = LinkOf(credit),
            Poster = credit.Poster,
            Backdrop = credit.Backdrop,
        };

    public static string LinkOf(PersonCredit credit) => $"/{credit.Kind}/{credit.TitleId}";

    private static string ShownBy(PersonCredit credit) =>
        Shown.As(credit.Kind, $"{credit.TitleId}");
}
