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

using NoMercy.Events;
using NoMercy.Events.Music;
using NoMercy.Rune;
using Playlist = NoMercy.Database.Models.Music.Playlist;

namespace NoMercy.Api.EventHandlers;

/// <summary>
/// A playlist change tells every device of its owner that their playlists changed,
/// so the playlist rows load again without a page reload.
/// </summary>
public sealed class MusicPlaylistChange : EventSubscriber
{
    private readonly IChangePublisher _publisher;

    public MusicPlaylistChange(IEventBus eventBus, IChangePublisher publisher)
    {
        _publisher = publisher;
        Track(eventBus.Subscribe<MusicPlaylistChangedEvent>(OnPlaylistChanged));
    }

    private Task OnPlaylistChanged(MusicPlaylistChangedEvent changed, CancellationToken ct) =>
        _publisher.ToUser(changed.UserId.ToString(), Change.Of<Playlist>());
}
