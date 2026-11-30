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
    private sealed class FakeServiceLifetime(IHostApplicationLifetime app) : IHostLifetime
    {
        public int Starts { get; private set; }
        public int Stops { get; private set; }
        public IHostApplicationLifetime App { get; } = app;

        public Task WaitForStartAsync(CancellationToken cancellationToken)
        {
            Starts++;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            Stops++;
            throw new OperationCanceledException("service already stopped");
        }
    }

    private static (ServiceLifetimeOwner Owner, List<FakeServiceLifetime> Inners) NewOwner()
    {
        List<FakeServiceLifetime> inners = [];
        ServiceLifetimeOwner owner = new((_, app) =>
        {
            FakeServiceLifetime inner = new(app);
            inners.Add(inner);
            return inner;
        });
        return (owner, inners);
    }

    private static IHost BuildHost(ServiceLifetimeOwner owner) =>
        Host.CreateDefaultBuilder()
            .ConfigureServices(services => services.AddProcessServiceLifetime(owner))
            .Build();

    [Fact]
    public async Task Stopping_The_First_Host_During_A_Swap_Does_Not_Stop_The_Service()
    {
        (ServiceLifetimeOwner owner, List<FakeServiceLifetime> inners) = NewOwner();

        IHost first = BuildHost(owner);
        await first.StartAsync();

        owner.BeginSwap();
        Func<Task> stopFirst = () => first.StopAsync(TimeSpan.FromSeconds(5));
        await stopFirst.Should().NotThrowAsync();
        first.Dispose();

        IHost second = BuildHost(owner);
        await second.StartAsync();

        inners.Should().ContainSingle("the process registers with the service manager once");
        inners[0].Starts.Should().Be(1);
        inners[0].Stops.Should().Be(0);

        second.Dispose();
    }

    [Fact]
    public async Task Stopping_The_Last_Host_Stops_The_Service()
    {
        (ServiceLifetimeOwner owner, List<FakeServiceLifetime> inners) = NewOwner();

        IHost first = BuildHost(owner);
        await first.StartAsync();
        owner.BeginSwap();
        await first.StopAsync(TimeSpan.FromSeconds(5));
        first.Dispose();

        IHost second = BuildHost(owner);
        await second.StartAsync();

        Func<Task> stopSecond = () => second.StopAsync(TimeSpan.FromSeconds(5));
        await stopSecond.Should().ThrowAsync<OperationCanceledException>();
        inners[0].Stops.Should().Be(1);

        second.Dispose();
    }

    [Fact]
    public async Task A_Service_Stop_Reaches_The_Current_Host_Not_The_First()
    {
        (ServiceLifetimeOwner owner, List<FakeServiceLifetime> inners) = NewOwner();

        IHost first = BuildHost(owner);
        await first.StartAsync();
        owner.BeginSwap();
        await first.StopAsync(TimeSpan.FromSeconds(5));
        first.Dispose();

        IHost second = BuildHost(owner);
        await second.StartAsync();

        inners[0].App.StopApplication();

        second
            .Services.GetRequiredService<IHostApplicationLifetime>()
            .ApplicationStopping.IsCancellationRequested.Should()
            .BeTrue();

        second.Dispose();
    }
}
