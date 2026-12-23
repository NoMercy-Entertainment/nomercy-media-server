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

using System.Diagnostics;
using Moq;
using NoMercy.Launcher.Services;
using NoMercy.Networking.Discovery;
using Xunit;

namespace NoMercy.Tests.Launcher.Services;

public sealed class ServerProcessLauncherInstalledServiceTests
{
    private readonly List<ProcessStartInfo> _spawned = [];
    private readonly Mock<IInstalledServerService> _service = new();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StartServerAsync_TheServiceOwnsTheServer_StartsTheServiceAndNoSecondServer(
        bool serviceStarts
    )
    {
        // A second server in the user's name crashes on the key folder only the service may read.
        _service.Setup(service => service.Owns(It.IsAny<ProcessStartInfo>())).Returns(true);
        _service
            .Setup(service => service.StartAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(serviceStarts);

        bool started = await CreateLauncher().StartServerAsync();

        started.Should().Be(serviceStarts);
        _spawned.Should().BeEmpty();
    }

    [Fact]
    public async Task StartServerAsync_NoServiceOwnsTheServer_StartsTheProcess()
    {
        bool started = await CreateLauncher().StartServerAsync();

        started.Should().BeTrue();
        _spawned.Should().HaveCount(1);
        _service.Verify(service => service.StartAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private ServerProcessLauncher CreateLauncher() =>
        new(
            () => Task.FromResult(false),
            startInfo =>
            {
                _spawned.Add(startInfo);
                return Task.FromResult(true);
            }
        )
        {
            InstalledService = _service.Object,
        };
}
