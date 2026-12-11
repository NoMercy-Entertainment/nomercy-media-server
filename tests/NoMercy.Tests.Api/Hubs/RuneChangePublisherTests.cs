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

using Microsoft.AspNetCore.SignalR;
using Moq;
using NoMercy.Api.Hubs;
using NoMercy.Rune;
using NoMercy.Rune.Engine;
using Xunit;

namespace NoMercy.Tests.Api.Hubs;

[Trait("Category", "Unit")]
public class RuneChangePublisherTests
{
    private static readonly Guid Owner = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private sealed record MusicLike;

    private static (
        RuneChangePublisher Publisher,
        Mock<IClientProxy> User,
        Mock<IClientProxy> All
    ) Build()
    {
        Mock<IClientProxy> user = new();
        Mock<IClientProxy> all = new();
        Mock<IHubClients> clients = new();
        clients.Setup(value => value.User(Owner.ToString())).Returns(user.Object);
        clients.SetupGet(value => value.All).Returns(all.Object);
        Mock<IHubContext<DeviceHub>> hub = new();
        hub.SetupGet(value => value.Clients).Returns(clients.Object);

        return (new RuneChangePublisher(hub.Object), user, all);
    }

    // The payload is the engine's own JSON text, so a client reads it as the change of a write answer.
    private static void SentOnce(Mock<IClientProxy> proxy, Change change) =>
        proxy.Verify(
            value =>
                value.SendCoreAsync(
                    RuneChangePublisher.Method,
                    It.Is<object?[]>(args =>
                        args.Length == 1 && (string?)args[0] == RuneJson.Write(change)
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );

    [Fact]
    public async Task A_change_of_one_user_goes_to_every_device_of_that_user_and_to_no_one_else()
    {
        (RuneChangePublisher publisher, Mock<IClientProxy> user, Mock<IClientProxy> all) = Build();
        Change change = Change.Of<MusicLike>();

        await publisher.ToUser(Owner.ToString(), change);

        SentOnce(user, change);
        all.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task A_change_of_shared_data_goes_to_every_client()
    {
        (RuneChangePublisher publisher, Mock<IClientProxy> user, Mock<IClientProxy> all) = Build();
        Change change = Change.Gone("movie/42");

        await publisher.ToEveryone(change);

        SentOnce(all, change);
        user.VerifyNoOtherCalls();
    }

    [Fact]
    public void The_payload_names_the_changed_data_as_the_client_reads_it()
    {
        string text = RuneJson.Write(Change.Of<MusicLike>());

        Assert.Contains("\"changed\":[\"MusicLike\"]", text);
        Assert.Equal("RuneChange", RuneChangePublisher.Method);
    }
}
