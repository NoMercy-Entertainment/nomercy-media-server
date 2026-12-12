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

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NoMercy.Api.DTOs.Common;
using NoMercy.Authorization;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Access;
using NoMercy.PluginSdk.Lan;
using NoMercy.PluginSdk.Mvc;

namespace NoMercy.Api.Plugins;

/// <summary>
/// The one place a plugin's REST surface is allowed or refused.
/// <para>
/// Detaching the application part on disable already removes the routes, but
/// the descriptor cache is refreshed asynchronously and a request in flight can
/// still land on a stale descriptor. This check runs per request against
/// current state, so the window is closed rather than narrowed.
/// </para>
/// <para>
/// A plugin that is not installed, not running, or serves no REST is a 404:
/// whether a plugin is here is not something to let a caller probe for. A
/// plugin that is here and is not shared with this account is a 403 carrying
/// the same refusal its page gives, because the caller already knows it exists
/// from the listing and a bare 404 would send them looking for a bug.
/// </para>
/// </summary>
public class PluginControllerCapabilityFilter(
    IPluginManager pluginManager,
    IPluginAccessResolver accessResolver,
    IMediaAuthorizationPolicy policy
) : IAsyncActionFilter
{
    public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.Controller is not PluginControllerBase)
            return next();

        if (!Ulid.TryParse(context.RouteData.Values["pluginId"]?.ToString(), out Ulid pluginId))
        {
            context.Result = new NotFoundResult();
            return Task.CompletedTask;
        }

        PluginInfo? info = pluginManager.GetPluginInfo(pluginId);

        if (info is null || info.Status != PluginStatus.Active || info.Capabilities?.Rest != true)
        {
            context.Result = new NotFoundResult();
            return Task.CompletedTask;
        }

        // The action's own attribute is listed after its controller's.
        PluginRequiresAttribute? requires = context
            .ActionDescriptor.EndpointMetadata.OfType<PluginRequiresAttribute>()
            .LastOrDefault();
        bool ownerOnly = requires?.Access == PluginRouteAccess.Owner;

        // A LAN device has no account either. The LAN route already checked
        // its network, its credential and that this route is one the manifest
        // names for devices; it is admitted to this plugin and no other.
        if (context.HttpContext.Features.Get<PluginLanDispatch>() is { } lan)
        {
            if (lan.PluginId != pluginId)
            {
                context.Result = new NotFoundResult();
                return Task.CompletedTask;
            }

            return ownerOnly switch
            {
                true => Refuse(context, pluginId),
                false => next(),
            };
        }

        // A surface the manifest declares open has no account to resolve
        // access for. Only an owner-only action asks who is calling.
        if (info.Capabilities.RestAnonymous)
        {
            return (
                ownerOnly
                && !policy.Holds(context.HttpContext.User, MediaPermissionKeys.PluginsManage)
            ) switch
            {
                true => Refuse(context, pluginId),
                false => next(),
            };
        }

        PluginAccess granted = accessResolver.Resolve(pluginId, context.HttpContext.User.UserId());

        if (granted == PluginAccess.None)
            return Refuse(context, pluginId);

        PluginCaller caller = PluginCallers.For(
            context.HttpContext.User,
            granted,
            context.HttpContext.Request.Headers.AcceptLanguage.ToString(),
            context.HttpContext.Request.Query["surface"].ToString(),
            accessResolver
        );

        if (requires is not null && !caller.Admits(requires.Access))
            return Refuse(context, pluginId);

        context.HttpContext.Items[PluginControllerBase.CallerItemKey] = caller;

        return next();
    }

    private static Task Refuse(ActionExecutingContext context, Ulid pluginId)
    {
        context.Result = new ObjectResult(
            new DataResponseDto<PluginRefusal> { Data = PluginAccessRefusal.For(pluginId) }
        )
        {
            StatusCode = StatusCodes.Status403Forbidden,
        };

        return Task.CompletedTask;
    }
}
