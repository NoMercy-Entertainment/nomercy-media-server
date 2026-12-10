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
using Newtonsoft.Json.Linq;
using NoMercy.Problems;
using NoMercy.Realtime.Problems;
using Xunit;

namespace NoMercy.Tests.Realtime.Problems;

[Trait("Category", "Unit")]
public sealed class ServerErrorHubFilterTests
{
    private static HubInvocationContext Invocation()
    {
        Mock<HubCallerContext> caller = new();
        caller.SetupGet(context => context.ConnectionId).Returns("connection-1");
        Mock<Hub> hub = new();
        return new(
            caller.Object,
            Mock.Of<IServiceProvider>(),
            hub.Object,
            typeof(Hub).GetMethod(nameof(Hub.Dispose))!,
            []
        );
    }

    [Fact]
    public async Task A_server_error_from_a_realtime_handler_answers_refused_with_the_catalogue_problem()
    {
        object? reply = await new ServerErrorHubFilter().InvokeMethodAsync(
            Invocation(),
            _ => throw new ServerError(ProblemCatalogue.Job.Busy, "Library scan 4 runs")
        );

        JObject body = JObject.Parse((string)reply!);
        body.Value<string>("status").Should().Be("refused");
        body["problem"]!.Value<string>("code").Should().Be("server:job/busy");
        body["problem"]!.Value<int>("status").Should().Be(409);
        body["problem"]!.Value<string>("severity").Should().Be("warning");
        body["problem"]!.Value<string>("detail").Should().Be("Library scan 4 runs");
    }

    [Fact]
    public async Task A_handler_that_succeeds_keeps_its_own_answer()
    {
        object? reply = await new ServerErrorHubFilter().InvokeMethodAsync(
            Invocation(),
            _ => ValueTask.FromResult<object?>("{\"status\":\"accepted\"}")
        );

        reply.Should().Be("{\"status\":\"accepted\"}");
    }
}
