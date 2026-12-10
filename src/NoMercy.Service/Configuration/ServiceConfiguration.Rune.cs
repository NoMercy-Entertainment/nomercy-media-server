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

using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Api.Components;
using NoMercy.Authorization;
using NoMercy.Rune;
using NoMercy.Rune.Engine;

namespace NoMercy.Service.Configuration;

public static partial class ServiceConfiguration
{
    // Rune pages (the home page) beside the existing endpoints; their filters touch only Rune answers.
    private static void ConfigureRune(IMvcBuilder mvc)
    {
        // A slot address is the engine's own; Swagger lists the page, not its slots.
        mvc.AddRune(options => options.DescribeSlots = false);
        mvc.Services.AddSingleton<IAccountPermissions, MediaAccountPermissions>();
        mvc.Services.AddSingleton<IChangePublisher, NoChangePublisher>();
        mvc.Services.AddSingleton<IPageTexts, ServerTexts>();
    }

    private sealed class MediaAccountPermissions(IMediaAuthorizationPolicy policy)
        : IAccountPermissions
    {
        public IReadOnlySet<Permission> For(ClaimsPrincipal user)
        {
            HashSet<Permission> permissions = [];

            if (policy.IsOwner(user))
                permissions.Add(Permission.Owner);
            if (policy.IsModerator(user))
                permissions.Add(Permission.Moderator);
            if (policy.IsAllowed(user))
                permissions.Add(Permission.MediaAccess);

            return permissions;
        }
    }

    // The home page has no write action yet, so no change goes out; the hub bridge comes with the first one.
    private sealed class NoChangePublisher : IChangePublisher
    {
        public Task ToUser(Guid userId, Change change) => Task.CompletedTask;

        public Task ToEveryone(Change change) => Task.CompletedTask;
    }
}
