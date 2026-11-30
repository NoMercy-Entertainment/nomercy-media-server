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

using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Setup.Boot;

namespace NoMercy.Tests.Setup.Boot;

public class BootLogRingTests
{
    private static LogEntry Line(string message) =>
        new()
        {
            Type = "App",
            Message = message,
            Time = DateTime.UtcNow,
        };

    private static List<BootLogLine> Drain(BootLogSubscription subscription)
    {
        List<BootLogLine> lines = [];
        while (subscription.Live.TryRead(out BootLogLine? line))
            lines.Add(line);
        return lines;
    }

    [Fact]
    public void Append_NumbersLinesFromOneInOrder()
    {
        BootLogRing ring = new(10);

        ring.Append(Line("a"));
        ring.Append(Line("b"));

        using BootLogSubscription subscription = ring.Subscribe();
        subscription.Backfill.Select(l => l.Seq).Should().Equal(1, 2);
        subscription.Backfill.Select(l => l.Entry.Message).Should().Equal("a", "b");
    }

    [Fact]
    public void Append_ForASubscriberThatNeverReads_KeepsOnlyTheNewestLiveLines()
    {
        BootLogRing ring = new(10);
        using BootLogSubscription subscription = ring.Subscribe();

        for (int i = 1; i <= BootLogRing.LiveCapacity + 50; i++)
            ring.Append(Line($"line {i}"));

        List<BootLogLine> queued = Drain(subscription);
        queued.Should().HaveCount(BootLogRing.LiveCapacity);
        queued[^1].Seq.Should().Be(BootLogRing.LiveCapacity + 50);
    }

    [Fact]
    public void Append_PastTheCapacity_KeepsOnlyTheNewestLines()
    {
        BootLogRing ring = new(3);

        for (int i = 1; i <= 5; i++)
            ring.Append(Line($"line {i}"));

        using BootLogSubscription subscription = ring.Subscribe();
        subscription.Backfill.Select(l => l.Seq).Should().Equal(3, 4, 5);
    }

    [Fact]
    public void Subscribe_LinesAppendedAfterwards_ArriveLiveWithoutRepeatingTheBackfill()
    {
        BootLogRing ring = new(10);
        ring.Append(Line("before 1"));
        ring.Append(Line("before 2"));

        using BootLogSubscription subscription = ring.Subscribe();
        ring.Append(Line("after 3"));
        ring.Append(Line("after 4"));

        subscription.Backfill.Select(l => l.Seq).Should().Equal(1, 2);
        Drain(subscription).Select(l => l.Seq).Should().Equal(3, 4);
    }

    [Fact]
    public async Task Subscribe_WhileLinesAreAppended_NeverLosesOrRepeatsALine()
    {
        const int total = BootLogRing.LiveCapacity - 100;
        BootLogRing ring = new(100_000);
        Task writer = Task.Run(() =>
        {
            for (int i = 0; i < total; i++)
                ring.Append(Line($"line {i}"));
        });

        List<long> seen = [];
        using (BootLogSubscription subscription = ring.Subscribe())
        {
            await writer;
            seen.AddRange(subscription.Backfill.Select(l => l.Seq));
            seen.AddRange(Drain(subscription).Select(l => l.Seq));
        }

        seen.Should().Equal(Enumerable.Range(1, total).Select(i => (long)i));
    }

    [Fact]
    public void Dispose_StopsTheLiveFeed()
    {
        BootLogRing ring = new(10);
        BootLogSubscription subscription = ring.Subscribe();

        subscription.Dispose();
        ring.Append(Line("late"));

        Drain(subscription).Should().BeEmpty();
    }

    [Fact]
    public void Attach_ALoggerLine_LandsInTheRing()
    {
        BootLogRing ring = new(100);
        using IDisposable attachment = ring.Attach();
        string marker = $"boot-ring-{Guid.NewGuid()}";

        Logger.App(marker);

        using BootLogSubscription subscription = ring.Subscribe();
        subscription.Backfill.Should().Contain(l => l.Entry.Message.Contains(marker));
    }
}
