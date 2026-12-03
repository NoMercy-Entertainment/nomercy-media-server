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

namespace NoMercy.Events.Library;

public static class LibraryRefreshKeys
{
    /// <summary>
    /// Tells every client that the library list and Home changed. Clients key the
    /// list as ["libraries"] and Home as ["home"]; an import adds or changes titles.
    /// </summary>
    public static async Task PublishListsAsync(IEventBus eventBus, CancellationToken ct = default)
    {
        await eventBus.PublishAsync(new LibraryRefreshedEvent { QueryKey = ["libraries"] }, ct);
        await eventBus.PublishAsync(new LibraryRefreshedEvent { QueryKey = ["home"] }, ct);
    }
}
