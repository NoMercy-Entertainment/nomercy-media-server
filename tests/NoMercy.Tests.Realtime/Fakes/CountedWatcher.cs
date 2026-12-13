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

using NoMercy.Realtime.Rooms;

namespace NoMercy.Tests.Realtime.Fakes;

/// <summary>A watcher of the dashboard load room that counts the first joins and last leaves it hears.</summary>
internal sealed class CountedWatcher : IRoomWatcher
{
    public string Room => RoomNames.DashboardResources;
    public int Watches { get; private set; }
    public int Unwatches { get; private set; }

    public void Watched() => Watches += 1;

    public void Unwatched() => Unwatches += 1;
}
