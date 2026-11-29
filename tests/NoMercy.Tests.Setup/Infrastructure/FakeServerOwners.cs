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

using NoMercy.Database.Models.Users;
using NoMercy.Setup.Auth;

namespace NoMercy.Tests.Setup.Infrastructure;

/// <summary>The owner lookup a test controls: no owner, given owners, or a failing lookup.</summary>
public sealed class FakeServerOwners : IUserProvisioningService
{
    private readonly Func<List<Guid>> _owners;

    private FakeServerOwners(Func<List<Guid>> owners) => _owners = owners;

    public static FakeServerOwners None() => new(() => []);

    public static FakeServerOwners Of(params Guid[] owners) => new(() => [.. owners]);

    public static FakeServerOwners Failing() =>
        new(() => throw new InvalidOperationException("owner lookup failed"));

    public Task ProvisionOwner(User user) => Task.CompletedTask;

    public Task<List<Guid>> GetOwnerIds() => Task.FromResult(_owners());

    public Task MakeSoleOwner(Guid userId, string? name, string? email) => Task.CompletedTask;
}
