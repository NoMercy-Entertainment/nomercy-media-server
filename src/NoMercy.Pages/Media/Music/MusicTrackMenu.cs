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

using NoMercy.Database.Queries.Music;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Music;

/// <summary>The menu of one track row, as today's right click and its three dots show it.</summary>
public static class MusicTrackMenu
{
    /// <summary>The kind of the action that opens the client's own playlist picker for a track.</summary>
    public const string PickPlaylist = "music.track.playlist";

    public const string RemoveTitle = "components.context_menu.remove_from_playlist";
    public const string PlaylistTitle = "components.context_menu.add_to_playlist";
    public const string LikeTitle = "components.context_menu.save_to_liked_songs";
    public const string QueueTitle = "components.context_menu.add_to_queue";
    public const string AlbumTitle = "components.context_menu.go_to_album";
    public const string ArtistTitle = "components.context_menu.go_to_artist";

    private const string RemoveId = "remove-from-playlist";
    private const string AlbumId = "album";
    private const string ArtistId = "artist";
    private const string RemoveIcon = "remove";
    private const string PlaylistIcon = "playlist-add";
    private const string QueueIcon = "currentPlaylist";
    private const string AlbumIcon = "disk";
    private const string ArtistIcon = "user";

    /// <summary>What a user can do with the track; a page offers no link to itself.</summary>
    public static UiAction[] Of(MusicTrackLine line, MusicTrackList source, UiAction like)
    {
        UiAction?[] items =
        [
            Remove(line, source),
            AddToPlaylist(line, source),
            like.WithTitle(LikeTitle),
            MusicListActions.QueueTrack(source, line.Id).WithTitle(QueueTitle).WithIcon(QueueIcon),
            ToAlbum(line, source),
            ToArtist(line, source),
            TitleActions.Share(source.Link),
        ];

        return [.. items.OfType<UiAction>()];
    }

    private static UiAction? Remove(MusicTrackLine line, MusicTrackList source) =>
        source.Type switch
        {
            MusicTrackList.PlaylistType => UiActions
                .Request(
                    RemoveId,
                    HttpMethod.Delete,
                    new($"{source.Link.OriginalString}/tracks/{line.Id}", UriKind.Relative)
                )
                .WithTitle(RemoveTitle)
                .WithIcon(RemoveIcon)
                .Destructive(),
            _ => null,
        };

    // The body names the list the track sits in, so the picker leaves that playlist out.
    private static UiAction AddToPlaylist(MusicTrackLine line, MusicTrackList source) =>
        new UiAction
        {
            Id = PickPlaylist,
            Action = new()
            {
                Kind = PickPlaylist,
                Target = line.Id.ToString(),
                Body = MusicListActions.PlaceIn(source, line.Id),
            },
        }
            .WithTitle(PlaylistTitle)
            .WithIcon(PlaylistIcon);

    private static UiAction? ToAlbum(MusicTrackLine line, MusicTrackList source) =>
        (source.Type, line.Album) switch
        {
            (MusicTrackList.AlbumType, _) or (_, null) => null,
            (_, { } album) => UiActions
                .Navigate(AlbumId, MusicTrackList.AlbumPage(album.Id))
                .WithTitle(AlbumTitle)
                .WithIcon(AlbumIcon),
        };

    private static UiAction? ToArtist(MusicTrackLine line, MusicTrackList source)
    {
        UiAction? action = (source.Type, line.Artists) switch
        {
            (MusicTrackList.ArtistType, _) or (_, []) => null,
            (_, [MusicRef only]) => PageOf(only) with { Id = ArtistId },
            (_, { } artists) => UiActions.Menu(ArtistId, [.. artists.Select(PageOf)]),
        };

        return action?.WithTitle(ArtistTitle).WithIcon(ArtistIcon);
    }

    private static UiAction PageOf(MusicRef artist) =>
        UiActions.Navigate(artist.Id, MusicTrackList.ArtistPage(artist.Id)) with
        {
            Title = Words.Verbatim(artist.Name),
        };
}
