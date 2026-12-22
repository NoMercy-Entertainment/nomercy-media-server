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

namespace NoMercy.Realtime.Transfer.Music;

/// <summary>The music sessions the server keeps, one per account. The server host implements it over its player state.</summary>
public interface IMusicSessions : ITransferSessions
{
    MusicSession? ActiveOn(Guid ownerId, string deviceId);
}

public sealed record MusicSession(
    IReadOnlyList<MusicTrack> Queue,
    int Index,
    double PositionSeconds
);

public sealed record MusicTrack(string Id, string Name, string Path, string? Cover);

/// <summary>The music state a target receives, as the kmp app reads it: queue, index, position in seconds.</summary>
public sealed record MusicTransferState(
    IReadOnlyList<MusicTrack> Queue,
    int Index,
    double Position
);

public sealed class MusicTransferHandler(IMusicSessions sessions)
    : SessionTransferHandler<MusicSession>(sessions)
{
    public const string SessionKind = "music";

    public override string Kind => SessionKind;

    protected override MusicSession? ActiveOn(Guid ownerId, string deviceId) =>
        sessions.ActiveOn(ownerId, deviceId);

    protected override object StateOf(MusicSession session) =>
        new MusicTransferState(session.Queue, session.Index, session.PositionSeconds);
}
