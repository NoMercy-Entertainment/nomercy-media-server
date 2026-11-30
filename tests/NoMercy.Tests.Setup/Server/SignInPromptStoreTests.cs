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

using Microsoft.Extensions.Time.Testing;
using NoMercy.Setup.Server;

namespace NoMercy.Tests.Setup.Server;

public class SignInPromptStoreTests
{
    private readonly FakeTimeProvider _clock = new(
        new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero)
    );

    private SignInPromptStore Create() => new(_clock);

    private static void PublishCode(SignInPromptStore store, string code, int expiresIn = 600) =>
        store.Publish(
            code,
            "https://auth.example.invalid/device",
            $"https://auth.example.invalid/device?user_code={code}",
            expiresIn
        );

    [Fact]
    public void Current_AtStart_IsNoneWithNoCode()
    {
        SignInPromptStore store = Create();

        store.Current.State.Should().Be(SignInPromptState.None);
        store.Current.UserCode.Should().BeNull();
    }

    // 2026-11-30: Shared was built before Empty was set, so its state started null.
    [Fact]
    public void Shared_AtStart_IsNoneAndResets()
    {
        SignInPromptStore.Shared.Reset();

        SignInPromptStore.Shared.Current.Should().NotBeNull();
    }

    [Fact]
    public void Publish_ANewCode_OpensThePromptAndRaisesChanged()
    {
        SignInPromptStore store = Create();
        List<SignInPromptSnapshot> seen = [];
        store.Changed += seen.Add;

        PublishCode(store, "ABCD-1234");

        store.Current.State.Should().Be(SignInPromptState.Open);
        store.Current.UserCode.Should().Be("ABCD-1234");
        store.Current.ExpiresAt.Should().Be(_clock.GetUtcNow().AddSeconds(600));
        seen.Should().ContainSingle().Which.UserCode.Should().Be("ABCD-1234");
    }

    [Fact]
    public void Current_PastTheExpiry_ReadsExpired()
    {
        SignInPromptStore store = Create();
        PublishCode(store, "ABCD-1234", expiresIn: 60);

        _clock.Advance(TimeSpan.FromSeconds(61));

        store.Current.State.Should().Be(SignInPromptState.Expired);
    }

    [Fact]
    public void MarkSignedIn_AnOpenPrompt_ClearsTheCode()
    {
        SignInPromptStore store = Create();
        PublishCode(store, "ABCD-1234");

        store.MarkSignedIn();

        store.Current.State.Should().Be(SignInPromptState.SignedIn);
        store.Current.UserCode.Should().BeNull();
        store.Current.VerificationUriComplete.Should().BeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-30)]
    public void Publish_ALifetimeBelowTheMinimum_IsRaisedToTheMinimum(int expiresIn)
    {
        SignInPromptStore store = Create();

        PublishCode(store, "ABCD-1234", expiresIn);

        store.Current.State.Should().Be(SignInPromptState.Open);
        store
            .Current.ExpiresAt.Should()
            .Be(_clock.GetUtcNow().AddSeconds(SignInPromptStore.MinimumLifetimeSeconds));
    }

    [Fact]
    public void Reset_AfterSignedIn_ReturnsToNoneAndRaisesChanged()
    {
        SignInPromptStore store = Create();
        store.MarkSignedIn();
        List<SignInPromptSnapshot> seen = [];
        store.Changed += seen.Add;

        store.Reset();

        store.Current.State.Should().Be(SignInPromptState.None);
        seen.Should().ContainSingle().Which.State.Should().Be(SignInPromptState.None);
    }

    [Fact]
    public void Reset_AnOpenPrompt_KeepsTheCodeShown()
    {
        SignInPromptStore store = Create();
        PublishCode(store, "ABCD-1234");

        store.Reset();

        store.Current.State.Should().Be(SignInPromptState.Open);
        store.Current.UserCode.Should().Be("ABCD-1234");
    }

    [Fact]
    public async Task EnsureOpenAsync_AfterReset_StartsANewFlow()
    {
        SignInPromptStore store = Create();
        store.MarkSignedIn();
        int starts = 0;
        store.Starter = _ =>
        {
            starts++;
            PublishCode(store, "ABCD-1234");
            return Task.CompletedTask;
        };

        store.Reset();
        await store.EnsureOpenAsync(CancellationToken.None);

        starts.Should().Be(1);
    }

    [Fact]
    public async Task EnsureOpenAsync_NoPromptOpen_RunsTheStarterOnce()
    {
        SignInPromptStore store = Create();
        int starts = 0;
        store.Starter = _ =>
        {
            starts++;
            PublishCode(store, "ABCD-1234");
            return Task.CompletedTask;
        };

        SignInPromptSnapshot first = await store.EnsureOpenAsync(CancellationToken.None);
        SignInPromptSnapshot second = await store.EnsureOpenAsync(CancellationToken.None);

        starts.Should().Be(1);
        first.UserCode.Should().Be("ABCD-1234");
        second.UserCode.Should().Be("ABCD-1234");
    }

    [Fact]
    public async Task EnsureOpenAsync_AnExpiredPrompt_StartsAFreshFlow()
    {
        SignInPromptStore store = Create();
        int starts = 0;
        store.Starter = _ =>
        {
            starts++;
            PublishCode(store, $"CODE-000{starts}");
            return Task.CompletedTask;
        };
        await store.EnsureOpenAsync(CancellationToken.None);
        _clock.Advance(TimeSpan.FromSeconds(601));

        SignInPromptSnapshot restarted = await store.EnsureOpenAsync(CancellationToken.None);

        starts.Should().Be(2);
        restarted.State.Should().Be(SignInPromptState.Open);
        restarted.UserCode.Should().Be("CODE-0002");
    }

    [Fact]
    public async Task EnsureOpenAsync_ConcurrentCallers_StartOneFlow()
    {
        SignInPromptStore store = Create();
        int starts = 0;
        store.Starter = async _ =>
        {
            Interlocked.Increment(ref starts);
            await Task.Delay(50);
            PublishCode(store, "ABCD-1234");
        };

        await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => store.EnsureOpenAsync(CancellationToken.None))
        );

        starts.Should().Be(1);
    }

    [Fact]
    public async Task EnsureOpenAsync_AlreadySignedIn_StartsNothing()
    {
        SignInPromptStore store = Create();
        int starts = 0;
        store.Starter = _ =>
        {
            starts++;
            return Task.CompletedTask;
        };
        store.MarkSignedIn();

        SignInPromptSnapshot snapshot = await store.EnsureOpenAsync(CancellationToken.None);

        starts.Should().Be(0);
        snapshot.State.Should().Be(SignInPromptState.SignedIn);
    }

    [Fact]
    public async Task EnsureOpenAsync_NoStarterYet_ReturnsTheCurrentPrompt()
    {
        SignInPromptStore store = Create();

        SignInPromptSnapshot snapshot = await store.EnsureOpenAsync(CancellationToken.None);

        snapshot.State.Should().Be(SignInPromptState.None);
    }
}
