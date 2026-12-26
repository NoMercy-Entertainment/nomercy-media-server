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

using NoMercy.Api.DTOs.Dashboard;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Verification;

namespace NoMercy.Api.Plugins;

/// <summary>
/// What a plugin asks for and the owner's answer to each, built once.
/// <para>
/// Two routes show this list. Built in two places they would drift, and an
/// owner comparing the consent page with the permissions page would find two
/// different accounts of the same plugin.
/// </para>
/// </summary>
public class PluginCapabilityStates(IPluginConsentService consent)
{
    public IReadOnlyList<PluginCapabilityStateDto> For(PluginInfo plugin)
    {
        bool approvedAsAWhole =
            consent.IsBaseline(plugin.Capabilities)
            || consent.ConsentCoversCapabilities(plugin.Id, plugin.Capabilities, plugin.Version);

        return
        [
            .. Declared(plugin)
                .Select(descriptor => Describe(plugin, descriptor, approvedAsAWhole)),
        ];
    }

    /// <summary>
    /// Everything the manifest asks for, by hook, field or grant, under its vocabulary name.
    /// A name the vocabulary does not carry is skipped: the owner cannot answer for it.
    /// </summary>
    public static IEnumerable<PluginCapabilityDescriptor> Declared(PluginInfo plugin)
    {
        SortedSet<string> names = PluginSignedCapabilityNames.Of(plugin.Capabilities);
        names.UnionWith(
            (plugin.Capabilities?.Grants ?? []).Select(grant => CapabilityOf(grant.Kind))
        );

        return PluginCapabilityVocabulary.All.Where(descriptor => names.Contains(descriptor.Name));
    }

    private PluginCapabilityStateDto Describe(
        PluginInfo plugin,
        PluginCapabilityDescriptor descriptor,
        bool approvedAsAWhole
    ) =>
        new()
        {
            Name = descriptor.Name,
            SummaryKey = descriptor.Summary,
            Trust = descriptor.Trust.ToString().ToLowerInvariant(),
            DocsUrl = descriptor.DocsUrl,
            Approved = approvedAsAWhole || consent.IsApproved(plugin.Id, descriptor.Name),
            ApprovedAtVersion = consent.ApprovedAt(plugin.Id, descriptor.Name)?.ToString(),
            Scopes = ScopesOf(plugin.Capabilities, descriptor.Name),
        };

    private static IReadOnlyList<string> ScopesOf(
        PluginCapabilities? capabilities,
        string capability
    )
    {
        List<string> declared = capability switch
        {
            PluginCapabilityNames.NetworkFetch => capabilities?.Network?.Hosts ?? [],
            PluginCapabilityNames.NetworkListen => capabilities?.Network?.Ports ?? [],
            PluginCapabilityNames.NetworkDiscover => capabilities?.Network?.Protocols ?? [],
            _ => [],
        };

        IEnumerable<string> granted = (capabilities?.Grants ?? [])
            .Where(grant => CapabilityOf(grant.Kind) == capability)
            .Select(grant => grant.Value);

        return [.. declared.Union(granted)];
    }

    private static string CapabilityOf(string grantKind) =>
        (grantKind == PluginGrantKind.NetworkHost) switch
        {
            true => PluginCapabilityNames.NetworkFetch,
            false => grantKind.Replace(PluginCapability.GrantFor(string.Empty), string.Empty),
        };
}
