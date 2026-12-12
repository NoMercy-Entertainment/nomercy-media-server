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

using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Information;
using NoMercy.NmSystem.Status;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Service;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

/// <summary>
/// GET dashboard/server/update/check tells the web which version is ready, on which
/// channel, and whether the signed-in user may install it, besides the old updateAvailable.
/// </summary>
[Trait("Category", "Authorization")]
public sealed class UpdateCheckAnswerTests : IClassFixture<NoMercyApiFactory>, IDisposable
{
    private const string Url = "/api/v1/dashboard/server/update/check";

    private static readonly string[] Deployments =
    [
        "container",
        "package",
        "installer",
        "launcher",
        "cli",
        "unknown",
    ];

    private sealed class FixedUpdateChecker : IUpdateChecker
    {
        public Task<bool> IsUpdateAvailableAsync() => Task.FromResult(true);

        public Task<bool> RefreshAsync() => Task.FromResult(true);
    }

    private readonly NoMercyApiFactory _factory;
    private readonly WebApplicationFactory<Startup> _nightlyHost;

    public UpdateCheckAnswerTests(NoMercyApiFactory factory)
    {
        _factory = factory;
        _nightlyHost = Host(factory, ReleaseChannel.Nightly);
    }

    public void Dispose() => _nightlyHost.Dispose();

    private static WebApplicationFactory<Startup> Host(
        NoMercyApiFactory factory,
        ReleaseChannel channel
    )
    {
        return factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IUpdateChecker>();
                services.AddSingleton<IUpdateChecker>(new FixedUpdateChecker());
                services.RemoveAll<IUpdateStatus>();
                services.AddSingleton<IUpdateStatus>(
                    new UpdateStatus
                    {
                        UpdateAvailable = true,
                        RestartNeeded = true,
                        LatestVersion = "0.1.756",
                    }
                );
                services.RemoveAll<RuntimeServerSettings>();
                services.AddSingleton(new RuntimeServerSettings { UpdateChannel = channel });
            })
        );
    }

    private static async Task<JsonElement> AnswerAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.Clone();
    }

    [Fact]
    public async Task Owner_OnNightly_GetsVersionChannelAndInstallRight()
    {
        JsonElement answer = await AnswerAsync(
            await _nightlyHost.CreateClient().AsAuthenticated().GetAsync(Url)
        );

        answer.GetProperty("updateAvailable").GetBoolean().Should().BeTrue();
        answer.GetProperty("latestVersion").GetString().Should().Be("0.1.756");
        answer.GetProperty("currentVersion").GetString().Should().Be(Software.GetReleaseVersion());
        answer.GetProperty("channel").GetString().Should().Be("nightly");
        answer.GetProperty("restartNeeded").GetBoolean().Should().BeTrue();
        answer.GetProperty("canInstall").GetBoolean().Should().BeTrue();
        answer.GetProperty("deployment").GetString().Should().BeOneOf(Deployments);
    }

    [Fact]
    public async Task NonOwner_CannotInstall()
    {
        JsonElement answer = await AnswerAsync(
            await _nightlyHost.CreateClient().AsSecondaryUser().GetAsync(Url)
        );

        answer.GetProperty("canInstall").GetBoolean().Should().BeFalse();
        answer.GetProperty("latestVersion").GetString().Should().Be("0.1.756");
    }

    [Fact]
    public async Task StableServer_ReportsTheStableChannel()
    {
        using WebApplicationFactory<Startup> stableHost = Host(_factory, ReleaseChannel.Stable);

        JsonElement answer = await AnswerAsync(
            await stableHost.CreateClient().AsAuthenticated().GetAsync(Url)
        );

        answer.GetProperty("channel").GetString().Should().Be("stable");
    }
}
