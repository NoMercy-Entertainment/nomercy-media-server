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
using Microsoft.Extensions.Hosting;
using Moq;
using NoMercy.Api.DashboardWrites;
using NoMercy.Api.Services;
using NoMercy.Pages.Dashboard.Actions;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "Unit")]
public sealed class ServerStatusSourceTests
{
    private readonly Mock<IHostApplicationLifetime> _lifetime = new();
    private readonly Mock<IServerRestarter> _restarter = new();

    private ServerStatusSource Source() =>
        new(null!, null!, null!, null!, null!, _lifetime.Object, _restarter.Object);

    [Fact]
    public void Shutdown_StopsTheApplication()
    {
        WriteResult<bool> result = Source().Shutdown();

        result.Status.Should().Be(WriteStatus.Done);
        _lifetime.Verify(value => value.StopApplication(), Times.Once);
    }

    [Fact]
    public void BeginRestart_WhenTheWayBackFails_IsRefusedAndNeverCompletes()
    {
        _restarter
            .Setup(value => value.Begin())
            .Returns(new ServerRestartOutcome("relaunch", "no supervisor"));

        WriteResult<Action> result = Source().BeginRestart();

        result.Status.Should().Be(WriteStatus.Failed);
        result.Message.Should().Be("The server could not restart and keeps running: no supervisor");
        _restarter.Verify(value => value.Complete(It.IsAny<ServerRestartOutcome>()), Times.Never);
    }

    [Fact]
    public void BeginRestart_WhenSecured_CompletesOnlyWhenTheReturnedActionRuns()
    {
        ServerRestartOutcome outcome = new(ServerRestartOutcome.Supervisor, null);
        _restarter.Setup(value => value.Begin()).Returns(outcome);

        WriteResult<Action> result = Source().BeginRestart();

        _restarter.Verify(value => value.Complete(It.IsAny<ServerRestartOutcome>()), Times.Never);
        result.OrThrow()();
        _restarter.Verify(value => value.Complete(outcome), Times.Once);
    }
}
