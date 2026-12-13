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
using Microsoft.AspNetCore.SignalR;
using NoMercy.Networking;
using NoMercy.Realtime;
using NoMercy.Service.Authorization;

namespace NoMercy.Tests.Api.Authorization;

/// <summary>One method a client can call on a SignalR hub, named "Hub.Method". Lifecycle overrides of <see cref="Hub"/> are no door.</summary>
public sealed record HubDoor(Type HubType, MethodInfo Method)
{
    public string Name => $"{HubType.Name}.{Method.Name}";

    public IReadOnlyList<string> Policies =>
        HubType
            .GetCustomAttributes<AuthorizeAttribute>(true)
            .Concat(Method.GetCustomAttributes<AuthorizeAttribute>(true))
            .Select(attribute => attribute.Policy)
            .OfType<string>()
            .ToList();
}

public static class HubDoors
{
    public static IReadOnlyList<HubDoor> All { get; } = DoorsOf(HubTypes());

    public static IReadOnlyList<HubDoor> DoorsOf(IEnumerable<Type> hubTypes) =>
        hubTypes
            .SelectMany(hub =>
                hub.GetMethods(
                        BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly
                    )
                    .Where(IsCallableByAClient)
                    .Select(method => new HubDoor(hub, method))
            )
            .ToList();

    private static bool IsCallableByAClient(MethodInfo method) =>
        !method.IsSpecialName && method.GetBaseDefinition().DeclaringType != typeof(Hub);

    private static IEnumerable<Type> HubTypes() =>
        NoMercyAssemblies()
            .SelectMany(TypesOf)
            .Where(type =>
                type.IsClass && type != typeof(Hub) && typeof(Hub).IsAssignableFrom(type)
            );

    private static IEnumerable<Type> TypesOf(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.OfType<Type>();
        }
    }

    private static IEnumerable<Assembly> NoMercyAssemblies()
    {
        Dictionary<string, Assembly> found = [];
        Queue<Assembly> pending = new([
            typeof(ConnectionHub).Assembly,
            typeof(RealtimeHub).Assembly,
            typeof(MediaPermissionHandler).Assembly,
        ]);

        while (pending.TryDequeue(out Assembly? assembly))
        {
            if (!found.TryAdd(assembly.GetName().Name!, assembly))
                continue;

            foreach (AssemblyName reference in assembly.GetReferencedAssemblies())
                if (
                    reference.Name!.StartsWith("NoMercy.", StringComparison.Ordinal)
                    && TryLoad(reference) is { } loaded
                )
                    pending.Enqueue(loaded);
        }

        return found.Values;
    }

    private static Assembly? TryLoad(AssemblyName name)
    {
        try
        {
            return Assembly.Load(name);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }
}
