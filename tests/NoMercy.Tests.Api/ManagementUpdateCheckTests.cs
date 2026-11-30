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

using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NoMercy.NmSystem.Status;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Service;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api;

/// <summary>
/// POST /manage/update/check asks for a throttled refresh (the checker holds the
/// ten-minute floor) and answers the status it left behind, so the launcher's Refresh
/// button shows a new release at once.
/// </summary>
[Trait("Category", "Characterization")]
public sealed class ManagementUpdateCheckTests : IClassFixture<NoMercyApiFactory>, IDisposable
{
    private sealed class FakeUpdateChecker(bool fail) : IUpdateChecker
    {
        public int Refreshes;

        public IUpdateStatus? Status;

        public Task<bool> IsUpdateAvailableAsync() => Task.FromResult(false);

        public Task<bool> RefreshAsync()
        {
            Interlocked.Increment(ref Refreshes);
            if (fail)
                throw new HttpRequestException("GitHub is down");

            Status!.UpdateAvailable = true;
            Status.LatestVersion = "9.9.9";
            return Task.FromResult(true);
        }
    }

    private readonly NoMercyApiFactory _factory;
    private WebApplicationFactory<Startup>? _host;

    public ManagementUpdateCheckTests(NoMercyApiFactory factory) => _factory = factory;

    public void Dispose() => _host?.Dispose();

    private HttpClient ClientWith(FakeUpdateChecker checker)
    {
        _host = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IUpdateChecker>();
                services.AddSingleton<IUpdateChecker>(checker);
            })
        );
        checker.Status = _host.Services.GetRequiredService<IUpdateStatus>();
        return _host.CreateClient();
    }

    [Fact]
    public async Task UpdateCheck_AsksForOneRefreshAndAnswersTheStatusFields()
    {
        FakeUpdateChecker bound = new(fail: false);
        HttpClient client = ClientWith(bound);

        HttpResponseMessage response = await client.PostAsync("/manage/update/check", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("update_available").GetBoolean().Should().BeTrue();
        body.RootElement.GetProperty("latest_version").GetString().Should().Be("9.9.9");
        body.RootElement.GetProperty("restart_needed").GetBoolean().Should().BeFalse();
        bound.Refreshes.Should().Be(1);
    }

    [Fact]
    public async Task UpdateCheck_GitHubFails_AnswersTheLastKnownStatusNotAnError()
    {
        FakeUpdateChecker checker = new(fail: true);
        HttpClient client = ClientWith(checker);
        checker.Status!.LatestVersion = "1.2.3";
        checker.Status.UpdateAvailable = false;

        HttpResponseMessage response = await client.PostAsync("/manage/update/check", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("latest_version").GetString().Should().Be("1.2.3");
        body.RootElement.GetProperty("update_available").GetBoolean().Should().BeFalse();
        checker.Refreshes.Should().Be(1);
    }
}
