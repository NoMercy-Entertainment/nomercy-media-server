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

/// <summary>The facts of a person in the order and the rows of today's page on that screen.</summary>
public static class PersonDetails
{
    public const string CreditsTitle = "person.credits";
    public const string KnownCreditsTitle = "person.known_credits";
    public const string GenderTitle = "person.gender";
    public const string BirthdayTitle = "person.birthday";
    public const string PlaceOfBirthTitle = "person.place_of_birth";

    private const string DateFormat = "yyyy-MM-dd";

    // In the hand: a row for the work and the birthday and a row for the rest. A desktop lets one row wrap.
    public static NMDetails[] ToDetails(this PersonRecord person, Screen screen, ViewerTexts texts)
    {
        DetailItem knownFor = KnownForOf(person);
        DetailItem credits = CreditsOf(person, screen);
        DetailItem gender = GenderOf(person, texts);
        DetailItem birthday = BirthdayOf(person);
        DetailItem place = PlaceOf(person);

        return screen switch
        {
            Screen.Desktop => [Row(knownFor, credits, gender, birthday, place)],
            _ => [Row(knownFor, credits, birthday), Row(gender, place)],
        };
    }

    private static NMDetails Row(params DetailItem[] items) => new NMDetails().WithItems(items);

    [Words(PersonHeroView.KnownForTitle)]
    private static DetailItem KnownForOf(PersonRecord person) =>
        new("known-for", PersonHeroView.KnownForTitle, person.Facts.KnownForDepartment);

    [Words(CreditsTitle, KnownCreditsTitle)]
    private static DetailItem CreditsOf(PersonRecord person, Screen screen) =>
        screen switch
        {
            Screen.Desktop => new("credits", KnownCreditsTitle, $"{person.Credits.Count}"),
            _ => new("credits", CreditsTitle, $"{person.Credits.Count}"),
        };

    [Words(BirthdayTitle)]
    private static DetailItem BirthdayOf(PersonRecord person) =>
        new(
            "birthday",
            BirthdayTitle,
            Date: person.Facts.BirthDay?.ToString(DateFormat, CultureInfo.InvariantCulture),
            Until: person.Facts.DeathDay?.ToString(DateFormat, CultureInfo.InvariantCulture),
            IsAge: true
        );

    [Words(PlaceOfBirthTitle)]
    private static DetailItem PlaceOf(PersonRecord person) =>
        new("place-of-birth", PlaceOfBirthTitle, person.Facts.PlaceOfBirth);

    [Words(GenderTitle)]
    private static DetailItem GenderOf(PersonRecord person, ViewerTexts texts) =>
        new("gender", GenderTitle, GenderName(person.Gender, texts));

    private static string? GenderName(TmdbGender gender, ViewerTexts texts) =>
        gender switch
        {
            TmdbGender.Female => texts.Of("person.female"),
            TmdbGender.Male => texts.Of("person.male"),
            TmdbGender.NonBinary => texts.Of("person.non_binary"),
            _ => null,
        };
}
