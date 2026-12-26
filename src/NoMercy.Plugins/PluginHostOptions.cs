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

namespace NoMercy.PluginSdk;

/// <summary>
/// Host-side options for plugin assembly loading. <see cref="SharedAssemblies"/>
/// are the assemblies whose type identity must be preserved across the
/// host/plugin boundary: a plugin's <see cref="PluginLoadContext"/> defers to
/// the default load context for these so types remain castable. Bind this from
/// configuration to add a shared framework package without a code change.
/// </summary>
public record PluginHostOptions
{
    /// <summary>
    /// Extra assemblies to share, added to <see cref="DefaultSharedAssemblies"/>
    /// rather than replacing them.
    /// <para>
    /// This is the bindable one, and it is a <see cref="List{T}"/> for that
    /// reason: configuration binding cannot populate an
    /// <see cref="IReadOnlySet{T}"/>, so the property that documented itself as
    /// bindable could never actually have been bound. Additive because a
    /// deployment adding one package should not have to restate the six the
    /// platform requires, and would break the boundary if it forgot one.
    /// </para>
    /// </summary>
    public List<string> AdditionalSharedAssemblies { get; init; } = [];

    /// <summary>How long a plugin may take to start. Generous, for a database on a slow NAS disk.</summary>
    public TimeSpan InitializeTimeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>How long a plugin gets to finish what it is doing when it is stopped.</summary>
    public TimeSpan ShutdownTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>The wait before a crashed plugin process comes back, times its recent crashes.</summary>
    public TimeSpan RestartDelay { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>The largest plugin package the server downloads from a repository.</summary>
    public long MaximumPackageBytes { get; init; } = 512L * 1024 * 1024;

    /// <summary>The largest repository index the server reads.</summary>
    public long MaximumIndexBytes { get; init; } = 16L * 1024 * 1024;

    /// <summary>How long a provider may send nothing in the middle of a relayed answer.</summary>
    public TimeSpan MediaSilenceLimit { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>How many calls one plugin process may have running in the server at the same time.</summary>
    public int BrokerCallsAtOnce { get; init; } = 64;

    /// <summary>How many calls one plugin process may make per second, once its burst is spent.</summary>
    public int BrokerCallsPerSecond { get; init; } = 500;

    /// <summary>How many calls one plugin process may make at once after a quiet moment.</summary>
    public int BrokerCallBurst { get; init; } = 2000;

    /// <summary>How many calls wait for their turn before the next one is refused.</summary>
    public int BrokerCallsWaiting { get; init; } = 5000;

    private readonly IReadOnlySet<string>? _sharedAssemblies;

    /// <summary>
    /// Everything whose type identity crosses the host/plugin boundary: the
    /// built-in set plus whatever was configured.
    /// </summary>
    public IReadOnlySet<string> SharedAssemblies
    {
        get =>
            _sharedAssemblies
            ?? new HashSet<string>(
                DefaultSharedAssemblies.Concat(AdditionalSharedAssemblies),
                StringComparer.OrdinalIgnoreCase
            );
        init => _sharedAssemblies = value;
    }

    /// <summary>
    /// The name prefix of a plugin's own assemblies: Automix ships
    /// NoMercy.Plugin.Automix and NoMercy.Plugin.Automix.Analysis. No server
    /// assembly carries it (a test keeps it that way), so a name with it is
    /// plugin code, never a server assembly. The code scan still reads it.
    /// </summary>
    public const string PluginAssemblyPrefix = "NoMercy.Plugin.";

    /// <summary>The built-in shared-assembly set used when none is configured.</summary>
    public static IReadOnlySet<string> DefaultSharedAssemblies { get; } =
        new HashSet<string>
        {
            "NoMercy.PluginSdk.Abstractions",
            "NoMercy.PluginSdk.Mvc",
            "NoMercy.Events",
            // The design system's contract. A plugin builds its screens from the
            // same component records the host renders, so the two must be the
            // same types and not two copies that merely look alike.
            "NoMercy.Design",
            "Microsoft.Extensions.Logging.Abstractions",
            "Microsoft.Extensions.Logging",
            "Microsoft.Extensions.DependencyInjection.Abstractions",
            "Microsoft.Extensions.DependencyInjection",
            // A plugin annotating its own DTOs with [JsonProperty] gets those
            // attributes from its own copy of Newtonsoft otherwise, and the
            // host's formatter does not recognise attributes from a different
            // assembly identity — the response then silently ships camelCase
            // where every client expects snake_case.
            "Newtonsoft.Json",
            // A plugin's id crosses the boundary in both directions - the host
            // asks a plugin who it is, and hands it back on every view request.
            "Ulid",
        };
}
