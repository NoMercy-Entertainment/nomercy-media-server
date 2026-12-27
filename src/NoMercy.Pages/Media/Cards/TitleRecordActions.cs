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

using NoMercy.Database.Queries.Libraries;
using NoMercy.NmSystem.Domain;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

/// <summary>Adds and deletes the record of a title, a collection or a special; each names its kind, as today.</summary>
public static class TitleRecordActions
{
    public const string AddMovieTitle = "library.base.add_movie";
    public const string AddTvTitle = "library.base.add_tv";
    public const string AddCollectionTitle = "library.base.add_collection";
    public const string DeleteMovieTitle = "library.base.delete_movie";
    public const string DeleteTvTitle = "library.base.delete_tv";
    public const string DeleteCollectionTitle = "library.base.delete_collection";
    public const string DeleteConfirm = "library.base.delete_title_confirm";
    public const string MissingTitle = "library.base.show_missing_episodes";
    public const string CollectionKind = "collection";

    private const string AddToLibraryId = "add-to-library";
    private const string DeleteId = "delete";
    private const string MissingId = "missing";
    private const string AddLeaf = "add";
    private const string LibraryField = "libraryId";

    private const string FolderAddIcon = "folderAdd";
    private const string FolderRemoveIcon = "folderRemove";
    private const string SearchIcon = "searchMagnifyingGlass";

    /// <summary>Puts the title in a library: a list when more than one library fits, null when none does.</summary>
    [Words(AddMovieTitle, AddTvTitle)]
    public static UiAction? AddToLibrary(
        Uri link,
        IReadOnlyList<LibraryMenuRow> libraries,
        string kind
    )
    {
        UiAction[] requests =
        [
            .. libraries.Select(library =>
                UiActions.Request(
                    $"{library.Id}",
                    HttpMethod.Post,
                    TitleActions.Path(link, $"{AddLeaf}?{LibraryField}={library.Id}")
                ) with
                {
                    Title = Words.Verbatim(library.Title),
                }
            ),
        ];
        UiAction? action = requests switch
        {
            [] => null,
            [UiAction only] => only with { Id = AddToLibraryId },
            _ => UiActions.Menu(AddToLibraryId, requests),
        };
        Text title = kind switch
        {
            MediaTypes.TvMediaType => new Text(AddTvTitle),
            _ => new Text(AddMovieTitle),
        };

        return action switch
        {
            null => null,
            { } add => add.WithIcon(FolderAddIcon) with { Title = title },
        };
    }

    /// <summary>Puts every title of a collection in the library.</summary>
    [Words(AddCollectionTitle)]
    public static UiAction AddAll(Uri link) =>
        UiActions
            .Request(AddToLibraryId, HttpMethod.Post, TitleActions.Path(link, AddLeaf))
            .WithTitle(AddCollectionTitle)
            .WithIcon(FolderAddIcon);

    /// <summary>Opens the page of the episodes the server has no file of.</summary>
    [Words(MissingTitle)]
    public static UiAction MissingEpisodes(Uri link) =>
        UiActions
            .Navigate(MissingId, TitleActions.Path(link, MissingId))
            .WithTitle(MissingTitle)
            .WithIcon(SearchIcon);

    /// <summary>Deletes the record at this address, after a question.</summary>
    [Words(DeleteMovieTitle, DeleteTvTitle, DeleteCollectionTitle, DeleteConfirm)]
    public static UiAction Delete(Uri record, string kind)
    {
        Text title = kind switch
        {
            MediaTypes.TvMediaType => new Text(DeleteTvTitle),
            CollectionKind => new Text(DeleteCollectionTitle),
            _ => new Text(DeleteMovieTitle),
        };

        return UiActions
            .Request(DeleteId, HttpMethod.Delete, record)
            .WithIcon(FolderRemoveIcon)
            .Destructive()
            .WithConfirm(DeleteConfirm) with
        {
            Title = title,
        };
    }

    /// <summary>Opens the edit page of the record on TMDB.</summary>
    public static UiAction TmdbEdit(string kind, int id) =>
        TitleActions.Edit(new($"https://www.themoviedb.org/{kind}/{id}/edit"));
}
