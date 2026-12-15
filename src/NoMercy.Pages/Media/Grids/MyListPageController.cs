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
using NoMercy.Authorization;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Grids;

/// <summary>The movies and shows on the watch list of the user, the newest first.</summary>
[Tags("Media")]
[Page("pages/mylist")]
public class MyListPageController(WatchListQueries watchList) : ListGridPage<TitleCardRow>
{
    protected override string GridId => "mylist";

    protected override Task<List<TitleCardRow>> All() =>
        watchList.Titles(ClientInfo.Account.UserId(), ClientInfo.Language, Aborted);

    protected override IComponent? Card(TitleCardRow row) => KitCards.Card(PageCard.From(row));

    [Slot]
    [UpdateOn<WatchList>]
    public override Task<NMGrid?> Grid(string? after = null) => base.Grid(after);

    [Slot]
    [UpdateOn<WatchList>]
    [Words(NothingTitle, NothingMessage)]
    public override Task<NMEmptyState?> NothingToShow() => base.NothingToShow();
}
