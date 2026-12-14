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

using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The plugin consent the dashboard runs; the old consent route calls the same steps.</summary>
public sealed class PluginWrites(
    IPluginManager pluginManager,
    IPluginConsentService consentService,
    IPluginGrantStore grantStore
) : IPluginWrites
{
    public async Task<PluginConsentOutcome> Consent(
        Ulid pluginId,
        IEnumerable<ConsentGrant> grants
    )
    {
        PluginInfo? plugin = pluginManager.GetInstalledPlugins().FirstOrDefault(p => p.Id == pluginId);

        if (plugin is null)
            return PluginConsentOutcome.NotFound;

        if (plugin.ApprovalReason is not null)
            return PluginConsentOutcome.AwaitingApproval;

        consentService.GrantConsent(pluginId, plugin.Capabilities, plugin.Version);

        // The manifest's own list is recorded here, so a client that sends no
        // grants gives the same result as one that does.
        foreach (PluginGrantDeclaration listed in plugin.Capabilities?.Grants ?? [])
            GrantIfAllowed(pluginId, listed.Kind, listed.Value);

        foreach (ConsentGrant grant in grants)
            GrantIfAllowed(pluginId, grant.Kind, grant.Value);

        await pluginManager.EnablePluginAsync(pluginId);
        return PluginConsentOutcome.Granted;
    }

    private void GrantIfAllowed(Ulid id, string kind, string value)
    {
        if (
            string.IsNullOrWhiteSpace(kind)
            || string.IsNullOrWhiteSpace(value)
            || !PluginGrantDeclarations.CanBeGranted(kind, value)
        )
            return;

        grantStore.Grant(id, kind, value);
    }
}
