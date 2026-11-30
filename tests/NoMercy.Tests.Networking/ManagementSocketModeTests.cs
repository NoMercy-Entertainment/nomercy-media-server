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

using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using NoMercy.Networking.Discovery;
using Xunit;

namespace NoMercy.Tests.Networking;

[Trait("Category", "Unit")]
public sealed class ManagementSocketModeTests
{
    [SkippableFact]
    public async Task ManagementSocket_AfterStart_IsReadableAndWritableByItsOwnerOnly()
    {
        Skip.If(OperatingSystem.IsWindows(), "Unix sockets carry no file mode on Windows.");

        string folder = Directory.CreateTempSubdirectory("nm-sock-").FullName;
        string socketPath = Path.Combine(folder, "management.sock");
        try
        {
            WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.ConfigureKestrel(kestrel => kestrel.ListenManagementSocket(socketPath));
            builder.WebHost.UseOwnerOnlyManagementSocket(socketPath);
            await using WebApplication app = builder.Build();

            await app.StartAsync();

            if (!OperatingSystem.IsWindows())
                File.GetUnixFileMode(socketPath)
                    .Should()
                    .Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);

            await app.StopAsync();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
