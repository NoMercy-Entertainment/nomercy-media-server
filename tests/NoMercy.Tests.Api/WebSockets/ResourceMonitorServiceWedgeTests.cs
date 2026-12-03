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

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Api.WebSockets;
using NoMercy.Monitoring;
using NoMercy.Networking.Messaging;
using Xunit;

namespace NoMercy.Tests.Api.WebSockets;

public class ResourceMonitorServiceWedgeTests
{
    [Fact]
    public async Task BroadcastLoop_WhenOneSendNeverReturns_KeepsSendingLaterUpdates()
    {
        int calls = 0;
        TaskCompletionSource secondUpdate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Mock<IClientMessenger> clientMessenger = new();
        clientMessenger
            .Setup(x => x.SendToModerators("ResourceUpdate", "dashboardHub", It.IsAny<object>()))
            .Returns(() =>
            {
                if (Interlocked.Increment(ref calls) == 1)
                    return new TaskCompletionSource().Task;
                secondUpdate.TrySetResult();
                return Task.CompletedTask;
            });

        using ResourceMonitor resourceMonitor = new(NullLogger<ResourceMonitor>.Instance);
        ResourceMonitorService service = new(
            NullLogger<ResourceMonitorService>.Instance,
            resourceMonitor,
            clientMessenger.Object
        )
        {
            TickTimeout = TimeSpan.FromMilliseconds(1500),
        };

        service.Start();
        Task finished = await Task.WhenAny(secondUpdate.Task, Task.Delay(TimeSpan.FromSeconds(15)));
        service.Stop();

        finished.Should().BeSameAs(secondUpdate.Task);
    }
}
