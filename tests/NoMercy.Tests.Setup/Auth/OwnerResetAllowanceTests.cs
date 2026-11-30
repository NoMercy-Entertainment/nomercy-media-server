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
using NoMercy.Setup.Auth;

namespace NoMercy.Tests.Setup.Auth;

[Trait("Category", "Unit")]
public sealed class OwnerResetAllowanceTests
{
    [Fact]
    public void TryConsume_NeverOpened_IsRefused()
    {
        OwnerResetAllowance allowance = new(new FakeTimeProvider());

        allowance.TryConsume().Should().BeFalse();
    }

    [Fact]
    public void TryConsume_AfterOpen_IsAllowedOnce()
    {
        OwnerResetAllowance allowance = new(new FakeTimeProvider());
        allowance.Open();

        bool first = allowance.TryConsume();
        bool second = allowance.TryConsume();

        first.Should().BeTrue();
        second.Should().BeFalse();
    }

    [Fact]
    public void Open_ReturnsTheEndOfTheWindow()
    {
        FakeTimeProvider time = new();
        OwnerResetAllowance allowance = new(time);

        DateTimeOffset expiresAt = allowance.Open();

        expiresAt.Should().Be(time.GetUtcNow() + OwnerResetAllowance.Window);
    }

    [Fact]
    public void TryConsume_AfterTheWindow_IsRefused()
    {
        FakeTimeProvider time = new();
        OwnerResetAllowance allowance = new(time);
        allowance.Open();

        time.Advance(OwnerResetAllowance.Window);

        allowance.TryConsume().Should().BeFalse();
    }

    [Fact]
    public async Task TryConsume_ManyAtOnce_OnlyOneIsAllowed()
    {
        OwnerResetAllowance allowance = new(new FakeTimeProvider());
        allowance.Open();
        using Barrier barrier = new(16);

        bool[] results = await Task.WhenAll(
            Enumerable
                .Range(0, 16)
                .Select(_ =>
                    Task.Run(() =>
                    {
                        barrier.SignalAndWait();
                        return allowance.TryConsume();
                    })
                )
        );

        results.Count(allowed => allowed).Should().Be(1);
    }
}
