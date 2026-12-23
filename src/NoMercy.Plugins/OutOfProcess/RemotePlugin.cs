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

using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.PluginSdk.OutOfProcess;

/// <summary>
/// A plugin running somewhere else, as the registry holds it.
/// <para>
/// The registry, the dashboard and every screen ask an <see cref="IPlugin" />
/// for its name, id and version. A plugin in its own process is still one of
/// those here, so nothing above the loader has to know where the code runs.
/// </para>
/// <para>
/// The four describing members answer from the manifest rather than over the
/// channel. They are read while the dashboard lists plugins, including ones
/// whose process is stopped or crashed, and a round trip would make a stopped
/// plugin nameless on the very screen offering to start it.
/// </para>
/// </summary>
public sealed class RemotePlugin(PluginDescription description, Func<Task> stop) : IPlugin
{
    public string Name => description.Name;

    public string Description => description.Description;

    public Ulid Id => description.Id;

    public Version Version => description.Version;

    /// <summary>Nothing to do: the plugin runs before the server gets this object.</summary>
    public void Initialize(IPluginContext context) { }

    /// <summary>Stops the process: asked first, ended when it does not listen.</summary>
    public void Dispose() => stop().GetAwaiter().GetResult();
}

/// <summary>What the manifest says about a plugin, with no process needed to say it.</summary>
public sealed record PluginDescription(Ulid Id, string Name, string Description, Version Version);
