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
using Microsoft.Extensions.Hosting;
using NoMercy.Service.Hosting;

namespace NoMercy.Tests.Service.Hosting;

/// <summary>
/// The HTTP to HTTPS swap builds a second host in the same process. Under a Windows
/// service the first host's stop told the service manager the service had stopped
/// and threw, killing the process (SCM 7034) when setup finished.
/// </summary>
[Trait("Category", "Unit")]
public class ServiceLifetimeOwnerTests
{
    private sealed class FakeConnection : IServiceConnection
    {
        public int Connects { get; private set; }
        public int Stopped { get; private set; }
        public Action? StopRequested { get; private set; }

        public Task ConnectAsync(Action onStopRequested, CancellationToken cancellationToken)
        {
            Connects++;
            StopRequested = onStopRequested;
            return Task.CompletedTask;
        }

        public void ReportStopped() => Stopped++;
    }

    private static async Task<(ServiceLifetimeOwner Owner, FakeConnection Connection)> NewOwner()
    {
        FakeConnection connection = new();
        ServiceLifetimeOwner owner = new(connection);
        await owner.ConnectAsync();
        return (owner, connection);
    }

    [Fact]
    public async Task Connects_Once_Before_Any_Host_Exists()
    {
        (ServiceLifetimeOwner owner, FakeConnection connection) = await NewOwner();
        await owner.ConnectAsync();

        connection.Connects.Should().Be(1);
        owner.IsConnected.Should().BeTrue();
    }

    [Fact]
    public async Task A_Stop_Requested_Before_The_First_Host_Starts_Stops_It_On_Attach()
    {
        (ServiceLifetimeOwner owner, FakeConnection connection) = await NewOwner();
        connection.StopRequested!();

        IHost host = BuildHost(owner);
        Func<Task> start = () => host.StartAsync();

        await start
            .Should()
            .ThrowAsync<OperationCanceledException>("the host refuses to start once stopped");
        host.Services.GetRequiredService<IHostApplicationLifetime>()
            .ApplicationStopping.IsCancellationRequested.Should()
            .BeTrue();

        host.Dispose();
    }

    private static IHost BuildHost(ServiceLifetimeOwner owner) =>
        Host.CreateDefaultBuilder()
            .ConfigureServices(services => services.AddProcessServiceLifetime(owner))
            .Build();

    [Fact]
    public async Task Stopping_The_First_Host_During_A_Swap_Does_Not_Report_The_Service_Stopped()
    {
        (ServiceLifetimeOwner owner, FakeConnection connection) = await NewOwner();

        IHost first = BuildHost(owner);
        await first.StartAsync();

        owner.BeginSwap();
        await first.StopAsync(TimeSpan.FromSeconds(5));
        first.Dispose();

        IHost second = BuildHost(owner);
        await second.StartAsync();

        connection.Connects.Should().Be(1, "the process registers with the service manager once");
        connection.Stopped.Should().Be(0);

        second.Dispose();
    }

    [Fact]
    public async Task Stopping_The_Last_Host_Reports_The_Service_Stopped()
    {
        (ServiceLifetimeOwner owner, FakeConnection connection) = await NewOwner();

        IHost first = BuildHost(owner);
        await first.StartAsync();
        owner.BeginSwap();
        await first.StopAsync(TimeSpan.FromSeconds(5));
        first.Dispose();

        IHost second = BuildHost(owner);
        await second.StartAsync();

        await second.StopAsync(TimeSpan.FromSeconds(5));
        connection.Stopped.Should().Be(1);

        second.Dispose();
    }

    [Fact]
    public async Task A_Service_Stop_Reaches_The_Current_Host_Not_The_First()
    {
        (ServiceLifetimeOwner owner, FakeConnection connection) = await NewOwner();

        IHost first = BuildHost(owner);
        await first.StartAsync();
        owner.BeginSwap();
        await first.StopAsync(TimeSpan.FromSeconds(5));
        first.Dispose();

        IHost second = BuildHost(owner);
        await second.StartAsync();

        connection.StopRequested!();

        second
            .Services.GetRequiredService<IHostApplicationLifetime>()
            .ApplicationStopping.IsCancellationRequested.Should()
            .BeTrue();

        second.Dispose();
    }
}
