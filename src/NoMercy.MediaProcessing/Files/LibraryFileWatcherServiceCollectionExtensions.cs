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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NoMercy.MediaProcessing.Libraries;

namespace NoMercy.MediaProcessing.Files;

public static class LibraryFileWatcherServiceCollectionExtensions
{
    public static IServiceCollection AddLibraryFileWatcher(this IServiceCollection services)
    {
        services.TryAddSingleton<LibraryWatchProgress>();
        services.AddSingleton<ILibraryFileWatcherStarter, LibraryFileWatcherStarter>();
        services.AddHostedService<LibraryFileWatcherStartupService>();
        return services;
    }
}
