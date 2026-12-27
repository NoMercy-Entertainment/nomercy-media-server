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

using NoMercy.Pages.Media.Info;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

/// <summary>What a manager does with a collection or a special, on the routes today's pages call.</summary>
public static class TitleSetActions
{
    public const string EditMetadataTitle = "library.base.edit_metadata";

    /// <summary>A collection comes from TMDB: it can be read again there, and is edited there.</summary>
    public static UiAction[] OfCollection(string id, Uri link) =>
        [
            .. TitleActions.ReloadItems(link),
            TitleRecordActions.AddAll(link),
            TitleRecordActions.Delete(link, TitleRecordActions.CollectionKind),
            TitleRecordActions.TmdbEdit(TitleRecordActions.CollectionKind, RouteId.Number(id)),
        ];

    /// <summary>A special is made on this server: the dashboard edits and deletes it.</summary>
    [Words(EditMetadataTitle)]
    public static UiAction[] OfSpecial(string id, Uri link)
    {
        Uri record = new($"/dashboard/specials/{id}", UriKind.Relative);

        return
        [
            TitleActions.Rescan(link),
            // Today's special page is the collection page, and says so here.
            TitleRecordActions.Delete(record, TitleRecordActions.CollectionKind),
            TitleActions.Edit(record).WithTitle(EditMetadataTitle),
        ];
    }
}
