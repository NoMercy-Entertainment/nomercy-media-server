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

namespace NoMercy.Realtime.Transfer.Video;

/// <summary>The video sessions the server keeps, one per account. The server host implements it over its player state.</summary>
public interface IVideoSessions
{
    VideoSession? ActiveOn(Guid ownerId, string deviceId);

    void MoveTo(Guid ownerId, string deviceId);

    void StopOn(Guid ownerId, string deviceId);
}

public sealed record VideoSession(VideoItem Item, double PositionSeconds);

/// <summary>What plays: "movie" or "tv" with its id, and the season and episode of a show.</summary>
public sealed record VideoItem(string Type, string Id, int? Season, int? Episode);

/// <summary>The video state a target receives, as the kmp app reads it: item and position in seconds.</summary>
public sealed record VideoTransferState(VideoItem Item, double Position);

public sealed class VideoTransferHandler(IVideoSessions sessions) : ITransferHandler
{
    public const string SessionKind = "video";

    public string Kind => SessionKind;

    public Task<TransferSnapshot?> Read(Guid ownerId, string deviceId) =>
        Task.FromResult(
            sessions.ActiveOn(ownerId, deviceId) switch
            {
                null => null,
                { } session => new TransferSnapshot(
                    $"{SessionKind}:{ownerId}",
                    new VideoTransferState(session.Item, session.PositionSeconds)
                ),
            }
        );

    public Task Start(Guid ownerId, string deviceId, TransferSnapshot snapshot)
    {
        sessions.MoveTo(ownerId, deviceId);
        return Task.CompletedTask;
    }

    public Task Stop(Guid ownerId, string deviceId)
    {
        sessions.StopOn(ownerId, deviceId);
        return Task.CompletedTask;
    }
}
