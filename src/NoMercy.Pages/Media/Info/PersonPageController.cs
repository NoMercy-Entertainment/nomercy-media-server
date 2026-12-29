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

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Kit.Own;
using NoMercy.Pages.Drawers;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Info;

/// <summary>
/// One person as a Rune page, beside today's GET /person/{id}: who they are, what they are known for and
/// all their work. A TV shows the titles the server holds, as rows.
/// </summary>
[Tags("Media")]
[Page("pages/person/{id}")]
public class PersonPageController(PersonPageProvider people) : MediaPage
{
    private Task<PersonTitles?>? _person;

    // One read for the page: the TV draws its slots from it.
    private Task<PersonTitles?> PersonLoad(string id) =>
        _person ??= people.TitlesAsync(RouteId.Number(id), Aborted);

    [Slot(Order = AbovePageSlots)]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [NotFoundWhenEmpty]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMInfoHero?> InfoHero(string id)
    {
        PersonTitles? titles = await PersonLoad(id);
        NameAfter(titles?.Person.Facts.Name);

        return titles?.ToInfoHero(ClientInfo.Device.Screen, Texts);
    }

    [Slot(Order = AbovePageSlots)]
    [ShowFor(Screen.Tv)]
    [NotFoundWhenEmpty]
    [UpdateOn(When.PageLoad)]
    public async Task<NMHero?> BigPicture(string id) => (await PersonLoad(id))?.ToBigPicture();

    // The big picture has room for five lines, so the buttons under it open the whole text, as on a title page.
    [Slot]
    [ShowFor(Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    [Words(PersonHeroView.ReadMoreTitle)]
    public async Task<NMInfoHero?> Buttons(string id) =>
        (await PersonLoad(id))?.ToTvButtons(
            DrawerActions.IdOf<PersonPageController>(
                nameof(WholeBiography),
                PersonHeroView.BiographyName,
                id
            )
        );

    [Slot]
    [ShowFor(Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    [Words(PersonHeroView.KnownForTitle)]
    public async Task<NMCarousel?> KnownFor(string id) =>
        await PersonLoad(id) switch
        {
            null => null,
            { } titles => CardRows.From(PersonHeroView.KnownForTitle, titles.KnownByRole()),
        };

    [Slot]
    [ShowFor(Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public Task<NMCarousel?> Acting(string id) => HeldRow(id, CreditGroup.Acting());

    [Slot]
    [ShowFor(Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public Task<NMCarousel?> Production(string id) => HeldRow(id, CreditGroup.Production());

    [Slot]
    [ShowFor(Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public Task<NMCarousel?> Writing(string id) => HeldRow(id, CreditGroup.Writing());

    [Slot]
    [ShowFor(Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public Task<NMCarousel?> Directing(string id) => HeldRow(id, CreditGroup.Directing());

    [Slot]
    [ShowFor(Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public Task<NMCarousel?> Crew(string id) => HeldRow(id, CreditGroup.Crew());

    [Slot]
    [ShowFor(Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public Task<NMCarousel?> Creator(string id) => HeldRow(id, CreditGroup.Creator());

    /// <summary>The side panel with the whole biography; "Read more" opens it.</summary>
    [Slot]
    [ShowFor(Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    [Words(PersonHeroView.BiographyTitle)]
    public async Task<NMDrawer?> WholeBiography(string id) =>
        (await PersonLoad(id))?.ToBiographyPanel();

    private async Task<NMCarousel?> HeldRow(string id, CreditGroup group) =>
        await PersonLoad(id) switch
        {
            null => null,
            { } titles => CardRows.From(group.Title, titles.HeldIn(group)),
        };
}
