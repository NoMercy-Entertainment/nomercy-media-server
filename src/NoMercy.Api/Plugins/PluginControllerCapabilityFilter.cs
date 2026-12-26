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
            return NotFound(context);

        PluginInfo? info = pluginManager.GetPluginInfo(pluginId);

        if (info is null || info.Status != PluginStatus.Active || info.Capabilities?.Rest != true)
            return NotFound(context);

        // The action's own attribute is listed after its controller's.
        PluginRequiresAttribute? requires = context
            .ActionDescriptor.EndpointMetadata.OfType<PluginRequiresAttribute>()
            .LastOrDefault();

        if (context.HttpContext.Features.Get<PluginLanDispatch>() is { } lan)
            return AdmitLan(context, next, lan, pluginId, requires);

        if (info.Capabilities.RestAnonymous)
            return AdmitAnonymous(context, next, pluginId, requires);

        return AdmitAccount(context, next, pluginId, requires);
    }

    // A LAN device has no account either. The LAN route already checked
    // its network, its credential and that this route is one the manifest
    // names for devices; it is admitted to this plugin and no other.
    private static Task AdmitLan(
        ActionExecutingContext context,
        ActionExecutionDelegate next,
        PluginLanDispatch lan,
        Ulid pluginId,
        PluginRequiresAttribute? requires
    )
    {
        if (lan.PluginId != pluginId)
            return NotFound(context);

        return RefuseWhen(IsOwnerOnly(requires), context, next, pluginId);
    }

    // A surface the manifest declares open has no account to resolve
    // access for. Only an owner-only action asks who is calling.
    private Task AdmitAnonymous(
        ActionExecutingContext context,
        ActionExecutionDelegate next,
        Ulid pluginId,
        PluginRequiresAttribute? requires
    ) =>
        RefuseWhen(
            IsOwnerOnly(requires)
                && !policy.Holds(context.HttpContext.User, MediaPermissionKeys.PluginsManage),
            context,
            next,
            pluginId
        );

    private Task AdmitAccount(
        ActionExecutingContext context,
        ActionExecutionDelegate next,
        Ulid pluginId,
        PluginRequiresAttribute? requires
    )
    {
        PluginAccess granted = accessResolver.Resolve(pluginId, context.HttpContext.User.UserId());

        if (granted == PluginAccess.None)
            return Refuse(context, PluginAccessRefusal.For(pluginId));

        PluginCaller caller = CallerFor(context.HttpContext, granted);

        if (requires is not null && !caller.Admits(requires.Access))
            return Refuse(context, PluginAccessRefusal.OwnerOnly(pluginId));

        context.HttpContext.Items[PluginControllerBase.CallerItemKey] = caller;

        return next();
    }

    private PluginCaller CallerFor(HttpContext http, PluginAccess granted) =>
        PluginCallers.For(
            http.User,
            granted,
            http.Request.Headers.AcceptLanguage.ToString(),
            http.Request.Query["surface"].ToString(),
            accessResolver
        );

    private static bool IsOwnerOnly(PluginRequiresAttribute? requires) =>
        requires?.Access == PluginRouteAccess.Owner;

    private static Task RefuseWhen(
        bool refuse,
        ActionExecutingContext context,
        ActionExecutionDelegate next,
        Ulid pluginId
    ) =>
        refuse switch
        {
            true => Refuse(context, PluginAccessRefusal.OwnerOnly(pluginId)),
            false => next(),
        };

    private static Task NotFound(ActionExecutingContext context)
    {
        context.Result = new NotFoundResult();

        return Task.CompletedTask;
    }

    private static Task Refuse(ActionExecutingContext context, PluginRefusal refusal)
    {
        context.Result = new ObjectResult(new DataResponseDto<PluginRefusal> { Data = refusal })
        {
            StatusCode = StatusCodes.Status403Forbidden,
        };

        return Task.CompletedTask;
    }
}
