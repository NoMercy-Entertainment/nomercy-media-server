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
using Microsoft.Extensions.Logging;
using NoMercy.PluginSdk;
using Xunit;

namespace NoMercy.Tests.Plugins;

[Trait("Category", "Unit")]
public class PluginInstanceDisposalTests
{
    private sealed class ThrowingDisposable : IDisposable
    {
        public void Dispose() => throw new InvalidOperationException("plugin dispose boom");
    }

    private sealed class CountingDisposable : IDisposable
    {
        public int Calls;

        public void Dispose() => Calls++;
    }

    [Fact]
    public void TryDispose_PluginThrows_ReturnsFalseAndLogsWarningWithPluginId()
    {
        ListLogger logger = new();
        Ulid pluginId = Ulid.NewUlid();

        bool disposed = PluginInstanceDisposal.TryDispose(
            new ThrowingDisposable(),
            pluginId,
            logger,
            TestDeadlines.SafetyNet
        );

        disposed.Should().BeFalse();
        logger
            .Entries.Should()
            .ContainSingle(e =>
                e.Level == LogLevel.Warning && e.Message.Contains(pluginId.ToString())
            );
    }

    [Fact]
    public void TryDispose_PluginDisposesCleanly_ReturnsTrueAndDisposesOnce()
    {
        ListLogger logger = new();
        CountingDisposable instance = new();

        bool disposed = PluginInstanceDisposal.TryDispose(
            instance,
            Ulid.NewUlid(),
            logger,
            TestDeadlines.SafetyNet
        );

        disposed.Should().BeTrue();
        instance.Calls.Should().Be(1);
        logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public void TryDispose_NoInstance_ReturnsTrue()
    {
        PluginInstanceDisposal
            .TryDispose(instance: null, Ulid.NewUlid(), new ListLogger(), TestDeadlines.SafetyNet)
            .Should()
            .BeTrue();
    }

    [Fact]
    public void TryDispose_PluginHangs_GoesOnWithoutIt()
    {
        ListLogger logger = new();
        using HangingDisposable instance = new();

        bool disposed = PluginInstanceDisposal.TryDispose(
            instance.Plugin,
            Ulid.NewUlid(),
            logger,
            TimeSpan.FromMilliseconds(50)
        );

        disposed.Should().BeFalse();
        logger.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Warning);
    }

    /// <summary>A plugin that hangs until the test is over, so no thread stays behind.</summary>
    private sealed class HangingDisposable : IDisposable
    {
        private readonly ManualResetEventSlim _over = new();

        public HangingDisposable() => Plugin = new Hanging(_over);

        public IDisposable Plugin { get; }

        public void Dispose() => _over.Set();

        private sealed class Hanging(ManualResetEventSlim over) : IDisposable
        {
            public void Dispose() => over.Wait();
        }
    }
}
