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
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Services.Cast;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Realtime;
using NoMercy.Realtime.Devices;
using NoMercy.Service;
using NoMercy.Setup.Cast;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Devices;

/// <summary>Forget a device by its client device id, and the drop notices, on /api/v1/devices.
/// Two users: one never forgets or reads what belongs to the other.</summary>
[Trait("Category", "Authorization")]
public sealed class DevicesLedgerEndpointTests(NoMercyApiFactory factory)
    : IClassFixture<NoMercyApiFactory>
{
    private static readonly Guid Owner = TestAuthHandler.DefaultUserId;
    private static readonly Guid Other = TestAuthHandler.SecondaryUserId;

    private HttpClient AsOwner => factory.CreateClient().AsAuthenticated();
    private HttpClient AsOther => factory.CreateClient().AsSecondaryUser();

    private static string Url(string deviceId) => $"/api/v1/devices/{deviceId}";

    private static async Task<string> SeedDevice(Guid owner)
    {
        string deviceId = "ledger-" + Guid.NewGuid().ToString("N");
        await using MediaContext context = new();
        context.Devices.Add(
            new()
            {
                DeviceId = deviceId,
                Type = "tv",
                Name = "Placeholder TV",
                OwnerUserId = owner,
            }
        );
        await context.SaveChangesAsync();

        return deviceId;
    }

    private static async Task<bool> RowExists(string deviceId)
    {
        await using MediaContext context = new();

        return await context.Devices.AnyAsync(row => row.DeviceId == deviceId);
    }

    private static async Task SeedNotice(Guid user, string deviceName)
    {
        await using MediaContext context = new();
        context.DeviceDropNotices.Add(
            new()
            {
                UserId = user,
                DeviceName = deviceName,
                Reason = "ttl",
            }
        );
        await context.SaveChangesAsync();
    }

    private static async Task<JArray> Notices(HttpClient client)
    {
        HttpResponseMessage response = await client.GetAsync("/api/v1/devices/notices");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return JArray.Parse(await response.Content.ReadAsStringAsync());
    }

    private static async Task<List<string>> NoticeNames(HttpClient client) =>
        [.. (await Notices(client)).Select(notice => notice.Value<string>("deviceName")!)];

    private static async Task<string> NoticeId(HttpClient client, string deviceName) =>
        (await Notices(client))
            .Single(notice => notice.Value<string>("deviceName") == deviceName)
            .Value<string>("id")!;

    private static Task<HttpResponseMessage> Take(HttpClient client, string noticeId) =>
        client.PostAsync(
            "/api/v1/devices/notices/taken",
            new StringContent(
                new JObject { ["ids"] = new JArray(noticeId) }.ToString(),
                Encoding.UTF8,
                "application/json"
            )
        );

    [Fact]
    public async Task Forget_OwnDeviceByItsClientDeviceId_RemovesTheRow()
    {
        string deviceId = await SeedDevice(Owner);

        HttpResponseMessage response = await AsOwner.DeleteAsync(Url(deviceId));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(await RowExists(deviceId));
    }

    // The old device hub gets its list as before; /realtime gets its own event beside it, for the owner only.
    [Fact]
    public async Task Forget_TellsTheOwnerOnRealtimeThatTheListChanged()
    {
        Mock<IRealtimePublisher> realtime = new();
        using WebApplicationFactory<Startup> host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IRealtimePublisher>();
                services.AddSingleton(realtime.Object);
            })
        );
        string deviceId = await SeedDevice(Owner);

        await host.CreateClient().AsAuthenticated().DeleteAsync(Url(deviceId));

        realtime.Verify(
            publisher => publisher.ToUser(Owner, DeviceEvents.ListChanged, null),
            Times.Once
        );
        realtime.Verify(
            publisher => publisher.ToUser(Other, It.IsAny<string>(), It.IsAny<object?>()),
            Times.Never
        );
    }

    private static string WakeUrl(string deviceId, string kind) =>
        $"/api/v1/devices/{deviceId}/wake?for={kind}";

    // The device is off the old device bus in a test, so the wake goes to the server's own Cast wake.
    private WebApplicationFactory<Startup> WithCastWake(Mock<IServerCastWaker> cast) =>
        factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IServerCastWaker>();
                services.AddSingleton(cast.Object);
            })
        );

    private static Mock<IServerCastWaker> CastWake(bool reaches)
    {
        Mock<IServerCastWaker> cast = new();
        cast.Setup(waker =>
                waker.WakeAsync(
                    It.IsAny<Device>(),
                    It.IsAny<Guid>(),
                    It.IsAny<CastIntent>(),
                    It.IsAny<string?>(),
                    It.IsAny<bool>()
                )
            )
            .ReturnsAsync(reaches);

        return cast;
    }

    [Theory]
    [InlineData("music", true, "wake_sent")]
    [InlineData("video", true, "wake_sent")]
    [InlineData("music", false, "no_route")]
    public async Task Wake_OfTheCallersOwnDevice_AnswersWhatTheWakeDid(
        string kind,
        bool reaches,
        string status
    )
    {
        Mock<IServerCastWaker> cast = CastWake(reaches);
        using WebApplicationFactory<Startup> host = WithCastWake(cast);
        string deviceId = await SeedDevice(Owner);

        HttpResponseMessage response = await host.CreateClient()
            .AsAuthenticated()
            .PostAsync(WakeUrl(deviceId, kind), null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JObject answer = JObject.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(status, answer.Value<string>("status"));
        cast.Verify(
            waker =>
                waker.WakeAsync(
                    It.Is<Device>(device => device.DeviceId == deviceId),
                    Owner,
                    It.IsAny<CastIntent>(),
                    It.IsAny<string?>(),
                    It.IsAny<bool>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task Wake_OfAnotherUsersDevice_IsNotFoundAndWakesNothing()
    {
        Mock<IServerCastWaker> cast = CastWake(reaches: true);
        using WebApplicationFactory<Startup> host = WithCastWake(cast);
        string deviceId = await SeedDevice(Owner);

        HttpResponseMessage response = await host.CreateClient()
            .AsSecondaryUser()
            .PostAsync(WakeUrl(deviceId, "music"), null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        cast.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Wake_ForAnUnknownSessionKind_IsABadRequest()
    {
        string deviceId = await SeedDevice(Owner);

        HttpResponseMessage response = await AsOwner.PostAsync(WakeUrl(deviceId, "radio"), null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Wake_WithoutALogin_IsRefused()
    {
        string deviceId = await SeedDevice(Owner);

        HttpResponseMessage response = await factory
            .CreateClient()
            .AsUnauthenticated()
            .PostAsync(WakeUrl(deviceId, "music"), null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Forget_AnotherUsersDevice_IsNotFoundAndTheRowStays()
    {
        string deviceId = await SeedDevice(Owner);

        HttpResponseMessage response = await AsOther.DeleteAsync(Url(deviceId));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.True(await RowExists(deviceId));
    }

    [Fact]
    public async Task Forget_UnknownDevice_IsNotFound()
    {
        HttpResponseMessage response = await AsOwner.DeleteAsync(Url("ledger-unknown"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Forget_WithoutALogin_IsRefused()
    {
        string deviceId = await SeedDevice(Owner);

        HttpResponseMessage response = await factory
            .CreateClient()
            .AsUnauthenticated()
            .DeleteAsync(Url(deviceId));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.True(await RowExists(deviceId));
    }

    [Fact]
    public async Task Notices_AreTheCallersOnly_AndAReadKeepsThem()
    {
        string mine = "Mine " + Guid.NewGuid().ToString("N");
        string theirs = "Theirs " + Guid.NewGuid().ToString("N");
        await SeedNotice(Owner, mine);
        await SeedNotice(Other, theirs);

        List<string> first = await NoticeNames(AsOwner);
        List<string> second = await NoticeNames(AsOwner);
        List<string> others = await NoticeNames(AsOther);

        Assert.Contains(mine, first);
        Assert.DoesNotContain(theirs, first);
        Assert.Equal(first, second);
        Assert.Contains(theirs, others);
        Assert.DoesNotContain(mine, others);
    }

    [Fact]
    public async Task Taken_RemovesOnlyTheNoticeTheClientShowed()
    {
        string shown = "Shown " + Guid.NewGuid().ToString("N");
        string unseen = "Unseen " + Guid.NewGuid().ToString("N");
        await SeedNotice(Owner, shown);
        await SeedNotice(Owner, unseen);

        HttpResponseMessage response = await Take(AsOwner, await NoticeId(AsOwner, shown));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        List<string> left = await NoticeNames(AsOwner);
        Assert.DoesNotContain(shown, left);
        Assert.Contains(unseen, left);
    }

    [Fact]
    public async Task Taken_WithAnotherUsersNotice_ChangesNothing()
    {
        string theirs = "Theirs " + Guid.NewGuid().ToString("N");
        await SeedNotice(Other, theirs);

        HttpResponseMessage response = await Take(AsOwner, await NoticeId(AsOther, theirs));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains(theirs, await NoticeNames(AsOther));
    }

    [Fact]
    public async Task Taken_WithoutALogin_IsRefused()
    {
        HttpResponseMessage response = await Take(
            factory.CreateClient().AsUnauthenticated(),
            "01ARZ3NDEKTSV4RRFFQ69G5FAV"
        );

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
