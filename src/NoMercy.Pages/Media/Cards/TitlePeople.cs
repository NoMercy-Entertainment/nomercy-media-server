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

/// <summary>Who today's clients show in a cast or crew row: the web page cuts a row, the apps keep everyone.</summary>
public static class TitlePeople
{
    // How many people a row of a collection or a special holds on today's web page.
    private const int SetLimit = 50;

    public static List<PersonRow> CastOfTitle(this List<PersonRow> people, Screen screen) =>
        people.On(screen, PeopleOrder.Role, PersonRows.CastLimit);

    public static List<PersonRow> CrewOfTitle(this List<PersonRow> people, Screen screen) =>
        people.On(screen, PeopleOrder.Picture, PersonRows.CrewLimit);

    public static List<PersonRow> CastOfSet(this List<PersonRow> people, Screen screen) =>
        people.On(screen, PeopleOrder.Role, SetLimit);

    public static List<PersonRow> CrewOfSet(this List<PersonRow> people, Screen screen) =>
        people.On(screen, PeopleOrder.Name, SetLimit);

    private static List<PersonRow> On(
        this List<PersonRow> people,
        Screen screen,
        PeopleOrder desktopOrder,
        int desktopLimit
    ) =>
        screen switch
        {
            Screen.Desktop => people.Arranged(desktopOrder, desktopLimit),
            _ => people.Arranged(PeopleOrder.RoleThenName, PersonRows.NoLimit),
        };
}
