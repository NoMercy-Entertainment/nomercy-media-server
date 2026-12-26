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

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Newtonsoft.Json;
using NoMercy.Database;
using NoMercy.Networking.Certificate;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Status;
using NoMercy.Setup.Auth;
using NoMercy.Setup.Dto;
using NoMercy.Setup.Server;
using NoMercy.Tests.Setup.Infrastructure;
using NoMercyQueue.Workers;

namespace NoMercy.Tests.Setup.Auth;

/// <summary>
/// Requirement: after sign-in the setup host is swapped for the HTTPS host. Exactly one
/// registration runs, and nothing from the stopped first host keeps registering after
/// the swap (its disposed service provider made assignment fail).
/// </summary>
[Collection(ProcessWideSetupStateCollection.Name)]
[Trait("Category", "Unit")]
public sealed class ServerRegistrationHostSwapTests : IDisposable
{
    private static readonly Guid OwnerId = new("00000000-0000-4000-8000-000000000001");
    private readonly List<SqliteConnection> _connections = [];

    public void Dispose()
    {
        foreach (SqliteConnection connection in _connections)
            connection.Dispose();
    }

    [Fact]
    public async Task SignInEndpoint_WhenBootOwnsPostAuth_DoesNotStartASecondRegistration()
    {
        CronWorker.SignalDatabaseReady();
        SetupState state = new();
        state.TransitionTo(SetupPhase.Authenticating);
        state.TransitionTo(SetupPhase.Authenticated);
        state.PostAuthOwnedByBoot = true;

        Mock<IServerRegistrationService> registration = new();
        registration.Setup(r => r.Init(It.IsAny<int>())).Returns(Task.CompletedTask);
        SetupEndpoints endpoints = new(
            state,
            null!,
            registration.Object,
            Mock.Of<IHttpClientFactory>(),
            new FakeLifetime()
        );

        await Record.ExceptionAsync(() => endpoints.RunPostAuthRegistration());

        registration.Verify(r => r.Init(It.IsAny<int>()), Times.Never);
        Assert.Equal(SetupPhase.Authenticated, state.CurrentPhase);
    }

    [Fact]
    public async Task Init_OnAStoppedAndDisposedHost_IsCanceled_AndTheNewHostAssigns()
    {
        int assignRequests = 0;
        using LoopbackHttpServer server = new();
        server.Handler = req =>
        {
            if (req.Path.EndsWith("/assign"))
                Interlocked.Increment(ref assignRequests);
            return new(200, RegisterResponseJson("ok"));
        };
        using ExternalServicesConfigScope scope = new(apiServerBaseUrl: server.BaseUrl);

        FakeLifetime firstLifetime = new();
        ServiceProvider firstHost = BuildHost(firstLifetime, out _);
        ServerRegistrationService first = firstHost.GetRequiredService<ServerRegistrationService>();
        firstLifetime.StopApplication();
        await firstHost.DisposeAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.Init(maxRetries: 1));
        Assert.Equal(0, assignRequests);

        await using ServiceProvider secondHost = BuildHost(
            new FakeLifetime(),
            out DbContextOptions<MediaContext> media
        );
        await secondHost.GetRequiredService<ServerRegistrationService>().Init(maxRetries: 1);

        Assert.Equal(1, assignRequests);
        await using MediaContext context = new(media);
        Assert.True(await context.Users.AnyAsync(user => user.Id == OwnerId && user.Owner));
    }

    [Fact]
    public async Task Init_RetryingAssignment_EndsSoonAfterItsHostStops()
    {
        using LoopbackHttpServer server = new();
        server.Handler = req =>
            new(
                200,
                RegisterResponseJson(
                    req.Path.EndsWith("/assign") switch
                    {
                        true => "error",
                        false => "ok",
                    }
                )
            );
        using ExternalServicesConfigScope scope = new(apiServerBaseUrl: server.BaseUrl);

        FakeLifetime lifetime = new();
        await using ServiceProvider host = BuildHost(lifetime, out _);
        Task init = host.GetRequiredService<ServerRegistrationService>().Init(maxRetries: 5);

        await Task.Delay(TimeSpan.FromMilliseconds(500));
        lifetime.StopApplication();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            init.WaitAsync(TestDeadlines.SafetyNet)
        );
    }

    private ServiceProvider BuildHost(
        FakeLifetime lifetime,
        out DbContextOptions<MediaContext> mediaOptions
    )
    {
        SqliteConnection mediaConnection = OpenConnection();
        mediaOptions = new DbContextOptionsBuilder<MediaContext>()
            .UseSqlite(mediaConnection)
            .Options;
        using (MediaContext init = new(mediaOptions))
            init.Database.EnsureCreated();

        SqliteConnection appConnection = OpenConnection();
        DbContextOptions<AppDbContext> appOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(appConnection)
            .Options;
        using (AppDbContext init = new(appOptions))
            init.Database.EnsureCreated();
        Mock<IDbContextFactory<AppDbContext>> appFactory = new();
        appFactory
            .Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new(appOptions));

        Mock<ICertificateService> certificate = new();
        certificate
            .Setup(c => c.RenewSslCertificate(It.IsAny<string?>(), It.IsAny<int>()))
            .Returns(Task.CompletedTask);

        ServiceCollection services = new();
        services.AddDbContextFactory<MediaContext>(options => options.UseSqlite(mediaConnection));
        services.AddSingleton(appFactory.Object);
        services.AddSingleton<IUserProvisioningService, UserProvisioningService>();
        services.AddSingleton<IAuthTokenStore, AuthTokenStore>();
        services.AddSingleton<IConnectivityStatus, ConnectivityStatus>();
        services.AddSingleton(certificate.Object);
        services.AddSingleton<IHostApplicationLifetime>(lifetime);
        services.AddSingleton<ServerRegistrationService>();
        return services.BuildServiceProvider();
    }

    private SqliteConnection OpenConnection()
    {
        SqliteConnection connection = new("DataSource=:memory:;Foreign Keys=False");
        connection.Open();
        _connections.Add(connection);
        return connection;
    }

    private static string RegisterResponseJson(string status) =>
        JsonConvert.SerializeObject(
            new ServerRegisterResponse
            {
                Data = new()
                {
                    Status = status,
                    User = new()
                    {
                        Id = OwnerId,
                        Name = "Owner",
                        Email = "owner@example.test",
                    },
                },
            }
        );

    private sealed class FakeLifetime : IHostApplicationLifetime
    {
        private readonly CancellationTokenSource _stopping = new();

        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => _stopping.Token;
        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication() => _stopping.Cancel();
    }
}
