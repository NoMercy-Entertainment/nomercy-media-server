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

using NoMercy.Api.WebSockets;
using NoMercy.Data.Repositories;
using NoMercy.Database.Activity;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Database.Queries.Progress;
using NoMercy.Networking.Discovery;
using NoMercy.Networking.Messaging;
using NoMercy.Setup.Cast;

namespace NoMercy.Api.Services.Video;

/// <summary>The services the video playback commands use; one set serves the video hub and /realtime.</summary>
public sealed record VideoPlaybackParts(
    ConnectedClients ConnectedClients,
    IActivityLogger ActivityLogger,
    IClientMessenger ClientMessenger,
    VideoPlaybackService PlaybackService,
    VideoPlayerStateManager StateManager,
    VideoPlaylistManager PlaylistManager,
    VideoPlaybackCommandHandler CommandHandler,
    CastSessionTokenService CastTokens,
    DeviceBusRegistry BusRegistry,
    CastPanelWakeLauncher WakeLauncher,
    UserDataQueries UserData,
    UserDataEdits UserDataEdits,
    VideoFileQueries VideoFiles,
    INetworkDiscovery? NetworkDiscovery = null
);
