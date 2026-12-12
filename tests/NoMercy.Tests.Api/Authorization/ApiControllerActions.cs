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

using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using NoMercy.Api.Controllers;

namespace NoMercy.Tests.Api.Authorization;

/// <summary>One routed action of a NoMercy.Api controller, named "Folder.Controller.Action" below the Controllers namespace.</summary>
public sealed record ApiControllerAction(Type Controller, MethodInfo Method)
{
    public string Name => $"{ApiControllerActions.SiteName(Controller)}.{Method.Name}";

    public bool IsAnonymous =>
        Method.IsDefined(typeof(AllowAnonymousAttribute), true)
        || Controller.IsDefined(typeof(AllowAnonymousAttribute), true);

    public bool HasAuthorize =>
        Method.IsDefined(typeof(AuthorizeAttribute), true)
        || Controller.IsDefined(typeof(AuthorizeAttribute), true);

    public IReadOnlyList<string> Policies =>
        Controller
            .GetCustomAttributes<AuthorizeAttribute>(true)
            .Concat(Method.GetCustomAttributes<AuthorizeAttribute>(true))
            .Select(attribute => attribute.Policy)
            .OfType<string>()
            .ToList();
}

/// <summary>One [Authorize(Policy = ...)] attribute use: on a controller class, or on one action.</summary>
public sealed record ApiPolicySite(string Name, string Policy);

public static class ApiControllerActions
{
    private const string ControllersNamespace = "NoMercy.Api.Controllers.";

    public static string SiteName(Type controller)
    {
        string fullName = controller.FullName!;
        if (fullName.StartsWith(ControllersNamespace, StringComparison.Ordinal))
            return fullName[ControllersNamespace.Length..];

        return fullName;
    }

    public static IReadOnlyList<ApiControllerAction> All { get; } =
        ControllerTypes()
            .SelectMany(controller =>
                ActionsOf(controller).Select(method => new ApiControllerAction(controller, method))
            )
            .ToList();

    public static IReadOnlyList<ApiPolicySite> PolicySites { get; } =
        ControllerTypes().SelectMany(SitesOf).DistinctBy(site => site.Name).ToList();

    private static IEnumerable<Type> ControllerTypes() =>
        typeof(BaseController)
            .Assembly.GetTypes()
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type));

    private static IEnumerable<MethodInfo> ActionsOf(Type controller) =>
        controller
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method =>
                !method.IsDefined(typeof(NonActionAttribute), true) && IsRouted(method)
            );

    private static bool IsRouted(MethodInfo method) =>
        method
            .GetCustomAttributes(true)
            .Any(attribute => attribute is IActionHttpMethodProvider or IRouteTemplateProvider);

    private static IEnumerable<ApiPolicySite> SitesOf(Type controller)
    {
        foreach (
            AuthorizeAttribute attribute in controller.GetCustomAttributes<AuthorizeAttribute>(
                false
            )
        )
            if (attribute.Policy is not null)
                yield return new(SiteName(controller), attribute.Policy);

        foreach (MethodInfo method in ActionsOf(controller))
        foreach (
            AuthorizeAttribute attribute in method.GetCustomAttributes<AuthorizeAttribute>(false)
        )
            if (attribute.Policy is not null)
                yield return new($"{SiteName(controller)}.{method.Name}", attribute.Policy);
    }
}
