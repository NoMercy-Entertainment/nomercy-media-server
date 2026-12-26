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

using System.Globalization;
using NoMercy.Database.Models.People;
using NoMercy.Database.Queries.People;
using NoMercy.Kit.Own;
using NoMercy.Pages.Texts;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

public static class PersonHeroView
{
    public const string KnownForTitle = "person.known_for";
    public const string CreditsTitle = "person.known_credits";
    public const string BiographyTitle = "library.base.biography";
    public const string GenderTitle = "person.gender";
    public const string BirthdayTitle = "person.birthday";
    public const string PlaceOfBirthTitle = "person.place_of_birth";

    private const string DateFormat = "yyyy-MM-dd";
    private const string VoiceMark = "(voice)";
    private const string RoleSeparator = " / ";
    private const string DeathMark = " †";

    /// <summary>The name, biography and best known picture of the person as a TV page draws them.</summary>
    public static NMHero ToBigPicture(this PersonTitles titles)
    {
        PageCard card = PageCard.From(titles.Person.Facts);
        string mark = titles.Person.Facts.DeathDay switch
        {
            null => string.Empty,
            _ => DeathMark,
        };

        return KitCards.Hero(
            HeroCard.From(card with { Title = card.Title + mark, Backdrop = BackdropOf(titles) })
        );
    }

    // A desktop names the biography; on a phone and a tablet the text stands alone, as in today's app.
    [Words(BiographyTitle)]
    private static NMOverview BiographyOf(PersonFacts facts, Screen screen)
    {
        NMOverview biography = NMOverview.From(facts.Biography);

        return screen switch
        {
            Screen.Desktop => biography.WithTitle(BiographyTitle),
            _ => biography,
        };
    }

    public static NMInfoHero ToInfoHero(this PersonTitles titles, Screen screen, ViewerTexts texts)
    {
        PersonFacts facts = titles.Person.Facts;
        PageCard card = PageCard.From(facts);

        return HeroParts
            .Pictured(card, BackdropOf(titles))
            .WithLayout(InfoHeroLayout.Person)
            .WithPictures(titles.Person.Pictures)
            .WithIsDead(facts.DeathDay is not null)
            .WithControls([
                TitleActions.Share(new(card.Link, UriKind.Relative)),
                .. PersonLinks.Of(facts.Id, facts.ExternalIds),
                TitleActions.More(TitleActions.Edit(PersonLinks.EditPage(facts.Id))),
            ])
            .WithInfo([
                DetailsOf(titles.Person, texts),
                BiographyOf(facts, screen),
            ])
            .WithExtra(new NMContainer().WithLayout(ContainerLayout.Column).WithItems(Work(titles)))
            .WithShows(card.Shows);
    }

    [Words(KnownForTitle)]
    public static NMCarousel? KnownForRow(this PersonTitles titles) =>
        CardRows.From(KnownForTitle, titles.KnownFor());

    // The page has the picture of the best known title that has one.
    private static string? BackdropOf(PersonTitles titles) =>
        titles.KnownFor().Select(card => card.Backdrop).FirstOrDefault(path => path is not null);

    private static IEnumerable<IComponent?> Work(PersonTitles titles) =>
        [
            titles.KnownForRow(),
            .. CreditGroup.All().Select(group => ListOf(titles, group)),
        ];

    private static NMCreditList? ListOf(PersonTitles titles, CreditGroup group)
    {
        List<CreditListItem> items =
        [
            .. titles.Person.Credits.Where(group.Holds).Select(credit => ItemOf(titles, credit)),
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

    [Words(KnownForTitle, CreditsTitle, GenderTitle, BirthdayTitle, PlaceOfBirthTitle)]
    private static NMDetails DetailsOf(PersonRecord person, ViewerTexts texts) =>
        new NMDetails().WithItems([
            new("known-for", KnownForTitle, person.Facts.KnownForDepartment),
            new("credits", CreditsTitle, $"{person.Credits.Count}"),
            new("gender", GenderTitle, GenderOf(person.Gender, texts)),
            new(
                "birthday",
                BirthdayTitle,
                Date: person.Facts.BirthDay?.ToString(DateFormat, CultureInfo.InvariantCulture),
                Until: person.Facts.DeathDay?.ToString(DateFormat, CultureInfo.InvariantCulture),
                IsAge: true
            ),
            new("place-of-birth", PlaceOfBirthTitle, person.Facts.PlaceOfBirth),
        ]);

    private static string? GenderOf(TmdbGender gender, ViewerTexts texts) =>
        gender switch
        {
            TmdbGender.Female => texts.Of("person.female"),
            TmdbGender.Male => texts.Of("person.male"),
            TmdbGender.NonBinary => texts.Of("person.non_binary"),
            _ => null,
        };
}
