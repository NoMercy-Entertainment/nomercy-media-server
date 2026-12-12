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

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using NoMercy.Authorization;

namespace NoMercy.Service.Authorization;

/// <summary>A policy name that is a catalog key becomes a right check. Any other name uses the default provider.</summary>
public sealed class MediaPermissionPolicyProvider : IAuthorizationPolicyProvider
{
    private readonly DefaultAuthorizationPolicyProvider _fallback;
    private readonly Dictionary<string, AuthorizationPolicy> _rightPolicies;

    public MediaPermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    {
        _fallback = new(options);
        _rightPolicies = MediaPermissionCatalog.Keys.ToDictionary(key => key, BuildPolicy);
    }

    public Task<AuthorizationPolicy> GetDefaultPolicyAsync() => _fallback.GetDefaultPolicyAsync();

    public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() =>
        _fallback.GetFallbackPolicyAsync();

    public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (_rightPolicies.TryGetValue(policyName, out AuthorizationPolicy? policy))
            return Task.FromResult<AuthorizationPolicy?>(policy);

        return _fallback.GetPolicyAsync(policyName);
    }

    private static AuthorizationPolicy BuildPolicy(string key) =>
        new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new MediaPermissionRequirement(key))
            .Build();
}
