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
using System.Runtime.Loader;
using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.PluginSdk;

public class PluginLoadContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _resolver;
    private readonly string _pluginDir;
    private readonly string _pluginName;
    private readonly IReadOnlySet<string> _sharedAssemblies;

    // Full paths this context may load; null (tests only) means no list. The
    // scan and the hash check decide the list, the context only obeys it.
    private readonly HashSet<string>? _allowedFiles;

    // Named after the assembly it was built for, because a nameless context is
    // unidentifiable: every one of them reads as null in a memory dump and in
    // AssemblyLoadContext.All, so a context that outlives its plugin cannot be
    // told from any other. The path carries the shadow copy's id, so the name
    // is unique per load as well as per plugin.
    public PluginLoadContext(
        string pluginPath,
        IReadOnlySet<string>? sharedAssemblies = null,
        IReadOnlyCollection<string>? allowedFiles = null
    )
        : base(name: pluginPath, isCollectible: true)
    {
        _resolver = new(pluginPath);
        _pluginDir =
            Path.GetDirectoryName(pluginPath)
            ?? throw new InvalidOperationException("Plugin directory could not be determined.");
        _pluginName = Path.GetFileNameWithoutExtension(pluginPath);

        _sharedAssemblies = sharedAssemblies ?? PluginHostOptions.DefaultSharedAssemblies;
        _allowedFiles = allowedFiles?.Select(Path.GetFullPath).ToHashSet(PathComparer);
    }

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() switch
        {
            true => StringComparer.OrdinalIgnoreCase,
            false => StringComparer.Ordinal,
        };

    private bool IsAllowed(string path) =>
        _allowedFiles is null || _allowedFiles.Contains(Path.GetFullPath(path));

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        // Shared assemblies → the host's own copy, by name. Returning null here
        // used to mean "let the default context's own resolution handle it", but
        // that resolution still matches by full AssemblyName including version —
        // so a plugin built against a newer host release than this one is
        // running (e.g. its manifest names NoMercy.PluginSdk.Abstractions 0.1.472
        // while this process loaded 0.1.404) failed to load at all, even though
        // the plugin declared itself ABI-compatible. A shared name is a promise
        // the plugin runs against whatever the host already has loaded, not a
        // specific build of it, so resolve it explicitly against the assemblies
        // already loaded into the default context and ignore the version the
        // plugin asked for.
        if (assemblyName.Name is not null && _sharedAssemblies.Contains(assemblyName.Name))
        {
            Assembly? alreadyLoaded = Default.Assemblies.FirstOrDefault(loaded =>
                string.Equals(loaded.GetName().Name, assemblyName.Name, StringComparison.Ordinal)
            );
            if (alreadyLoaded is not null)
                return alreadyLoaded;

            // Nothing in the host has needed this shared assembly yet, so it
            // isn't in Default.Assemblies to find. Load it into the default
            // context by its bare name (ignoring the plugin's requested
            // version, same promise as the already-loaded branch above) so
            // the host ends up with exactly one copy regardless of which
            // caller — host or plugin — happens to touch it first.
            return Default.LoadFromAssemblyName(new(assemblyName.Name));
        }

        // Framework assemblies → host resolves
        if (
            assemblyName.Name is not null
            && (
                assemblyName.Name.StartsWith("System.", StringComparison.Ordinal)
                || assemblyName.Name == "System.Private.CoreLib"
            )
        )
        {
            return null;
        }

        // Thrown, never null: null hands the request to the default context,
        // which holds the host's real copy. Every NoMercy.* name outside the
        // shared set counts, so a new server project needs no list entry. A
        // NoMercy.Plugin.* name is the plugin's own code, loaded from its folder.
        if (
            assemblyName.Name?.StartsWith("NoMercy.", StringComparison.OrdinalIgnoreCase) == true
            && !assemblyName.Name.StartsWith(
                PluginHostOptions.PluginAssemblyPrefix,
                StringComparison.OrdinalIgnoreCase
            )
        )
            throw new PluginRefusedException(
                ServerAssemblyFromPlugin(_pluginName, assemblyName.Name)
            );

        // Resolver first
        string? resolved = _resolver.ResolveAssemblyToPath(assemblyName);
        if (resolved is not null)
            return IsAllowed(resolved) switch
            {
                true => LoadFromAssemblyPath(resolved),
                false => null,
            };

        // Fallback: plugin directory
        string candidate = Path.Combine(_pluginDir, assemblyName.Name + ".dll");
        if (File.Exists(candidate) && IsAllowed(candidate))
            return LoadFromAssemblyPath(candidate);

        return null;
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        string? libraryPath = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        if (libraryPath is not null && IsAllowed(libraryPath))
        {
            return LoadUnmanagedDllFromPath(libraryPath);
        }

        return IntPtr.Zero;
    }

    internal static PluginRefusal ServerAssemblyFromPlugin(string plugin, string assembly) =>
        new(
            PluginRefusalCode.ServerAssemblyFromPlugin,
            plugin,
            $"Plugin tried to load server assembly '{assembly}'. Server assemblies are never loaded from a plugin.",
            "A plugin that carries its own copy of a server assembly runs server code outside every guard the host has, and its types are not the host's types.",
            "Remove every NoMercy.* assembly from the plugin package; reference only the NoMercy.PluginSdk packages, which the server provides at run time.",
            PluginRefusalSeverity.Blocked
        );
}
