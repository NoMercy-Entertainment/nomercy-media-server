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
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.NmSystem.Auth;
using NoMercy.PluginSdk.Telemetry;
using Xunit;

namespace NoMercy.Tests.Plugins;

/// <summary>
/// One slow SaaS call must never take the host down. An HttpClient timeout
/// surfaces as a <see cref="TaskCanceledException"/>, which IS an
/// <see cref="OperationCanceledException"/> — a catch that excludes every
/// <c>OperationCanceledException</c> lets a timeout escape uncaught into the
/// BackgroundService that owns this sink, which stops the host.
/// </summary>
public class PluginHttpTelemetrySinkTests
{
    private sealed class StubTokens : IAuthTokenStore
    {
        public string? AccessToken { get; private set; } = "token";

        public void SetAccessToken(string? token) => AccessToken = token;

#pragma warning disable CS0067
        public event EventHandler<string?>? AccessTokenChanged;
#pragma warning restore CS0067
    }

    private sealed class TimingOutHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            // What HttpClient.Timeout produces: the request's own linked token
            // fires, not the caller's — the caller's token is untouched.
            throw new TaskCanceledException("The request timed out.", new TimeoutException());
    }

    private sealed class RecordingHandler(HttpStatusCode answer) : HttpMessageHandler
    {
        public string? Path { get; private set; }
        public string? Body { get; private set; }
        public string? Accept { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Path = request.RequestUri?.AbsolutePath;
            Accept = request.Headers.Accept.ToString();
            Body = await (
                request.Content?.ReadAsStringAsync(cancellationToken) ?? Task.FromResult("")
            );

            return new(answer);
        }
    }

    private static readonly Guid Server = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly Ulid Listing = Ulid.Parse("01J9ZK5V8Y0000000000000009");
    private static readonly DateOnly Day = new(2026, 9, 20);

    private static PluginHttpTelemetrySink SinkFor(HttpMessageHandler handler) =>
        new(
            new(handler) { BaseAddress = new("https://api.example.test/v1/server/") },
            new StubTokens(),
            NullLogger<PluginHttpTelemetrySink>.Instance
        );

    [Fact]
    public async Task SendCountersAsync_WhenHttpClientTimesOut_AnswersNotDelivered()
    {
        PluginHttpTelemetrySink sink = SinkFor(new TimingOutHandler());

        // Only the HttpClient timeout fired, never the caller's own token.
        bool delivered = await sink.SendCountersAsync(new(Server, []), CancellationToken.None);

        delivered.Should().BeFalse();
    }

    [Fact]
    public async Task SendCountersAsync_SendsTheFieldsTheSiteReads()
    {
        RecordingHandler handler = new(HttpStatusCode.OK);

        bool delivered = await SinkFor(handler)
            .SendCountersAsync(new(Server, [new(Listing, Day, "1.0.0", 2, 3, 4)]));

        delivered.Should().BeTrue();
        handler.Path.Should().Be("/v1/server/plugins/telemetry");
        handler
            .Body.Should()
            .Be(
                """{"server_id":"00000000-0000-4000-8000-000000000001","entries":[{"listing_id":"01J9ZK5V8Y0000000000000009","day":"2026-09-20","version":"1.0.0","crash_count":2,"cpu_ceiling_hits":3,"memory_ceiling_hits":4}]}"""
            );
    }

    [Fact]
    public async Task SendRefusalsAsync_SendsTheFieldsTheSiteReads()
    {
        RecordingHandler handler = new(HttpStatusCode.OK);

        await SinkFor(handler)
            .SendRefusalsAsync(new(Server, [new(Listing, Day, "1.0.0", "PLUGIN_X", 5)]));

        handler.Path.Should().Be("/v1/server/plugins/refusals");
        handler
            .Body.Should()
            .Be(
                """{"server_id":"00000000-0000-4000-8000-000000000001","entries":[{"listing_id":"01J9ZK5V8Y0000000000000009","day":"2026-09-20","version":"1.0.0","code":"PLUGIN_X","count":5}]}"""
            );
    }

    [Fact]
    public async Task SendInstallAsync_SendsTheFieldsTheSiteReads()
    {
        RecordingHandler handler = new(HttpStatusCode.OK);

        await SinkFor(handler)
            .SendInstallAsync(new(Server, Listing, "1.0.0", "server", "installed"));

        handler.Path.Should().Be("/v1/server/plugins/installs");
        handler
            .Body.Should()
            .Be(
                """{"server_id":"00000000-0000-4000-8000-000000000001","listing_id":"01J9ZK5V8Y0000000000000009","version":"1.0.0","scope":"server","action":"installed"}"""
            );
    }

    [Fact]
    public async Task ARefusedReportIsNotDelivered_AndAsksForJson()
    {
        RecordingHandler handler = new(HttpStatusCode.UnprocessableEntity);

        bool delivered = await SinkFor(handler)
            .SendInstallAsync(new(Server, Listing, "1.0.0", "server", "installed"));

        delivered.Should().BeFalse();
        handler.Accept.Should().Be("application/json");
    }
}
