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
    public const string AddLikedTitle = "components.buttons.add_to_liked";
    public const string RemoveLikedTitle = "components.buttons.remove_from_liked";
    public const string WatchListTitle = "components.buttons.add_to_watchlist";
    public const string RemoveWatchListTitle = "components.buttons.remove_from_watchlist";

    public const string PlayTitle = "components.cards.watch";
    public const string ResumeTitle = "components.buttons.resume";
    public const string NotAvailableTitle = "library.base.not_available";
    public const string UnavailableTitle = "info.unavailable";
    public const string WatchOptionsTitle = "library.base.watch_options";
    public const string SeenTitle = "components.cards.mark_as_watched";
    public const string TrailerTitle = "library.base.watch_trailer";
    public const string ShareTitle = "components.buttons.share";
    public const string AddToListTitle = "components.buttons.add_to_list";
    public const string NoListsTitle = "library.base.no_lists_yet";
    public const string MoreTitle = "components.cards.more_options";
    public const string RescanTitle = "library.base.rescan_files";
    public const string RefreshTitle = "library.base.refresh_metadata";
    public const string EditTitle = "library.base.edit_on_tmdb";

    public const string RemoveContinueTitle = "library.base.remove_from_continue_watching";
    public const string RemoveContinueConfirm =
        "library.base.remove_from_continue_watching_confirm";

    /// <summary>The route that hides a title from the viewer's continue-watching row, as today's home calls it.</summary>
    public const string ContinueRoute = "/userData/continue";

    /// <summary>The route that marks a whole title as watched, as today's info page calls it.</summary>
    public const string SeenRoute = "/userData/seen";

    // Action ids; the id of a request is also the leaf of the title's own address.
    private const string PlayId = "play";
    private const string TrailerId = "trailer";
    private const string SeenId = "seen";
    private const string ShareId = "share";
    private const string AddToListId = "add-to-list";
    private const string NoListsId = "no-lists";
    private const string ManageId = "manage";
    private const string RescanId = "rescan";
    private const string RefreshId = "refresh";
    private const string EditId = "edit";
    private const string RemoveContinueId = "remove-continue";
    private const string LikeId = "like";
    private const string WatchListId = "watch-list";

    // Address leaves, body fields and the kit's own words.
    private const string WatchLeaf = "watch";
    private const string ValueField = "value";
    private const string AddField = "add";
    private const string KindField = "kind";
    private const string MediaIdField = "media_id";
    private const string IdField = "id";
    private const string TypeField = "type";
    private const string NoAction = "none";
    private const string CatalogSource = "tmdb";
    private const string YoutubeSource = "youtube";
    private const string YoutubeSite = "YouTube";

    // Icons.
    public const string TvTrailerIcon = "playCircle";
    private const string PlayIcon = "play";
    private const string NotAvailableIcon = "playUnavailable";
    private const string FilmIcon = "film";
    private const string CheckIcon = "check";
    private const string ShareIcon = "share";
    private const string PlaylistAddIcon = "playlist-add";
    private const string SettingsIcon = "settings";
    private const string ReloadIcon = "arrowRefreshHorizontal";
    private const string EditIcon = "edit";
    private const string TrashIcon = "trash";
    private const string HeartIcon = "heart";
    private const string HeartFilledIcon = "heartFilled";
    private const string BookmarkIcon = "bookmark";
    private const string BookmarkAddIcon = "bookmarkAdd";

    /// <summary>Opens the player on what the viewer continues; shows as not available while no file can play.</summary>
    [Words(PlayTitle, ResumeTitle, NotAvailableTitle)]
    public static UiAction Play(Uri link, bool available, ContinueTarget? nextUp)
    {
        Uri target = nextUp?.Link ?? Path(link, WatchLeaf);
        UiAction play = UiActions.Navigate(PlayId, target).WithIcon(PlayIcon);

        return available switch
        {
            true => Titled(play, nextUp).Primary(),
            false => play.WithTitle(NotAvailableTitle).WithIcon(NotAvailableIcon).Disabled(),
        };
    }

    /// <summary>The main button of a title no file can play, as today's phone and TV app show it.</summary>
    [Words(UnavailableTitle)]
    public static UiAction Unavailable(Uri link) =>
        Play(link, available: false, nextUp: null)
            .WithTitle(UnavailableTitle)
            .WithIcon(PlayIcon)
            .Primary();

    /// <summary>One link per streaming service that has the title; null when none has a link.</summary>
    [Words(WatchOptionsTitle)]
    public static UiAction? WatchOptions(IEnumerable<HeadProvider> providers)
    {
        UiAction[] services =
        [
            .. providers.SelectMany(provider =>
                Uri.TryCreate(provider.Link, UriKind.Absolute, out Uri? page) switch
                {
                    true => new[]
                    {
                        UiActions
                            .Navigate($"{provider.ProviderId}", page)
                            .WithImage(provider.Logo) with
                        {
                            Title = Words.Verbatim(provider.Name),
                        },
                    },
                    false => [],
                }
            ),
        ];

        return services.Length switch
        {
            0 => null,
            _ => UiActions
                .Menu(PlayId, services)
                .WithTitle(WatchOptionsTitle)
                .WithIcon(PlayIcon)
                .Primary(),
        };
    }

    private static UiAction Titled(UiAction play, ContinueTarget? nextUp) =>
        nextUp switch
        {
            { Kind: ContinueTarget.Resume } => play.WithTitle(ResumeTitle),
            _ => play.WithTitle(PlayTitle),
        };

    // The catalog knows trailers of titles without a video of their own, so every title has the button.
    /// <summary>Plays the trailer the catalog has of the title, else one of its YouTube videos, named trailers first.</summary>
    [Words(TrailerTitle)]
    public static UiAction Trailer(string kind, int id, IEnumerable<HeadVideo> videos)
    {
        MediaSource[] sources =
        [
            new(CatalogSource, $"{kind}/{id}"),
            .. videos
                .Where(video =>
                    string.Equals(video.Site, YoutubeSite, StringComparison.OrdinalIgnoreCase)
                )
                .OrderByDescending(IsNamedTrailer)
                .Select(video => new MediaSource(YoutubeSource, video.Src)),
        ];

        return TrailerOf(sources);
    }

    /// <summary>The trailer of a title only its address names, such as a collection or a special.</summary>
    [Words(TrailerTitle)]
    public static UiAction Trailer(Uri link) =>
        TrailerOf([new(CatalogSource, link.OriginalString.TrimStart('/'))]);

    private static UiAction TrailerOf(MediaSource[] sources) =>
        UiActions.Play(TrailerId, sources).WithTitle(TrailerTitle).WithIcon(FilmIcon);

    private static bool IsNamedTrailer(HeadVideo video) =>
        video.Name?.Contains(TrailerId, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Puts the whole title in the viewer's watch history, and takes it out again.</summary>
    [Words(SeenTitle)]
    public static UiAction Seen(string kind, int id, bool isWatched) =>
        SeenRequest(HttpMethod.Post, kind, id)
            .WithTitle(SeenTitle)
            .WithIcon(CheckIcon)
            .AsToggle(isWatched, SeenRequest(HttpMethod.Delete, kind, id));

    private static UiAction SeenRequest(HttpMethod method, string kind, int id) =>
        UiActions.Request(
            SeenId,
            method,
            new Uri(SeenRoute, UriKind.Relative),
            new Dictionary<string, string> { [IdField] = $"{id}", [TypeField] = kind }
        );

    [Words(ShareTitle)]
    public static UiAction Share(Uri link) =>
        UiActions
            .Share(
                ShareId,
                new Uri(
                    ExternalServicesConfig.Current.AppBaseUrl.TrimEnd('/') + link.OriginalString
                )
            )
            .WithTitle(ShareTitle)
            .WithIcon(ShareIcon);

    /// <summary>One request per list of the viewer; one disabled "no lists yet" item when there is none.</summary>
    [Words(AddToListTitle, NoListsTitle)]
    public static UiAction AddToList(string kind, int id, IEnumerable<HeroList> lists)
    {
        UiAction[] items =
        [
            .. lists.Select(list =>
                UiActions.Request(
                    list.Id.ToString(),
                    HttpMethod.Post,
                    new Uri($"/playlists/{list.Id}/items", UriKind.Relative),
                    new Dictionary<string, string> { [KindField] = kind, [MediaIdField] = $"{id}" }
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
            .Menu(AddToListId, menuItems)
            .WithTitle(AddToListTitle)
            .WithIcon(PlaylistAddIcon);
    }

    // Today's modal shows this text and nothing to press.
    private static UiAction NoLists() =>
        new UiAction
        {
            Id = NoListsId,
            Action = new() { Kind = NoAction, Target = string.Empty },
        }
            .WithTitle(NoListsTitle)
            .Disabled();

    /// <summary>The menu at the end of the desktop row, for what a viewer does not need on every visit.</summary>
    [Words(MoreTitle)]
    public static UiAction More(params UiAction[] items) =>
        UiActions.Menu(ManageId, items).WithTitle(MoreTitle).WithIcon(SettingsIcon);

    /// <summary>Rescan and refresh on the title's own routes.</summary>
    [Words(RefreshTitle)]
    public static UiAction[] ReloadItems(Uri link) =>
        [
            Rescan(link),
            Route(RefreshId, HttpMethod.Post, Path(link, RefreshId))
                .WithTitle(RefreshTitle)
                .WithIcon(ReloadIcon),
        ];

    /// <summary>Looks for the files of the title again.</summary>
    [Words(RescanTitle)]
    public static UiAction Rescan(Uri link) =>
        Route(RescanId, HttpMethod.Post, Path(link, RescanId))
            .WithTitle(RescanTitle)
            .WithIcon(ReloadIcon);

    /// <summary>Opens the page that edits the record.</summary>
    [Words(EditTitle)]
    public static UiAction Edit(Uri page) =>
        UiActions.Navigate(EditId, page).WithTitle(EditTitle).WithIcon(EditIcon);

    private static UiAction Route(string id, HttpMethod method, Uri address) =>
        UiActions.Request(id, method, address);

    internal static Uri Path(Uri link, string leaf) =>
        new($"{link.OriginalString}/{leaf}", UriKind.Relative);

    /// <summary>The card menu item of a continue-watching card: a DELETE with the title's kind and id.</summary>
    public static UiAction RemoveFromContinue(string kind, string id) =>
        UiActions
            .Request(
                RemoveContinueId,
                HttpMethod.Delete,
                new Uri(ContinueRoute, UriKind.Relative),
                new Dictionary<string, string> { [IdField] = id, [TypeField] = kind }
            )
            .WithTitle(RemoveContinueTitle)
            .WithIcon(TrashIcon)
            .Destructive()
            .WithConfirm(RemoveContinueConfirm);

    /// <summary>The heart is filled once the title is liked, and its words say what a press does.</summary>
    [Words(AddLikedTitle, RemoveLikedTitle)]
    public static UiAction Like(Uri link, bool isLiked) =>
        isLiked switch
        {
            true => LikeToggle(link, isLiked).WithTitle(RemoveLikedTitle).WithIcon(HeartFilledIcon),
            false => LikeToggle(link, isLiked).WithTitle(AddLikedTitle).WithIcon(HeartIcon),
        };

    private static UiAction LikeToggle(Uri link, bool isLiked) =>
        Write(LikeId, link, ValueField, true)
            .AsToggle(isLiked, Write(LikeId, link, ValueField, false));

    // The icon is a plain bookmark once the title is on the list, and a bookmark with a plus before.
    public static UiAction WatchList(Uri link, bool isOnList) =>
        isOnList switch
        {
            true => WatchListToggle(link, isOnList).WithIcon(BookmarkIcon),
            false => WatchListToggle(link, isOnList).WithIcon(BookmarkAddIcon),
        };

    /// <summary>The watch list as an item of a menu: its words say what a press does.</summary>
    [Words(RemoveWatchListTitle)]
    public static UiAction WatchListItem(Uri link, bool isOnList)
    {
        UiAction item = Write(WatchListId, link, AddField, value: !isOnList);

        return isOnList switch
        {
            true => item.WithTitle(RemoveWatchListTitle).WithIcon(BookmarkIcon),
            false => item.WithTitle(WatchListTitle).WithIcon(BookmarkAddIcon),
        };
    }

    [Words(WatchListTitle)]
    private static UiAction WatchListToggle(Uri link, bool isOnList) =>
        Write(WatchListId, link, AddField, true)
            .WithTitle(WatchListTitle)
            .AsToggle(isOnList, Write(WatchListId, link, AddField, false));

    // The route of the action is its id, as on the title's own address.
    private static UiAction Write(string id, Uri link, string field, bool value) =>
        UiActions.Request(
            id,
            HttpMethod.Post,
            new Uri($"{link.OriginalString}/{id}", UriKind.Relative),
            new Dictionary<string, bool> { [field] = value }
        );
}
