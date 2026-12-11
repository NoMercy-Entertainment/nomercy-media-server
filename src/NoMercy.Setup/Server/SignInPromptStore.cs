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

namespace NoMercy.Setup.Server;

public enum SignInPromptState
{
    None,
    Open,
    Expired,
    SignedIn,
}

/// <summary>The device-code prompt as a local viewer may show it. Never holds a token.</summary>
public sealed record SignInPromptSnapshot(
    SignInPromptState State,
    string? UserCode,
    string? VerificationUri,
    string? VerificationUriComplete,
    DateTimeOffset? ExpiresAt
);

/// <summary>
/// The one open device-code prompt of this process. Every device-code start
/// publishes here, so a local viewer sees the code whichever flow minted it.
/// Static and pre-DI like BootProgress: the process keeps one instance across
/// host rebuilds, and the DI singleton returns it.
/// </summary>
public sealed class SignInPromptStore
{
    /// <summary>The shortest time a published code stays open, whatever the server reports.</summary>
    public const int MinimumLifetimeSeconds = 60;

    // Empty must be set before Shared: static fields start in source order.
    private static readonly SignInPromptSnapshot Empty = new(
        SignInPromptState.None,
        null,
        null,
        null,
        null
    );

    public static SignInPromptStore Shared { get; } = new();

    private readonly object _lock = new();
    private readonly TimeProvider _clock;
    private readonly SemaphoreSlim _starting = new(1, 1);
    private SignInPromptSnapshot _stored = Empty;

    public SignInPromptStore(TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
    }

    public event Action<SignInPromptSnapshot>? Changed;

    /// <summary>Starts a device-code flow that publishes its code here. Set by the setup host.</summary>
    public Func<CancellationToken, Task>? Starter { get; set; }

    public SignInPromptSnapshot Current
    {
        get
        {
            lock (_lock)
                return Resolve(_stored);
        }
    }

    public void Publish(
        string userCode,
        string verificationUri,
        string verificationUriComplete,
        int expiresInSeconds
    ) =>
        Replace(
            new(
                SignInPromptState.Open,
                userCode,
                verificationUri,
                verificationUriComplete,
                _clock.GetUtcNow().AddSeconds(Math.Max(expiresInSeconds, MinimumLifetimeSeconds))
            )
        );

    public void MarkSignedIn() => Replace(new(SignInPromptState.SignedIn, null, null, null, null));

    /// <summary>The server lost its sign-in: forget a finished prompt so the next request starts a flow.</summary>
    public void Reset()
    {
        lock (_lock)
        {
            if (_stored.State != SignInPromptState.SignedIn)
                return;
            _stored = Empty;
        }

        Changed?.Invoke(Empty);
    }

    public async Task<SignInPromptSnapshot> EnsureOpenAsync(CancellationToken cancellationToken)
    {
        if (!NeedsFlow(Current) || Starter is null)
            return Current;

        await _starting.WaitAsync(cancellationToken);
        try
        {
            if (NeedsFlow(Current) && Starter is { } starter)
                await starter(cancellationToken);
        }
        finally
        {
            _starting.Release();
        }

        return Current;
    }

    private static bool NeedsFlow(SignInPromptSnapshot snapshot) =>
        snapshot.State is SignInPromptState.None or SignInPromptState.Expired;

    private SignInPromptSnapshot Resolve(SignInPromptSnapshot stored) =>
        (stored.State == SignInPromptState.Open && stored.ExpiresAt <= _clock.GetUtcNow()) switch
        {
            true => stored with { State = SignInPromptState.Expired },
            false => stored,
        };

    private void Replace(SignInPromptSnapshot next)
    {
        lock (_lock)
            _stored = next;

        Changed?.Invoke(next);
    }
}
