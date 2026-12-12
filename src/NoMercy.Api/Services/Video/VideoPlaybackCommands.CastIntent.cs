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

using NoMercy.Api.DTOs.Media;
using NoMercy.Database.Models.Media;
using NoMercy.Setup.Cast;

namespace NoMercy.Api.Services.Video;

public sealed partial class VideoPlaybackCommands
{
    private CastIntent ResolveVideoIntent(Guid userId) =>
        _videoPlayerStateManager.TryGetValue(userId, out VideoPlayerState? state) switch
        {
            true => IntentFor(state),
            false => CastIntent.Idle(),
        };

    internal static CastIntent IntentFor(VideoPlayerState state)
    {
        if (state.CurrentItem is null)
            return CastIntent.Idle();

        // CurrentList is "/{type}/{listId}/watch": the list id is the show or movie, never an episode.
        string[] parts = state.CurrentList.ToString().TrimStart('/').Split('/');
        if (parts.Length < 2)
            return CastIntent.Idle();

        return PlayIntent(state, state.CurrentItem, parts[0], parts[1]);
    }

    private static CastIntent PlayIntent(
        VideoPlayerState state,
        VideoPlaylistResponseDto item,
        string mediaType,
        string mediaId
    )
    {
        ISubtitle? caption = state.CurrentCaption;
        // Movies in a collection reuse Season/Episode as an index, so only a show carries them.
        bool isEpisode = mediaType == "tv";
        return CastIntent.PlayVideo(
            mediaType,
            mediaId,
            ResumeSeconds(state),
            state.CurrentAudio?.Language,
            caption?.Language,
            caption?.Type,
            caption?.Codec,
            SeasonOf(item, isEpisode),
            EpisodeOf(item, isEpisode)
        );
    }

    private static int? ResumeSeconds(VideoPlayerState state) =>
        (state.Time > 0) switch
        {
            true => state.Time / 1000,
            false => null,
        };

    private static int? SeasonOf(VideoPlaylistResponseDto item, bool isEpisode) =>
        isEpisode switch
        {
            true => item.Season,
            false => null,
        };

    private static int? EpisodeOf(VideoPlaylistResponseDto item, bool isEpisode) =>
        isEpisode switch
        {
            true => item.Episode,
            false => null,
        };
}
