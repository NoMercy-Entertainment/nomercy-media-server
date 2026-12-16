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

using NoMercy.Rune;

namespace NoMercy.Tests.Pages.Dashboard;

/// <summary>A change publisher that keeps what it was asked to send, so a test reads which change keys went out.</summary>
internal sealed class RecordingPublisher : IChangePublisher
{
    private readonly List<Change> _sent = [];

    public Task ToUser(string userId, Change change)
    {
        _sent.Add(change);
        return Task.CompletedTask;
    }

    public Task ToEveryone(Change change)
    {
        _sent.Add(change);
        return Task.CompletedTask;
    }

    /// <summary>True when a change of <typeparamref name="TKey"/> went out to anyone.</summary>
    public bool Sent<TKey>() => _sent.Any(change => change.Changed!.Contains(typeof(TKey).Name));

    /// <summary>How many changes went out in all.</summary>
    public int Count => _sent.Count;
}
