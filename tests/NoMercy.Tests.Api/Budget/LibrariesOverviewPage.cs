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

using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Api.Services;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Rune;
using NoMercy.Tests.Api.Media;
using NoMercy.Tests.Database.Queries.Budget;

namespace NoMercy.Tests.Api.Budget;

/// <summary>The Rune libraries page over a budget database, with the real repositories.</summary>
internal static class LibrariesOverviewPage
{
    public static LibrariesPageController Over(BudgetDatabase database, Screen screen)
    {
        ClientInfo client = LibrariesGoldenTests.Client(screen);
        MediaContext context = database.CreateDbContext();

        LibraryPagesService pages = new(
            new LibraryRepository(database),
            new CollectionRepository(database),
            new SpecialRepository(context, database),
            new HomeRepository(context, database),
            new UserPlaylistRepository(database),
            client
        );

        return new(pages, new LibraryQueries(database), LibrariesPageAnimeTests.NoAnime())
        {
            ControllerContext = LibrariesPageSlotTests.ContextFor(screen),
        };
    }
}
