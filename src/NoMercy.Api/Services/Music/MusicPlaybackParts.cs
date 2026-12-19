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

using NoMercy.Api.Services.Video;
using NoMercy.Api.WebSockets;
using NoMercy.Data.Repositories;
using NoMercy.Database.Activity;
using NoMercy.Database.Queries.Devices;
using NoMercy.Networking.Cast;
using NoMercy.Networking.Discovery;
using NoMercy.Networking.Messaging;
using NoMercy.Setup.Cast;

namespace NoMercy.Api.Services.Music;

/// <summary>The services the music playback commands use; one set serves the music hub and /realtime.</summary>
public sealed record MusicPlaybackParts(
    ConnectedClients ConnectedClients,
    IActivityLogger ActivityLogger,
    IClientMessenger ClientMessenger,
    MusicPlaybackService PlaybackService,
    MusicPlayerStateManager StateManager,
    MusicPlaylistManager PlaylistManager,
    MusicPlaybackCommandHandler CommandHandler,
    DeviceEdits DeviceEdits,
    DeviceBusRegistry BusRegistry,
    CastSessionTokenService CastTokens,
    MusicActiveDeviceRegistry ActiveDevices,
    IChromeCastService ChromeCast,
    CastPanelWakeLauncher WakeLauncher,
    INetworkDiscovery? NetworkDiscovery = null,
    VideoPlayerStateManager? VideoStateManager = null
);
