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

using NoMercy.Realtime.Callers;
using NoMercy.Rune.Realtime;

namespace NoMercy.Realtime.Features;

/// <summary>One feature's commands from clients, for the rooms of its kind ("music-session"). The hub routes by kind.</summary>
public interface IRealtimeFeature
{
    string Kind { get; }

    Task<RealtimeReply> Handle(RealtimeCaller caller, Envelope envelope);
}
