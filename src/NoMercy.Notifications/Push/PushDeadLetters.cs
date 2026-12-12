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

namespace NoMercy.Notifications.Push;

/// <summary>How many lost pushes are kept, and how long one stays worth sending.</summary>
public sealed record PushDeadLetterSettings(int Capacity, TimeSpan MaxAge)
{
    public static PushDeadLetterSettings Default { get; } = new(64, TimeSpan.FromMinutes(10));
}

/// <summary>A push the relay never took. The access token is not kept; the redrive brings a fresh one.</summary>
public sealed record PushDeadLetter(
    string Channel,
    PushPayload Payload,
    string? Audience,
    DateTime FirstFailedAtUtc
);

/// <summary>
/// Holds pushes the relay never took, in memory only, so the next successful send
/// can deliver them. Bounded and age-limited: a server offline for an hour must
/// not wake up with an hour of stale notifications.
/// </summary>
public sealed class PushDeadLetters(
    PushDeadLetterSettings? settings = null,
    TimeProvider? clock = null
)
{
    private readonly PushDeadLetterSettings _settings = settings ?? PushDeadLetterSettings.Default;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Queue<PushDeadLetter> _letters = new();

    public int Count
    {
        get
        {
            lock (_letters)
                return _letters.Count;
        }
    }

    public DateTime UtcNow => _clock.GetUtcNow().UtcDateTime;

    public void Add(PushDeadLetter letter)
    {
        lock (_letters)
        {
            _letters.Enqueue(letter);
            while (_letters.Count > _settings.Capacity)
                _letters.Dequeue();
        }
    }

    /// <summary>Removes every letter and returns the ones still young enough to send.</summary>
    public List<PushDeadLetter> TakeLive()
    {
        DateTime oldestAllowed = UtcNow - _settings.MaxAge;
        lock (_letters)
        {
            List<PushDeadLetter> live =
            [
                .. _letters.Where(letter => letter.FirstFailedAtUtc >= oldestAllowed),
            ];
            _letters.Clear();
            return live;
        }
    }
}
