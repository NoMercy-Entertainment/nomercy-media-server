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
using System.Text;
using System.Threading.Channels;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Media;
using Xunit;

namespace NoMercy.Tests.Plugins;

/// <summary>
/// How a relayed answer ends (#759): a silent provider does not hold the
/// viewer, and the plugin hears what became of every fetch.
/// </summary>
[Trait("Category", "Unit")]
public class PluginMediaRelayTests
{
    private const string Segment = "https://one.example.com/segment.ts";
    private const string SecondSegment = "https://two.example.com/segment.ts";

    private static readonly Ulid LiveTv = Ulid.Parse("01J9ZK5V8Y0000000000000000");
    private static readonly Guid Viewer = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly TimeSpan SilenceLimit = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly Channel<PluginFetchReport> _reports =
        Channel.CreateUnbounded<PluginFetchReport>();

    private readonly PluginMediaTicketMinter _minter = new(
        TimeProvider.System,
        "a-server-key-that-is-long-enough-for-hmac"u8.ToArray()
    );

    [Fact]
    public async Task A_provider_that_goes_silent_half_way_ends_the_answer()
    {
        using HttpResponseMessage response = await FetchAsync(
            _ => Video(new SilentAfterStream(new byte[100])),
            Segment
        );
        MemoryStream received = new();

        Func<Task> watching = () => response.Content.CopyToAsync(received).WaitAsync(Patience);

        (
            await watching.Should().ThrowAsync<OperationCanceledException>()
        ).WithInnerException<TimeoutException>();
        received.Length.Should().Be(100, "what did arrive belongs to the viewer");

        PluginFetchReport report = await ReportOnAsync(Segment);
        report.Outcome.Should().Be(PluginFetchOutcome.Silent);
        report.StatusCode.Should().Be(200);
        report.Bytes.Should().Be(100);
        report.Duration.Should().BeGreaterThan(TimeSpan.Zero);
    }

    [Fact]
    public async Task The_player_sees_a_broken_answer_and_not_a_short_one()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllers();
        await using WebApplication server = builder.Build();
        server.Map("/segment", async context =>
        {
            HttpResponseMessage relayed = await FetchAsync(
                _ => Video(new SilentAfterStream(new byte[100])),
                Segment
            );
            FileStreamResult result = new(
                await relayed.Content.ReadAsStreamAsync(context.RequestAborted),
                "video/mp2t"
            );
            await result.ExecuteResultAsync(new(context, new(), new()));
        });
        await server.StartAsync();
        using HttpClient player = new();

        Func<Task> watching = () =>
            player.GetByteArrayAsync($"{server.Urls.Single()}/segment").WaitAsync(Patience);

        await watching.Should().ThrowAsync<HttpRequestException>("a player retries only an error");
    }

    [Fact]
    public async Task A_viewer_who_pauses_is_not_a_silent_provider()
    {
        using HttpResponseMessage response = await FetchAsync(
            _ => Video(new MemoryStream(new byte[100])),
            Segment
        );
        Stream body = await response.Content.ReadAsStreamAsync();
        MemoryStream afterThePause = new();

        int beforeThePause = await body.ReadAsync(new byte[60]);
        await Task.Delay(SilenceLimit * 2);
        await body.CopyToAsync(afterThePause);

        (beforeThePause + afterThePause.Length).Should().Be(100);
    }

    [Fact]
    public async Task A_provider_silent_from_its_first_byte_gives_the_next_link_its_turn()
    {
        using HttpResponseMessage response = await FetchAsync(
            request =>
                (request.RequestUri == new Uri(Segment)) switch
                {
                    true => Video(new SilentAfterStream([])),
                    false => Video(new MemoryStream([1, 2, 3])),
                },
            Segment,
            SecondSegment
        );

        (await response.Content.ReadAsByteArrayAsync()).Should().Equal(1, 2, 3);
        (await ReportOnAsync(Segment)).Outcome.Should().Be(PluginFetchOutcome.Silent);
    }

    [Fact]
    public async Task A_provider_that_cannot_be_reached_gives_the_next_link_its_turn()
    {
        using HttpResponseMessage response = await FetchAsync(
            request =>
                (request.RequestUri == new Uri(Segment)) switch
                {
                    true => throw new HttpRequestException("No route to the provider."),
                    false => Video(new MemoryStream([1, 2, 3])),
                },
            Segment,
            SecondSegment
        );

        (await response.Content.ReadAsByteArrayAsync()).Should().Equal(1, 2, 3);

        PluginFetchReport report = await ReportOnAsync(Segment);
        report.Outcome.Should().Be(PluginFetchOutcome.Broken);
        report.StatusCode.Should().BeNull();
    }

    [Theory]
    [InlineData(true, HttpStatusCode.GatewayTimeout)]
    [InlineData(false, HttpStatusCode.BadGateway)]
    public async Task With_no_link_left_the_viewer_gets_a_gateway_error(
        bool silent,
        HttpStatusCode expected
    )
    {
        using HttpResponseMessage response = await FetchAsync(
            _ =>
                silent switch
                {
                    true => Video(new SilentAfterStream([])),
                    false => throw new HttpRequestException("No route to the provider."),
                },
            Segment
        );

        response.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task A_whole_answer_is_reported_with_its_size()
    {
        using HttpResponseMessage response = await FetchAsync(
            _ => Video(new MemoryStream(new byte[5000])),
            Segment
        );
        await response.Content.CopyToAsync(Stream.Null);

        PluginFetchReport report = await ReportOnAsync(Segment);
        report.Outcome.Should().Be(PluginFetchOutcome.Whole);
        report.Bytes.Should().Be(5000);
    }

    [Fact]
    public async Task A_viewer_who_leaves_is_not_the_providers_fault()
    {
        HttpResponseMessage response = await FetchAsync(
            _ => Video(new MemoryStream(new byte[5000])),
            Segment
        );
        Stream body = await response.Content.ReadAsStreamAsync();
        await body.ReadExactlyAsync(new byte[100]);

        response.Dispose();

        PluginFetchReport report = await ReportOnAsync(Segment);
        report.Outcome.Should().Be(PluginFetchOutcome.ViewerLeft);
        report.Bytes.Should().Be(100);
    }

    [Fact]
    public async Task An_error_status_is_reported_as_refused()
    {
        using HttpResponseMessage response = await FetchAsync(
            request =>
                (request.RequestUri == new Uri(Segment)) switch
                {
                    true => new(HttpStatusCode.Forbidden) { Content = new StringContent("no") },
                    false => Video(new MemoryStream([1, 2, 3])),
                },
            Segment,
            SecondSegment
        );

        PluginFetchReport report = await ReportOnAsync(Segment);
        report.Outcome.Should().Be(PluginFetchOutcome.Refused);
        report.StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task The_children_of_a_playlist_report_to_the_same_plugin()
    {
        using HttpResponseMessage playlist = await FetchAsync(
            _ =>
                new(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        "#EXTM3U\n#EXTINF:6,\nsegment.ts\n",
                        Encoding.UTF8,
                        "application/vnd.apple.mpegurl"
                    ),
                },
            "https://one.example.com/live.m3u8"
        );
        string child = (await playlist.Content.ReadAsStringAsync()).Split('\n')[2];
        PluginMediaTicket ticket = _minter.Read(child.Split('/')[^1])!;

        using HttpResponseMessage segment = await Proxy(_ => Video(new MemoryStream(new byte[42])))
            .FetchAsync(ticket.Request, range: null, CancellationToken.None);
        await segment.Content.CopyToAsync(Stream.Null);

        PluginFetchReport report = await ReportOnAsync(Segment);
        report.Bytes.Should().Be(42);
    }

    [Fact]
    public async Task A_report_handler_that_throws_does_not_reach_the_viewer()
    {
        TaskCompletionSource called = new(TaskCreationOptions.RunContinuationsAsynchronously);
        PluginProxyLink link = new()
        {
            Url = new(Segment),
            ReportAsync = _ =>
            {
                called.SetResult();
                throw new InvalidOperationException("The plugin's own bug.");
            },
        };

        using HttpResponseMessage response = await Proxy(_ => Video(new MemoryStream([1, 2, 3])))
            .FetchAsync(new() { Links = [link] }, range: null, CancellationToken.None);

        (await response.Content.ReadAsByteArrayAsync()).Should().Equal(1, 2, 3);
        await called.Task.WaitAsync(Patience);
    }

    private static HttpResponseMessage Video(Stream body)
    {
        StreamContent content = new(body);
        content.Headers.ContentType = new("video/mp2t");

        return new(HttpStatusCode.OK) { Content = content };
    }

    private Task<HttpResponseMessage> FetchAsync(
        Func<HttpRequestMessage, HttpResponseMessage> provider,
        params string[] urls
    ) =>
        Proxy(provider)
            .FetchAsync(
                new()
                {
                    Links =
                    [
                        .. urls.Select(url => new PluginProxyLink
                        {
                            Url = new(url),
                            ReportAsync = report => _reports.Writer.WriteAsync(report).AsTask(),
                        }),
                    ],
                },
                range: null,
                CancellationToken.None
            )
            .WaitAsync(Patience);

    private PluginMediaProxy Proxy(Func<HttpRequestMessage, HttpResponseMessage> provider) =>
        new(
            LiveTv,
            Mock.Of<IPluginCallerAccessor>(caller => caller.CurrentUserId == Viewer),
            Mock.Of<IPluginCapabilityBroker>(),
            _minter,
            new(new StubHandler(provider)),
            NullLogger.Instance,
            options: new() { MediaSilenceLimit = SilenceLimit }
        );

    // By address: two reports leave on their own tasks and may arrive in any order.
    private async Task<PluginFetchReport> ReportOnAsync(string url)
    {
        using CancellationTokenSource patience = new(Patience);

        return await _reports
            .Reader.ReadAllAsync(patience.Token)
            .FirstAsync(report => report.Url == new Uri(url), patience.Token);
    }
}
