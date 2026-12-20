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

using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Configuration;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

/// <summary>The buttons a movie or show card offers. Each writes to the title's own address, as today's web client does.</summary>
public static class TitleActions
{
    public const string FavoriteTitle = "components.buttons.favorite";
    public const string WatchListTitle = "components.buttons.add_to_watchlist";

    public const string PlayTitle = "components.cards.watch";
    public const string ResumeTitle = "components.buttons.resume";
    public const string NotAvailableTitle = "library.base.not_available";
    public const string TrailerTitle = "library.base.watch_trailer";
    public const string ShareTitle = "components.buttons.share";
    public const string AddToListTitle = "components.buttons.add_to_list";
    public const string NoListsTitle = "library.base.no_lists_yet";
    public const string ManageTitle = "nav.manage";
    public const string RescanTitle = "library.base.rescan_files";
    public const string RefreshTitle = "library.base.refresh_metadata";
    public const string DeleteTitle = "common.delete";
    public const string EditTitle = "library.base.edit_on_tmdb";
    public const string DeleteConfirm = "library.base.delete_title_confirm";

    public const string RemoveContinueTitle = "library.base.remove_from_continue_watching";
    public const string RemoveContinueConfirm =
        "library.base.remove_from_continue_watching_confirm";

    /// <summary>The route that hides a title from the viewer's continue-watching row, as today's home calls it.</summary>
    public const string ContinueRoute = "/userData/continue";

    private const string RemoveContinueId = "remove-continue";
    private const string TrashIcon = "trash";
    private const string YoutubeSite = "YouTube";

    /// <summary>Opens the player on what the viewer continues; shows as not available while no file can play.</summary>
    public static UiAction Play(Uri link, bool available, ContinueTarget? nextUp)
    {
        Uri target = nextUp?.Link ?? Path(link, "watch");
        UiAction play = UiActions.Navigate("play", target).WithIcon("play");

        return available switch
        {
            true => Titled(play, nextUp).Primary(),
            false => play.WithTitle(NotAvailableTitle).Disabled(),
        };
    }

    private static UiAction Titled(UiAction play, ContinueTarget? nextUp) =>
        nextUp switch
        {
            { Kind: ContinueTarget.Resume } => play.WithTitle(ResumeTitle),
            _ => play.WithTitle(PlayTitle),
        };

    /// <summary>Plays the YouTube videos of the title; null when it has none.</summary>
    public static UiAction? Trailer(IEnumerable<HeadVideo> videos)
    {
        MediaSource[] sources =
        [
            .. videos
                .Where(video =>
                    string.Equals(video.Site, YoutubeSite, StringComparison.OrdinalIgnoreCase)
                )
                .Select(video => new MediaSource("youtube", video.Src)),
        ];

        return sources.Length switch
        {
            0 => null,
            _ => UiActions.Play("trailer", sources).WithTitle(TrailerTitle).WithIcon("film"),
        };
    }

    public static UiAction Share(Uri link) =>
        UiActions
            .Share(
                "share",
                new Uri(
                    ExternalServicesConfig.Current.AppBaseUrl.TrimEnd('/') + link.OriginalString
                )
            )
            .WithTitle(ShareTitle)
            .WithIcon("share");

    /// <summary>One request per list of the viewer; one disabled "no lists yet" item when there is none.</summary>
    public static UiAction AddToList(string kind, int id, IEnumerable<HeroList> lists)
    {
        UiAction[] items =
        [
            .. lists.Select(list =>
                UiActions.Request(
                    list.Id.ToString(),
                    HttpMethod.Post,
                    new Uri($"/playlists/{list.Id}/items", UriKind.Relative),
                    new Dictionary<string, string> { ["kind"] = kind, ["media_id"] = $"{id}" }
                ) with
                {
                    Title = Words.Verbatim(list.Name),
                }
            ),
        ];

        UiAction[] menuItems = items.Length switch
        {
            0 => [NoLists()],
            _ => items,
        };

        return UiActions
            .Menu("add-to-list", menuItems)
            .WithTitle(AddToListTitle)
            .WithIcon("playlist-add");
    }

    // Today's modal shows this text and nothing to press.
    private static UiAction NoLists() =>
        new UiAction
        {
            Id = "no-lists",
            Action = new() { Kind = "none", Target = string.Empty },
        }
            .WithTitle(NoListsTitle)
            .Disabled();

    /// <summary>Rescan, refresh and delete on the title's own routes, then the edit page of TMDB.</summary>
    public static UiAction Manage(string kind, int id, Uri link) =>
        UiActions
            .Menu(
                "manage",
                Route("rescan", HttpMethod.Post, Path(link, "rescan")).WithTitle(RescanTitle),
                Route("refresh", HttpMethod.Post, Path(link, "refresh")).WithTitle(RefreshTitle),
                Route("delete", HttpMethod.Delete, link)
                    .WithTitle(DeleteTitle)
                    .Destructive()
                    .WithConfirm(DeleteConfirm),
                UiActions
                    .Navigate("edit", new Uri($"https://www.themoviedb.org/{kind}/{id}/edit"))
                    .WithTitle(EditTitle)
            )
            .WithTitle(ManageTitle)
            .WithIcon("settings");

    private static UiAction Route(string id, HttpMethod method, Uri address) =>
        UiActions.Request(id, method, address);

    private static Uri Path(Uri link, string leaf) =>
        new($"{link.OriginalString}/{leaf}", UriKind.Relative);

    /// <summary>The card menu item of a continue-watching card: a DELETE with the title's kind and id.</summary>
    public static UiAction RemoveFromContinue(string kind, string id) =>
        UiActions
            .Request(
                RemoveContinueId,
                HttpMethod.Delete,
                new Uri(ContinueRoute, UriKind.Relative),
                new Dictionary<string, string> { ["id"] = id, ["type"] = kind }
            )
            .WithTitle(RemoveContinueTitle)
            .WithIcon(TrashIcon)
            .Destructive()
            .WithConfirm(RemoveContinueConfirm);

    public static UiAction Like(Uri link, bool isLiked) =>
        Write("like", link, "value", true)
            .WithTitle(FavoriteTitle)
            .WithIcon("heart")
            .AsToggle(isLiked, Write("like", link, "value", false));

    // The icon is a plain bookmark once the title is on the list, and a bookmark with a plus before.
    public static UiAction WatchList(Uri link, bool isOnList) =>
        isOnList switch
        {
            true => WatchListToggle(link, isOnList).WithIcon("bookmark"),
            false => WatchListToggle(link, isOnList).WithIcon("bookmarkAdd"),
        };

    private static UiAction WatchListToggle(Uri link, bool isOnList) =>
        Write("watch-list", link, "add", true)
            .WithTitle(WatchListTitle)
            .AsToggle(isOnList, Write("watch-list", link, "add", false));

    // The route of the action is its id, as on the title's own address.
    private static UiAction Write(string id, Uri link, string field, bool value) =>
        UiActions.Request(
            id,
            HttpMethod.Post,
            new Uri($"{link.OriginalString}/{id}", UriKind.Relative),
            new Dictionary<string, bool> { [field] = value }
        );
}
