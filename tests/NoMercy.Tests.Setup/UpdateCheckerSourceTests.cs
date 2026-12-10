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

using System.Collections.Concurrent;
using System.Net;
using System.Text;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.Status;
using NoMercy.NmSystem.SystemCalls;
using Serilog.Events;

namespace NoMercy.Tests.Setup;

/// <summary>
/// The stable check reads the latest release's <c>release-info.json</c> download, which the
/// API's hourly limit does not count, and asks the API only when that gives no version.
/// </summary>
[Trait("Category", "Unit")]
public class UpdateCheckerSourceTests
{
    private const string ReleaseInfoUrl =
        "https://github.com/NoMercy-Entertainment/nomercy-media-server/releases/latest/download/release-info.json";

    private const string LatestUrl =
        "https://api.github.com/repos/NoMercy-Entertainment/nomercy-media-server/releases/latest";

    private const string ReleaseInfo = """
        { "version": "9999.0.1", "commit_sha": "0000000", "build_timestamp": "2026-01-01T00:00:00Z" }
        """;

    private const string ApiRelease = """
        { "tag_name": "v9999.0.2", "draft": false, "prerelease": false, "body": "" }
        """;

    private sealed class Github(Func<string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string url = request.RequestUri!.ToString();
            Requested.Add(url);
            return Task.FromResult(respond(url));
        }
    }

    private static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    private static HttpResponseMessage RateLimited() => new(HttpStatusCode.Forbidden);

    private static async Task<(bool Available, UpdateStatus Status)> CheckAsync(
        Github github,
        ReleaseChannel channel = ReleaseChannel.Stable
    )
    {
        UpdateStatus status = new();
        RuntimeServerSettings settings = new() { UpdateChannel = channel };
        UpdateChecker checker = new(status, settings, new HttpClient(github));

        return (await checker.IsUpdateAvailableAsync(), status);
    }

    [Fact]
    public async Task IsUpdateAvailableAsync_ApiRateLimited_StableStillFindsTheLatestRelease()
    {
        Github github = new(url =>
            url switch
            {
                ReleaseInfoUrl => Json(ReleaseInfo),
                _ => RateLimited(),
            }
        );

        (bool available, UpdateStatus status) = await CheckAsync(github);

        github.Requested.Should().Equal(ReleaseInfoUrl);
        status.LatestVersion.Should().Be("9999.0.1");
        available.Should().BeTrue();
    }

    [Theory]
    [InlineData(404, "")]
    [InlineData(200, "<html>not json</html>")]
    [InlineData(200, """{ "commit_sha": "0000000" }""")]
    [InlineData(0, "")]
    public async Task IsUpdateAvailableAsync_NoVersionInReleaseInfo_AsksTheApi(
        int code,
        string body
    )
    {
        Github github = new(url =>
        {
            if (url == LatestUrl)
                return Json(ApiRelease);

            if (code == 0)
                throw new HttpRequestException("no network");

            return new((HttpStatusCode)code) { Content = new StringContent(body) };
        });

        (_, UpdateStatus status) = await CheckAsync(github);

        github.Requested.Should().Equal(ReleaseInfoUrl, LatestUrl);
        status.LatestVersion.Should().Be("9999.0.2");
    }

    [Theory]
    [InlineData(ReleaseChannel.Stable)]
    [InlineData(ReleaseChannel.Nightly)]
    public async Task IsUpdateAvailableAsync_CheckFails_LogsAWarning(ReleaseChannel channel)
    {
        ConcurrentQueue<LogEntry> entries = new();
        void Capture(LogEntry entry) => entries.Enqueue(entry);
        Logger.LogEmitted += Capture;
        try
        {
            (bool available, _) = await CheckAsync(new(_ => RateLimited()), channel);

            available.Should().BeFalse();
        }
        finally
        {
            Logger.LogEmitted -= Capture;
        }

        entries
            .Should()
            .ContainSingle(entry => entry.Message.Contains("Update check failed"))
            .Which.LogLevel.Should()
            .Be(LogEventLevel.Warning);
    }
}
