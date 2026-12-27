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

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Providers.Helpers;
using ProviderQueue = NoMercy.Providers.Helpers.Queue;

namespace NoMercy.Tests.Providers.Helpers;

public class QueueProcessorTests
{
    // Ignoring Retry-After waits at least the fallback, so a bound under it still proves
    // Retry-After won, with room for a runner that stalls.
    private const int FallbackBeyondTheBoundMs = 30_000;
    private static readonly TimeSpan RetryAfterBound = TimeSpan.FromSeconds(20);

    [Fact]
    public void ProviderFamilies_ShareOneQueue()
    {
        ProviderQueues
            .For(HttpClientNames.TmdbImage)
            .Should()
            .BeSameAs(ProviderQueues.For(HttpClientNames.Tmdb));
        ProviderQueues
            .For(HttpClientNames.TvdbLogin)
            .Should()
            .BeSameAs(ProviderQueues.For(HttpClientNames.Tvdb));
        ProviderQueues
            .For(HttpClientNames.FanArtImage)
            .Should()
            .BeSameAs(ProviderQueues.For(HttpClientNames.FanArt));
        ProviderQueues
            .For(HttpClientNames.CoverArtImage)
            .Should()
            .BeSameAs(ProviderQueues.For(HttpClientNames.CoverArt));
    }

    [Fact]
    public async Task Queue_CapsConcurrentWork()
    {
        ProviderQueue queue = new(new() { Concurrent = 2, Interval = 1 });
        int active = 0;
        int peak = 0;
        Task<int>[] work = Enumerable
            .Range(0, 8)
            .Select(index =>
                queue.Enqueue(
                    async () =>
                    {
                        int count = Interlocked.Increment(ref active);
                        lock (queue)
                            peak = Math.Max(peak, count);
                        await Task.Delay(30);
                        Interlocked.Decrement(ref active);
                        return index;
                    },
                    "test"
                )
            )
            .ToArray();

        await Task.WhenAll(work);
        peak.Should().BeLessThanOrEqualTo(2);
    }

    [Fact]
    public async Task Queue_SpacesRequestStarts()
    {
        ProviderQueue queue = new(new() { Concurrent = 2, Interval = 100 });
        ConcurrentQueue<long> starts = new();
        // From here, not from the first start: a runner that stalls notes that start late.
        long asked = Stopwatch.GetTimestamp();
        Task<int>[] work = Enumerable
            .Range(0, 2)
            .Select(index =>
                queue.Enqueue(
                    async () =>
                    {
                        starts.Enqueue(Stopwatch.GetTimestamp());
                        await Task.Delay(10);
                        return index;
                    },
                    "test"
                )
            )
            .ToArray();

        await Task.WhenAll(work);
        Stopwatch
            .GetElapsedTime(asked, starts.Max())
            .Should()
            .BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(75));
    }

    [Fact]
    public async Task Queue_RespectsRetryAfterOn429()
    {
        // The 30 s fallback (the backoff cap) keeps the outcomes far apart: honoring the
        // 50 ms Retry-After stays under 20 s even when a loaded runner stalls for 13 s.
        ProviderQueue queue = new(
            new()
            {
                Concurrent = 1,
                Interval = 1,
                RetryBaseDelayMs = FallbackBeyondTheBoundMs,
            }
        );
        int attempts = 0;
        Stopwatch watch = Stopwatch.StartNew();
        string result = await queue.Enqueue(
            () =>
            {
                if (Interlocked.Increment(ref attempts) == 1)
                {
                    HttpRequestException failure = new(
                        "rate limited",
                        null,
                        HttpStatusCode.TooManyRequests
                    );
                    failure.Data["RetryAfter"] = TimeSpan.FromMilliseconds(50);
                    throw failure;
                }
                return Task.FromResult("ok");
            },
            "test"
        );

        result.Should().Be("ok");
        attempts.Should().Be(2);
        watch.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(45));
        watch.Elapsed.Should().BeLessThan(RetryAfterBound);
    }

    [Fact]
    public async Task Queue_UsesRetryAfterHeaderFromHttpResponse()
    {
        int attempts = 0;
        HttpClient client = new(
            new StubHandler(() =>
            {
                if (Interlocked.Increment(ref attempts) == 1)
                {
                    HttpResponseMessage limited = new(HttpStatusCode.TooManyRequests);
                    limited.Headers.RetryAfter = new(TimeSpan.FromMilliseconds(50));
                    return limited;
                }
                return new(HttpStatusCode.OK) { Content = new StringContent("ok") };
            })
        )
        {
            BaseAddress = new("https://example.test/"),
        };
        // The fallback exceeds the assertion bound, so the test still proves Retry-After won.
        ProviderQueue queue = new(
            new()
            {
                Concurrent = 1,
                Interval = 1,
                RetryBaseDelayMs = FallbackBeyondTheBoundMs,
            }
        );
        Stopwatch watch = Stopwatch.StartNew();

        string result = await queue.Enqueue(
            () => ProviderHttp.GetStringAsync(client, "test"),
            "test"
        );

        result.Should().Be("ok");
        attempts.Should().Be(2);
        watch.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(45));
        watch.Elapsed.Should().BeLessThan(RetryAfterBound);
    }

    [Fact]
    public async Task Queue_RetriesHttp500()
    {
        ProviderQueue queue = new(
            new()
            {
                Concurrent = 1,
                Interval = 1,
                RetryBaseDelayMs = 50,
            }
        );
        int attempts = 0;
        Stopwatch watch = Stopwatch.StartNew();
        string result = await queue.Enqueue(
            () =>
            {
                if (Interlocked.Increment(ref attempts) == 1)
                    throw new HttpRequestException(
                        "server error",
                        null,
                        HttpStatusCode.InternalServerError
                    );
                return Task.FromResult("ok");
            },
            "test"
        );

        result.Should().Be("ok");
        attempts.Should().Be(2);
        watch.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(45));
    }

    [Fact]
    public async Task Queue_ReturnsSuccessWithoutRetry()
    {
        ProviderQueue queue = new(new() { Concurrent = 1, Interval = 1 });
        int attempts = 0;
        string result = await queue.Enqueue(
            () =>
            {
                Interlocked.Increment(ref attempts);
                return Task.FromResult("ok");
            },
            "test"
        );

        result.Should().Be("ok");
        attempts.Should().Be(1);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public async Task Queue_ContinuesProcessing_AfterTransientError()
    {
        ProviderQueue queue = new(
            new()
            {
                Concurrent = 1,
                Interval = 10,
                Start = true,
            }
        );

        int callCount = 0;

        // First task throws
        try
        {
            await queue.Enqueue<string>(
                async () =>
                {
                    Interlocked.Increment(ref callCount);
                    await Task.Delay(1);
                    throw new InvalidOperationException("Transient failure");
                },
                "http://test/fail"
            );
        }
        catch (InvalidOperationException)
        {
            // Expected — Enqueue propagates via TaskCompletionSource
        }

        // Second task should still work (queue continues processing)
        string result = await queue.Enqueue<string>(
            async () =>
            {
                Interlocked.Increment(ref callCount);
                await Task.Delay(1);
                return "success";
            },
            "http://test/ok"
        );

        result.Should().Be("success");
        callCount.Should().Be(2);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public async Task Queue_PropagatesFailure_ToCaller()
    {
        ProviderQueue queue = new(
            new()
            {
                Concurrent = 1,
                Interval = 10,
                Start = true,
            }
        );

        InvalidOperationException thrownException = new("Test error for rejection");
        Exception? caught = null;

        // Failures surface to the caller via the per-task TaskCompletionSource
        // (the old Reject event was removed as dead code).
        try
        {
            await queue.Enqueue<string>(
                async () =>
                {
                    await Task.Delay(1);
                    throw thrownException;
                },
                "http://test/reject"
            );
        }
        catch (InvalidOperationException ex)
        {
            caught = ex;
        }

        caught.Should().NotBeNull();
        caught!.Message.Should().Be("Test error for rejection");
    }

    [Fact]
    [Trait("Category", "Unit")]
    public async Task Queue_ProcessesMultipleTasks_InOrder()
    {
        ProviderQueue queue = new(
            new()
            {
                Concurrent = 1,
                Interval = 10,
                Start = true,
            }
        );

        List<int> executionOrder = [];

        int result1 = await queue.Enqueue(
            async () =>
            {
                await Task.Delay(1);
                lock (executionOrder)
                    executionOrder.Add(1);
                return 1;
            },
            "http://test/1"
        );

        int result2 = await queue.Enqueue(
            async () =>
            {
                await Task.Delay(1);
                lock (executionOrder)
                    executionOrder.Add(2);
                return 2;
            },
            "http://test/2"
        );

        result1.Should().Be(1);
        result2.Should().Be(2);
        executionOrder.Should().ContainInOrder([1, 2]);
    }

    // Live 2026-10-11: a StartQueue that raced the runner's drain left the
    // queue Running with no runner, so every later Enqueue waited forever.
    // Bursts of concurrent Enqueue calls on an idle queue hit that gap.
    [Fact]
    public async Task Enqueue_ConcurrentBurstsOnIdleQueue_NeverStrandsATask()
    {
        ProviderQueue queue = new(new() { Concurrent = 50, Interval = 0 });
        Stopwatch budget = Stopwatch.StartNew();
        int burst = 0;

        while (budget.Elapsed < TimeSpan.FromSeconds(10))
        {
            Task<int>[] callers = Enumerable
                .Range(0, 12)
                .Select(_ =>
                    Task.Factory.StartNew(
                            () => queue.Enqueue(() => Task.FromResult(1), "burst"),
                            TaskCreationOptions.LongRunning
                        )
                        .Unwrap()
                )
                .ToArray();
            Task all = Task.WhenAll(callers);

            Task finished = await Task.WhenAny(all, Task.Delay(TestDeadlines.SafetyNet));

            finished
                .Should()
                .BeSameAs(
                    all,
                    $"burst {burst} stranded {callers.Count(caller => !caller.IsCompleted)} of 12 callers"
                );
            burst++;
        }
    }

    public static TheoryData<Exception> UnreachableProviderFailures =>
        new()
        {
            new TaskCanceledException("timeout", new TimeoutException()),
            new HttpRequestException(
                HttpRequestError.ConnectionError,
                "connection attempt failed",
                new System.Net.Sockets.SocketException(10060)
            ),
            new HttpRequestException(
                HttpRequestError.NameResolutionError,
                "no such host",
                new System.Net.Sockets.SocketException(11001)
            ),
        };

    [Theory]
    [MemberData(nameof(UnreachableProviderFailures))]
    public async Task Queue_ProviderUnreachable_RaisesToTheCallerWithoutAUrlFailedLogLine(
        Exception failure
    )
    {
        string url = $"unreachable-{Guid.NewGuid():N}";
        List<LogEntry> logged = [];
        void Capture(LogEntry entry)
        {
            lock (logged)
                logged.Add(entry);
        }

        Logger.LogEmitted += Capture;
        try
        {
            ProviderQueue queue = new(new() { Concurrent = 1, Interval = 1 });

            Exception raised = await Assert.ThrowsAnyAsync<Exception>(() =>
                queue.Enqueue<int>(() => throw failure, url)
            );

            raised.Should().BeSameAs(failure);
        }
        finally
        {
            Logger.LogEmitted -= Capture;
        }

        lock (logged)
            logged.Where(entry => entry.Message.Contains(url)).Should().BeEmpty();
    }

    [Fact]
    public async Task Queue_UnexpectedFailure_StillLogsTheUrl()
    {
        string url = $"broken-{Guid.NewGuid():N}";
        List<LogEntry> logged = [];
        void Capture(LogEntry entry)
        {
            lock (logged)
                logged.Add(entry);
        }

        Logger.LogEmitted += Capture;
        try
        {
            ProviderQueue queue = new(new() { Concurrent = 1, Interval = 1 });

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                queue.Enqueue<int>(() => throw new InvalidOperationException("boom"), url)
            );
        }
        finally
        {
            Logger.LogEmitted -= Capture;
        }

        lock (logged)
            logged.Should().ContainSingle(entry => entry.Message.Contains(url));
    }

    [Fact]
    public async Task Queue_UnexpectedFailure_LogsTheUrlBeforeTheCallerSeesTheFailure()
    {
        string url = $"ordered-{Guid.NewGuid():N}";
        using ManualResetEventSlim callAssigned = new();
        Task<int>? call = null;
        bool? callerSawTheFailureFirst = null;
        void Capture(LogEntry entry)
        {
            if (entry.Message.Contains(url))
                callerSawTheFailureFirst = call!.IsCompleted;
        }

        Logger.LogEmitted += Capture;
        try
        {
            ProviderQueue queue = new(new() { Concurrent = 1, Interval = 1 });

            // Off the xunit context the caller resumes inline on the queue thread,
            // so the order of "log" and "fail the caller" is the same on every run.
            await Task.Run(async () =>
            {
                call = queue.Enqueue<int>(
                    () =>
                    {
                        callAssigned.Wait(TimeSpan.FromSeconds(10));
                        throw new InvalidOperationException("boom");
                    },
                    url
                );
                callAssigned.Set();
                await Assert.ThrowsAsync<InvalidOperationException>(() => call);
            });
        }
        finally
        {
            Logger.LogEmitted -= Capture;
        }

        callerSawTheFailureFirst.Should().BeFalse();
    }

    private sealed class StubHandler(Func<HttpResponseMessage> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(send());
    }
}
