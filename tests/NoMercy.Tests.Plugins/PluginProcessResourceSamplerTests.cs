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
using NoMercy.PluginSdk.OutOfProcess;
using NoMercy.PluginSdk.Watchdog;
using Xunit;

namespace NoMercy.Tests.Plugins;

public class PluginProcessResourceSamplerTests
{
    private const long Megabyte = 1024 * 1024;

    private static readonly Ulid Plugin = Ulid.Parse("01J9ZK5V8Y0000000000000005");

    private readonly CountingLauncher _launcher = new();
    private readonly MovableClock _clock = new(new(2026, 9, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly PluginProcessSupervisor _supervisor;
    private readonly PluginProcessResourceSampler _sampler;

    public PluginProcessResourceSamplerTests()
    {
        _supervisor = new PluginProcessSupervisor(_launcher);
        _sampler = new PluginProcessResourceSampler(_supervisor, _clock);
    }

    [Fact]
    public void A_plugin_without_a_process_is_not_measured()
    {
        _sampler.Sample(Plugin).Should().BeNull();
    }

    [Fact]
    public async Task The_first_look_knows_the_memory_and_not_yet_the_processor()
    {
        await StartAsync(processorSeconds: 40, memoryMegabytes: 300);

        _sampler.Sample(Plugin).Should().Be(new PluginResourceSample(0, 300 * Megabyte));
    }

    [Theory]
    [InlineData(5, 50)]
    [InlineData(10, 100)]
    [InlineData(25, 250)]
    public async Task Processor_time_between_two_looks_is_a_share_of_one_processor(
        int processorSeconds,
        double percent
    )
    {
        FakeProcess process = await StartAsync(processorSeconds: 40, memoryMegabytes: 300);
        _sampler.Sample(Plugin);

        _clock.Advance(TimeSpan.FromSeconds(10));
        process.Usage = Usage(40 + processorSeconds, memoryMegabytes: 310);

        _sampler.Sample(Plugin).Should().Be(new PluginResourceSample(percent, 310 * Megabyte));
    }

    [Fact]
    public async Task A_restarted_plugin_is_not_compared_with_the_process_before_it()
    {
        await StartAsync(processorSeconds: 40, memoryMegabytes: 300);
        _sampler.Sample(Plugin);

        _clock.Advance(TimeSpan.FromSeconds(10));
        await StartAsync(processorSeconds: 60, memoryMegabytes: 20);

        _sampler.Sample(Plugin).Should().Be(new PluginResourceSample(0, 20 * Megabyte));
    }

    [Fact]
    public async Task A_process_that_ended_is_not_measured()
    {
        FakeProcess process = await StartAsync(processorSeconds: 40, memoryMegabytes: 300);
        _sampler.Sample(Plugin);

        process.Usage = null;

        _sampler.Sample(Plugin).Should().BeNull();
    }

    private async Task<FakeProcess> StartAsync(int processorSeconds, int memoryMegabytes)
    {
        await _supervisor.StartAsync(Plugin);
        FakeProcess process = _launcher.Last ?? throw new InvalidOperationException("not started");
        process.Usage = Usage(processorSeconds, memoryMegabytes);

        return process;
    }

    private static PluginProcessUsage Usage(int processorSeconds, int memoryMegabytes) =>
        new(TimeSpan.FromSeconds(processorSeconds), memoryMegabytes * Megabyte);
}
