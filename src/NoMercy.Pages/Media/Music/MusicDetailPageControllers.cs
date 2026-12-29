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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;
using Playlist = NoMercy.Database.Models.Music.Playlist;

namespace NoMercy.Pages.Media.Music;

/// <summary>The shared parts of a music detail page: who asks, and the id the route names.</summary>
[Authorize(Policy = MediaPermissionKeys.MusicRead)]
public abstract class MusicDetailPage(MusicDetailQueries queries) : MediaPage
{
    protected MusicDetailQueries Queries { get; } = queries;

    protected Guid UserId => ClientInfo.Account.UserId();

    // An id that is no Guid names nothing, as the empty Guid does.
    protected static Guid IdOf(string id) =>
        Guid.TryParse(id, out Guid parsed) switch
        {
            true => parsed,
            false => Guid.Empty,
        };

    protected static async Task<NMEmptyState?> NothingOf(Task<List<MusicTrackLine>> lines) =>
        (await lines).Count switch
        {
            0 => OffsetGridPage.NothingYet(),
            _ => null,
        };
}

/// <summary>A head and one track list that follow the libraries, above the page's own rows.</summary>
/// <remarks>A like loads the one head or row that shows the liked thing, never a whole slot.</remarks>
public abstract class MusicTracksPage(MusicDetailQueries queries) : MusicDetailPage(queries)
{
    protected abstract Task<MusicHeadRow?> HeadRow(Guid id);

    protected abstract MusicTrackList ListOf(Guid id);

    protected abstract Task<List<MusicTrackLine>> Lines(Guid id);

    /// <summary>The right that today's edit route asks for; null for a page nobody edits.</summary>
    protected virtual string? EditRight => null;

    // Only a desktop changes a cover from its page: the target of a phone is the app, which has no such press.
    private bool MayEdit =>
        ClientInfo.Device.Screen == Screen.Desktop
        && EditRight is { } right
        && ClientInfo.Account.Can(right);

    [Slot(Order = AbovePageSlots)]
    [ShowFor(Screen.Desktop, Screen.Cast)]
    [NotFoundWhenEmpty]
    [UpdateOn<Library>]
    [Words(
        MusicHeads.AlbumKind,
        MusicHeads.ArtistKind,
        MusicHeads.PlaylistKind,
        MusicHeads.GenreKind,
        MusicListActions.EditTitle
    )]
    public virtual async Task<NMMusicHead?> Head(string id)
    {
        if (await Read(id) is not { } read)
            return null;

        return MayEdit switch
        {
            true => read.Head.WithActions(MusicListActions.Edit(read.Row, read.List)),
            false => read.Head,
        };
    }

    private sealed record HeadRead(
        MusicHeadRow Row,
        MusicTrackList List,
        List<MusicTrackLine> Lines,
        NMMusicHead Head
    );

    // The page takes the name of what it shows; nothing for an id that names nothing.
    private async Task<HeadRead?> Read(string id)
    {
        Guid listId = IdOf(id);
        if (await HeadRow(listId) is not { } row)
            return null;

        NameAfter(MusicHeads.NameOf(row));

        MusicTrackList list = ListOf(listId);
        List<MusicTrackLine> lines = await Lines(listId);

        return new(row, list, lines, MusicHeads.Of(row, list, lines));
    }

    /// <summary>The head and the tracks as one slot: beside each other on a TV, one scroll with a name bar on a phone.</summary>
    [Slot(Order = AbovePageSlots)]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Tv)]
    [NotFoundWhenEmpty]
    [UpdateOn<Library>]
    [Words(
        MusicHeads.AlbumKind,
        MusicHeads.ArtistKind,
        MusicHeads.PlaylistKind,
        MusicHeads.GenreKind,
        MusicListActions.PlayTitle,
        MusicListActions.FavoriteTitle,
        MusicListActions.UnfavoriteTitle
    )]
    public virtual async Task<NMTrackList?> HeadedTracks(string id) =>
        await Read(id) switch
        {
            null => null,
            { } read => MusicTrackRows.Headed(
                read.List,
                read.Row,
                read.Lines,
                read.Head,
                ClientInfo.Device.Screen
            ),
        };

    [Slot(Order = AbovePageSlots)]
    [ShowFor(Screen.Desktop, Screen.Cast)]
    [UpdateOn<Library>]
    [Words(
        MusicListActions.PlayTitle,
        MusicListActions.FavoriteTitle,
        MusicListActions.UnfavoriteTitle
    )]
    public virtual async Task<NMTrackList?> Tracks(string id) =>
        MusicTrackRows.List(ListOf(IdOf(id)), await HeadRow(IdOf(id)), await Lines(IdOf(id)));

    [Slot(Order = AbovePageSlots)]
    [UpdateOn<Library>]
    [Words(OffsetGridPage.NothingTitle, OffsetGridPage.NothingMessage)]
    public virtual Task<NMEmptyState?> NothingToShow(string id) => NothingOf(Lines(IdOf(id)));
}

/// <summary>One album as a Rune page, beside today's GET /music/albums/{id}: its head, then its tracks.</summary>
[Tags("Music")]
[Page("pages/music/albums/{id}")]
public class AlbumPageController(MusicDetailQueries queries) : MusicTracksPage(queries)
{
    protected override Task<MusicHeadRow?> HeadRow(Guid id) =>
        Queries.AlbumHead(UserId, id, Aborted);

    protected override string EditRight => MediaPermissionKeys.MusicManage;

    protected override MusicTrackList ListOf(Guid id) => MusicTrackList.Album(id);

    protected override Task<List<MusicTrackLine>> Lines(Guid id) =>
        Queries.AlbumTracks(UserId, id, Aborted);
}

/// <summary>One playlist as a Rune page, beside today's GET /music/playlists/{id}: its head, then its tracks.</summary>
[Tags("Music")]
[Page("pages/music/playlists/{id}")]
public class PlaylistPageController(MusicDetailQueries queries) : MusicTracksPage(queries)
{
    protected override Task<MusicHeadRow?> HeadRow(Guid id) =>
        Queries.PlaylistHead(UserId, id, Aborted);

    protected override string EditRight => MediaPermissionKeys.PlaylistsManage;

    protected override MusicTrackList ListOf(Guid id) => MusicTrackList.Playlist(id);

    protected override Task<List<MusicTrackLine>> Lines(Guid id) =>
        Queries.PlaylistTracks(UserId, id, Aborted);

    [UpdateOn<Playlist>]
    public override Task<NMMusicHead?> Head(string id) => base.Head(id);

    [UpdateOn<Playlist>]
    public override Task<NMTrackList?> Tracks(string id) => base.Tracks(id);

    [UpdateOn<Playlist>]
    public override Task<NMTrackList?> HeadedTracks(string id) => base.HeadedTracks(id);

    [UpdateOn<Playlist>]
    public override Task<NMEmptyState?> NothingToShow(string id) => base.NothingToShow(id);
}

/// <summary>The tracks the user likes as a Rune page, beside today's GET /music/tracks.</summary>
[Tags("Music")]
[Page("pages/music/tracks", Title = "music.favorite_tracks")]
public class LikedTracksPageController(MusicDetailQueries queries) : MusicDetailPage(queries)
{
    [Slot]
    [ShowFor(Screen.Desktop, Screen.Cast)]
    [UpdateOn<MusicLike>]
    [Words(MusicHeads.TrackKind, MusicHeads.LikedTitle)]
    public async Task<NMMusicHead> Head() =>
        MusicHeads.Liked(
            MusicTrackList.Favorites(UserId),
            await Queries.LikedTracks(UserId, Aborted)
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Tv)]
    [UpdateOn<MusicLike>]
    [Words(
        MusicHeads.TrackKind,
        MusicHeads.LikedTitle,
        MusicListActions.PlayTitle,
        MusicListActions.FavoriteTitle,
        MusicListActions.UnfavoriteTitle
    )]
    public async Task<NMTrackList> HeadedTracks()
    {
        MusicTrackList list = MusicTrackList.Favorites(UserId);
        List<MusicTrackLine> lines = await Queries.LikedTracks(UserId, Aborted);

        return MusicTrackRows.Headed(
            list,
            row: null,
            lines,
            MusicHeads.Liked(list, lines),
            ClientInfo.Device.Screen
        );
    }

    [Slot]
    [ShowFor(Screen.Desktop, Screen.Cast)]
    [UpdateOn<MusicLike>]
    [Words(
        MusicListActions.PlayTitle,
        MusicListActions.FavoriteTitle,
        MusicListActions.UnfavoriteTitle
    )]
    public async Task<NMTrackList?> Tracks() =>
        MusicTrackRows.List(
            MusicTrackList.Favorites(UserId),
            head: null,
            await Queries.LikedTracks(UserId, Aborted)
        );

    [Slot]
    [UpdateOn<MusicLike>]
    [Words(OffsetGridPage.NothingTitle, OffsetGridPage.NothingMessage)]
    public Task<NMEmptyState?> NothingToShow() => NothingOf(Queries.LikedTracks(UserId, Aborted));
}

/// <summary>One genre as a Rune page, beside today's GET /music/genres/{id}: its head, then its tracks.</summary>
[Tags("Music")]
[Page("pages/music/genres/{id}")]
public class GenrePageController(MusicDetailQueries queries) : MusicTracksPage(queries)
{
    protected override Task<MusicHeadRow?> HeadRow(Guid id) =>
        Queries.GenreHead(UserId, id, Aborted);

    protected override MusicTrackList ListOf(Guid id) => MusicTrackList.Genre(id);

    protected override Task<List<MusicTrackLine>> Lines(Guid id) =>
        Queries.GenreTracks(UserId, id, Aborted);
}

/// <summary>Every genre with tracks the user may play, beside today's GET /music/genres.</summary>
[Tags("Music")]
[Page("pages/music/genres")]
public class GenresPageController(MusicDetailQueries queries, MusicCardCovers covers)
    : MusicGenresPage(queries, covers)
{
    [Slot(Order = AbovePageSlots), UpdateOn<Library>]
    [ShowFor(Screen.Phone, Screen.Tablet)]
    public async Task<NMLetterIndex> Index() =>
        LetterIndexes.Of(
            "/music/genres",
            await Queries.GenreLetters(ClientInfo.Account.UserId(), Aborted)
        );
}

/// <summary>The genres under one letter, beside today's GET /music/genres/letter/{letter}.</summary>
[Tags("Music")]
[Page("pages/music/genres/letter/{letter}")]
public class GenresLetterPageController(MusicDetailQueries queries, MusicCardCovers covers)
    : MusicGenresPage(queries, covers)
{
    [Slot(Order = AbovePageSlots), UpdateOn<Library>]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    public async Task<NMLetterIndex> Index(string letter)
    {
        List<string> held = await Queries.GenreLetters(ClientInfo.Account.UserId(), Aborted);

        return LetterIndexes.Of("/music/genres", held, letter);
    }
}

/// <summary>The genre cards as one grid; a letter narrows it, and a genre name shows once.</summary>
[Authorize(Policy = MediaPermissionKeys.MusicRead)]
public abstract class MusicGenresPage(MusicDetailQueries queries, MusicCardCovers covers)
    : OffsetGridPage
{
    private const string Kind = "genres";

    protected MusicDetailQueries Queries { get; } = queries;

    protected override bool HasTvRows => true;

    protected override bool IsBlankWhenEmpty => !IsRowScreen;

    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHero?> Hero(string? letter = null) =>
        MusicTvRows.HeroOf(letter, await Whole(Rows(letter)));

    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn<Library>]
    [Words("music.genres_under")]
    public async Task<IEnumerable<NMCarousel>> LetterRows(string? letter = null) =>
        MusicTvRows.Of(
            Kind,
            of => new("music.genres_under", new { letter = of }),
            letter,
            await Whole(Rows(letter))
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn<Library>]
    [Words(KitCards.OneItem, KitCards.GroupItems)]
    public Task<NMGrid?> Grid(string? letter = null, string? after = null) =>
        GridOf(
            Kind,
            after,
            Rows(letter),
            MusicGroupCards.Card,
            letter switch
            {
                null => null,
                _ => Words.Verbatim(letter),
            }
        );

    [Slot]
    [UpdateOn<Library>]
    [Words(NoContentTitle)]
    public Task<NMEmptyState?> NothingToShow(string? letter = null) => NothingOf(Rows(letter));

    private RowPart<MusicCardRow> Rows(string? letter) =>
        InMemory(async () =>
        {
            Guid userId = ClientInfo.Account.UserId();

            return await covers.FillAsync(
                userId,
                Distinct(await Queries.Genres(userId, letter, Aborted)),
                Aborted
            );
        });

    // Two genres whose names differ only in case are one genre to the user.
    private static List<MusicCardRow> Distinct(List<MusicCardRow> genres) =>
        [.. genres.DistinctBy(genre => genre.Name.ToLowerInvariant())];
}
