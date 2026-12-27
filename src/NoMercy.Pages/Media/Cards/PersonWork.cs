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
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

/// <summary>The work of a person under the facts: what they are known for, then one list per group.</summary>
public static class PersonWork
{
    private const string VoiceMark = "(voice)";
    private const string RoleSeparator = " / ";

    // Today's room at the sides of the page in the hand, and of its row of cards.
    private const int PageSide = 18;
    private const int RowSide = 16;
    private const int PartGap = 12;

    public static NMContainer ToWork(this PersonTitles titles, Screen screen) =>
        screen switch
        {
            Screen.Desktop => Column([titles.KnownForRow(), .. Lists(titles, screen)]),
            _ => Column([
                    Inset(RowSide, titles.KnownForRow()),
                    Inset(PageSide, [.. Lists(titles, screen)]),
                ])
                .WithProperties(Room(side: 0, gap: PartGap)),
        };

    private static NMContainer Column(IEnumerable<IComponent?> parts) =>
        new NMContainer().WithLayout(ContainerLayout.Column).WithItems(parts);

    private static NMContainer? Inset(int side, params IComponent?[] parts) =>
        parts.Any(part => part is not null) switch
        {
            true => Column(parts).WithProperties(Room(side, gap: 0)),
            false => null,
        };

    private static ContainerProperties Room(int side, int gap) =>
        new()
        {
            HorizontalPadding = side,
            VerticalPadding = 0,
            Spacing = gap,
        };

    private static IEnumerable<IComponent?> Lists(PersonTitles titles, Screen screen) =>
        CreditGroup.All().Select(group => ListOf(titles, group, screen));

    // Today's app leaves out what the server does not hold; the website lists it without a play button.
    private static NMCreditList? ListOf(PersonTitles titles, CreditGroup group, Screen screen)
    {
        List<CreditListItem> items =
        [
            .. titles
                .Person.Credits.Where(group.Holds)
                .Where(credit => screen is Screen.Desktop || titles.Holds(credit))
                .Select(credit => ItemOf(titles, credit)),
        ];

        return items.Count switch
        {
            0 => null,
            _ => new NMCreditList().WithTitle(group.Title).WithItems(items),
        };
    }

    private static CreditListItem ItemOf(PersonTitles titles, PersonCredit credit)
    {
        string link = PersonTitles.LinkOf(credit);

        return new(
            Id: $"{credit.Kind}-{credit.TitleId}-{credit.CreditId}",
            Title: credit.Title,
            Link: link,
            Year: credit.Released?.Year,
            Episodes: credit.Episodes switch
            {
                0 => null,
                int count => count,
            },
            Roles: RolesOf(credit),
            Play: titles.Holds(credit) switch
            {
                true => $"{link}/watch",
                false => null,
            }
        );
    }

    private static string[] RolesOf(PersonCredit credit) =>
        (credit.Role ?? string.Empty)
            .Replace(VoiceMark, string.Empty)
            .Split(
                RoleSeparator,
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
            );
}
