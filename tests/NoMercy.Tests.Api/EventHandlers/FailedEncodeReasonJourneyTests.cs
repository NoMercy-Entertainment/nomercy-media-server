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

using System.Reflection;
using Microsoft.Extensions.Logging;
using Moq;
using NoMercy.Api.EventHandlers;
using NoMercy.Events;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs.Support;
using NoMercy.Networking.Messaging;
using Xunit;

namespace NoMercy.Tests.Api.EventHandlers;

/// <summary>
/// #440: the line a failed encode leaves in the server log, from the failure branch of
/// the encode job through the real bus to the dashboard handler.
/// </summary>
[Collection("EventBusProvider")]
public class FailedEncodeReasonJourneyTests
{
    [Fact]
    public async Task FailedChildren_LogAPlainReasonWithRetryAdvice_NotTheRungText()
    {
        FieldInfo instance = typeof(EventBusProvider).GetField(
            "_instance",
            BindingFlags.NonPublic | BindingFlags.Static
        )!;
        object? previous = instance.GetValue(null);
        InMemoryEventBus bus = new();
        EventBusProvider.Configure(bus);
        LineLogger logger = new();
        List<string> lines = logger.Lines;
        using SignalREncodingEventHandler handler = new(
            logger,
            bus,
            new Mock<IClientMessenger>().Object
        );

        try
        {
            await EncoderCardTerminator.PublishFailedAsync(
                217,
                "Example title",
                "/input/example.mkv",
                VideoEncodeJob.PlainFailureReason(2, ["Video (2x)"]),
                "FinalizeChildFailed"
            );
        }
        finally
        {
            instance.SetValue(null, previous);
        }

        string failed = Assert.Single(lines, line => line.StartsWith("Encoding failed:"));
        Assert.Equal(
            "Encoding failed: Job=217, Error=The encode did not finish: 2 steps failed (Video (2x)). You can retry it.",
            failed
        );
    }

    private sealed class LineLogger : ILogger<SignalREncodingEventHandler>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Lines.Add(formatter(state, exception));
    }
}
