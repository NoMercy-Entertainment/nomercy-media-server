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

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using NoMercy.Networking.Discovery;

namespace NoMercy.Tests.Api.Infrastructure;

/// <summary>
/// Test seam: the in-process host has no listeners, so a request without a peer
/// address stands in for one from the management pipe.
/// </summary>
internal sealed class InProcessManagementTransport : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
        app =>
        {
            app.Use(
                (context, following) =>
                {
                    if (context.Connection.RemoteIpAddress is null)
                        context.Features.Set(LocalManagementTransportFeature.Instance);

                    return following(context);
                }
            );
            next(app);
        };
}
