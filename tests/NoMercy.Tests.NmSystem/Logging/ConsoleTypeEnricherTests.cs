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
using NoMercy.NmSystem.LogEnrichers;
using Serilog.Core;
using Serilog.Events;

namespace NoMercy.Tests.NmSystem.Logging;

[Trait("Category", "Unit")]
public class ConsoleTypeEnricherTests
{
    private sealed class ScalarPropertyFactory : ILogEventPropertyFactory
    {
        public LogEventProperty CreateProperty(
            string name,
            object? value,
            bool destructureObjects = false
        )
        {
            return new(name, new ScalarValue(value));
        }
    }

    private static string EnrichedConsoleType(string? type)
    {
        LogEvent logEvent = new(
            DateTimeOffset.UtcNow,
            LogEventLevel.Information,
            null,
            MessageTemplate.Empty,
            []
        );
        if (type is not null)
            logEvent.AddPropertyIfAbsent(new("ConsoleType", new ScalarValue(type)));

        new ConsoleTypeEnricher().Enrich(logEvent, new ScalarPropertyFactory());

        return ((ScalarValue)logEvent.Properties["ConsoleType"]).Value!.ToString()!;
    }

    [Fact]
    public void Enrich_WithConsoleType_RightAlignsTheTitleCasedTypeInFourteenColumns()
    {
        string text = EnrichedConsoleType("scan");

        text.Should().Contain(new string(' ', 10) + "Scan");
    }

    [Fact]
    public void Enrich_WithoutConsoleType_FallsBackToTheAppType()
    {
        string text = EnrichedConsoleType(null);

        text.Should().Contain(new string(' ', 11) + "App");
    }
}
