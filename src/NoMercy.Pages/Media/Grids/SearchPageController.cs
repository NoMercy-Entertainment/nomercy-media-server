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
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Grids;

/// <summary>
/// The movies and shows that match a query (the id is the query text), only from libraries the user
/// may see. Today's GET /search/video lets every user find every title; this page does not.
/// </summary>
[Tags("Media")]
[Page("pages/search/{id}")]
public class SearchPageController(TitleSearchQueries search) : DetailGridPage
{
    protected override string GridId => "search-titles";

    protected override Task<List<TitleCardRow>> All(string id) =>
        search.Titles(ClientInfo.Account.UserId(), id, ClientInfo.Language, Aborted);
}
