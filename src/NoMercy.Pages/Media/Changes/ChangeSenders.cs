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

using Microsoft.Extensions.Hosting;
using NoMercy.Pages.Dashboard.Changes;

namespace NoMercy.Pages.Media.Changes;

/// <summary>Builds the change senders at start: a sender listens from the moment it exists.</summary>
internal sealed class ChangeSenders(
    LibraryChange libraries,
    UserDataChange userData,
    DashboardChanges dashboard,
    LogChange logs
) : IHostedService
{
    public IReadOnlyList<IDisposable> Listening { get; } = [libraries, userData, dashboard, logs];

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
